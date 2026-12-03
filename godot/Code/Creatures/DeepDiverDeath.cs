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

	/// <summary> Dead: the beats of its death, ending in the burst. A beat that fails is skipped, never retried every frame
	/// (playtest: a shin shot off and since cleaned up threw in the kneel beat, and it shook on the sand forever). </summary>
	void Die( float dt )
	{
		if ( burst ) return;
		var d = DeadFor;
		try { DieBeats( d, dt ); }
		catch ( Exception e ) { GD.PushError( $"Deep Diver death beat at {d:0.00} s: {e.Message}" ); }
		lastDead = d;
		if ( d < DeathBurst ) return;
		burst = true;
		try { Burst(); }
		catch ( Exception e ) { GD.PushError( $"Deep Diver burst: {e.Message}" ); if ( IsInstanceValid( this ) ) QueueFree(); }
	}

	void DieBeats( float d, float dt )
	{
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
				var leg = legGone[s] == 2 ? thighs[s] : shins[s];
				if ( leg is null || !IsInstanceValid( leg ) ) continue;
				var knee = leg.GlobalPosition with { Y = ground };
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

/// <summary>
/// Fire on the Deep Diver (the shorted lamp, the ruptured tank, the wreckage): tongues of flame drawn by a shader on camera-
/// facing cards (a teardrop eaten away by rising noise: a white-yellow heart, orange, red edges, an alien green at the base),
/// a small warm light, smoke, embers and bubbles rising off it. It burns underwater (it is that kind of sea).
/// </summary>
public partial class DiverFlame : Node3D
{
	public const string FlameCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
instance uniform float heat = 1.0;
instance uniform float seed = 0.0;
uniform vec3 core : source_color = vec3(1.0, 0.85, 0.3);
uniform vec3 mid : source_color = vec3(1.0, 0.42, 0.05);
uniform vec3 edge : source_color = vec3(0.8, 0.12, 0.02);
uniform vec3 alien : source_color = vec3(0.3, 1.0, 0.75);
float h2( vec2 p ) { return fract( sin( dot( p, vec2( 127.1, 311.7 ) ) ) * 43758.5453 ); }
float n2( vec2 p ) { vec2 i = floor( p ); vec2 f = fract( p ); f = f * f * (3.0 - 2.0 * f);
	return mix( mix( h2( i ), h2( i + vec2( 1, 0 ) ), f.x ), mix( h2( i + vec2( 0, 1 ) ), h2( i + vec2( 1, 1 ) ), f.x ), f.y ); }
float fbm( vec2 p ) { float s = 0.0; float a = 0.5; for ( int i = 0; i < 4; i++ ) { s += a * n2( p ); p *= 2.03; a *= 0.5; } return s; }
void vertex()
{
	// Face the camera, turning only round the world's up.
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4( vec4( normalize( cross( vec3( 0.0, 1.0, 0.0 ), INV_VIEW_MATRIX[2].xyz ) ), 0.0 ), vec4( 0.0, 1.0, 0.0, 0.0 ), vec4( normalize( cross( INV_VIEW_MATRIX[0].xyz, vec3( 0.0, 1.0, 0.0 ) ) ), 0.0 ), MODEL_MATRIX[3] );
	MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4( vec4( length( MODEL_MATRIX[0].xyz ), 0.0, 0.0, 0.0 ), vec4( 0.0, length( MODEL_MATRIX[1].xyz ), 0.0, 0.0 ), vec4( 0.0, 0.0, length( MODEL_MATRIX[2].xyz ), 0.0 ), vec4( 0.0, 0.0, 0.0, 1.0 ) );
}
void fragment()
{
	float y = 1.0 - UV.y;
	float t = TIME * 1.7 + seed * 13.0;
	float n = fbm( vec2( UV.x * 3.0 + seed, y * 2.2 - t * 1.6 ) );
	float d = fbm( vec2( UV.x * 7.0 - seed, y * 5.0 - t * 3.2 ) );
	float x = (UV.x - 0.5) + (n - 0.5) * 0.6 * y;
	float width = 0.46 * pow( 1.0 - y, 0.55 ) * (0.85 + 0.25 * heat);
	float body = 1.0 - smoothstep( width * 0.3, width, abs( x ) );
	body *= smoothstep( 0.0, 0.08, y );
	// Licks: the rising noise eats the flame away from the top down.
	float f = clamp( body * (0.35 + d * 0.9) - y * (0.85 - 0.2 * heat) + (n - 0.5) * 0.5, 0.0, 1.0 ) * 2.2;
	f = clamp( f, 0.0, 1.0 );
	vec3 c = mix( edge, mid, smoothstep( 0.05, 0.4, f ) );
	c = mix( c, core, smoothstep( 0.7, 1.0, f ) * (1.0 - y) * 0.85 );
	c = mix( c, alien, smoothstep( 0.5, 1.0, f ) * smoothstep( 0.25, 0.0, y ) * 0.6 );
	ALBEDO = c;
	ALPHA = smoothstep( 0.02, 0.3, f );
}";
	readonly List<(MeshInstance3D Card, float Phase, Vector3 Base)> cards = new();
	OmniLight3D light;
	float size, flare;
	bool quiet;
	TimeSince sinceSmoke;
	static ShaderMaterial flameMat;

	/// <summary> Scales the whole flame (the Olympian Turtle's torch run, Greek fire dying down). </summary>
	public float Boost = 1f;

	/// <summary> A flame of <paramref name="count"/> cards. Quiet: no roar, smoke, embers or bubbles (a torch, Greek fire). </summary>
	public static DiverFlame On( Node3D parent, Vector3 local, float size, int count = 5, bool quiet = false )
	{
		var f = new DiverFlame { Name = "Diver Flame", size = size, quiet = quiet };
		parent.AddChild( f );
		f.Position = local;
		flameMat ??= new ShaderMaterial { Shader = ShaderPrep.Shared( FlameCode ) };
		// The local scale of the parent should not squash the flame: undo it.
		var s = parent.GlobalBasis.Scale;
		f.Scale = new Vector3( 1f / MathF.Max( 0.01f, s.X ), 1f / MathF.Max( 0.01f, s.Y ), 1f / MathF.Max( 0.01f, s.Z ) );
		for ( var i = 0; i < count; i++ )
		{
			var w = size * (i == 0 ? 1.4f : Rng.Float( 0.7f, 1.1f ));
			var h = w * Rng.Float( 1.4f, 1.8f );
			var card = new MeshInstance3D { Name = "Flame", Mesh = new QuadMesh { Size = new Vector2( w, h ), CenterOffset = new Vector3( 0f, h * 0.5f, 0f ) }, MaterialOverride = flameMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			f.AddChild( card );
			var at = i == 0 ? Vector3.Zero : Rng.InSphere( 0.35f * size ).Flat() + Vector3.Up * Rng.Float( -0.1f, 0.2f ) * size;
			card.Position = at;
			card.SetInstanceShaderParameter( "seed", Rng.Float( 0f, 10f ) );
			card.SetInstanceShaderParameter( "heat", 1f );
			f.cards.Add( (card, Rng.Float( 0f, 10f ), at) );
		}
		f.light = new OmniLight3D { LightColor = new Color( 1f, 0.55f, 0.2f ), LightEnergy = 0.5f * size, OmniRange = 2.6f * size, ShadowEnabled = false, Position = Vector3.Up * 0.8f * size };
		f.AddChild( f.light );
		if ( !quiet ) Sfx.Play( "flambe", f.GlobalPosition, 0.9f, 0.8f );
		return f;
	}

	/// <summary> A big burst of flame (the diver dying). </summary>
	public void Flare() => flare = 1f;

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		var t = (float)Clock.Now;
		flare = MathF.Max( 0f, flare - dt * 0.5f );
		var big = (1f + flare * 0.7f) * Boost;
		foreach ( var (card, phase, at) in cards )
		{
			var breathe = 1f + 0.12f * MathF.Sin( t * 5.3f + phase ) + 0.08f * MathF.Sin( t * 11.7f + phase * 2f );
			card.Scale = new Vector3( big, big * breathe, big );
			card.Position = at * big;
			card.SetInstanceShaderParameter( "heat", 0.7f + 0.3f * MathF.Sin( t * 7f + phase ) + flare );
		}
		light.LightEnergy = (0.5f + 0.15f * MathF.Sin( t * 17f ) + 0.1f * MathF.Sin( t * 7.3f )) * size * big;
		if ( !quiet && sinceSmoke > 0.12f )
		{
			sinceSmoke = 0f;
			var top = GlobalPosition + Vector3.Up * size * 1.8f * big;
			GpuFx.SandPuff( top, Vector3.Up * 1.6f + Rng.InSphere( 0.4f ), new Color( 0.1f, 0.1f, 0.11f ), Rng.Float( 20f, 34f ) * size, Rng.Float( 1.8f, 2.8f ) );
			for ( var e = 0; e < 2; e++ ) GooDroplet.Spawn( GlobalPosition + Rng.InSphere( 0.3f * size ) + Vector3.Up * 0.5f * size, Vector3.Up * Rng.Float( 2f, 4.5f ) + Rng.InSphere( 1f ), e == 0 ? new Color( 1f, 0.8f, 0.35f ) : new Color( 1f, 0.4f, 0.1f ), Rng.Float( 0.2f, 0.4f ), 0.7f );
			if ( Rng.Float() < 0.6f ) GpuFx.Bubble( top + Rng.InSphere( 0.3f ), Rng.Float( 0.05f, 0.14f ), 0f, Rng.Float( 0.8f, 1.6f ) );
		}
	}
}

/// <summary> A ball of fire that rolls out and burns away: lumpy shells drawn white-hot in the middle, orange, then dark red, fading. </summary>
public partial class DiverFireball : Node3D
{
	public const string FireballCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, fog_disabled, shadows_disabled;
instance uniform float life = 0.0;
instance uniform float seed = 0.0;
varying vec3 lp;
float h3( vec3 p ) { return fract( sin( dot( p, vec3( 127.1, 311.7, 74.7 ) ) ) * 43758.5453 ); }
float vnoise( vec3 p )
{
	vec3 i = floor( p ); vec3 f = fract( p ); f = f * f * (3.0 - 2.0 * f);
	return mix( mix( mix( h3( i ), h3( i + vec3(1,0,0) ), f.x ), mix( h3( i + vec3(0,1,0) ), h3( i + vec3(1,1,0) ), f.x ), f.y ),
	            mix( mix( h3( i + vec3(0,0,1) ), h3( i + vec3(1,0,1) ), f.x ), mix( h3( i + vec3(0,1,1) ), h3( i + vec3(1,1,1) ), f.x ), f.y ), f.z );
}
void vertex()
{
	lp = VERTEX;
	float n = vnoise( VERTEX * 3.0 + seed + vec3( 0.0, -TIME * 1.5, 0.0 ) );
	VERTEX += NORMAL * (n - 0.5) * 0.45;
}
void fragment()
{
	float n = vnoise( lp * 4.0 + seed + vec3( 0.0, -TIME * 2.0, 0.0 ) ) * 0.6 + vnoise( lp * 9.0 - seed ) * 0.4;
	float face = clamp( dot( NORMAL, VIEW ), 0.0, 1.0 );
	float heat = clamp( 1.15 - life * 1.4 + (n - 0.5) * 0.7, 0.0, 1.0 );
	vec3 c = mix( vec3( 0.3, 0.05, 0.02 ), vec3( 1.0, 0.42, 0.08 ), smoothstep( 0.1, 0.5, heat ) );
	c = mix( c, vec3( 1.0, 0.95, 0.75 ), smoothstep( 0.55, 0.95, heat * face ) );
	c = mix( c, vec3( 0.35, 1.0, 0.6 ), smoothstep( 0.8, 1.0, heat ) * 0.3 );
	float a = pow( face, 1.2 ) * (1.0 - smoothstep( 0.45, 1.0, life )) * (0.55 + n * 0.9);
	ALBEDO = c * a * 1.8;
	ALPHA = a;
}";
	static ShaderMaterial mat;
	readonly List<(MeshInstance3D Shell, float Grow)> shells = new();
	float radius, life, delay, age;
	OmniLight3D light;

	public static DiverFireball Spawn( Node parent, Vector3 at, float radius, float life, float delay = 0f )
	{
		mat ??= new ShaderMaterial { Shader = ShaderPrep.Shared( FireballCode ) };
		var f = new DiverFireball { Name = "Diver Fireball", radius = radius, life = life, delay = delay };
		parent.AddChild( f );
		f.GlobalPosition = at;
		var mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 24, Rings = 12 };
		for ( var i = 0; i < 3; i++ )
		{
			var shell = new MeshInstance3D { Name = "Fire Shell", Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
			f.AddChild( shell );
			shell.Position = Rng.InSphere( radius * 0.15f );
			shell.SetInstanceShaderParameter( "seed", Rng.Float( 0f, 20f ) );
			f.shells.Add( (shell, Rng.Float( 0.65f, 1f )) );
		}
		f.light = new OmniLight3D { LightColor = new Color( 1f, 0.6f, 0.25f ), LightEnergy = 0f, OmniRange = radius * 3f, ShadowEnabled = false };
		f.AddChild( f.light );
		return f;
	}

	public override void _Process( double delta )
	{
		age += (float)delta;
		var t = (age - delay) / life;
		if ( t < 0f ) return;
		if ( t >= 1f ) { QueueFree(); return; }
		var grow = 1f - MathF.Pow( 1f - t, 3f );
		foreach ( var (shell, g) in shells )
		{
			shell.Visible = true;
			shell.Scale = Vector3.One * MathF.Max( 0.05f, radius * g * (0.25f + 0.75f * grow) );
			shell.SetInstanceShaderParameter( "life", t );
		}
		// It rises as it burns.
		Position += Vector3.Up * radius * 0.25f * (float)delta;
		light.LightEnergy = 6f * (1f - t) * (1f - t) * MathF.Sqrt( radius );
		if ( Rng.Float() < 0.5f ) GpuFx.SandPuff( GlobalPosition + Rng.OnSphere() * radius * grow * 0.8f, Vector3.Up * 2f + Rng.InSphere( 1.5f ), new Color( 0.08f, 0.07f, 0.07f ), Rng.Float( 40f, 70f ) * radius / 6f, Rng.Float( 2f, 3.2f ) );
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
