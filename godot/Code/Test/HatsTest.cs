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
			if ( shots is not null )
			{
				var hidden = GetTree().Root.FindChildren( "*", "", true, false ).OfType<CanvasLayer>().Where( c => c.Visible ).ToList();
				foreach ( var cl in hidden ) cl.Visible = false;
				var head = player.GlobalPosition + Vector3.Up * 1.75f;
				var face = new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward;
				var from = head + face * 1.3f + face.Cross( Vector3.Up ) * 0.75f + Vector3.Up * 0.25f;
				var at = new Transform3D( Basis.LookingAt( (head - from).Normalized(), Vector3.Up ), from );
				player.CameraOverride = _ => at;
				await Wait( 0.3f );
				await Shot( $"hat_{robot.Id}" );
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
