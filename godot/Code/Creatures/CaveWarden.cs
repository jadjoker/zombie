using Godot;

/// <summary>
/// The Cave Warden (user's ask: the old wave 25 boss made an Abyss mob at half its size): a pale cave lobster with two small
/// glowing alien eyes that stalks the nearest player through the maze. Its moves: a charge (it braces, then runs at where
/// the player stood; into rock it crashes and is dazed with its gill vents open, the weak spot, triple damage), a claw clap
/// in front (a shock ring that stuns; jump it), a tail flick of rubble at a player behind it, and Shell Up: under heavy
/// fire it tucks behind its claws for a moment and shots from the front bounce off (flank it or wait). Eyes and the brain
/// under glass in its back are weak spots too. Built in code (SmoothKit lofts, Sculpt shapes) at the boss's model size and
/// drawn at <see cref="Size"/>, facing -Z, standing on the floor.
/// </summary>
public partial class CaveWarden : Creature
{
	public static readonly List<CaveWarden> All = new();
	/// <summary> Drawn this much of the old boss's model (user's ask: half). Distances in the model's units are times this. </summary>
	public const float Size = 0.525f;               // half the old boss, then 5% up (user's asks)
	const float FeelerLength = 0.5f;               // the feelers at half their old length (user's ask)
	public override Color Blood => new( 0.35f, 0.62f, 1f );
	public override float AreaDamageScale => 0.8f;
	public override GibRecipe Gibs => GibRecipes.Crab( ShellColour, BellyColour, Blood );
	/// <summary> The gill vents, the eyes and the brain are the weak spots. </summary>
	public override bool WeakSpot( int index ) => index is 2 or 3 or 7 or 8;

	public float WalkSpeed = 3.2f;
	public float ChargeSpeed = 12f;
	public float ChargeDamage = 30f;
	public float ChargeMin = 6f, ChargeMax = 20f;   // it charges a player it can see between these
	public float ChargeCooldown = 5f;
	public float ClapRange = 3.6f;
	public float ClapDamage = 18f;
	public float ClapStun = 0.6f;
	public float ClapCooldown = 3.5f;
	public float FlickRange = 4f;
	public float FlickCooldown = 4.5f;
	public float RubbleDamage = 9f;
	public float DazeTime = 1.4f;   // playtest 12/2: it sat too long after a charge (was 2.6)
	public float GillOpenMultiplier = 3f;
	public float GillShutMultiplier = 0.6f;
	public float EyeMultiplier = 2f;
	public float BrainMultiplier = 2f;
	public float ShellMultiplier = 0.6f;
	public float ClawMultiplier = 0.4f;
	public float TailMultiplier = 0.8f;
	/// <summary> Shell Up: this share of its health taken inside <see cref="HeavyWindow"/> s makes it tuck in. </summary>
	public float HeavyShare = 0.15f, HeavyWindow = 1.5f;
	public float ShellUpTime = 1.8f, ShellUpCooldown = 8f;
	/// <summary> What a shot from in front does while the shell is up. </summary>
	public float ShellUpMultiplier = 0.1f;
	public const float BodyHeight = 1.9f;

	/// <summary> Tests: what it has done. </summary>
	public static int Charges, ChargeHits, Crashes, Claps, Flicks, RubbleHits, ShellUps, Bounced;

	static readonly Color ShellColour = new( 0.86f, 0.83f, 0.78f );
	static readonly Color BellyColour = new( 0.93f, 0.78f, 0.76f );
	static readonly Color GillColour = new( 0.4f, 0.9f, 1f );

	public enum Act { Stalk, Brace, Charge, Daze, Clap, Flick, ShellUp }
	Act act = Act.Stalk;
	TimeSince sinceAct;
	TimeSince sinceClap = 99f, sinceFlick = 99f, sinceCharge, sinceShellUp = 99f, sinceHit = 99f, sinceClick, sincePath = 99f, sinceProgress;
	float bestDistance = float.MaxValue;
	/// <summary> Tests: times it was moved on along its path after being stuck. </summary>
	public static int Unstuck;
	Vector3 target, chargeDir;
	bool struck;
	readonly HashSet<PlayerSurvivor> chargeHit = new();
	readonly List<(double at, float damage)> recentHits = new();
	Vector3[] path = Array.Empty<Vector3>();
	int pathAt;
	float gill, gillVel, clawOpen, clawVel, spread, spreadVel, rear, rearVel, curl, curlVel, gait, slump, slumpVel;
	Vector3 velocity;

	Node3D rig, body, head;
	readonly List<Node3D> legs = new();
	readonly List<Node3D> tail = new();
	readonly List<Node3D> antennae = new();
	readonly List<Node3D> gillFlaps = new();
	Node3D[] shoulder = new Node3D[2], elbow = new Node3D[2], finger = new Node3D[2];
	ShaderMaterial shell;
	StandardMaterial3D gillGlow, feelerGlow, mawGlow, eyeGlow, crackGlow;
	ShaderMaterial brain;
	Node3D brainNode;
	OmniLight3D brainLight;
	readonly List<Node3D> facePlates = new();
	float split, splitVel, sense, senseVel;
	const int FeelerPieces = 8;
	static readonly Color SenseGreen = new( 0.35f, 1f, 0.45f );
	OmniLight3D gillLight;

	public static CaveWarden Spawn( Node parent, Vector3 position, float maxHealth ) =>
		Place( new CaveWarden { Name = "Cave Warden" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Setup()
	{
		BeginSetup( 2000f );
		sinceCharge = ChargeCooldown * 0.5f;
		Build();
		GlobalPosition = GlobalPosition with { Y = Floor( GlobalPosition ) };
	}

	// ---- Looks ----

	static readonly Shader ShellShader = new()
	{
		Code = @"shader_type spatial;
uniform vec3 shell : source_color = vec3(0.86, 0.83, 0.78);
uniform vec3 deep : source_color = vec3(0.58, 0.5, 0.54);
uniform vec3 blush : source_color = vec3(0.95, 0.7, 0.68);
uniform vec3 rim_col : source_color = vec3(0.65, 0.85, 1.0);
uniform float flash = 0.0;
uniform float hurt = 0.0;
varying vec3 p;
float hash(vec3 q) { return fract(sin(dot(q, vec3(127.1, 311.7, 74.7))) * 43758.5453); }
float noise(vec3 q) {
	vec3 i = floor(q); vec3 f = fract(q); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1,0,0)), f.x), mix(hash(i + vec3(0,1,0)), hash(i + vec3(1,1,0)), f.x), f.y),
		mix(mix(hash(i + vec3(0,0,1)), hash(i + vec3(1,0,1)), f.x), mix(hash(i + vec3(0,1,1)), hash(i + vec3(1,1,1)), f.x), f.y), f.z);
}
void vertex() { p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz - NODE_POSITION_WORLD; }
void fragment() {
	float n = noise(p * 2.2) * 0.6 + noise(p * 6.0) * 0.3 + noise(p * 15.0) * 0.1;
	vec3 c = mix(shell, blush, smoothstep(0.55, 0.8, noise(p * 0.9 + 3.0)) * 0.5);
	// Pits and grooves of an old shell, darker in the dents.
	c = mix(c, deep, smoothstep(0.55, 0.75, n) * 0.55);
	c *= 0.85 + 0.15 * smoothstep(0.2, 0.6, n);
	c = mix(c, c * 0.45 + vec3(0.12, 0.18, 0.32), hurt * smoothstep(0.45, 0.7, noise(p * 3.0 + 9.0)));
	float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
	ALBEDO = mix(c, vec3(2.0), flash);
	ROUGHNESS = 0.55 - 0.25 * n;
	EMISSION = rim_col * rim * 0.45 + c * 0.07;
}",
	};

	static readonly Shader BrainShader = new()
	{
		Code = @"shader_type spatial;
uniform float beat = 0.0;
uniform float sense = 0.0;
varying vec3 lp;
void vertex() { lp = VERTEX; VERTEX += NORMAL * beat * 0.04; }
void fragment() {
	// Winding folds as dark grooves, the glow brightest in the ridges.
	vec2 q = vec2(lp.x * 3.0 + lp.y * 2.0, lp.z) * 26.0;
	float w = sin(q.x + sin(q.y * 0.9) * 2.2) + sin(q.y * 1.1 + sin(q.x * 1.3) * 2.0);
	float ridge = smoothstep(0.0, 0.6, abs(w));
	vec3 c = mix(vec3(0.05, 0.25, 0.08), vec3(0.45, 1.0, 0.5), ridge);
	ALBEDO = c * 0.5;
	ROUGHNESS = 0.2;
	SPECULAR = 0.7;
	EMISSION = c * (0.5 + beat * 0.5 + sense * 0.9) * ridge;
}",
	};

	void Build()
	{
		shell = new ShaderMaterial { Shader = ShellShader };
		var belly = Sculpt.Paint( BellyColour, 0.6f );
		var milk = new StandardMaterial3D { AlbedoColor = new Color( 0.92f, 0.94f, 0.96f ), Roughness = 0.08f, ClearcoatEnabled = true, Clearcoat = 1f, EmissionEnabled = true, Emission = new Color( 0.6f, 0.7f, 0.8f ), EmissionEnergyMultiplier = 0.3f };
		var dark = Sculpt.Paint( new Color( 0.12f, 0.05f, 0.08f ), 0.7f );
		gillGlow = new StandardMaterial3D { AlbedoColor = GillColour, EmissionEnabled = true, Emission = GillColour, EmissionEnergyMultiplier = 0.4f, Roughness = 0.3f };

		rig = new Node3D { Name = "Rig", Scale = Vector3.One * Size };
		AddChild( rig );
		body = new Node3D { Name = "Body", Position = new Vector3( 0f, BodyHeight, 0f ) };
		rig.AddChild( body );

		// The carapace: one long loft, the rostrum spike out the front, a ridge down the top.
		var rings = SmoothKit.Smooth( new List<(float, float, float, float)>
		{
			(-1.5f, 0.85f, 0.75f, 0.05f), (-0.9f, 1.15f, 0.98f, 0.1f), (0f, 1.28f, 1.06f, 0.14f), (0.9f, 1.12f, 0.95f, 0.1f),
			(1.6f, 0.78f, 0.68f, 0f), (2.05f, 0.42f, 0.36f, -0.06f), (2.25f, 0.06f, 0.06f, -0.08f),
		}, 4 );
		var hull = SmoothKit.Put( body, SmoothKit.Cached( "warden carapace", () => SmoothKit.Loft( rings, 0f, 1f, 32 ) ), shell, "Carapace" );
		hull.Basis = new Basis( Vector3.Right, -MathF.PI / 2f );
		Sculpt.Cone( body, new Vector3( 0f, 0.05f, -2.1f ), new Vector3( 0f, 0.3f, -3.1f ), 0.22f, shell, 8, "Rostrum" );
		for ( var i = 0; i < 7; i++ )
		{
			if ( i is >= 3 and <= 5 ) continue;   // the brain window
			var z = -1.6f + i * 0.45f;
			Sculpt.Cone( body, new Vector3( 0f, 1.0f - MathF.Abs( z + 0.2f ) * 0.12f, z ), new Vector3( 0f, 1.32f - MathF.Abs( z + 0.2f ) * 0.12f, z + 0.15f ), 0.1f, shell, 6, "Ridge Spine" );
		}
		// The groove across the back where the head meets the body, and the belly plates underneath.
		SmoothKit.Ball( body, new Vector3( 0f, -0.55f, -0.1f ), new Vector3( 1.9f, 0.8f, 3.2f ), belly, null, "Belly" );

		// The head: long glowing feelers, four plates over the face that split open into jaws as it claps and charges, and
		// two small glowing alien eyes (the mob pass: it sees now).
		head = Sculpt.Joint( body, new Vector3( 0f, 0f, -1.7f ), "Head" );
		feelerGlow = new StandardMaterial3D { AlbedoColor = ShellColour, EmissionEnabled = true, Emission = SenseGreen, EmissionEnergyMultiplier = 0.4f, Roughness = 0.4f };
		foreach ( var x in new[] { -1f, 1f } )
		{
			var a = Sculpt.Joint( head, new Vector3( x * 0.22f, 0.2f, -0.6f ), x < 0f ? "Feeler L" : "Feeler R" );
			antennae.Add( a );
			var parent = a;
			var dir = new Vector3( x * 0.6f, 0.3f, -0.8f ).Normalized();
			for ( var k = 0; k < FeelerPieces; k++ )
			{
				var step = dir * (1.3f - k * 0.08f) * FeelerLength;
				SmoothKit.Tube( parent, Vector3.Zero, step, 0.055f - k * 0.0045f, 0.05f - k * 0.0045f, feelerGlow, "Feeler Piece" );
				var next = Sculpt.Joint( parent, step, "Feeler Joint" );
				antennae.Add( next );
				parent = next;
				dir = (dir + new Vector3( x * 0.1f, -0.06f, 0.06f )).Normalized();
			}
			SmoothKit.Ball( parent, Vector3.Zero, Vector3.One * 0.09f, feelerGlow, null, "Feeler Tip" );
			for ( var k = 0; k < 3; k++ )
				SmoothKit.Tube( head, new Vector3( x * (0.12f + k * 0.08f), -0.3f, -0.55f ), new Vector3( x * (0.14f + k * 0.1f), -0.75f, -0.75f - k * 0.05f ), 0.05f, 0.03f, belly, "Mouth Part" );
		}
		Sculpt.Blob( head, new Vector3( 0f, -0.25f, -0.55f ), new Vector3( 0.4f, 0.25f, 0.2f ), dark, name: "Mouth" );
		// The face: a glowing green maw ringed with teeth behind four plates set in an X (the rostrum rides between the
		// top two). Shut they close into a blunt point; attacking they split wide.
		mawGlow = new StandardMaterial3D { AlbedoColor = new Color( 0.1f, 0.3f, 0.12f ), EmissionEnabled = true, Emission = SenseGreen, EmissionEnergyMultiplier = 0.6f };
		var fang = Sculpt.Paint( new Color( 0.95f, 0.93f, 0.85f ), 0.3f );
		Sculpt.Blob( head, new Vector3( 0f, 0.05f, -0.5f ), new Vector3( 0.6f, 0.55f, 0.2f ), mawGlow, name: "Maw" );
		for ( var i = 0; i < 10; i++ )
		{
			var a = i / 10f * MathF.Tau;
			var at = new Vector3( MathF.Cos( a ) * 0.3f, 0.05f + MathF.Sin( a ) * 0.28f, -0.55f );
			Sculpt.Cone( head, at, at * new Vector3( 0.4f, 1f, 1f ) + new Vector3( 0f, 0.05f - MathF.Sin( a ) * 0.18f, -0.12f ), 0.04f, fang, 5, "Maw Tooth" );
		}
		for ( var k = 0; k < 4; k++ )
		{
			var turn = MathF.PI / 4f + k * MathF.PI / 2f;
			var hinge = new Node3D { Name = "Face Plate Hinge", Basis = new Basis( Vector3.Back, turn ) };
			head.AddChild( hinge );
			hinge.Position = new Vector3( -MathF.Sin( turn ) * 0.36f, 0.05f + MathF.Cos( turn ) * 0.32f, -0.4f );
			var plate = new Node3D { Name = "Face Plate" };
			hinge.AddChild( plate );
			SmoothKit.Ball( plate, new Vector3( 0f, 0f, -0.42f ), new Vector3( 0.5f, 0.16f, 0.95f ), shell, null, "Plate" );
			for ( var i = 0; i < 3; i++ )
				Sculpt.Cone( plate, new Vector3( (i - 1) * 0.13f, -0.06f, -0.3f - i % 2 * 0.2f ), new Vector3( (i - 1) * 0.1f, -0.3f, -0.42f - i % 2 * 0.2f ), 0.035f, fang, 5, "Plate Fang" );
			facePlates.Add( plate );
		}
		// The eyes: one a side on the front of the carapace, a slanted black almond on a glowing green rim like the other
		// enemies', on a short stalk. Shot together they are one weak spot (part 7).
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		eyeGlow = new StandardMaterial3D { AlbedoColor = SenseGreen, EmissionEnabled = true, Emission = SenseGreen, EmissionEnergyMultiplier = 1.2f };
		foreach ( var x in new[] { -1f, 1f } )
		{
			var stalkFrom = new Vector3( x * 0.42f, 0.55f, -1.55f );
			var stalkTo = new Vector3( x * 0.62f, 0.95f, -1.75f );
			SmoothKit.Tube( body, stalkFrom, stalkTo, 0.12f, 0.1f, shell, "Eye Stalk" );
			var eye = new Node3D { Name = "Eye", Position = stalkTo };
			body.AddChild( eye );
			eye.Basis = new Basis( new Quaternion( Vector3.Back, new Vector3( x * 0.5f, 0.2f, -1f ).Normalized() ) ) * new Basis( Vector3.Back, -x * MathX.Rad( 38f ) );
			Sculpt.Blob( eye, Vector3.Zero, new Vector3( 0.24f, 0.4f, 0.2f ), eyeGlow, name: "Eye Rim" );
			Sculpt.Blob( eye, new Vector3( 0f, 0f, 0.05f ), new Vector3( 0.19f, 0.34f, 0.18f ), black, name: "Almond" );
		}
		var eyePart = CreaturePart.Create( this, 7, "Warden Eyes", 0.45f );
		body.AddChild( eyePart );
		eyePart.Position = new Vector3( 0f, 0.95f, -1.75f );

		// The brain: a glowing green lump of folds under see-through plates in a window in the back of the shell,
		// showing through. It throbs, and quickens when it hears.
		brain = new ShaderMaterial { Shader = BrainShader };
		var glass = new StandardMaterial3D
		{
			AlbedoColor = new Color( 0.75f, 0.9f, 0.95f, 0.22f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f,
			Metallic = 0.3f, RimEnabled = true, Rim = 0.6f, CullMode = BaseMaterial3D.CullModeEnum.Back,
		};
		brainNode = new Node3D { Name = "Brain", Position = new Vector3( 0f, 1.17f, 0.2f ) };
		body.AddChild( brainNode );
		SmoothKit.Ball( brainNode, new Vector3( -0.17f, 0f, 0f ), new Vector3( 0.45f, 0.4f, 1.25f ), brain, null, "Brain Lobe" );
		SmoothKit.Ball( brainNode, new Vector3( 0.17f, 0f, 0f ), new Vector3( 0.45f, 0.4f, 1.25f ), brain, null, "Brain Lobe" );
		SmoothKit.Ball( brainNode, new Vector3( 0f, -0.05f, 0.55f ), new Vector3( 0.4f, 0.3f, 0.4f ), brain, null, "Brain Stem" );
		for ( var k = 0; k < 3; k++ )
		{
			var z = -0.4f + k * 0.42f;
			var pane = SmoothKit.Ball( body, new Vector3( 0f, 1.25f - MathF.Abs( z - 0.2f ) * 0.08f, z + 0.2f ), new Vector3( 1.0f, 0.42f, 0.5f ), glass, null, "Brain Pane" );
			pane.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		}
		// Cracks in the shell running out from the window, glowing with the same light.
		crackGlow = new StandardMaterial3D { AlbedoColor = new Color( 0.1f, 0.35f, 0.15f ), EmissionEnabled = true, Emission = SenseGreen, EmissionEnergyMultiplier = 0.3f };
		var crackRandom = new Random( 25 );
		for ( var k = 0; k < 9; k++ )
		{
			var a = k / 9f * MathF.Tau + (float)crackRandom.NextDouble() * 0.4f;
			var from = new Vector2( MathF.Cos( a ) * 0.5f, MathF.Sin( a ) * 0.75f );
			for ( var j = 0; j < 3; j++ )
			{
				var bend = a + ((float)crackRandom.NextDouble() - 0.5f) * 0.9f;
				var len = 0.22f + (float)crackRandom.NextDouble() * 0.2f;
				var to = from + new Vector2( MathF.Cos( bend ), MathF.Sin( bend ) * 1.4f ) * len;
				var mid = (from + to) / 2f;
				var r = new Vector2( mid.X / 1.28f, mid.Y / 1.6f ).Length();
				if ( r > 0.85f ) break;
				var y = 0.1f + 1.06f * MathF.Sqrt( MathF.Max( 0.05f, 1f - r * r ) );
				var dir = to - from;
				Sculpt.Blob( body, new Vector3( mid.X, y, mid.Y + 0.2f ), new Vector3( 0.025f, 0.03f, dir.Length() + 0.03f ), crackGlow,
					new Basis( Vector3.Up, MathF.Atan2( dir.X, dir.Y ) ) * new Basis( Vector3.Right, -mid.Y * 0.5f ) * Basis.FromEuler( new Vector3( 0f, 0f, -mid.X * 0.7f ) ), "Crack" );
				from = to;
			}
		}
		brainLight = new OmniLight3D { Name = "Brain Light", LightColor = SenseGreen, LightEnergy = 0.2f, OmniRange = 2.2f * Size, ShadowEnabled = false, Position = new Vector3( 0f, 1.35f, 0.2f ) };
		body.AddChild( brainLight );
		var brainPart = CreaturePart.Create( this, 8, "Warden Brain", 0.6f );
		brainNode.AddChild( brainPart );

		// The gill vents: three glowing slits down each side, each under a flap of shell that lifts while it listens.
		foreach ( var x in new[] { -1f, 1f } )
		{
			for ( var k = 0; k < 3; k++ )
			{
				var at = new Vector3( x * 1.18f, -0.05f - k * 0.05f, -0.6f + k * 0.5f );
				var slit = Sculpt.Blob( body, at, new Vector3( 0.12f, 0.28f, 0.42f ), gillGlow, name: "Gill" );
				var flap = Sculpt.Joint( body, at + new Vector3( 0f, 0.2f, 0f ), "Gill Flap" );
				Sculpt.Blob( flap, new Vector3( x * 0.06f, -0.15f, 0f ), new Vector3( 0.12f, 0.34f, 0.5f ), shell, name: "Flap" );
				flap.SetMeta( "side", x );
				gillFlaps.Add( flap );
			}
			var part = CreaturePart.Create( this, x < 0f ? 2 : 3, x < 0f ? "Warden Gills L" : "Warden Gills R", 0.65f );
			body.AddChild( part );
			part.Position = new Vector3( x * 1.15f, -0.1f, -0.1f );
		}
		gillLight = new OmniLight3D { Name = "Gill Light", LightColor = GillColour, LightEnergy = 0.4f, OmniRange = 6f * Size, ShadowEnabled = false, Position = new Vector3( 0f, -0.2f, 0f ) };
		body.AddChild( gillLight );

		// The claws: a shoulder, an arm, a huge pincer with a finger that opens.
		for ( var side = 0; side < 2; side++ )
		{
			var x = side == 0 ? -1f : 1f;
			shoulder[side] = Sculpt.Joint( body, new Vector3( x * 0.85f, -0.3f, -1.5f ), "Shoulder" );
			SmoothKit.Tube( shoulder[side], Vector3.Zero, new Vector3( x * 0.9f, 0.15f, -0.9f ), 0.32f, 0.28f, shell, "Upper Arm" );
			elbow[side] = Sculpt.Joint( shoulder[side], new Vector3( x * 0.9f, 0.15f, -0.9f ), "Elbow" );
			SmoothKit.Tube( elbow[side], Vector3.Zero, new Vector3( -x * 0.2f, 0f, -1.2f ), 0.28f, 0.34f, shell, "Forearm" );
			var wrist = Sculpt.Joint( elbow[side], new Vector3( -x * 0.2f, 0f, -1.2f ), "Wrist" );
			SmoothKit.Ball( wrist, new Vector3( 0f, 0f, -0.6f ), new Vector3( 0.95f, 0.75f, 1.5f ), shell, null, "Palm" );
			// The fixed finger and the moving one, toothed along the inside.
			SmoothKit.Tube( wrist, new Vector3( -x * 0.15f, -0.12f, -1.1f ), new Vector3( -x * 0.1f, -0.2f, -2.2f ), 0.24f, 0.08f, shell, "Fixed Finger" );
			finger[side] = Sculpt.Joint( wrist, new Vector3( x * 0.2f, 0.15f, -1.1f ), "Finger" );
			SmoothKit.Tube( finger[side], Vector3.Zero, new Vector3( -x * 0.05f, 0.05f, -1.1f ), 0.22f, 0.07f, shell, "Moving Finger" );
			for ( var k = 0; k < 4; k++ )
			{
				Sculpt.Cone( finger[side], new Vector3( -x * 0.12f, -0.05f, -0.25f - k * 0.22f ), new Vector3( -x * 0.32f, -0.08f, -0.3f - k * 0.22f ), 0.05f, belly, 5, "Claw Tooth" );
				Sculpt.Cone( wrist, new Vector3( -x * 0.05f, -0.05f, -1.35f - k * 0.2f ), new Vector3( x * 0.12f, 0f, -1.4f - k * 0.2f ), 0.05f, belly, 5, "Claw Tooth" );
			}
			var clawPart = CreaturePart.Create( this, side == 0 ? 5 : 6, side == 0 ? "Warden Claw L" : "Warden Claw R", 0.85f );
			wrist.AddChild( clawPart );
			clawPart.Position = new Vector3( 0f, 0f, -0.8f );
		}

		// Eight walking legs: a hip that swings, a thigh up and out, a shin down to the floor.
		for ( var k = 0; k < 8; k++ )
		{
			var x = k < 4 ? -1f : 1f;
			var z = -0.9f + (k % 4) * 0.6f;
			var hip = Sculpt.Joint( body, new Vector3( x * 0.95f, -0.45f, z ), "Hip" );
			var knee = new Vector3( x * 1.05f, 0.35f, 0f );
			SmoothKit.Tube( hip, Vector3.Zero, knee, 0.13f, 0.11f, shell, "Thigh" );
			SmoothKit.Tube( hip, knee, new Vector3( x * 1.75f, -BodyHeight + 0.45f, (k % 4 - 1.5f) * 0.2f ), 0.11f, 0.04f, shell, "Shin" );
			hip.SetMeta( "side", x );
			legs.Add( hip );
		}

		// The tail: five plated segments that curl, and a fan of five blades.
		Node3D link = Sculpt.Joint( body, new Vector3( 0f, 0.05f, 1.45f ), "Tail" );
		for ( var k = 0; k < 5; k++ )
		{
			var r = MathX.Lerp( 0.95f, 0.55f, k / 4f );
			SmoothKit.Ball( link, new Vector3( 0f, 0f, 0.4f ), new Vector3( r * 2.1f, r * 1.4f, 0.95f ), shell, null, "Tail Plate" );
			SmoothKit.Ball( link, new Vector3( 0f, -r * 0.35f, 0.4f ), new Vector3( r * 1.7f, r * 0.8f, 0.85f ), belly, null, "Tail Belly" );
			tail.Add( link );
			if ( k == 2 )
			{
				var tailPart = CreaturePart.Create( this, 4, "Warden Tail", 0.95f );
				link.AddChild( tailPart );
				tailPart.Position = new Vector3( 0f, 0f, 0.4f );
			}
			link = Sculpt.Joint( link, new Vector3( 0f, 0f, 0.75f ), "Tail Link" );
		}
		for ( var k = 0; k < 5; k++ )
		{
			var a = (k - 2f) * 0.42f;
			SmoothKit.Fin( link, new Vector3( 0f, 0f, 0.1f ), SmoothKit.Aim( new Vector3( MathF.Sin( a ), 0f, MathF.Cos( a ) ), Vector3.Up ), 1.0f, 0.55f, shell, 0.05f );
		}
		tail.Add( link );

		// What else can be shot: the head (0) and the carapace (1).
		var headPart = CreaturePart.Create( this, 0, "Warden Head", 0.95f );
		head.AddChild( headPart );
		headPart.Position = new Vector3( 0f, 0.15f, -0.2f );
		var bodyPart = CreaturePart.Create( this, 1, "Warden Carapace", 1.3f );
		body.AddChild( bodyPart );
		bodyPart.Position = new Vector3( 0f, 0.1f, 0.1f );
	}

	// ---- Every frame ----

	/// <summary> How open the gills are (0 shut, 1 open, more while dazed). </summary>
	public float GillsOpen => gill;
	public bool GillsVulnerable => gill > 0.5f;
	public Act Doing => act;
	public Vector3 Target => target;
	/// <summary> The middle of its pincers, in the world. </summary>
	public Vector3 FrontAt => GlobalTransform * (new Vector3( 0f, 1.2f, -4.2f ) * Size);
	/// <summary> A point in its model's units, in the world. </summary>
	Vector3 At( float x, float y, float z ) => GlobalTransform * (new Vector3( x, y, z ) * Size);
	Vector3 Ahead => -GlobalBasis.Z.Flat().Normalized();

	public override void _Process( double delta )
	{
		if ( health is null || body is null ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		var t = (float)Clock.Now;
		var a = (float)sinceAct;

		// What the move wants of the body.
		var gillWant = act switch { Act.Daze => 1.4f, Act.Brace => 0.6f, Act.Stalk => 0.15f, _ => 0f };
		var clawWant = act switch { Act.Clap => a < 0.6f ? 1f : 0f, Act.Charge => 0.6f, Act.Brace => 0.8f, Act.ShellUp => 0f, Act.Stalk => 0.3f + 0.3f * MathF.Sin( t * 3f ), _ => 0.15f };
		var spreadWant = act switch { Act.Clap => a < 0.6f ? 1f : -0.35f, Act.Charge => -0.2f, Act.Brace => 0.4f, Act.Daze => 0.5f, Act.ShellUp => -0.9f, _ => 0f };
		var rearWant = act switch { Act.Brace => 0.35f, Act.Charge => -0.25f, Act.ShellUp => -0.35f, _ => 0f };
		var curlWant = act switch { Act.Flick => a < 0.4f ? 1f : -0.6f, Act.Charge => 0.25f, Act.ShellUp => 0.8f, _ => 0.1f + 0.05f * MathF.Sin( t * 0.8f ) };
		var slumpWant = act == Act.Daze ? 1f : 0f;
		SmoothKit.Spring( ref gill, ref gillVel, gillWant, 1.6f, 0.7f, dt );
		SmoothKit.Spring( ref clawOpen, ref clawVel, clawWant, act == Act.Clap && a >= 0.6f ? 7f : 2.5f, 0.55f, dt );
		SmoothKit.Spring( ref spread, ref spreadVel, spreadWant, act == Act.Clap && a >= 0.6f || act == Act.ShellUp ? 5f : 2f, 0.5f, dt );
		SmoothKit.Spring( ref rear, ref rearVel, rearWant, 1.8f, 0.6f, dt );
		SmoothKit.Spring( ref curl, ref curlVel, curlWant, act == Act.Flick && a >= 0.4f ? 5f : 1.8f, 0.45f, dt );
		SmoothKit.Spring( ref slump, ref slumpVel, slumpWant, 1.2f, 0.7f, dt );
		var splitWant = act switch { Act.Brace => 1f, Act.Clap => a < 0.6f ? 0.5f : 0f, Act.Charge => 0.4f, Act.Daze => 0.45f, _ => 0f };
		SmoothKit.Spring( ref split, ref splitVel, splitWant, 3f, 0.45f, dt );
		var angry = act is Act.Brace or Act.Charge or Act.Clap;
		SmoothKit.Spring( ref sense, ref senseVel, angry ? 1f : 0.2f, 3f, 0.7f, dt );

		Pose( t, dt );
		var flash = MathX.Clamp( 1f - (float)sinceHit / 0.1f, 0f, 1f );
		shell.SetShaderParameter( "flash", flash );
		shell.SetShaderParameter( "hurt", 1f - health.Fraction );
		var glow = MathX.Clamp( gill, 0f, 1.5f );
		gillGlow.EmissionEnergyMultiplier = 0.3f + glow * (3.2f + 0.8f * MathF.Sin( t * 6f ));
		gillLight.LightEnergy = 0.2f + glow * 1.8f;
		var heat = MathX.Clamp( sense, 0f, 1.2f );
		feelerGlow.EmissionEnergyMultiplier = 0.2f + heat * (1f + MathF.Sin( t * 18f ) * 0.3f);
		eyeGlow.EmissionEnergyMultiplier = 1f + heat * 2.5f;
		mawGlow.EmissionEnergyMultiplier = 0.3f + split * 3.5f;
		var beat = MathF.Pow( MathF.Max( 0f, MathF.Sin( t * (2.2f + heat * 5f) ) ), 6f );
		brain.SetShaderParameter( "beat", beat );
		crackGlow.EmissionEnergyMultiplier = 0.25f + beat * 0.3f + heat * 0.6f;
		brain.SetShaderParameter( "sense", heat );
		brainLight.LightEnergy = 0.15f + beat * 0.2f + heat * 0.4f;

		if ( IsDead ) return;
		if ( Puppet ) { PuppetFeet( dt ); return; }
		if ( Frozen ) return;
		Think( dt );
	}

	void Pose( float t, float dt )
	{
		var speed = velocity.Flat().Length() / Size;
		gait += dt * (1.2f + speed * 1.1f);
		body.Position = new Vector3( 0f, BodyHeight + rear * 0.6f - slump * 0.6f + MathF.Sin( gait * 2f ) * 0.04f * MathF.Min( 1f, speed ), 0f );
		body.Rotation = new Vector3( rear * 0.35f - slump * 0.12f, 0f, slump * 0.15f + MathF.Sin( gait ) * 0.02f * MathF.Min( 1f, speed ) );
		head.Rotation = new Vector3( act == Act.ShellUp ? -0.3f : 0f, MathF.Sin( t * 0.7f ) * 0.08f, 0f );
		for ( var i = 0; i < legs.Count; i++ )
		{
			var side = (float)legs[i].GetMeta( "side" );
			var phase = gait * 2f + (i % 4) * 1.6f + (side < 0f ? 0f : MathF.PI);
			var step = MathF.Min( 1f, speed / 3f + 0.1f );
			legs[i].Rotation = new Vector3( 0f, MathF.Sin( phase ) * 0.35f * step, side * (MathF.Max( 0f, MathF.Cos( phase ) ) * 0.25f * step - slump * 0.2f) );
		}
		for ( var i = 0; i < tail.Count; i++ )
			tail[i].Rotation = new Vector3( -curl * (i == 0 ? 0.25f : 0.38f) + MathF.Sin( t * 1.1f - i * 0.6f ) * 0.03f, MathF.Sin( t * 0.6f - i * 0.4f ) * 0.04f, 0f );
		for ( var s = 0; s < 2; s++ )
		{
			var x = s == 0 ? -1f : 1f;
			// Shell Up folds both claws in across the face (spread goes negative), the pincers shut.
			shoulder[s].Rotation = new Vector3( -rear * 0.5f - slump * -0.3f, -x * spread * 0.7f, 0f );
			elbow[s].Rotation = new Vector3( 0f, x * spread * 0.5f, 0f );
			finger[s].Rotation = new Vector3( 0f, -x * clawOpen * 0.55f, 0f );
		}
		// The feelers sway, point at the prey while it hunts and trail back in a charge.
		var per = antennae.Count / 2;
		for ( var i = 0; i < antennae.Count; i++ )
		{
			var side = i < per ? -1f : 1f;
			var k = i % per;
			var sweep = 0.05f * MathF.Sin( t * 2f + k ) + (k == 0 ? MathF.Sin( t * 0.9f + side ) * 0.2f : 0f);
			var back = act == Act.Charge ? 0.25f : act == Act.ShellUp ? 0.15f : 0f;
			var quiver = sense * 0.04f * MathF.Sin( t * 23f + i );
			antennae[i].Rotation = new Vector3( MathF.Sin( t * 1.7f - k * 0.7f ) * 0.05f + back * (k == 0 ? 3f : 0.3f) + quiver, (k == 0 ? sweep : sweep * 0.12f) + side * back + quiver, 0f );
		}
		// The face plates split open into four jaws.
		for ( var k = 0; k < facePlates.Count; k++ )
			facePlates[k].Rotation = new Vector3( -0.42f + split * 1.25f + MathF.Sin( t * 30f + k ) * 0.04f * split, 0f, 0f );
		brainNode.Scale = Vector3.One * (1f + MathF.Pow( MathF.Max( 0f, MathF.Sin( t * (2.2f + sense * 5f) ) ), 6f ) * 0.06f);
		foreach ( var flap in gillFlaps )
		{
			var side = (float)flap.GetMeta( "side" );
			flap.Rotation = new Vector3( 0f, 0f, side * MathX.Clamp( gill, 0f, 1.4f ) * 0.9f * (0.85f + 0.15f * MathF.Sin( t * 5f + flap.Position.Z * 4f )) );
		}
	}

	float Floor( Vector3 at )
	{
		var g = Sculpt.FloorBelow( this, at with { Y = at.Y + 2f }, 10f );
		return g == float.MinValue ? at.Y : g;
	}

	// ---- The brain ----

	void Think( float dt )
	{
		var a = (float)sinceAct;
		var wish = Vector3.Zero;
		var prey = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		switch ( act )
		{
			case Act.Stalk:
			{
				if ( prey is null ) break;
				var goal = prey.WorldPosition;
				var to = (goal - GlobalPosition).Flat();
				var d = to.Length();
				if ( sinceClick > 2.2f ) { sinceClick = 0f; Sfx.Play( "warden_listen", GlobalPosition + Vector3.Up, 0.5f, Rng.Float( 1.3f, 1.5f ) ); }
				if ( a > 0.4f && CloseMove( prey ) ) break;
				if ( a > 0.4f && sinceCharge > ChargeCooldown && d > ChargeMin && d < ChargeMax && Sees( goal ) )
				{
					target = goal;
					Begin( Act.Brace );
					break;
				}
				// Walks the navmesh to them (the maze's walls), straight on when it can see them close.
				var step = d < 4f || Sees( goal ) && d < 10f ? to : PathStep( goal );
				KeepComing( goal, d );
				if ( step.Length() > 1.2f ) { Face( step, 3f, dt ); wish = Ahead * WalkSpeed * MathX.Clamp( Ahead.Dot( step.Normalized() ) + 0.3f, 0f, 1f ); }
				else Face( to, 3f, dt );
				break;
			}
			case Act.Brace:
			{
				// Rears up, claws wide, jaws open: the tell. It keeps turning to them, then locks and goes.
				if ( prey is not null ) target = prey.WorldPosition;
				var to = (target - GlobalPosition).Flat();
				Face( to, 6f, dt );
				if ( a > 0.7f )
				{
					chargeDir = to.SafeNormal();
					if ( chargeDir.IsNearlyZero() ) chargeDir = Ahead;
					Begin( Act.Charge );
				}
				break;
			}
			case Act.Charge:
			{
				// Straight at where they stood when it went: side-step it.
				Face( chargeDir, 6f, dt );
				wish = chargeDir * ChargeSpeed * MathX.Clamp( a / 0.3f, 0.2f, 1f );
				ChargeContact();
				var from = GlobalPosition + Vector3.Up * 0.7f;
				var wall = Trace.Ray( this, from, from + chargeDir * 2.4f, Layers.World );
				if ( wall.Hit && a > 0.15f ) { Crash( wall.HitPosition ); break; }
				var past = (target - GlobalPosition).Flat().Dot( chargeDir ) < -3f;
				if ( past || a > 2.4f ) Begin( Act.Stalk );
				break;
			}
			case Act.Daze:
				if ( a > DazeTime ) Begin( Act.Stalk );
				break;
			case Act.Clap:
				if ( !struck && a >= 0.6f )
				{
					struck = true;
					Claps++;
					Sfx.Play( "warden_clap", FrontAt, 0.8f, Rng.Float( 1.15f, 1.3f ) );
					var at = FrontAt with { Y = Floor( FrontAt ) };
					if ( ShockRing.Send( GetTree().CurrentScene, at, 10f, ClapRange + 1.5f, ClapDamage, ClapStun, this ) is { } ring ) ring.FromCentre = true;
					SeaStir.Push( at, 5f, 0.6f );
					SeaStir.SiltRing( at, 0.9f );
					ShakeNear( at, 8f, 0.35f );
				}
				if ( a > 1.2f ) Begin( Act.Stalk );
				break;
			case Act.Flick:
				if ( !struck && a >= 0.4f )
				{
					struck = true;
					Flicks++;
					Sfx.Play( "creature_attack", GlobalPosition, 0.8f, 0.6f );
					ThrowRubble( prey );
				}
				if ( a > 1f ) Begin( Act.Stalk );
				break;
			case Act.ShellUp:
				if ( prey is not null ) Face( (prey.WorldPosition - GlobalPosition).Flat(), 2.5f, dt );
				if ( a > ShellUpTime ) Begin( Act.Stalk );
				break;
		}
		Move( wish, dt );
	}

	/// <summary> A player in front gets the claws, one behind the tail. True if it started one. </summary>
	bool CloseMove( PlayerSurvivor prey )
	{
		var to = (prey.RealPosition - GlobalPosition).Flat();
		var d = to.Length();
		var front = to.Normalized().Dot( Ahead );
		if ( d < ClapRange && front > 0.35f && sinceClap > ClapCooldown ) { Begin( Act.Clap ); return true; }
		if ( d < FlickRange && front < -0.35f && sinceFlick > FlickCooldown ) { Begin( Act.Flick ); return true; }
		return false;
	}

	/// <summary> A clear line from its eyes to a player's chest. </summary>
	bool Sees( Vector3 player )
	{
		var eye = At( 0f, BodyHeight + 1f, -1.7f );
		return !Trace.Ray( this, eye, player + Vector3.Up, Layers.World ).Hit;
	}

	/// <summary> Which way to walk to reach `goal` along the navmesh (replanned twice a second). Both ends are put on the
	/// navmesh first: from a spot just off it (a charge into a wall) the path came back empty and it walked into the rock. </summary>
	Vector3 PathStep( Vector3 goal )
	{
		if ( sincePath > 0.5f || pathAt >= path.Length )
		{
			sincePath = 0f;
			path = Nav.Path( this, Nav.Closest( this, GlobalPosition ), Nav.Closest( this, goal ) ) ?? Array.Empty<Vector3>();
			pathAt = 0;
		}
		while ( pathAt < path.Length && (path[pathAt] - GlobalPosition).Flat().Length() < 1.2f ) pathAt++;
		return pathAt < path.Length ? (path[pathAt] - GlobalPosition).Flat() : (goal - GlobalPosition).Flat();
	}

	/// <summary> Playtest 12/2: wardens never found the player and were the last two alive. It hunts from anywhere: if it
	/// has got no nearer for `StuckTime` while no player is close enough to see it, it is moved on along its path. </summary>
	void KeepComing( Vector3 goal, float d )
	{
		if ( d < bestDistance - 1f ) { bestDistance = d; sinceProgress = 0f; return; }
		if ( sinceProgress < StuckTime ) return;
		sinceProgress = 0f;
		bestDistance = d;
		foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive && p.RealPosition.DistanceTo( GlobalPosition ) < 18f ) return;
		var route = Nav.Path( this, Nav.Closest( this, GlobalPosition ), Nav.Closest( this, goal ) );
		if ( route is null || route.Length < 2 ) return;
		// Walk the route `UnstuckHop` metres on and stand there.
		var left = UnstuckHop;
		var at = route[0];
		for ( var i = 1; i < route.Length && left > 0f; i++ )
		{
			var leg = route[i] - at;
			var len = leg.Length();
			if ( len >= left ) { at += leg / len * left; left = 0f; break; }
			at = route[i];
			left -= len;
		}
		if ( at.DistanceTo( goal ) < 10f ) return;
		Unstuck++;
		GlobalPosition = at with { Y = Floor( at ) };
		velocity = Vector3.Zero;
		path = Array.Empty<Vector3>();
	}
	const float StuckTime = 4f, UnstuckHop = 10f;

	void Move( Vector3 wish, float dt )
	{
		velocity = velocity.Lerp( wish, 1f - MathF.Exp( -(act == Act.Charge ? 5f : 3f) * dt ) );
		if ( act is Act.Daze or Act.Clap or Act.Flick or Act.Brace or Act.ShellUp ) velocity = velocity.Lerp( Vector3.Zero, 1f - MathF.Exp( -6f * dt ) );
		var next = GlobalPosition + velocity.Flat() * dt;
		var from = GlobalPosition + Vector3.Up * 0.7f;
		// Into a wall it slides along it rather than stopping dead (it used to stand facing a maze wall for good).
		if ( act != Act.Charge && velocity.LengthSquared() > 0.01f && Trace.Ray( this, from, from + velocity.Flat().SafeNormal() * 1.8f, Layers.World ) is { Hit: true } wallHit )
		{
			var n = wallHit.Normal.Flat().SafeNormal();
			var into = velocity.Flat().Dot( n );
			if ( into < 0f ) velocity -= n * into;
			next = GlobalPosition + velocity.Flat() * dt;
			if ( Trace.Ray( this, from, from + velocity.Flat().SafeNormal() * 1.2f, Layers.World ).Hit ) next = GlobalPosition;
		}
		next = Sculpt.InBounds( next );
		GlobalPosition = next with { Y = MathX.Lerp( GlobalPosition.Y, Floor( next ), 1f - MathF.Exp( -10f * dt ) ) };
		// Players are shoved out of its body (they walk through creatures otherwise).
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var away = (p.RealPosition - GlobalPosition).Flat();
			var d = away.Length();
			if ( d < 1.3f && d > 0.01f && p.RealPosition.Y < GlobalPosition.Y + 1.7f ) NetPlayer.Push( c, away / d * (1.3f - d) * 12f * dt );
		}
	}

	/// <summary> Whoever is in the way of a charge is run down, once a charge. </summary>
	void ChargeContact()
	{
		var front = At( 0f, 1.4f, -3.2f );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || chargeHit.Contains( p ) ) continue;
			var chest = p.RealPosition + Vector3.Up * 1f;
			if ( chest.DistanceTo( front ) > 1.6f && chest.DistanceTo( GlobalPosition + Vector3.Up * 0.8f ) > 1.4f ) continue;
			chargeHit.Add( p );
			ChargeHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = ChargeDamage, Attacker = this, Position = chest, Origin = GlobalPosition } );
			c.Velocity += chargeDir * 7f + Vector3.Up * 3f;
			p.Juice?.Shake( 0.6f );
			Sfx.Play( "crab_snap", chest, 1f, 0.7f );
		}
	}

	/// <summary> A charge into rock: it slams to a stop, dust comes down, and it is dazed, gills wide open. </summary>
	void Crash( Vector3 at )
	{
		Crashes++;
		velocity = Vector3.Zero;
		Begin( Act.Daze );
		Sfx.Play( "rock_crumble", at, 0.9f, 1f );
		Sfx.Play( "leviathan_crash", at, 0.35f, 2f );
		var recipe = GibRecipes.CaveRock();
		for ( var i = 0; i < 3; i++ )
			GibKit.Chips( recipe, at + Vector3.Up * Rng.Float( 1f, 3.5f ) + Rng.InSphere( 0.8f ), Vector3.Down, Vector3.Down, Rng.Float( 0.1f, 0.25f ), 1, 0.5f );
		var dust = SeaStir.SiltColour( at );
		for ( var i = 0; i < 6; i++ )
			GpuFx.SandPuff( at + Rng.InSphere( 1.3f ) + Vector3.Up * Rng.Float( 0.3f, 2.5f ), Rng.InSphere( 0.8f ), dust, Rng.Float( 6f, 12f ), Rng.Float( 1.2f, 2f ) );
		SeaStir.SiltRing( GlobalPosition, 1f );
		ShakeNear( at, 12f, 0.4f );
	}

	static void ShakeNear( Vector3 at, float range, float amount )
	{
		foreach ( var p in PlayerSurvivor.All )
			if ( p.IsAlive && p.RealPosition.DistanceTo( at ) < range ) p.Juice?.Shake( amount * (1f - p.RealPosition.DistanceTo( at ) / range) + 0.1f );
	}

	/// <summary> Tail flick: rubble thrown back at whoever is behind it. </summary>
	void ThrowRubble( PlayerSurvivor prey )
	{
		var start = At( 0f, 1.2f, 4.5f );
		var aim = prey is not null ? prey.RealPosition + Vector3.Up : start + GlobalBasis.Z * 4f;
		for ( var i = 0; i < 3; i++ )
		{
			var to = aim + Rng.InSphere( 1.2f ).Flat();
			var flat = (to - start).Flat();
			var time = MathX.Clamp( flat.Length() / 10f, 0.3f, 1f );
			var v = flat / time + Vector3.Up * (0.5f * WardenRubble.Gravity * time + (to.Y - start.Y) / time);
			WardenRubble.Throw( GetTree().CurrentScene, start + Rng.InSphere( 0.3f ), v, Puppet ? 0f : RubbleDamage, this, 0.6f );
		}
		SeaStir.SiltRing( start with { Y = Floor( start ) }, 0.7f );
	}

	void Begin( Act next )
	{
		act = next;
		sinceAct = 0f;
		struck = false;
		switch ( next )
		{
			case Act.Brace:
				Sfx.Play( "warden_charge", GlobalPosition + Vector3.Up, 0.8f, Rng.Float( 1.2f, 1.35f ) );
				break;
			case Act.Charge:
				Charges++;
				sinceCharge = 0f;
				chargeHit.Clear();
				break;
			case Act.Clap: sinceClap = 0f; break;
			case Act.Flick: sinceFlick = 0f; break;
			case Act.ShellUp:
				ShellUps++;
				sinceShellUp = 0f;
				Sfx.Play( "shell_crack", GlobalPosition + Vector3.Up, 0.7f, 0.6f );
				break;
		}
	}

	/// <summary> Tests and the dev menu: start a move now (a charge goes at `at`). </summary>
	public void Force( Act next, Vector3? at = null )
	{
		if ( at is { } p ) target = p;
		if ( next == Act.Charge ) chargeDir = (target - GlobalPosition).Flat().SafeNormal();
		Begin( next );
	}

	// ---- Online ----

	Vector3 lastPuppetAt;
	void PuppetFeet( float dt )
	{
		velocity = (GlobalPosition - lastPuppetAt) / MathF.Max( dt, 0.001f );
		lastPuppetAt = GlobalPosition;
		// Its claps and flicks show here; only the host's do harm.
		var a = (float)sinceAct;
		if ( !struck && act == Act.Clap && a >= 0.6f ) { struck = true; Sfx.Play( "warden_clap", FrontAt, 0.8f, 1.2f ); ShockRing.Send( GetTree().CurrentScene, FrontAt with { Y = Floor( FrontAt ) }, 10f, ClapRange + 1.5f, 0f, 0f, this ); }
		if ( !struck && act == Act.Flick && a >= 0.4f ) { struck = true; ThrowRubble( PlayerSurvivor.FindNearestAlive( GlobalPosition ) ); }
	}

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( target.X ); s.Add( target.Y ); s.Add( target.Z );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 5 ) return;
		var next = (Act)(int)s[0];
		target = new Vector3( s[2], s[3], s[4] );
		var changed = next != act;
		if ( changed ) { if ( next == Act.Daze ) Crash( FrontAt ); else Begin( next ); }
		act = next;
		NetTimer( ref sinceAct, s[1], changed );
	}

	// ---- Hits and death ----

	/// <summary> Shell Up turns a shot that comes from in front of it. </summary>
	bool FromFront( Vector3 origin ) => (origin - GlobalPosition).Flat().SafeNormal().Dot( Ahead ) > 0.2f;

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;
		if ( IsDead ) return;
		NoteShot( direction, position, origin );
		sinceHit = 0f;
		var gills = index is 2 or 3;
		var open = gills && GillsVulnerable;
		var scale = index switch
		{
			2 or 3 => open ? GillOpenMultiplier : GillShutMultiplier,
			4 => TailMultiplier,
			5 or 6 => ClawMultiplier,
			7 => EyeMultiplier,
			8 => BrainMultiplier,
			_ => ShellMultiplier,
		};
		var weak = open || index is 7 or 8;
		// Shell Up: shots from the front bounce off its claws (behind, the brain and the tail are open).
		if ( act == Act.ShellUp && FromFront( origin ) && index != 8 )
		{
			scale = ShellUpMultiplier;
			weak = false;
			Bounced++;
			if ( Rng.Float() < 0.4f ) Sfx.Play( "shell_crack", position, 0.5f, Rng.Float( 1.3f, 1.6f ) );
			Fx.ImpactWorld( position, -direction );
		}
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = damage * scale, Position = position, Origin = origin, Attacker = shooter } );
		if ( gibs++ % 3 == 0 ) GibKit.Chips( weak ? GibRecipes.Crab( ShellColour, BellyColour, Blood ) : GibRecipes.CaveRock(), position, -direction, direction, weak ? 0.12f : 0.06f, 1, 0.5f );
		if ( !weak && scale < 0.7f && Rng.Float() < 0.25f ) Sfx.Play( "shell_crack", position, 0.5f, Rng.Float( 0.9f, 1.1f ) );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, weak, scoreHit );
		if ( !killed ) HeavyFire( damage * scale );
	}
	int gibs;

	/// <summary> Too much damage too fast and it tucks in behind its claws (not mid charge or dazed). </summary>
	void HeavyFire( float damage )
	{
		var now = Clock.Now;
		recentHits.Add( (now, damage) );
		recentHits.RemoveAll( h => now - h.at > HeavyWindow );
		if ( Puppet || act is Act.Charge or Act.Daze or Act.ShellUp || sinceShellUp < ShellUpCooldown || health is null ) return;
		var sum = 0f;
		foreach ( var h in recentHits ) sum += h.damage;
		if ( sum < health.MaxHealth * HeavyShare ) return;
		recentHits.Clear();
		Begin( Act.ShellUp );
	}

	protected override void OnDied()
	{
		RaiseKilled();
		Sfx.Play( "warden_scream", GlobalPosition, 0.6f, 1.4f );
		var recipe = Gibs;
		GibKit.Burst( recipe, At( 0f, 1.6f, -2.5f ), lastShotDirection, 0.3f, 6, 0.6f );
		GibKit.Burst( recipe, At( 0f, 1.6f, 2f ), lastShotDirection, 0.3f, 6, 0.6f );
		AlienBlast.Spawn( GetTree().CurrentScene, body.GlobalPosition, 0.7f );
		QueueFree();
	}
}

/// <summary> A lump of rock the Cave Warden's tail throws: it arcs, hurts a player it hits, and breaks on the floor. </summary>
public partial class WardenRubble : Node3D
{
	public const float Gravity = 9f;
	Vector3 velocity;
	float damage, age;
	Node3D owner;

	public static void Throw( Node parent, Vector3 at, Vector3 velocity, float damage, Node3D owner, float size = 1f )
	{
		var r = new WardenRubble { Name = "Warden Rubble", velocity = velocity, damage = damage, owner = owner };
		parent.AddChild( r );
		r.GlobalPosition = at;
		Sculpt.Blob( r, Vector3.Zero, Vector3.One * Rng.Float( 0.45f, 0.7f ) * size, Abyss.RockPaint, new Basis( Rng.OnSphere(), Rng.Float( 0f, 3f ) ), "Rock" );
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		velocity += Vector3.Down * Gravity * dt;
		var next = GlobalPosition + velocity * dt;
		var hit = Trace.Ray( this, GlobalPosition, next, Layers.World );
		if ( damage > 0f )
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( !p.IsAlive || (p.RealPosition + Vector3.Up).DistanceTo( next ) > 1.1f ) continue;
				CaveWarden.RubbleHits++;
				p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = IsInstanceValid( owner ) ? owner : null, Position = next, Origin = GlobalPosition } );
				p.Juice?.Shake( 0.3f );
				Break( next );
				return;
			}
		if ( hit.Hit || age > 4f ) { Break( hit.Hit ? hit.HitPosition : next ); return; }
		GlobalPosition = next;
		Rotation += Vector3.One * dt * 3f;
	}

	void Break( Vector3 at )
	{
		GibKit.Chips( GibRecipes.CaveRock(), at, Vector3.Up, velocity.SafeNormal(), 0.12f, 2, 0.5f );
		Sfx.Play( "rock_crumble", at, 0.4f, Rng.Float( 1.1f, 1.3f ) );
		QueueFree();
	}
}
