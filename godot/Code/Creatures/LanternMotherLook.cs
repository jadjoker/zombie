using Godot;

/// <summary>
/// The Lantern Mother's look and motion: a giant angler queen built in code like the angler (`Angler`) at <see cref="Size"/>
/// times its units. A dark violet hide (the angler's skin shader, recoloured, with `wake` turning its veins and lights up when
/// she is Unveiled), pale veil fins down her back and sides that she sheds at half health, a cavern of a mouth on a hinged
/// jaw full of glowing needle teeth, the classic alien eyes, and her lure: a glowing bulb on a long jointed stalk arching
/// out over the mouth (the weak spot all fight). Unveiled, a second smaller lure grows beside it.
/// </summary>
public partial class LanternMother
{
	/// <summary> Drawn this many times the angler's model units. </summary>
	public const float Size = 3.6f;

	public static readonly Color LureColour = new( 0.78f, 1f, 0.5f );
	static readonly Color ToothColour = new( 0.96f, 0.93f, 0.8f );
	static readonly Color Violet = new( 0.3f, 0.1f, 0.45f );
	static readonly Color VeilColour = new( 0.85f, 0.8f, 0.95f );
	public override Color Blood => new( 0.55f, 1f, 0.45f );
	public override GibRecipe Gibs => GibRecipes.Angler( Blood, Violet, new Color( 0.12f, 0.35f, 0.45f ), ToothColour );

	Node3D body, jaw, tailFin;
	readonly List<Node3D> stalk = new();
	readonly List<Node3D> stalk2 = new();
	readonly List<Node3D> pectorals = new();
	readonly List<MeshInstance3D> veils = new();
	Node3D lure, lure2;
	OmniLight3D lureLight, lure2Light;
	StandardMaterial3D lureGlow, toothGlow;
	ShaderMaterial skin;
	CreaturePart lure2Part;
	float jawOpen, jawVel, lurePulse, lureVel, lureDrop, lureDropVel, pitch, pitchVel, shake, wake, grow;
	float puff, puffVel;   // the Snuffing Breath: she swells drawing the water in, and empties as she blows
	float flare, flareVel, roll, rollVel, lastYaw, sunGlow, dim;   // fins spread or wrapped, banking into turns, the Drowned Sun, gone dark

	static readonly Vector3 Hinge = new( 0f, -0.32f, -0.12f );
	static readonly Vector3 StalkBase = new( 0f, 0.82f, -0.38f );
	static readonly Vector3[] StalkSegments = { new( 0f, 0.42f, -0.1f ), new( 0f, 0.36f, -0.34f ), new( 0f, 0.1f, -0.46f ), new( 0f, -0.2f, -0.36f ), new( 0f, -0.22f, -0.12f ) };

	/// <summary> A point in her model's units (as the angler's), in the world. </summary>
	Vector3 At( float x, float y, float z ) => body.GlobalTransform * new Vector3( x, y, z );
	public Vector3 MouthAt => body is null ? GlobalPosition : At( 0f, -0.3f - jawOpen * 0.15f, -0.95f );
	/// <summary> The lure's glowing bulb, in the world. </summary>
	public Vector3 LureAt => lure is not null && IsInstanceValid( lure ) ? lure.GlobalPosition : GlobalPosition;
	public Vector3 Forward => -GlobalBasis.Z.Normalized();

	void Build()
	{
		var shader = new Shader
		{
			Code = Angler.SkinShader.Code
				.Replace( "uniform float bruise = 0.0;", "uniform float bruise = 0.0;\nuniform float wake = 0.4;" )
				.Replace( "EMISSION = glow * (", "EMISSION = glow * wake * (" ),
		};
		skin = new ShaderMaterial { Shader = shader };
		skin.SetShaderParameter( "navy", new Color( 0.06f, 0.02f, 0.12f ) );
		skin.SetShaderParameter( "teal", new Color( 0.22f, 0.1f, 0.36f ) );
		skin.SetShaderParameter( "belly_col", new Color( 0.55f, 0.6f, 0.75f ) );
		skin.SetShaderParameter( "spot", new Color( 0.95f, 0.7f, 0.2f ) );
		skin.SetShaderParameter( "glow", LureColour );
		var mouth = Sculpt.Paint( new Color( 0.18f, 0.02f, 0.1f ), 0.45f );
		var throat = Sculpt.Glow( new Color( 0.25f, 0.6f, 0.2f ), 0.6f );
		var gum = Sculpt.Paint( new Color( 0.5f, 0.1f, 0.3f ), 0.35f );
		toothGlow = Sculpt.Glow( ToothColour, 0.6f );
		var fins = SmoothKit.FinMaterial( Violet, new Color( 0.95f, 0.75f, 0.3f ), 0.8f, 0.35f );
		var veil = SmoothKit.FinMaterial( VeilColour, new Color( 0.7f, 1f, 0.6f ), 0.45f, 0.5f );

		body = new Node3D { Name = "Body", Scale = Vector3.One * Size };
		AddChild( body );
		var rings = SmoothKit.Smooth( new List<(float, float, float, float)>
		{
			(-1.18f, 0.05f, 0.08f, 0.12f), (-0.98f, 0.15f, 0.25f, 0.08f), (-0.62f, 0.38f, 0.58f, 0.03f), (-0.2f, 0.58f, 0.86f, 0f),
			(0.2f, 0.66f, 0.95f, -0.02f), (0.5f, 0.64f, 0.88f, -0.08f), (0.72f, 0.54f, 0.68f, -0.15f), (0.86f, 0.36f, 0.42f, -0.24f), (0.92f, 0.14f, 0.16f, -0.3f),
		}, 4 );
		var hull = SmoothKit.Put( body, SmoothKit.Cached( "lantern mother body", () => SmoothKit.Loft( rings, 0f, 1f, 40 ) ), skin, "Hull" );
		hull.Basis = new Basis( Vector3.Right, -MathF.PI / 2f );

		// The mouth: a cavern across the front, a glowing throat deep in it, gums and an upper row of long needle teeth.
		Sculpt.Blob( body, new Vector3( 0f, -0.3f, -0.66f ), new Vector3( 1.08f, 0.54f, 0.64f ), mouth, name: "Maw" );
		Sculpt.Blob( body, new Vector3( 0f, -0.3f, -0.48f ), new Vector3( 0.6f, 0.34f, 0.36f ), throat, name: "Throat" );
		Sculpt.Blob( body, new Vector3( 0f, -0.08f, -0.62f ), new Vector3( 1.12f, 0.14f, 0.62f ), gum, name: "Gum" );
		Sculpt.Blob( body, new Vector3( 0f, -0.02f, -0.66f ), new Vector3( 1.18f, 0.16f, 0.66f ), skin, name: "Lip" );
		var random = new Random( 25 );
		for ( var i = 0; i <= 18; i++ )
		{
			var s = i / 9f - 1f;
			var root = new Vector3( 0.52f * s, -0.1f, -0.3f - 0.62f * (1f - s * s) );
			var length = (i % 2 == 0 ? 0.46f : 0.24f) * (1.15f - 0.35f * MathF.Abs( s )) * (0.85f + 0.3f * (float)random.NextDouble());
			Sculpt.Cone( body, root, root + new Vector3( s * 0.04f, -length, -0.05f ), 0.025f + length * 0.07f, toothGlow, 6, "Tooth" );
		}
		// A crown of spines down the back, like a queen's.
		for ( var i = 0; i < 7; i++ )
		{
			var z = -0.3f + i * 0.15f;
			var y = 0.96f - MathF.Pow( (z - 0.05f) * 1.4f, 2f ) * 0.9f;
			Sculpt.Cone( body, new Vector3( 0f, y - 0.04f, z ), new Vector3( 0f, y + 0.3f - i * 0.025f, z + 0.12f ), 0.045f, toothGlow, 6, "Spine" );
		}

		// The jaw: a jutting underbite on a hinge, long crooked teeth standing up.
		jaw = Sculpt.Joint( body, Hinge, "Jaw" );
		Sculpt.Blob( jaw, new Vector3( 0f, -0.2f, -0.6f ), new Vector3( 1.14f, 0.36f, 1.16f ), skin, name: "Chin" );
		Sculpt.Blob( jaw, new Vector3( 0f, -0.12f, -0.6f ), new Vector3( 0.94f, 0.16f, 0.96f ), mouth, name: "Tongue" );
		Sculpt.Blob( jaw, new Vector3( 0f, -0.07f, -0.62f ), new Vector3( 1.16f, 0.12f, 1.2f ), gum, name: "Lower Gum" );
		for ( var i = 0; i <= 14; i++ )
		{
			var s = i / 7f - 1f;
			var root = new Vector3( 0.5f * s, -0.06f, -0.2f - 0.84f * (1f - s * s) );
			var length = (i % 2 == 0 ? 0.66f : 0.34f) * (1.2f - 0.4f * MathF.Abs( s )) * (0.8f + 0.4f * (float)random.NextDouble());
			var tip = root + new Vector3( s * 0.06f + ((float)random.NextDouble() - 0.5f) * 0.06f, length, -0.09f - length * 0.25f );
			Sculpt.Cone( jaw, root, tip, 0.03f + length * 0.07f, toothGlow, 6, "Fang" );
		}

		// The eyes: the classic alien almonds on glowing rims, set in bulbs high on the head.
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f, Metallic = 0.2f };
		var rim = Sculpt.Glow( new Color( 0.3f, 1f, 0.35f ), 2.5f );
		foreach ( var x in new[] { -1f, 1f } )
		{
			var eye = new Node3D { Name = "Alien Eye", Position = new Vector3( x * 0.32f, 0.44f, -0.56f ) };
			body.AddChild( eye );
			eye.Basis = new Basis( new Quaternion( Vector3.Back, new Vector3( x * 0.75f, 0.12f, -0.65f ).Normalized() ) ) * new Basis( Vector3.Back, -x * MathX.Rad( 38f ) );
			SmoothKit.Ball( eye, new Vector3( 0f, 0f, -0.04f ), new Vector3( 0.38f, 0.5f, 0.32f ), skin, null, "Eye Bulb" );
			Sculpt.Blob( eye, new Vector3( 0f, 0f, 0.13f ), new Vector3( 0.26f, 0.52f, 0.1f ), rim, name: "Eye Rim" );
			Sculpt.Blob( eye, new Vector3( 0f, 0f, 0.145f ), new Vector3( 0.22f, 0.48f, 0.11f ), black, name: "Eye" );
			var part = CreaturePart.Create( this, x < 0f ? 2 : 3, x < 0f ? "Mother Eye L" : "Mother Eye R", 0.2f );
			body.AddChild( part );
			part.Position = eye.Position;
		}

		// Fins, the tail fan, and the veils (pale see-through skin she sheds when Unveiled).
		foreach ( var x in new[] { -1f, 1f } )
		{
			var pivot = Sculpt.Joint( body, new Vector3( x * 0.6f, -0.22f, 0.05f ), x < 0f ? "Pectoral L" : "Pectoral R" );
			SmoothKit.Fin( pivot, Vector3.Zero, SmoothKit.Aim( new Vector3( x, -0.25f, 0.7f ), Vector3.Up ), 0.65f, 0.6f, fins );
			pectorals.Add( pivot );
			veils.Add( SmoothKit.Fin( body, new Vector3( x * 0.62f, 0.25f, 0.1f ), SmoothKit.Aim( new Vector3( x, 0.2f, 0.9f ), Vector3.Up ), 0.95f, 0.7f, veil, 0.2f ) );
			veils.Add( SmoothKit.Fin( body, new Vector3( x * 0.5f, -0.55f, 0.3f ), SmoothKit.Aim( new Vector3( x * 0.5f, -1f, 0.8f ), Vector3.Forward ), 0.8f, 0.6f, veil, 0.2f ) );
		}
		veils.Add( SmoothKit.Fin( body, new Vector3( 0f, 0.9f, 0.2f ), SmoothKit.Aim( new Vector3( 0f, 0.8f, 1f ), Vector3.Right ), 0.9f, 0.7f, veil, 0.15f ) );
		SmoothKit.Fin( body, new Vector3( 0f, 0.6f, 0.62f ), SmoothKit.Aim( new Vector3( 0f, 0.6f, 1f ), Vector3.Right ), 0.5f, 0.45f, fins );
		tailFin = Sculpt.Joint( body, new Vector3( 0f, 0.12f, 1.16f ), "Tail Fin" );
		SmoothKit.Fin( tailFin, Vector3.Zero, SmoothKit.Aim( Vector3.Back, Vector3.Up ), 0.85f, 1f, fins, 0.05f );

		// The lure: a long jointed stalk off the brow arching out over the mouth, a glowing bulb with trailing filaments.
		lureGlow = Sculpt.Glow( LureColour, 5f );
		lure = BuildStalk( stalk, StalkBase, 1f, "Lure" );
		lureLight = new OmniLight3D { Name = "Lure Light", LightColor = LureColour, LightEnergy = 4f, OmniRange = 22f, ShadowEnabled = false };
		lure.AddChild( lureLight );
		var lurePart = CreaturePart.Create( this, 4, "Mother Lure", 0.22f );
		lure.AddChild( lurePart );
		// The second lure, grown when Unveiled: smaller, off to one side of the first.
		lure2 = BuildStalk( stalk2, StalkBase + new Vector3( 0.22f, -0.04f, 0.08f ), 0.7f, "Lure 2" );
		lure2Light = new OmniLight3D { Name = "Lure 2 Light", LightColor = LureColour, LightEnergy = 2f, OmniRange = 12f, ShadowEnabled = false };
		lure2.AddChild( lure2Light );
		stalk2[0].Scale = Vector3.One * 0.001f;
		stalk2[0].Visible = false;

		// What else can be shot: the head (0), the body (1), the jaw (5) and the mouth (6, a weak spot while she lunges).
		var headPart = CreaturePart.Create( this, 0, "Mother Head", 0.65f );
		body.AddChild( headPart );
		headPart.Position = new Vector3( 0f, 0.1f, -0.3f );
		var bodyPart = CreaturePart.Create( this, 1, "Mother Body", 0.7f );
		body.AddChild( bodyPart );
		bodyPart.Position = new Vector3( 0f, 0f, 0.4f );
		var jawPart = CreaturePart.Create( this, 5, "Mother Jaw", 0.42f );
		jaw.AddChild( jawPart );
		jawPart.Position = new Vector3( 0f, -0.2f, -0.6f );
		var mouthPart = CreaturePart.Create( this, 6, "Mother Mouth", 0.36f );
		body.AddChild( mouthPart );
		mouthPart.Position = new Vector3( 0f, -0.3f, -0.62f );
	}

	/// <summary> A stalk of joints from `root`, each with its piece, ending in a lure bulb (returned). </summary>
	Node3D BuildStalk( List<Node3D> joints, Vector3 root, float scale, string name )
	{
		var parent = Sculpt.Joint( body, root, name + " Stalk" );
		joints.Add( parent );
		for ( var i = 0; i < StalkSegments.Length; i++ )
		{
			var seg = StalkSegments[i] * scale;
			var r0 = MathX.Lerp( 0.07f, 0.03f, i / (float)StalkSegments.Length ) * scale;
			var r1 = MathX.Lerp( 0.07f, 0.03f, (i + 1f) / StalkSegments.Length ) * scale;
			SmoothKit.Tube( parent, Vector3.Zero, seg, r0, r1, skin, "Stalk Piece" );
			var next = Sculpt.Joint( parent, seg, $"{name} Stalk {i + 1}" );
			joints.Add( next );
			parent = next;
		}
		var bulb = new Node3D { Name = name, Position = new Vector3( 0f, -0.16f, 0f ) * scale };
		parent.AddChild( bulb );
		var glass = new StandardMaterial3D
		{
			AlbedoColor = new Color( 0.8f, 1f, 0.7f, 0.4f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			EmissionEnabled = true, Emission = LureColour, EmissionEnergyMultiplier = 1.5f, Roughness = 0.1f, RimEnabled = true, Rim = 0.8f,
		};
		glass.SetMeta( "no_caustics", true );
		SmoothKit.Ball( bulb, Vector3.Zero, Vector3.One * 0.3f * scale, glass, null, "Bulb" );
		SmoothKit.Ball( bulb, Vector3.Zero, Vector3.One * 0.17f * scale, lureGlow, null, "Glow" );
		for ( var k = 0; k < 5; k++ )
		{
			var a = k * MathF.Tau / 5f;
			var from = new Vector3( MathF.Cos( a ) * 0.08f, -0.1f, MathF.Sin( a ) * 0.08f ) * scale;
			SmoothKit.Tube( bulb, from, from * 2.2f + new Vector3( 0f, -0.32f - k % 2 * 0.1f, 0f ) * scale, 0.018f * scale, 0.006f * scale, lureGlow, "Filament" );
		}
		return bulb;
	}

	// ---- Motion ----

	/// <summary> How far the jaw is open (0 shut, 1 wide). </summary>
	public float JawOpen => jawOpen;
	public bool SecondLure => grow > 0.5f;

	void Pose( float t, float dt, float speed )
	{
		var a = (float)sinceAct;
		var jawWant = act switch
		{
			Act.Lunge => a < LungeWindUp ? 1.1f : 1.2f,
			Act.Hooks => a < 1.6f ? 1.1f : 0.3f,
			Act.Lure => 0.35f,
			Act.Breath => a < BreathWindUp ? 0.25f : 0.8f,
			Act.Snap => a < SnapWindUp ? 1.15f : 0.1f,
			Act.Brood => 0.5f,
			Act.Unveil => 0.9f,
			Act.Sunrise => a < RiseAt ? 0.4f : 1.2f,
			Act.Wisps => a < 0.9f ? 0.7f : 0.3f,
			Act.Gulp => a < GulpWindUp ? 1f : a < GulpWindUp + GulpTime ? 1.3f : a < GulpWindUp + GulpTime + 0.5f ? 0f : 1f,
			Act.Spores => 0.5f,
			Act.Hunt => HuntTell ? 1.2f : 0.1f,
			Act.LastLight => 0.25f + 0.5f * LastLightCharge,
			Act.Stunned => 0.75f + 0.1f * MathF.Sin( t * 3f ),
			_ => 0.12f + 0.06f * MathF.Sin( t * 0.9f ),
		};
		if ( bitAt > Clock.Now - 0.3 ) jawWant = 0f;
		SmoothKit.Spring( ref jawOpen, ref jawVel, jawWant, act is Act.Lunge or Act.Gulp or Act.Hunt ? 4f : 2.2f, 0.6f, dt );
		var pulseWant = act switch
		{
			Act.Lure => 1f,
			Act.LightsOut => a < 1.4f ? 1.4f : 0f,
			Act.Sunrise => a < RiseAt ? 1.6f : 0.4f,
			Act.Wisps => a < 0.9f ? 1.3f : 0f,
			Act.Spores => a < SporeCast ? 1.3f : 0f,
			Act.Hunt => HuntTell ? 1.6f : 0f,
			Act.LastLight => 0.6f + 1.6f * LastLightCharge,
			Act.Unveil => a < 1.2f ? 0.8f : 0f,
			_ => 0f,
		};
		SmoothKit.Spring( ref lurePulse, ref lureVel, pulseWant, 2f, 0.6f, dt );
		var dropWant = act == Act.Brood ? 1f : 0f;
		SmoothKit.Spring( ref lureDrop, ref lureDropVel, dropWant, 1.5f, 0.8f, dt );
		var pitchWant = act switch
		{
			Act.Lunge => a >= LungeWindUp ? 0.12f : -0.18f,
			Act.Brood => -0.1f,
			Act.Breath => a < BreathWindUp ? 0.15f : -0.08f,
			Act.Unveil => a < 1.2f ? -0.25f : 0.2f,
			Act.Sunrise => a < RiseAt ? -0.32f : 0.3f,
			Act.Gulp => a < GulpWindUp + GulpTime ? -0.06f : -0.16f,
			Act.Hunt => HuntTell ? 0.1f : -0.12f,
			Act.LastLight => -0.38f,
			Act.Stunned => 0.28f,
			_ => 0f,
		};
		SmoothKit.Spring( ref pitch, ref pitchVel, pitchWant, act is Act.Sunrise or Act.Unveil or Act.Hunt ? 3f : 1.6f, 0.6f, dt );
		var shaking = act is Act.Brood or Act.Unveil || (act == Act.Sunrise && a < RiseAt) || (act == Act.Gulp && a >= GulpWindUp && a < GulpWindUp + GulpTime) || act == Act.LastLight;
		shake = shaking ? (act == Act.LastLight ? 0.4f + LastLightCharge : 1f) : MathX.Approach( shake, 0f, dt * 3f );
		// Fins: spread wide to show off or swell, wrapped forward to curl in.
		var flareWant = act switch
		{
			Act.Lure or Act.Unveil or Act.Wisps or Act.Spores => 1f,
			Act.Breath => a < BreathWindUp ? 1f : -0.4f,
			Act.Gulp => a < GulpWindUp + GulpTime ? 0.8f : -0.3f,
			Act.Lunge => a < LungeWindUp ? 0.6f : -0.7f,
			Act.Sunrise => a < RiseAt ? -1f : 1.3f,
			Act.LastLight => -1f,
			Act.Hunt => -0.6f,
			Act.Stunned => 0.3f + 0.3f * MathF.Sin( t * 2f ),
			_ => 0f,
		};
		SmoothKit.Spring( ref flare, ref flareVel, flareWant, 2.5f, 0.6f, dt );
		// Banking into her turns.
		var yaw = GlobalRotation.Y;
		var yawRate = Mathf.Wrap( yaw - lastYaw, -MathF.PI, MathF.PI ) / MathF.Max( dt, 1e-4f );
		lastYaw = yaw;
		SmoothKit.Spring( ref roll, ref rollVel, MathX.Clamp( -yawRate * 0.18f, -0.35f, 0.35f ), 2f, 0.7f, dt );
		sunGlow = MathX.Approach( sunGlow, Sun ? 1f : 0f, dt * 0.7f );
		dim = MathX.Approach( dim, act == Act.Hunt && (float)sinceAct > 0.5f && !HuntTell ? 1f : act == Act.Stunned ? 0.7f : 0f, dt * 3f );
		wake = MathX.Approach( wake, Unveiled ? 1.4f : 0.4f, dt * 0.6f );
		grow = MathX.Approach( grow, Unveiled ? 1f : 0f, dt * 0.5f );

		var swim = t * (2.2f + speed * 0.4f);
		SmoothKit.Spring( ref puff, ref puffVel, act == Act.Breath && a < BreathWindUp ? 1f : 0f, act == Act.Breath && a >= BreathWindUp ? 6f : 2.5f, 0.55f, dt );
		if ( !IsDead ) body.Scale = Vector3.One * (1f + 0.11f * puff) * Size;   // evenly: Jolt refuses an uneven scale on her hit bodies
		var stunSway = act == Act.Stunned ? MathF.Sin( t * 2.2f ) * 0.18f : 0f;
		body.Rotation = new Vector3( pitch + MathF.Sin( swim * 0.5f ) * 0.03f, MathF.Sin( swim ) * 0.05f + MathF.Sin( t * 30f ) * 0.02f * shake, MathF.Sin( t * 27f ) * 0.025f * shake + roll + stunSway );
		jaw.Rotation = new Vector3( jawOpen * 0.75f, 0f, 0f );
		var beat = act is Act.Lunge or Act.Hunt ? 2.2f : act == Act.LastLight ? 0.4f : 1f;
		tailFin.Rotation = new Vector3( 0f, MathF.Sin( swim * beat ) * (0.35f + MathF.Min( speed, 10f ) * 0.03f), act == Act.LastLight ? -0.5f : 0f );
		for ( var i = 0; i < pectorals.Count; i++ )
		{
			var side = i == 0 ? 1f : -1f;
			pectorals[i].Rotation = new Vector3( MathF.Sin( swim * 1.3f * beat + i * MathF.PI ) * 0.25f * (1f - MathF.Abs( flare ) * 0.5f) - MathF.Max( 0f, -flare ) * 0.6f, side * flare * 0.35f, side * flare * 0.45f );
		}
		for ( var i = 0; i < veils.Count; i++ ) veils[i].Scale = Vector3.One * (1f + MathF.Sin( t * 1.7f + i ) * 0.04f);

		// The stalk: a slow sway; raised and still while she lures; hanging low and still while she calls her brood.
		for ( var i = 1; i < stalk.Count; i++ )
		{
			var sway = MathF.Sin( t * 1.1f - i * 0.5f ) * 0.08f * (1f - lureDrop) * (1f - lurePulse * 0.6f);
			stalk[i].Rotation = new Vector3( sway - lurePulse * 0.1f + lureDrop * 0.28f, MathF.Sin( t * 0.7f - i * 0.4f ) * 0.06f * (1f - lureDrop), 0f );
		}
		for ( var i = 1; i < stalk2.Count; i++ )
			stalk2[i].Rotation = new Vector3( MathF.Sin( t * 1.3f - i * 0.6f + 1f ) * 0.1f, MathF.Sin( t * 0.9f - i * 0.4f + 2f ) * 0.1f + 0.15f, 0f );
		if ( stalk2.Count > 0 )
		{
			stalk2[0].Visible = grow > 0.01f;
			stalk2[0].Scale = Vector3.One * MathF.Max( 0.001f, grow );
		}

		// The lure's light: bright and pulsing while it hypnotises, dark when she is dead.
		var lit = IsDead ? 0f : 1f;
		var flicker = lureFlickerUntil > Clock.Now ? (MathF.Sin( t * 60f ) > 0f ? 0.2f : 1f) : 1f;
		var stunned = act == Act.Stunned ? (MathF.Sin( t * 23f ) > 0.6f ? 0.6f : 0.08f) : 1f;
		var energy = (4f + 6f * sunGlow + lurePulse * (5f + 3f * MathF.Sin( t * 9f ))) * lit * flicker * stunned * (1f - 0.92f * dim);
		lureLight.LightEnergy = energy;
		lureLight.OmniRange = 22f + 18f * sunGlow;
		lureGlow.EmissionEnergyMultiplier = (3f + 3f * sunGlow + lurePulse * 5f) * lit * flicker * stunned * (1f - 0.9f * dim) + 0.2f;
		var charge = LastLightCharge;
		lure.Scale = Vector3.One * (1f + 0.55f * sunGlow + charge * 0.9f + lurePulse * 0.35f + MathF.Sin( t * (9f + 20f * charge) ) * 0.08f * lurePulse);
		lure2Light.LightEnergy = 2f * grow * lit;
		skin.SetShaderParameter( "wake", (wake + lurePulse * 0.3f + sunGlow * 0.4f) * (1f - 0.95f * dim) );
		skin.SetShaderParameter( "bruise", 1f - (health?.Fraction ?? 1f) );
		skin.SetShaderParameter( "flash", MathX.Clamp( 1f - (float)sinceHit / 0.1f, 0f, 1f ) * 0.6f );
		toothGlow.EmissionEnergyMultiplier = 0.6f + jawOpen * 1.4f;
	}

	/// <summary> Unveiled: the veils tear off as loose skin and the second lure starts to grow. </summary>
	void ShedVeils()
	{
		var recipe = Gibs;
		foreach ( var v in veils )
		{
			if ( !IsInstanceValid( v ) || !v.Visible ) continue;
			v.Visible = false;
			GibKit.Chips( recipe, v.GlobalPosition, Vector3.Up, Rng.OnSphere(), 0.5f, 3, 0.8f );
		}
		if ( lure2Part is null )
		{
			lure2Part = CreaturePart.Create( this, 10, "Mother Lure 2", 0.18f );
			lure2.AddChild( lure2Part );
		}
	}
}
