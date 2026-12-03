using Godot;

/// <summary>
/// The Philosopher Squid's look, built in code in metres (facing -Z). User's ask 12/3 (deep pass): a real squid, not a
/// cone on a sack. A smooth lofted mantle swept back over a round head, broad diamond fins at the top, a laurel wreath
/// where they meet; the classic alien eyes behind round gold spectacles, brows that move; a beard of soft skinned
/// tentacles in front of the toga; two bendy skinned arms (the left strokes the beard, the right holds a scroll on
/// rods); eight skinned tentacles and two long club tentacles trailing under a gold hemmed toga. Each move has its own
/// pose, blended (<see cref="Pose"/>): reading and stroking the beard, leaning in with a finger to the chin for the
/// Question, winding up and flinging scrolls, arms up and fins flared for Eureka, limp and squinting when stunned,
/// arms and tentacles tucked into a streak on the jet.
/// </summary>
public partial class PhilosopherSquid
{
	static readonly Color Skin = new( 0.55f, 0.25f, 0.7f );
	static readonly Color Spots = new( 0.85f, 0.45f, 0.9f );
	static readonly Color Belly = new( 0.75f, 0.55f, 0.85f );
	static readonly Color Beard = new( 0.86f, 0.8f, 0.92f );
	static readonly Color Toga = new( 0.96f, 0.95f, 0.9f );
	static readonly Color Gold = new( 0.96f, 0.76f, 0.26f );
	static readonly Color Laurel = new( 0.3f, 0.6f, 0.2f );
	public override Color Blood => new( 0.35f, 0.2f, 0.9f );
	public override GibRecipe Gibs => GibRecipes.Jelly( Skin, Spots, Blood, true );

	/// <summary> The neck: the head, mantle, eyes and beard turn about it. </summary>
	const float NeckY = 0.82f;
	const float ArmStep = 0.15f, TentacleStep = 0.13f, BeardStep = 0.085f;
	const int ArmJoints = 4, TentacleJoints = 7, LongJoints = 10, BeardJoints = 4;

	/// <summary> The mantle's profile above the neck: height, half width, half depth, sweep back. </summary>
	static readonly (float Y, float Rx, float Rz, float Z)[] MantleRings =
		{ (0.16f, 0.28f, 0.27f, 0.02f), (0.33f, 0.33f, 0.31f, 0.04f), (0.68f, 0.3f, 0.28f, 0.09f), (1.03f, 0.21f, 0.2f, 0.15f), (1.33f, 0.1f, 0.1f, 0.2f), (1.5f, 0.02f, 0.02f, 0.22f) };
	/// <summary> A fin's profile outward from the mantle: distance out, half its height, half its thickness, a lift toward the tip. </summary>
	static readonly (float Y, float Rx, float Rz, float Z)[] FinRings =
		{ (0f, 0.24f, 0.03f, 0f), (0.1f, 0.25f, 0.026f, 0f), (0.24f, 0.15f, 0.018f, 0f), (0.34f, 0.025f, 0.01f, 0f) };
	static readonly (float Y, float Rx, float Rz, float Z)[] TogaRings =
		{ (0.8f, 0.2f, 0.19f, 0f), (0.68f, 0.31f, 0.28f, 0f), (0.47f, 0.39f, 0.35f, 0f), (0.31f, 0.43f, 0.39f, 0f), (0.24f, 0.42f, 0.38f, 0f) };

	sealed class Chain
	{
		public Skeleton3D Bones;
		public readonly List<Node3D> Joints = new();
		public float Angle, Phase;
		public bool Long;
	}

	Node3D body, head, hood, scroll, bulb, armBeard, armScroll;
	readonly List<Node3D> fins = new(), eyeJoints = new(), brows = new();
	readonly List<Chain> tentacles = new(), beard = new();
	Chain beardArm, scrollArm;
	Label3D question;
	CreaturePart bulbPart;
	OmniLight3D bulbLight;
	float scrollKick, blinkSeed;

	// The blended pose (each eases toward its move's value).
	float lean, cock, twist, stretch = 1f, finFlare, spread = 0.25f, browUp, eyeOpen = 1f, readFace = 1f, curl = 0.25f;
	readonly Vector2[] beardArmPose = new Vector2[ArmJoints], scrollArmPose = new Vector2[ArmJoints];

	public Vector3 ScrollAt => scroll is not null && IsInstanceValid( scroll ) && scroll.IsInsideTree() ? scroll.GlobalPosition : GlobalPosition + Vector3.Up;
	public Vector3 BulbAt => bulb is not null && IsInstanceValid( bulb ) && bulb.IsInsideTree() ? bulb.GlobalPosition : GlobalPosition + Vector3.Up * 2.62f;

	static float Lerp( (float Y, float Rx, float Rz, float Z)[] rings, float y, Func<(float Y, float Rx, float Rz, float Z), float> pick )
	{
		for ( var i = 0; i < rings.Length - 1; i++ )
			if ( y >= rings[i].Y && y <= rings[i + 1].Y )
				return MathX.Lerp( pick( rings[i] ), pick( rings[i + 1] ), (y - rings[i].Y) / (rings[i + 1].Y - rings[i].Y) );
		return pick( rings[y < rings[0].Y ? 0 : ^1] );
	}

	void Build()
	{
		var skin = Sculpt.Paint( Skin, 0.45f );
		var spots = Sculpt.Paint( Spots, 0.5f );
		var belly = Sculpt.Paint( Belly, 0.5f );
		var beardPaint = Sculpt.Paint( Beard, 0.7f );
		var toga = Sculpt.Paint( Toga, 0.8f );
		var gold = Sculpt.Paint( Gold, 0.25f, 0.9f );
		var laurel = Sculpt.Paint( Laurel, 0.6f );
		var paper = Sculpt.Paint( new Color( 0.95f, 0.88f, 0.7f ), 0.8f );
		var wood = Sculpt.Paint( new Color( 0.45f, 0.28f, 0.15f ), 0.7f );
		var wax = Sculpt.Paint( new Color( 0.75f, 0.12f, 0.12f ), 0.4f );
		var ink = Sculpt.Paint( new Color( 0.12f, 0.08f, 0.15f ), 0.9f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		var rim = Sculpt.Glow( new Color( 0.3f, 1f, 0.35f ), 2.5f );
		var glass = new StandardMaterial3D { AlbedoColor = new Color( 0.8f, 0.95f, 1f, 0.15f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f };
		blinkSeed = Rng.Float( 0f, 1f );

		body = new Node3D { Name = "Body" };
		AddChild( body );

		// ---- The head: a round head under a smooth mantle swept back to a point, fins at the top. ----
		head = Sculpt.Joint( body, new Vector3( 0f, NeckY, 0f ), "Head" );
		SmoothKit.Ball( head, new Vector3( 0f, 0.08f, 0f ), new Vector3( 0.6f, 0.46f, 0.54f ), skin, null, "Head Ball" );
		SmoothKit.Ball( head, new Vector3( 0f, -0.02f, -0.06f ), new Vector3( 0.46f, 0.26f, 0.42f ), belly, null, "Head Underside" );
		hood = Sculpt.Joint( head, Vector3.Zero, "Mantle" );
		SmoothKit.Put( hood, SmoothKit.Cached( "philosopher mantle", () => SmoothKit.Loft( SmoothKit.Smooth( MantleRings, 5 ) ) ), skin, "Mantle Skin" );
		for ( var k = 0; k < 11; k++ )
		{
			var y = Rng.Float( 0.42f, 1.15f );
			var a = Rng.Float( -2.2f, 2.2f ) + MathF.PI;   // round the sides and back
			var p = new Vector3( MathF.Sin( a ) * Lerp( MantleRings, y, r => r.Rx ), y, Lerp( MantleRings, y, r => r.Z ) - MathF.Cos( a ) * Lerp( MantleRings, y, r => r.Rz ) );
			var size = Rng.Float( 0.05f, 0.09f ) * MathX.Lerp( 1f, 0.6f, (y - 0.42f) / 0.73f );
			SmoothKit.Ball( hood, p * 0.985f, new Vector3( size, size * 1.3f, size ), spots, null, "Spot" );
		}
		foreach ( var x in new[] { -1f, 1f } )
		{
			// A flat diamond flap out from each side near the tip (the loft runs outward, its width up the mantle).
			var fin = Sculpt.Joint( hood, new Vector3( x * 0.13f, 1.12f, 0.17f ), "Fin" );
			var blade = SmoothKit.Put( fin, SmoothKit.Cached( "philosopher fin", () => SmoothKit.Loft( SmoothKit.Smooth( FinRings, 5 ) ) ), spots, "Fin Blade" );
			blade.Rotation = new Vector3( 0f, 0f, -x * MathF.PI * 0.5f );
			fins.Add( fin );
		}
		var headPart = CreaturePart.Create( this, 0, "Squid Head", 0.4f );
		head.AddChild( headPart );
		headPart.Position = new Vector3( 0f, 0.4f, 0.05f );

		// The laurel wreath where the mantle meets the head, open at the front.
		for ( var k = 0; k < 18; k++ )
		{
			var ang = (k + 0.5f) / 18f * MathF.Tau;
			if ( MathF.Abs( MathF.Sin( ang * 0.5f ) ) < 0.16f ) continue;
			var r = 0.335f;
			var at = new Vector3( MathF.Sin( ang ) * r, 0.27f, 0.04f - MathF.Cos( ang ) * r * 0.94f );
			foreach ( var tilt in new[] { -0.55f, 0.55f } )
				SmoothKit.Ball( head, at + Vector3.Up * tilt * 0.04f, new Vector3( 0.055f, 0.022f, 0.12f ), laurel, Basis.FromEuler( new Vector3( tilt, -ang, 0f ) ), "Laurel Leaf" );
		}
		SmoothKit.Put( head, new TorusMesh { InnerRadius = 0.3f, OuterRadius = 0.33f, Rings = 24, RingSegments = 6 }, laurel, "Laurel Band", new Vector3( 0f, 0.26f, 0.04f ) ).Scale = new Vector3( 1f, 1f, 0.94f );

		// The eyes behind round gold spectacles, brows over them.
		foreach ( var x in new[] { -1f, 1f } )
		{
			var eye = Sculpt.Joint( head, new Vector3( x * 0.15f, 0.1f, -0.255f ), "Squid Eye" );
			SmoothKit.Ball( eye, Vector3.Zero, new Vector3( 0.15f, 0.1f, 0.06f ), rim, new Basis( Vector3.Back, x * 0.5f ), "Eye Rim" );
			SmoothKit.Ball( eye, new Vector3( 0f, 0f, -0.012f ), new Vector3( 0.13f, 0.082f, 0.055f ), black, new Basis( Vector3.Back, x * 0.5f ), "Eye" );
			eyeJoints.Add( eye );
			var lens = Sculpt.Joint( head, new Vector3( x * 0.15f, 0.1f, -0.3f ), "Spectacle" );
			SmoothKit.Put( lens, new TorusMesh { InnerRadius = 0.105f, OuterRadius = 0.125f, Rings = 24, RingSegments = 6 }, gold, "Spectacle Rim" ).Rotation = new Vector3( MathF.PI * 0.5f, 0f, 0f );
			SmoothKit.Ball( lens, Vector3.Zero, new Vector3( 0.22f, 0.22f, 0.008f ), glass, null, "Spectacle Glass" );
			Sculpt.Limb( head, new Vector3( x * 0.27f, 0.11f, -0.29f ), new Vector3( x * 0.3f, 0.14f, 0.02f ), 0.01f, 0.01f, gold, "Spectacle Arm" );
			var brow = Sculpt.Joint( head, new Vector3( x * 0.15f, 0.215f, -0.25f ), "Brow" );
			SmoothKit.Tube( brow, new Vector3( -x * 0.08f, -0.01f, 0f ), new Vector3( x * 0.09f, 0.015f, 0.02f ), 0.026f, 0.018f, skin, "Brow Ridge" );
			brows.Add( brow );
		}
		Sculpt.Limb( head, new Vector3( -0.03f, 0.11f, -0.315f ), new Vector3( 0.03f, 0.11f, -0.315f ), 0.012f, 0.012f, gold, "Spectacle Bridge" );
		var eyesPart = CreaturePart.Create( this, 2, "Squid Eyes", 0.17f );
		head.AddChild( eyesPart );
		eyesPart.Position = new Vector3( 0f, 0.1f, -0.24f );

		// The beard: soft pale tentacles under the eyes, out in front of the toga.
		for ( var k = 0; k < 7; k++ )
		{
			var x = (k - 3f) * 0.045f;
			var chain = new Chain { Phase = k * 0.9f };
			var at = new Vector3( x, -0.1f + MathF.Abs( x ) * 0.4f, -0.22f + MathF.Abs( x ) * 0.35f );
			BuildChain( head, chain, at, BeardJoints, BeardStep, t => { var r = MathX.Lerp( 0.03f, 0.009f, t ) * (k == 3 ? 1.15f : 1f); return (r, r); }, beardPaint, $"beard {k}" );
			beard.Add( chain );
		}

		// ---- The toga: a draped body with a gold hem, a sash over the left shoulder and a clasp. ----
		SmoothKit.Put( body, SmoothKit.Cached( "philosopher toga", () => SmoothKit.Loft( SmoothKit.Smooth( TogaRings, 4 ) ) ), toga, "Toga" );
		SmoothKit.Put( body, new TorusMesh { InnerRadius = 0.41f, OuterRadius = 0.445f, Rings = 32, RingSegments = 6 }, gold, "Toga Hem", new Vector3( 0f, 0.27f, 0f ) ).Scale = new Vector3( 1f, 1f, 0.91f );
		Sculpt.Limb( body, new Vector3( -0.2f, 0.78f, -0.12f ), new Vector3( 0.33f, 0.36f, -0.3f ), 0.065f, 0.075f, toga, "Toga Sash" );
		Sculpt.Limb( body, new Vector3( -0.2f, 0.78f, 0.12f ), new Vector3( 0.3f, 0.38f, 0.3f ), 0.06f, 0.07f, toga, "Toga Sash Back" );
		SmoothKit.Put( body, new CylinderMesh { TopRadius = 0.065f, BottomRadius = 0.065f, Height = 0.03f, RadialSegments = 16 }, gold, "Toga Clasp", new Vector3( -0.22f, 0.74f, -0.17f ) ).Rotation = new Vector3( MathF.PI * 0.5f - 0.5f, 0f, 0f );
		// Drape folds down the skirt.
		for ( var k = 0; k < 10; k++ )
		{
			var ang = (k + 0.3f) / 10f * MathF.Tau;
			Sculpt.Limb( body, new Vector3( MathF.Sin( ang ) * 0.27f, 0.68f, MathF.Cos( ang ) * 0.24f ), new Vector3( MathF.Sin( ang ) * 0.415f, 0.29f, MathF.Cos( ang ) * 0.375f ), 0.018f, 0.035f, toga, "Toga Fold" );
		}
		var torso = CreaturePart.Create( this, 1, "Squid Body", 0.45f );
		body.AddChild( torso );
		torso.Position = new Vector3( 0f, 0.55f, 0f );

		// ---- The arms: skinned, so they bend; the left one strokes the beard, the right one holds the scroll. ----
		beardArm = new Chain();
		BuildChain( body, beardArm, new Vector3( -0.29f, 0.68f, -0.03f ), ArmJoints, ArmStep, t => { var r = MathX.Lerp( 0.065f, 0.024f, t ); return (r, r); }, skin, "philosopher arm" );
		armBeard = beardArm.Joints[0];
		scrollArm = new Chain();
		BuildChain( body, scrollArm, new Vector3( 0.29f, 0.68f, -0.03f ), ArmJoints, ArmStep, t => { var r = MathX.Lerp( 0.065f, 0.024f, t ); return (r, r); }, skin, "philosopher arm" );
		armScroll = scrollArm.Joints[0];

		// The scroll on two rods (its page faces the squid while it reads, the player while it brandishes it).
		scroll = Sculpt.Joint( scrollArm.Joints[^1], new Vector3( 0f, -0.1f, 0f ), "Scroll" );
		foreach ( var x in new[] { -0.21f, 0.21f } )
		{
			SmoothKit.Tube( scroll, new Vector3( x, 0.2f, 0f ), new Vector3( x, -0.2f, 0f ), 0.03f, 0.03f, wood, "Scroll Roll" );
			SmoothKit.Ball( scroll, new Vector3( x, 0.23f, 0f ), Vector3.One * 0.05f, gold, null, "Scroll Knob" );
			SmoothKit.Ball( scroll, new Vector3( x, -0.23f, 0f ), Vector3.One * 0.05f, gold, null, "Scroll Knob" );
		}
		Sculpt.Block( scroll, Vector3.Zero, new Vector3( 0.4f, 0.34f, 0.01f ), paper, null, "Scroll Page" );
		for ( var k = 0; k < 5; k++ ) Sculpt.Block( scroll, new Vector3( k == 0 ? -0.05f : 0f, 0.11f - k * 0.05f, -0.007f ), new Vector3( k == 0 ? 0.18f : 0.29f, 0.012f, 0.004f ), ink, null, "Scroll Line" );
		SmoothKit.Put( scroll, new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.035f, Height = 0.012f, RadialSegments = 12 }, wax, "Scroll Seal", new Vector3( 0.08f, -0.13f, -0.01f ) ).Rotation = new Vector3( MathF.PI * 0.5f, 0f, 0f );
		var scrollPart = CreaturePart.Create( this, 4, "Squid Scroll", 0.22f );
		scroll.AddChild( scrollPart );

		// ---- The tentacles: eight round the hem, two long club tentacles at the front. ----
		for ( var k = 0; k < 8; k++ )
		{
			var ang = (k + 0.5f) / 8f * MathF.Tau;
			var chain = new Chain { Angle = ang, Phase = k * 0.8f };
			BuildChain( body, chain, new Vector3( MathF.Sin( ang ) * 0.27f, 0.26f, MathF.Cos( ang ) * 0.25f ), TentacleJoints, TentacleStep,
				t => { var r = MathX.Lerp( 0.075f, 0.012f, MathF.Pow( t, 0.8f ) ); return (r, r); }, skin, $"philosopher tentacle {k}" );
			tentacles.Add( chain );
		}
		foreach ( var x in new[] { -1f, 1f } )
		{
			var ang = MathF.PI - x * 0.45f;
			var chain = new Chain { Angle = ang, Phase = x * 1.7f, Long = true };
			BuildChain( body, chain, new Vector3( MathF.Sin( ang ) * 0.2f, 0.25f, MathF.Cos( ang ) * 0.2f ), LongJoints, TentacleStep,
				t => { var r = MathX.Lerp( 0.05f, 0.016f, MathF.Min( 1f, t * 1.3f ) ); return (r, r); }, skin, $"philosopher long {x}" );
			SmoothKit.Ball( chain.Joints[^1], new Vector3( 0f, -0.06f, 0f ), new Vector3( 0.085f, 0.17f, 0.065f ), spots, null, "Club" );
			tentacles.Add( chain );
		}

		// Eureka's bulb over the mantle's tip: hidden till it has the idea.
		bulb = Sculpt.Joint( body, new Vector3( 0f, 2.62f, 0.12f ), "Eureka Bulb" );
		SmoothKit.Ball( bulb, Vector3.Zero, new Vector3( 0.22f, 0.26f, 0.22f ), Sculpt.Glow( new Color( 1f, 0.95f, 0.45f ), 4f ), null, "Bulb Glass" );
		SmoothKit.Tube( bulb, new Vector3( 0f, -0.2f, 0f ), new Vector3( 0f, -0.36f, 0f ), 0.1f, 0.08f, gold, "Bulb Screw" );
		bulbLight = new OmniLight3D { LightColor = new Color( 1f, 0.9f, 0.5f ), LightEnergy = 2.5f, OmniRange = 6f, ShadowEnabled = false };
		bulb.AddChild( bulbLight );
		bulbPart = CreaturePart.Create( this, 3, "Eureka Bulb", 0.3f );
		bulb.AddChild( bulbPart );
		ShowBulb( false );

		// The Question's "?" (top level: it hangs beside the player, not the squid).
		question = new Label3D
		{
			Name = "Question Mark", Text = "?", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 200, PixelSize = 0.004f,
			Modulate = new Color( 0.85f, 0.5f, 1f ), OutlineModulate = new Color( 0.15f, 0.02f, 0.25f ), OutlineSize = 24, NoDepthTest = true,
			Visible = false, Font = UiStyle.Display, TopLevel = true,
		};
		AddChild( question );
	}

	/// <summary> A chain of joints `step` apart hanging from `at` under `parent`, with a skinned tube down it. </summary>
	static void BuildChain( Node3D parent, Chain chain, Vector3 at, int count, float step, Func<float, (float Rx, float Rz)> radius, Material paint, string key )
	{
		var link = Sculpt.Joint( parent, at, key );
		chain.Joints.Add( link );
		for ( var j = 1; j < count; j++ )
		{
			link = Sculpt.Joint( link, new Vector3( 0f, -step, 0f ), key );
			chain.Joints.Add( link );
		}
		chain.Bones = SmoothKit.SkinChain( parent, chain.Joints, step, step * 0.25f, step * 0.7f, radius, paint, key, count * 6, 10 );
	}

	void ShowBulb( bool on )
	{
		if ( bulb is null ) return;
		bulb.Visible = on;
		if ( bulbPart?.Collider is { } c ) c.Disabled = !on;
	}

	static float Ease( float from, float to, float rate, float dt ) => MathX.Lerp( from, to, 1f - MathF.Exp( -rate * dt ) );

	static void EaseArm( Vector2[] pose, float dt, float rate, Vector2 a, Vector2 b, Vector2 c, Vector2 d )
	{
		var k = 1f - MathF.Exp( -rate * dt );
		pose[0] = pose[0].Lerp( a, k ); pose[1] = pose[1].Lerp( b, k ); pose[2] = pose[2].Lerp( c, k ); pose[3] = pose[3].Lerp( d, k );
	}

	static void SetArm( Chain arm, Vector2[] pose, float extraRoot = 0f, float extraTip = 0f )
	{
		arm.Joints[0].Rotation = new Vector3( pose[0].X + extraRoot, 0f, pose[0].Y );
		for ( var j = 1; j < arm.Joints.Count; j++ ) arm.Joints[j].Rotation = new Vector3( pose[j].X + (j == arm.Joints.Count - 1 ? extraTip : 0f), 0f, pose[j].Y );
	}

	void Pose( float t, float dt )
	{
		var a = (float)sinceAct;
		scrollKick = MathX.Approach( scrollKick, 0f, dt * 2.5f );
		var dead = IsDead;
		var doing = dead ? Act.Stunned : act;

		// ---- What each move wants. ----
		float wantLean = 0f, wantCock = 0.08f, wantStretch = 1f, wantFlare = 0f, wantSpread = 0.22f, wantBrow = 0f, wantEye = 1f, wantRead = 1f, wantCurl = 0.25f;
		const float R = 7f;
		switch ( doing )
		{
			case Act.Drift:
				EaseArm( beardArmPose, dt, R, new( 1.05f, 0.5f ), new( 0.55f, 0f ), new( 0.6f, 0f ), new( 0.7f, 0f ) );
				EaseArm( scrollArmPose, dt, R, new( 0.85f, 0.05f ), new( 0.45f, 0f ), new( 0.3f, 0f ), new( 0f, 0f ) );
				break;
			case Act.Question:
				wantLean = -0.16f; wantCock = 0.22f; wantBrow = 0.6f; wantSpread = 0.3f; wantRead = 0f;
				EaseArm( beardArmPose, dt, R, new( 1.35f, 0.45f ), new( 0.7f, 0f ), new( 0.75f, 0f ), new( 0.9f, 0f ) );
				EaseArm( scrollArmPose, dt, R, new( 0.35f, 0.15f ), new( 0.2f, 0f ), new( 0.1f, 0f ), new( 0f, 0f ) );
				break;
			case Act.Scrolls:
				wantLean = -0.05f; wantBrow = -0.4f; wantRead = 0f; wantSpread = 0.3f;
				EaseArm( beardArmPose, dt, R, new( 0.7f, -0.25f ), new( 0.2f, 0f ), new( 0.2f, 0f ), new( 0.2f, 0f ) );
				// Wound up overhead between throws; each throw flings it forward and it winds up again.
				var fling = scrollKick * scrollKick;
				EaseArm( scrollArmPose, dt, 14f, new( MathX.Lerp( 2.7f, 1.0f, fling ), 0.35f ), new( MathX.Lerp( -0.5f, 0.4f, fling ), 0f ), new( MathX.Lerp( -0.4f, 0.3f, fling ), 0f ), new( 0f, 0f ) );
				break;
			case Act.Eureka:
				wantLean = 0.12f; wantCock = 0f; wantStretch = 1.1f; wantFlare = 1f; wantSpread = 0.75f; wantBrow = 1f; wantEye = 1.3f; wantRead = 0f; wantCurl = -0.1f;
				EaseArm( beardArmPose, dt, 10f, new( 2.75f, -0.45f ), new( 0.15f, 0f ), new( 0.15f, 0f ), new( 0.3f, 0f ) );
				EaseArm( scrollArmPose, dt, 10f, new( 2.75f, 0.45f ), new( 0.1f, 0f ), new( 0.1f, 0f ), new( 0f, 0f ) );
				break;
			case Act.Stunned:
				wantLean = 0.1f; wantCock = 0f; wantSpread = 0.04f; wantBrow = -0.2f; wantEye = 0.22f; wantRead = 0f; wantCurl = 0.05f;
				EaseArm( beardArmPose, dt, 5f, new( 0.15f, -0.25f ), new( 0.1f, 0f ), new( 0.1f, 0f ), new( 0.1f, 0f ) );
				EaseArm( scrollArmPose, dt, 5f, new( 0.15f, 0.25f ), new( 0.1f, 0f ), new( 0.1f, 0f ), new( 0f, 0f ) );
				break;
			case Act.Jet:
				wantStretch = 1.05f; wantSpread = -0.12f; wantEye = 0.75f; wantRead = 0f; wantCurl = -0.05f; wantFlare = -0.6f;
				EaseArm( beardArmPose, dt, 12f, new( -0.35f, -0.15f ), new( -0.1f, 0f ), new( -0.1f, 0f ), new( 0f, 0f ) );
				EaseArm( scrollArmPose, dt, 12f, new( -0.35f, 0.15f ), new( -0.1f, 0f ), new( -0.1f, 0f ), new( 0f, 0f ) );
				break;
		}
		lean = Ease( lean, wantLean, 6f, dt );
		cock = Ease( cock, wantCock, 5f, dt );
		stretch = Ease( stretch, wantStretch, 8f, dt );
		finFlare = Ease( finFlare, wantFlare, 7f, dt );
		spread = Ease( spread, wantSpread, 5f, dt );
		browUp = Ease( browUp, wantBrow, 8f, dt );
		eyeOpen = Ease( eyeOpen, wantEye, 10f, dt );
		readFace = Ease( readFace, wantRead, 6f, dt );
		curl = Ease( curl, wantCurl, 4f, dt );

		// ---- The body: a slow bob and breath; the jet squeezes it and tips it along; stunned, it reels. ----
		var jet = doing == Act.Jet;
		var stunned = doing == Act.Stunned;
		var breath = MathF.Sin( t * 1.6f );
		body.Position = new Vector3( 0f, breath * 0.08f, 0f );
		var squeeze = jet ? 0.82f + 0.18f * MathF.Sin( a * 20f ) : 1f;
		body.Scale = new Vector3( squeeze, 2f - squeeze, squeeze );
		twist = Ease( twist, doing == Act.Scrolls ? -0.35f * scrollKick + 0.15f : 0f, 10f, dt );
		body.Rotation = new Vector3(
			(jet ? 0.6f : 0f) + lean + (stunned ? MathF.Sin( t * 6f ) * 0.25f : MathF.Sin( t * 0.9f ) * 0.04f),
			twist,
			stunned ? MathF.Cos( t * 5f ) * 0.22f : 0f );

		// The head: reads the scroll (down and toward it), cocks while it ponders, lolls when stunned.
		var read = readFace;
		head.Rotation = new Vector3(
			read * 0.16f + MathF.Sin( t * 1.1f ) * 0.04f - (doing == Act.Eureka ? 0.15f : 0f) + (stunned ? MathF.Sin( t * 3.3f ) * 0.2f : 0f),
			-read * 0.18f + (doing == Act.Question ? MathF.Sin( t * 0.8f ) * 0.08f : 0f),
			cock * (doing == Act.Question ? MathF.Sin( t * 1.3f ) : 1f) + (stunned ? MathF.Sin( t * 4.1f ) * 0.25f : 0f) );
		hood.Scale = new Vector3( 1f + 0.02f * breath, stretch * (1f - 0.02f * breath), 1f + 0.02f * breath );
		hood.Rotation = new Vector3( MathF.Sin( t * 1.6f - 0.6f ) * 0.04f, 0f, 0f );
		for ( var i = 0; i < fins.Count; i++ )
		{
			var side = i == 0 ? -1f : 1f;
			var flap = MathF.Sin( t * (jet ? 14f : 4.5f) + i * 0.4f ) * (jet ? 0.15f : 0.28f);
			fins[i].Rotation = new Vector3( 0f, side * flap, side * finFlare * 0.35f );
		}

		// Eyes blink every few seconds; wide for Eureka, squinting when stunned. Brows move with the mood.
		var blink = (t * 0.23f + blinkSeed) % 1f < 0.035f ? 0.1f : 1f;
		for ( var i = 0; i < eyeJoints.Count; i++ ) eyeJoints[i].Scale = new Vector3( 1f, MathF.Min( eyeOpen, 1.5f ) * blink, 1f );
		for ( var i = 0; i < brows.Count; i++ )
		{
			var side = i == 0 ? -1f : 1f;
			// Pondering: one brow up, the other down.
			var ponder = doing == Act.Question ? (side < 0f ? 1f : -0.6f) : 1f;
			var up = browUp * ponder;
			brows[i].Position = new Vector3( side * 0.15f, 0.215f + up * 0.03f, -0.25f );
			brows[i].Rotation = new Vector3( 0f, 0f, side * up * 0.25f );
		}

		// The beard sways with the swim and drags back on the jet.
		for ( var i = 0; i < beard.Count; i++ )
		{
			var ch = beard[i];
			ch.Joints[0].Rotation = new Vector3( 0.55f + (jet ? -0.5f : 0f), 0f, (i - 3) * 0.06f );
			for ( var j = 1; j < ch.Joints.Count; j++ )
				ch.Joints[j].Rotation = new Vector3( 0.12f + MathF.Sin( t * 2f - j * 0.7f - ch.Phase ) * 0.14f, 0f, MathF.Sin( t * 1.4f + ch.Phase ) * 0.06f );
			SmoothKit.PoseChain( ch.Bones, ch.Joints );
		}

		// Arms: the beard hand strokes down the beard while it reads and taps its chin while it ponders.
		var stroke = doing == Act.Drift ? MathF.Sin( t * 1.8f ) * 0.15f : 0f;
		var tap = doing == Act.Question ? MathF.Max( 0f, MathF.Sin( t * 9f ) ) * 0.25f : 0f;
		var wave = doing == Act.Eureka ? MathF.Sin( t * 10f ) * 0.15f : 0f;
		SetArm( beardArm, beardArmPose, stroke + wave, tap );
		SetArm( scrollArm, scrollArmPose, -wave );
		SmoothKit.PoseChain( beardArm.Bones, beardArm.Joints );
		SmoothKit.PoseChain( scrollArm.Bones, scrollArm.Joints );
		if ( scroll is not null && IsInstanceValid( scroll ) && scroll.GetParent() == scrollArm.Joints[^1] )
		{
			// Upright in the hand: turned to its own eyes to read, out at the player when brandished.
			var turn = MathF.PI * read + (doing == Act.Scrolls ? -0.6f * scrollKick : 0f);
			scroll.GlobalBasis = body.GlobalBasis.Orthonormalized() * Basis.FromEuler( new Vector3( -0.25f * read, turn - 0.35f * read, 0f ) );
		}

		// Tentacles: a wave runs down each; they spread for Eureka, hang limp when stunned and bunch into a streak on the jet.
		var speed = jet ? 5f : stunned ? 0.6f : 1.5f;
		var amp = jet ? 0.08f : stunned ? 0.05f : 0.16f;
		for ( var i = 0; i < tentacles.Count; i++ )
		{
			var ch = tentacles[i];
			var open = ch.Long ? spread * 0.6f + 0.1f : spread;
			ch.Joints[0].Rotation = new Vector3( -open, ch.Angle, 0f );
			var n = ch.Joints.Count;
			for ( var j = 1; j < n; j++ )
			{
				var k = j / (float)(n - 1);
				var ph = t * speed - j * 0.7f - ch.Phase;
				ch.Joints[j].Rotation = new Vector3( curl * k * (ch.Long ? 0.6f : 1f) + MathF.Sin( ph ) * amp * (0.5f + k), 0f, MathF.Cos( ph * 0.8f ) * amp * 0.6f * k );
			}
			SmoothKit.PoseChain( ch.Bones, ch.Joints );
		}

		// The bulb flickers on and swells.
		if ( bulb.Visible )
		{
			var grow = MathF.Min( 1f, a / 0.3f );
			bulb.Scale = Vector3.One * grow * (1f + 0.08f * MathF.Sin( t * 18f ));
			bulbLight.LightEnergy = 2f + 1.5f * MathF.Max( 0f, MathF.Sin( t * 25f ) );
		}

		// The "?" beside the player's view: purple, then red as time runs out, green as they look at it.
		question.Visible = act == Act.Question && !dead;
		if ( question.Visible )
		{
			question.GlobalPosition = questionAt + Vector3.Up * MathF.Sin( t * 3f ) * 0.08f;
			var late = MathX.Clamp( a / QuestionTime, 0f, 1f );
			var mood = new Color( 0.85f, 0.5f, 1f ).Lerp( new Color( 1f, 0.2f, 0.15f ), late ).Lerp( new Color( 0.4f, 1f, 0.5f ), MathX.Clamp( AnswerProgress, 0f, 1f ) );
			question.Modulate = mood;
			question.Scale = Vector3.One * (1f + 0.15f * MathF.Sin( t * (8f + late * 10f) ) - 0.4f * MathX.Clamp( AnswerProgress, 0f, 1f ));
		}
	}

	/// <summary> Dead, the scroll falls loose. </summary>
	void DropScroll()
	{
		if ( scroll is null || !IsInstanceValid( scroll ) ) return;
		foreach ( var child in scroll.GetChildren() ) if ( child is CreaturePart part ) part.QueueFree();
		var at = scroll.GlobalTransform;
		var flying = new ShrimpHat { Name = "Dropped Scroll", Velocity = Rng.InSphere( 1.5f ) + Vector3.Up * 2f };
		GetTree().CurrentScene.AddChild( flying );
		scroll.Reparent( flying, false );
		flying.GlobalTransform = at;
		scroll.Transform = Transform3D.Identity;
	}
}
