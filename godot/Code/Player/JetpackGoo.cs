using Godot;

/// <summary>
/// The Goo-Bot's mouse 4: the splat jump. A tap bounces you `GooFx.SplatHeight` up as a blob of jelly; at the top you slam
/// down fast at where you look (straight down unless you look down at the ground), steering all the way with the view and
/// the move keys, a ring marking the landing, and the landing is a splat that hurts and glues the enemies near you for a moment and puts a blob of goo on each (their goo balls'
/// clocks restart). Super Bounce goes higher and wider, Soft Landing turns away part of each hit after it, Puddle
/// leaves a sticky stinging puddle, and Gooquake sends a jelly ripple through the floor a beat later that flings the
/// enemies near up.
/// </summary>
public partial class Jetpack
{
	bool splatting, slamming;
	Vector3 slamDir;
	float splatTop, lastRiseY, stuckFor;
	double slamAt;
	float slamFrom;
	MeshInstance3D splatMark;
	/// <summary> The highest the last splat jump got over where it left the ground (for tests). </summary>
	public float SplatPeak { get; private set; }
	/// <summary> What the last slam came down on, if it landed by hitting something (for tests). </summary>
	public static string LastSlamHit = "";
	double splatAt = -99, quakeAt = -1;
	Vector3 quakeFrom;
	public bool Splatting => splatting;
	/// <summary> Coming down (the third person dive pose). </summary>
	public bool Slamming => splatting && slamming;
	/// <summary> How far up the rise it is, 0 to 1 (the third person tuck tips over toward the top). </summary>
	public float RiseFraction => splatting && !slamming ? MathX.Clamp( SplatPeak / MathF.Max( 1f, GooFx.SplatHeight * Bounce ), 0f, 1f ) : 1f;
	/// <summary> When the last splat landed (for tests). </summary>
	public double SplattedAt { get; private set; } = -99;

	public void TestSplat() => TrySplat();
	/// <summary> Testing aid: a full power bar. </summary>
	public void TestRefill() => Power = MaxPower;

	float Bounce => 1f + GooFx.BouncePer * Skill( SkillId.SuperBounce );

	void TrySplat()
	{
		if ( Surging || splatting ) return;
		var cost = MaxPower * GooFx.SplatCost;
		if ( Power < cost ) { TimeSinceRefused = 0f; return; }
		Power -= cost;
		timeSinceThrust = 0f;
		var camera = controller.Camera;
		var forward = (camera is not null ? -camera.GlobalBasis.Z : controller.EyeAngles.Forward).Flat().SafeNormal();
		var feet = controller.GlobalPosition;
		// The top: `SplatHeight` up (more with Super Bounce), short of any roof over us.
		var height = GooFx.SplatHeight * Bounce;
		var roof = Trace.Ray( controller, feet + Vector3.Up * 1f, feet + Vector3.Up * (height + 3f), Layers.World );
		if ( roof.Hit ) height = MathF.Max( 1.5f, roof.HitPosition.Y - feet.Y - 2.2f );
		splatTop = feet.Y + height;
		lastRiseY = feet.Y;
		stuckFor = 0f;
		SplatPeak = 0f;
		controller.Velocity = forward * GooFx.SplatForward + Vector3.Up * MathF.Sqrt( 2f * GooFx.RiseGravity * height );
		controller.PreventGrounding( 0.25f );
		splatting = true;
		slamming = false;
		splatAt = Clock.Now;
		GooFx.Splash( feet + Vector3.Up * 0.2f, 16, 3f, 1.8f );
		GooPuddle.Lay( controller, GooFx.Ground( controller, feet ), 0.6f, 2f, 0f, 0f );
		Sfx.Play( "jelly_boing", feet, 1f, 0.75f );
		Sfx.Play( "goo_stick", feet, 0.7f, 0.6f );
		Juice?.Shake( 0.15f );
		Juice?.KickFov( 10f );
		Controls.Rumble( 0.3f );
	}

	void SplatLanded()
	{
		splatting = slamming = false;
		HideSplatMark();
		controller.Velocity = Vector3.Zero;   // a splat sticks: no skidding on with the slam's sideways speed
		movement?.StopGroundMode();
		FloppedAt = SplattedAt = Clock.Now;
		GooFx.Splats++;
		var at = controller.GlobalPosition;
		var radius = GooFx.SplatRadius * Bounce;
		var gun = GooBall.GunOf( controller );
		var ground0 = GooFx.Ground( controller, at );
		var fall = MathX.Clamp( slamFrom - at.Y, 0f, 25f );
		var centre = at + Vector3.Up * 0.5f;
		LandDragged( at, fall );
		// The landing rolls out as a wave of goo that heaves the ground up: enemies take it as it gets to them. A dome, not a
		// ring: enemies swimming over the landing are in it too.
		GooWave.Roll( controller, at, radius, GooFx.SplatDamage * Bounce * (0.9f + 0.02f * fall), Bounce );
		var ground = ground0;
		var puddle = Skill( SkillId.Puddle );
		// A sticky puddle every time: an enemy that comes into it is stuck `SplatStick` (the Puddle skill makes it bigger and stinging).
		var pool = GooPuddle.Lay( controller, ground, puddle > 0 ? MathF.Max( GooFx.SplatPuddle, radius * 0.6f ) : GooFx.SplatPuddle,
			puddle > 0 ? MathF.Max( GooFx.SplatPuddleTime, GooFx.PuddleTime( puddle ) ) : GooFx.SplatPuddleTime,
			puddle > 0 ? GooFx.PuddleSlow + GooFx.PuddleSlowPer * puddle : 0f, puddle > 0 ? GooFx.PuddleDps * puddle : 0f );
		if ( pool is not null ) pool.Stick = GooFx.SplatStick;
		var soft = Skill( SkillId.SoftLanding );
		if ( soft > 0 && PlayerPerks.Of( controller ) is { } perks ) { perks.Guard = GooFx.SoftPer * soft; perks.GuardUntil = Clock.Now + GooFx.SoftTime; }
		if ( Skill( SkillId.Gooquake ) > 0 ) { quakeAt = Clock.Now + GooFx.QuakeDelay; quakeFrom = ground; }
		// The crown: a ring of drops thrown up and out, and a column in the middle.
		for ( var i = 0; i < 44; i++ )
		{
			var a = i / 44f * MathF.Tau;
			var flat = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			GooDroplet.Spawn( ground + flat * 0.6f + Vector3.Up * 0.2f, flat * Rng.Float( 3.5f, 6f ) + Vector3.Up * Rng.Float( 5f, 8.5f ), i % 3 == 0 ? GooFx.Magenta : GooFx.Grape, Rng.Float( 1.6f, 3f ), 1.5f );
		}
		GooFx.Splash( at + Vector3.Up * 0.2f, 24, 6f, 2.4f );
		Shockwave.Spawn( GetTree().CurrentScene, at + Vector3.Up * 0.2f, radius, GooFx.Magenta );
		SeaStir.Blast( at, 1f );   // plants, fish and silt feel it
		Sfx.Play( "goo_pop", at, 0.9f, 0.8f );
		Sfx.Play( "dive_impact", at, 0.8f, 1.1f );
		Sfx.Play( "kraken_slam", at, 0.55f, 1.35f );
		Sfx.Play( "goo_wave", at, 0.9f, Rng.Float( 0.95f, 1.05f ) );
		Juice?.Shake( MathX.Clamp( 0.45f + fall * 0.02f, 0f, 0.8f ) );
		Juice?.KickFov( 12f );
		Controls.Rumble( 0.8f );
	}

	/// <summary> Gooquake: a ripple of jelly through the floor that flings the enemies near up. </summary>
	void Quake()
	{
		quakeAt = -1;
		GooFx.Quakes++;
		var n = Skill( SkillId.Gooquake );
		var reach = GooFx.QuakeReach( n );
		var scale = GooBall.GunOf( controller )?.UpgradeScale ?? 1f;
		foreach ( var c in GooFx.Near( quakeFrom + Vector3.Up * 0.5f, reach ) )
		{
			SkillFx.HitPart( c, GooFx.QuakeDamage( n ) * scale, quakeFrom, controller );
			if ( c.IsDead ) continue;
			SkillFx.Shove( c, (c.GlobalPosition - quakeFrom).Flat().SafeNormal() * 0.8f + Vector3.Up * 1.6f );
			c.Stun( 0.6f );
		}
		for ( var i = 0; i < 3; i++ ) Shockwave.Spawn( GetTree().CurrentScene, quakeFrom + Vector3.Up * (0.1f + 0.15f * i), reach * (0.6f + 0.2f * i), i == 1 ? GooFx.Grape : GooFx.Magenta );
		for ( var i = 0; i < 16; i++ )
		{
			var a = i / 16f * MathF.Tau;
			GooFx.Splash( quakeFrom + new Vector3( MathF.Cos( a ), 0.1f, MathF.Sin( a ) ) * reach * 0.7f, 3, 4f, 2f );
		}
		Sfx.Play( "kraken_slam", quakeFrom, 0.7f, 1.5f );
		Sfx.Play( "jelly_boing", quakeFrom, 1f, 0.5f );
		Juice?.Shake( 0.5f );
	}

	/// <summary> Each frame: the splat jump's rise, its steered slam and landing, and Gooquake's delay. </summary>
	void GooSkills( float dt )
	{
		if ( splatting )
		{
			var pos = controller.GlobalPosition;
			SplatPeak = MathF.Max( SplatPeak, pos.Y - (splatTop - GooFx.SplatHeight * Bounce) );
			if ( (Clock.Now - splatAt) % 0.08 < dt ) GooDroplet.Spawn( pos + Vector3.Up * 0.6f, -controller.Velocity * 0.1f, GooFx.Grape, 1.6f, 0.6f );
			if ( !slamming )
			{
				// The rise: the speed that just carries us to the top whatever the water's drag, easing off near it.
				var left = splatTop - pos.Y;
				var v = controller.Velocity;
				controller.Velocity = v with { Y = MathF.Sqrt( 2f * GooFx.RiseGravity * MathF.Max( 0f, left ) ) };
				// A roof, or something over us: no rise for a moment (the jetpack ticks between physics steps too).
				if ( pos.Y - lastRiseY > 0.01f ) { stuckFor = 0f; lastRiseY = pos.Y; }
				else stuckFor += dt;
				var stalled = Clock.Now - splatAt > 0.3f && stuckFor > 0.15f;
				if ( left < 0.4f || stalled || Clock.Now - splatAt > GooFx.RiseMax )
				{
					// The top: slam down at where you look (straight down unless you look down at the ground).
					slamming = true;
					slamAt = Clock.Now;
					slamFrom = pos.Y;
					slamDir = SlamWant();
					Sfx.Play( "jelly_boing", pos, 0.6f, 0.5f );
					Sfx.Play( "dive_whoosh", pos, 0.5f, 1.3f );
					Juice?.KickFov( 8f );
				}
			}
			if ( slamming )
			{
				// Steered all the way down: toward where you look, and nudged by the move keys.
				var want = SlamWant();
				var wish = controller.WishVelocity.Flat();
				if ( wish.LengthSquared() > 0.01f ) want = (want + wish.SafeNormal() * GooFx.SlamNudge).Normalized();
				slamDir = slamDir.Lerp( want, MathX.Clamp( dt * GooFx.SlamSteer, 0f, 1f ) ).Normalized();
				if ( slamDir.Y > -0.5f ) slamDir = (slamDir.Flat().SafeNormal() * 0.866f + Vector3.Down * 0.5f).Normalized();
				// The slam outruns the water's sink cap: held at full speed until it lands.
				// A beat hung at the top, coiled, then it only gets faster.
				var falling = (float)(Clock.Now - slamAt) - GooFx.SlamHang;
				controller.Velocity = falling < 0f ? Vector3.Up * 0.5f : slamDir * MathF.Min( GooFx.SlamTop, GooFx.SlamSpeed + GooFx.SlamGain * falling );
				if ( falling > 0f )
				{
					CatchInTheWay();
					SlamTrail( dt );
				}
			}
			ShowSplatMark();
			// It lands on whatever it hits on the way down, not only floor flat enough to stand on (a slope, a rock, a
			// creature's back): it used to wait for "on the ground" and kept driving the robot into it for seconds.
			var blocked = false;
			if ( slamming && Clock.Now - slamAt > GooFx.SlamHang + 0.05 )
				for ( var i = 0; i < controller.GetSlideCollisionCount(); i++ )
				{
					var n = controller.GetSlideCollision( i ).GetNormal();
					if ( n.Y > 0.25f ) { blocked = true; LastSlamHit = (controller.GetSlideCollision( i ).GetCollider() as Node)?.Name ?? "?"; }
					else if ( slamDir.Dot( n ) < 0f ) { slamDir = (slamDir - n * slamDir.Dot( n )).SafeNormal(); if ( slamDir.Y > -0.3f ) blocked = true; }   // a wall: slide down it
				}
			if ( slamming && Clock.Now - slamAt > GooFx.SlamMax ) blocked = true;
			if ( (Clock.Now - splatAt > 0.3f && controller.IsOnGround) || blocked ) { SplatLanded(); UnburyFeet(); }
			else if ( Clock.Now - splatAt > GooFx.RiseMax + 4f ) { splatting = slamming = false; HideSplatMark(); DropDragged(); }
		}
		else { if ( splatMark is not null && splatMark.Visible ) HideSplatMark(); if ( dragged.Count > 0 ) DropDragged(); }
		if ( Clock.Now - SplattedAt < 0.25 ) movement?.StopGroundMode();   // (the landing's carry may start a beat after the splat)
		if ( quakeAt > 0 && Clock.Now >= quakeAt ) Quake();
	}

	// ---- Enemies taken down with the slam ----

	sealed class Drag { public Creature Who; public Vector3 Offset; public Basis Rest; public float From; }
	readonly List<Drag> dragged = new();
	readonly HashSet<Creature> bumped = new();

	/// <summary> An enemy in the water the slam runs into is caught and taken down (too big to: it takes the blow and the slam goes on past). Joiners' copies of enemies go where the host's do, so the host's copy of this robot catches them. </summary>
	void CatchInTheWay()
	{
		using var counts = NetCreatures.OwnerRuns( controller );
		var at = controller.GlobalPosition + Vector3.Up * 0.8f;
		// Along the whole way it came this frame (at full speed that is over half a metre a tick; a check at one point skipped enemies).
		var from = slamPrev == Vector3.Zero ? at : slamPrev;
		slamPrev = at;
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
			var near = SkillFx.NearestPart( c, at );
			if ( Geometry3D.GetClosestPointToSegment( near, from, at + slamDir * 0.4f ).DistanceTo( near ) > GooFx.SlamCatch ) continue;
			if ( c.Carried || c.Puppet || bumped.Contains( c ) ) continue;
			var part = SkillFx.NearestPart( c, at );
			if ( part.Y - GooFx.Ground( controller, part ).Y < GooFx.SlamLift ) continue;   // on the sand: the splat has it
			bumped.Add( c );
			GooFx.Splash( part, 10, 4f );
			Sfx.Play( "goo_stick", part, 0.9f, 0.7f );
			Juice?.Shake( 0.2f );
			if ( !c.Pullable ) { SkillFx.HitPart( c, GooFx.SlamHit * Bounce, at, controller ); GooFx.DragHits++; continue; }
			GooFx.Dragged++;
			c.Grabbed = true;
			dragged.Add( new Drag { Who = c, Offset = (c.GlobalPosition - controller.GlobalPosition).LimitLength( 1.8f ), Rest = c.GlobalBasis, From = c.GlobalPosition.Y } );
			GooBall.Add( c, part, controller, GooBall.GunOf( controller ) );
		}
		for ( var i = dragged.Count - 1; i >= 0; i-- )
		{
			var d = dragged[i];
			if ( !IsInstanceValid( d.Who ) || d.Who.IsDead ) { dragged.RemoveAt( i ); continue; }
			// Pinned under the robot, spread a little, shaking.
			d.Offset = d.Offset.Lerp( (d.Offset.Flat().SafeNormal() * 0.7f) + Vector3.Down * 0.5f, 0.2f );
			d.Who.GlobalPosition = controller.GlobalPosition + d.Offset;
			d.Who.GlobalBasis = new Basis( Vector3.Right, MathF.Sin( (float)Clock.Now * 40f + i ) * 0.2f ) * d.Rest;
		}
	}

	/// <summary> They hit the ground first, harder the further they were brought down. </summary>
	void LandDragged( Vector3 at, float fall )
	{
		using var counts = NetCreatures.OwnerRuns( controller );
		foreach ( var d in dragged.ToList() )
		{
			Release( d );
			if ( !IsInstanceValid( d.Who ) || d.Who.IsDead ) continue;
			GooFx.DragHits++;
			var hit = (GooFx.SlamHit + GooFx.SlamPerMetre * MathX.Clamp( d.From - at.Y, 0f, 20f )) * Bounce * (GooBall.GunOf( controller )?.UpgradeScale ?? 1f);
			SkillFx.HitPart( d.Who, hit, at + Vector3.Up * 2f, controller );
			if ( !d.Who.IsDead ) d.Who.Stun( GooFx.SplatGlue );
		}
		dragged.Clear();
		bumped.Clear();
		slamPrev = Vector3.Zero;
	}
	Vector3 slamPrev;

	void Release( Drag d )
	{
		if ( !IsInstanceValid( d.Who ) ) return;
		d.Who.Grabbed = false;
		d.Who.GlobalBasis = d.Rest;
		var floor = GooFx.Ground( controller, d.Who.GlobalPosition ).Y + 0.1f;
		if ( d.Who.GlobalPosition.Y < floor ) d.Who.GlobalPosition = d.Who.GlobalPosition with { Y = floor };
		d.Who.Pull( Vector3.Zero );
	}

	void DropDragged() { foreach ( var d in dragged ) Release( d ); dragged.Clear(); bumped.Clear(); slamPrev = Vector3.Zero; }

	/// <summary> The slam's wake: drops and bubbles torn off behind it, rushing up past the view. </summary>
	void SlamTrail( float dt )
	{
		var pos = controller.GlobalPosition;
		for ( var i = 0; i < 2; i++ )
		{
			var side = Rng.OnSphere().Flat().SafeNormal() * Rng.Float( 0.7f, 1.6f );
			GooDroplet.Spawn( pos + Vector3.Up * Rng.Float( 0f, 1.6f ) + side, -slamDir * Rng.Float( 2f, 6f ), i == 0 ? GooFx.Grape : GooFx.Magenta, Rng.Float( 1f, 2f ), 0.7f );
			GpuFx.Bubble( pos + slamDir * 1.5f + side * 1.3f, Rng.Float( 0.03f, 0.08f ), 0f, 0.6f );
		}
	}

	/// <summary> Never left in the sand: feet under the sea floor (not far under, where Davey's locker and the stomach are) come up onto it. </summary>
	void UnburyFeet()
	{
		var p = controller.GlobalPosition;
		var ground = SeaTerrain.HeightAt( p.X, p.Z );
		if ( p.Y > ground - 0.1f || p.Y < ground - 4f ) return;
		// Only the sea floor's own skin over us (a ray down through it from just above), not a deck or a roof.
		var tr = Trace.Ray( controller, p with { Y = ground + 0.6f }, p with { Y = ground - 0.5f }, Layers.World );
		if ( !tr.Hit || tr.HitPosition.Y < p.Y + 0.1f ) return;
		controller.GlobalPosition = p with { Y = tr.HitPosition.Y + 0.05f };
		controller.Velocity = Vector3.Zero;
	}

	/// <summary> The way the slam wants to go: at the ground where you look if you look down enough, else straight down. </summary>
	Vector3 SlamWant()
	{
		var look = controller.Camera is { } cam ? -cam.GlobalBasis.Z : controller.EyeAngles.Forward;
		if ( look.Y > -0.25f ) return (Vector3.Down * 3f + look.Flat() * 0.6f).Normalized();
		var eye = controller.Camera?.GlobalPosition ?? controller.GlobalPosition + Vector3.Up * 1.6f;
		var tr = Trace.Ray( controller, eye, eye + look * 60f, Layers.World );
		var aim = tr.Hit ? tr.HitPosition : eye + look * 60f;
		var dir = (aim - controller.GlobalPosition).SafeNormal();
		return dir.Y < -0.2f ? dir : look.Normalized();
	}

	/// <summary> Where the slam lands as things stand: a ring on the ground (only on this robot's own screen). </summary>
	void ShowSplatMark()
	{
		if ( controller.IsRemote ) return;
		var dir = slamming ? slamDir : SlamWant();
		var from = controller.GlobalPosition + Vector3.Up * 0.3f;
		var tr = Trace.Ray( controller, from, from + dir * 80f, Layers.World );
		var at = tr.Hit ? tr.HitPosition : GooFx.Ground( controller, from + dir * Math.Max( 1f, from.Y - SeaTerrain.HeightAt( from.X, from.Z ) ) );
		if ( splatMark is null || !IsInstanceValid( splatMark ) )
		{
			var m = new StandardMaterial3D { AlbedoColor = GooFx.Magenta with { A = 0.8f }, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				EmissionEnabled = true, Emission = GooFx.Magenta, EmissionEnergyMultiplier = 3f, CullMode = BaseMaterial3D.CullModeEnum.Disabled, DisableFog = true, NoDepthTest = true };
			m.SetMeta( "no_caustics", true );
			splatMark = new MeshInstance3D { Name = "Splat Mark", Mesh = new TorusMesh { InnerRadius = 0.88f, OuterRadius = 1f, Rings = 40, RingSegments = 4 }, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			GetTree().CurrentScene.AddChild( splatMark );
		}
		splatMark.Visible = true;
		var r = GooFx.SplatRadius * Bounce * (1f + 0.06f * MathF.Sin( (float)Clock.Now * 12f ));
		var up = tr.Hit && tr.Normal.Y > 0.3f ? tr.Normal : Vector3.Up;
		var side = up.Cross( Vector3.Forward ).LengthSquared() > 0.01f ? up.Cross( Vector3.Forward ).Normalized() : Vector3.Right;
		splatMark.GlobalTransform = new Transform3D( new Basis( side, up, side.Cross( up ) ) * Basis.FromScale( new Vector3( r, 0.3f, r ) ), at + up * 0.08f );
	}

	void HideSplatMark() { if ( splatMark is not null && IsInstanceValid( splatMark ) ) splatMark.Visible = false; }
}
