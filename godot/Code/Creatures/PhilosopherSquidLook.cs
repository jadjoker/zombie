using Godot;

/// <summary>
/// The Philosopher Squid's look, built in code in metres (facing -Z): an upright purple squid with a pointed mantle and
/// fins, a white toga with a gold clasp, a green laurel wreath, the classic alien eyes behind round gold spectacles, a
/// beard of short tentacles, two arms (one strokes the beard, one holds the scroll) and long trailing tentacles. A bulb
/// lights over its head for Eureka, and the "?" of the Question hangs beside the player's view.
/// </summary>
public partial class PhilosopherSquid
{
	static readonly Color Skin = new( 0.55f, 0.25f, 0.7f );
	static readonly Color Spots = new( 0.85f, 0.45f, 0.9f );
	static readonly Color Toga = new( 0.96f, 0.95f, 0.9f );
	static readonly Color Gold = new( 0.96f, 0.76f, 0.26f );
	static readonly Color Laurel = new( 0.3f, 0.6f, 0.2f );
	public override Color Blood => new( 0.35f, 0.2f, 0.9f );
	public override GibRecipe Gibs => GibRecipes.Jelly( Skin, Spots, Blood, true );

	static readonly string[] Answers = { "!", "AH, I SEE.", "QUITE SO.", "HMM, INDEED.", "TOUCHE!" };

	Node3D body, mantle, beardRoot, armBeard, armScroll, scroll, bulb;
	readonly List<Node3D> beard = new(), tentacles = new(), fins = new();
	Label3D question, sign;
	CreaturePart bulbPart;
	OmniLight3D bulbLight;
	float scrollKick, signLeft;

	public Vector3 ScrollAt => scroll is not null && IsInstanceValid( scroll ) && scroll.IsInsideTree() ? scroll.GlobalPosition : GlobalPosition + Vector3.Up;
	public Vector3 BulbAt => GlobalPosition + Vector3.Up * 2.55f;

	void Build()
	{
		var skin = Sculpt.Paint( Skin, 0.45f );
		var spots = Sculpt.Paint( Spots, 0.5f );
		var toga = Sculpt.Paint( Toga, 0.8f );
		var gold = Sculpt.Paint( Gold, 0.25f, 0.9f );
		var laurel = Sculpt.Paint( Laurel, 0.6f );
		var paper = Sculpt.Paint( new Color( 0.95f, 0.88f, 0.7f ), 0.8f );
		var wood = Sculpt.Paint( new Color( 0.45f, 0.28f, 0.15f ), 0.7f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		var rim = Sculpt.Glow( new Color( 0.3f, 1f, 0.35f ), 2.5f );
		var glass = new StandardMaterial3D { AlbedoColor = new Color( 0.8f, 0.95f, 1f, 0.18f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f };

		body = new Node3D { Name = "Body" };
		AddChild( body );

		// The head and mantle: a tall pointed hood over the eyes, two fins at the top.
		mantle = Sculpt.Joint( body, new Vector3( 0f, 1.15f, 0f ), "Mantle" );
		SmoothKit.Ball( mantle, new Vector3( 0f, 0.15f, 0f ), new Vector3( 0.42f, 0.42f, 0.4f ), skin, null, "Head" );
		SmoothKit.Tube( mantle, new Vector3( 0f, 0.3f, 0.05f ), new Vector3( 0f, 1.15f, 0.2f ), 0.36f, 0.05f, skin, "Mantle Hood" );
		for ( var k = 0; k < 7; k++ )
			SmoothKit.Ball( mantle, new Vector3( Rng.Float( -0.25f, 0.25f ), Rng.Float( 0.3f, 0.9f ), Rng.Float( -0.1f, 0.3f ) ), Vector3.One * Rng.Float( 0.04f, 0.07f ), spots, null, "Spot" );
		foreach ( var x in new[] { -1f, 1f } )
		{
			var fin = Sculpt.Joint( mantle, new Vector3( x * 0.08f, 0.95f, 0.18f ), "Fin" );
			SmoothKit.Ball( fin, new Vector3( x * 0.2f, 0f, 0f ), new Vector3( 0.24f, 0.2f, 0.04f ), spots, null, "Fin Blade" );
			fins.Add( fin );
		}
		var head = CreaturePart.Create( this, 0, "Squid Head", 0.4f );
		mantle.AddChild( head );
		head.Position = new Vector3( 0f, 0.55f, 0.1f );

		// The laurel wreath round the brow.
		for ( var k = 0; k < 14; k++ )
		{
			var ang = k / 14f * MathF.Tau;
			if ( MathF.Abs( MathF.Sin( ang * 0.5f ) ) < 0.12f ) continue;   // open at the front
			var at = new Vector3( MathF.Sin( ang ) * 0.4f, 0.42f, -MathF.Cos( ang ) * 0.38f + 0.04f );
			var leaf = SmoothKit.Ball( mantle, at, new Vector3( 0.05f, 0.025f, 0.1f ), laurel, null, "Laurel Leaf" );
			leaf.Rotation = new Vector3( 0.4f, -ang + (k % 2 == 0 ? 0.6f : -0.6f), 0f );
		}

		// The eyes behind round gold spectacles.
		foreach ( var x in new[] { -1f, 1f } )
		{
			var eye = Sculpt.Joint( mantle, new Vector3( x * 0.17f, 0.12f, -0.33f ), "Squid Eye" );
			SmoothKit.Ball( eye, Vector3.Zero, new Vector3( 0.11f, 0.075f, 0.05f ), rim, null, "Eye Rim" ).Rotation = new Vector3( 0f, 0f, x * 0.6f );
			SmoothKit.Ball( eye, new Vector3( 0f, 0f, -0.015f ), new Vector3( 0.095f, 0.06f, 0.045f ), black, null, "Eye" ).Rotation = new Vector3( 0f, 0f, x * 0.6f );
			for ( var k = 0; k < 12; k++ )
			{
				float A( int i ) => i / 12f * MathF.Tau;
				var p0 = new Vector3( MathF.Cos( A( k ) ) * 0.13f, MathF.Sin( A( k ) ) * 0.13f, -0.07f );
				var p1 = new Vector3( MathF.Cos( A( k + 1 ) ) * 0.13f, MathF.Sin( A( k + 1 ) ) * 0.13f, -0.07f );
				Sculpt.Limb( eye, p0, p1, 0.012f, 0.012f, gold, "Spectacle Rim" );
			}
			SmoothKit.Ball( eye, new Vector3( 0f, 0f, -0.07f ), new Vector3( 0.12f, 0.12f, 0.01f ), glass, null, "Spectacle Glass" );
			Sculpt.Limb( eye, new Vector3( x * 0.13f, 0f, -0.07f ), new Vector3( x * 0.24f, 0.03f, 0.2f ), 0.01f, 0.01f, gold, "Spectacle Arm" );
		}
		Sculpt.Limb( mantle, new Vector3( -0.04f, 0.13f, -0.41f ), new Vector3( 0.04f, 0.13f, -0.41f ), 0.012f, 0.012f, gold, "Spectacle Bridge" );
		var eyes = CreaturePart.Create( this, 2, "Squid Eyes", 0.17f );
		mantle.AddChild( eyes );
		eyes.Position = new Vector3( 0f, 0.12f, -0.33f );

		// The tentacle beard under the eyes.
		beardRoot = Sculpt.Joint( body, new Vector3( 0f, 1.05f, -0.28f ), "Beard" );
		for ( var k = 0; k < 7; k++ )
		{
			var x = (k - 3f) * 0.07f;
			var link = Sculpt.Joint( beardRoot, new Vector3( x, 0f, MathF.Abs( x ) * 0.6f ), "Beard Tentacle" );
			for ( var j = 0; j < 3; j++ )
			{
				var r = MathX.Lerp( 0.045f, 0.015f, j / 2f );
				SmoothKit.Tube( link, Vector3.Zero, new Vector3( 0f, -0.13f, -0.02f ), r, r * 0.75f, skin, "Beard Piece" );
				beard.Add( link );
				link = Sculpt.Joint( link, new Vector3( 0f, -0.13f, -0.02f ), "Beard Tentacle" );
			}
		}

		// The toga: a white drape over the body with a gold clasp at one shoulder and a sash across.
		SmoothKit.Tube( body, new Vector3( 0f, 1.05f, 0f ), new Vector3( 0f, 0.45f, 0f ), 0.4f, 0.48f, toga, "Toga" );
		SmoothKit.Ball( body, new Vector3( 0f, 0.45f, 0f ), new Vector3( 0.48f, 0.12f, 0.48f ), toga, null, "Toga Hem" );
		Sculpt.Limb( body, new Vector3( 0.32f, 1.02f, -0.18f ), new Vector3( -0.3f, 0.55f, -0.3f ), 0.07f, 0.07f, toga, "Toga Sash" );
		SmoothKit.Ball( body, new Vector3( 0.3f, 1.0f, -0.24f ), Vector3.One * 0.07f, gold, null, "Toga Clasp" );
		var torso = CreaturePart.Create( this, 1, "Squid Body", 0.45f );
		body.AddChild( torso );
		torso.Position = new Vector3( 0f, 0.75f, 0f );

		// The arms: the left strokes the beard, the right holds the scroll out to read.
		armBeard = Sculpt.Joint( body, new Vector3( -0.38f, 0.95f, -0.1f ), "Arm Beard" );
		SmoothKit.Tube( armBeard, Vector3.Zero, new Vector3( 0.05f, -0.15f, -0.3f ), 0.07f, 0.05f, skin, "Arm" );
		SmoothKit.Tube( armBeard, new Vector3( 0.05f, -0.15f, -0.3f ), new Vector3( 0.3f, 0.02f, -0.36f ), 0.05f, 0.03f, skin, "Arm" );
		armScroll = Sculpt.Joint( body, new Vector3( 0.38f, 0.92f, -0.1f ), "Arm Scroll" );
		SmoothKit.Tube( armScroll, Vector3.Zero, new Vector3( 0.15f, -0.2f, -0.35f ), 0.07f, 0.05f, skin, "Arm" );
		scroll = Sculpt.Joint( armScroll, new Vector3( 0.15f, -0.2f, -0.42f ), "Scroll" );
		SmoothKit.Tube( scroll, new Vector3( -0.22f, 0f, 0f ), new Vector3( -0.22f, -0.35f, -0.02f ), 0.05f, 0.05f, wood, "Scroll Roll" );
		SmoothKit.Tube( scroll, new Vector3( 0.22f, 0f, 0f ), new Vector3( 0.22f, -0.35f, -0.02f ), 0.05f, 0.05f, wood, "Scroll Roll" );
		Sculpt.Block( scroll, new Vector3( 0f, -0.17f, -0.01f ), new Vector3( 0.42f, 0.33f, 0.01f ), paper, null, "Scroll Page" );
		for ( var k = 0; k < 5; k++ ) Sculpt.Block( scroll, new Vector3( 0f, -0.06f - k * 0.055f, -0.02f ), new Vector3( 0.3f, 0.012f, 0.005f ), black, null, "Scroll Line" );
		var scrollPart = CreaturePart.Create( this, 4, "Squid Scroll", 0.22f );
		scroll.AddChild( scrollPart );
		scrollPart.Position = new Vector3( 0f, -0.17f, 0f );

		// The long tentacles trailing under the toga.
		for ( var k = 0; k < 8; k++ )
		{
			var ang = k / 8f * MathF.Tau;
			var link = Sculpt.Joint( body, new Vector3( MathF.Sin( ang ) * 0.3f, 0.42f, MathF.Cos( ang ) * 0.3f ), "Tentacle" );
			link.SetMeta( "phase", ang );
			for ( var j = 0; j < 5; j++ )
			{
				var r = MathX.Lerp( 0.08f, 0.02f, j / 4f );
				SmoothKit.Tube( link, Vector3.Zero, new Vector3( 0f, -0.16f, 0f ), r, r * 0.8f, j % 2 == 0 ? skin : spots, "Tentacle Piece" );
				tentacles.Add( link );
				link = Sculpt.Joint( link, new Vector3( 0f, -0.16f, 0f ), "Tentacle" );
			}
		}

		// Eureka's bulb: hidden till it has the idea.
		bulb = Sculpt.Joint( body, new Vector3( 0f, 2.55f, 0f ), "Eureka Bulb" );
		SmoothKit.Ball( bulb, Vector3.Zero, new Vector3( 0.22f, 0.26f, 0.22f ), Sculpt.Glow( new Color( 1f, 0.95f, 0.45f ), 4f ), null, "Bulb Glass" );
		SmoothKit.Tube( bulb, new Vector3( 0f, -0.2f, 0f ), new Vector3( 0f, -0.36f, 0f ), 0.1f, 0.08f, gold, "Bulb Screw" );
		bulbLight = new OmniLight3D { LightColor = new Color( 1f, 0.9f, 0.5f ), LightEnergy = 2.5f, OmniRange = 6f, ShadowEnabled = false };
		bulb.AddChild( bulbLight );
		bulbPart = CreaturePart.Create( this, 3, "Eureka Bulb", 0.3f );
		bulb.AddChild( bulbPart );
		ShowBulb( false );

		// The Question's "?" (top level: it hangs beside the player, not the squid) and the line it says.
		question = new Label3D
		{
			Name = "Question Mark", Text = "?", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 200, PixelSize = 0.004f,
			Modulate = new Color( 0.85f, 0.5f, 1f ), OutlineModulate = new Color( 0.15f, 0.02f, 0.25f ), OutlineSize = 24, NoDepthTest = true,
			Visible = false, Font = UiStyle.Display, TopLevel = true,
		};
		AddChild( question );
		sign = new Label3D
		{
			Name = "Squid Sign", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 56, PixelSize = 0.004f,
			Modulate = new Color( 1f, 0.9f, 0.5f ), OutlineModulate = new Color( 0.2f, 0.05f, 0.3f ), OutlineSize = 12, NoDepthTest = true,
			Position = new Vector3( 0f, 3.1f, 0f ), Visible = false, Font = UiStyle.Display,
		};
		AddChild( sign );
	}

	void ShowBulb( bool on )
	{
		if ( bulb is null ) return;
		bulb.Visible = on;
		if ( bulbPart?.Collider is { } c ) c.Disabled = !on;
	}

	void ShowAnswer()
	{
		if ( sign is null ) return;
		sign.Text = Answers[Rng.Int( 0, Answers.Length - 1 )];
		signLeft = 1.6f;
	}

	void Pose( float t, float dt )
	{
		var a = (float)sinceAct;
		scrollKick = MathX.Approach( scrollKick, 0f, dt * 3f );
		signLeft = MathF.Max( 0f, signLeft - dt );
		var thinking = act is Act.Question or Act.Eureka;
		var jet = act == Act.Jet;

		// It bobs and the mantle sways; a jet squeezes it and tips it along.
		body.Position = new Vector3( 0f, MathF.Sin( t * 1.6f ) * 0.08f, 0f );
		var squeeze = jet ? 0.8f + 0.2f * MathF.Sin( a * 20f ) : 1f;
		body.Scale = new Vector3( squeeze, 2f - squeeze, squeeze );
		body.Rotation = new Vector3( jet ? 0.6f : act == Act.Stunned ? MathF.Sin( t * 6f ) * 0.3f : MathF.Sin( t * 0.9f ) * 0.05f, 0f, act == Act.Stunned ? MathF.Cos( t * 5f ) * 0.25f : 0f );
		mantle.Rotation = new Vector3( thinking ? -0.15f : MathF.Sin( t * 1.1f ) * 0.06f, 0f, thinking ? MathF.Sin( t * 1.3f ) * 0.12f : 0f );
		foreach ( var fin in fins ) fin.Rotation = new Vector3( 0f, 0f, MathF.Sin( t * 5f ) * 0.3f );

		// The beard sways, the arm strokes it while thinking; the scroll arm flicks a scroll out.
		for ( var i = 0; i < beard.Count; i++ ) beard[i].Rotation = new Vector3( 0.1f + MathF.Sin( t * 2f - i * 0.6f ) * 0.15f, 0f, MathF.Sin( t * 1.4f + i ) * 0.08f );
		armBeard.Rotation = new Vector3( thinking ? MathF.Sin( t * 4f ) * 0.15f : 0.4f, 0f, 0f );
		armScroll.Rotation = new Vector3( -scrollKick * 1.4f + (act == Act.Scrolls ? -0.3f : 0f), 0f, 0f );

		// The tentacles trail and curl slowly.
		for ( var i = 0; i < tentacles.Count; i++ )
		{
			var root = i / 5;
			var ph = root * 0.8f + (i % 5) * 0.5f;
			var trail = jet ? 0.5f : 0.12f;
			tentacles[i].Rotation = new Vector3( trail + MathF.Sin( t * 1.5f - ph ) * 0.2f, 0f, MathF.Cos( t * 1.2f - ph ) * 0.15f );
		}

		// The bulb flickers on and swells.
		if ( bulb.Visible )
		{
			var grow = MathF.Min( 1f, a / 0.3f );
			bulb.Scale = Vector3.One * grow * (1f + 0.08f * MathF.Sin( t * 18f ));
			bulbLight.LightEnergy = 2f + 1.5f * MathF.Max( 0f, MathF.Sin( t * 25f ) );
		}

		// The "?" beside the player's view: purple, then red as time runs out, green as they look at it.
		question.Visible = act == Act.Question && !IsDead;
		if ( question.Visible )
		{
			question.GlobalPosition = questionAt + Vector3.Up * MathF.Sin( t * 3f ) * 0.08f;
			var late = MathX.Clamp( a / QuestionTime, 0f, 1f );
			var mood = new Color( 0.85f, 0.5f, 1f ).Lerp( new Color( 1f, 0.2f, 0.15f ), late ).Lerp( new Color( 0.4f, 1f, 0.5f ), MathX.Clamp( AnswerProgress, 0f, 1f ) );
			question.Modulate = mood;
			question.Scale = Vector3.One * (1f + 0.15f * MathF.Sin( t * (8f + late * 10f) ) - 0.4f * MathX.Clamp( AnswerProgress, 0f, 1f ));
		}
		sign.Visible = signLeft > 0f && !IsDead;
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
