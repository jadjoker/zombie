using Godot;

/// <summary>
/// --netsoak: a rough co-op fight for bug hunting. One copy `--host --players N`, the others `--join 127.0.0.1
/// --class <robot>`, all with `--waves`. Every robot is driven by a crude bot (aims at the nearest enemy, fires both
/// buttons, its mouse 4 move, jumps, swaps weapons); the host brings each boss in at low health with its own brain on,
/// kills what is left, then everyone checks no puppet outlived its creature on the host.
/// </summary>
public partial class AutoTest
{
	bool soaking;
	int soakDeaths, soakRespawns;

	async Task NetSoakTest()
	{
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		var host = Net.IsHost;
		var want = host ? Math.Max( 1, ArgInt( "--players", 2 ) - 1 ) : 1;
		for ( var t = 0f; t < 60f && Net.Peers.Count( id => Net.RemoteOf( id ) is not null ) < want; t += 0.25f ) await Wait( 0.25f );
		var others = Net.Peers.Select( Net.RemoteOf ).Where( r => r is not null ).ToList();
		GD.Print( $"[autotest] netsoak: {(host ? "hosting" : "joined")} as {player.Robot.Name}, {others.Count} others" );
		Check( others.Count >= want, $"only {others.Count} of {want} other robots showed up" );
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = host || !OS.GetCmdlineUserArgs().Contains( "--mortal" );   // (the host lives: the dead come back by it)
		// --area caves|globe: the host takes everyone there first (the joiners follow its teleport).
		var area = Arg( "--area" ) switch { "caves" => SeaTerrain.Caves, "globe" => SeaTerrain.Globe, "wreck" => SeaTerrain.Wreck, _ => SeaTerrain.Area };
		if ( area != SeaTerrain.Area )
		{
			if ( host ) { await Wait( 3f ); WaveDirector.Current?.DevGoToArea( player, area ); }
			for ( var t = 0f; t < 60f && SeaTerrain.Area != area; t += 0.25f ) await Wait( 0.25f );
			Check( SeaTerrain.Area == area, $"never reached area {area}" );
			await Wait( 4f );
			await WaitForNav();
			GD.Print( $"[autotest] netsoak: in area {SeaTerrain.Area}" );
		}
		var (home, _) = OpenLane( 10f );
		player.GlobalPosition = home + Rng.InSphere( 3f ).Flat() + Vector3.Up * 0.1f;
		soaking = true;
		SoakBot( home );
		if ( host )
		{
			await Wait( area != SeaTerrain.Shore ? 15f : 6f );   // (the joiners build the area too, some slower)
			var scene = GetTree().CurrentScene;
			var bosses = new (string Name, Func<Vector3, Creature> Make)[]
			{
				("Lighthouse Hermit", at => LighthouseHermit.Spawn( scene, at, 2500f )),
				("King Raymond", at => KingRaymond.Spawn( scene, at + Vector3.Up, 2500f )),
				("Davey", at => DaveyJones.Spawn( scene, at + Vector3.Up * 1.5f, 3000f )),
				("Lantern Mother", at => LanternMother.Spawn( scene, at, 2500f )),
				("Leviathan", at => Leviathan.Spawn( scene, at + Vector3.Up * 2.4f, 3500f )),
				("Mermaid Queen", at => MermaidQueen.Spawn( scene, at + Vector3.Up * 6f, 3000f )),
				("Poseidon", at => Poseidon.Spawn( scene, at + Vector3.Up * 2f, 3000f )),
				("Kraken", at => Kraken.Spawn( scene, at, 3500f )),
				("MC-51", at => MC61.Spawn( scene, at + Vector3.Up * 3f, 2500f )),
				("Deep Diver", at => DeepDiver.Spawn( scene, at, 4000f )),
			};
			var only = Arg( "--only" );
			foreach ( var (name, make) in bosses )
			{
				if ( only is not null && !name.StartsWith( only, StringComparison.OrdinalIgnoreCase ) ) continue;
				var at = Nav.Closest( player, home + new Vector3( Rng.Float( -1f, 1f ), 0f, Rng.Float( -1f, 1f ) ).SafeNormal() * 14f );
				var boss = make( at );
				var t = 0f;
				for ( ; t < 40f && IsInstanceValid( boss ) && !boss.IsDead; t += 0.25f ) await Wait( 0.25f );
				var died = !IsInstanceValid( boss ) || boss.IsDead;
				GD.Print( $"[autotest] netsoak: {name} {(died ? $"killed in {t:0} s" : $"lived ({boss.Health.Current:0} hp left)")}, creatures {Creature.Everyone.Count}" );
				if ( !died ) boss.Health.Kill();
				await Wait( 3f );
				// Back by the start: a swallow or a whirlpool may have carried a robot off.
				for ( var w = 0f; w < 10f && DaveyLocker.Active; w += 0.25f ) await Wait( 0.25f );
				player.GlobalPosition = home + Rng.InSphere( 3f ).Flat() + Vector3.Up * 0.1f;
			}
			// The end: everything dies here; the joiners must lose every puppet.
			if ( WaveDirector.Current is { } d ) d.SpawningPaused = true;
			foreach ( var c in Creature.Everyone.ToList() ) if ( IsInstanceValid( c ) && !c.IsDead && c.NetId > 0 && c.Health is { } h ) h.Kill();
			GD.Print( "[autotest] netsoak: host killed everything" );
			await Wait( 8f );
			var alive = Creature.Everyone.Where( c => IsInstanceValid( c ) && !c.IsDead && c.NetId > 0 ).ToList();
			GD.Print( $"[autotest] netsoak: host still has {alive.Count} ({string.Join( ", ", alive.Select( c => $"{c.GetType().Name} {c.NetId}" ) )})" );
			await Wait( 4f );
			Check( !DaveyLocker.Active, "the host is still in Davey's locker at the end" );
		}
		else
		{
			// Until the host has killed everything and its last creature has gone here.
			var bossesSeen = new HashSet<string>();
			var deadBosses = new HashSet<string>();
			var quiet = 0f;
			for ( var t = 0f; t < 420f && Net.Connected; t += 0.25f )
			{
				await Wait( 0.25f );
				foreach ( var c in Creature.Everyone )
					if ( IsInstanceValid( c ) && c.Puppet && c.IsEnemy && c.Health is { } h && h.MaxHealth >= 2500f && bossesSeen.Add( c.GetType().Name ) )
					{
						var name = c.GetType().Name;
						if ( c.IsDead ) deadBosses.Add( name );
						c.Killed += _ => deadBosses.Add( name );   // (many free themselves the frame they die)
					}
				quiet = Creature.Everyone.Any( c => IsInstanceValid( c ) && c.Puppet && c.IsEnemy && !c.IsDead ) ? 0f : quiet + 0.25f;
				if ( bossesSeen.Count >= (Arg( "--only" ) is null ? 10 : 1) && quiet > 6f ) break;
			}
			var left = Creature.Everyone.Where( c => IsInstanceValid( c ) && c.Puppet && !c.IsDead && c.IsEnemy ).ToList();
			GD.Print( $"[autotest] netsoak: bosses seen {bossesSeen.Count} ({string.Join( ", ", bossesSeen )}), died here {deadBosses.Count}; puppets still alive {left.Count} ({string.Join( ", ", left.Select( c => $"{c.GetType().Name} {c.NetId}" ) )})" );
			Check( bossesSeen.Count >= (Arg( "--only" ) is null ? 10 : 1), "not every boss showed up on the joiner" );
			Check( !DaveyLocker.Active, "still in Davey's locker at the end" );
			Check( deadBosses.Count >= bossesSeen.Count, $"some bosses never died here: {string.Join( ", ", bossesSeen.Except( deadBosses ) )}" );
			Check( left.Count == 0, "puppets outlived their creatures on the host" );
			Check( DeepDiver.All.Count == 0, "a dead Deep Diver was left on the sand here (it never burst)" );
		}
		soaking = false;
		GD.Print( $"[autotest] netsoak: this robot died {soakDeaths} times, came back {soakRespawns}, at y {player.GlobalPosition.Y:0}" );
		await Wait( 1f );
		foreach ( var a in new[] { "attack1", "attack2", "surge", "jump", "forward" } ) Input.ActionRelease( a );
		Finish();
	}

	static int IndexIn( IReadOnlyList<PlayerWeapon> list, PlayerWeapon w )
	{
		for ( var i = 0; i < list.Count; i++ ) if ( list[i] == w ) return i;
		return 0;
	}

	static string Arg( string name )
	{
		var args = OS.GetCmdlineUserArgs();
		var i = Array.IndexOf( args, name );
		return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
	}

	static int ArgInt( string name, int fallback )
	{
		var args = OS.GetCmdlineUserArgs();
		var i = Array.IndexOf( args, name );
		return i >= 0 && i + 1 < args.Length && int.TryParse( args[i + 1], out var n ) ? n : fallback;
	}

	/// <summary> The crude bot: aims at the nearest enemy and presses everything now and then. </summary>
	async void SoakBot( Vector3 home )
	{
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var tick = 0;
		var wasDead = false;
		while ( soaking && IsInstanceValid( player ) )
		{
			await Wait( 0.1f );
			tick++;
			var deadNow = PlayerSurvivor.LocalDead;
			if ( deadNow && !wasDead ) soakDeaths++;
			if ( !deadNow && wasDead ) soakRespawns++;
			wasDead = deadNow;
			if ( deadNow ) continue;
			if ( player.Scripted ) { if ( tick % 2 == 0 ) { Input.ActionPress( "jump" ); } else Input.ActionRelease( "jump" ); continue; }
			if ( !DaveyLocker.Active && (player.GlobalPosition.Flat().DistanceTo( home.Flat() ) > 30f || player.GlobalPosition.Y < home.Y - 20f) ) player.GlobalPosition = home + Vector3.Up * 0.5f;
			var eye = player.Camera.GlobalPosition;
			Creature target = null;
			var best = 45f;
			foreach ( var c in Creature.Everyone )
			{
				if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
				var d = c.GlobalPosition.DistanceTo( eye );
				if ( d < best ) { best = d; target = c; }
			}
			if ( target is not null ) AimAt( SkillFx.NearestPart( target, eye ) );
			// Fire: a held press with gaps (charges, pulls and taps all happen).
			var phase = tick % 8;
			if ( phase == 0 ) Input.ActionPress( "attack1" );
			if ( phase == 5 ) Input.ActionRelease( "attack1" );
			if ( tick % 30 == 10 ) Input.ActionPress( "attack2" );
			if ( tick % 30 == 12 ) Input.ActionRelease( "attack2" );
			if ( tick % 70 == 35 ) Input.ActionPress( "surge" );
			if ( tick % 70 == 37 ) Input.ActionRelease( "surge" );
			if ( tick % 45 == 20 ) Input.ActionPress( "jump" );
			if ( tick % 45 == 22 ) Input.ActionRelease( "jump" );
			if ( tick % 25 == 0 ) Input.ActionPress( "forward" );
			if ( tick % 25 == 8 ) Input.ActionRelease( "forward" );
			if ( tick % 90 == 60 && inventory.Weapons.Count > 1 )
				inventory.Select( inventory.Weapons[(IndexIn( inventory.Weapons, inventory.Current ) + 1) % inventory.Weapons.Count], force: true );
		}
	}
}
