using Godot;

/// <summary>
/// --robotshots --shots dir (a window): the player robot on open sand from the front, three-quarter, side and back in a
/// few robots' paint, close-ups of the shoulder, hip and knee, an emote, and the first person arms with a few guns.
/// Made for before and after pictures of the robot model.
/// </summary>
public partial class AutoTest
{
	async Task RobotShotsTest()
	{
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		var (spot, lane) = OpenLane( 8f );
		player.GlobalPosition = spot + Vector3.Up * 0.1f;
		player.EyeAngles = new Angles( 0f, lane, 0f );
		await Wait( 1.5f );
		var survivor = player.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" );
		if ( survivor is not null ) survivor.Health.Invulnerable = true;
		DevFlags.FreezeEnemies = true;
		if ( WaveDirector.Current is { } waves ) waves.SpawningPaused = true;
		foreach ( var c in Creature.Everyone.ToList() ) c.QueueFree();
		var huds = GetTree().Root.FindChildren( "*", "CanvasLayer", true, false ).OfType<CanvasLayer>().Where( c => c.Visible ).ToList();
		foreach ( var h in huds ) h.Visible = false;
		// A soft key light by the camera, so the model reads under the murky water.
		var key = new OmniLight3D { Name = "Shot Key", LightEnergy = 1.6f, OmniRange = 9f, ShadowEnabled = false };
		player.GetTree().CurrentScene.AddChild( key );
		var was = GameSettings.RobotClass;
		var yaw = player.EyeAngles.Yaw;
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		var feet = player.GlobalPosition;

		Transform3D Orbit( float degrees, float distance, float height, float lookHeight )
		{
			var dir = ahead.Rotated( Vector3.Up, Mathf.DegToRad( degrees ) );
			var eye = feet + dir * distance + Vector3.Up * height;
			return Transform3D.Identity.Translated( eye ).LookingAt( feet + Vector3.Up * lookHeight, Vector3.Up );
		}

		async Task Frame( string name )
		{
			foreach ( var c in Creature.Everyone.ToList() ) c.QueueFree();
			for ( var f = 0; f < 3; f++ ) await ToSignal( RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw );
			await Shot( name );
		}

		player.ThirdPerson = true;
		foreach ( var robot in new[] { RobotClass.RamBot, RobotClass.VacBot, RobotClass.HookBot, RobotClass.PinballBot } )
		{
			RobotClass.Pick( robot, player );
			await Wait( 0.8f );
			foreach ( var (view, degrees) in new[] { ("front", 0f), ("threequarter", 35f), ("side", 90f), ("back", 180f) } )
			{
				if ( robot != RobotClass.RamBot && view is "side" or "back" ) continue;
				var at = Orbit( degrees, 3.4f, 1.15f, 0.95f );
				player.CameraOverride = _ => at;
				key.GlobalPosition = at.Origin + Vector3.Up * 1.2f;
				await Frame( $"robot_{robot.Id}_{view}" );
			}
		}
		RobotClass.Pick( RobotClass.RamBot, player );
		await Wait( 0.5f );
		foreach ( var (name, degrees, height, look) in new[] { ("close_shoulder", 40f, 1.55f, 1.4f), ("close_hip", 30f, 0.95f, 0.85f), ("close_back", 150f, 1.5f, 1.35f) } )
		{
			var at = Orbit( degrees, 1.5f, height, look );
			player.CameraOverride = _ => at;
			key.GlobalPosition = at.Origin + Vector3.Up * 0.8f;
			await Frame( $"robot_{name}" );
		}
		// Joints bent: an emote seen from the three-quarter view.
		var pose = Orbit( 30f, 3.4f, 1.15f, 0.95f );
		player.CameraOverride = _ => pose;
		key.GlobalPosition = pose.Origin + Vector3.Up * 1.2f;
		player.PlayEmote( Emote.Wave );
		await Wait( 0.9f );
		await Frame( "robot_pose_wave" );
		await Wait( 2f );
		player.PlayEmote( Emote.Griddy );
		await Wait( 1.9f );
		await Frame( "robot_pose_griddy" );
		await Wait( 3.5f );
		player.CameraOverride = null;
		player.ThirdPerson = false;
		key.QueueFree();
		foreach ( var h in huds ) h.Visible = true;
		await Wait( 0.5f );

		// First person: each gun of a few robots, at rest after the draw.
		player.EyeAngles = new Angles( 4f, yaw, 0f );
		foreach ( var robot in new[] { RobotClass.RamBot, RobotClass.HookBot } )
		{
			RobotClass.Pick( robot, player );
			await Wait( 0.5f );
			var inventory = player.GetNodeOrNull<WeaponInventory>( "WeaponInventory" );
			foreach ( var weapon in inventory?.Weapons.ToList() ?? new() )
			{
				inventory.Select( weapon, true );
				await Wait( 1.4f );
				await Frame( $"pov_{robot.Id}_{weapon.Name.ToString().ToLowerInvariant().Replace( ' ', '_' )}" );
			}
		}
		RobotClass.Pick( RobotClass.Find( was ), player );
		GD.Print( "[autotest] robot shots done" );
		Finish();
	}
}
