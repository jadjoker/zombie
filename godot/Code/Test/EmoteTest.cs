using Godot;

/// <summary> --emotes (shots need a window): each emote plays on the robot, seen from the front camera, with pictures. </summary>
public partial class AutoTest
{
	async Task EmoteTest()
	{
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		var (spot, yaw) = OpenLane( 8f );
		player.GlobalPosition = spot + Vector3.Up * 0.1f;
		player.EyeAngles = new Angles( 0f, yaw, 0f );
		await Wait( 1f );
		foreach ( var (id, name, seconds) in Emotes.All )
		{
			player.PlayEmote( id );
			await Wait( 0.2f );
			Check( player.Emote == id && player.SeenFromOutside, $"{name} didn't start" );
			if ( id == Emote.Griddy && shots is not null )
			{
				// A strip of frames through the glasses and the steps, slowed so each picture is where it says.
				Engine.TimeScale = 0.1;
				var at = 0.2f;
				for ( var i = 0; i < 16; i++ )
				{
					var next = i < 3 ? 0.4f + 0.35f * i : 1.6f + 0.15f * (i - 3);
					await Wait( next - at );
					at = next;
					for ( var f = 0; f < 2; f++ ) await ToSignal( RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw );
					await Shot( $"emote_griddy_{i:00}" );
				}
				Engine.TimeScale = 1;
				await Wait( seconds - at + 0.3f );
			}
			else
			{
				for ( var i = 0; i < 3; i++ )
				{
					await Wait( seconds / 4f );
					if ( shots is not null ) await Shot( $"emote_{id.ToString().ToLowerInvariant()}_{i}" );
				}
				await Wait( seconds / 4f + 0.3f );
			}
			Check( player.Emote == Emote.None, $"{name} never ended" );
		}
		// Moving ends one early.
		player.PlayEmote( Emote.Griddy );
		await Wait( 0.3f );
		Input.ActionPress( "forward" );
		await Wait( 0.2f );
		Input.ActionRelease( "forward" );
		Check( player.Emote == Emote.None, "walking didn't end the emote" );
		GD.Print( "[autotest] emotes played" );
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
