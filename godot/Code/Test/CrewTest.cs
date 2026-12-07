using Godot;

/// <summary>
/// The drowned crew (--crew, issue #77): in the ship stage most of what comes out is crew; every rank spawns and stands
/// on the dining saloon's floor; a body shot that would kill drops one into a heap that gets back up; a skull shot kills
/// outright; a shot heap dies; the moves (swipe, throw, slam, lunge, whistle, play) do what they say. Shots of each rank.
/// </summary>
public partial class AutoTest
{
	async Task CrewTest()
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
		Check( AreaTwo.ShipLevel && SeaTerrain.Area == SeaTerrain.Wreck, "not in the ship stage" );

		// The mix: most spawns in the ship stage are crew.
		var before = DrownedCrew.All.Count;
		for ( var i = 0; i < 30; i++ ) director.SpawnOneForTest();
		var crew = DrownedCrew.All.Count - before;
		GD.Print( $"[autotest] crew: {crew} of 30 spawns in the ship stage were crew ({string.Join( ", ", DrownedCrew.All.GroupBy( c => c.Kind ).Select( g => $"{g.Key} {g.Count()}" ) )})" );
		Check( crew >= 10, "too few of the ship stage's spawns are crew" );
		Check( DrownedCrew.All.All( c => ShipWreck.Inside( c.GlobalPosition ) ), "a crewman came out outside the ship" );
		director.ClearEnemies();
		await Wait( 0.5f );

		// One of each rank in the dining saloon, lined up facing the player.
		var dining = ShipWreck.World( ShipWreck.Rooms.First( r => r.Name == "dining" ).Local );
		var me = Nav.Closest( player, dining );
		player.GlobalPosition = me + Vector3.Up * 0.3f;
		player.Velocity = Vector3.Zero;
		await Wait( 0.5f );
		var ranks = Enum.GetValues<DrownedCrew.Rank>();
		var lineup = new List<DrownedCrew>();
		var side = ShipWreck.Turn * Vector3.Right;
		var ahead = ShipWreck.Turn * Vector3.Back;
		for ( var i = 0; i < ranks.Length; i++ )
		{
			DrownedCrew.NextRank = ranks[i];
			var at = Nav.Closest( player, me + side * ((i - 2.5f) * 1.6f) + ahead * 4.5f );
			if ( director.SpawnAt( WaveDirector.EnemyKind.Crew, at, me ) is DrownedCrew c ) lineup.Add( c );
		}
		await Wait( 1.8f );   // past the rise out of the silt
		Check( lineup.Count == ranks.Length, $"spawned {lineup.Count} of {ranks.Length} ranks" );
		foreach ( var c in lineup )
		{
			var floor = Trace.Ray( c, c.GlobalPosition + Vector3.Up * 0.5f, c.GlobalPosition + Vector3.Down * 1f, Layers.World );
			GD.Print( $"[autotest] crew {c.Kind}: health {c.Health.MaxHealth:0}, {c.Doing}, floor {(floor.Hit ? $"{floor.HitPosition.DistanceTo( c.GlobalPosition ):0.00} m" : "none")}" );
			Check( floor.Hit && floor.HitPosition.DistanceTo( c.GlobalPosition ) < 0.4f, $"the {c.Kind} is not standing on the floor" );
			Check( c.Doing == DrownedCrew.Act.Walk, $"the {c.Kind} did not get up out of the silt" );
		}
		if ( shots is not null )
		{
			foreach ( var n in GetTree().Root.FindChildren( "*", "", true, false ) ) if ( n is CanvasLayer cl ) cl.Visible = false;
			var mid = lineup.Aggregate( Vector3.Zero, ( s, c ) => s + c.GlobalPosition ) / lineup.Count;
			var camAt = mid - ahead * 3.6f + Vector3.Up * 1.5f;
			player.CameraOverride = _ => new Transform3D( Basis.LookingAt( (mid + Vector3.Up * 1f - camAt).Normalized(), Vector3.Up ), camAt );
			await Wait( 0.3f );
			await Shot( "crew_lineup" );
			foreach ( var c in lineup )
			{
				var focus = c.GlobalPosition + Vector3.Up * 1.1f * c.Size;
				var from = focus - ahead * 1.9f + side * 0.5f + Vector3.Up * 0.15f;
				player.CameraOverride = _ => new Transform3D( Basis.LookingAt( (focus - from).Normalized(), Vector3.Up ), from );
				await Wait( 0.15f );
				await Shot( $"crew_{c.Kind.ToString().ToLower()}" );
			}
			player.CameraOverride = null;
		}

		// A body shot that would kill: down into a heap, then back up.
		var deck = lineup[0];
		var hp = deck.Health.Current;
		deck.ReceiveShot( DrownedCrew.Chest, hp * 3f, Vector3.Forward, deck.GlobalPosition + Vector3.Up, player.GlobalPosition, survivor, false );
		await Wait( 0.2f );
		Check( !deck.IsDead && deck.Doing == DrownedCrew.Act.Collapsed, $"a killing body shot did not drop the deckhand into a heap ({deck.Doing}, dead {deck.IsDead})" );
		if ( shots is not null )
		{
			var focus = deck.GlobalPosition + Vector3.Up * 0.3f;
			var from = focus - ahead * 1.8f + Vector3.Up * 0.8f;
			player.CameraOverride = _ => new Transform3D( Basis.LookingAt( (focus - from).Normalized(), Vector3.Up ), from );
			await Wait( 0.6f );
			await Shot( "crew_heap" );
			player.CameraOverride = null;
		}
		DevFlags.FreezeEnemies = false;   // the heap's timer runs in its brain
		await Wait( DrownedCrew.ReformTime + 1.6f );
		GD.Print( $"[autotest] crew: heap got back up: {deck.Doing}, health {deck.Health.Current:0} of {deck.Health.MaxHealth:0}" );
		Check( !deck.IsDead && !deck.Down, "the heap did not get back up" );
		DevFlags.FreezeEnemies = true;
		// Second time: dead for good.
		deck.ReceiveShot( DrownedCrew.Chest, deck.Health.Current * 3f, Vector3.Forward, deck.GlobalPosition + Vector3.Up, player.GlobalPosition, survivor, false );
		await Wait( 0.2f );
		Check( !IsInstanceValid( deck ) || deck.IsDead, "a reformed crewman did not die to a second killing shot" );
		// A skull shot kills outright.
		var cook = lineup[1];
		cook.ReceiveShot( DrownedCrew.Skull, cook.Health.Current, Vector3.Forward, cook.GlobalPosition + Vector3.Up * 1.7f, player.GlobalPosition, survivor, false );
		await Wait( 0.2f );
		Check( !IsInstanceValid( cook ) || cook.IsDead, "a skull shot did not kill outright" );
		// A shot heap dies.
		var steward = lineup[2];
		steward.Force( DrownedCrew.Act.Collapsed );
		await Wait( 0.3f );
		steward.ReceiveShot( DrownedCrew.Hips, steward.Health.Current + 1f, Vector3.Forward, steward.GlobalPosition + Vector3.Up * 0.3f, player.GlobalPosition, survivor, false );
		await Wait( 0.2f );
		Check( !IsInstanceValid( steward ) || steward.IsDead, "shooting a heap did not finish it" );

		// The moves, with the brains on: each rank's own, at the player.
		survivor.Health.Invulnerable = false;
		survivor.Health.ResetTo( 100_000f );
		DevFlags.FreezeEnemies = false;
		var stoker = lineup[3];
		var officer = lineup[4];
		var band = lineup[5];
		DrownedCrew.ThrowHits = DrownedCrew.SlamHits = DrownedCrew.Rallied = DrownedCrew.Reforms = 0;
		// Throws from 8 m: a cook spawned fresh, the steward's plates.
		DrownedCrew.NextRank = DrownedCrew.Rank.Cook;
		var cook2 = director.SpawnAt( WaveDirector.EnemyKind.Crew, Nav.Closest( player, me + ahead * 8f ), me ) as DrownedCrew;
		DrownedCrew.NextRank = DrownedCrew.Rank.Steward;
		var stew2 = director.SpawnAt( WaveDirector.EnemyKind.Crew, Nav.Closest( player, me + ahead * 7f + side * 2f ), me ) as DrownedCrew;
		await Wait( 1.5f );
		// A table or a pillar can be in the way from where they rose: a few goes, as a fight would give them.
		for ( var go = 0; go < 3 && DrownedCrew.ThrowHits < 2; go++ )
		{
			cook2?.Force( DrownedCrew.Act.Throw );
			stew2?.Force( DrownedCrew.Act.Throw );
			await Wait( 2f );
		}
		GD.Print( $"[autotest] crew: throws hit {DrownedCrew.ThrowHits}" );
		Check( DrownedCrew.ThrowHits >= 2, "the cook's and the steward's throws did not hit" );
		// The stoker's slam, up close.
		stoker.GlobalPosition = Nav.Closest( player, player.GlobalPosition + ahead * 1.8f );
		stoker.Force( DrownedCrew.Act.Slam );
		await Wait( 1.8f );
		Check( DrownedCrew.SlamHits >= 1, "the stoker's slam did not hit" );
		// The officer's whistle rallies the crew near him.
		officer.Force( DrownedCrew.Act.Whistle );
		await Wait( 0.6f );
		GD.Print( $"[autotest] crew: whistle rallied {DrownedCrew.Rallied}" );
		Check( DrownedCrew.Rallied >= 1, "the officer's whistle rallied nobody" );
		// The bandleader's violin gets a heap up at once.
		if ( IsInstanceValid( stoker ) && !stoker.IsDead )
		{
			stoker.Force( DrownedCrew.Act.Collapsed );
			await Wait( 0.3f );
			band.GlobalPosition = Nav.Closest( player, stoker.GlobalPosition + side * 3f );
			band.Force( DrownedCrew.Act.Play );
			await Wait( 1.6f );
			GD.Print( $"[autotest] crew: after the violin the stoker is {stoker.Doing}" );
			Check( !stoker.Down, "the bandleader's violin did not get the heap up" );
		}
		if ( shots is not null )
		{
			officer.Force( DrownedCrew.Act.Lunge );
			var focus = officer.GlobalPosition + Vector3.Up * 1.1f;
			var from = focus - ahead * 2.2f + side * 1.4f;
			player.CameraOverride = _ => new Transform3D( Basis.LookingAt( (focus - from).Normalized(), Vector3.Up ), from );
			await Wait( 0.5f );
			await Shot( "crew_lunge" );
			player.CameraOverride = null;
		}
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
