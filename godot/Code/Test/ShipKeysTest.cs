using Godot;

/// <summary>
/// The wreck's captain's keys and the hold (--shipkeys, issue #73): six keys laid in the ship's sections, each
/// reachable on foot from the arrival (the navmesh reaches it, and the robot really walks there with its own movement,
/// `BotInput`); the HUD names the rooms left once three or fewer are; the hold's doors shut (solid) until every key is found; after wave 20 without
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

		// Really walk to each key from the arrival, with the robot's own movement (user's playtest 12/10: two keys not
		// found): a navmesh path alone can run where a robot can't go (too low, a gap, a ledge).
		var bot = new BotInput();
		var keyboard = player.In;
		player.In = bot;
		for ( var i = 0; i < AbyssKeys.Spots.Count; i++ )
		{
			var k = AbyssKeys.Spots[i];
			player.GlobalPosition = from + Vector3.Up * 0.3f;
			player.Velocity = Vector3.Zero;
			await Wait( 0.3f );
			var found = AbyssKeys.Found;
			var stuckAt = player.GlobalPosition;
			var stuckFor = 0f;
			Vector3[] route = null;
			var next = 0;
			var repath = 0f;
			for ( var t = 0f; t < 90f && AbyssKeys.Found == found; t += 0.05f )
			{
				// One route, kept (as a player keeps to the way they chose); planned again only when no headway for 4 s.
				// Planning every second flipped between two ways round at the stern stair's top and it never left it.
				if ( route is null || (repath -= 0.05f) <= 0f ) { route = Nav.Path( player, player.GlobalPosition, Nav.Closest( player, k ) ); next = 1; repath = 4f; }
				if ( route is null || route.Length < 2 ) { bot.Move = Vector2.Zero; await Wait( 0.05f ); continue; }
				while ( next < route.Length - 1 && (route[next] - player.GlobalPosition).Slide( Vector3.Up ).Length() < 0.9f ) next++;
				var aim = (next >= route.Length - 1 ? k : route[next]) - player.GlobalPosition;
				aim.Y = 0f;
				if ( aim.LengthSquared() > 0.0001f ) player.EyeAngles = new Angles( 0f, MathX.Deg( MathF.Atan2( -aim.X, -aim.Z ) ), 0f );
				// Slow into a corner, as a player does (at full speed it circled a hairpin's corner without touching it).
				bot.Move = new Vector2( 0f, Math.Clamp( aim.Length() / 2.5f, 0.35f, 1f ) );
				bot.Release();
				stuckFor = player.GlobalPosition.DistanceTo( stuckAt ) < 0.3f ? stuckFor + 0.05f : 0f;
				if ( stuckFor > 0.6f ) { bot.TapJump(); stuckFor = 0f; stuckAt = player.GlobalPosition; }
				if ( player.GlobalPosition.DistanceTo( stuckAt ) > 1f ) { stuckAt = player.GlobalPosition; repath = 4f; }
				await Wait( 0.05f );
			}
			bot.Move = Vector2.Zero;
			var walked = AbyssKeys.Found > found;
			if ( !walked && route is { Length: > 1 } )
			{
				var inv = ShipWreck.Frame.AffineInverse();
				GD.Print( $"[autotest] shipkeys:   heading for {inv * route[Math.Min( next, route.Length - 1 )]:0.00}, after it {string.Join( " ", route.Skip( next + 1 ).Take( 4 ).Select( r => (inv * r).ToString( "0.0" ) ) )}" );
				if ( shots is not null ) await Shot( $"shipkey_stuck_{i + 1}" );
			}
			GD.Print( $"[autotest] shipkeys: walked to key {i + 1} in the {ShipKeys.Spots[i].Room}: {(walked ? "took it" : $"stopped {player.GlobalPosition.DistanceTo( k ):0.0} m off at {ShipWreck.Frame.AffineInverse() * player.GlobalPosition:0.0}")}" );
			Check( walked, $"walking to the captain's key in the {ShipKeys.Spots[i].Room} never got there" );
			if ( i == 0 && AbyssKeys.Found == 1 ) Check( ShipKeys.LeftNote == "", $"the HUD names rooms with five keys out: \"{ShipKeys.LeftNote}\"" );
			if ( i == 3 && AbyssKeys.Found == 4 )
			{
				GD.Print( $"[autotest] shipkeys: HUD with two left:{ShipKeys.LeftNote}" );
				Check( ShipKeys.LeftNote.Contains( "the swimming pool" ) && ShipKeys.LeftNote.Contains( "the engine room" ) && !ShipKeys.LeftNote.Contains( "bridge" ), "the HUD does not name the two rooms whose keys are left" );
			}
		}
		player.In = keyboard;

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
