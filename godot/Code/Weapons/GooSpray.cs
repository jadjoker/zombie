using Godot;

/// <summary> Setting off a robot's goo (right click): the balls on enemies and the coat on the world go up in a ripple out from the robot. </summary>
public static partial class GooFx
{
	public static void Detonate( PlayerController owner )
	{
		if ( owner is null || !GodotObject.IsInstanceValid( owner ) ) return;
		var from = owner.GlobalPosition;
		var any = false;
		foreach ( var b in GooBall.All.ToList() )
		{
			if ( !GodotObject.IsInstanceValid( b ) || b.Owner != owner ) continue;
			any = true;
			b.SetOff( MathX.Clamp( b.GlobalPosition.DistanceTo( from ) * 0.012f, 0.02f, 0.4f ) );
		}
		if ( GooCoat.Find( owner ) is { } coat && coat.SetOff( from ) ) any = true;
		foreach ( var g in GooGolem.All.Where( g => g.Owner == owner && !g.Popping ).ToList() ) { g.Pop( true ); any = true; }
		if ( !any ) return;
		Detonations++;
		Sfx.Play2D( "goo_stick", 0.5f, 1.5f );
		Controls.Rumble( 0.25f );
	}
}

/// <summary>
/// The Goo Gun's stream: globs thrown as a rope that sags, wobbles and breaks into drops, pulled together by the goo
/// either side of them, each drawn stretched along its flight. One glob in `GooFx.GlobsPerTick` carries the tick's
/// damage; all of them splash, stick to enemies and coat the world (`GooCoat`).
/// </summary>
public partial class GooSpray : Node3D
{
	const int Max = 260;
	struct Glob { public Vector3 At, V, Off; public float Age, Size; public bool Hits, Joined; }
	readonly Glob[] globs = new Glob[Max];
	int count;
	PlayerController owner;
	PlayerWeapon weapon;
	MultiMeshInstance3D view;
	Godot.Collections.Array<Rid> exclude;
	float swirl;
	double stuckAt = -9;

	public static GooSpray Of( PlayerController owner )
	{
		var scene = owner.GetTree().CurrentScene;
		foreach ( var n in scene.GetChildren() ) if ( n is GooSpray s && s.owner == owner && !s.IsQueuedForDeletion() ) return s;
		var spray = new GooSpray { Name = "Goo Spray", owner = owner, exclude = new Godot.Collections.Array<Rid> { owner.GetRid() } };
		scene.AddChild( spray );
		return spray;
	}

	public override void _Ready() => AddChild( view = GooCoat.View( Max ) );

	/// <summary> A tick of stream, spread over the tick's length so it leaves as one rope. `from` is where it flies from, `muzzle` where it is seen to leave. </summary>
	public void Emit( PlayerWeapon gun, Vector3 from, Vector3 muzzle, Vector3 aim, float seconds )
	{
		weapon = gun;
		GooFx.Blobs++;
		var side = aim.Cross( Vector3.Up ).SafeNormal();
		if ( side == Vector3.Zero ) side = Vector3.Right;
		var up = side.Cross( aim );
		for ( var i = 0; i < GooFx.GlobsPerTick && count < Max; i++ )
		{
			swirl += 0.55f;
			var sway = (side * MathF.Sin( swirl ) + up * MathF.Cos( swirl * 1.37f )) * 0.35f + Rng.InSphere( 0.3f );
			var v = aim * GooFx.SpraySpeed * Rng.Float( 0.96f, 1.04f ) + (i == 0 ? Vector3.Zero : sway) + Vector3.Up * 1.2f + owner.Velocity * 0.3f;   // a little loft, so it lands where it is pointed at mid range
			var behind = i / (float)GooFx.GlobsPerTick * seconds;
			globs[count++] = new Glob { At = from + v * behind, V = v, Off = muzzle - from, Size = Rng.Float( 0.1f, 0.14f ), Hits = i == 0, Joined = true };
		}
	}

	public override void _PhysicsProcess( double delta )
	{
		if ( !IsInstanceValid( owner ) ) { QueueFree(); return; }
		var dt = (float)delta;
		for ( var i = 0; i < count; i++ )
		{
			ref var g = ref globs[i];
			g.Age += dt;
			if ( g.Age > GooFx.SprayLife ) { Drop( i-- ); continue; }
			g.V += Vector3.Down * GooFx.SprayGravity * dt;
			g.V *= MathF.Exp( -0.25f * dt );
			// Surface tension: drawn to the middle of the goo before and after it, until the rope has thinned out.
			if ( g.Joined && i > 0 && i + 1 < count && g.Age < 0.7f )
			{
				var mid = (globs[i - 1].At + globs[i + 1].At) * 0.5f - g.At;
				if ( mid.Length() < 0.8f ) g.V += mid * 14f * dt; else g.Joined = false;
			}
			var speed = g.V.Length();
			if ( g.Hits && speed > 1f && GoreBall.NearestToLine( g.At, g.V / speed, 7f, 0.7f ) is { } target )
				g.V = (g.V / speed).Slerp( (target - g.At).Normalized(), MathF.Min( 1f, GooFx.SprayHoming * dt ) ) * speed;
			var step = g.V * dt;
			// The glob that hits is as fat as it looks; the rest are only for show and take a ray.
			var tr = g.Hits ? Trace.Sphere( owner, 0.14f, g.At, g.At + step, Layers.World | Layers.Creature, exclude ) : Trace.Ray( owner, g.At, g.At + step, Layers.World | Layers.Creature, exclude );
			if ( !tr.Hit ) { g.At += step; continue; }
			Land( g, tr );
			Drop( i-- );
		}
	}

	void Land( Glob g, TraceResult tr )
	{
		var at = tr.StartedSolid ? g.At : tr.HitPosition;
		var normal = tr.Normal.LengthSquared() > 0.5f ? tr.Normal.Normalized() : -g.V.SafeNormal();
		if ( SkillFx.EnemyOf( tr.Node ) is { } c )
		{
			if ( !g.Hits ) { if ( Rng.Float() < 0.5f ) GooDroplet.Spawn( at, g.V.Bounce( normal ) * 0.12f + Rng.InSphere( 1.5f ), GooFx.Grape, Rng.Float( 0.8f, 1.5f ), 0.8f ); return; }
			var ball = GooBall.Of( c );
			var blob = Math.Min( GooFx.MaxBlobs, (ball?.Blobs ?? 0) + 1 );
			var damage = (weapon is not null && IsInstanceValid( weapon ) ? weapon.BlobDamage( blob ) : 35f) / GooFx.AmmoPer;
			var shootable = Shootables.Find( tr.Node );
			if ( shootable is not null && !shootable.IsDead ) shootable.ReceiveShot( damage, tr.Node, g.V.SafeNormal(), at, owner.GlobalPosition, owner, true );
			else SkillFx.HitPart( c, damage, at - g.V.SafeNormal() * 0.4f, owner );
			if ( c.IsDead ) weapon?.MarkKill(); else weapon?.MarkHit();
			if ( Clock.Now - stuckAt > 0.14 ) { stuckAt = Clock.Now; Sfx.Play( "goo_stick", at, 0.4f, 0.8f + 0.1f * blob ); }
			GooFx.Splash( at, 2, 2.5f );
			GooBall.Spray( c, at, owner, weapon );
			return;
		}
		if ( Shootables.Find( tr.Node ) is GlowBulb bulb && g.Hits ) { bulb.ReceiveShot( 50f, tr.Node, g.V.SafeNormal(), at, owner.GlobalPosition, owner, true ); return; }
		GooCoat.Of( owner ).Paint( at, normal, g.Size * Rng.Float( 2.4f, 3.6f ), g.V );
		if ( Rng.Float() < 0.35f ) GooDroplet.Spawn( at + normal * 0.05f, g.V.Bounce( normal ) * 0.15f + Rng.InSphere( 1f ), GooFx.Grape, Rng.Float( 0.7f, 1.4f ), 0.8f );
		if ( g.Hits && Clock.Now - stuckAt > 0.18 ) { stuckAt = Clock.Now; Sfx.Play( "goo_stick", at, 0.25f, Rng.Float( 0.65f, 0.8f ) ); }
	}

	/// <summary> Takes one out, keeping the rest in order (the rope's). </summary>
	void Drop( int i ) { Array.Copy( globs, i + 1, globs, i, count - i - 1 ); count--; }

	public override void _Process( double delta )
	{
		if ( view is null ) return;
		var late = (float)Engine.GetPhysicsInterpolationFraction() / Engine.PhysicsTicksPerSecond;
		for ( var i = 0; i < count; i++ )
		{
			var g = globs[i];
			// Leaves the nozzle, and slides over onto the line it really flies.
			var slide = MathF.Max( 0f, 1f - (g.Age + late) / 0.2f );
			var at = g.At + g.V * late + g.Off * slide * slide;
			var speed = g.V.Length();
			var along = speed > 0.1f ? g.V / speed : Vector3.Up;
			var wobble = 1f + 0.16f * MathF.Sin( g.Age * 26f + i * 1.7f );
			var fat = g.Size * MathX.Lerp( 0.6f, 1.25f, MathX.Clamp( g.Age / 0.45f, 0f, 1f ) ) * wobble;
			var stretch = g.Joined ? MathX.Lerp( 4.6f, 2.8f, MathX.Clamp( g.Age / 0.7f, 0f, 1f ) ) : 1.3f;
			view.Multimesh.SetInstanceTransform( i, new Transform3D( GunKit.Along( along ) * Basis.FromScale( new Vector3( fat, fat * stretch / wobble, fat ) ), at ) );
		}
		view.Multimesh.VisibleInstanceCount = count;
	}
}

/// <summary>
/// The goo a robot has left on the world: gel patches on floors, walls and ceilings that spread where more goo lands,
/// run down walls, sag off ceilings and dry up after `GooFx.CoatLife`. Set off, they burst in a ripple and hurt the
/// enemies by them.
/// </summary>
public partial class GooCoat : Node3D
{
	const int Max = 240;
	struct Patch { public Vector3 At, Normal, Run; public float R, Want, Age, Boom, Seed; }
	readonly List<Patch> patches = new();
	PlayerController owner;
	MultiMeshInstance3D view;

	public int Count => patches.Count;

	/// <summary> A lot of goo balls drawn in one go. </summary>
	public static MultiMeshInstance3D View( int max )
	{
		var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = GooFx.Ball, InstanceCount = max, VisibleInstanceCount = 0 };
		var view = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = GooFx.Gel, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true, CustomAabb = new Aabb( Vector3.One * -400f, Vector3.One * 800f ) };
		view.SetInstanceShaderParameter( "wobble", 0.05f );
		return view;
	}

	public static GooCoat Find( PlayerController owner )
	{
		foreach ( var n in owner.GetTree().CurrentScene.GetChildren() ) if ( n is GooCoat c && c.owner == owner && !c.IsQueuedForDeletion() ) return c;
		return null;
	}

	public static GooCoat Of( PlayerController owner )
	{
		if ( Find( owner ) is { } have ) return have;
		var coat = new GooCoat { Name = "Goo Coat", owner = owner };
		owner.GetTree().CurrentScene.AddChild( coat );
		return coat;
	}

	public override void _Ready() => AddChild( view = View( Max ) );

	public void Paint( Vector3 at, Vector3 normal, float r, Vector3 velocity )
	{
		for ( var i = patches.Count - 1; i >= 0; i-- )
		{
			var p = patches[i];
			if ( p.Boom > 0f || p.Normal.Dot( normal ) < 0.7f || p.At.DistanceSquaredTo( at ) > 0.09f ) continue;
			p.Want = MathF.Min( 0.55f, p.Want + 0.045f );   // more goo on goo: it spreads
			p.Age = MathF.Min( p.Age, 0.4f );
			patches[i] = p;
			return;
		}
		if ( patches.Count >= Max ) patches.RemoveAt( 0 );
		// It skids on a little the way it came in.
		var skid = (velocity - normal * velocity.Dot( normal )) * 0.006f;
		patches.Add( new Patch { At = at + skid, Normal = normal, R = 0.04f, Want = r, Seed = Rng.Float( 0f, 6f ) } );
	}

	/// <summary> Sets every patch off, the near ones first. True if there was any. </summary>
	public bool SetOff( Vector3 from )
	{
		for ( var i = 0; i < patches.Count; i++ )
		{
			var p = patches[i];
			if ( p.Boom <= 0f ) p.Boom = MathX.Clamp( p.At.DistanceTo( from ) * 0.012f, 0.02f, 0.4f );
			patches[i] = p;
		}
		if ( patches.Count == 0 ) return false;
		// The hurt, all at once: by how many patches each enemy is standing in.
		if ( GooBall.GunOf( owner ) is { } gun )
			foreach ( var c in Creature.Everyone.ToList() )
			{
				if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
				var n = 0;
				foreach ( var p in patches ) if ( p.At.DistanceSquaredTo( c.GlobalPosition ) < 36f && SkillFx.NearestPart( c, p.At ).DistanceTo( p.At ) < GooFx.CoatReach && ++n >= GooFx.CoatMost ) break;
				if ( n == 0 ) continue;
				SkillFx.HitPart( c, GooFx.CoatDamage * n * gun.ShotScale * (1f + GooFx.HeavyPer * Skills.Rank( owner, SkillId.HeavyGoo )), c.GlobalPosition + Vector3.Down * 0.3f, owner );
				SkillFx.Shove( c, (c.GlobalPosition - from).Flat().SafeNormal() * 0.08f * n + Vector3.Up * 0.05f * n );
				GooFx.CoatPops++;
				gun.MarkHit();
			}
		return true;
	}

	public override void _Process( double delta )
	{
		if ( !IsInstanceValid( owner ) ) { QueueFree(); return; }
		var dt = (float)delta;
		var life = GooFx.CoatLife + GooFx.SlowSetPer * Skills.Rank( owner, SkillId.SlowSet );
		var burst = 0;
		for ( var i = patches.Count - 1; i >= 0; i-- )
		{
			var p = patches[i];
			p.Age += dt;
			if ( p.Boom > 0f && (p.Boom -= dt) <= 0f )
			{
				patches.RemoveAt( i );
				for ( var k = 0; k < 3; k++ ) GooDroplet.Spawn( p.At + p.Normal * 0.1f, (p.Normal + Rng.OnSphere() * 0.6f).SafeNormal() * Rng.Float( 3f, 7f ), k == 0 ? GooFx.Magenta : GooFx.Grape, Rng.Float( 1f, 2f ), 0.9f );
				if ( burst++ == 0 && i % 4 == 0 ) Sfx.Play( "goo_pop", p.At, 0.35f, Rng.Float( 1.2f, 1.6f ) );
				if ( i % 14 == 0 ) Shockwave.Spawn( GetTree().CurrentScene, p.At + p.Normal * 0.1f, 1.2f, GooFx.Magenta );
				continue;
			}
			if ( p.Age > life ) { patches.RemoveAt( i ); continue; }
			p.R += (p.Want - p.R) * (1f - MathF.Exp( -9f * dt ));
			// Down a wall it runs, slower and slower as it thins.
			if ( p.Normal.Y < 0.6f && p.Run.Length() < 0.7f )
			{
				var down = (Vector3.Down - p.Normal * Vector3.Down.Dot( p.Normal )).SafeNormal();
				p.Run += down * 0.22f * MathF.Exp( -p.Age * 0.6f ) * (0.5f + p.Want) * dt * 2f;
			}
			if ( p.Normal.Y < -0.5f && Rng.Float() < dt * 0.3f ) GooDroplet.Spawn( p.At, Vector3.Down * 0.5f, GooFx.Grape, 1.2f, 1.4f );   // off a ceiling it drips
			patches[i] = p;
		}
		for ( var i = 0; i < patches.Count; i++ )
		{
			var p = patches[i];
			var fade = MathX.Clamp( (life - p.Age) / 0.9f, 0f, 1f );
			var landing = MathF.Exp( -p.Age * 7f ) * MathF.Sin( p.Age * 30f );
			var swell = p.Boom > 0f ? 1.2f : 1f;
			var r = p.R * fade * swell * (1f + 0.25f * landing);
			var thick = (0.06f + 0.02f * MathF.Sin( (float)Clock.Now * 2f + p.Seed )) * fade * (1f - 0.4f * landing) + 0.02f + (p.Boom > 0f ? 0.1f : 0f);
			var run = p.Run.Length();
			var tall = run > 0.02f ? p.Run / run : MathF.Abs( p.Normal.Y ) < 0.95f ? Vector3.Up.Cross( p.Normal ).Normalized() : Vector3.Right;
			var side = p.Normal.Cross( tall ).SafeNormal();   // (the other way round turns the ball inside out)
			var basis = new Basis( side * r, p.Normal * thick, tall * (r + run * 0.5f) );
			view.Multimesh.SetInstanceTransform( i, new Transform3D( basis, p.At + p.Run * 0.5f + p.Normal * 0.03f ) );
		}
		view.Multimesh.VisibleInstanceCount = patches.Count;
	}
}

/// <summary>
/// The splat jump's landing: a swell of goo that rolls out over the ground, heaving up, breaking into drops and throwing
/// what it meets: each enemy takes the blow, the goo and the glue as the front reaches it, and loose pieces are flung.
/// </summary>
public partial class GooWave : Node3D
{
	const int Lumps = 64;
	PlayerController owner;
	float radius, damage, front, bounce;
	Vector3 at;
	MultiMeshInstance3D view;
	readonly HashSet<Creature> done = new();
	readonly float[] ground = new float[Lumps], size = new float[Lumps];
	readonly HashSet<Gib> flung = new();

	public static void Roll( PlayerController owner, Vector3 at, float radius, float damage, float bounce )
	{
		var w = new GooWave { Name = "Goo Wave", owner = owner, at = at, radius = radius, damage = damage, bounce = bounce, front = GooFx.WaveCore };
		owner.GetTree().CurrentScene.AddChild( w );
		w.Hit();
	}

	public override void _Ready()
	{
		AddChild( view = GooCoat.View( Lumps * 2 ) );
		for ( var i = 0; i < Lumps; i++ ) size[i] = Rng.Float( 0.8f, 1.25f );
		FeelGround();
	}

	Vector3 Way( int i ) { var a = i / (float)Lumps * MathF.Tau; return new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ); }

	void FeelGround()
	{
		for ( var i = 0; i < Lumps; i += 2 )
		{
			ground[i] = GooFx.Ground( owner, at + Way( i ) * front ).Y;
			ground[i + 1] = ground[i];
		}
	}

	public override void _PhysicsProcess( double delta )
	{
		if ( !IsInstanceValid( owner ) ) { QueueFree(); return; }
		front += GooFx.WaveSpeed * (float)delta;
		Hit();
		if ( front > radius + 1.5f ) { QueueFree(); return; }
		FeelGround();
		for ( var i = 0; i < 4; i++ )
		{
			var k = Rng.Int( 0, Lumps - 1 );
			GooDroplet.Spawn( (at + Way( k ) * front) with { Y = ground[k] + 0.5f }, Way( k ) * Rng.Float( 2f, 5f ) + Vector3.Up * Rng.Float( 2f, 4.5f ), k % 3 == 0 ? GooFx.Magenta : GooFx.Grape, Rng.Float( 1.2f, 2.2f ), 0.9f );
		}
	}

	void Hit()
	{
		var centre = at + Vector3.Up * 0.5f;
		var gun = GooBall.GunOf( owner );
		foreach ( var c in GooFx.Near( centre, MathF.Min( front, radius ) ) )
		{
			if ( !done.Add( c ) ) continue;
			var part = SkillFx.NearestPart( c, centre );
			SkillFx.HitPart( c, damage * (1f - 0.4f * MathX.Clamp( part.DistanceTo( centre ) / radius, 0f, 1f )), at + Vector3.Up, owner );
			if ( c.IsDead ) continue;
			SkillFx.Shove( c, (c.GlobalPosition - at).Flat().SafeNormal() * 1.1f + Vector3.Up * 0.5f );
			c.Stun( GooFx.SplatGlue );
			GooBall.Add( c, SkillFx.NearestPart( c, at + Vector3.Up * 0.3f ), owner, gun );
			GooFx.Splash( part, 6, 3f );
		}
		// The bodies' loose pieces ride it too.
		if ( GoreSystem.Get() is { } gore )
			foreach ( var gib in gore.Gibs )
			{
				if ( !IsInstanceValid( gib ) ) continue;
				var to = gib.GlobalPosition - at;
				if ( to.Length() > MathF.Min( front, radius ) || !flung.Add( gib ) ) continue;
				if ( gib.Sleeping ) gib.Sleeping = false;
				gib.LinearVelocity += to.Flat().SafeNormal() * Rng.Float( 4f, 7f ) + Vector3.Up * Rng.Float( 3f, 6f );
				gib.AngularVelocity += Rng.InSphere( 8f );
			}
	}

	public override void _Process( double delta )
	{
		// A swell that rises fast, leans outward and sinks away as it spreads.
		var t = MathX.Clamp( front / (radius + 1.5f), 0f, 1f );
		var high = 1.15f * MathF.Sin( MathF.PI * MathF.Pow( t, 0.65f ) );
		var gap = MathF.Tau * front / Lumps;
		for ( var i = 0; i < Lumps; i++ )
		{
			var way = Way( i );
			var h = MathF.Max( 0.02f, high * size[i] * (0.85f + 0.15f * MathF.Sin( i * 1.9f + front * 2f )) );
			var foot = (at + way * front) with { Y = ground[i] };
			var side = Vector3.Up.Cross( way );
			var lean = (Vector3.Up + way * 0.55f).Normalized();
			view.Multimesh.SetInstanceTransform( i, new Transform3D( new Basis( side * gap * 1.25f, lean * h, way * 0.55f * MathF.Max( 0.1f, 1f - t * 0.5f ) ), foot ) );
			// The skirt behind it.
			view.Multimesh.SetInstanceTransform( Lumps + i, new Transform3D( new Basis( side * gap * 1.3f, Vector3.Up * MathF.Max( 0.02f, h * 0.35f ), way * 0.9f ), foot - way * 0.7f ) );
		}
		view.Multimesh.VisibleInstanceCount = Lumps * 2;
	}
}
