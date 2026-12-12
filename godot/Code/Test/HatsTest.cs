using System.Linq;
using Godot;

/// <summary>
/// --hats (user's asks 12/11): every robot's Customize slots (RobotLooks) on the third person rig. By default it wears
/// nothing and keeps its head antenna (Captain-Bot its cap, uniform and ear antennas); its hat and costume go on and off on their own,
/// one hat at a time; each antenna option shows that many ear antennas, and a hat moves a Top antenna to both ears. With
/// --shots a close-up of each head bare and dressed, and the whole costume from the front and behind.
/// </summary>
public partial class AutoTest
{
	int Live( string name ) => player.FindChildren( name, "", true, false ).Count( h => !h.IsQueuedForDeletion() );

	async Task HatsTest()
	{
		foreach ( var robot in RobotClass.All )
		{
			await BotSetup( robot );
			var (spot, _, _) = BotArena();   // out on the open sand, in the light
			player.GlobalPosition = spot + Vector3.Up * 0.1f;
			player.ThirdPerson = true;
			await Wait( 0.5f );
			var id = robot.Id;
			var captain = robot == RobotClass.CaptainBot;
			// Captain-Bot's cap and uniform are its Hat and Costume slots too (12/12), both on by default.
			var hatNode = captain ? "Captain Cap" : $"Hat {id}";
			var worn = captain ? 1 : 0;
			// Its default: the base robot, nothing worn (Captain-Bot in its cap and uniform).
			RobotLooks.Choose( id, RobotLooks.Default( id ) );
			await Wait( 0.3f );
			Check( Live( "Hat *" ) == 0 && Live( hatNode ) == worn, $"{robot.Name} wears {Live( "Hat *" ) + Live( hatNode )} hats by default" );
			Check( Live( $"Outfit {id}" ) == worn, $"{robot.Name} wears {Live( $"Outfit {id}" )} costumes by default" );
			Check( Live( "Ear Antenna *" ) == (captain ? 2 : 0), $"{robot.Name} has {Live( "Ear Antenna *" )} ear antennas by default" );
			Check( RobotLooks.Slots( id ).Count() == 3, $"{robot.Name} has {RobotLooks.Slots( id ).Count()} Customize slots" );
			if ( shots is not null && !captain ) await HeadShot( $"classic_{id}" );
			// Each antenna option.
			foreach ( var (antenna, ears) in new[] { (RobotLooks.Antenna.Top, 0), (RobotLooks.Antenna.OneSide, 1), (RobotLooks.Antenna.BothSides, 2), (RobotLooks.Antenna.None, 0) } )
			{
				RobotLooks.Choose( id, RobotLooks.Default( id ) with { Antenna = antenna } );
				await Wait( 0.2f );
				var want = captain && antenna == RobotLooks.Antenna.Top ? 2 : ears;   // (no Top under the captain's cap)
				Check( Live( "Ear Antenna *" ) == want, $"{robot.Name} has {Live( "Ear Antenna *" )} ear antennas on {antenna}, not {want}" );
				if ( shots is not null && !captain && antenna == RobotLooks.Antenna.OneSide ) await HeadShot( $"onear_{id}" );
			}
			{
				// The hat alone: a Top antenna moves to both ears.
				RobotLooks.Choose( id, new RobotLooks.Look( true, false, RobotLooks.Antenna.Top ) );
				await Wait( 0.3f );
				Check( Live( hatNode ) == 1 && Live( "Hat *" ) == (captain ? 0 : 1), $"{robot.Name} wears {Live( hatNode )} hats with its hat on" );
				Check( Live( $"Outfit {id}" ) == 0, $"{robot.Name} wears its costume with only its hat on" );
				Check( Live( "Ear Antenna *" ) == 2, $"{robot.Name}'s antenna didn't move to its ears under the hat" );
				// The costume alone.
				RobotLooks.Choose( id, new RobotLooks.Look( false, true, RobotLooks.Antenna.Top ) );
				await Wait( 0.3f );
				Check( Live( "Hat *" ) == 0 && Live( hatNode ) == 0, $"{robot.Name} wears a hat with only its costume on" );
				Check( Live( $"Outfit {id}" ) == 1, $"{robot.Name} is not wearing its costume" );
				// Both on.
				RobotLooks.Choose( id, new RobotLooks.Look( true, true, RobotLooks.Antenna.BothSides ) );
				await Wait( 0.3f );
				Check( Live( hatNode ) == 1 && Live( $"Outfit {id}" ) == 1, $"{robot.Name} lost its hat or costume with both on" );
			}
			if ( shots is not null )
			{
				await HeadShot( $"hat_{id}" );
				var hidden = GetTree().Root.FindChildren( "*", "", true, false ).OfType<CanvasLayer>().Where( c => c.Visible ).ToList();
				foreach ( var cl in hidden ) cl.Visible = false;
				var face = new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward;
				// The whole costume, gun put away, from the front, the side and behind, close.
				PlayerRig.TestHideGun = true;
				var body = player.GlobalPosition + Vector3.Up * 1.15f;
				foreach ( var (tag, dir) in new[] { ("front", face + face.Cross( Vector3.Up ) * 0.3f), ("side", face.Cross( Vector3.Up ) + face * 0.25f), ("back", -face + face.Cross( Vector3.Up ) * 0.3f) } )
				{
					var eye = body + dir.Normalized() * 1.7f + Vector3.Up * 0.2f;
					var view = new Transform3D( Basis.LookingAt( (body - eye).Normalized(), Vector3.Up ), eye );
					player.CameraOverride = _ => view;
					await Wait( 0.3f );
					await Shot( $"outfit_{id}_{tag}" );
				}
				player.CameraOverride = null;
				PlayerRig.TestHideGun = false;
				foreach ( var cl in hidden ) cl.Visible = true;
			}
			// Back to its default: everything comes off again.
			RobotLooks.Choose( id, RobotLooks.Default( id ) );
			await Wait( 0.3f );
			Check( Live( "Hat *" ) == 0 && Live( hatNode ) == worn && Live( $"Outfit {id}" ) == worn, $"{robot.Name} is not back to its default look" );
			player.ThirdPerson = false;
			await Wait( 0.2f );
		}
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}

	/// <summary> A close-up of the player's head, the HUD hidden. </summary>
	async Task HeadShot( string name )
	{
		var hidden = GetTree().Root.FindChildren( "*", "", true, false ).OfType<CanvasLayer>().Where( c => c.Visible ).ToList();
		foreach ( var cl in hidden ) cl.Visible = false;
		var head = player.GlobalPosition + Vector3.Up * 1.75f;
		var face = new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward;
		var from = head + face * 1.3f + face.Cross( Vector3.Up ) * (OS.GetCmdlineUserArgs().Contains( "--front" ) ? 0f : 0.75f) + Vector3.Up * 0.25f;
		var at = new Transform3D( Basis.LookingAt( (head - from).Normalized(), Vector3.Up ), from );
		player.CameraOverride = _ => at;
		await Wait( 0.3f );
		await Shot( name );
		player.CameraOverride = null;
		foreach ( var cl in hidden ) cl.Visible = true;
	}
}
