using Godot;

/// <summary>
/// The Deep Diver's look and motion, built in code in metres (facing -Z, root on the ground, about 17 m to the top of the
/// helmet). A patched, barnacled canvas suit on two lead boots with brass toe caps; a brass corselet bolted round the
/// shoulders; a great brass helmet with one huge round porthole (an alien eye peers through the green glass) and two small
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
	float dying;

	// Feet: where each boot is planted, and a step in progress.
	readonly Vector3[] foot = new Vector3[2], stepFrom = new Vector3[2], stepTo = new Vector3[2];
	readonly float[] stepT = { 1f, 1f };
	bool feetSet;
	/// <summary> Where the stomping boot comes down (set as the stomp starts). </summary>
	Vector3 stompPlant;

	// Springs.
	float lean, leanV, bob, armL, armLV, armR, armRV, swing, swingV, reach, reachV, hunch, hunchV;

	public Vector3 PortholeAt => helmet is not null && IsInstanceValid( helmet ) ? helmet.ToGlobal( new Vector3( 0f, 0.1f, -3f ) ) : GlobalPosition + Vector3.Up * 15f;
	public Vector3 ChestAt => chest is not null && IsInstanceValid( chest ) ? chest.GlobalPosition : GlobalPosition + Vector3.Up * 10f;
	public Vector3 HoopAt => hoop is not null && IsInstanceValid( hoop ) ? hoop.GlobalPosition : GlobalPosition + Forward * 10f;
	public Vector3 HandAt( int side ) => hands[side] is { } h && IsInstanceValid( h ) ? h.GlobalPosition : GlobalPosition + Vector3.Up * 8f;
	public Vector3 FootAt( int side ) => feetSet ? foot[side] : GlobalPosition + GlobalBasis.X * (side == 0 ? -HipX : HipX);
	/// <summary> The boot it stomps with: the right one. </summary>
	int StompFoot => 1;

	// ---- Paint: brass that tarnishes green in its creases and low down, and weathered canvas, grimier toward the boots ----

	const string BrassCode = @"
shader_type spatial;
render_mode diffuse_toon, specular_toon;
uniform vec3 brass : source_color = vec3(0.82, 0.6, 0.26);
uniform vec3 shine : source_color = vec3(1.0, 0.86, 0.5);
uniform vec3 patina : source_color = vec3(0.3, 0.62, 0.52);
uniform float patina_amount = 0.55;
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
	float n = vnoise( wp * 0.7 ) * 0.6 + vnoise( wp * 2.3 ) * 0.3 + vnoise( wp * 7.0 ) * 0.1;
	// Verdigris gathers where water sits: on undersides and in blotches.
	float g = smoothstep( 0.5, 0.75, n + (0.5 - 0.5 * wn.y) * 0.25 ) * patina_amount;
	float rim = pow( 1.0 - clamp( dot( NORMAL, VIEW ), 0.0, 1.0 ), 3.0 );
	vec3 metal = mix( brass, shine, smoothstep( 0.55, 0.9, vnoise( wp * 4.0 ) ) * 0.35 );
	ALBEDO = mix( metal, patina * (0.85 + 0.3 * vnoise( wp * 9.0 )), g );
	METALLIC = mix( 0.85, 0.05, g );
	ROUGHNESS = mix( 0.32, 0.85, g );
	EMISSION = shine * rim * 0.12 * (1.0 - g);
}";

	const string CanvasCode = @"
shader_type spatial;
render_mode diffuse_toon, specular_disabled;
uniform vec3 cloth : source_color = vec3(0.56, 0.5, 0.4);
uniform vec3 grime : source_color = vec3(0.27, 0.23, 0.18);
uniform vec3 stain : source_color = vec3(0.35, 0.42, 0.3);
uniform float ground_y = 0.0;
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
	float blot = vnoise( wp * 0.45 ) * 0.7 + vnoise( wp * 1.6 ) * 0.3;
	float up = wp.y - ground_y;
	float dirt = 1.0 - smoothstep( 0.5, 7.0, up );
	vec3 c = mix( cloth, stain, smoothstep( 0.55, 0.8, blot ) * 0.7 );
	c = mix( c, grime, dirt * 0.8 + smoothstep( 0.7, 0.95, vnoise( wp * 3.0 ) ) * 0.25 );
	c *= 0.9 + weave * 0.12;
	ALBEDO = c;
	ROUGHNESS = 0.95;
}";

	ShaderMaterial canvasMat, canvasDarkMat;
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

	/// <summary> A baggy canvas sleeve from one point to another: the tube, and puffed folds round it. </summary>
	void Sleeve( Node3D on, Vector3 from, Vector3 to, float r0, float r1, int folds, Material cloth, Material fold )
	{
		SmoothKit.Tube( on, from, to, r0, r1, cloth, "Sleeve" );
		var turn = UpAlong( to - from );
		for ( var k = 0; k < folds; k++ )
		{
			var t = (k + 0.5f) / folds;
			var r = MathX.Lerp( r0, r1, t ) * Rng.Float( 1.08f, 1.16f );
			SmoothKit.Ball( on, from.Lerp( to, t ) + Rng.InSphere( 0.05f ), new Vector3( r * 2f, r * 0.55f, r * 2f ), k % 2 == 0 ? fold : cloth, turn, "Fold" );
		}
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
				Sculpt.Limb( on, at, at + normal * 0.45f, 0.3f, 0.26f, stalk, "Anemone" );
				for ( var k = 0; k < 9; k++ )
				{
					var a = k / 9f * MathF.Tau;
					var o = turn * new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
					var end = at + normal * 0.45f + o * 0.45f + normal * 0.4f;
					Sculpt.Limb( on, at + normal * 0.45f + o * 0.18f, end, 0.07f, 0.04f, stalk, "Tentacle" );
					SmoothKit.Ball( on, end, Vector3.One * 0.12f, tip, null, "Tentacle Tip" );
				}
				break;
			default:
				var star = Sculpt.Paint( new Color( 0.95f, 0.45f, 0.2f ), 0.6f );
				for ( var k = 0; k < 5; k++ )
				{
					var a = k / 5f * MathF.Tau;
					Sculpt.Limb( on, at + normal * 0.08f, at + normal * 0.08f + turn * new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * 0.6f, 0.15f, 0.05f, star, "Starfish Arm" );
				}
				SmoothKit.Ball( on, at + normal * 0.1f, Vector3.One * 0.3f, star, null, "Starfish" );
				break;
		}
	}
	StandardMaterial3D barnacleMat;

	void Build()
	{
		canvasMat = CanvasPaint( Canvas );
		canvasDarkMat = CanvasPaint( CanvasDark );
		var canvas = canvasMat;
		var canvasDark = canvasDarkMat;
		var brass = BrassPaint( 0.5f );
		var brassClean = BrassPaint( 0.15f );
		var patina = Sculpt.Paint( Patina, 0.6f, 0.3f );
		var lead = Sculpt.Paint( Lead, 0.55f, 0.55f );
		var rubber = Sculpt.Paint( Rubber, 0.6f );
		var leather = Sculpt.Paint( new Color( 0.32f, 0.2f, 0.12f ), 0.7f );
		barnacleMat = Sculpt.Paint( new Color( 0.84f, 0.82f, 0.74f ), 0.85f );
		var weed = Sculpt.Paint( new Color( 0.2f, 0.42f, 0.22f ), 0.8f );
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
			Sleeve( thighs[side], Vector3.Up * 0.3f, Vector3.Down * Thigh, 1.45f, 1.2f, 4, canvas, canvasDark );
			SmoothKit.Ball( thighs[side], Vector3.Down * Thigh + Vector3.Forward * 0.55f, new Vector3( 2f, 1.8f, 1.3f ), leather, null, "Knee Pad" );
			SmoothKit.Ball( thighs[side], Vector3.Down * Thigh, Vector3.One * 2.3f, canvasDark, null, "Knee" );
			shins[side] = new Node3D { Name = "Shin", TopLevel = true };
			AddChild( shins[side] );
			Sleeve( shins[side], Vector3.Zero, Vector3.Down * (Shin - 0.4f), 1.2f, 1.0f, 4, canvas, canvasDark );
			Sculpt.Limb( shins[side], Vector3.Down * (Shin - 0.75f), Vector3.Down * (Shin - 0.15f), 1.05f, 1.05f, leather, "Gaiter" );
			foreach ( var y in new[] { 0.6f, 0.35f } ) Sculpt.Limb( shins[side], Vector3.Down * (Shin - y - 0.07f), Vector3.Down * (Shin - y + 0.07f), 1.08f, 1.08f, brassClean, "Gaiter Band" );
			boots[side] = new Node3D { Name = "Boot", TopLevel = true };
			AddChild( boots[side] );
			// The sole: a thick slab of lead, a little wider than the boot, so it reads heavy.
			SmoothKit.Ball( boots[side], new Vector3( 0f, -0.2f, -0.35f ), new Vector3( 2.5f, 0.75f, 3.7f ), lead, null, "Sole" );
			SmoothKit.Ball( boots[side], new Vector3( 0f, 0.35f, -0.25f ), new Vector3( 2.15f, 1.5f, 3.2f ), leather, null, "Upper" );
			SmoothKit.Ball( boots[side], new Vector3( 0f, 0.25f, -1.55f ), new Vector3( 1.95f, 1.15f, 1.25f ), brass, null, "Toe Cap" );
			SmoothKit.Ball( boots[side], new Vector3( 0f, 0.4f, 1.1f ), new Vector3( 1.7f, 1.2f, 0.9f ), lead, null, "Heel Weight" );
			for ( var k = 0; k < 3; k++ )
			{
				var z = -0.9f + k * 0.55f;
				Sculpt.Limb( boots[side], new Vector3( -1.08f, 0.7f, z ), new Vector3( 1.08f, 0.7f, z ), 0.09f, 0.09f, leather, "Strap" );
				SmoothKit.Ball( boots[side], new Vector3( x * 1.08f, 0.7f, z ), new Vector3( 0.18f, 0.28f, 0.28f ), brassClean, null, "Buckle" );
			}
			Growth( boots[side], new Vector3( -x * 0.9f, 0.5f, 0.4f ), new Vector3( -x, 0.4f, 0f ).Normalized(), 0 );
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
		for ( var k = 0; k < 3; k++ )
			SmoothKit.Ball( chest, new Vector3( 0f, -2.3f + k * 0.55f, 0f ), new Vector3( 6.6f - k * 0.2f, 0.7f, 5.3f ), k % 2 == 0 ? canvasDark : canvas, null, "Waist Fold" );
		SmoothKit.Ball( chest, new Vector3( -1.5f, -1f, -2.55f ), new Vector3( 1.5f, 1.3f, 0.35f ), canvasDark, null, "Patch" );
		SmoothKit.Ball( chest, new Vector3( 1.7f, 0.6f, -2.45f ), new Vector3( 1.1f, 1.4f, 0.35f ), canvasDark, null, "Patch" );
		foreach ( var (p, sz) in new[] { (new Vector3( -1.5f, -1f, -2.72f ), 0.75f), (new Vector3( 1.7f, 0.6f, -2.62f ), 0.7f) } )
			for ( var k = 0; k < 4; k++ ) Sculpt.Limb( chest, p + new Vector3( -sz, (k - 1.5f) * 0.32f, 0f ), p + new Vector3( sz, (k - 1.5f) * 0.32f, 0f ), 0.025f, 0.025f, leather, "Stitch" );
		// The harness: straps over the shoulders crossing the front, down to the belt.
		foreach ( var x in new[] { -1f, 1f } )
		{
			Sculpt.Limb( chest, new Vector3( x * 1.6f, 2.2f, -2.2f ), new Vector3( -x * 1.2f, -2.4f, -2.75f ), 0.18f, 0.18f, leather, "Harness" );
			Sculpt.Limb( chest, new Vector3( x * 1.6f, 2.2f, 2.2f ), new Vector3( x * 1.1f, -2.4f, 2.75f ), 0.18f, 0.18f, leather, "Harness" );
		}
		SmoothKit.Ball( chest, new Vector3( 0f, -0.2f, -2.85f ), new Vector3( 0.7f, 0.7f, 0.25f ), brassClean, null, "Harness Ring" );
		// Lead weights, front and back, hung off the corselet.
		// Lead weights, front and back: a flat slab in a brass frame, hung off the corselet on two hooks.
		foreach ( var z in new[] { -1f, 1f } )
		{
			var w = new Vector3( 0f, 0.4f, z * 2.8f );
			var face = Basis.FromEuler( new Vector3( z * 0.15f, 0f, 0f ) );
			Sculpt.Block( chest, w, new Vector3( 2.6f, 1.5f, 0.4f ), lead, face, "Lead Weight" );
			Sculpt.Block( chest, w + face * new Vector3( 0f, 0.82f, 0f ), new Vector3( 2.8f, 0.18f, 0.5f ), brassClean, face, "Weight Frame" );
			Sculpt.Block( chest, w - face * new Vector3( 0f, 0.82f, 0f ), new Vector3( 2.8f, 0.18f, 0.5f ), brassClean, face, "Weight Frame" );
			foreach ( var x in new[] { -0.9f, 0.9f } ) Sculpt.Limb( chest, w + new Vector3( x, 0.85f, 0f ), new Vector3( x * 1.3f, 2.15f, z * 2.6f ), 0.09f, 0.09f, brassClean, "Weight Hook" );
		}
		for ( var k = 0; k < 4; k++ ) Sculpt.Limb( chest, new Vector3( Rng.Float( -2.4f, 2.4f ), -2.2f, -2.5f ), new Vector3( Rng.Float( -2.4f, 2.4f ), -4.2f, -2.6f ), 0.12f, 0.03f, weed, "Weed" );
		Growth( chest, new Vector3( 2.6f, -1.5f, -1.4f ), new Vector3( 0.8f, 0f, -0.6f ).Normalized(), 0 );
		Growth( chest, new Vector3( -2.9f, 0.3f, 0.6f ), new Vector3( -1f, 0.1f, 0.2f ).Normalized(), 2 );
		Growth( chest, new Vector3( 2.2f, -0.6f, 1.9f ), new Vector3( 0.6f, 0f, 0.8f ).Normalized(), 1 );
		// The belt and its jars.
		SmoothKit.Ball( body, new Vector3( 0f, HipY + 1.3f, 0f ), new Vector3( 5f, 0.75f, 4f ), leather, null, "Belt" );
		SmoothKit.Ball( body, new Vector3( 0f, HipY + 1.3f, -2.05f ), new Vector3( 1.1f, 0.85f, 0.25f ), brassClean, null, "Buckle" );
		var glassJar = Sculpt.Membrane( new Color( 0.7f, 0.95f, 0.9f ), 0.35f );
		for ( var k = 0; k < 5; k++ )
		{
			var a = MathX.Rad( -150f + k * 30f );
			var at = new Vector3( MathF.Cos( a ) * 2.55f, HipY + 0.6f, MathF.Sin( a ) * 2.1f + 0.15f );
			Sculpt.Limb( body, at + Vector3.Down * 0.55f, at + Vector3.Up * 0.55f, 0.42f, 0.42f, glassJar, "Jar" );
			Sculpt.Limb( body, at + Vector3.Up * 0.55f, at + Vector3.Up * 0.72f, 0.46f, 0.46f, brassClean, "Jar Lid" );
			Sculpt.Blob( body, at, new Vector3( 0.35f, 0.2f, 0.2f ), Sculpt.Glow( k % 2 == 0 ? Goo : new Color( 1f, 0.5f, 0.85f ), 1.6f ), name: "Specimen" );
		}
		Sculpt.Limb( body, new Vector3( 2.1f, HipY + 1.3f, -1.3f ), new Vector3( 2.3f, HipY - 0.6f, -1.5f ), 0.28f, 0.2f, leather, "Knife Sheath" );
		Sculpt.Limb( body, new Vector3( 2.1f, HipY + 1.3f, -1.3f ), new Vector3( 2.05f, HipY + 1.9f, -1.25f ), 0.12f, 0.12f, brassClean, "Knife Handle" );
		Parts( chest, TorsoIndex, Vector3.Down, 3.4f, 3.1f, 2, Vector3.Up * 1.6f );
		var hips = CreaturePart.Create( this, TorsoIndex, "Diver Hips", 2.2f );
		body.AddChild( hips );
		hips.Position = new Vector3( 0f, HipY + 0.6f, 0f );

		// ---- The corselet: a brass yoke over the shoulders, its rim bolted with wing nuts, brass brails on the front ----
		SmoothKit.Ball( chest, new Vector3( 0f, 2.6f, 0f ), new Vector3( 7.4f, 2.4f, 6.2f ), brass, null, "Corselet" );
		SmoothKit.Ball( chest, new Vector3( 0f, 2.15f, 0f ), new Vector3( 7.55f, 0.55f, 6.35f ), brassClean, null, "Corselet Rim" );
		for ( var k = 0; k < 14; k++ )
		{
			var a = k / 14f * MathF.Tau;
			var p = new Vector3( MathF.Cos( a ) * 3.65f, 2.2f, MathF.Sin( a ) * 3.05f );
			SmoothKit.Ball( chest, p, new Vector3( 0.32f, 0.3f, 0.32f ), brassClean, null, "Bolt" );
			SmoothKit.Ball( chest, p + Vector3.Up * 0.25f, new Vector3( 0.6f, 0.14f, 0.18f ), brassClean, Basis.FromEuler( new Vector3( 0f, -a, 0f ) ), "Wing Nut" );
		}
		foreach ( var x in new[] { -1f, 1f } ) SmoothKit.Ball( chest, new Vector3( x * 1.9f, 2.4f, -2.75f ), new Vector3( 1.5f, 0.55f, 0.3f ), brassClean, null, "Brail" );
		// The neck ring the helmet screws onto.
		Sculpt.Limb( chest, new Vector3( 0f, 3.35f, 0f ), new Vector3( 0f, 3.85f, 0f ), 2.25f, 2.2f, brassClean, "Neck Ring" );

		// ---- The helmet: a tall bonnet, one great bolted porthole, two barred side ports, a lamp on top ----
		helmet = Sculpt.Joint( chest, new Vector3( 0f, 5.45f, 0f ), "Helmet" );
		helmet.Scale = Vector3.One * HelmetScale;
		SmoothKit.Ball( helmet, Vector3.Zero, new Vector3( 5f, 5.3f, 5f ), brass, null, "Bonnet" );
		SmoothKit.Ball( helmet, new Vector3( 0f, -1.7f, 0f ), new Vector3( 4.7f, 1.4f, 4.7f ), brass, null, "Bonnet Skirt" );
		Sculpt.Limb( helmet, new Vector3( 0f, -0.08f, 0f ), new Vector3( 0f, 0.08f, 0f ), 2.52f, 2.52f, brassClean, "Seam Band" );
		// The porthole stands out of the bonnet as a short brass tunnel: dark at the back, the eye inside, a bulging glass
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
		var almond = new Node3D { Name = "Alien Eye" };
		eyeBall.AddChild( almond );
		Sculpt.Blob( almond, Vector3.Zero, new Vector3( 1.45f, 2.1f, 0.7f ), eyeGlow, name: "Eye Rim" );
		Sculpt.Blob( almond, new Vector3( 0f, 0f, -0.1f ), new Vector3( 1.22f, 1.85f, 0.7f ), black, name: "Eye" );
		Sculpt.Blob( almond, new Vector3( 0.28f, 0.45f, -0.42f ), Vector3.One * 0.22f, Sculpt.Glow( Colors.White, 2f ), name: "Glint" );
		almond.Rotation = new Vector3( 0f, 0f, MathX.Rad( 20f ) );
		glass = Sculpt.Joint( helmet, new Vector3( 0f, 0.1f, PortZ - 0.05f ), "Glass" );
		// Smoked glass: nothing of the face shows through it, only a faint glow inside that flares as the flash charges.
		glassPaint = new StandardMaterial3D { AlbedoColor = new Color( 0.03f, 0.08f, 0.07f ), Roughness = 0.04f, Metallic = 0.55f, RimEnabled = true, Rim = 0.7f, RimTint = 0.3f,
			ClearcoatEnabled = true, Clearcoat = 1f, EmissionEnabled = true, Emission = Goo, EmissionEnergyMultiplier = 0.15f };
		glassMesh = SmoothKit.Ball( glass, Vector3.Zero, new Vector3( 3.05f, 3.05f, 0.55f ), glassPaint, null, "Porthole Glass" );
		SmoothKit.Ball( glass, new Vector3( -0.55f, 0.6f, -0.3f ), new Vector3( 0.7f, 0.35f, 0.05f ), Sculpt.Glow( new Color( 0.85f, 1f, 0.95f ), 0.6f ), Basis.FromEuler( new Vector3( 0f, 0f, 0.6f ) ), "Glass Glint" );
		almond.Visible = false;   // hidden behind the glass until it shatters
		face = almond;
		foreach ( var x in new[] { -1f, 1f } )
		{
			var port = new Vector3( x * 2.35f, 0.3f, -0.4f );
			var turn = UpAlong( new Vector3( x, 0f, -0.15f ) );
			SmoothKit.Ball( helmet, port, new Vector3( 1.6f, 0.45f, 1.6f ), brassClean, turn, "Side Port" );
			SmoothKit.Ball( helmet, port + new Vector3( x * 0.18f, 0f, 0f ), new Vector3( 1.2f, 0.12f, 1.2f ), dark, turn, "Side Port Glass" );
			for ( var b = -1; b <= 1; b++ ) Sculpt.Limb( helmet, port + new Vector3( x * 0.28f, -0.62f, b * 0.33f ), port + new Vector3( x * 0.28f, 0.62f, b * 0.33f ), 0.07f, 0.07f, brassClean, "Bar" );
		}
		// Valves: the air inlet at the back, an exhaust on the side; the lamp on top.
		SmoothKit.Ball( helmet, new Vector3( 1.7f, 1.4f, 1.5f ), new Vector3( 0.7f, 0.9f, 0.7f ), brassClean, null, "Exhaust Valve" );
		Sculpt.Limb( helmet, new Vector3( 0f, 2.4f, 0f ), new Vector3( 0f, 2.9f, 0f ), 0.45f, 0.45f, brassClean, "Lamp Post" );
		Sculpt.Limb( helmet, new Vector3( 0f, 2.9f, 0.1f ), new Vector3( 0f, 2.9f, -0.9f ), 0.55f, 0.65f, brass, "Lamp" );
		SmoothKit.Ball( helmet, new Vector3( 0f, 2.9f, -0.95f ), new Vector3( 1.1f, 1.1f, 0.25f ), Sculpt.Glow( new Color( 1f, 0.92f, 0.65f ), 3f ), null, "Lamp Lens" );
		var lamp = new SpotLight3D { LightColor = new Color( 1f, 0.9f, 0.65f ), LightEnergy = 4f, SpotRange = 30f, SpotAngle = 24f, ShadowEnabled = false };
		helmet.AddChild( lamp );
		lamp.Position = new Vector3( 0f, 2.9f, -1.1f );
		lamp.Rotation = new Vector3( MathX.Rad( -18f ), 0f, 0f );
		Growth( helmet, new Vector3( -1.5f, 1.9f, 1.1f ), new Vector3( -0.5f, 0.8f, 0.4f ).Normalized(), 1 );
		Growth( helmet, new Vector3( 1.2f, -1.4f, -1.9f ), new Vector3( 0.4f, -0.3f, -0.8f ).Normalized(), 0 );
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
		Sculpt.Limb( tank, new Vector3( 0f, -2.1f, 0f ), new Vector3( 0f, 2.1f, 0f ), 1.25f, 1.25f, brass, "Tank" );
		SmoothKit.Ball( tank, new Vector3( 0f, 2.1f, 0f ), new Vector3( 2.5f, 1.3f, 2.5f ), brass, null, "Tank Top" );
		SmoothKit.Ball( tank, new Vector3( 0f, -2.1f, 0f ), new Vector3( 2.5f, 1.1f, 2.5f ), brass, null, "Tank Bottom" );
		foreach ( var y in new[] { -1.3f, 0f, 1.3f } ) Sculpt.Limb( tank, new Vector3( 0f, y - 0.12f, 0f ), new Vector3( 0f, y + 0.12f, 0f ), 1.32f, 1.32f, brassClean, "Tank Band" );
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
			for ( var k = 1; k <= steps; k++ )
			{
				var t = k / (float)steps;
				var p = (1f - t) * (1f - t) * from + 2f * (1f - t) * t * mid + t * t * to;
				hoses[side].Add( Sculpt.Limb( chest, prev, p, 0.34f, 0.34f, rubber, "Hose" ) );
				hoses[side].Add( Sculpt.Limb( chest, p - (p - prev).Normalized() * 0.07f, p + (p - prev).Normalized() * 0.07f, 0.4f, 0.4f, brassClean, "Hose Rib" ) );
				if ( k % 2 == 1 )
				{
					var part = CreaturePart.Create( this, HoseLIndex + side, side == 0 ? "Diver Hose L" : "Diver Hose R", 0.6f );
					chest.AddChild( part );
					part.Position = (prev + p) * 0.5f;
					hoseParts[side].Add( part );
				}
				prev = p;
			}
			hoses[side].Add( SmoothKit.Ball( chest, from, Vector3.One * 0.75f, brassClean, null, "Hose Fitting" ) );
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
			Sculpt.Limb( elbows[side], Vector3.Down * (Forearm - 0.65f), Vector3.Down * (Forearm - 0.1f), 0.98f, 0.92f, rubber, "Cuff" );
			Sculpt.Limb( elbows[side], Vector3.Down * (Forearm - 0.35f), Vector3.Down * (Forearm - 0.2f), 1f, 1f, brassClean, "Wrist Band" );
			hands[side] = Sculpt.Joint( elbows[side], Vector3.Down * (Forearm + 0.6f), "Hand" );
			SmoothKit.Ball( hands[side], new Vector3( 0f, 0.15f, 0f ), new Vector3( 1.8f, 1.6f, 1.4f ), canvasDark, null, "Palm" );
			for ( var f = 0; f < 3; f++ )
			{
				var fx = (f - 1f) * 0.5f;
				var tipAt = new Vector3( fx * 1.1f, -1.25f, -0.35f );
				SmoothKit.Tube( hands[side], new Vector3( fx, -0.4f, -0.1f ), tipAt, 0.34f, 0.3f, canvasDark, "Finger" );
				SmoothKit.Ball( hands[side], tipAt, Vector3.One * 0.6f, canvasDark, null, "Finger Tip" );
			}
			SmoothKit.Tube( hands[side], new Vector3( -x * 0.7f, 0f, -0.3f ), new Vector3( -x * 1.05f, -0.6f, -0.75f ), 0.36f, 0.3f, canvasDark, "Thumb" );
			Parts( shoulders[side], ArmIndex, Vector3.Down, UpperArm, 1.2f, 2 );
			Parts( elbows[side], ArmIndex, Vector3.Down, Forearm + 0.6f, 1.05f, 2 );
		}
		Growth( shoulders[0], new Vector3( -0.6f, 0.9f, 0.6f ), new Vector3( -0.3f, 1f, 0.2f ).Normalized(), 2 );
		netPole = Sculpt.Joint( hands[1], Vector3.Zero, "Net Pole" );
		var wood = Sculpt.Paint( new Color( 0.45f, 0.3f, 0.16f ), 0.8f );
		Sculpt.Limb( netPole, new Vector3( 0f, 0f, 2f ), new Vector3( 0f, 0f, -9f ), 0.24f, 0.2f, wood, "Pole" );
		foreach ( var z in new[] { 1.4f, -1.4f, -8.6f } ) Sculpt.Limb( netPole, new Vector3( 0f, 0f, z - 0.15f ), new Vector3( 0f, 0f, z + 0.15f ), 0.3f, 0.3f, brassClean, "Pole Band" );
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
			Sculpt.Limb( hoop, new Vector3( MathF.Cos( a ) * 2.15f, 0f, MathF.Sin( a ) * 2.15f ), new Vector3( MathF.Cos( a ) * 0.6f, -3.3f, MathF.Sin( a ) * 0.6f ), 0.04f, 0.04f, cord, "Cord" );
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
		if ( face is not null && IsInstanceValid( face ) ) face.Visible = true;   // the eye at last
		gore?.GooBurst( at, Forward, new Color( 0.7f, 0.95f, 0.9f ), 16, 300f, 1f );
		for ( var i = 0; i < 20; i++ ) GpuFx.Bubble( at + Rng.InSphere( 1.2f ), Rng.Float( 0.1f, 0.3f ), Rng.Float( 0f, 0.4f ), Rng.Float( 1f, 2f ) );
	}

	/// <summary> Two-bone reach: the knee bends forward so the hip and the boot meet the given points. </summary>
	void Leg( int side, Vector3 hip, Vector3 ankle )
	{
		var forward = Forward;
		var to = ankle - hip;
		var d = MathF.Min( to.Length(), Thigh + Shin - 0.01f );
		var dir = to.Normalized();
		var a = MathF.Acos( MathX.Clamp( (Thigh * Thigh + d * d - Shin * Shin) / (2f * Thigh * d), -1f, 1f ) );
		var bendAxis = dir.Cross( forward ).SafeNormal();
		if ( bendAxis == Vector3.Zero ) bendAxis = GlobalBasis.X;
		var thighDir = dir.Rotated( bendAxis, -a );
		var knee = hip + thighDir * Thigh;
		thighs[side].GlobalTransform = new Transform3D( DownAlong( thighDir, forward ), hip );
		shins[side].GlobalTransform = new Transform3D( DownAlong( (ankle - knee).Normalized(), forward ), knee );
	}

	/// <summary> A basis whose -Y runs along `down`, its -Z as near `forward` as it can. </summary>
	static Basis DownAlong( Vector3 down, Vector3 forward )
	{
		var y = -down.Normalized();
		var z = (-forward - y * (-forward).Dot( y )).SafeNormal();
		if ( z == Vector3.Zero ) z = Vector3.Back;
		return new Basis( y.Cross( z ), y, z );
	}

	void Animate( float dt )
	{
		if ( body is null ) return;
		var t = (float)Clock.Now;
		var a = (float)sinceAct;
		var basis = GlobalBasis.Orthonormalized();
		var right = basis.X;
		var forward = Forward;
		if ( !feetSet )
		{
			for ( var s = 0; s < 2; s++ ) foot[s] = GlobalPosition + right * (s == 0 ? -HipX : HipX) + Vector3.Up * AnkleY;
			feetSet = true;
		}

		// ---- Feet: step when a boot is left far behind where it would rest; one at a time ----
		var stride = 3.2f;
		for ( var s = 0; s < 2; s++ )
		{
			var rest = GlobalPosition + right * (s == 0 ? -HipX : HipX) + forward * moving * 1.4f;
			rest = rest with { Y = GroundAt( rest ) + AnkleY };
			var other = 1 - s;
			var stomping = act == Act.Stomp && s == StompFoot;
			if ( stomping )
			{
				// Up high, then down hard where it stands.
				var lift = a < StompLift ? SmoothKit.Ease( a / (StompLift * 0.8f) ) : MathF.Max( 0f, 1f - (a - StompLift) * 12f );
				var plant = stompPlant;
				foot[s] = plant + Vector3.Up * 4.5f * lift - forward * 0.6f * lift;
				if ( a >= StompLift ) foot[s] = plant;
				stepT[s] = 1f;
				continue;
			}
			if ( stepT[s] < 1f )
			{
				stepT[s] = MathF.Min( 1f, stepT[s] + dt / 0.55f );
				var p = stepFrom[s].Lerp( stepTo[s], SmoothKit.Ease( stepT[s] ) );
				foot[s] = p + Vector3.Up * MathF.Sin( stepT[s] * MathF.PI ) * 1.4f;
				if ( stepT[s] >= 1f ) { Sfx.Play( "kraken_slam", foot[s], 0.35f, 1.6f ); SeaStir.SiltRing( foot[s] with { Y = foot[s].Y - AnkleY }, 0.5f ); }
				continue;
			}
			if ( foot[s].DistanceTo( rest ) > stride * (0.5f + 0.5f * MathF.Abs( moving )) + 0.4f && stepT[other] >= 1f && act != Act.Dead )
			{
				stepT[s] = 0f;
				stepFrom[s] = foot[s];
				stepTo[s] = rest + (rest - foot[s]).Flat().SafeNormal() * 0.6f;
				stepTo[s] = stepTo[s] with { Y = GroundAt( stepTo[s] ) + AnkleY };
			}
		}

		// ---- The body over the feet: bob with the steps, lean into the move ----
		var mid = (foot[0] + foot[1]) * 0.5f;
		canvasMat?.SetShaderParameter( "ground_y", ground );
		canvasDarkMat?.SetShaderParameter( "ground_y", ground );
		var stepping = MathF.Max( stepT[0] < 1f ? MathF.Sin( stepT[0] * MathF.PI ) : 0f, stepT[1] < 1f ? MathF.Sin( stepT[1] * MathF.PI ) : 0f );
		var leanTo = moving * 0.08f;
		var hunchTo = 0f;
		var armLTo = 0.15f;
		var armRTo = 0.25f;
		var swingTo = 0f;
		var reachTo = 0f;
		switch ( act )
		{
			case Act.Stomp: leanTo = -0.08f; armLTo = 0.9f; break;
			case Act.Net:
				// The net back over the shoulder, then across in front, then down.
				if ( a < NetWindup ) { armRTo = 2.6f; swingTo = 1.3f; leanTo = -0.12f; }
				else if ( a < NetWindup + NetSwing ) { armRTo = 1.4f; swingTo = MathX.Lerp( 1.3f, -1.1f, (a - NetWindup) / NetSwing ); leanTo = 0.12f; }
				else { armRTo = 0.5f; swingTo = -0.6f; leanTo = 0.2f; hunchTo = 0.3f; }
				break;
			case Act.Jar:
				var phase = (a - JarAim) % 0.9f;
				armLTo = a < JarAim ? -0.3f : phase < 0.35f ? 2.8f : 1.2f;
				reachTo = a < JarAim ? 1f : 0f;
				break;
			case Act.Flash: leanTo = 0.18f; hunchTo = 0.35f; armLTo = 0.6f; armRTo = 0.6f; break;
			case Act.Stagger: leanTo = -0.12f + 0.06f * MathF.Sin( a * 5f ); armLTo = 2.4f; armRTo = 2.4f; hunchTo = -0.2f; break;
			case Act.Dead: leanTo = 0.35f * dying; hunchTo = 0.6f * dying; armLTo = 0f; armRTo = 0f; break;
		}
		SmoothKit.Spring( ref lean, ref leanV, leanTo, 2.2f, 0.6f, dt );
		SmoothKit.Spring( ref hunch, ref hunchV, hunchTo, 2.5f, 0.7f, dt );
		SmoothKit.Spring( ref armL, ref armLV, armLTo, 2.4f, 0.65f, dt );
		SmoothKit.Spring( ref armR, ref armRV, armRTo, act == Act.Net ? 3.2f : 2.4f, 0.65f, dt );
		SmoothKit.Spring( ref swing, ref swingV, swingTo, act == Act.Net && a >= NetWindup ? 5f : 2.5f, 0.75f, dt );
		SmoothKit.Spring( ref reach, ref reachV, reachTo, 3f, 0.7f, dt );
		bob = MathX.Lerp( bob, stepping * 0.35f, 1f - MathF.Exp( -10f * dt ) );
		var sink = act == Act.Dead ? dying * 3f : 0f;
		var pelvis = new Vector3( mid.X, GlobalPosition.Y + HipY - 0.35f + bob - sink, mid.Z );
		body.GlobalTransform = new Transform3D( basis, pelvis - Vector3.Up * HipY );
		chest.Rotation = new Vector3( -lean - hunch * 0.5f, 0f, 0.04f * MathF.Sin( t * 0.9f ) );
		helmet.Rotation = new Vector3( -hunch * 0.6f, 0.08f * MathF.Sin( t * 0.5f ), 0f );

		// Legs to the boots.
		for ( var s = 0; s < 2; s++ )
		{
			var hip = body.ToGlobal( new Vector3( s == 0 ? -HipX : HipX, HipY - 0.2f, 0f ) );
			var ankle = foot[s];
			if ( hip.DistanceTo( ankle ) > Thigh + Shin ) ankle = hip + (ankle - hip).Normalized() * (Thigh + Shin - 0.01f);
			Leg( s, hip, ankle );
			boots[s].GlobalTransform = new Transform3D( basis, ankle + Vector3.Down * 0.15f );
		}

		// Arms: hanging with a slow sway, raised by the moves; the right one swings the net.
		var walkSwing = MathF.Sin( t * 2.2f ) * 0.2f * MathF.Abs( moving );
		shoulders[0].Rotation = new Vector3( armL + walkSwing + reach * 0.4f, -reach * 0.3f, -0.25f - reach * 0.2f );
		shoulders[1].Rotation = new Vector3( armR - walkSwing, swing, 0.25f );
		elbows[0].Rotation = new Vector3( 0.35f + reach * 0.9f, 0f, 0f );
		elbows[1].Rotation = new Vector3( 0.4f, 0f, 0f );
		netPole.Rotation = new Vector3( -0.9f + armR * 0.2f, 0f, 0f );

		// The eye: it looks for the nearest player; it glows hot charging the flash.
		var charge = FlashCharging ? MathX.Clamp( a / FlashCharge, 0f, 1f ) : 0f;
		var flare = act == Act.Flash && a >= FlashCharge ? MathF.Max( 0f, 1f - (a - FlashCharge) * 2.5f ) : 0f;
		eyeGlow.EmissionEnergyMultiplier = 1.4f + charge * 8f + flare * 30f;
		if ( glassPaint is not null ) glassPaint.EmissionEnergyMultiplier = 0.15f + charge * 3f + flare * 12f + (Enraged ? 0.2f + 0.15f * MathF.Sin( t * 3f ) : 0f);
		if ( portLight is not null ) { portLight.LightEnergy = 2f + charge * 10f + flare * 40f; portLight.OmniRange = 9f + flare * 30f; }
		if ( Nearest is { } prey && eyeBall is not null )
		{
			var local = helmet.GlobalBasis.Orthonormalized().Inverse() * (prey.RealPosition + Vector3.Up - eyeBall.GlobalPosition).Normalized();
			eyeBall.Position = new Vector3( MathX.Clamp( local.X, -0.5f, 0.5f ) * 0.35f, 0.1f + MathX.Clamp( local.Y, -0.5f, 0.5f ) * 0.3f, -2.35f );
		}
		// Cut hoses whip and vent.
		for ( var s = 0; s < 2; s++ )
			if ( ventSide[s] && Rng.Float() < 0.5f )
				GpuFx.Bubble( chest.ToGlobal( new Vector3( s == 0 ? -0.9f : 0.9f, 6.1f, 1.45f ) ) + Rng.InSphere( 0.3f ), Rng.Float( 0.08f, 0.2f ), 0f, Rng.Float( 0.8f, 1.6f ) );
		if ( act == Act.Walk && Rng.Float() < dt * 1.5f ) GpuFx.Bubble( PortholeAt + Vector3.Up * 2.5f, Rng.Float( 0.12f, 0.25f ), 0f, 2f );
	}
}
