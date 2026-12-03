using Godot;

/// <summary> The Goo Golems' numbers (Goo-Bot's second weapon, the user's pick to replace the Jelly Cannon). </summary>
public static partial class GooFx
{
	public const int GolemMax = 3;
	public const float GolemLife = 14f, GolemSpeed = 4.4f, GolemSight = 20f, GolemCatch = 1.9f;
	public const float HoldTime = 4f, BigHoldTime = 6.5f, GolemDps = 16f, BigGolemDps = 28f, GolemGooEvery = 1.1f;
	public const float GolemPop = 45f, BigGolemPop = 110f, GolemPopRadius = 3f, SetOffBonus = 1.5f;
	public const float GolemCharge = 1.1f, BigSize = 1.7f;
	// Skills, a point each: one more golem out at once; quicker and keener; a longer hug; a sticky trail; bigger and
	// tougher; a bigger pop; and the capstone, a pop that splits into little golems.
	public const float LegsPer = 0.2f, HugPer = 0.8f, GloopPer = 0.15f, PopPer = 35f, TrailSlow = 0.3f;
	public static int Splits( int n ) => 1 + n;

	/// <summary> Tests: golems made, enemies engulfed, golems popped, little golems split off. </summary>
	public static int GolemsMade, Engulfs, GolemPops, GolemSplits;
	public static float GolemDamage;
}

/// <summary>
/// The Golem Launcher (slot 2): a tap spits a little goo golem, holding charges a big one (two charges). Right click with
/// either gun sets every golem off with the rest of the goo (<see cref="GooFx.Detonate"/>).
/// </summary>
public partial class PlayerWeapon
{
	public bool Golems;
	float golemCharge;
	bool golemHolding;
	public float GolemChargeAmount => golemCharge;

	public static PlayerWeapon GolemLauncher( int slot = 2 ) => new()
	{
		Name = "GolemLauncher", DisplayName = "Golem Launcher", Slot = slot, ModelName = "golem", Golems = true,
		Damage = GooFx.GolemDps, FireRate = 1.6f, Range = 30f, SpreadDegrees = 0f, Recoil = 1.5f,
		MagazineSize = 4, StartingReserve = 36, ReloadTime = 2f, Automatic = false,
		MuzzleFlashScale = 0f, ShakePerShot = 0.2f, FovKickPerShot = 1.5f, ShootSound = "jelly_fire",
	};

	/// <summary> The Golem Launcher each frame: hold to charge, let go to spit. </summary>
	void UpdateGolems( bool free )
	{
		var dt = (float)GetProcessDeltaTime();
		if ( !free || IsReloading ) { golemHolding = false; golemCharge = 0f; return; }
		if ( controller.In.Pressed( "attack1" ) && (Ammo > 0 || InfiniteAmmo) )
		{
			if ( !golemHolding && TimeSinceShot >= 1f / CurrentFireRate ) { golemHolding = true; golemCharge = 0f; }
			if ( golemHolding ) golemCharge = MathF.Min( 1f, golemCharge + dt / GooFx.GolemCharge );
		}
		else if ( golemHolding )
		{
			golemHolding = false;
			SpitGolem( golemCharge >= 1f && (Ammo >= 2 || InfiniteAmmo) );
			golemCharge = 0f;
		}
		else if ( controller.In.JustPressed( "attack1" ) && Ammo <= 0 && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); else Sfx.Play2D( "dry_fire" ); }
	}

	/// <summary> Testing aid: spits a golem now. </summary>
	public GooGolem TestGolem( bool big ) { TimeSinceShot = 999f; return SpitGolem( big ); }

	GooGolem SpitGolem( bool big )
	{
		if ( !BotShot( big ? 1f : 0.8f, big ? 0.75f : Rng.Float( 0.95f, 1.1f ), big ? 2 : 1 ) ) return null;
		// Only so many out at once: the oldest pops to make room.
		var mine = GooGolem.All.Where( g => g.Owner == controller && !g.Popping ).ToList();
		var cap = GooFx.GolemMax + Skill( SkillId.ExtraHop );
		if ( mine.Count >= cap ) mine.OrderBy( g => g.Age ).Last().Pop( false );
		var aim = Aim;
		return GooGolem.Launch( this, controller, ShotFrom( aim, 0.7f ), aim * 13f + Vector3.Up * 3f, big ? GooFx.BigSize : 1f, 0 );
	}
}

/// <summary>
/// A goo golem: a wobbling blob of goo with googly eyes. It lands, hops to the nearest enemy, leaps on and engulfs it
/// (held still inside the jelly, digested a little each beat, a blob of goo added to its goo ball now and then); a boss
/// is too big to swallow, so it clings on and goos it. When the hold runs out, or its owner sets it off, it pops: a
/// splash that hurts and goos whatever is near. With no enemy about it waddles after its owner and melts away in time.
/// Each machine runs the golems of every robot; their blows count only on their owner's machine (like every robot's).
/// </summary>
public partial class GooGolem : Node3D
{
	public static readonly List<GooGolem> All = new();
	public PlayerController Owner { get; private set; }
	PlayerWeapon weapon;
	public float Size { get; private set; } = 1f;
	public float Age { get; private set; }
	public Creature Target { get; private set; }
	public bool Holding => state == State.Hold;
	public bool Popping { get; private set; }
	int generation;

	enum State { Fly, Hop, Leap, Hold }
	State state = State.Fly;
	Vector3 velocity, leapFrom;
	float hopT, holdLeft, tick, gooTick, life, ground, blink, squash, squashV, look;
	Vector3 facing = Vector3.Forward;
	bool swallow;
	Node3D body, eyes;
	MeshInstance3D skin, core;
	readonly MeshInstance3D[] pupils = new MeshInstance3D[2], whites = new MeshInstance3D[2];
	MeshInstance3D mouth;

	int Skill( SkillId id ) => Skills.Rank( Owner, id );
	float Scale => weapon is not null && IsInstanceValid( weapon ) ? weapon.UpgradeScale : 1f;
	float Big => Size >= GooFx.BigSize - 0.01f ? 1f : 0f;
	float Thick => 1f + GooFx.GloopPer * Skill( SkillId.FatJelly );

	public static GooGolem Launch( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 velocity, float size, int generation )
	{
		var g = new GooGolem { Name = "Goo Golem", weapon = weapon, Owner = owner, velocity = velocity, Size = size, generation = generation };
		owner.GetTree().CurrentScene.AddChild( g );
		g.GlobalPosition = from;
		g.life = GooFx.GolemLife;
		GooFx.GolemsMade++;
		return g;
	}

	public override void _EnterTree() => All.Add( this );
	public override void _ExitTree()
	{
		All.Remove( this );
		Release();
	}

	public override void _Ready()
	{
		body = new Node3D { Name = "Body" };
		AddChild( body );
		skin = GooFx.Blob( body, Vector3.Up * 0.38f, 0.38f, GooFx.GolemSkin, "Golem" );
		skin.SetInstanceShaderParameter( "wobble", 0.12f );
		core = GooFx.Blob( body, new Vector3( 0f, 0.32f, 0.05f ), 0.2f, GooFx.Goo, "Golem Core" );
		// Two stubby arms.
		foreach ( var x in new[] { -1f, 1f } ) GooFx.Blob( body, new Vector3( x * 0.36f, 0.3f, -0.05f ), 0.13f, GooFx.GolemSkin, "Arm" ).SetInstanceShaderParameter( "wobble", 0.2f );
		// Googly eyes and a mouth that opens to swallow.
		eyes = new Node3D { Name = "Eyes", Position = new Vector3( 0f, 0.52f, -0.28f ) };
		body.AddChild( eyes );
		var white = Sculpt.Paint( new Color( 0.97f, 0.97f, 1f ), 0.2f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.02f, 0.02f, 0.04f ), Roughness = 0.1f };
		for ( var i = 0; i < 2; i++ )
		{
			var x = i == 0 ? -0.12f : 0.12f;
			whites[i] = Sculpt.Blob( eyes, new Vector3( x, 0f, 0f ), new Vector3( 0.17f, 0.19f, 0.12f ), white, name: "Eye" );
			pupils[i] = Sculpt.Blob( eyes, new Vector3( x, 0f, -0.06f ), new Vector3( 0.08f, 0.09f, 0.04f ), black, name: "Pupil" );
		}
		mouth = Sculpt.Blob( body, new Vector3( 0f, 0.34f, -0.36f ), new Vector3( 0.16f, 0.03f, 0.04f ), Sculpt.Paint( new Color( 0.25f, 0.02f, 0.2f ), 0.4f ), name: "Mouth" );
		body.Scale = Vector3.One * Size;
		Sfx.Play( "jelly_boing", GlobalPosition, 0.7f, 1.3f / Size );
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.05f );
		if ( Popping ) return;
		if ( Owner is null || !IsInstanceValid( Owner ) ) { QueueFree(); return; }
		Age += dt;
		switch ( state )
		{
			case State.Fly: Fly( dt ); break;
			case State.Hop: Hop( dt ); break;
			case State.Leap: Leap( dt ); break;
			case State.Hold: Hold( dt ); break;
		}
		Animate( dt );
	}

	/// <summary> Spat out in an arc; it lands with a splat and gets up. </summary>
	void Fly( float dt )
	{
		velocity += Vector3.Down * 12f * dt;
		var next = GlobalPosition + velocity * dt;
		var tr = Trace.Ray( Owner, GlobalPosition + Vector3.Up * 0.2f, next, Layers.World | Layers.Creature, new Godot.Collections.Array<Rid> { Owner.GetRid() } );
		if ( tr.Hit )
		{
			// Straight onto an enemy: it grabs on there and then.
			if ( SkillFx.EnemyOf( tr.Node ) is { } hit && !hit.IsDead ) { GlobalPosition = tr.HitPosition; Engulf( hit ); return; }
			GlobalPosition = tr.HitPosition;
			Land();
			return;
		}
		GlobalPosition = next;
		facing = velocity.Flat().SafeNormal() is var f && f != Vector3.Zero ? f : facing;
		if ( Age > 3f ) Land();
	}

	void Land()
	{
		ground = GooFx.Ground( Owner, GlobalPosition ).Y;
		GlobalPosition = GlobalPosition with { Y = ground };
		state = State.Hop;
		hopT = 0.5f;
		squashV -= 8f;
		GooFx.Splash( GlobalPosition + Vector3.Up * 0.2f, 8, 2.5f, 1.4f );
		Sfx.Play( "goo_stick", GlobalPosition, 0.6f, 1.2f / Size );
	}

	/// <summary> Hops across the sand: to the nearest enemy it can see, else back to its owner. </summary>
	void Hop( float dt )
	{
		life -= dt;
		if ( life <= 0f ) { Melt(); return; }
		if ( Target is null || !IsInstanceValid( Target ) || Target.IsDead || Target.Carried || Taken( Target ) ) Target = Hunt();
		var speed = GooFx.GolemSpeed * (1f + GooFx.LegsPer * Skill( SkillId.LongHop )) / MathF.Sqrt( Size );
		Vector3 goal;
		if ( Target is not null )
		{
			var at = SkillFx.NearestPart( Target, GlobalPosition + Vector3.Up * 0.5f );
			goal = at;
			if ( at.DistanceTo( GlobalPosition + Vector3.Up * 0.4f * Size ) < GooFx.GolemCatch * Size + 0.5f ) { Pounce(); return; }
		}
		else
		{
			// Nothing to catch: it trots along beside its owner, a couple of metres off.
			var off = (GlobalPosition - Owner.GlobalPosition).Flat();
			goal = Owner.GlobalPosition + (off.LengthSquared() > 0.01f ? off.Normalized() : Vector3.Back) * 2.5f;
			if ( (goal - GlobalPosition).Flat().Length() < 0.6f ) speed = 0f;
		}
		var to = (goal - GlobalPosition).Flat();
		if ( to.LengthSquared() > 0.01f ) facing = facing.Slerp( to.Normalized(), MathF.Min( 1f, dt * 8f ) ).Normalized();
		// A hop at a time: it only travels while in the air.
		var hopTime = 0.42f * MathF.Sqrt( Size );
		hopT += dt / hopTime;
		if ( hopT >= 1f )
		{
			hopT -= 1f;
			squashV -= 6f;
			if ( Rng.Float() < 0.35f ) Sfx.Play( "jelly_boing", GlobalPosition, 0.25f, Rng.Float( 1.2f, 1.5f ) / Size );
			if ( Skill( SkillId.StickySplit ) is var n && n > 0 && Rng.Float() < 0.5f ) GooPuddle.Lay( Owner, GlobalPosition, 0.5f + 0.1f * n, 3f, GooFx.TrailSlow + 0.05f * n, 0f );
		}
		var air = MathF.Sin( hopT * MathF.PI );
		var step = speed > 0f ? facing * speed * dt * (0.3f + 1.4f * air) : Vector3.Zero;
		var next = Sculpt.InBounds( GlobalPosition + step );
		ground = MathX.Lerp( ground, GooFx.Ground( Owner, next + Vector3.Up * 1f ).Y, 1f - MathF.Exp( -12f * dt ) );
		GlobalPosition = next with { Y = ground + air * 0.55f * Size * (speed > 0f ? 1f : 0.3f) };
	}

	bool Taken( Creature c ) => All.Any( g => g != this && g.Target == c && g.state is State.Hold or State.Leap );

	Creature Hunt()
	{
		Creature best = null;
		var bestD = GooFx.GolemSight * (1f + GooFx.LegsPer * Skill( SkillId.LongHop ));
		foreach ( var c in Creature.Everyone )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || c.Carried || Taken( c ) ) continue;
			var d = SkillFx.NearestPart( c, GlobalPosition ).DistanceTo( GlobalPosition );
			if ( d < bestD ) { bestD = d; best = c; }
		}
		return best;
	}

	void Pounce()
	{
		state = State.Leap;
		hopT = 0f;
		leapFrom = GlobalPosition;
		Sfx.Play( "jelly_fire", GlobalPosition, 0.5f, 1.5f / Size );
	}

	/// <summary> The leap: an arc onto the enemy, mouth wide. </summary>
	void Leap( float dt )
	{
		if ( Target is null || !IsInstanceValid( Target ) || Target.IsDead ) { Target = null; state = State.Hop; return; }
		hopT += dt / 0.32f;
		var to = Middle( Target );
		GlobalPosition = leapFrom.Lerp( to, SmoothKit.Ease( hopT ) ) + Vector3.Up * MathF.Sin( MathF.Min( 1f, hopT ) * MathF.PI ) * 1.2f;
		if ( hopT >= 1f ) Engulf( Target );
	}

	/// <summary> The middle of an enemy's parts (where a golem wraps round it). </summary>
	static Vector3 Middle( Creature c )
	{
		var sum = Vector3.Zero;
		var n = 0;
		foreach ( var p in CreaturePart.All ) if ( p.Creature == c && IsInstanceValid( p ) && p.CollisionLayer != 0 ) { sum += p.GlobalPosition; n++; }
		return n > 0 ? sum / n : c.GlobalPosition + Vector3.Up * 0.5f;
	}

	/// <summary> How big a ball has to be to wrap an enemy: the spread of its parts. </summary>
	static float Spread( Creature c, Vector3 middle )
	{
		var r = 0.4f;
		foreach ( var p in CreaturePart.All ) if ( p.Creature == c && IsInstanceValid( p ) && p.CollisionLayer != 0 ) r = MathF.Max( r, p.GlobalPosition.DistanceTo( middle ) );
		return r;
	}

	/// <summary> Wraps round the enemy (or, too big to swallow, clings on), held there for its hug. </summary>
	void Engulf( Creature c )
	{
		Target = c;
		state = State.Hold;
		GooFx.Engulfs++;
		// Swallowed whole if it would fit in a golem this big (the big ones take more), never a boss.
		var spread = Spread( c, Middle( c ) );
		swallow = c.Pullable && !HookFx.IsBoss( c ) && spread < 1.4f * Size * Thick;
		holdLeft = (Big > 0f ? GooFx.BigHoldTime : GooFx.HoldTime) * Thick + GooFx.HugPer * Skill( SkillId.Jiggle );
		gooTick = 0.2f;
		squashV += 10f;
		Sfx.Play( "goo_stick", GlobalPosition, 0.9f, 0.7f );
		Sfx.Play( "jelly_boing", GlobalPosition, 0.6f, 0.6f );
		GooFx.Splash( GlobalPosition, 14, 3f, 1.8f );
		if ( AutoTest.Requested ) GD.Print( $"[autotest] golem: {(swallow ? "swallowed" : "clung on to")} {c.Name} (spread {spread:0.00} m, pullable {c.Pullable})" );
	}

	/// <summary> Holding on: the enemy kept still inside (a swallowed one), digested in beats, gooed now and then. </summary>
	void Hold( float dt )
	{
		if ( Target is null || !IsInstanceValid( Target ) || Target.IsDead ) { Pop( false ); return; }
		holdLeft -= dt;
		var middle = Middle( Target );
		if ( swallow )
		{
			GlobalPosition = middle + Vector3.Down * Spread( Target, middle ) * 0.95f;
			Target.Stun( 0.25f );
		}
		else GlobalPosition = SkillFx.NearestPart( Target, Owner.GlobalPosition + Vector3.Up ) + Vector3.Down * 0.3f * Size;
		if ( (tick -= dt) <= 0f )
		{
			tick = 0.5f;
			var dps = (Big > 0f ? GooFx.BigGolemDps : GooFx.GolemDps) * Thick * Scale;
			GooFx.GolemDamage += dps * 0.5f;
			SkillFx.HitPart( Target, dps * 0.5f, middle, Owner );
			squashV += 3f;
			if ( Rng.Float() < 0.5f ) GpuFx.Bubble( middle + Rng.InSphere( 0.4f ), Rng.Float( 0.05f, 0.12f ), 0f, 1.2f );
		}
		if ( (gooTick -= dt) <= 0f )
		{
			gooTick = GooFx.GolemGooEvery;
			GooBall.Add( Target, SkillFx.NearestPart( Target, middle ), Owner, GooBall.GunOf( Owner ) );
		}
		if ( holdLeft <= 0f ) Pop( false );
	}

	/// <summary> Pops: a splash that hurts and goos what is near (more when set off, and with Volatile), splitting with Mother Gloop. </summary>
	public void Pop( bool setOff )
	{
		if ( Popping ) return;
		Popping = true;
		GooFx.GolemPops++;
		var at = GlobalPosition + Vector3.Up * 0.4f * Size;
		var radius = GooFx.GolemPopRadius * MathF.Sqrt( Size ) * (Holding ? 1.2f : 1f);
		var damage = ((Big > 0f ? GooFx.BigGolemPop : GooFx.GolemPop) + GooFx.PopPer * Skill( SkillId.VolatileJelly )) * Scale * (setOff ? GooFx.SetOffBonus : 1f);
		foreach ( var c in GooFx.Near( at, radius ) )
		{
			var d = SkillFx.NearestPart( c, at ).DistanceTo( at );
			SkillFx.HitPart( c, damage * (1f - 0.5f * d / radius), at, Owner );
			if ( c.IsDead ) continue;
			SkillFx.Shove( c, (c.GlobalPosition - at).Flat().SafeNormal() * 0.8f + Vector3.Up * 0.4f );
			GooBall.Add( c, SkillFx.NearestPart( c, at ), Owner, GooBall.GunOf( Owner ) );
		}
		GooFx.Splash( at, 30, 5f, 2f * Size );
		GooFx.Burst( GetTree().CurrentScene, at, radius * 0.6f );
		Shockwave.Spawn( GetTree().CurrentScene, at, radius, GooFx.Magenta );
		GooPuddle.Lay( Owner, GooFx.Ground( Owner, at ), 0.6f * Size, 4f, 0f, 0f );
		Sfx.Play( "goo_pop", at, 0.8f, 1.2f / Size );
		// Mother Gloop: it splits into little golems that carry on (once: they don't split again).
		var mother = Skill( SkillId.MotherJelly );
		if ( mother > 0 && generation == 0 && IsInstanceValid( Owner ) )
			for ( var i = 0; i < GooFx.Splits( mother ); i++ )
			{
				GooFx.GolemSplits++;
				var a = i / (float)GooFx.Splits( mother ) * MathF.Tau;
				Launch( weapon, Owner, at + Vector3.Up * 0.3f, new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * 4f + Vector3.Up * 5f, 0.6f, 1 );
			}
		Release();
		QueueFree();
	}

	/// <summary> Out of time with nothing to catch: it sinks into a puddle. </summary>
	void Melt()
	{
		Popping = true;
		GooPuddle.Lay( Owner, GooFx.Ground( Owner, GlobalPosition ), 0.5f * Size, 3f, 0f, 0f );
		var t = CreateTween();
		t.TweenProperty( body, "scale", new Vector3( Size * 1.6f, 0.05f, Size * 1.6f ), 0.5f );
		t.TweenCallback( Callable.From( QueueFree ) );
	}

	void Release() { Target = null; }

	/// <summary> Squash and stretch, wobble, eyes that look and blink; swelled round what it swallowed. </summary>
	void Animate( float dt )
	{
		SmoothKit.Spring( ref squash, ref squashV, 0f, 4f, 0.25f, dt );
		var stretch = state switch
		{
			State.Fly => MathX.Clamp( velocity.Length() * 0.03f, 0f, 0.4f ),
			State.Hop => MathF.Sin( hopT * MathF.PI ) * 0.3f - (hopT < 0.12f ? 0.3f : 0f),
			State.Leap => 0.4f,
			_ => 0f,
		};
		var s = stretch + squash * 0.1f;
		var r = Size;
		if ( state == State.Hold && swallow && Target is not null && IsInstanceValid( Target ) )
			r = MathF.Max( Size, Spread( Target, Middle( Target ) ) * 1.25f / 0.76f );   // round the whole enemy
		var target = new Vector3( r * (1f - s * 0.5f), r * (1f + s), r * (1f - s * 0.5f) );
		body.Scale = body.Scale.Lerp( target, 1f - MathF.Exp( -14f * dt ) );
		if ( facing != Vector3.Zero ) body.GlobalBasis = Shapes.LookAt( facing ) * Basis.FromScale( body.Scale );
		// Swallowed: the skin goes clearer so the enemy shows inside it.
		skin.SetInstanceShaderParameter( "wobble", state == State.Hold ? 0.12f + 0.05f * MathF.Sin( Age * 8f ) : 0.12f );
		core.Visible = !(state == State.Hold && swallow);
		// The eyes look at what it's after (or its owner), and blink now and then.
		var lookAt = Target is not null && IsInstanceValid( Target ) ? Middle( Target ) : Owner.GlobalPosition + Vector3.Up;
		var local = body.GlobalBasis.Orthonormalized().Inverse() * (lookAt - eyes.GlobalPosition).Normalized();
		look = MathX.Lerp( look, 1f, dt * 6f );
		for ( var i = 0; i < 2; i++ )
			pupils[i].Position = new Vector3( (i == 0 ? -0.12f : 0.12f) + MathX.Clamp( local.X, -1f, 1f ) * 0.04f, MathX.Clamp( local.Y, -1f, 1f ) * 0.04f, -0.06f );
		blink -= dt;
		var shut = blink < 0.1f && blink > 0f;
		if ( blink <= 0f ) blink = Rng.Float( 1.5f, 4f );
		foreach ( var w in whites ) w.Scale = new Vector3( 1f, shut ? 0.1f : 1f, 1f );
		foreach ( var p in pupils ) p.Visible = !shut;
		mouth.Scale = new Vector3( 1f, state == State.Leap ? 4f : state == State.Hold ? 2f + MathF.Sin( Age * 9f ) : 1f, 1f );
		if ( state == State.Hold && swallow ) eyes.Position = new Vector3( 0f, 0.66f, -0.3f );
		// Holding on, it turns to look at its owner (a proud little face on the outside).
		if ( state == State.Hold && (Owner.GlobalPosition - GlobalPosition).Flat() is var back && back.LengthSquared() > 0.1f ) facing = facing.Slerp( back.Normalized(), MathF.Min( 1f, dt * 4f ) ).Normalized();
	}
}
