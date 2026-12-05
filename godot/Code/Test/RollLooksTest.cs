using Godot;

/// <summary>
/// --rolllooks --shots dir (a window): the Pinball-Bot's roll in each `Jetpack.RollLooks` mock-up, from the game's third
/// person view and close from the side, and one picture of them all side by side (`rolllooks_all.png`, left to right in
/// the enum's order; top row the game's view, bottom row close).
/// </summary>
public partial class AutoTest
{
	const float Tip = 0.18f;

	async Task RollLooksTest()
	{
		var a = await ToyArena( RobotClass.PinballBot, "rolllooks_portrait" );
		var jet = player.GetNode<Jetpack>( "Jetpack" );
		var looks = Enum.GetValues<Jetpack.RollLooks>();
		await Wait( 4f );   // past the wave banner
		var pictures = new List<(Image Game, Image Close)>();
		foreach ( var look in looks )
		{
			Jetpack.RollLook = look;
			jet.TestRefill();
			Stand( a );
			await Face( a, a.Spot + a.Ahead * 10f + Vector3.Up * 0.5f );
			await Wait( 0.2f );
			jet.TestRoll();
			// Strapped in: every hand and foot stays inside the glass (bones are wrists and ankles; a fist or boot reaches
			// `Tip` past them).
			var widest = 0f;
			var widestBone = "";
			var each = new Dictionary<string, float>();
			for ( var f = 0; f < 10; f++ )
			{
				await Wait( 0.05f );
				if ( !Jetpack.RollSpreads || f < 4 ) continue;   // (after the curl-up blend, ~0.2 s)
				var centre = player.GlobalPosition + Vector3.Up * (Jetpack.ShellRadius - 0.16f);
				foreach ( var bone in new[] { "hand_L", "hand_R", "foot_L", "foot_R", "head" } )
				{
					var d = Rig.BoneAt( bone ).DistanceTo( centre ) + (bone == "head" ? 0.2f : Tip) * PlayerRig.SpreadScale;
					each[bone] = MathF.Max( each.GetValueOrDefault( bone ), d );
					if ( d > widest ) { widest = d; widestBone = bone; }
				}
			}
			if ( Jetpack.RollSpreads )
			{
				GD.Print( $"[autotest] rolllooks {look}: furthest reach {widest:0.00} m ({widestBone}) in a {Jetpack.ShellRadius:0.00} m ball; {string.Join( ", ", each.Select( kv => $"{kv.Key} {kv.Value:0.00}" ) )}; pelvis {Rig.BoneAt( "pelvis" ).DistanceTo( player.GlobalPosition + Vector3.Up * (Jetpack.ShellRadius - 0.16f) ):0.00}" );
				Check( widest < Jetpack.ShellRadius - 0.05f, $"the robot pokes out of the {look} roll ball ({widestBone})" );
			}
			var game = await Picture( $"rolllooks_{look}_game" );
			var side = a.Side;
			player.CameraOverride = _ =>
			{
				var centre = player.GlobalPosition + Vector3.Up * (Jetpack.ShellRadius - 0.16f);
				var eye = centre + side * 3.4f + Vector3.Up * 0.7f + a.Ahead * 1.2f;
				return new Transform3D( Shapes.LookAt( centre - eye ), eye );
			};
			await Wait( 0.1f );
			var close = await Picture( $"rolllooks_{look}_close" );
			player.CameraOverride = null;
			pictures.Add( (game, close) );
			if ( jet.Rolling ) jet.TestRoll();
			await Wait( 0.6f );
		}
		Jetpack.RollLook = Jetpack.RollLooks.Glass;
		if ( shots is not null && pictures.All( p => p.Game is not null && p.Close is not null ) )
		{
			// All of them side by side, half size.
			var w = pictures[0].Game.GetWidth() / 2;
			var h = pictures[0].Game.GetHeight() / 2;
			var sheet = Image.CreateEmpty( w * pictures.Count, h * 2, false, Image.Format.Rgb8 );
			for ( var i = 0; i < pictures.Count; i++ )
				foreach ( var (img, row) in new[] { (pictures[i].Game, 0), (pictures[i].Close, 1) } )
				{
					img.Convert( Image.Format.Rgb8 );
					img.Resize( w, h, Image.Interpolation.Bilinear );
					sheet.BlitRect( img, new Rect2I( 0, 0, w, h ), new Vector2I( i * w, row * h ) );
				}
			var path = System.IO.Path.Combine( shots, "rolllooks_all.png" );
			sheet.SavePng( path );
			GD.Print( $"[autotest] shot {path}" );
		}
		Check( !jet.Rolling, "a roll did not end" );
		Done();
	}

	/// <summary>
	/// --rollassist: the roll straight ahead past crabs just off its line (1.4 to 2.6 m to the side, one dead ahead), once
	/// for each `Jetpack.RollAssists` mode; prints how many each one bowled.
	/// </summary>
	async Task RollAssistTest()
	{
		var a = await ToyArena( RobotClass.PinballBot, "rollassist_portrait" );
		var jet = player.GetNode<Jetpack>( "Jetpack" );
		var layout = new[] { (4f, 1.7f), (5.5f, 0.2f), (7f, -2f), (10f, 1.4f), (13f, -2.6f) };
		foreach ( var mode in Enum.GetValues<Jetpack.RollAssists>() )
		{
			Jetpack.RollAssist = mode;
			var crabs = layout.Select( p => Crab( a, a.Spot + a.Ahead * p.Item1 + a.Side * p.Item2, 600f ) ).ToList();
			await Wait( 0.8f );
			jet.TestRefill();
			Stand( a );
			await Face( a, a.Spot + a.Ahead * 10f + Vector3.Up * 0.5f );
			await Wait( 0.1f );
			jet.TestRoll();
			for ( var i = 0; i < 80 && jet.Rolling; i++ ) await Wait( 0.05f );
			var bowled = jet.BowledThisRoll;
			if ( jet.Rolling ) jet.TestRoll();
			GD.Print( $"[autotest] rollassist {mode}: bowled {bowled} of {layout.Length} (crabs hurt {crabs.Count( c => Hp( c ) < 600f )})" );
			Clear( a );
			await Wait( 0.5f );
		}
		Jetpack.RollAssist = Jetpack.RollAssists.Magnet;
		Done();
	}

	/// <summary> A screenshot kept as an image (and saved with --shots). </summary>
	async Task<Image> Picture( string name )
	{
		await ToSignal( RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw );
		var image = GetViewport().GetTexture().GetImage();
		if ( shots is not null ) { image.SavePng( System.IO.Path.Combine( shots, name + ".png" ) ); GD.Print( $"[autotest] shot {name}" ); }
		return image;
	}
}
