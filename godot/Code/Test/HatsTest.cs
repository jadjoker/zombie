using System.Linq;
using Godot;

/// <summary>
/// --hats (user's ask 12/11): every robot wears its own hat on the third person rig (Captain-Bot its cap), one hat at a
/// time as the robot changes; with --shots a close-up of each head.
/// </summary>
public partial class AutoTest
{
	async Task HatsTest()
	{
		foreach ( var robot in RobotClass.All )
		{
			await BotSetup( robot );
			var (spot, _, _) = BotArena();   // out on the open sand, in the light
			player.GlobalPosition = spot + Vector3.Up * 0.1f;
			player.ThirdPerson = true;
			await Wait( 0.5f );
			var name = robot == RobotClass.CaptainBot ? "Captain Cap" : $"Hat {robot.Id}";
			Check( player.FindChild( name, true, false ) is not null, $"{robot.Name} is not wearing its hat" );
			var hats = player.FindChildren( "Hat *", "", true, false ).Where( h => !h.IsQueuedForDeletion() ).Count();
			Check( hats == (robot == RobotClass.CaptainBot ? 0 : 1), $"{robot.Name} wears {hats} hats" );
			Check( player.FindChild( "Ear Antenna L", true, false ) is not null && player.FindChild( "Ear Antenna R", true, false ) is not null, $"{robot.Name} has no ear antennas" );
			var dressed = robot == RobotClass.RamBot || robot == RobotClass.HookBot || robot == RobotClass.TridentBot;
			if ( dressed ) Check( player.FindChild( $"Outfit {robot.Id}", true, false ) is not null, $"{robot.Name} is not wearing its outfit" );
			if ( shots is not null )
			{
				var hidden = GetTree().Root.FindChildren( "*", "", true, false ).OfType<CanvasLayer>().Where( c => c.Visible ).ToList();
				foreach ( var cl in hidden ) cl.Visible = false;
				var head = player.GlobalPosition + Vector3.Up * 1.75f;
				var face = new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward;
				var from = head + face * 1.3f + face.Cross( Vector3.Up ) * (OS.GetCmdlineUserArgs().Contains( "--front" ) ? 0f : 0.75f) + Vector3.Up * 0.25f;
				var at = new Transform3D( Basis.LookingAt( (head - from).Normalized(), Vector3.Up ), from );
				player.CameraOverride = _ => at;
				await Wait( 0.3f );
				await Shot( $"hat_{robot.Id}" );
				if ( dressed )
				{
					// The whole outfit, from the front and from behind.
					var body = player.GlobalPosition + Vector3.Up * 1.05f;
					foreach ( var (tag, dir) in new[] { ("front", face + face.Cross( Vector3.Up ) * 0.45f), ("back", -face + face.Cross( Vector3.Up ) * 0.45f) } )
					{
						var eye = body + dir.Normalized() * 2.6f + Vector3.Up * 0.35f;
						var view = new Transform3D( Basis.LookingAt( (body - eye).Normalized(), Vector3.Up ), eye );
						player.CameraOverride = _ => view;
						await Wait( 0.3f );
						await Shot( $"outfit_{robot.Id}_{tag}" );
					}
				}
				player.CameraOverride = null;
				foreach ( var cl in hidden ) cl.Visible = true;
			}
			player.ThirdPerson = false;
			await Wait( 0.2f );
		}
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
