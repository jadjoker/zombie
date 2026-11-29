using System;
using Godot;

/// <summary>
/// The Kraken's death for any boss (user's ask): the body swells and shudders with goo squirting from its seams, then it
/// bursts. Lumps, ropes of gut and pieces that burst again fly out, goo blasts everywhere, a mist hangs where it stood,
/// streaks and a pool splat the sea bed, goo rains down for a while, players near are shaken and splattered, and time
/// slows for a beat. <see cref="Swell"/> runs the build-up on the boss's look and then calls back;
/// <see cref="Explode"/> is the burst itself.
/// </summary>
public partial class BossBurst : Node
{
	public sealed class Look
	{
		public Color Goo = new( 0.3f, 0.95f, 0.3f );
		public Color[] Flesh = { new( 0.75f, 0.3f, 0.35f ), new( 0.85f, 0.45f, 0.5f ) };
		public GibRecipe Gibs;
		/// <summary> About how big the boss is in metres (1 for a 3 m boss): spreads, counts and speeds scale with it. </summary>
		public float Size = 1f;
		/// <summary> Gooey bosses get ropes of gut; a ghost or a shell gets fewer. </summary>
		public int Guts = 4;
		/// <summary> Gives the goo a fresh colour for each spray (MC-51's rainbow). </summary>
		public Func<Color> GooEach;
		public Color PickGoo() => GooEach?.Invoke() ?? Goo;
	}

	public const float SwellSeconds = 0.8f;

	Node3D visual;
	Func<Vector3> centre;
	Look look;
	Action burst;
	Vector3 baseScale, basePosition;
	float time, sinceSpurt;
	bool done;

	/// <summary> Swells and shakes <paramref name="visual"/> for <see cref="SwellSeconds"/>, then calls <paramref name="then"/>. Added under <paramref name="owner"/>. </summary>
	public static BossBurst Swell( Node owner, Node3D visual, Func<Vector3> centre, Look look, Action then )
	{
		var swell = new BossBurst { Name = "Boss Burst", visual = visual, centre = centre, look = look, burst = then };
		if ( visual is not null && IsInstanceValid( visual ) ) { swell.baseScale = visual.Scale; swell.basePosition = visual.Position; }
		owner.AddChild( swell );
		return swell;
	}

	public override void _Process( double delta )
	{
		if ( done ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		time += dt;
		var t = MathX.Clamp( time / SwellSeconds, 0f, 1f );
		var gore = GoreSystem.Get( this );
		if ( visual is not null && IsInstanceValid( visual ) )
		{
			// It bulges unevenly, as if something inside is pushing out.
			var s = t * t;
			visual.Scale = baseScale * new Vector3( 1f + 0.22f * s + MathF.Sin( time * 37f ) * 0.04f * t, 1f + 0.14f * s + MathF.Sin( time * 29f ) * 0.04f * t, 1f + 0.22f * s + MathF.Sin( time * 43f ) * 0.04f * t );
			visual.Position = basePosition + (visual.GetParent() is Node3D p ? p.GlobalBasis.Inverse() : Basis.Identity) * Rng.InSphere( 0.14f * t * look.Size );
		}
		sinceSpurt += dt;
		if ( sinceSpurt > 0.08f && centre?.Invoke() is { } at )
		{
			sinceSpurt = 0f;
			// Seams split and squirt before it goes.
			var seam = at + Rng.OnSphere() * 1.1f * look.Size;
			gore?.GooBurst( seam, seam - at, look.PickGoo(), 8, 380f, 2.5f * look.Size );
			if ( look.Gibs is not null && Rng.Float() < 0.4f ) GibKit.Chips( look.Gibs, seam, (seam - at).SafeNormal(), -(seam - at).SafeNormal(), 0.2f * look.Size, 1, 1.6f );
			foreach ( var player in PlayerSurvivor.All )
				if ( player.RealPosition.DistanceTo( at ) < 35f ) player.Juice?.Shake( 0.2f );
		}
		if ( t >= 1f )
		{
			done = true;
			if ( visual is not null && IsInstanceValid( visual ) ) { visual.Scale = baseScale; visual.Position = basePosition; }
			burst?.Invoke();
			if ( IsInstanceValid( this ) ) QueueFree();
		}
	}

	/// <summary> For tests: loose pieces the last burst threw. </summary>
	public static int LastPieces { get; private set; }
	public static int Bursts { get; private set; }

	/// <summary> The burst itself, at <paramref name="core"/>. <paramref name="ground"/> is where the boss stood (for the pool and streaks). </summary>
	public static void Explode( Node context, Vector3 core, Vector3 ground, Vector3 away, Look look, string name )
	{
		var gore = GoreSystem.Get( context );
		if ( gore is null || context.GetTree()?.CurrentScene is not { } scene ) return;
		var size = look.Size;
		var root = MathF.Sqrt( size );
		gore.MaxGibs = Math.Max( gore.MaxGibs, 280 );
		var pieces = 0;
		away = away.SafeNormal();

		// Lumps of it, thrown wide, and a few that burst again in the air.
		if ( look.Gibs is not null )
		{
			GibKit.Burst( look.Gibs, core, Vector3.Up, 0.5f * root, 26, 3f );
			GibKit.Burst( look.Gibs, core, away + Vector3.Up * 0.3f, 0.4f * root, 12, 2.5f );
			pieces += 38;
			for ( var i = 0; i < 5; i++ )
				CreatureGore.Overkill( core + Rng.InSphere( 1.2f * size ), Rng.InSphere( 1f ) + Vector3.Up * 0.4f, look.Flesh[i % look.Flesh.Length], look.PickGoo(), 2.4f * root, look.Gibs );
		}
		for ( var i = 0; i < 10; i++ )
		{
			var lump = gore.ThrowBlob( core + Rng.InSphere( 1.2f * size ), Rng.OnSphere() + Vector3.Up * 0.5f, look.Flesh[i % look.Flesh.Length], look.PickGoo(), Rng.Float( 4f, 9f ) * root );
			if ( lump is null ) continue;
			lump.LinearVelocity *= Rng.Float( 2.5f, 4.5f );
			pieces++;
			if ( look.Gibs is not null && Rng.Float() < 0.5f ) PopLater( lump, look, Rng.Float( 0.35f, 1.1f ) );
		}

		// Ropes of gut: links pinned end to end, so they whip as they fly and drape where they land.
		for ( var rope = 0; rope < look.Guts; rope++ )
		{
			var start = core + Rng.InSphere( 0.8f * size );
			var along = (Rng.OnSphere() + Vector3.Up * 0.3f).Normalized();
			var throwIt = (Rng.OnSphere() + Vector3.Up * 0.7f).Normalized() * Rng.Float( 8f, 17f );
			var color = look.Flesh[rope % look.Flesh.Length];
			Gib previous = null;
			var links = Rng.Int( 6, 9 );
			for ( var i = 0; i < links; i++ )
			{
				var link = new Node3D { Name = $"{name} Gut" };
				scene.AddChild( link );
				link.GlobalTransform = new Transform3D( Shapes.LookAt( along ), start + along * i * 0.42f * root );
				var fat = Rng.Float( 0.17f, 0.24f ) * root;
				link.AddChild( new MeshInstance3D { Mesh = Shapes.Sphere, Scale = new Vector3( fat * 2f, fat * 2f, 0.62f * root ), MaterialOverride = Shapes.Material( color ) } );
				var gib = Gib.Attach( link, gore, fat / U.In, 40f, 1.2f, throwIt + Rng.InSphere( 2.5f ), look.Goo );
				gib.AngularVelocity = Rng.InSphere( 3f );
				if ( previous is not null )
				{
					var joint = new PinJoint3D { Name = "Joint" };
					previous.AddChild( joint );
					joint.GlobalPosition = (previous.GlobalPosition + gib.GlobalPosition) * 0.5f;
					joint.NodeA = previous.GetPath();
					joint.NodeB = gib.GetPath();
				}
				previous = gib;
				pieces++;
			}
		}
		LastPieces = pieces;
		Bursts++;

		// Goo everywhere: a blast of it, a mist, streaks out across the sea bed, and a pool where it stood.
		for ( var i = 0; i < 18; i++ ) gore.GooBurst( core, Rng.OnSphere() + Vector3.Up * 0.4f, i % 3 == 0 ? look.Flesh[0] : look.PickGoo(), 12, 640f, Rng.Float( 4f, 9f ) * root );
		Mist( scene, core, look.Goo, size );
		for ( var i = 0; i < 20; i++ )
		{
			var angle = i / 20f * MathF.Tau + Rng.Float( -0.15f, 0.15f );
			gore.GooSpray( core, new Vector3( MathF.Cos( angle ), -0.2f, MathF.Sin( angle ) ), 2, look.PickGoo(), 720f, 2.5f, 5f, sag: 0.35f );
			var reach = new Vector3( MathF.Cos( angle ), 0f, MathF.Sin( angle ) ) * Rng.Float( 4f, 15f ) * root;
			if ( gore.TraceWorld( ground + reach + Vector3.Up * 3f, ground + reach + Vector3.Down * 6f ) is { } spot )
				gore.GooSplat( spot.Position, spot.Normal, Rng.Float( 2.5f, 6f ), look.PickGoo() );
		}
		if ( gore.TraceWorld( core, core + Vector3.Down * 14f * root ) is { } floor ) gore.GooSplat( floor.Position, floor.Normal, 10f * root, look.Goo );
		for ( var i = 0; i < 50; i++ ) WaterBubble.Create( core + Rng.InSphere( 3f * size ), Rng.Float( 0.4f, 1.4f ), 0f, Rng.Float( 0.6f, 1.6f ) );
		scene.AddChild( new GooRain { Name = $"{name} Goo Rain", At = core, Look = look } );

		gore.Squelch( core, 1.6f, 0.55f );
		Sfx.Play( "kraken_burst", core, 1f );
		Sfx.Play( "gib", core, 1f, 0.5f );
		foreach ( var player in PlayerSurvivor.All )
		{
			var distance = player.RealPosition.DistanceTo( core );
			if ( distance > 50f ) continue;
			player.Juice?.Shake( 1f - distance / 70f );
			if ( distance < 26f ) player.Afflictions?.Splattered( look.Goo, distance < 12f ? 10 : 5 );
		}
		// A beat of slow motion to take it in (left alone if the dev menu has changed the speed, and in tests).
		if ( Engine.TimeScale == 1.0 && !AutoTest.Requested )
		{
			Engine.TimeScale = 0.3;
			context.GetTree().CreateTimer( 0.4, true, false, true ).Timeout += () => { if ( Engine.TimeScale == 0.3 ) Engine.TimeScale = 1.0; };
		}
		if ( AutoTest.Requested ) GD.Print( $"[autotest] {name} burst like the Kraken ({pieces} pieces)" );
	}

	/// <summary> A thrown piece bursts again after a moment: goo, and smaller lumps carrying on the way it was going. </summary>
	static void PopLater( Gib gib, Look look, float seconds )
	{
		gib.GetTree().CreateTimer( seconds ).Timeout += () =>
		{
			if ( !IsInstanceValid( gib ) || gib.IsFading ) return;
			var going = gib.LinearVelocity;
			GibKit.Burst( look.Gibs, gib.GlobalPosition, going.SafeNormal(), 0.25f, 3, MathX.Clamp( going.Length() / 5f, 0.6f, 2f ) );
			gib.Pulverize( gib.GlobalPosition, going.SafeNormal() );
		};
	}

	/// <summary> A cloud of fine goo hanging in the water where it burst. </summary>
	static void Mist( Node scene, Vector3 at, Color goo, float size )
	{
		var material = new StandardMaterial3D { AlbedoColor = new Color( goo.R, goo.G, goo.B, 0.75f ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
		var fade = new Gradient();
		fade.SetColor( 0, Colors.White );
		fade.SetColor( 1, new Color( 1f, 1f, 1f, 0f ) );
		var mist = new CpuParticles3D
		{
			Name = "Boss Mist",
			Mesh = new SphereMesh { Radius = 0.09f, Height = 0.18f, RadialSegments = 6, Rings = 3, Material = material },
			Amount = 160,
			Lifetime = 2.2f,
			OneShot = true,
			Explosiveness = 1f,
			EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
			EmissionSphereRadius = 1.5f * size,
			Direction = Vector3.Up,
			Spread = 180f,
			InitialVelocityMin = 5f,
			InitialVelocityMax = 22f,
			Gravity = new Vector3( 0f, -2.5f, 0f ),
			DampingMin = 3f,
			DampingMax = 5f,
			ScaleAmountMin = 0.6f,
			ScaleAmountMax = 2.2f,
			ColorRamp = fade,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		scene.AddChild( mist );
		mist.GlobalPosition = at;
		mist.Emitting = true;
		Fx.Expire( mist, 3.5f );
	}

	/// <summary> Goo and bits rain down round where it burst for a couple of seconds. </summary>
	partial class GooRain : Node
	{
		public Vector3 At;
		public Look Look;
		float age;

		public override void _Process( double delta )
		{
			age += (float)delta;
			if ( age > 2.6f ) { QueueFree(); return; }
			var spread = 15f * MathF.Sqrt( Look.Size );
			for ( var i = 0; i < 2; i++ )
			{
				var over = At + Rng.InSphere( spread ).Flat() + Vector3.Up * Rng.Float( 5f, 10f );
				GooDroplet.Spawn( over, Vector3.Down * Rng.Float( 4f, 9f ) + Rng.InSphere( 1.5f ), Rng.Float() < 0.2f ? Look.Flesh[0] : Look.PickGoo(), Rng.Float( 2f, 4.5f ), 2.5f );
			}
		}
	}
}
