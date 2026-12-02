using Godot;

/// <summary> --looks --shots dir (a window): the same view of the basin and a few enemies under every whole-screen look (GlobalStylize), for comparing them. </summary>
public partial class AutoTest
{
	async Task LooksTest()
	{
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		await Wait( 1f );
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		DevFlags.FreezeEnemies = true;
		var (open, yaw) = OpenLane( 18f );
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		var side = ahead.Cross( Vector3.Up ).Normalized();
		var scene = GetTree().CurrentScene;
		MantisShrimp.Spawn( scene, Nav.Closest( player, open + ahead * 7f - side * 2.2f ), 900f );
		JunkCrab.Spawn( scene, Nav.Closest( player, open + ahead * 8f + side * 2.4f ), 900f );
		Angler.Spawn( scene, Nav.Closest( player, open + ahead * 13f + side * 0.5f ) + Vector3.Up * 1.2f, 900f );
		Bloober.Spawn( scene, Nav.Closest( player, open + ahead * 15f - side * 5f ) + Vector3.Up * 2.5f, 900f );
		await Wait( 1.5f );
		player.EyeAngles = new Angles( 6f, yaw, 0f );
		await Wait( 0.5f );
		var stylize = GlobalStylize.Current;
		Check( stylize is not null, "no whole-screen look on the camera" );
		var was = stylize?.Style ?? GlobalStylize.Look.Flat;
		foreach ( var look in Enum.GetValues<GlobalStylize.Look>() )
		{
			if ( stylize is null ) break;
			stylize.Style = look;
			await Wait( 0.4f );
			await Shot( $"look_{look}" );
		}
		if ( stylize is not null ) stylize.Style = was;
		// The community shaders (ShaderTrial), each on the plain render and on the game's look.
		if ( OS.GetCmdlineUserArgs().Contains( "--trial" ) )
			for ( var i = 0; i < ShaderTrial.All.Length; i++ )
			{
				var e = ShaderTrial.All[i];
				ShaderTrial.Use( GetTree(), i );
				foreach ( var look in new[] { GlobalStylize.Look.Off, was } )
				{
					if ( stylize is not null ) stylize.Style = look;
					await Wait( 0.6f );
					await Shot( $"trial_{i:00}_{look}" );
				}
				GD.Print( $"[autotest] trial {i}: {e.Name}, {ShaderTrial.Swapped} meshes swapped" );
			}
		ShaderTrial.Use( GetTree(), -1 );
		if ( stylize is not null ) stylize.Style = was;
		Finish();
	}
}
