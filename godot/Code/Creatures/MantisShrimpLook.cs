using Godot;

/// <summary>
/// The Champ's look, built in code in metres (facing -Z, about chest high): a peacock mantis shrimp standing up on its curled
/// tail, green with a blue head and orange legs, the classic alien eyes on stalks that swivel on their own, orange antenna
/// paddles, a gum shield, red boxing gloves (parts 5 and 6) on its clubs, purple satin shorts with white stripes and a gold
/// title belt. It bounces like a boxer, the gloves up by its face; punches snap the arm straight; the haymaker winds right
/// back; Rope-a-Dope tucks the gloves over its face; the taunt flexes both arms over its head with a line over it.
/// The haymaker's wind-up is the old-timey "why I oughta": both fists roll round each other out in front of its face,
/// then the strong arm cocks back for the swing. Drawn at `Size` (1.15, playtest 12/2).
/// </summary>
public partial class MantisShrimp
{
	public const float Size = 1.15f;
	/// <summary> The share of the haymaker's wind-up spent rolling the fists before the strong arm cocks back. </summary>
	const float RollShare = 0.7f;
	static readonly Color Shell = new( 0.16f, 0.62f, 0.34f );
	static readonly Color ShellDark = new( 0.08f, 0.4f, 0.24f );
	static readonly Color HeadBlue = new( 0.18f, 0.5f, 0.9f );
	static readonly Color Leg = new( 0.97f, 0.42f, 0.18f );
	static readonly Color Belly = new( 0.75f, 0.92f, 0.7f );
	static readonly Color Glove = new( 0.82f, 0.06f, 0.07f );
	static readonly Color Satin = new( 0.48f, 0.14f, 0.74f );
	static readonly Color Gold = new( 0.95f, 0.75f, 0.25f );
	public override Color Blood => new( 0.4f, 1f, 0.5f );
	public override GibRecipe Gibs => GibRecipes.Crab( Shell, Belly, Blood );

	static readonly string[] TauntLines = { "WHO'S NEXT?!", "FLOAT LIKE A JELLYFISH!", "I'M THE GREATEST!", "TOO SLOW!", "STILL THE CHAMP!" };

	Node3D body, torso, head;
	readonly Node3D[] shoulders = new Node3D[2], elbows = new Node3D[2], gloves = new Node3D[2], eyes = new Node3D[2];
	readonly List<Node3D> legs = new();
	readonly List<Node3D> tailLinks = new();
	readonly List<Node3D> feelers = new();
	readonly float[] punchKick = new float[2], extend = new float[2];
	Label3D tauntSign;
	float bounce, lean, leanVel, guard, guardVel, flex, flexVel, cock, cockVel, roll, rollVel, rollSpin, gait;

	/// <summary> Where a glove is in the world (its arm's end when the glove is off). </summary>
	public Vector3 GloveAt( int side ) => gloves[side] is { } g && IsInstanceValid( g ) ? g.GlobalPosition : GlobalPosition + Vector3.Up * 1.1f;

	void Build()
	{
		var shell = Sculpt.Paint( Shell, 0.35f );
		var dark = Sculpt.Paint( ShellDark, 0.4f );
		var blue = Sculpt.Paint( HeadBlue, 0.3f );
		var leg = Sculpt.Paint( Leg, 0.45f );
		var belly = Sculpt.Paint( Belly, 0.5f );
		var red = Sculpt.Paint( Glove, 0.25f );
		var white = Sculpt.Paint( new Color( 0.96f, 0.96f, 0.94f ), 0.6f );
		var satin = Sculpt.Paint( Satin, 0.2f, 0.2f );
		var gold = Sculpt.Paint( Gold, 0.2f, 0.9f );
		var gem = Sculpt.Glow( new Color( 1f, 0.15f, 0.2f ), 1.5f );
		var guardMat = Sculpt.Paint( new Color( 0.2f, 0.85f, 1f ), 0.2f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		var rim = Sculpt.Glow( new Color( 0.3f, 1f, 0.35f ), 2.5f );

		body = new Node3D { Name = "Body", Position = new Vector3( 0f, 0.55f * Size, 0f ), Scale = Vector3.One * Size };
		AddChild( body );

		// The tail curls back and down to the floor: it stands and bounces on it.
		var link = Sculpt.Joint( body, new Vector3( 0f, -0.05f, 0.16f ), "Tail" );
		for ( var k = 0; k < 6; k++ )
		{
			var r = MathX.Lerp( 0.2f, 0.1f, k / 5f );
			SmoothKit.Ball( link, new Vector3( 0f, -0.03f, 0.06f ), new Vector3( r * 2f, r * 1.5f, 0.17f ), k % 2 == 0 ? shell : dark, null, "Tail Link" );
			SmoothKit.Ball( link, new Vector3( 0f, -0.03f - r * 0.55f, 0.06f ), new Vector3( r * 1.6f, r * 0.6f, 0.14f ), belly, null, "Tail Belly" );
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
			SmoothKit.Fin( link, Vector3.Zero, SmoothKit.Aim( new Vector3( MathF.Sin( a ), -0.2f, MathF.Cos( a ) ).Normalized(), Vector3.Up ), 0.2f, 0.11f, k is 0 or 4 ? leg : blue, 0.05f );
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

		// The shorts: purple satin with white side stripes, over the tail's root.
		SmoothKit.Ball( body, new Vector3( 0f, -0.02f, 0.08f ), new Vector3( 0.5f, 0.3f, 0.48f ), satin, null, "Shorts" );
		foreach ( var x in new[] { -1f, 1f } )
			SmoothKit.Ball( body, new Vector3( x * 0.235f, -0.02f, 0.08f ), new Vector3( 0.04f, 0.29f, 0.12f ), white, null, "Shorts Stripe" );

		// The upright torso: banded green segments with a pale front, the gold title belt round its waist.
		torso = Sculpt.Joint( body, new Vector3( 0f, 0.06f, -0.02f ), "Torso" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.15f, 0f ), new Vector3( 0.42f, 0.32f, 0.36f ), shell, null, "Chest" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.38f, -0.02f ), new Vector3( 0.4f, 0.3f, 0.34f ), dark, null, "Chest" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.58f, -0.04f ), new Vector3( 0.36f, 0.26f, 0.3f ), shell, null, "Chest" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.34f, -0.1f ), new Vector3( 0.3f, 0.5f, 0.2f ), belly, null, "Front" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.07f, 0f ), new Vector3( 0.47f, 0.12f, 0.41f ), gold, null, "Title Belt" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.07f, -0.2f ), new Vector3( 0.22f, 0.16f, 0.06f ), gold, null, "Belt Plate" );
		SmoothKit.Ball( torso, new Vector3( 0f, 0.07f, -0.23f ), new Vector3( 0.07f, 0.07f, 0.03f ), gem, null, "Belt Gem" );
		foreach ( var x in new[] { -0.075f, 0.075f } )
			SmoothKit.Ball( torso, new Vector3( x, 0.07f, -0.22f ), new Vector3( 0.035f, 0.035f, 0.02f ), white, null, "Belt Stud" );

		// The head: blue, a gum shield, orange antenna paddles and feelers, eyes on stalks.
		head = Sculpt.Joint( torso, new Vector3( 0f, 0.76f, -0.06f ), "Head" );
		SmoothKit.Ball( head, Vector3.Zero, new Vector3( 0.3f, 0.24f, 0.32f ), blue, null, "Head" );
		Sculpt.Cone( head, new Vector3( 0f, 0.05f, -0.1f ), new Vector3( 0f, 0.07f, -0.22f ), 0.06f, blue, 6, "Rostrum" );
		SmoothKit.Ball( head, new Vector3( 0f, -0.08f, -0.14f ), new Vector3( 0.15f, 0.06f, 0.05f ), guardMat, null, "Gum Shield" );
		foreach ( var x in new[] { -1f, 1f } )
		{
			SmoothKit.Fin( head, new Vector3( x * 0.08f, 0.02f, -0.12f ), SmoothKit.Aim( new Vector3( x * 0.6f, 0.4f, -0.7f ).Normalized(), Vector3.Up ), 0.2f, 0.09f, leg, 0.06f );
			var feeler = Sculpt.Joint( head, new Vector3( x * 0.04f, 0.04f, -0.14f ), "Feeler" );
			SmoothKit.Tube( feeler, Vector3.Zero, new Vector3( x * 0.18f, 0.32f, -0.12f ), 0.014f, 0.009f, leg, "Feeler Piece" );
			SmoothKit.Tube( feeler, new Vector3( x * 0.18f, 0.32f, -0.12f ), new Vector3( x * 0.34f, 0.46f, 0.25f ), 0.009f, 0.004f, leg, "Feeler Piece" );
			feelers.Add( feeler );

			var stalkTo = new Vector3( x * 0.1f, 0.22f, -0.08f );
			SmoothKit.Tube( head, new Vector3( x * 0.06f, 0.08f, -0.06f ), stalkTo, 0.035f, 0.03f, blue, "Eye Stalk" );
			var eye = Sculpt.Joint( head, stalkTo, "Eye Swivel" );
			var almond = new Node3D { Name = "Alien Eye" };
			eye.AddChild( almond );
			almond.Basis = new Basis( new Quaternion( Vector3.Back, new Vector3( x * 0.5f, 0.2f, -0.85f ).Normalized() ) ) * new Basis( Vector3.Back, -x * MathX.Rad( 38f ) );
			Sculpt.Blob( almond, Vector3.Zero, new Vector3( 0.09f, 0.14f, 0.08f ), rim, name: "Eye Rim" );
			Sculpt.Blob( almond, new Vector3( 0f, 0f, 0.015f ), new Vector3( 0.075f, 0.12f, 0.07f ), black, name: "Eye" );
			var side = x < 0f ? 0 : 1;
			eyes[side] = eye;
			var part = CreaturePart.Create( this, 2 + side, side == 0 ? "Mantis Eye L" : "Mantis Eye R", 0.09f );
			eye.AddChild( part );
		}

		// The arms: clubs in red boxing gloves with white cuffs.
		for ( var side = 0; side < 2; side++ )
		{
			var x = side == 0 ? -1f : 1f;
			var shoulder = Sculpt.Joint( torso, new Vector3( x * 0.2f, 0.5f, -0.12f ), "Shoulder" );
			SmoothKit.Ball( shoulder, Vector3.Zero, Vector3.One * 0.12f, shell, null, "Shoulder Ball" );
			SmoothKit.Tube( shoulder, Vector3.Zero, new Vector3( 0f, -0.26f, -0.08f ), 0.06f, 0.055f, shell, "Upper Arm" );
			var elbow = Sculpt.Joint( shoulder, new Vector3( 0f, -0.26f, -0.08f ), "Elbow" );
			SmoothKit.Tube( elbow, Vector3.Zero, new Vector3( 0f, 0f, -0.24f ), 0.055f, 0.05f, dark, "Forearm" );
			var g = Sculpt.Joint( elbow, new Vector3( 0f, 0f, -0.32f ), "Glove" );
			SmoothKit.Ball( g, Vector3.Zero, new Vector3( 0.24f, 0.22f, 0.27f ), red, null, "Glove Fist" );
			SmoothKit.Ball( g, new Vector3( -x * 0.1f, 0.03f, -0.02f ), new Vector3( 0.08f, 0.08f, 0.13f ), red, null, "Glove Thumb" );
			SmoothKit.Tube( g, new Vector3( 0f, 0f, 0.1f ), new Vector3( 0f, 0f, 0.18f ), 0.085f, 0.08f, white, "Glove Cuff" );
			SmoothKit.Ball( g, new Vector3( 0f, 0.06f, -0.05f ), new Vector3( 0.12f, 0.05f, 0.1f ), Sculpt.Paint( Glove.Lightened( 0.35f ), 0.15f ), null, "Glove Shine" );
			var part = CreaturePart.Create( this, 5 + side, side == 0 ? "Mantis Glove L" : "Mantis Glove R", 0.15f );
			g.AddChild( part );
			shoulders[side] = shoulder;
			elbows[side] = elbow;
			gloves[side] = g;
		}

		// What else can be shot: the head (0) and the body (1).
		var headPart = CreaturePart.Create( this, 0, "Mantis Head", 0.17f );
		head.AddChild( headPart );
		var bodyPart = CreaturePart.Create( this, 1, "Mantis Body", 0.27f );
		torso.AddChild( bodyPart );
		bodyPart.Position = new Vector3( 0f, 0.3f, 0f );

		tauntSign = new Label3D
		{
			Name = "Taunt Sign", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 56, PixelSize = 0.004f,
			Modulate = new Color( 1f, 0.85f, 0.3f ), OutlineModulate = new Color( 0.35f, 0.05f, 0.25f ), OutlineSize = 14, NoDepthTest = true,
			Position = new Vector3( 0f, 1.75f * Size, 0f ), Visible = false, Font = UiStyle.Display,
		};
		AddChild( tauntSign );
	}

	void ShowTaunt() { if ( tauntSign is not null ) tauntSign.Text = TauntLines[Rng.Int( 0, TauntLines.Length - 1 )]; }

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
		SmoothKit.Spring( ref cock, ref cockVel, winding && !rolling ? 1f : 0f, winding ? 12f : 9f, 0.6f, dt );
		var leanWant = act == Act.Stagger ? -0.6f : act is Act.Combo ? 0.35f : act == Act.Haymaker ? (rolling ? -0.15f : winding ? -0.25f : 0.5f) : act == Act.Guard ? 0.25f : 0.1f;
		SmoothKit.Spring( ref lean, ref leanVel, leanWant, 4f, 0.5f, dt );

		// The boxer's bounce on its tail, quicker as it moves; the shuffle of its little legs.
		bounce += dt * (act == Act.Taunt ? 4f : 7f + speed);
		gait += dt * (3f + speed * 6f);
		var hop = act is Act.Walk or Act.Combo ? MathF.Abs( MathF.Sin( bounce ) ) * 0.06f : act == Act.Taunt ? MathF.Abs( MathF.Sin( bounce ) ) * 0.04f : 0f;
		body.Position = new Vector3( 0f, (0.55f + hop + roll * MathF.Abs( MathF.Sin( rollSpin ) ) * 0.04f) * Size, 0f );
		body.Rotation = new Vector3( -lean * 0.25f, 0f, MathF.Sin( bounce * 0.5f ) * 0.05f );
		torso.Rotation = new Vector3( -lean * 0.45f - guard * 0.2f, act == Act.Combo ? MathF.Sin( a * 18f ) * 0.25f : winding ? cock * 0.6f : 0f, 0f );
		head.Rotation = new Vector3( -roll * 0.12f, roll * MathF.Sin( rollSpin * 0.5f ) * 0.18f, 0f );
		for ( var i = 0; i < legs.Count; i++ )
		{
			var side = (float)legs[i].GetMeta( "side" );
			var phase = gait + (i % 3) * 2f + (side < 0f ? 0f : MathF.PI);
			var step = MathF.Min( 1f, speed / 2f );
			legs[i].Rotation = new Vector3( 0f, MathF.Sin( phase ) * 0.4f * step, side * MathF.Max( 0f, MathF.Cos( phase ) ) * 0.25f * step );
		}
		for ( var i = 0; i < tailLinks.Count; i++ )
			tailLinks[i].Rotation = new Vector3( 0.12f - hop * 1.5f + MathF.Sin( t * 2f - i * 0.6f ) * 0.04f, MathF.Sin( t * 1.3f - i * 0.5f ) * 0.05f, 0f );
		foreach ( var f in feelers ) f.Rotation = new Vector3( MathF.Sin( t * 1.6f + f.Position.X * 20f ) * 0.15f, MathF.Sin( t * 1.1f + f.Position.X * 9f ) * 0.2f, 0f );

		// The eyes swivel on their own: the left one keeps on you, the right one wanders.
		var local = head.GlobalTransform.AffineInverse() * aim;
		var lookYaw = MathF.Atan2( -local.X, -local.Z );
		eyes[0].Rotation = new Vector3( MathF.Sin( t * 0.7f ) * 0.15f, MathX.Clamp( lookYaw, -0.8f, 0.8f ), 0f );
		eyes[1].Rotation = new Vector3( MathF.Sin( t * 1.9f ) * 0.4f, MathF.Sin( t * 1.3f + 1f ) * 0.9f, MathF.Sin( t * 0.9f ) * 0.2f );

		// The arms: up by the face, snapped straight on a punch, wound back for the haymaker, tucked in the guard, up in the flex.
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
			var sh = MathX.Lerp( 0.35f, 1.5f, e ) - 0.9f * c + guard * 0.55f + flex * 2.3f + jig;
			var el = MathX.Lerp( 1f, -1.35f, e ) + 0.5f * c + guard * 0.7f + flex * 0.5f;
			var yaw = -x * (c * 0.7f) + x * e * 0.15f * (act == Act.Haymaker ? -3f : 1f) - x * guard * 0.3f;
			// "Why I oughta": the fists roll round each other in front of its face, the two half a turn apart, the elbows
			// held out forward so the gloves stay well clear of the head.
			var phase = rollSpin + side * MathF.PI;
			var rollSh = 1.25f + 0.28f * MathF.Sin( phase );
			var rollEl = 1.25f + 0.35f * MathF.Cos( phase ) - rollSh;
			sh = MathX.Lerp( sh, rollSh, roll );
			el = MathX.Lerp( el, rollEl, roll );
			yaw = MathX.Lerp( yaw, x * 0.12f, roll );
			shoulders[side].Rotation = new Vector3( sh, yaw, -x * (0.15f + flex * 0.5f) );
			elbows[side].Rotation = new Vector3( el, 0f, 0f );
			// Flexing, the gloves turn in toward its head.
			if ( gloves[side] is { } g && IsInstanceValid( g ) ) g.Rotation = new Vector3( 0f, 0f, x * flex * 0.6f );
		}
		tauntSign.Visible = act == Act.Taunt && !IsDead;
		tauntSign.Scale = Vector3.One * (1f + 0.12f * MathF.Sin( t * 12f ));
	}

	/// <summary> A glove is shot off: it flies away and that arm can only slap. </summary>
	void KnockGloveOff( int side, bool quiet = false )
	{
		if ( gloveGone[side] ) return;
		var wasStrong = side == StrongSide;
		gloveGone[side] = true;
		GlovesOff++;
		var g = gloves[side];
		if ( g is not null && IsInstanceValid( g ) )
		{
			var at = g.GlobalTransform;
			var flying = new ShrimpHat { Name = "Mantis Glove Flying", Velocity = Ahead * -2f + Vector3.Up * 3f + Rng.InSphere( 1f ) };
			GetTree().CurrentScene.AddChild( flying );
			foreach ( var child in g.GetChildren() )
				if ( child is CreaturePart part ) part.QueueFree();
			g.Reparent( flying, false );
			flying.GlobalTransform = at;
			g.Transform = Transform3D.Identity;
			gloves[side] = null;
		}
		if ( !quiet ) Sfx.Play( "mantis_block", GlobalPosition + Vector3.Up, 0.9f, 0.7f );
		if ( !IsDead && !Puppet && act == Act.Haymaker && thrown == 0 && wasStrong ) { Staggers++; Begin( Act.Stagger ); }
	}
}
