using Godot;

/// <summary>
/// Leaking alien barrels (--barrels, issue #59): none on the first stage; on the wreck site, in the Abyss and in Atlantis
/// glowing drums in goo puddles on open sand, off the spawn points, stations, arrival, keys and sea mines. A mob in a
/// puddle mutates (glows, grows, takes less, moves faster); a bossy one never does. Shooting a barrel bursts it: the
/// enemies near are hurt and a bigger fresh puddle is left. With --shots (a window): a barrel close up, a mutant beside a
/// plain one, the burst and the fresh goo.
/// </summary>
public partial class AutoTest
{
	async Task AlienBarrelTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var d = WaveDirector.Current;
		d.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		Check( AlienBarrel.All.Count == 0 && GooPuddle.All.Count == 0, "alien barrels on the first stage" );

		var level = GetTree().CurrentScene as Node3D;
		AreaTwo.Go( level, player );
		await Wait( 1f );
		Check( SeaTerrain.Area == SeaTerrain.Wreck, "did not get to the wreck site" );
		await WaitForNav();
		CheckLaid( level, "wreck site" );
		var nearJunk = JunkPile.All.Count == 0 ? 99f : AlienBarrel.All.Min( b => JunkPile.All.Min( j => j.GlobalPosition.Flat().DistanceTo( b.Floor.Flat() ) ) );
		Check( JunkPile.All.Count > 0 && nearJunk >= 8f, $"an alien barrel {nearJunk:0.0} m from a junk pile ({JunkPile.All.Count} piles)" );

		// A mob swims into a puddle: it mutates.
		var barrel = AlienBarrel.All.OrderBy( b => b.Floor.Flat().Length() ).First();
		var puddle = barrel.Puddle;
		var spot = barrel.Floor + new Vector3( 1.2f, 1.2f, 0f );
		var plainAt = barrel.Floor + new Vector3( -9f, 1.2f, 0f );
		var before = Mutation.Count;
		DevFlags.FreezeEnemies = true;
		var mutant = Bloober.Spawn( level, spot, 400f );
		var plain = Bloober.Spawn( level, plainAt, 400f );
		await Wait( 0.6f );
		Check( mutant.Mutated && Mutation.Count > before, "a mob swimming in the goo did not mutate" );
		Check( !plain.Mutated, "a mob away from the goo mutated" );
		await Wait( Mutation.GrowTime + 0.2f );
		var mutation = mutant.GetNodeOrNull<Mutation>( "Mutation" );
		var grew = mutation?.Size ?? 1f;
		var glows = mutation?.Glowing ?? 0;
		GD.Print( $"[autotest] barrels: mutant {grew:0.00}x the size, {glows} glowing meshes" );
		Check( MathF.Abs( grew - Mutation.Grow ) < 0.05f, $"the mutant grew {grew:0.00}x, not {Mutation.Grow}x" );
		Check( glows > 0, "the mutant does not glow" );

		// Tougher: the same blast takes less off it.
		var m0 = mutant.Health.Current;
		var p0 = plain.Health.Current;
		PlayerPerks.Hurt( mutant, 50f, mutant.GlobalPosition, player.GlobalPosition, null );
		PlayerPerks.Hurt( plain, 50f, plain.GlobalPosition, player.GlobalPosition, null );
		var tookM = m0 - mutant.Health.Current;
		var tookP = p0 - plain.Health.Current;
		GD.Print( $"[autotest] barrels: a 50 blast took {tookM:0} off the mutant, {tookP:0} off the plain one" );
		Check( tookP > 0f && MathF.Abs( tookM / tookP - Mutation.Armour ) < 0.02f, "a mutant is not tougher" );

		// Faster: both chase the player from the same distance; the mutant covers more ground.
		var gap = 14f;
		var at = player.GlobalPosition;
		mutant.GlobalPosition = at + new Vector3( gap, 2f, 0f );
		plain.GlobalPosition = at + new Vector3( -gap, 2f, 0f );
		await Wait( 0.1f );
		DevFlags.FreezeEnemies = false;
		var mStart = mutant.GlobalPosition;
		var pStart = plain.GlobalPosition;
		await Wait( 1.2f );
		var mMoved = mutant.GlobalPosition.DistanceTo( mStart );
		var pMoved = plain.GlobalPosition.DistanceTo( pStart );
		GD.Print( $"[autotest] barrels: in 1.2 s the mutant swam {mMoved:0.0} m, the plain one {pMoved:0.0} m" );
		Check( pMoved > 0.5f && mMoved > pMoved * 1.15f, "a mutant is not faster" );
		DevFlags.FreezeEnemies = true;

		// No boss mutates.
		Check( !Mutation.Can( null ) && Creature.Everyone.Where( HookFx.IsBoss ).All( c => !Mutation.Can( c ) ), "a boss can mutate" );

		if ( shots is not null )
		{
			mutant.GlobalPosition = barrel.Floor + new Vector3( 2.2f, 1.4f, 1.2f );
			plain.GlobalPosition = barrel.Floor + new Vector3( 2.2f, 1.4f, -1.8f );
			await Wait( 0.2f );
			var toward = (Vector3.Zero - barrel.Floor).Flat().SafeNormal();
			var eye = barrel.Floor + toward * 5.5f + Vector3.Up * 2.2f;
			await BarrelShot( "barrels_close", barrel.Floor + toward * 2.6f + new Vector3( -toward.Z, 0f, toward.X ) * 0.8f + Vector3.Up * 1.1f, barrel.Floor + Vector3.Up * 0.3f );
			await BarrelShot( "barrels_mutant", eye + new Vector3( -toward.Z, 0f, toward.X ) * 3f, (mutant.GlobalPosition + plain.GlobalPosition) * 0.5f );
		}
		mutant.Health.OnDamage( new DamageInfo { Damage = 5000f } );
		plain.Health.OnDamage( new DamageInfo { Damage = 5000f } );
		await Wait( 0.3f );

		// Shoot a barrel: it bursts, hurts the enemies round it, and leaves a fresh, bigger puddle.
		var victims = new List<Bloober>();
		for ( var k = 0; k < 3; k++ )
		{
			var a = k / 3f * MathF.Tau;
			victims.Add( Bloober.Spawn( level, barrel.Floor + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * 4.2f + Vector3.Up * 3.6f, 400f ) );
		}
		await Wait( 0.3f );
		Check( victims.All( v => !v.Mutated ), "a mob over the goo but well above it mutated" );
		var health0 = victims.Select( v => v.Health.Current ).ToList();
		var bursts = AlienBarrel.Bursts;
		var shell = barrel.FindChildren( "*", "", true, false ).OfType<AlienBarrelShell>().First();
		var floor = barrel.Floor;
		// A real shot: a ray from the eye hits its shell.
		var eye2 = floor + new Vector3( 0f, 2f, 0f ) + (Vector3.Zero - floor).Flat().SafeNormal() * 4f;
		var ray = Trace.Ray( player, eye2, barrel.Centre + (barrel.Centre - eye2).SafeNormal() * 2f, Layers.World | Layers.Creature );
		Check( ray.Node is AlienBarrelShell, $"a shot at an alien barrel does not hit its shell (hit {ray.Node?.Name})" );
		shell.ReceiveShot( 20f, shell, Vector3.Down, barrel.Centre, eye2, player, true );
		Check( AlienBarrel.Bursts == bursts && !barrel.Burst, "an alien barrel burst from one light hit" );
		shell.ReceiveShot( 100f, shell, Vector3.Down, barrel.Centre, eye2, player, true );
		if ( shots is not null ) { await Wait( 0.12f ); await BarrelShot( "barrels_burst", floor + (Vector3.Zero - floor).Flat().SafeNormal() * 9f + Vector3.Up * 3.5f, floor + Vector3.Up * 0.8f ); }
		await Wait( 1f );
		var hurt = victims.Select( ( v, i ) => !IsInstanceValid( v ) || v.IsDead ? health0[i] : health0[i] - v.Health.Current ).ToList();
		var fresh = GooPuddle.All.FirstOrDefault( p => p.Fresh && p.GlobalPosition.Flat().DistanceTo( floor.Flat() ) < 0.1f );
		GD.Print( $"[autotest] barrels: burst {AlienBarrel.Bursts - bursts}, enemies hurt {string.Join( ", ", hurt.Select( h => h.ToString( "0" ) ) )}, fresh puddle {fresh?.Radius:0.0} m" );
		Check( AlienBarrel.Bursts == bursts + 1 && !IsInstanceValid( barrel ), "a shot alien barrel did not burst" );
		Check( hurt.All( h => h >= AlienBarrel.BurstDamage * 0.95f ), "the burst did not hurt the enemies round the barrel" );
		Check( fresh is not null && fresh.Radius > GooPuddle.LeakRadius, "no fresh, bigger puddle where the barrel burst" );
		Check( !IsInstanceValid( puddle ) || puddle.IsQueuedForDeletion(), "the burst barrel's old puddle is still there" );
		foreach ( var v in victims ) if ( IsInstanceValid( v ) && !v.IsDead ) v.Health.OnDamage( new DamageInfo { Damage = 5000f } );

		// The fresh puddle mutates whatever passes next.
		var next = Bloober.Spawn( level, floor + new Vector3( 2.5f, 1f, 0f ), 400f );
		await Wait( 1.2f );
		Check( next.Mutated, "a mob in the fresh puddle did not mutate" );
		if ( shots is not null ) await BarrelShot( "barrels_fresh", floor + (Vector3.Zero - floor).Flat().SafeNormal() * 8f + Vector3.Up * 4f, floor + Vector3.Up * 0.5f );
		next.Health.OnDamage( new DamageInfo { Damage = 5000f } );
		DevFlags.FreezeEnemies = false;

		// The Abyss and Atlantis lay their own.
		AbyssArea.Go( level, player );
		await Wait( 1.5f );
		Check( SeaTerrain.Area == SeaTerrain.Caves, "did not get to the Abyss" );
		CheckLaid( level, "Abyss" );
		var nearKey = AlienBarrel.All.Select( b => AbyssKeys.Spots.Select( k => k.Flat().DistanceTo( b.Floor.Flat() ) ).DefaultIfEmpty( 99f ).Min() ).DefaultIfEmpty( 99f ).Min();
		Check( nearKey >= 8f, $"an alien barrel {nearKey:0.0} m from a key" );
		if ( shots is not null && AlienBarrel.All.FirstOrDefault() is { } cave )
		{
			var off = (Vector3.Zero - cave.Floor).Flat().SafeNormal();
			await BarrelShot( "barrels_abyss", cave.Floor + off * 4.5f + Vector3.Up * 2f, cave.Floor + Vector3.Up * 0.4f );
		}
		AtlantisArea.Go( level, player );
		await Wait( 1.5f );
		CheckLaid( level, "Atlantis" );
		Check( AlienBarrel.All.All( b => MathF.Abs( b.Floor.Y - Atlantis.CanalFloorY ) < 0.35f ), "an alien barrel in Atlantis is not down in a canal" );

		GD.Print( "[autotest] done" );
		GetTree().Quit();

		void CheckLaid( Node3D lvl, string where )
		{
			var all = AlienBarrel.All.ToList();
			var spawns = lvl.GetTree().GetNodesInGroup( "spawn_point" ).OfType<Node3D>().Select( n => n.GlobalPosition ).ToList();
			var stations = lvl.GetTree().GetNodesInGroup( "buy_station" ).OfType<Node3D>().Select( n => n.GlobalPosition ).ToList();
			float Nearest( IEnumerable<Vector3> list ) => all.Select( b => list.Select( o => o.Flat().DistanceTo( b.Floor.Flat() ) ).DefaultIfEmpty( 99f ).Min() ).DefaultIfEmpty( 99f ).Min();
			var toSpawn = Nearest( spawns );
			var toStation = Nearest( stations );
			var toMine = Nearest( SeaMine.All.Where( m => !m.Gone ).Select( m => m.GlobalPosition ) );
			var minApart = all.Count < 2 ? 99f : all.Min( b => all.Where( o => o != b ).Min( o => o.Floor.Flat().DistanceTo( b.Floor.Flat() ) ) );
			var onSand = all.All( b => MathF.Abs( b.Floor.Y - AlienBarrel.SandAt( b.Floor ) ) < 0.35f );
			var inPuddles = all.All( b => b.Puddle is not null && IsInstanceValid( b.Puddle ) );
			GD.Print( $"[autotest] barrels: {where}: {all.Count} barrels; nearest spawn {toSpawn:0.0} m, station {toStation:0.0} m, mine {toMine:0.0} m, each other {minApart:0.0} m; on the sand {onSand}" );
			Check( all.Count >= 4 && all.Count <= AlienBarrel.PerArea, $"{all.Count} alien barrels on the {where}, not 4 to {AlienBarrel.PerArea}" );
			Check( onSand, $"an alien barrel on the {where} is not on the sand" );
			Check( inPuddles, $"an alien barrel on the {where} has no goo puddle" );
			Check( toSpawn >= 11.9f && toStation >= 11.9f, $"an alien barrel on the {where} by a spawn point or station" );
			Check( toMine >= SeaMine.KeepBarrel - 0.1f, $"a sea mine {toMine:0.0} m from an alien barrel on the {where}" );
			Check( minApart >= 15.9f, $"two alien barrels on the {where} {minApart:0.0} m apart" );
		}

		async Task BarrelShot( string name, Vector3 eye, Vector3 look )
		{
			foreach ( var n in GetTree().Root.FindChildren( "*", "", true, false ) )
				if ( n is ViewModel or ViewModelAxe && n is Node3D vm ) vm.Visible = false;
			Transform3D? view = new Transform3D( Shapes.LookAt( look - eye ), eye );
			player.CameraOverride = _ => view;
			player.ThirdPerson = true;
			await Wait( 0.1f );
			await Shot( name );
			player.ThirdPerson = false;
			player.CameraOverride = null;
		}
	}
}
