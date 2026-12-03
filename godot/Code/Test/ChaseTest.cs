using Godot;

/// <summary>
/// How well enemies hunt the player through the Abyss's maze (--chase): each kind starts in the cave mouths, the player
/// waits in a maze cell (out in the corridors, then deep on the far side), and each kind's time to reach the player,
/// how close it got and how long it spent stuck are printed. A benchmark for the chase AI (user's ask: the keys pull the
/// player out of the hub, so the chase through the corridors has to be good).
/// </summary>
public partial class AutoTest
{
	async Task ChaseTest()
	{
		DevFlags.FreezeEnemies = true;
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var director = WaveDirector.Current;
		director.SpawningPaused = true;
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		var level = GetTree().CurrentScene as Node3D;
		AreaTwo.Go( level, player );
		AbyssArea.Go( level, player );
		await Wait( 1.5f );
		AllyCommander.KeepAlly = false;
		foreach ( var s in SeaSpider.All.Where( s => s.IsAlly ).ToList() ) s.QueueFree();
		var kinds = new[] { WaveDirector.EnemyKind.Crab, WaveDirector.EnemyKind.Spider, WaveDirector.EnemyKind.HermitCrab, WaveDirector.EnemyKind.Bloober, WaveDirector.EnemyKind.Squilien, WaveDirector.EnemyKind.RockyShark, WaveDirector.EnemyKind.Angler, WaveDirector.EnemyKind.Puffer, WaveDirector.EnemyKind.Warden };
		// Two spots: a middle-ring cell and an outer-ring cell, each away from the mouths the enemies come from.
		var spots = new[] { ("middle", Abyss.Polar( (Abyss.Rings[1] + Abyss.Rings[2]) * 0.5f, 175f )), ("outer", Abyss.Polar( (Abyss.Rings[2] + Abyss.Rings[3]) * 0.5f, 302f )) };
		var report = new Dictionary<string, (int Runs, int Reached, float Time, float Stuck)>();
		foreach ( var (where, want) in spots )
		{
			director.ClearEnemies();
			await Wait( 0.3f );
			var spot = Nav.Closest( player, want );
			player.GlobalPosition = spot + Vector3.Up * 0.1f;
			player.Velocity = Vector3.Zero;
			// The mouths furthest from the player (the enemies must find their way across the maze).
			var mouths = Abyss.SpawnSpots.OrderByDescending( m => m.DistanceTo( spot ) ).Take( 3 ).ToList();
			var runs = new List<(string Kind, Node3D Node, float Start)>();
			for ( var i = 0; i < kinds.Length * 2; i++ )
			{
				var at = mouths[i % mouths.Count] + new Vector3( (i % 3) - 1f, 0f, (i / 3 % 3) - 1f ) * 1.5f;
				if ( director.SpawnAt( kinds[i % kinds.Length], at, spot ) is { } n ) runs.Add( (kinds[i % kinds.Length].ToString(), n, n.GlobalPosition.DistanceTo( spot )) );
			}
			DevFlags.FreezeEnemies = false;
			var reachedAt = runs.ToDictionary( r => r.Node, _ => -1f );
			var closest = runs.ToDictionary( r => r.Node, r => r.Start );
			var stuck = runs.ToDictionary( r => r.Node, _ => 0f );
			var last = runs.ToDictionary( r => r.Node, r => r.Node.GlobalPosition );
			const float Step = 0.5f, Length = 40f;
			for ( var t = 0f; t < Length; t += Step )
			{
				player.GlobalPosition = spot + Vector3.Up * 0.1f;
				player.Velocity = Vector3.Zero;
				await Wait( Step );
				foreach ( var (_, n, _) in runs )
				{
					if ( !IsInstanceValid( n ) ) continue;
					var d = n.GlobalPosition.Flat().DistanceTo( spot.Flat() );
					closest[n] = MathF.Min( closest[n], d );
					if ( d < 5f && reachedAt[n] < 0f ) reachedAt[n] = t;
					if ( d > 7f && n.GlobalPosition.DistanceTo( last[n] ) < 0.35f ) stuck[n] += Step;
					last[n] = n.GlobalPosition;
				}
			}
			DevFlags.FreezeEnemies = true;
			foreach ( var group in runs.GroupBy( r => r.Kind ) )
			{
				var line = string.Join( ", ", group.Select( r => $"{r.Start:0} m -> {(reachedAt[r.Node] >= 0f ? $"there in {reachedAt[r.Node]:0} s" : $"{closest[r.Node]:0} m")}, stuck {stuck[r.Node]:0} s" ) );
				GD.Print( $"[autotest] chase {where}: {group.Key}: {line}" );
				foreach ( var r in group.Where( r => IsInstanceValid( r.Node ) && stuck[r.Node] > 5f ) )
				{
					var p = r.Node.GlobalPosition;
					GD.Print( $"[autotest] chase {where}: a stuck {group.Key} at {p} (r {p.Flat().Length():0.0} m, {MathX.Deg( MathF.Atan2( p.Z, p.X ) ):0} deg), waypoint {ChaseMap.Waypoint( p, spot )}, route {ChaseMap.RouteLength( p, spot ):0} m" );
					var q = new PhysicsShapeQueryParameters3D { Shape = new SphereShape3D { Radius = 1.6f }, Transform = new Transform3D( Basis.Identity, p ), CollisionMask = Layers.World };
					var hits = player.GetWorld3D().DirectSpaceState.IntersectShape( q, 6 ).Select( h => h["collider"].AsGodotObject() is Node n ? $"{n.GetParent()?.Name}/{n.Name}" : "?" );
					GD.Print( $"[autotest] chase {where}: near it: {string.Join( ", ", hits )}; floor {SeaTerrain.HeightAt( p ):0.00}; {ChaseMap.Explain( p, spot )}" );
				}
				var (runsN, reachedN, time, stuckS) = report.GetValueOrDefault( group.Key );
				foreach ( var r in group )
				{
					runsN++;
					if ( reachedAt[r.Node] >= 0f ) { reachedN++; time += reachedAt[r.Node]; }
					stuckS += stuck[r.Node];
				}
				report[group.Key] = (runsN, reachedN, time, stuckS);
			}
		}
		var all = report.Values.Sum( v => v.Runs );
		var got = report.Values.Sum( v => v.Reached );
		GD.Print( $"[autotest] chase: {got} of {all} reached the player in {40} s; " + string.Join( "; ", report.Select( kv => $"{kv.Key} {kv.Value.Reached}/{kv.Value.Runs}{(kv.Value.Reached > 0 ? $" avg {kv.Value.Time / kv.Value.Reached:0} s" : "")} stuck {kv.Value.Stuck / kv.Value.Runs:0} s" ) ) );
		director.ClearEnemies();
		Finish();
	}
}
