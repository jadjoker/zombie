using Godot;

/// <summary>
/// The Deep Diver's death (user's ask: a heavily upgraded gore ending). It rears back and clutches its helmet, staggers, drops
/// to its knees (the sand bursts under them) and slumps; then the thing inside swells the suit: seams split one after another
/// spurting goo, bolts ping off, the glass cracks and glows, the tank blows in a burst of air. Then it bursts: a white flash and a
/// great ball of air, a shock ring over the sand, the helmet blown high with the eye showing in it, and the suit itself in
/// pieces (arms with the net, legs, boots, the corselet, the hips) flung out as sinking wreckage that spurts, arcs and glows, the
/// specimens loose, the alien inside as gore (<see cref="BossBurst.Explode"/>: lumps, gut ropes, goo rain, slow motion), and
/// hot slag glowing on the sand under a column of silt and bubbles. The beats are <see cref="DeathRear"/> and the rest.
/// </summary>
public partial class DeepDiver
{
	bool burst;
	float lastDead = -1f;
	int seamsOut;
	TimeSince sinceSeam;

	bool Beat( float at ) => lastDead < at && DeadFor >= at;

	/// <summary> Dead: the beats of its death, ending in the burst. </summary>
	void Die( float dt )
	{
		if ( burst ) return;
		var d = DeadFor;
		var scene = GetTree().CurrentScene;
		if ( Rng.Float() < 0.6f ) GpuFx.Bubble( PortholeAt + Rng.InSphere( 1f ), Rng.Float( 0.1f, 0.3f ), 0f, Rng.Float( 1f, 2f ) );
		// Reeling, it staggers back a few steps.
		if ( d > DeathRear && d < DeathClutch )
		{
			var next = Sculpt.InBounds( GlobalPosition - Forward * 1.2f * dt );
			GlobalPosition = next with { Y = GroundAt( next ) };
		}
		if ( Beat( 0.01f ) )
		{
			foreach ( var f in fires ) if ( IsInstanceValid( f ) ) f.Flare();
			foreach ( var h in holes ) if ( IsInstanceValid( h.At ) ) gore?.GooBurst( h.At.GlobalPosition, h.At.GlobalBasis.Y, BloodRed, 6, 500f, 0.68f );
		}
		if ( Beat( DeathRear ) ) { Sfx.Play( "stomach_gurgle", PortholeAt, 1.6f, 0.55f ); Sfx.Play( "diver_hiss", PortholeAt, 1.2f, 0.7f ); }
		if ( Beat( DeathKneel ) )
		{
			// The knees hit the sand.
			for ( var s = 0; s < 2; s++ )
			{
				var knee = shins[s].GlobalPosition with { Y = ground };
				SeaStir.Blast( knee, 1f );
				SeaStir.SiltRing( knee, 1.6f );
				for ( var i = 0; i < 8; i++ ) GpuFx.SandPuff( knee + Rng.InSphere( 1.2f ).Flat(), Rng.InSphere( 2f ) + Vector3.Up * 3f, new Color( 0.55f, 0.52f, 0.42f ), Rng.Float( 30f, 50f ), Rng.Float( 1.5f, 2.5f ) );
			}
			Sfx.Play( "kraken_slam", GlobalPosition, 1.4f, 0.65f );
			Sfx.Play( "hull_groan", ChestAt, 1.4f, 0.5f );
			ShakeNear( ChestAt, 0.5f, 40f );
		}
		// Swelling: the seams split one after another, bolts ping off, the glass cracks.
		if ( d >= DeathSlump && seamsOut < 9 && sinceSeam > 0.2f )
		{
			sinceSeam = 0f;
			Seam( seamsOut++ );
		}
		if ( Beat( DeathSlump + 0.3f ) ) Crack( 4 );
		if ( Beat( DeathSlump + 0.9f ) ) TankBlows();
		if ( Beat( DeathSlump + 1.3f ) ) Crack( 5 );
		if ( Beat( DeathBurst - 0.35f ) ) { Sfx.Play( "diver_hiss", PortholeAt, 1.6f, 1.4f ); Sfx.Play( "queen_charge", PortholeAt, 1f, 0.6f ); }
		lastDead = d;
		if ( d < DeathBurst ) return;
		burst = true;
		Burst();
	}

	static void ShakeNear( Vector3 at, float amount, float reach )
	{
		foreach ( var p in PlayerSurvivor.All )
		{
			var dist = p.RealPosition.DistanceTo( at );
			if ( p.IsAlive && dist < reach ) p.Juice?.Shake( amount * (1f - dist / reach) );
		}
	}

	/// <summary> A seam of the suit splits under the swelling, spurting goo. </summary>
	void Seam( int i )
	{
		var (on, local, dir) = (i % 9) switch
		{
			0 => (chest, new Vector3( -3f, 1.3f, -0.4f ), new Vector3( -1f, 0.2f, -0.3f )),
			1 => (chest, new Vector3( 3f, 1.3f, -0.4f ), new Vector3( 1f, 0.2f, -0.3f )),
			2 => (body, new Vector3( 0.4f, HipY + 0.3f, -2.2f ), new Vector3( 0.2f, 0f, -1f )),
			3 => (thighs[0], new Vector3( 0f, -1f, -1.3f ), new Vector3( -0.2f, 0f, -1f )),
			4 => (chest, new Vector3( 0f, 3.5f, -2.4f ), new Vector3( 0f, 0.5f, -1f )),
			5 => (thighs[1], new Vector3( 0f, -1.5f, -1.3f ), new Vector3( 0.2f, 0f, -1f )),
			6 => (elbows[0], new Vector3( 0f, -0.6f, -1f ), new Vector3( -0.3f, 0f, -1f )),
			7 => (chest, new Vector3( -1.2f, -1.6f, -2.7f ), new Vector3( -0.2f, -0.2f, -1f )),
			_ => (elbows[1], new Vector3( 0f, -0.6f, -1f ), new Vector3( 0.3f, 0f, -1f )),
		};
		if ( on is null || !IsInstanceValid( on ) || !IsAncestorOf( on ) ) return;
		var at = on.ToGlobal( local );
		var outward = (on.GlobalBasis.Orthonormalized() * dir).Normalized();
		Jet( on, at, outward, 3.5f, 2.6f );
		gore?.GooBurst( at, outward, BloodRed, 26, 560f, 0.68f );
		GibKit.Chips( Gibs, at, outward, -outward, 0.25f, 2, 1.4f );
		if ( i % 2 == 0 ) PopBolts( 3 );
		Sfx.Play( "hull_groan", at, 0.9f, 1.2f + 0.08f * i );
		Sfx.Play( "gib", at, 0.8f, 0.7f );
		ShakeNear( at, 0.2f, 35f );
	}

	/// <summary> A spurting jet of goo pinned on a piece, pointing out of it. </summary>
	void Jet( Node3D on, Vector3 at, Vector3 outward, float life, float strength )
	{
		var jet = new GooJet { Size = 0.4f, Color = BloodRed, Lifetime = life, Strength = strength };
		on.AddChild( jet );
		var up = MathF.Abs( outward.Y ) > 0.95f ? Forward : Vector3.Up;
		jet.GlobalTransform = new Transform3D( Basis.LookingAt( outward, up ), at );
	}

	/// <summary> The tank goes up as it swells: a burst of air off its back, the tank torn off roaring. </summary>
	void TankBlows()
	{
		var tank = chest?.GetNodeOrNull<Node3D>( "Tank" );
		if ( tank is null || !IsInstanceValid( tank ) ) return;
		var at = tank.GlobalPosition;
		DiverAirBurst.Spawn( GetTree().CurrentScene, at - Forward * 1.5f, 6f, 1.1f );
		AlienBlast.Spawn( GetTree().CurrentScene, at, 1f );
		Sfx.Play( "missile_boom", at, 1.5f, 0.6f );
		ShakeNear( at, 0.6f, 45f );
		var g = Detach( tank, (-Forward * 9f + Vector3.Up * 12f + Rng.InSphere( 2f )), 1.4f, 30f, GibKind.Armour );
		if ( g is not null ) DiverVent.On( tank, new Vector3( 0f, 1.5f, 0f ), 1.8f, DiverVent.Kind.Air, Vector3.Up ).Flare();
		Jet( chest, chest.ToGlobal( new Vector3( 0f, 0.4f, 2.6f ) ), -Forward, 3.5f, 2f );
	}

	/// <summary> A piece of its build made a loose gib where it is (TopLevel limbs included). </summary>
	Gib Detach( Node3D piece, Vector3 velocity, float radius, float mass, GibKind stuff )
	{
		if ( piece is null || !IsInstanceValid( piece ) || !IsAncestorOf( piece ) ) return null;
		var at = piece.GlobalTransform;
		if ( piece.TopLevel ) { piece.TopLevel = false; piece.GlobalTransform = at; }
		foreach ( var part in piece.FindChildren( "*", "StaticBody3D", true, false ).OfType<CreaturePart>().ToList() ) part.QueueFree();
		var holder = new Node3D { Name = "Diver Wreck" };
		GetTree().CurrentScene.AddChild( holder );
		holder.GlobalPosition = at.Origin;
		piece.Reparent( holder, true );
		var g = Gib.Attach( holder, gore, radius / U.In, 600f, mass, velocity, BloodRed );
		g.Stuff = stuff;
		g.AngularVelocity = Rng.InSphere( 2.5f );
		return g;
	}

	/// <summary> The burst: flash, air burst, shock ring, the helmet blown high, the suit in pieces, the alien inside as gore. </summary>
	void Burst()
	{
		var scene = GetTree().CurrentScene;
		var centre = ChestAt;
		var floor = centre with { Y = ground };
		// Light and air.
		var flash = new OmniLight3D { Name = "Diver Flash", LightColor = new Color( 0.85f, 0.95f, 1f ), LightEnergy = 30f, OmniRange = 60f, ShadowEnabled = false };
		scene.AddChild( flash );
		flash.GlobalPosition = centre + Vector3.Up * 2f;
		var fade = flash.CreateTween();
		fade.TweenProperty( flash, "light_energy", 0f, 0.9f ).SetEase( Tween.EaseType.Out ).SetTrans( Tween.TransitionType.Expo );
		fade.TweenCallback( Callable.From( flash.QueueFree ) );
		DiverAirBurst.Spawn( scene, centre, 11f, 1.5f );
		for ( var i = 0; i < 4; i++ ) DiverAirBurst.Spawn( scene, centre + Rng.InSphere( 5f ) + Vector3.Up * 2f, Rng.Float( 4f, 7f ), Rng.Float( 0.9f, 1.4f ), Rng.Float( 0.05f, 0.35f ) );
		AlienBlast.Spawn( scene, centre, 2.4f );
		AlienBlast.Spawn( scene, floor + Vector3.Up, 1.6f );
		ShockRing.Send( scene, floor, 28f, 45f, 0f, 0f, null, sand: true );
		SeaStir.Blast( floor, 3f );
		SeaStir.SiltRing( floor, 4f );
		for ( var i = 0; i < 24; i++ )
		{
			var a = i / 24f * MathF.Tau;
			var o = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			GpuFx.SandPuff( floor + o * Rng.Float( 2f, 6f ), o * Rng.Float( 8f, 16f ) + Vector3.Up * Rng.Float( 1f, 4f ), new Color( 0.55f, 0.52f, 0.42f ), Rng.Float( 50f, 90f ), Rng.Float( 2f, 3.5f ) );
		}
		Sfx.Play( "missile_boom", centre, 2f, 0.45f );
		Sfx.Play( "missile_boom", centre, 1.6f, 0.7f );
		Sfx.Play( "shield_break", PortholeAt, 1.6f, 0.6f );
		Sfx.Play( "hull_groan", centre, 1.8f, 0.4f );

		// The helmet, blown high, the eye bared in it.
		if ( !GlassGone ) { GlassGone = true; BreakGlass(); }
		BlowHelmet();

		// The suit in pieces.
		Vector3 Away( Node3D n, float speed, float up ) => ((n.GlobalPosition - centre).Flat().SafeNormal() + Rng.InSphere( 0.3f )).SafeNormal() * speed + Vector3.Up * up;
		var tank = chest?.GetNodeOrNull<Node3D>( "Tank" );
		if ( tank is not null ) Detach( tank, Away( tank, 10f, 12f ), 1.4f, 30f, GibKind.Armour );
		for ( var s = 0; s < 2; s++ )
		{
			var arm = shoulders[s];
			if ( arm is not null && IsInstanceValid( arm ) )
			{
				var socket = arm.GlobalPosition;
				var g = Detach( arm, Away( arm, Rng.Float( 10f, 15f ), Rng.Float( 9f, 14f ) ), 1.3f, 40f, GibKind.Shell );
				if ( g is not null ) Jet( arm, socket, (socket - centre).SafeNormal(), 4f, 1.4f );
			}
			if ( thighs[s] is { } th && IsInstanceValid( th ) )
			{
				var hip = th.GlobalPosition;
				if ( Detach( th, Away( th, Rng.Float( 7f, 11f ), Rng.Float( 6f, 10f ) ), 1.3f, 50f, GibKind.Shell ) is not null ) Jet( th, hip, Vector3.Up, 3.5f, 1.4f );
			}
			if ( shins[s] is { } sh && IsInstanceValid( sh ) ) Detach( sh, Away( sh, Rng.Float( 5f, 8f ), Rng.Float( 4f, 7f ) ), 1.1f, 50f, GibKind.Shell );
			if ( boots[s] is { } b && IsInstanceValid( b ) ) Detach( b, Away( b, Rng.Float( 3f, 5f ), Rng.Float( 3f, 6f ) ), 1.2f, 120f, GibKind.Armour );
		}
		if ( chest is not null && IsInstanceValid( chest ) )
		{
			var top = chest.ToGlobal( new Vector3( 0f, 3.8f, 0f ) );
			var g = Detach( chest, Vector3.Up * 9f - Forward * 3f + Rng.InSphere( 2f ), 3f, 200f, GibKind.Armour );
			if ( g is not null )
			{
				Jet( chest, top, Vector3.Up, 4.5f, 2.4f );
				DiverVent.On( chest, new Vector3( 1.5f, 1.5f, -1f ), 2f, DiverVent.Kind.Hot ).Flare();
			}
		}
		if ( body is not null && IsInstanceValid( body ) )
		{
			// The specimens get loose first.
			foreach ( var spec in body.FindChildren( "Specimen", "", false, false ).OfType<MeshInstance3D>().Where( m => m.Visible ).ToList() ) Fling( spec, Rng.Float( 6f, 10f ) );
			Detach( body, Vector3.Up * 6f + Rng.InSphere( 2f ), 2.2f, 120f, GibKind.Shell );
		}

		// The alien inside, as gore, and the goo everywhere.
		var look = new BossBurst.Look { Goo = BloodRed, Flesh = new[] { new Color( 0.66f, 0.2f, 0.36f ), new Color( 0.5f, 0.3f, 0.25f ), Canvas }, Gibs = Gibs, Size = 2.6f, Guts = 7 };
		BossBurst.Explode( this, centre, floor, lastShotDirection, look, "Deep Diver" );

		// Hot slag left glowing on the sand under silt and bubbles.
		for ( var i = 0; i < 5; i++ )
		{
			var spot = floor + Rng.InSphere( 7f ).Flat();
			DiverSlag.Drop( scene, spot with { Y = Sculpt.GroundAt( spot ) is var gy && gy != float.MinValue ? gy + 0.4f : ground + 0.4f }, Rng.Float( 6f, 10f ), Rng.Float( 1.6f, 2.6f ), 0f, null );
		}
		var smoke = new DiverSmoke { Name = "Diver Smoke" };
		scene.AddChild( smoke );
		smoke.GlobalPosition = floor + Vector3.Up * 2f;
		QueueFree();
	}

	/// <summary> The helmet blows off high, spinning, trailing goo, arcs and bubbles. </summary>
	void BlowHelmet()
	{
		if ( helmet is null || !IsInstanceValid( helmet ) ) return;
		var neck = chest.ToGlobal( new Vector3( 0f, 3.9f, 0f ) );
		var g = Detach( helmet, (Forward * -0.3f + Vector3.Up + Rng.InSphere( 0.25f )).Normalized() * 22f, 1.6f, 60f, GibKind.Armour );
		if ( g is null ) return;
		helmet.GetParent<Node3D>().Name = "Diver Helmet";
		g.AngularVelocity = Rng.InSphere( 4f );
		DiverVent.On( helmet, new Vector3( 0f, 1.5f, 1.2f ), 1.6f, DiverVent.Kind.Short, Vector3.Up ).Flare();
		var jet = new GooJet { Size = 0.4f, Color = BloodRed, Lifetime = 3.5f, Strength = 2.2f };
		helmet.AddChild( jet );
		jet.GlobalTransform = new Transform3D( Basis.LookingAt( Vector3.Down, Forward ), helmet.ToGlobal( new Vector3( 0f, -2.4f, 0f ) ) );
		gore?.GooBurst( neck, Vector3.Up, BloodRed, 40, 620f, 0.68f );
		for ( var i = 0; i < 40; i++ ) GpuFx.Bubble( neck + Rng.InSphere( 1.5f ), Rng.Float( 0.15f, 0.4f ), Rng.Float( 0f, 0.5f ), Rng.Float( 1.2f, 2.6f ) );
		Sfx.Play( "shield_break", neck, 1.4f, 0.5f );
		foreach ( var f in fires ) if ( IsInstanceValid( f ) ) f.Flare();
	}
}

/// <summary> Where it burst: a column of silt and bubbles rising for a while. </summary>
public partial class DiverSmoke : Node3D
{
	float age;
	public override void _Process( double delta )
	{
		age += (float)delta;
		if ( age > 7f ) { QueueFree(); return; }
		var fade = 1f - age / 7f;
		if ( Rng.Float() < 0.7f * fade ) GpuFx.SandPuff( GlobalPosition + Rng.InSphere( 2.5f ).Flat(), Vector3.Up * Rng.Float( 2f, 4f ) + Rng.InSphere( 0.6f ), new Color( 0.55f, 0.6f, 0.6f, 0.5f ), Rng.Float( 50f, 90f ), Rng.Float( 2.5f, 4f ) );
		if ( Rng.Float() < 0.9f * fade ) GpuFx.Bubble( GlobalPosition + Rng.InSphere( 3f ).Flat(), Rng.Float( 0.15f, 0.45f ), 0f, Rng.Float( 1.5f, 3f ) );
	}
}
