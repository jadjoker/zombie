using Godot;

/// <summary>
/// The crashed saucer on the shore (--saucer, issue #75): it is placed, every room and the top deck can be reached on
/// foot and stood on, and (with --shots) views of the hull, rooms and deck.
/// </summary>
public partial class AutoTest
{
	async Task SaucerTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		await WaitForNav();
		Check( AlienSaucer.Placed, "the crashed saucer was not placed" );
		if ( !AlienSaucer.Placed ) { GetTree().Quit(); return; }
		GD.Print( $"[autotest] saucer at {AlienSaucer.Centre}, yaw {AlienSaucer.Yaw:0}" );
		// Nothing of the level's own (rocks, kelp, cliffs, mines) stands inside the hull.
		var inside = GetTree().CurrentScene.FindChildren( "*", "StaticBody3D", true, false ).OfType<Node3D>()
			.Where( n => !AlienSaucer.Root.IsAncestorOf( n ) && n.GlobalPosition.Flat().DistanceTo( AlienSaucer.Centre.Flat() ) < AlienSaucer.WallIn
				&& MathF.Abs( n.GlobalPosition.Y - AlienSaucer.Centre.Y ) < 6f ).ToList();
		foreach ( var n in inside ) GD.Print( $"[autotest] saucer: {n.GetPath()} stands inside the hull" );
		Check( inside.Count == 0, $"{inside.Count} bodies of the level stand inside the saucer" );
		Check( AlienSaucer.Places.Count >= 7, $"the saucer has only {AlienSaucer.Places.Count} places" );

		// Start outside the breach and walk the rest from there.
		var from = Nav.Closest( player, AlienSaucer.Places[0].At );
		foreach ( var (name, want) in AlienSaucer.Places )
		{
			var got = Nav.Closest( player, want );
			var path = Nav.Path( player, from, got );
			var reached = got.DistanceTo( want ) < 1.5f && path.Length > 1 && path[^1].DistanceTo( got ) < 1f;
			player.GlobalPosition = want + Vector3.Up * 0.3f;
			player.Velocity = Vector3.Zero;
			await Wait( 1f );
			var stood = player.IsOnGround && player.GlobalPosition.DistanceTo( want ) < 1.6f;
			GD.Print( $"[autotest] saucer {name}: navmesh {(reached ? "reaches it" : $"stops {got.DistanceTo( want ):0.0} m off")}, player stands there {stood} (at {player.GlobalPosition.DistanceTo( want ):0.0} m)" );
			Check( stood, $"the player cannot stand at the saucer's {name}" );
			Check( reached || name == AlienSaucer.Places[0].Name, $"the saucer's {name} is not reachable on foot" );
		}

		if ( shots is not null )
		{
			foreach ( var n in GetTree().Root.FindChildren( "*", "", true, false ) )
				if ( n is CanvasLayer cl ) cl.Visible = false;
			var shotAt = Transform3D.Identity;
			player.CameraOverride = _ => shotAt;
			player.GlobalPosition = AlienSaucer.Centre + Vector3.Up * 40f;   // out of the shots
			foreach ( var (name, at, look) in AlienSaucer.Views )
			{
				shotAt = new Transform3D( Basis.LookingAt( (look - at).Normalized(), Vector3.Up ), at );
				await Wait( 0.35f );
				await Shot( name );
			}
			player.CameraOverride = null;
		}
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
