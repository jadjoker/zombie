using Godot;

/// <summary>
/// Fights in the ship (--shipfights, issue #74): the ammo station stands in the dining saloon, on its floor, reachable
/// on foot and refilling; walkers come out inside the ship's rooms (a share while everyone is out, most while someone
/// is in), never close to a player, and the ones that come out inside walk to a player in the ship.
/// </summary>
public partial class AutoTest
{
	async Task ShipFightsTest()
	{
		DevFlags.FreezeEnemies = true;
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var director = WaveDirector.Current;
		director.SpawningPaused = true;
		director.SuitMalfunctionEvery = 0;
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		var level = GetTree().CurrentScene as Node3D;
		AreaTwo.Go( level, player );
		await Wait( 1.5f );
		await WaitForShipNav();
		director.FloatRound = false;
		var arrival = player.GlobalPosition;

		// The ammo station.
		var station = ShipWreck.Root?.GetNodeOrNull<Node3D>( "Ship Ammo Station" );
		Check( station is not null, "no ammo station in the ship" );
		if ( station is null ) { GetTree().Quit(); return; }
		var at = station.GlobalPosition;
		var front = at + station.GlobalBasis.Z * 1.2f;
		var floor = Trace.Ray( player, front + station.GlobalBasis.Y * 0.3f, front - station.GlobalBasis.Y * 1.5f, Layers.World );
		var onFloor = Nav.Closest( player, at + station.GlobalBasis.Z * 1.2f );
		var path = Nav.Path( player, arrival, onFloor );
		var reach = path.Length > 1 && path[^1].DistanceTo( onFloor ) < 1f && onFloor.DistanceTo( at ) < 2.5f;
		GD.Print( $"[autotest] shipfights: ammo station inside {ShipWreck.Inside( at )}, floor in front {(floor.Hit ? $"{floor.HitPosition.DistanceTo( front ):0.00} m off its foot" : "none")}, on foot from the arrival {reach}" );
		Check( ShipWreck.Inside( at ) && floor.Hit && MathF.Abs( floor.HitPosition.DistanceTo( front ) ) < 0.4f, "the ammo station does not stand on a floor inside the ship" );
		Check( reach, "the ammo station is not reachable on foot from the arrival" );
		var buy = station.FindChildren( "BuyStation", "", true, false ).OfType<BuyStation>().First();
		survivor.AddPoints( 10_000 );
		var weapons = player.GetChildren().OfType<PlayerWeapon>().Where( w => !w.Vacuum ).ToList();
		Check( !buy.Press( survivor ), "the ship's ammo station sold ammo to a full player" );
		foreach ( var w in weapons ) w.SetNetAmmo( 0 );
		var bought = buy.Press( survivor );
		GD.Print( $"[autotest] shipfights: emptied and bought: {bought}, magazines {string.Join( ", ", weapons.Select( w => $"{w.Ammo}/{w.MagazineSize}" ) )}" );
		Check( bought && weapons.All( w => w.Ammo == w.MagazineSize ), "the ship's ammo station did not refill" );
		// The spawn spots: every one reachable on foot from the arrival, inside the ship.
		var spots = ShipWreck.SpawnSpots( player, 0f );
		var walkable = spots.Count( s => Nav.Path( player, s, arrival ) is { Length: > 1 } p && p[^1].DistanceTo( Nav.Closest( player, arrival ) ) < 1.5f );
		GD.Print( $"[autotest] shipfights: {spots.Count} spawn spots in the ship (hold shut), {spots.Count( ShipWreck.Inside )} inside, {walkable} walk out to the arrival" );
		Check( spots.Count >= 14 && spots.All( ShipWreck.Inside ) && walkable == spots.Count, "the ship's spawn spots are missing, outside or cut off" );

		// Everyone outside: a share come out in the ship.
		director.ShipSpawned = 0;
		var tries = 40;
		for ( var i = 0; i < tries; i++ ) director.Spawn( WaveDirector.EnemyKind.Crab );
		var outside = director.ShipSpawned;
		GD.Print( $"[autotest] shipfights: player outside: {outside} of {tries} crabs came out in the ship" );
		// Issue #77: with the ship as the whole stage every one comes out inside; otherwise only a share.
		if ( AreaTwo.ShipLevel ) Check( outside == tries, $"the ship is the stage but only {outside} of {tries} came out in it" );
		else Check( outside > 0 && outside < tries / 2, $"with everyone outside {outside} of {tries} came out in the ship" );
		foreach ( var c in Creature.Everyone.ToList() ) c.QueueFree();
		await Wait( 0.3f );

		// Someone inside (the dining saloon): most come out in the ship, none close, and they come for the player.
		var dining = ShipWreck.World( ShipWreck.Rooms.First( r => r.Name == "dining" ).Local );
		player.GlobalPosition = Nav.Closest( player, dining ) + Vector3.Up * 0.3f;
		player.Velocity = Vector3.Zero;
		await Wait( 0.5f );
		director.FloatRound = false;
		var before = Creature.Everyone.ToHashSet();
		director.ShipSpawned = 0;
		var kinds = new[] { WaveDirector.EnemyKind.Crab, WaveDirector.EnemyKind.Zombie, WaveDirector.EnemyKind.Spider, WaveDirector.EnemyKind.Shrimp };
		for ( var i = 0; i < 16; i++ ) director.Spawn( kinds[i % kinds.Length] );
		await Wait( 0.3f );
		var inShip = Creature.Everyone.Where( c => !before.Contains( c ) && IsInstanceValid( c ) && ShipWreck.Inside( c.GlobalPosition ) ).ToList();
		var me = player.GlobalPosition;
		var nearest = inShip.Count > 0 ? inShip.Min( c => c.GlobalPosition.DistanceTo( me ) ) : 0f;
		GD.Print( $"[autotest] shipfights: player inside: {director.ShipSpawned} of 16 came out in the ship, nearest {nearest:0.0} m" );
		Check( director.ShipSpawned >= 4 && nearest >= director.ShipSpawnAway - 1f, "with a player inside, walkers did not come out in the ship away from them" );
		float Walk( Vector3 from, Vector3 to )
		{
			var p = Nav.Path( player, Nav.Closest( player, from ), Nav.Closest( player, to ) );
			var d = 0f;
			for ( var i = 1; i < p.Length; i++ ) d += p[i].DistanceTo( p[i - 1] );
			return d;
		}
		string Room( Vector3 w ) => ShipWreck.Rooms.MinBy( r => ShipWreck.World( r.Local ).DistanceTo( w ) ).Name;
		var start = inShip.ToDictionary( c => c, c => Walk( c.GlobalPosition, me ) );
		var rooms = inShip.ToDictionary( c => c, c => Room( c.GlobalPosition ) );
		DevFlags.FreezeEnemies = false;
		for ( var t = 0; t < 150; t++ ) { director.FloatRound = false; await Wait( 0.1f ); }
		DevFlags.FreezeEnemies = true;
		me = player.GlobalPosition;
		var came = start.Count( kv => IsInstanceValid( kv.Key ) && Walk( kv.Key.GlobalPosition, me ) < kv.Value - 5f );
		foreach ( var kv in start.Where( kv => IsInstanceValid( kv.Key ) ) )
			GD.Print( $"[autotest] shipfights:   {kv.Key.GetType().Name} from the {rooms[kv.Key]}: {kv.Value:0.0} m to walk -> {Walk( kv.Key.GlobalPosition, me ):0.0} m, now by the {Room( kv.Key.GlobalPosition )}" );
		GD.Print( $"[autotest] shipfights: after 15 s, {came} of {start.Count} had at least 5 m less to walk" );
		Check( came * 2 >= start.Count, "walkers that came out in the ship did not come for the player" );

		// The chase (playtest 12/10: mobs stuck on walls, lost in the ship): a crowd let loose through the ship's rooms
		// while the player waits in the saloon; most must get to them, and few stand stuck far off.
		foreach ( var c in Creature.Everyone.ToList() ) c.QueueFree();
		await Wait( 0.3f );
		var chasers = new List<Creature>();
		var roomSpots = ShipWreck.SpawnSpots( player, 0f ).Where( s => s.DistanceTo( me ) > 14f ).OrderBy( _ => Rng.Float() ).Take( 18 ).ToList();
		for ( var i = 0; i < roomSpots.Count; i++ )
			if ( director.SpawnAt( kinds[i % kinds.Length], roomSpots[i], me ) is Creature c ) chasers.Add( c );
		var startWalk = chasers.ToDictionary( c => c, c => Walk( c.GlobalPosition, me ) );
		var lastAt = chasers.ToDictionary( c => c, c => c.GlobalPosition );
		var stuckTime = chasers.ToDictionary( c => c, _ => 0f );
		var reachedAt = new Dictionary<Creature, float>();
		DevFlags.FreezeEnemies = false;
		for ( var t = 0f; t < 75f && reachedAt.Count < chasers.Count; t += 0.5f )
		{
			director.FloatRound = false;
			player.GlobalPosition = player.GlobalPosition with { X = me.X, Z = me.Z };
			await Wait( 0.5f );
			foreach ( var c in chasers )
			{
				if ( !IsInstanceValid( c ) || reachedAt.ContainsKey( c ) ) continue;
				// Close enough to hit (a pistol shrimp shoots from its range, with a clear line).
				var close = c.GlobalPosition.DistanceTo( me ) < 4f
					|| c is PistolShrimp && c.GlobalPosition.DistanceTo( me ) < 25f && !Trace.Ray( c, c.GlobalPosition + Vector3.Up, me + Vector3.Up, Layers.World ).Hit;
				if ( close ) { reachedAt[c] = t; continue; }
				stuckTime[c] = c.GlobalPosition.DistanceTo( lastAt[c] ) < 0.25f ? stuckTime[c] + 0.5f : 0f;
				lastAt[c] = c.GlobalPosition;
			}
		}
		DevFlags.FreezeEnemies = true;
		var live = chasers.Where( c => IsInstanceValid( c ) || reachedAt.ContainsKey( c ) ).ToList();
		var stuck = live.Count( c => !reachedAt.ContainsKey( c ) && IsInstanceValid( c ) && stuckTime[c] >= 3f );
		foreach ( var c in live.Where( c => !reachedAt.ContainsKey( c ) && IsInstanceValid( c ) && stuckTime[c] >= 3f ) )
		{
			var inv = ShipWreck.Frame.AffineInverse();
			var r = Nav.Path( c, c.GlobalPosition, me );
			GD.Print( $"[autotest] shipfights:   stuck {c.GetType().Name} at {inv * c.GlobalPosition:0.0}, nav at {inv * Nav.Closest( c, c.GlobalPosition ):0.0}, route {string.Join( " ", r.Take( 8 ).Select( q => (inv * q).ToString( "0.0" ) ) )}" );
		}
		foreach ( var c in live.Where( c => !reachedAt.ContainsKey( c ) && IsInstanceValid( c ) ) )
			GD.Print( $"[autotest] shipfights:   not there: {c.GetType().Name} {startWalk[c]:0} m to walk -> {Walk( c.GlobalPosition, me ):0} m, still {stuckTime[c]:0.0} s, at ship {ShipWreck.Frame.AffineInverse() * c.GlobalPosition:0.0}" );
		var times = reachedAt.Values.OrderBy( v => v ).ToList();
		GD.Print( $"[autotest] shipfights: chase: {reachedAt.Count} of {live.Count} got to the player in 75 s (median {(times.Count > 0 ? times[times.Count / 2] : 0f):0.0} s), {stuck} stuck" );
		Check( reachedAt.Count * 4 >= live.Count * 3, $"only {reachedAt.Count} of {live.Count} walkers found the player in the ship" );
		Check( stuck <= live.Count / 10, $"{stuck} walkers stood stuck in the ship" );
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
