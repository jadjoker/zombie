using Godot;

/// <summary>
/// The wreck's captain's keys and the hold (--shipkeys, issue #73): five keys laid in the ship's sections, each
/// reachable on foot from the arrival; the hold's doors shut (solid) until every key is found; after wave 20 without
/// them no way on comes; walking into each key takes it and lights a lamp; the last opens the doors; then the way on
/// zaps in inside the hold, leaning with the ship, and takes the player to the Abyss. With --shots: a key, the lamps, the open doors.
/// </summary>
public partial class AutoTest
{
	async Task ShipKeysTest()
	{
		DevFlags.FreezeEnemies = true;
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var director = WaveDirector.Current;
		director.SpawningPaused = true;
		director.SuitMalfunctionEvery = 0;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		var use = player.GetNode<PlayerUse>( "PlayerUse" );
		var level = GetTree().CurrentScene as Node3D;
		AreaTwo.Go( level, player );
		await Wait( 1.5f );
		await WaitForShipNav();   // the ship's navmesh still baking: no path to any key yet
		Check( AbyssKeys.OnShip && AbyssKeys.Count == ShipKeys.Count && AbyssKeys.Spots.Count == ShipKeys.Count, $"{AbyssKeys.Spots.Count} captain's keys laid, not {ShipKeys.Count}" );

		// Every key on foot from the arrival.
		var from = player.GlobalPosition;
		for ( var i = 0; i < AbyssKeys.Spots.Count; i++ )
		{
			var k = AbyssKeys.Spots[i];
			var got = Nav.Closest( player, k );
			var path = Nav.Path( player, from, got );
			var reached = got.DistanceTo( k ) < 1.5f && path.Length > 1 && path[^1].DistanceTo( got ) < 1f;
			GD.Print( $"[autotest] shipkeys: key {i + 1} in the {ShipKeys.Spots[i].Room}: navmesh {(reached ? "reaches it" : $"stops {got.DistanceTo( k ):0.0} m off")}" );
			Check( reached, $"the captain's key in the {ShipKeys.Spots[i].Room} is not reachable on foot" );
		}

		// The hold's doors are shut and solid.
		var engine = ShipWreck.World( new Vector3( ShipWreck.EngineEnd - 3f, ShipWreck.FloorHold + 1.5f, 0f ) );
		var inHold = ShipWreck.World( new Vector3( ShipWreck.EngineEnd + 3f, ShipWreck.FloorHold + 1.5f, 0f ) );
		var shut = Trace.Ray( player, engine, inHold, Layers.World ).Hit;
		Check( shut && !ShipKeys.Open, "the hold's doors are not shut at the start" );

		// Wave 20 cleared with no keys: no way on yet.
		director.JumpToWave( 20 );
		await Wait( 0.5f );
		director.SkipWave();
		await Wait( 4f );
		GD.Print( $"[autotest] shipkeys: after wave 20 with no keys, waiting {director.WaitingForTeleport}, teleporter {Teleporter.Current is not null}" );
		Check( director.WaitingForTeleport && Teleporter.Current is null, "the way on came without the captain's keys" );

		// Walk into each key.
		for ( var i = 0; i < AbyssKeys.Spots.Count; i++ )
		{
			player.GlobalPosition = AbyssKeys.Spots[i] + Vector3.Up * 0.3f;
			player.Velocity = Vector3.Zero;
			await Wait( 0.5f );
			if ( i == 0 && shots is not null ) await Shot( "shipkey_taken" );
		}
		GD.Print( $"[autotest] shipkeys: found {AbyssKeys.Found} of {AbyssKeys.Count}, doors open {ShipKeys.Open}" );
		Check( AbyssKeys.AllFound && ShipKeys.Open, "walking into every captain's key did not take them all and open the hold" );
		await Wait( 3.5f );
		var clear = !Trace.Ray( player, engine, inHold, Layers.World ).Hit;
		Check( clear, "the hold's doors still block the way after opening" );

		// The way on, in the hold.
		for ( var t = 0; t < 40 && Teleporter.Current is null; t++ ) await Wait( 0.1f );
		var tp = Teleporter.Current;
		var leans = tp is not null && tp.GlobalBasis.Y.AngleTo( Vector3.Up ) > 0.3f;
		GD.Print( $"[autotest] shipkeys: teleporter {(tp is null ? "none" : $"in the hold {ShipKeys.InHold( tp.GlobalPosition )}, leans {leans}")}" );
		Check( tp is not null && ShipKeys.InHold( tp.GlobalPosition ) && leans, "the way on did not come in the hold" );
		if ( shots is not null )
		{
			var shotAt = new Transform3D( Basis.LookingAt( (ShipKeys.HoldCentre - engine).Normalized(), Vector3.Up ), engine + Vector3.Up * 0.5f );
			player.CameraOverride = _ => shotAt;
			await Wait( 0.3f );
			await Shot( "shipkey_hold_open" );
			player.CameraOverride = null;
		}
		if ( tp is not null )
		{
			player.GlobalPosition = tp.GlobalPosition + tp.GlobalBasis.Y * 0.4f + tp.GlobalBasis.X * 0.5f;
			player.Velocity = Vector3.Zero;
			await Wait( 1.6f );
			GD.Print( $"[autotest] shipkeys: at the teleporter {use.AtTeleporter}" );
			Check( use.AtTeleporter, "standing on the hold's teleporter does not offer it" );
			use.PressUse();
			await Wait( 3f );
			Check( SeaTerrain.Area == SeaTerrain.Caves, "the hold's teleporter did not go to the Abyss" );
		}
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
