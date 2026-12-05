using Godot;

/// <summary>
/// The Glass Knuckle's look (issue #57: a peacock mantis shrimp the alien trash evolved; no boxing kit), built in code in
/// metres (facing -Z, about chest high): standing up on its curled tail, a green body with blue-violet trim and dark
/// leopard spots, a blue head, orange legs and antenna paddles, and two big stalked alien eyes that swivel on their own
/// (one on you, one wandering) until they lock on and flash before a punch. Its raptorial clubs (parts 5 and 6) are
/// grown over with the trash it punched: chunks of glowing green sea glass and crimped bottle caps set in the club like
/// brass knuckles. Purple-ringed meral spots on its arms show when it spreads them (the taunt). It bounces on its tail
/// with the clubs up; punches snap the arm straight; the haymaker rolls the clubs round each other then cocks back;
/// the Tail Coil curls its armoured tail fan up over its front; dug in, it sinks until only the eye stalks show out of
/// a sand hole lined with trash. Drawn at `Size` (1.15, playtest 12/2).
/// </summary>
public partial class MantisShrimp
{
	public const float Size = 1.15f;
	/// <summary> The share of the haymaker's wind-up spent rolling the clubs before the strong arm cocks back. </summary>
	const float RollShare = 0.7f;
	static readonly Color Shell = new( 0.16f, 0.62f, 0.34f );
	static readonly Color ShellDark = new( 0.08f, 0.4f, 0.24f );
	static readonly Color HeadBlue = new( 0.18f, 0.5f, 0.9f );
	static readonly Color Trim = new( 0.45f, 0.3f, 0.9f );
	static readonly Color Leg = new( 0.97f, 0.42f, 0.18f );
	static readonly Color Belly = new( 0.75f, 0.92f, 0.7f );
	static readonly Color Club = new( 0.95f, 0.45f, 0.4f );
	static readonly Color Sand = new( 0.74f, 0.66f, 0.48f );
	public override Color Blood => new( 0.4f, 1f, 0.5f );
	public override GibRecipe Gibs => GibRecipes.Crab( Shell, Belly, Blood );

	Node3D body, torso, head, hole;
	readonly Node3D[] shoulders = new Node3D[2], elbows = new Node3D[2], clubs = new Node3D[2], eyes = new Node3D[2];
	readonly StandardMaterial3D[] eyeRims = new StandardMaterial3D[2];
	readonly List<Node3D> legs = new();
	readonly List<Node3D> tailLinks = new();
	readonly List<Node3D> feelers = new();
	readonly List<Node3D> meralSpots = new();
	readonly float[] punchKick = new float[2], extend = new float[2];
	float bounce, lean, leanVel, guard, guardVel, flex, flexVel, cock, cockVel, roll, rollVel, rollSpin, gait, sink, sinkWant, sinkVel, lockFlash, locked;

	/// <summary> Where a club is in the world (its arm's end when the club is shattered). </summary>
	public Vector3 ClubAt( int side ) => clubs[side] is { } g && IsInstanceValid( g ) ? g.GlobalPosition : elbows[side] is { } e && IsInstanceValid( e ) ? e.GlobalPosition : GlobalPosition + Vector3.Up * 1.1f;

	void Build()
	{
		var shell = Sculpt.Paint( Shell, 0.35f );
		var dark = Sculpt.Paint( ShellDark, 0.4f );
		var blue = Sculpt.Paint( HeadBlue, 0.3f );
		var trim = Sculpt.Paint( Trim, 0.3f );
		var leg = Sculpt.Paint( Leg, 0.45f );
		var belly = Sculpt.Paint( Belly, 0.5f );
		var club = Sculpt.Paint( Club, 0.3f );
		var spot = Sculpt.Paint( new Color( 0.05f, 0.12f, 0.08f ), 0.5f );
		var white = Sculpt.Paint( new Color( 0.96f, 0.96f, 0.94f ), 0.5f );
		var sand = Sculpt.Paint( Sand, 0.9f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		var glass = new StandardMaterial3D { AlbedoColor = new Color( 0.45f, 0.95f, 0.55f, 0.8f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.2f, EmissionEnabled = true, Emission = new Color( 0.3f, 1f, 0.35f ), EmissionEnergyMultiplier = 1.4f };
		var capRed = Sculpt.Paint( new Color( 0.85f, 0.15f, 0.12f ), 0.3f, 0.6f );
		var capBlue = Sculpt.Paint( new Color( 0.2f, 0.35f, 0.85f ), 0.3f, 0.6f );
		var meral = Sculpt.Paint( new Color( 0.55f, 0.15f, 0.8f ), 0.3f );
		var meralCore = Sculpt.Glow( new Color( 1f, 0.6f, 0.2f ), 0.5f );

		body = new Node3D { Name = "Body", Position = new Vector3( 0f, 0.55f * Size, 0f ), Scale = Vector3.One * Size };
		AddChild( body );

		// The burrow: a ring of churned sand with a bottle cap and a glass chip in it, shown while it is dug in.
		hole = new Node3D { Name = "Burrow", Visible = false };
		AddChild( hole );
		for ( var i = 0; i < 9; i++ )
		{
			var a = i * MathF.Tau / 9f;
			SmoothKit.Ball( hole, new Vector3( MathF.Cos( a ) * 0.45f, 0.02f, MathF.Sin( a ) * 0.45f ) * Size, new Vector3( 0.3f, 0.09f, 0.22f ) * Size, sand, Basis.FromEuler( new Vector3( 0f, -a, 0f ) ), "Mound" );
		}
		SmoothKit.Ball( hole, new Vector3( 0f, -0.01f, 0f ), new Vector3( 0.7f, 0.02f, 0.7f ) * Size, Sculpt.Paint( Sand.Darkened( 0.45f ), 0.95f ), null, "Hole" );
		SmoothKit.Tube( hole, new Vector3( 0.5f, 0.06f, 0.2f ) * Size, new Vector3( 0.5f, 0.075f, 0.2f ) * Size, 0.045f, 0.045f, capRed, "Cap" );
		Sculpt.Cone( hole, new Vector3( -0.45f, 0.05f, -0.25f ) * Size, new Vector3( -0.42f, 0.1f, -0.2f ) * Size, 0.04f, glass, 4, "Glass" );

		// The tail curls back and down to the floor: it stands and bounces on it; the fan is armoured, trimmed violet.
		var link = Sculpt.Joint( body, new Vector3( 0f, -0.05f, 0.16f ), "Tail" );
		for ( var k = 0; k < 6; k++ )
		{
			var r = MathX.Lerp( 0.2f, 0.1f, k / 5f );
			SmoothKit.Ball( link, new Vector3( 0f, -0.03f, 0.06f ), new Vector3( r * 2f, r * 1.5f, 0.17f ), k % 2 == 0 ? shell : dark, null, "Tail Link" );
			SmoothKit.Ball( link, new Vector3( 0f, -0.03f - r * 0.55f, 0.06f ), new Vector3( r * 1.6f, r * 0.6f, 0.14f ), belly, null, "Tail Belly" );
			SmoothKit.Ball( link, new Vector3( 0f, -0.03f + r * 0.6f, 0.07f ), new Vector3( r * 0.5f, r * 0.25f, 0.04f ), spot, null, "Spot" );
			tailLinks.Add( link );
			if ( k == 2 )
			{
				var tailPart = CreaturePart.Create( this, 4, "Mantis Tail", 0.16f );
				link.AddChild( tailPart );
				tailPart.Position = new Vector3( 0f, -0.03f, 0.06f );
			}
			link = Sculpt.Joint( link, new Vector3( 0f, -0.075f, 0.12f ), "Tail Link" );
		}
		for ( var k = 0; k < 5; k++ )
		{
			var a = (k - 2f) * 0.42f;
			SmoothKit.Fin( link, Vector3.Zero, SmoothKit.Aim( new Vector3( MathF.Sin( a ), -0.2f, MathF.Cos( a ) ).Normalized(), Vector3.Up ), 0.22f, 0.12f, k is 0 or 4 ? leg : k == 2 ? trim : blue, 0.06f );
		}
		tailLinks.Add( link );

		// Three pairs of little orange walking legs under the front.
		for ( var k = 0; k < 6; k++ )
		{
			var x = k < 3 ? -1f : 1f;
			var row = k % 3;
			var hip = Sculpt.Joint( body, new Vector3( x * 0.13f, -0.12f, -0.06f + row * 0.1f ), "Hip" );
			var knee = new Vector3( x * 0.16f, 0.02f, 0f );
			var foot = new Vector3( x * 0.24f, -0.43f, (row - 1f) * 0.05f );
			SmoothKit.Tube( hip, Vector3.Zero, knee, 0.025f, 0.022f, leg, "Thigh" );
			SmoothKit.Tube( hip, knee, foot, 0.022f, 0.012f, leg, "Shin" );
			hip.SetMeta( "side", x );
			legs.Add( hip );
		}

		// The hips over the tail's root: banded green, a violet trim.
		SmoothKit.Ball( body, new Vector3( 0f, -0.02f, 0.08f ), new Vector3( 0.44f, 0.28f, 0.44f ), dark, null, "Hips" );
		SmoothKit.Ball( body, new Vector3( 0f, 0.1f, 0.08f ), new Vector3( 0.46f, 0.06f, 0.46f ), trim, null, "Hip Trim" );

		// The upright torso: banded green segments edged in violet, a pale front, leopard spots.
		torso = Sculpt.Joint( body, new Vector3( 0f, 0.06f, -0.02f ), "Torso" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.15f, 0f ), new Vector3( 0.42f, 0.32f, 0.36f ), shell, null, "Chest" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.38f, -0.02f ), new Vector3( 0.4f, 0.3f, 0.34f ), dark, null, "Chest" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.58f, -0.04f ), new Vector3( 0.36f, 0.26f, 0.3f ), shell, null, "Chest" );
		foreach ( var y in new[] { 0.27f, 0.49f } )
			SmoothKit.Ball( torso, new Vector3( 0f, y, -0.02f ), new Vector3( 0.41f, 0.035f, 0.35f ), trim, null, "Band Trim" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.34f, -0.1f ), new Vector3( 0.3f, 0.5f, 0.2f ), belly, null, "Front" );
		foreach ( var (x, y, z) in new[] { (0.15f, 0.2f, 0.12f), (-0.17f, 0.36f, 0.1f), (0.12f, 0.55f, 0.12f), (-0.1f, 0.12f, 0.15f), (0.19f, 0.4f, 0.04f), (-0.2f, 0.58f, 0.02f) } )
			Sculpt.Blob( torso, new Vector3( x, y, z ), new Vector3( 0.05f, 0.04f, 0.03f ), spot, name: "Spot" );

		// The head: blue with dark spots, orange antenna paddles and feelers, eyes on tall stalks.
		head = Sculpt.Joint( torso, new Vector3( 0f, 0.76f, -0.06f ), "Head" );
		SmoothKit.Ball( head, Vector3.Zero, new Vector3( 0.3f, 0.24f, 0.32f ), blue, null, "Head" );
		Sculpt.Cone( head, new Vector3( 0f, 0.05f, -0.1f ), new Vector3( 0f, 0.07f, -0.22f ), 0.06f, blue, 6, "Rostrum" );
		foreach ( var (x, z) in new[] { (0.08f, 0.05f), (-0.09f, 0.08f), (0.02f, 0.12f) } )
			Sculpt.Blob( head, new Vector3( x, 0.11f, z ), new Vector3( 0.035f, 0.015f, 0.03f ), spot, name: "Spot" );
		for ( var side = 0; side < 2; side++ )
		{
			var x = side == 0 ? -1f : 1f;
			SmoothKit.Fin( head, new Vector3( x * 0.08f, 0.02f, -0.12f ), SmoothKit.Aim( new Vector3( x * 0.6f, 0.4f, -0.7f ).Normalized(), Vector3.Up ), 0.2f, 0.09f, leg, 0.06f );
			var feeler = Sculpt.Joint( head, new Vector3( x * 0.04f, 0.04f, -0.14f ), "Feeler" );
			SmoothKit.Tube( feeler, Vector3.Zero, new Vector3( x * 0.18f, 0.32f, -0.12f ), 0.014f, 0.009f, leg, "Feeler Piece" );
			SmoothKit.Tube( feeler, new Vector3( x * 0.18f, 0.32f, -0.12f ), new Vector3( x * 0.34f, 0.46f, 0.25f ), 0.009f, 0.004f, leg, "Feeler Piece" );
			feelers.Add( feeler );

			var stalkTo = new Vector3( x * 0.11f, 0.3f, -0.08f );
			SmoothKit.Tube( head, new Vector3( x * 0.06f, 0.08f, -0.06f ), stalkTo, 0.038f, 0.032f, blue, "Eye Stalk" );
			var eye = Sculpt.Joint( head, stalkTo, "Eye Swivel" );
			var almond = new Node3D { Name = "Alien Eye" };
			eye.AddChild( almond );
			almond.Basis = new Basis( new Quaternion( Vector3.Back, new Vector3( x * 0.5f, 0.2f, -0.85f ).Normalized() ) ) * new Basis( Vector3.Back, -x * MathX.Rad( 38f ) );
			eyeRims[side] = Sculpt.Glow( new Color( 0.3f, 1f, 0.35f ), 2.5f );
			Sculpt.Blob( almond, Vector3.Zero, new Vector3( 0.1f, 0.16f, 0.09f ), eyeRims[side], name: "Eye Rim" );
			Sculpt.Blob( almond, new Vector3( 0f, 0f, 0.015f ), new Vector3( 0.083f, 0.135f, 0.08f ), black, name: "Eye" );
			eyes[side] = eye;
			var part = CreaturePart.Create( this, 2 + side, side == 0 ? "Mantis Eye L" : "Mantis Eye R", 0.1f );
			eye.AddChild( part );
		}

		// The arms: raptorial clubs grown over with sea glass and bottle caps (glass knuckles), meral spots on the forearm.
		for ( var side = 0; side < 2; side++ )
		{
			var x = side == 0 ? -1f : 1f;
			var shoulder = Sculpt.Joint( torso, new Vector3( x * 0.2f, 0.5f, -0.12f ), "Shoulder" );
			SmoothKit.Ball( shoulder, Vector3.Zero, Vector3.One * 0.12f, shell, null, "Shoulder Ball" );
			SmoothKit.Tube( shoulder, Vector3.Zero, new Vector3( 0f, -0.26f, -0.08f ), 0.06f, 0.055f, shell, "Upper Arm" );
			var elbow = Sculpt.Joint( shoulder, new Vector3( 0f, -0.26f, -0.08f ), "Elbow" );
			SmoothKit.Tube( elbow, Vector3.Zero, new Vector3( 0f, 0f, -0.24f ), 0.06f, 0.07f, dark, "Forearm" );
			SmoothKit.Tube( elbow, new Vector3( 0f, 0.045f, -0.02f ), new Vector3( 0f, 0.05f, -0.22f ), 0.02f, 0.02f, trim, "Forearm Trim" );
			// The meral spot: a purple ring with an orange heart on the inside of the forearm.
			var mspot = new Node3D { Name = "Meral Spot", Position = new Vector3( -x * 0.055f, 0f, -0.12f ) };
			elbow.AddChild( mspot );
			Sculpt.Blob( mspot, Vector3.Zero, new Vector3( 0.02f, 0.07f, 0.07f ), meral, name: "Meral Ring" );
			Sculpt.Blob( mspot, new Vector3( -x * 0.008f, 0f, 0f ), new Vector3( 0.012f, 0.035f, 0.035f ), meralCore, name: "Meral Heart" );
			meralSpots.Add( mspot );

			var g = Sculpt.Joint( elbow, new Vector3( 0f, 0f, -0.32f ), "Club" );
			// The club: a fat rounded heel, the folded spike under it, and the trash grown into its striking face.
			SmoothKit.Ball( g, Vector3.Zero, new Vector3( 0.2f, 0.2f, 0.24f ), club, null, "Club Heel" );
			SmoothKit.Ball( g, new Vector3( 0f, 0.05f, 0.04f ), new Vector3( 0.18f, 0.08f, 0.18f ), dark, null, "Club Cap" );
			SmoothKit.Tube( g, new Vector3( 0f, -0.08f, -0.02f ), new Vector3( 0f, -0.1f, 0.14f ), 0.035f, 0.012f, club, "Folded Spike" );
			foreach ( var (gx, gy, gz, s) in new[] { (-0.06f, 0.03f, -0.1f, 1f), (0.05f, 0.06f, -0.09f, 0.8f), (0.0f, -0.04f, -0.11f, 0.9f), (0.07f, -0.03f, -0.07f, 0.7f) } )
				Sculpt.Cone( g, new Vector3( gx, gy, gz ), new Vector3( gx * 1.2f, gy * 1.2f, gz - 0.06f * s ), 0.04f * s, glass, 4, "Sea Glass" );
			foreach ( var (cx, cy, mat) in new[] { (-0.04f, -0.05f, capRed), (0.04f, 0.02f, capBlue) } )
			{
				var cap = new Node3D { Name = "Bottle Cap", Position = new Vector3( cx, cy, -0.115f ), Rotation = new Vector3( MathF.PI / 2f, 0f, 0f ) };
				g.AddChild( cap );
				SmoothKit.Tube( cap, Vector3.Zero, new Vector3( 0f, 0.012f, 0f ), 0.04f, 0.04f, mat, "Cap" );
				for ( var i = 0; i < 8; i++ )
				{
					var a = i * MathF.Tau / 8f;
					Sculpt.Blob( cap, new Vector3( MathF.Cos( a ) * 0.042f, 0.004f, MathF.Sin( a ) * 0.042f ), new Vector3( 0.01f, 0.012f, 0.01f ), mat, name: "Crimp" );
				}
			}
			var part = CreaturePart.Create( this, 5 + side, side == 0 ? "Mantis Club L" : "Mantis Club R", 0.15f );
			g.AddChild( part );
			shoulders[side] = shoulder;
			elbows[side] = elbow;
			clubs[side] = g;
		}

		// What else can be shot: the head (0) and the body (1).
		var headPart = CreaturePart.Create( this, 0, "Mantis Head", 0.17f );
		head.AddChild( headPart );
		var bodyPart = CreaturePart.Create( this, 1, "Mantis Body", 0.27f );
		torso.AddChild( bodyPart );
		bodyPart.Position = new Vector3( 0f, 0.3f, 0f );
	}

	void Pose( float t, float dt )
	{
		var a = (float)sinceAct;
		var speed = Puppet ? puppetSpeed : agent?.Velocity.Flat().Length() ?? 0f;
		var winding = act == Act.Haymaker && thrown == 0;
		var rolling = winding && a < HaymakerWindup * RollShare;
		SmoothKit.Spring( ref roll, ref rollVel, rolling ? 1f : 0f, 9f, 0.7f, dt );
		rollSpin += dt * 15f * roll;
		SmoothKit.Spring( ref guard, ref guardVel, act == Act.Guard ? 1f : 0f, 5f, 0.6f, dt );
		SmoothKit.Spring( ref flex, ref flexVel, act == Act.Taunt ? 1f : 0f, 4f, 0.5f, dt );
		SmoothKit.Spring( ref cock, ref cockVel, winding && !rolling || act == Act.Lunge && thrown == 0 ? 1f : 0f, winding ? 12f : 9f, 0.6f, dt );
		// Dug in it sinks slowly; bursting out it springs up fast.
		SmoothKit.Spring( ref sink, ref sinkVel, sinkWant, sinkWant > sink ? 1.6f : 9f, 0.8f, dt );
		hole.Visible = sink > 0.25f;
		var leanWant = act == Act.Stagger ? -0.6f : act is Act.Combo or Act.Lunge ? 0.35f : act == Act.Haymaker ? (rolling ? -0.15f : winding ? -0.25f : 0.5f) : act == Act.Guard ? 0.9f : act == Act.Taunt ? -0.35f : 0.1f;
		SmoothKit.Spring( ref lean, ref leanVel, leanWant, 4f, 0.5f, dt );

		// The bounce on its tail, quicker as it moves; the shuffle of its little legs.
		bounce += dt * (act == Act.Taunt ? 4f : 7f + speed);
		gait += dt * (3f + speed * 6f);
		var hop = act is Act.Walk or Act.Combo ? MathF.Abs( MathF.Sin( bounce ) ) * 0.06f : act == Act.Taunt ? MathF.Abs( MathF.Sin( bounce ) ) * 0.04f : 0f;
		body.Position = new Vector3( 0f, (0.55f + hop * (1f - sink) + roll * MathF.Abs( MathF.Sin( rollSpin ) ) * 0.04f - sink * 1.45f) * Size, 0f );
		body.Rotation = new Vector3( -lean * 0.25f * (1f - sink), 0f, MathF.Sin( bounce * 0.5f ) * 0.05f * (1f - sink) );
		torso.Rotation = new Vector3( -lean * 0.45f - guard * 0.3f, act == Act.Combo ? MathF.Sin( a * 18f ) * 0.25f : winding ? cock * 0.6f : 0f, 0f );
		head.Rotation = new Vector3( -roll * 0.12f + guard * 0.4f, roll * MathF.Sin( rollSpin * 0.5f ) * 0.18f, 0f );
		for ( var i = 0; i < legs.Count; i++ )
		{
			var side = (float)legs[i].GetMeta( "side" );
			var phase = gait + (i % 3) * 2f + (side < 0f ? 0f : MathF.PI);
			var step = MathF.Min( 1f, speed / 2f );
			legs[i].Rotation = new Vector3( 0f, MathF.Sin( phase ) * 0.4f * step, side * MathF.Max( 0f, MathF.Cos( phase ) ) * 0.25f * step );
		}
		// The tail: on the floor bouncing; coiled, it curls up and over the front like a shield.
		for ( var i = 0; i < tailLinks.Count; i++ )
			tailLinks[i].Rotation = new Vector3( 0.12f - hop * 1.5f + MathF.Sin( t * 2f - i * 0.6f ) * 0.04f - guard * 0.55f, MathF.Sin( t * 1.3f - i * 0.5f ) * 0.05f * (1f - guard), 0f );
		foreach ( var f in feelers ) f.Rotation = new Vector3( MathF.Sin( t * 1.6f + f.Position.X * 20f ) * 0.15f, MathF.Sin( t * 1.1f + f.Position.X * 9f ) * 0.2f, 0f );

		// The eyes: one keeps on you, the other wanders, until they both snap onto you and flash (the tell).
		lockFlash = MathX.Approach( lockFlash, 0f, dt * 2.5f );
		locked = MathX.Approach( locked, EyesLocked ? 1f : 0f, dt * (EyesLocked ? 20f : 4f) );
		var local = head.GlobalTransform.AffineInverse() * aim;
		var lookYaw = MathX.Clamp( MathF.Atan2( -local.X, -local.Z ), -0.8f, 0.8f );
		var lookPitch = MathX.Clamp( MathF.Atan2( local.Y - 0.3f, MathF.Max( 0.3f, -local.Z ) ), -0.5f, 0.5f );
		var onYou = new Vector3( lookPitch, lookYaw, 0f );
		eyes[0].Rotation = new Vector3( MathF.Sin( t * 0.7f ) * 0.15f, lookYaw, 0f ).Lerp( onYou, locked );
		eyes[1].Rotation = new Vector3( MathF.Sin( t * 1.9f ) * 0.4f, MathF.Sin( t * 1.3f + 1f ) * 0.9f, MathF.Sin( t * 0.9f ) * 0.2f ).Lerp( onYou, locked );
		var rim = 2.5f + locked * 3f + lockFlash * 10f * (0.6f + 0.4f * MathF.Sin( t * 50f ));
		eyeRims[0].EmissionEnergyMultiplier = rim;
		eyeRims[1].EmissionEnergyMultiplier = rim;

		// The meral spots show (and glow) as it spreads its arms.
		foreach ( var m in meralSpots ) m.Scale = Vector3.One * MathX.Lerp( 0.6f, 1.3f, flex );

		// The arms: clubs up by the face, snapped straight on a punch, wound back for the haymaker, tucked in the coil,
		// spread wide in the meral spread.
		for ( var side = 0; side < 2; side++ )
		{
			if ( shoulders[side] is null ) continue;
			punchKick[side] = MathX.Approach( punchKick[side], 0f, dt * 4.5f );
			var want = MathF.Pow( punchKick[side], 0.5f );
			extend[side] = MathX.Approach( extend[side], want, dt * (want > extend[side] ? 30f : 6f) );
			var e = extend[side];
			var x = side == 0 ? -1f : 1f;
			var c = side == StrongSide ? cock : 0f;
			var jig = act == Act.Walk ? MathF.Sin( bounce + side * 1.7f ) * 0.12f : 0f;
			var sh = MathX.Lerp( 0.35f, 1.5f, e ) - 0.9f * c + guard * 0.55f + flex * 1.2f + jig;
			var el = MathX.Lerp( 1f, -1.35f, e ) + 0.5f * c + guard * 0.9f - flex * 0.6f;
			var yaw = -x * (c * 0.7f) + x * e * 0.15f * (act == Act.Haymaker ? -3f : 1f) - x * guard * 0.3f;
			// The clubs roll round each other in front of its face before the haymaker, half a turn apart.
			var phase = rollSpin + side * MathF.PI;
			var rollSh = 1.25f + 0.28f * MathF.Sin( phase );
			var rollEl = 1.25f + 0.35f * MathF.Cos( phase ) - rollSh;
			sh = MathX.Lerp( sh, rollSh, roll );
			el = MathX.Lerp( el, rollEl, roll );
			yaw = MathX.Lerp( yaw, x * 0.12f, roll );
			shoulders[side].Rotation = new Vector3( sh, yaw, -x * (0.15f + flex * 1.1f) );
			elbows[side].Rotation = new Vector3( el, 0f, 0f );
		}
	}

	/// <summary> A club is shot apart: its glass and caps burst off and that arm can only slap. </summary>
	void ShatterClub( int side, bool quiet = false )
	{
		if ( clubGone[side] ) return;
		var wasStrong = side == StrongSide;
		clubGone[side] = true;
		ClubsOff++;
		var g = clubs[side];
		if ( g is not null && IsInstanceValid( g ) )
		{
			var at = g.GlobalPosition;
			GibKit.Chips( Gibs, at, Vector3.Up, Ahead, 0.1f, 3, 0.5f );
			if ( IsInsideTree() ) TrashBits.Spill( GetTree().CurrentScene, at, -Ahead, TrashBits.Kind.Glass );
			foreach ( var child in g.GetChildren() )
				if ( child is CreaturePart part ) part.QueueFree();
			g.Visible = false;
			clubs[side] = null;
		}
		if ( !quiet ) Sfx.Play( "shell_crack", GlobalPosition + Vector3.Up, 0.9f, 1.1f );
		if ( !IsDead && !Puppet && act == Act.Haymaker && thrown == 0 && wasStrong ) { Staggers++; Begin( Act.Stagger ); }
	}
}
