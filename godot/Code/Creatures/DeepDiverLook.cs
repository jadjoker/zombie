using Godot;

/// <summary>
/// The Deep Diver's look and motion, built in code in metres (facing -Z, root on the ground, about 17 m to the top of the
/// helmet). A patched, barnacled canvas suit on two lead boots with brass toe caps; a brass corselet bolted round the
/// shoulders; a great brass helmet with one huge round porthole (smoked green glass; no face is ever shown) and two small
/// barred side ports; two ribbed air hoses from the back of the helmet to a riveted tank on its back; brass-cuffed mitts; a
/// belt of glowing specimen jars; a long net on a pole in its right hand. The legs step by two-bone reach so the boots plant on
/// the sand; arms and body follow springs posed per move.
/// </summary>
public partial class DeepDiver
{
	static readonly Color Canvas = new( 0.56f, 0.5f, 0.4f );
	static readonly Color CanvasDark = new( 0.42f, 0.37f, 0.3f );
	static readonly Color Brass = new( 0.8f, 0.58f, 0.24f );
	static readonly Color Patina = new( 0.32f, 0.6f, 0.5f );
	static readonly Color Lead = new( 0.24f, 0.25f, 0.28f );
	static readonly Color Goo = new( 0.45f, 1f, 0.5f );
	/// <summary> Its blood: red (user's ask, it is a man in there, technically). </summary>
	static readonly Color BloodRed = new( 0.72f, 0.04f, 0.05f );
	static readonly Color Rubber = new( 0.12f, 0.11f, 0.1f );

	const float HipY = 9.4f, Thigh = 4.4f, Shin = 4.2f, AnkleY = 0.85f, HipX = 1.6f;
	const float UpperArm = 4.2f, Forearm = 4.0f;
	/// <summary> The torso and everything on it are drawn at this size (a man's build, not a barrel); the helmet smaller again. </summary>
	const float ChestScale = 0.82f, HelmetScale = 0.72f;

	Node3D body, chest, helmet, eyeBall, glass, netPole, hoop;
	readonly Node3D[] shoulders = new Node3D[2], elbows = new Node3D[2], hands = new Node3D[2];
	readonly Node3D[] thighs = new Node3D[2], shins = new Node3D[2], boots = new Node3D[2];
	readonly List<MeshInstance3D>[] hoses = { new(), new() };
	readonly List<CreaturePart>[] hoseParts = { new(), new() };
	MeshInstance3D glassMesh;
	StandardMaterial3D glassPaint;
	Node3D face;
	StandardMaterial3D eyeGlow;
	OmniLight3D portLight;

	// Feet: where each boot is planted, and a step in progress.
	readonly Vector3[] foot = new Vector3[2], stepFrom = new Vector3[2], stepTo = new Vector3[2];
	readonly float[] stepT = { 1f, 1f };
	bool feetSet;
	/// <summary> Where the stomping boot comes down (set as the stomp starts). </summary>
	Vector3 stompPlant;


	public Vector3 PortholeAt => helmet is not null && IsInstanceValid( helmet ) ? helmet.ToGlobal( new Vector3( 0f, 0.1f, -3f ) ) : GlobalPosition + Vector3.Up * 15f;
	/// <summary> Which way the chest faces (where the first chunk comes off). </summary>
	public Vector3 ChestFront => chest is not null && IsInstanceValid( chest ) ? (chest.GlobalBasis * Vector3.Forward).Flat().SafeNormal() : Forward;
	public Vector3 ChestAt => chest is not null && IsInstanceValid( chest ) ? chest.GlobalPosition : GlobalPosition + Vector3.Up * 10f;
	public Vector3 HoopAt => hoop is not null && IsInstanceValid( hoop ) ? hoop.GlobalPosition : GlobalPosition + Forward * 10f;
	public Vector3 HandAt( int side ) => hands[side] is { } h && IsInstanceValid( h ) ? h.GlobalPosition : GlobalPosition + Vector3.Up * 8f;
	public Vector3 FootAt( int side ) => feetSet ? foot[side] : GlobalPosition + GlobalBasis.X * (side == 0 ? -HipX : HipX);
	/// <summary> The boot it stomps with: the right one. </summary>
	int StompFoot => legGone[1] == 0 ? 1 : 0;

	// ---- Paint: brass that tarnishes green in its creases and low down, and weathered canvas, grimier toward the boots ----

	const string BrassCode = @"
shader_type spatial;
render_mode diffuse_toon, specular_toon;
uniform vec3 brass : source_color = vec3(0.82, 0.6, 0.26);
uniform vec3 shine : source_color = vec3(1.0, 0.86, 0.5);
uniform vec3 patina : source_color = vec3(0.3, 0.62, 0.52);
uniform float patina_amount = 0.55;
uniform float wear = 0.0;
varying vec3 wp;
varying vec3 wn;
float h3( vec3 p ) { return fract( sin( dot( p, vec3( 127.1, 311.7, 74.7 ) ) ) * 43758.5453 ); }
float vnoise( vec3 p )
{
	vec3 i = floor( p ); vec3 f = fract( p ); f = f * f * (3.0 - 2.0 * f);
	return mix( mix( mix( h3( i ), h3( i + vec3(1,0,0) ), f.x ), mix( h3( i + vec3(0,1,0) ), h3( i + vec3(1,1,0) ), f.x ), f.y ),
	            mix( mix( h3( i + vec3(0,0,1) ), h3( i + vec3(1,0,1) ), f.x ), mix( h3( i + vec3(0,1,1) ), h3( i + vec3(1,1,1) ), f.x ), f.y ), f.z );
}
void vertex() { wp = (MODEL_MATRIX * vec4( VERTEX, 1.0 )).xyz; wn = normalize( (MODEL_MATRIX * vec4( NORMAL, 0.0 )).xyz ); }
void fragment()
{
	float n = vnoise( wp * 0.5 ) * 0.75 + vnoise( wp * 1.6 ) * 0.25;
	// Verdigris gathers where water sits: on undersides and in blotches.
	float g = smoothstep( 0.5, 0.75, n + (0.5 - 0.5 * wn.y) * 0.25 ) * patina_amount;
	float rim = pow( 1.0 - clamp( dot( NORMAL, VIEW ), 0.0, 1.0 ), 3.0 );
	vec3 metal = mix( brass, shine, smoothstep( 0.55, 0.9, vnoise( wp * 1.2 ) ) * 0.25 );
	vec3 c = mix( metal, patina, g );
	// Hurt, soot blackens it in spreading blotches and fine scratches catch the light.
	float soot = smoothstep( 0.72 - wear * 0.45, 0.8 - wear * 0.45, vnoise( wp * 0.9 + 11.0 ) * 0.7 + vnoise( wp * 3.1 ) * 0.3 ) * min( 1.0, wear * 3.0 );
	float scratch = (1.0 - smoothstep( 0.0, 0.02, abs( vnoise( vec3( wp.x * 6.0, wp.y * 0.8, wp.z * 6.0 ) ) - 0.5 ) )) * wear;
	c = mix( c, vec3( 0.06, 0.05, 0.04 ), soot * 0.8 );
	ALBEDO = c + shine * scratch * 0.5;
	METALLIC = mix( mix( 0.85, 0.05, g ), 0.1, soot );
	ROUGHNESS = mix( mix( 0.32, 0.85, g ), 0.95, soot );
	EMISSION = shine * rim * 0.12 * (1.0 - g) * (1.0 - soot);
}";

	const string CanvasCode = @"
shader_type spatial;
render_mode diffuse_toon, specular_disabled;
uniform vec3 cloth : source_color = vec3(0.56, 0.5, 0.4);
uniform vec3 grime : source_color = vec3(0.27, 0.23, 0.18);
uniform vec3 stain : source_color = vec3(0.35, 0.42, 0.3);
uniform float ground_y = 0.0;
uniform float wear = 0.0;
uniform vec3 goo : source_color = vec3(0.6, 0.04, 0.04);
varying vec3 wp;
float h3( vec3 p ) { return fract( sin( dot( p, vec3( 127.1, 311.7, 74.7 ) ) ) * 43758.5453 ); }
float vnoise( vec3 p )
{
	vec3 i = floor( p ); vec3 f = fract( p ); f = f * f * (3.0 - 2.0 * f);
	return mix( mix( mix( h3( i ), h3( i + vec3(1,0,0) ), f.x ), mix( h3( i + vec3(0,1,0) ), h3( i + vec3(1,1,0) ), f.x ), f.y ),
	            mix( mix( h3( i + vec3(0,0,1) ), h3( i + vec3(1,0,1) ), f.x ), mix( h3( i + vec3(0,1,1) ), h3( i + vec3(1,1,1) ), f.x ), f.y ), f.z );
}
void vertex() { wp = (MODEL_MATRIX * vec4( VERTEX, 1.0 )).xyz; }
void fragment()
{
	// A coarse weave, water stains, and silt rubbed into it from the boots up.
	float weave = (sin( wp.x * 18.0 + wp.z * 18.0 ) * sin( wp.y * 18.0 )) * 0.5 + 0.5;
	float blot = vnoise( wp * 0.3 );
	float up = wp.y - ground_y;
	float dirt = 1.0 - smoothstep( 0.5, 7.0, up );
	vec3 c = mix( cloth, stain, smoothstep( 0.35, 0.85, blot ) * 0.25 );
	c = mix( c, grime, dirt * 0.7 );
	c *= 0.96 + weave * 0.04;
	// Hurt, goo soaks through it in dark wet blotches that spread, faintly glowing at their edges, and burn marks.
	float soak = vnoise( wp * 0.7 + 7.0 ) * 0.75 + vnoise( wp * 2.6 ) * 0.25;
	float at = 0.8 - wear * 0.3;
	float wet = smoothstep( at, at + 0.03, soak ) * min( 1.0, wear * 4.0 );
	float edge = wet * (1.0 - smoothstep( at + 0.01, at + 0.025, soak ));
	c = mix( c, vec3( 0.13, 0.04, 0.03 ), wet * 0.7 );
	float burn = smoothstep( 0.8 - wear * 0.25, 0.84 - wear * 0.25, vnoise( wp * 1.3 + 31.0 ) ) * step( 0.3, wear );
	c = mix( c, vec3( 0.05, 0.04, 0.03 ), burn * 0.85 );
	ALBEDO = c;
	EMISSION = goo * edge * 0.08;
	ROUGHNESS = mix( 0.95, 0.6, wet );
}";

	ShaderMaterial canvasMat, canvasDarkMat, brassMat, brassCleanMat;
	static ShaderMaterial BrassPaint( float patina )
	{
		var m = new ShaderMaterial { Shader = ShaderPrep.Shared( BrassCode ) };
		m.SetShaderParameter( "patina_amount", patina );
		return m;
	}
	ShaderMaterial CanvasPaint( Color cloth )
	{
		var m = new ShaderMaterial { Shader = ShaderPrep.Shared( CanvasCode ) };
		m.SetShaderParameter( "cloth", cloth );
		return m;
	}

	/// <summary> A basis that turns +Y onto `along` (for folds and fingers). </summary>
	static Basis UpAlong( Vector3 along )
	{
		var y = along.Normalized();
		var x = y.Cross( MathF.Abs( y.Y ) < 0.95f ? Vector3.Up : Vector3.Right ).Normalized();
		return new Basis( x, y, x.Cross( y ) );
	}

	/// <summary> A baggy canvas sleeve from one point to another: one smooth piece that bunches into soft rolls (DiverKit). </summary>
	void Sleeve( Node3D on, Vector3 from, Vector3 to, float r0, float r1, int folds, Material cloth, Material fold )
	{
		var length = (to - from).Length();
		var seed = folds * 7 + (int)(r0 * 10f) + (int)(length * 3f);
		DiverKit.Along( on, DiverKit.Cached( $"sleeve {length:F2} {r0:F2} {r1:F2} {folds} {seed}", () => DiverKit.SleeveMesh( length, r0, r1, folds, seed ) ), from, to, cloth, "Sleeve" );
	}

	/// <summary> Sea life grown on the suit: barnacle clusters, a little anemone, a starfish. </summary>
	void Growth( Node3D on, Vector3 at, Vector3 normal, int kind )
	{
		var turn = UpAlong( normal );
		switch ( kind )
		{
			case 0:
				for ( var k = 0; k < 5; k++ )
				{
					var p = at + turn * new Vector3( Rng.Float( -0.5f, 0.5f ), 0f, Rng.Float( -0.5f, 0.5f ) );
					var r = Rng.Float( 0.16f, 0.3f );
					Sculpt.Cone( on, p, p + normal * r * 1.4f, r, barnacleMat, 7, "Barnacle" );
					SmoothKit.Ball( on, p + normal * r * 1.35f, Vector3.One * r * 0.7f, Sculpt.Paint( new Color( 0.3f, 0.28f, 0.24f ), 0.8f ), null, "Barnacle Hole" );
				}
				break;
			case 1:
				var stalk = Sculpt.Paint( new Color( 0.9f, 0.45f, 0.6f ), 0.6f );
				var tip = Sculpt.Glow( new Color( 1f, 0.55f, 0.85f ), 1.4f );
				DiverKit.Band( on, at, at + normal * 0.45f, 0.3f, 0.26f, stalk, "Anemone" );
				for ( var k = 0; k < 9; k++ )
				{
					var a = k / 9f * MathF.Tau;
					var o = turn * new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
					var end = at + normal * 0.45f + o * 0.45f + normal * 0.4f;
					DiverKit.Band( on, at + normal * 0.45f + o * 0.18f, end, 0.07f, 0.04f, stalk, "Tentacle" );
					SmoothKit.Ball( on, end, Vector3.One * 0.12f, tip, null, "Tentacle Tip" );
				}
				break;
			default:
				var star = Sculpt.Paint( new Color( 0.95f, 0.45f, 0.2f ), 0.6f );
				for ( var k = 0; k < 5; k++ )
				{
					var a = k / 5f * MathF.Tau;
					DiverKit.Band( on, at + normal * 0.08f, at + normal * 0.08f + turn * new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * 0.6f, 0.15f, 0.05f, star, "Starfish Arm" );
				}
				SmoothKit.Ball( on, at + normal * 0.1f, Vector3.One * 0.3f, star, null, "Starfish" );
				break;
		}
	}
	StandardMaterial3D barnacleMat;

	/// <summary> The chest panel's two needles (depth, air) and the air meter's glowing fill. </summary>
	readonly Node3D[] needles = new Node3D[2];
	Node3D airFill;
	float airShown = 1f;

	/// <summary>
	/// A small instrument panel on its chest (user's ask: gauges and meters, clean and simple): a dark plate in a brass rim with a
	/// depth gauge and an air gauge (cream faces, black needles) over a glass tube that glows with the air left in the suit.
	/// </summary>
	void BuildPanel( Material brassClean, Material rubber )
	{
		var tilt = Basis.FromEuler( new Vector3( -0.12f, 0f, 0f ) );
		var at = new Vector3( 0f, 0.75f, -2.5f );
		SmoothKit.Ball( chest, at, new Vector3( 3.3f, 1.95f, 0.3f ), brassClean, tilt, "Panel Rim" );
		SmoothKit.Ball( chest, at + tilt * new Vector3( 0f, 0f, -0.07f ), new Vector3( 3.0f, 1.7f, 0.3f ), rubber, tilt, "Panel" );
		var face = Sculpt.Paint( new Color( 0.93f, 0.89f, 0.76f ), 0.5f );
		var ink = Sculpt.Paint( new Color( 0.08f, 0.07f, 0.06f ), 0.5f );
		var red = Sculpt.Paint( new Color( 0.75f, 0.1f, 0.08f ), 0.5f );
		var discTurn = tilt * Basis.FromEuler( new Vector3( MathF.PI / 2f, 0f, 0f ) );
		for ( var k = 0; k < 2; k++ )
		{
			var c = at + tilt * new Vector3( k == 0 ? -0.68f : 0.68f, 0.22f, -0.22f );
			var bezel = new MeshInstance3D { Name = "Gauge Bezel", Mesh = new TorusMesh { InnerRadius = 0.42f, OuterRadius = 0.56f, Rings = 28, RingSegments = 8 }, MaterialOverride = brassClean };
			chest.AddChild( bezel );
			bezel.Transform = new Transform3D( discTurn, c );
			var dial = new MeshInstance3D { Name = "Gauge Face", Mesh = new CylinderMesh { TopRadius = 0.45f, BottomRadius = 0.45f, Height = 0.06f, RadialSegments = 28 }, MaterialOverride = face };
			chest.AddChild( dial );
			dial.Transform = new Transform3D( discTurn, c );
			// A red danger arc on the air gauge, a few tick marks on both.
			for ( var m = 0; m < 5; m++ )
			{
				var a = MathX.Lerp( -2.2f, 2.2f, m / 4f );
				var dir = new Vector3( MathF.Sin( a ), MathF.Cos( a ), 0f );
				DiverKit.Band( chest, c + tilt * (dir * 0.3f + Vector3.Forward * 0.04f), c + tilt * (dir * 0.4f + Vector3.Forward * 0.04f), 0.025f, 0.025f, k == 1 && m == 0 ? red : ink, "Tick" );
			}
			var holder = new Node3D { Name = "Gauge" };
			chest.AddChild( holder );
			holder.Transform = new Transform3D( tilt, c );
			var pivot = new Node3D { Name = "Needle", Position = Vector3.Forward * 0.06f };
			holder.AddChild( pivot );
			DiverKit.Band( pivot, Vector3.Zero, Vector3.Up * 0.36f, 0.035f, 0.015f, ink, "Needle Hand" );
			SmoothKit.Ball( pivot, Vector3.Zero, new Vector3( 0.1f, 0.1f, 0.05f ), brassClean, null, "Needle Cap" );
			needles[k] = pivot;
		}
		// The air tube: brass end caps, clear glass, a glowing fill that shrinks as the suit loses air.
		var tube = at + tilt * new Vector3( 0f, -0.5f, -0.2f );
		var side = tilt * Vector3.Right;
		DiverKit.Band( chest, tube - side * 1.0f, tube + side * 1.0f, 0.17f, 0.17f, Sculpt.Membrane( new Color( 0.7f, 0.95f, 0.9f ), 0.3f ), "Air Tube" );
		foreach ( var s in new[] { -1f, 1f } ) DiverKit.Band( chest, tube + side * s * 0.98f, tube + side * s * 1.15f, 0.21f, 0.21f, brassClean, "Tube Cap" );
		var fill = new Node3D { Name = "Air Level" };
		chest.AddChild( fill );
		fill.Transform = new Transform3D( tilt, tube - side * 0.95f );
		SmoothKit.Ball( fill, Vector3.Right * 0.95f, new Vector3( 1.9f, 0.22f, 0.22f ), Sculpt.Glow( Goo, 1.6f ), null, "Air Fill" );
		airFill = fill;
	}

	/// <summary> The panel lives: the depth needle wavers, the air needle and the tube fall with its health and shake when hit. </summary>
	void UpdatePanel( float dt )
	{
		if ( airFill is null || !IsInstanceValid( airFill ) ) return;
		var t = (float)Clock.Now;
		var air = Air;
		airShown = MathX.Lerp( airShown, air, 1f - MathF.Exp( -dt * 3f ) );
		if ( needles[0] is { } depth && IsInstanceValid( depth ) ) depth.Rotation = new Vector3( 0f, 0f, PanelCracked ? 1.5f * MathF.Sin( t * 3.1f ) + 0.4f * MathF.Sin( t * 17f ) : -0.6f + 0.06f * MathF.Sin( t * 0.7f ) + 0.02f * MathF.Sin( t * 5.3f ) );
		if ( needles[1] is { } gauge && IsInstanceValid( gauge ) ) gauge.Rotation = new Vector3( 0f, 0f, MathX.Lerp( 2.2f, -2.2f, airShown ) + (air < 0.25f ? 0.08f * MathF.Sin( t * 23f ) : 0f) );
		airFill.Scale = new Vector3( MathF.Max( 0.02f, airShown ), 1f, 1f );
	}

	void Build()
	{
		canvasMat = CanvasPaint( Canvas );
		canvasDarkMat = CanvasPaint( CanvasDark );
		var canvas = canvasMat;
		var canvasDark = canvasDarkMat;
		var brass = brassMat = BrassPaint( 0.2f );
		var brassClean = brassCleanMat = BrassPaint( 0.05f );
		var patina = Sculpt.Paint( Patina, 0.6f, 0.3f );
		var lead = Sculpt.Paint( Lead, 0.55f, 0.55f );
		var rubber = Sculpt.Paint( Rubber, 0.6f );
		var leather = Sculpt.Paint( new Color( 0.32f, 0.2f, 0.12f ), 0.7f );
		barnacleMat = Sculpt.Paint( new Color( 0.84f, 0.82f, 0.74f ), 0.85f );
		stitchMat = Sculpt.Paint( new Color( 0.2f, 0.15f, 0.1f ), 0.9f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		eyeGlow = Sculpt.Glow( Goo, 1.4f );

		body = new Node3D { Name = "Body" };
		AddChild( body );

		// ---- The legs: baggy canvas, a stitched knee pad, a lead boot with a brass toe cap and leather straps ----
		for ( var side = 0; side < 2; side++ )
		{
			var x = side == 0 ? -1f : 1f;
			thighs[side] = new Node3D { Name = "Thigh", TopLevel = true };
			AddChild( thighs[side] );
			Sleeve( thighs[side], Vector3.Up * 0.3f, Vector3.Down * Thigh, 1.45f, 1.2f, 2, canvas, canvasDark );
			SmoothKit.Ball( thighs[side], Vector3.Down * Thigh, Vector3.One * 2.3f, canvasDark, null, "Knee" );
			// A stitched leather knee pad cupped over the front of the knee, not a disc stuck on it.
			SmoothKit.Ball( thighs[side], Vector3.Down * Thigh + Vector3.Forward * 0.22f + Vector3.Up * 0.05f, new Vector3( 2.2f, 2.15f, 2.1f ), leather, null, "Knee Pad" );
			Stitches( thighs[side], Vector3.Down * Thigh + Vector3.Forward * 0.22f + Vector3.Up * 0.05f, new Vector3( 1.1f, 1.075f, 1.05f ), Vector3.Forward, 0.82f, 14, stitchMat );
			shins[side] = new Node3D { Name = "Shin", TopLevel = true };
			AddChild( shins[side] );
			Sleeve( shins[side], Vector3.Zero, Vector3.Down * (Shin - 0.4f), 1.2f, 1.0f, 2, canvas, canvasDark );
			DiverKit.Band( shins[side], Vector3.Down * (Shin - 0.15f), Vector3.Down * (Shin - 0.85f), 1.02f, 1.1f, leather, "Gaiter", 0.12f );
			DiverKit.Band( shins[side], Vector3.Down * (Shin - 0.38f), Vector3.Down * (Shin - 0.56f), 1.15f, 1.15f, brassClean, "Gaiter Band", 0.06f );
			for ( var k = 0; k < 6; k++ )
			{
				var a = k / 6f * MathF.Tau + 0.3f;
				var o = new Vector3( MathF.Sin( a ), 0f, -MathF.Cos( a ) );
				DiverKit.Rivet( shins[side], Vector3.Down * (Shin - 0.47f) + o * 1.13f, o, 0.07f, brassClean );
			}
			boots[side] = new Node3D { Name = "Boot", TopLevel = true };
			AddChild( boots[side] );
			BuildBoot( boots[side], x, lead, leather, brass, brassClean );
			Parts( thighs[side], LegIndex, Vector3.Down, Thigh, 1.3f, 3 );
			Parts( shins[side], LegIndex, Vector3.Down, Shin, 1.1f, 3 );
			var bootPart = CreaturePart.Create( this, BootIndex, "Diver Boot", 1.3f );
			boots[side].AddChild( bootPart );
			bootPart.Position = new Vector3( 0f, 0.2f, -0.4f );
		}

		// ---- The body: a baggy barrel of canvas, a leather harness, the belt of specimen jars ----
		chest = Sculpt.Joint( body, new Vector3( 0f, HipY + 3.1f, 0f ), "Chest" );
		chest.Scale = Vector3.One * ChestScale;
		SmoothKit.Ball( body, new Vector3( 0f, HipY + 0.5f, 0f ), new Vector3( 4.6f, 3.2f, 3.6f ), canvas, null, "Hips" );
		SmoothKit.Ball( chest, new Vector3( 0f, -0.3f, 0f ), new Vector3( 6.6f, 6.8f, 5.2f ), canvas, null, "Barrel" );
		SmoothKit.Ball( chest, new Vector3( 0f, -2.0f, 0f ), new Vector3( 6.7f, 0.9f, 5.35f ), canvas, null, "Waist Fold" );
		BuildPanel( brassClean, rubber );
		// The belt and its jars.
		SmoothKit.Put( body, DiverKit.Cached( "belt", () => RimMesh( HipY + 0.95f, HipY + 1.65f, 2.52f, 2.04f, 0.12f, 0.02f, 2.1f ) ), leather, "Belt" );
		var buckle = SmoothKit.Put( body, DiverKit.Cached( "belt buckle", () => DiverKit.BandMesh( 0.22f, 0.5f, 0.5f, 0.07f, 4f, 24 ) ), brassClean, "Buckle" );
		buckle.Transform = new Transform3D( new Basis( Vector3.Right, MathF.PI / 2f ).Scaled( new Vector3( 1.15f, 1f, 0.95f ) ), new Vector3( 0f, HipY + 1.3f, -2.0f ) );
		var glassJar = Sculpt.Membrane( new Color( 0.7f, 0.95f, 0.9f ), 0.35f );
		for ( var k = 0; k < 5; k++ )
		{
			var a = MathX.Rad( -150f + k * 30f );
			var at = new Vector3( MathF.Cos( a ) * 2.55f, HipY + 0.6f, MathF.Sin( a ) * 2.1f + 0.15f );
			DiverKit.Band( body, at + Vector3.Down * 0.55f, at + Vector3.Up * 0.55f, 0.42f, 0.42f, glassJar, "Jar" );
			DiverKit.Band( body, at + Vector3.Up * 0.55f, at + Vector3.Up * 0.72f, 0.46f, 0.46f, brassClean, "Jar Lid" );
			Sculpt.Blob( body, at, new Vector3( 0.35f, 0.2f, 0.2f ), Sculpt.Glow( k % 2 == 0 ? Goo : new Color( 1f, 0.5f, 0.85f ), 1.6f ), name: "Specimen" );
		}
		Parts( chest, TorsoIndex, Vector3.Down, 3.4f, 3.1f, 2, Vector3.Up * 1.6f );
		var hips = CreaturePart.Create( this, TorsoIndex, "Diver Hips", 2.2f );
		body.AddChild( hips );
		hips.Position = new Vector3( 0f, HipY + 0.6f, 0f );

		// ---- The corselet: a brass yoke over the shoulders, its rim bolted with wing nuts, brass brails on the front ----
		BuildCorselet( brass, brassClean, rubber );

		// ---- The helmet: a tall bonnet, one great bolted porthole, two barred side ports, a lamp on top ----
		helmet = Sculpt.Joint( chest, new Vector3( 0f, 5.45f, 0f ), "Helmet" );
		helmet.Scale = Vector3.One * HelmetScale;
		SmoothKit.Ball( helmet, Vector3.Zero, new Vector3( 5f, 5.3f, 5f ), brass, null, "Bonnet" );
		SmoothKit.Ball( helmet, new Vector3( 0f, -1.7f, 0f ), new Vector3( 4.7f, 1.4f, 4.7f ), brass, null, "Bonnet Skirt" );
		DiverKit.Band( helmet, new Vector3( 0f, -0.12f, 0f ), new Vector3( 0f, 0.12f, 0f ), 2.53f, 2.53f, brassClean, "Seam Band", 0.06f );
		for ( var k = 0; k < 18; k++ )
		{
			var a = (k + 0.5f) / 18f * MathF.Tau;
			if ( MathF.Abs( MathF.Sin( a ) ) < 0.45f && MathF.Cos( a ) > 0f ) continue;   // not under the porthole
			var o = new Vector3( MathF.Sin( a ), 0f, -MathF.Cos( a ) );
			DiverKit.Rivet( helmet, o * 2.53f, o, 0.09f, brassClean );
		}
		// The porthole stands out of the bonnet as a short brass tunnel, dark inside (no face is ever shown), a bulging glass
		// in front behind a thick bezel with eight bolts.
		const float PortZ = -2.95f;
		var collar = new MeshInstance3D { Name = "Port Collar", Mesh = new CylinderMesh { TopRadius = 1.68f, BottomRadius = 1.78f, Height = 1.1f, CapTop = false, CapBottom = false, RadialSegments = 32 }, MaterialOverride = brass };
		helmet.AddChild( collar );
		collar.Position = new Vector3( 0f, 0.1f, PortZ + 0.55f );
		collar.Rotation = new Vector3( MathF.PI / 2f, 0f, 0f );
		var dark = new StandardMaterial3D { AlbedoColor = new Color( 0.02f, 0.05f, 0.05f ), Roughness = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		var tunnel = new MeshInstance3D { Name = "Port Inside", Mesh = new CylinderMesh { TopRadius = 1.6f, BottomRadius = 1.6f, Height = 1.08f, CapTop = false, CapBottom = false, RadialSegments = 32 }, MaterialOverride = dark };
		helmet.AddChild( tunnel );
		tunnel.Position = collar.Position;
		tunnel.Rotation = collar.Rotation;
		SmoothKit.Ball( helmet, new Vector3( 0f, 0.1f, PortZ + 1.05f ), new Vector3( 3.3f, 3.3f, 0.2f ), dark, null, "Port Back" );
		var bezel = new MeshInstance3D { Name = "Bezel", Mesh = new TorusMesh { InnerRadius = 1.5f, OuterRadius = 2.05f, Rings = 40, RingSegments = 12 }, MaterialOverride = brassClean };
		helmet.AddChild( bezel );
		bezel.Position = new Vector3( 0f, 0.1f, PortZ );
		bezel.Rotation = new Vector3( MathF.PI / 2f, 0f, 0f );
		for ( var k = 0; k < 8; k++ )
		{
			var a = k / 8f * MathF.Tau + 0.2f;
			SmoothKit.Ball( helmet, new Vector3( MathF.Cos( a ) * 1.78f, 0.1f + MathF.Sin( a ) * 1.78f, PortZ - 0.22f ), new Vector3( 0.32f, 0.32f, 0.24f ), brass, null, "Port Bolt" );
		}
		eyeBall = Sculpt.Joint( helmet, new Vector3( 0f, 0.1f, PortZ + 0.6f ), "Eye" );
		glass = Sculpt.Joint( helmet, new Vector3( 0f, 0.1f, PortZ - 0.05f ), "Glass" );
		// Smoked glass: nothing of the face shows through it, only a faint glow inside that flares as the flash charges.
		glassPaint = new StandardMaterial3D { AlbedoColor = new Color( 0.03f, 0.08f, 0.07f ), Roughness = 0.04f, Metallic = 0.55f, RimEnabled = true, Rim = 0.7f, RimTint = 0.3f,
			ClearcoatEnabled = true, Clearcoat = 1f, EmissionEnabled = true, Emission = Goo, EmissionEnergyMultiplier = 0.15f };
		glassMesh = SmoothKit.Ball( glass, Vector3.Zero, new Vector3( 3.05f, 3.05f, 0.55f ), glassPaint, null, "Porthole Glass" );
		SmoothKit.Ball( glass, new Vector3( -0.55f, 0.6f, -0.3f ), new Vector3( 0.7f, 0.35f, 0.05f ), Sculpt.Glow( new Color( 0.85f, 1f, 0.95f ), 0.6f ), Basis.FromEuler( new Vector3( 0f, 0f, 0.6f ) ), "Glass Glint" );
		// No face, ever (user's ask: a human is in there): behind the glass only a featureless glow far back in the dark,
		// shown once the glass is gone; it flares as the flash charges.
		var haze = SmoothKit.Ball( helmet, new Vector3( 0f, 0.1f, PortZ + 0.98f ), new Vector3( 2.4f, 2.4f, 0.1f ), eyeGlow, null, "Port Glow" );
		haze.Visible = false;
		face = haze;
		foreach ( var x in new[] { -1f, 1f } )
		{
			var port = new Vector3( x * 2.35f, 0.3f, -0.4f );
			var turn = UpAlong( new Vector3( x, 0f, -0.15f ) );
			SmoothKit.Ball( helmet, port, new Vector3( 1.6f, 0.45f, 1.6f ), brassClean, turn, "Side Port" );
			SmoothKit.Ball( helmet, port + new Vector3( x * 0.18f, 0f, 0f ), new Vector3( 1.2f, 0.12f, 1.2f ), dark, turn, "Side Port Glass" );
			for ( var b = -1; b <= 1; b++ ) DiverKit.Band( helmet, port + new Vector3( x * 0.28f, -0.62f, b * 0.33f ), port + new Vector3( x * 0.28f, 0.62f, b * 0.33f ), 0.07f, 0.07f, brassClean, "Bar" );
		}
		// Valves: the air inlet at the back, an exhaust on the side; the lamp on top.
		SmoothKit.Ball( helmet, new Vector3( 1.7f, 1.4f, 1.5f ), new Vector3( 0.7f, 0.9f, 0.7f ), brassClean, null, "Exhaust Valve" );
		DiverKit.Band( helmet, new Vector3( 0f, 2.4f, 0f ), new Vector3( 0f, 2.9f, 0f ), 0.45f, 0.45f, brassClean, "Lamp Post" );
		DiverKit.Band( helmet, new Vector3( 0f, 2.9f, 0.1f ), new Vector3( 0f, 2.9f, -0.9f ), 0.55f, 0.65f, brass, "Lamp" );
		SmoothKit.Ball( helmet, new Vector3( 0f, 2.9f, -0.95f ), new Vector3( 1.1f, 1.1f, 0.25f ), Sculpt.Glow( new Color( 1f, 0.92f, 0.65f ), 3f ), null, "Lamp Lens" );
		var lamp = new SpotLight3D { LightColor = new Color( 1f, 0.9f, 0.65f ), LightEnergy = 4f, SpotRange = 30f, SpotAngle = 24f, ShadowEnabled = false };
		helmet.AddChild( lamp );
		lamp.Position = new Vector3( 0f, 2.9f, -1.1f );
		lamp.Rotation = new Vector3( MathX.Rad( -18f ), 0f, 0f );
		Parts( helmet, HelmetIndex, Vector3.Up, 0.1f, 2.6f, 1 );
		var eyePart = CreaturePart.Create( this, EyeIndex, "Diver Eye", 1.1f );
		eyeBall.AddChild( eyePart );
		var glassPart = CreaturePart.Create( this, GlassIndex, "Diver Porthole", 1.6f );
		glass.AddChild( glassPart );
		portLight = new OmniLight3D { LightColor = Goo, LightEnergy = 2f, OmniRange = 9f, ShadowEnabled = false};
		glass.AddChild( portLight );
		portLight.Position = new Vector3( 0f, 0f, -3.5f );   // out in front, lighting the sand it looks at

		// ---- The tank on its back, and the two ribbed hoses up to the helmet ----
		var tank = Sculpt.Joint( chest, new Vector3( 0f, 0.2f, 3.15f ), "Tank" );
		SmoothKit.Put( tank, DiverKit.Cached( "tank", () =>
		{
			var rings = new List<DiverKit.Ring> { new( -2.1f, 1.25f, 1.25f ), new( 2.1f, 1.25f, 1.25f ) };
			DiverKit.Dome( rings, rings[0], 0.6f, true, 6 );
			DiverKit.Dome( rings, rings[^1], 0.7f, false, 6 );
			return DiverKit.Loft( rings, 36 );
		} ), brass, "Tank Body" );
		foreach ( var y in new[] { -1.3f, 0f, 1.3f } )
		{
			DiverKit.Band( tank, new Vector3( 0f, y - 0.14f, 0f ), new Vector3( 0f, y + 0.14f, 0f ), 1.33f, 1.33f, brassClean, "Tank Band", 0.05f );
			DiverKit.Rivet( tank, new Vector3( 0f, y, 1.33f ), Vector3.Back, 0.1f, brassClean );
		}
		DiverKit.Band( tank, new Vector3( 0f, 2.65f, 0f ), new Vector3( 0f, 3.05f, 0f ), 0.3f, 0.26f, brassClean, "Valve", 0.06f );
		var wheel = new MeshInstance3D { Name = "Valve Wheel", Mesh = new TorusMesh { InnerRadius = 0.36f, OuterRadius = 0.5f, Rings = 24, RingSegments = 8 }, MaterialOverride = brassClean };
		tank.AddChild( wheel );
		wheel.Position = new Vector3( 0f, 3.1f, 0f );
		for ( var k = 0; k < 3; k++ ) DiverKit.Band( tank, new Vector3( 0f, 3.1f, 0f ), new Vector3( MathF.Cos( k * 2.094f ) * 0.43f, 3.1f, MathF.Sin( k * 2.094f ) * 0.43f ), 0.05f, 0.05f, brassClean, "Spoke", 0.01f );
		var gauge = Sculpt.Paint( new Color( 0.95f, 0.93f, 0.85f ), 0.6f );
		SmoothKit.Ball( tank, new Vector3( 0.9f, 2.4f, 0.6f ), new Vector3( 0.7f, 0.7f, 0.25f ), gauge, UpAlong( new Vector3( 0.6f, 0.3f, 0.7f ) ), "Gauge" );
		var tankPart = CreaturePart.Create( this, TankIndex, "Diver Tank", 1.3f );
		tank.AddChild( tankPart );
		for ( var side = 0; side < 2; side++ )
		{
			var x = side == 0 ? -1f : 1f;
			var from = new Vector3( x * 0.9f, 6.1f, 1.45f );   // the helmet's back
			var to = new Vector3( x * 0.75f, 2.4f, 3.6f );      // the tank's top
			var mid = (from + to) * 0.5f + new Vector3( x * 1.7f, 0.4f, 1.8f );
			var steps = 8;
			var prev = from;
			var path = new List<Vector3>();
			for ( var k = 0; k <= 32; k++ ) { var t = k / 32f; path.Add( (1f - t) * (1f - t) * from + 2f * (1f - t) * t * mid + t * t * to ); }
			hoses[side].Add( SmoothKit.Put( chest, DiverKit.Cached( $"hose {side}", () => DiverKit.SweepMesh( path, 0.34f, 0.42f, 0.16f, 18 ) ), rubber, "Hose" ) );
			foreach ( var (end, dir) in new[] { (from, (path[1] - path[0]).Normalized()), (to, (path[^2] - path[^1]).Normalized()) } )
				hoses[side].Add( DiverKit.Band( chest, end - dir * 0.15f, end + dir * 0.45f, 0.5f, 0.46f, brassClean, "Hose Fitting", 0.08f ) );
			for ( var k = 1; k <= steps; k++ )
			{
				var t = k / (float)steps;
				var p = (1f - t) * (1f - t) * from + 2f * (1f - t) * t * mid + t * t * to;
				if ( k % 2 == 1 )
				{
					var part = CreaturePart.Create( this, HoseLIndex + side, side == 0 ? "Diver Hose L" : "Diver Hose R", 0.6f );
					chest.AddChild( part );
					part.Position = (prev + p) * 0.5f;
					hoseParts[side].Add( part );
				}
				prev = p;
			}
		}

		// ---- The arms: baggy sleeves with rubber cuffs, brass wrist bands, three-fingered mitts; the net on a pole in the right ----
		for ( var side = 0; side < 2; side++ )
		{
			var x = side == 0 ? -1f : 1f;
			shoulders[side] = Sculpt.Joint( chest, new Vector3( x * 3.5f, 1.6f, 0f ), "Shoulder" );
			SmoothKit.Ball( shoulders[side], Vector3.Zero, Vector3.One * 2.9f, canvas, null, "Shoulder" );
			Sleeve( shoulders[side], Vector3.Zero, Vector3.Down * UpperArm, 1.35f, 1.15f, 3, canvas, canvasDark );
			elbows[side] = Sculpt.Joint( shoulders[side], Vector3.Down * UpperArm, "Elbow" );
			SmoothKit.Ball( elbows[side], Vector3.Zero, Vector3.One * 2.35f, canvasDark, null, "Elbow" );
			Sleeve( elbows[side], Vector3.Zero, Vector3.Down * (Forearm - 0.55f), 1.15f, 1f, 3, canvas, canvasDark );
			DiverKit.Band( elbows[side], Vector3.Down * (Forearm - 0.8f), Vector3.Down * (Forearm - 0.02f), 1.05f, 0.94f, rubber, "Cuff", 0.16f );
			DiverKit.Band( elbows[side], Vector3.Down * (Forearm - 0.5f), Vector3.Down * (Forearm - 0.28f), 1.08f, 1.06f, brassClean, "Wrist Band", 0.06f );
			hands[side] = Sculpt.Joint( elbows[side], Vector3.Down * (Forearm + 0.6f), "Hand" );
			SmoothKit.Ball( hands[side], new Vector3( 0f, 0.15f, 0f ), new Vector3( 1.8f, 1.6f, 1.4f ), canvasDark, null, "Palm" );
			// Thick rubberised gloves: three two-jointed fingers, curled a little, and a thumb.
			for ( var f = 0; f < 3; f++ )
			{
				var fx = (f - 1f) * 0.5f;
				var root = new Vector3( fx, -0.45f, -0.1f );
				var knuckle = new Vector3( fx * 1.08f, -0.95f, -0.22f );
				var tipAt = new Vector3( fx * 1.12f, -1.35f, -0.48f + (f == 1 ? -0.05f : 0f) );
				SmoothKit.Tube( hands[side], root, knuckle, 0.34f, 0.32f, canvasDark, "Finger" );
				SmoothKit.Tube( hands[side], knuckle, tipAt, 0.32f, 0.28f, canvasDark, "Finger Tip" );
			}
			SmoothKit.Tube( hands[side], new Vector3( -x * 0.65f, 0.05f, -0.25f ), new Vector3( -x * 0.95f, -0.35f, -0.55f ), 0.36f, 0.33f, canvasDark, "Thumb" );
			SmoothKit.Tube( hands[side], new Vector3( -x * 0.95f, -0.35f, -0.55f ), new Vector3( -x * 1.0f, -0.7f, -0.85f ), 0.33f, 0.29f, canvasDark, "Thumb Tip" );
			Parts( shoulders[side], ArmIndex, Vector3.Down, UpperArm, 1.2f, 2 );
			Parts( elbows[side], ArmIndex, Vector3.Down, Forearm + 0.6f, 1.05f, 2 );
		}
		netPole = Sculpt.Joint( hands[1], Vector3.Zero, "Net Pole" );
		var wood = Sculpt.Paint( new Color( 0.45f, 0.3f, 0.16f ), 0.8f );
		DiverKit.Band( netPole, new Vector3( 0f, 0f, 2f ), new Vector3( 0f, 0f, -9f ), 0.24f, 0.2f, wood, "Pole" );
		foreach ( var z in new[] { 1.4f, -1.4f, -8.6f } ) DiverKit.Band( netPole, new Vector3( 0f, 0f, z - 0.15f ), new Vector3( 0f, 0f, z + 0.15f ), 0.3f, 0.3f, brassClean, "Pole Band" );
		hoop = Sculpt.Joint( netPole, new Vector3( 0f, 0f, -11.2f ), "Hoop" );
		var ring = new MeshInstance3D { Name = "Hoop Ring", Mesh = new TorusMesh { InnerRadius = 2.05f, OuterRadius = 2.3f, Rings = 32, RingSegments = 8 }, MaterialOverride = brass };
		hoop.AddChild( ring );
		ring.Rotation = new Vector3( MathF.PI / 2f, 0f, 0f );
		var mesh = Sculpt.Membrane( new Color( 0.75f, 0.7f, 0.55f ), 0.4f );
		mesh.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
		var bag = new MeshInstance3D { Name = "Net Bag", Mesh = new CylinderMesh { TopRadius = 2.15f, BottomRadius = 0.6f, Height = 3.4f, RadialSegments = 20, Rings = 4, CapTop = false }, MaterialOverride = mesh };
		hoop.AddChild( bag );
		bag.Position = new Vector3( 0f, -1.6f, 0f );
		var cord = Sculpt.Paint( new Color( 0.55f, 0.5f, 0.38f ), 0.9f );
		for ( var k = 0; k < 12; k++ )
		{
			var a = k / 12f * MathF.Tau;
			DiverKit.Band( hoop, new Vector3( MathF.Cos( a ) * 2.15f, 0f, MathF.Sin( a ) * 2.15f ), new Vector3( MathF.Cos( a ) * 0.6f, -3.3f, MathF.Sin( a ) * 0.6f ), 0.04f, 0.04f, cord, "Cord" );
		}
		for ( var k = 1; k < 4; k++ )
		{
			var y = -k * 0.82f;
			var r = MathX.Lerp( 2.15f, 0.6f, -y / 3.3f );
			var loop = new MeshInstance3D { Name = "Net Loop", Mesh = new TorusMesh { InnerRadius = r - 0.04f, OuterRadius = r + 0.04f, Rings = 24, RingSegments = 4 }, MaterialOverride = cord };
			hoop.AddChild( loop );
			loop.Position = new Vector3( 0f, y, 0f );
		}
		// A catch already in the net: a little glowing fish.
		Sculpt.Blob( hoop, new Vector3( 0.3f, -2.6f, 0.2f ), new Vector3( 0.5f, 0.3f, 0.8f ), Sculpt.Glow( new Color( 1f, 0.6f, 0.3f ), 1.5f ), name: "Catch" );
	}

	/// <summary> Hit spheres along a limb (its own axis). </summary>
	void Parts( Node3D on, int index, Vector3 along, float length, float radius, int count, Vector3? offset = null )
	{
		for ( var k = 0; k < count; k++ )
		{
			var part = CreaturePart.Create( this, index, $"Diver {index}", radius );
			on.AddChild( part );
			part.Position = (offset ?? Vector3.Zero) + along * length * (count == 1 ? 0f : k / (float)(count - 1));
		}
	}

	void LoseHose( int side )
	{
		foreach ( var m in hoses[side] ) if ( IsInstanceValid( m ) ) m.Visible = false;
		foreach ( var p in hoseParts[side] ) if ( IsInstanceValid( p ) ) p.QueueFree();
		hoseParts[side].Clear();
		ventSide[side] = true;
	}
	readonly bool[] ventSide = new bool[2];

	void BreakGlass()
	{
		if ( glass is null || !IsInstanceValid( glass ) ) return;
		var at = glass.GlobalPosition;
		foreach ( var p in glass.GetChildren().OfType<CreaturePart>().ToList() ) p.QueueFree();
		if ( glassMesh is not null && IsInstanceValid( glassMesh ) ) glassMesh.Visible = false;
		foreach ( var c in glass.GetChildren().OfType<MeshInstance3D>() ) c.Visible = false;
		if ( face is not null && IsInstanceValid( face ) ) face.Visible = true;   // the glow deep inside, no face
		gore?.GooBurst( at, Forward, new Color( 0.7f, 0.95f, 0.9f ), 16, 300f, 0.5f );
		for ( var i = 0; i < 20; i++ ) GpuFx.Bubble( at + Rng.InSphere( 1.2f ), Rng.Float( 0.1f, 0.3f ), Rng.Float( 0f, 0.4f ), Rng.Float( 1f, 2f ) );
	}
}
