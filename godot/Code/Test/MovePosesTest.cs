using Godot;

/// <summary>
/// --moveposes: the third person poses for the robots' mouse 4 moves. Coral-Bot's burrow sinks the body into the
/// sand and the eruption throws the arms up; Hook-Bot's grapple reaches along the line; Goo-Bot's splat jump lands in a
/// starfish; Eel-Bot's ride flies head first; Pinball-Bot's roll tucks into a low
/// ball that turns as it goes. With --shots (a window) a side view of each.
/// </summary>
public partial class AutoTest
{
	PlayerRig Rig => player.GetChildren().OfType<PlayerRig>().First();

	/// <summary> A side view of the robot (shots only), the HUD hidden. </summary>
	async Task SideShot( string name )
	{
		if ( shots is null ) return;
		var hidden = GetTree().Root.FindChildren( "*", "", true, false ).OfType<CanvasLayer>().Where( c => c.Visible ).ToList();
		foreach ( var cl in hidden ) cl.Visible = false;
		var body = player.GlobalPosition + Vector3.Up * 0.7f;
		var face = new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward;
		var from = body + face.Cross( Vector3.Up ) * 3.2f + face * 1.2f + Vector3.Up * 0.6f;
		var at = new Transform3D( Basis.LookingAt( (body - from).Normalized(), Vector3.Up ), from );
		player.CameraOverride = _ => at;
		await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
		await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
		await Shot( name );
		player.CameraOverride = null;
		foreach ( var cl in hidden ) cl.Visible = true;
	}

	async Task<Arena> PoseArena( RobotClass robot )
	{
		await BotSetup( robot );
		var (spot, ahead, side) = BotArena();
		var a = new Arena { Spot = spot, Ahead = ahead, Side = side };
		player.ThirdPerson = true;
		await Face( a, a.Spot + a.Ahead * 10f + Vector3.Up * 1.5f );
		await Wait( 0.4f );
		return a;
	}

	float Above( string bone ) => Rig.BoneAt( bone ).Y - player.GlobalPosition.Y;

	async Task MovePosesTest()
	{
		var jet = player.GetNode<Jetpack>( "Jetpack" );
		// A window renders slowly here: slow time down for the pictures so a short move's beat lands in a frame.
		if ( shots is not null ) Engine.TimeScale = 0.25;

		// ---- Coral-Bot: the burrow and the eruption ----
		var a = await PoseArena( RobotClass.CoralBot );
		var standing = Above( "head" );
		jet.TestBurrow();
		await Wait( 0.7f );
		var sunk = Above( "head" );
		var hidden = Rig.GunPutAway;
		await SideShot( "pose_burrow" );
		jet.TestBurrow();
		await Wait( 0.12f );
		var handsUp = MathF.Min( Above( "hand_L" ), Above( "hand_R" ) ) - Above( "head" );
		await SideShot( "pose_erupt" );
		GD.Print( $"[autotest] moveposes: head {standing:0.00} m standing, {sunk:0.00} m burrowed; hands {handsUp:0.00} m over the head erupting" );
		Check( standing > 1.2f && sunk < 0.6f && hidden, "the burrow did not sink the robot into the sand" );
		Check( handsUp > 0.1f, "the eruption did not throw the arms up" );
		await Wait( 1f );

		// ---- Hook-Bot: the grapple reaches along the line ----
		a = await PoseArena( RobotClass.HookBot );
		var mark = Crab( a, a.Spot + a.Ahead * 14f, 2000f );
		await Wait( 0.8f );
		await Face( a, mark.GlobalPosition + Vector3.Up * 0.4f );
		jet.TestGrapple();
		await Wait( 0.1f );
		var reach = (Rig.BoneAt( "hand_L" ) - Rig.BoneAt( "upper_L" )).Normalized().Dot( jet.SurgeDirection.Normalized() );
		var zipping = jet.Zipping;
		await SideShot( "pose_grapple" );
		GD.Print( $"[autotest] moveposes: grapple reach {reach:0.00} (zipping {zipping})" );
		Check( !zipping || reach > 0.6f, "the grapple's free hand does not reach along the line" );
		Clear( a );
		await Wait( 1f );

		// ---- Goo-Bot: the splat jump flies superman and lands in the starfish splat ----
		a = await PoseArena( RobotClass.GooBot );
		var splats = GooFx.Splats;
		jet.TestRefill();
		jet.TestSplat();
		// How far the body turns from one frame to the next (the old pose snapped half round at the top).
		var worst = 0f;
		var lastTurn = Rig.BoneAt( "head" ) - Rig.BoneAt( "hips" );
		var frame = 0;
		var worstAt = "";
		var began = Time.GetTicksMsec();
		var hitches = 0;
		var tick = Time.GetTicksUsec();
		for ( var i = 0; GooFx.Splats == splats && Time.GetTicksMsec() - began < 20000; i++ )
		{
			await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
			var turn = Rig.BoneAt( "head" ) - Rig.BoneAt( "hips" );
			// A frame that took over 50 ms (a lag spike, e.g. the spider egg looking for a hiding spot) moves the pose
			// that much further; that is lag, not the pose snapping.
			var now = Time.GetTicksUsec();
			var hitch = now - tick > 50000;
			tick = now;
			if ( hitch ) hitches++;
			if ( i >= 3 && !hitch && (shots is null || i % 8 > 2) && turn.LengthSquared() > 0.01f && lastTurn.LengthSquared() > 0.01f && MathX.Deg( turn.AngleTo( lastTurn ) ) > worst ) { worst = MathX.Deg( turn.AngleTo( lastTurn ) ); worstAt = $"frame {i}, slamming {jet.Slamming}, rise {jet.RiseFraction:0.00}, v {player.Velocity.Y:0.0}, ground {player.IsOnGround}"; }
			lastTurn = turn;
			if ( shots is not null && i % 8 == 0 && frame < 12 ) await SideShot( $"pose_splat_{frame++:00}" );
		}
		GD.Print( $"[autotest] moveposes: the splat jump turned the body at most {worst:0} degrees in a frame ({worstAt}; {hitches} frames over 50 ms left out)" );
		Check( worst < 25f, $"the splat jump's pose snapped ({worst:0} degrees in one frame)" );
		await Wait( 0.12f );
		var spread = Rig.BoneAt( "hand_L" ).DistanceTo( Rig.BoneAt( "hand_R" ) );
		await SideShot( "pose_splat_land" );
		GD.Print( $"[autotest] moveposes: splat landed {GooFx.Splats - splats}, hands {spread:0.00} m apart" );
		Check( GooFx.Splats > splats, "the splat jump never landed" );
		Check( spread > 1f, "the splat did not spread the arms like a starfish" );
		await Wait( 1f );

		// ---- Eel-Bot: Ride the Current flies superman along the bolt ----
		a = await PoseArena( RobotClass.EelBot );
		AimAt( player.GlobalPosition + new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward * 10f + Vector3.Up * 3f );
		var rides = EelFx.Rides;
		jet.TestRide();
		await Wait( 0.22f );
		var along = Rig.BodyUp.Dot( player.Velocity.Normalized() );
		await SideShot( "pose_ride" );
		GD.Print( $"[autotest] moveposes: ride head along the flight {along:0.00}" );
		Check( EelFx.Rides > rides && along > 0.6f, "Ride the Current does not fly head first" );
		await Wait( 1f );

		// ---- Pinball-Bot: a low ball that turns as it rolls ----
		a = await PoseArena( RobotClass.PinballBot );
		Stand( a );
		jet.TestRoll();
		var ups = new List<Vector3>();
		var lowest = 9f;
		for ( var i = 0; i < 16 && jet.Rolling; i++ )
		{
			player.GlobalPosition = Nav.Closest( player, a.Spot + a.Ahead * (0.25f * i) ) + Vector3.Up * 0.1f;
			await Wait( 0.05f );
			if ( i >= 6 ) { ups.Add( Rig.BodyUp ); lowest = MathF.Min( lowest, Above( "head" ) ); }
			if ( i == 10 ) await SideShot( "pose_roll" );
		}
		var turned = ups.Count > 1 ? ups.Min( u => u.Dot( ups[0] ) ) : 1f;
		var away = Rig.GunPutAway;
		if ( jet.Rolling ) jet.TestRoll();
		await Wait( 0.6f );
		var back = Above( "head" );
		GD.Print( $"[autotest] moveposes: roll head as low as {lowest:0.00} m, turned to {turned:0.00}; {back:0.00} m after" );
		Check( lowest < 1.1f && away, "the roll did not tuck the robot into a low ball" );
		Check( turned < 0.5f, "the ball did not turn as it rolled" );
		Check( back > 1.2f, "the robot did not stand back up after the roll" );
		player.ThirdPerson = false;
		Engine.TimeScale = 1;
		Done();
	}
}
