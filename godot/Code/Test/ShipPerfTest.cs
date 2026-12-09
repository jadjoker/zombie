using Godot;

/// <summary>
/// --shipperf (needs a window): the ship stage's draw cost. In each room, looking four ways: frame time, draw calls,
/// objects and primitives drawn; then the whole level's lights (shadowed or not), mesh instances and nodes, ship and not; then the breach without
/// ShipOcclusion, which must cut its draw calls at least in half. `quick` skips the room sweep.
/// Checks nothing; it is for comparing before and after a change.
/// </summary>
public partial class AutoTest
{
	async Task ShipPerfTest()
	{
		DisplayServer.WindowSetVsyncMode( DisplayServer.VSyncMode.Disabled );
		Engine.MaxFps = 0;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		DevFlags.FreezeEnemies = true;
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var level = GetTree().CurrentScene as Node3D;
		WaveDirector.Current.SpawningPaused = true;
		AreaTwo.Go( level, player );
		await Wait( 2f );
		await WaitForNav();
		await Wait( 6f );   // past the crash
		var lights = new List<Light3D>();
		var meshes = 0; var shipMeshes = 0; var nodes = 0;
		var byPlace = new Dictionary<string, int>();
		void Walk( Node n )
		{
			nodes++;
			if ( n is Light3D l && l.Visible ) lights.Add( l );
			if ( n is MeshInstance3D m && m.IsVisibleInTree() )
			{
				meshes++;
				if ( ShipWreck.Root is { } r && r.IsAncestorOf( m ) ) shipMeshes++;
				var path = level.GetPathTo( m ).ToString().Split( '/' );
				var key = string.Join( "/", path.Take( Math.Min( 2, path.Length - 1 ) ) );
				byPlace[key] = byPlace.GetValueOrDefault( key ) + 1;
			}
			foreach ( var c in n.GetChildren() ) Walk( c );
		}
		Walk( level );
		foreach ( var (k, v) in byPlace.OrderByDescending( p => p.Value ).Take( 15 ) ) GD.Print( $"[autotest] shipperf:   meshes {k}: {v}" );
		var omni = lights.Count( l => l is OmniLight3D ); var spot = lights.Count( l => l is SpotLight3D );
		var shadowed = lights.Count( l => l.ShadowEnabled );
		var inShip = lights.Count( l => ShipWreck.Root is { } r && r.IsAncestorOf( l ) );
		GD.Print( $"[autotest] shipperf: nodes {nodes}, mesh instances {meshes} ({shipMeshes} in the ship), lights {lights.Count} ({omni} omni, {spot} spot, {shadowed} shadowed, {inShip} in the ship)" );
		foreach ( var g in lights.Where( l => l.ShadowEnabled ).GroupBy( l => l.Name.ToString().TrimEnd( '0', '1', '2', '3', '4', '5', '6', '7', '8', '9' ) ).OrderByDescending( g => g.Count() ).Take( 8 ) )
			GD.Print( $"[autotest] shipperf:   shadowed {g.Key} x{g.Count()}" );
		foreach ( var g in lights.GroupBy( l => l.Name.ToString().TrimEnd( '0', '1', '2', '3', '4', '5', '6', '7', '8', '9' ) ).OrderByDescending( g => g.Count() ).Take( 8 ) )
			GD.Print( $"[autotest] shipperf:   light {g.Key} x{g.Count()}" );
		foreach ( var l in lights.Where( l => l.ShadowEnabled ) )
			GD.Print( $"[autotest] shipperf:   shadowed at {level.GetPathTo( l )} ({l.GetType().Name}, range {(l as OmniLight3D)?.OmniRange ?? (l as SpotLight3D)?.SpotRange ?? 0f:0})" );
		// Triangles: the biggest meshes anywhere in the level (a merged mesh is drawn whole or not at all).
		var tris = new List<(string Path, long Tris)>();
		void Count( Node n )
		{
			if ( n is MeshInstance3D m && m.IsVisibleInTree() && m.Mesh is { } mesh )
			{
				long t = 0;
				for ( var i = 0; i < mesh.GetSurfaceCount(); i++ )
				{
					var a = mesh.SurfaceGetArrays( i );
					var idx = a[(int)Mesh.ArrayType.Index].AsInt32Array();
					t += idx.Length > 0 ? idx.Length / 3 : a[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length / 3;
				}
				tris.Add( (level.GetPathTo( m ).ToString(), t) );
			}
			if ( n is MultiMeshInstance3D mm && mm.IsVisibleInTree() && mm.Multimesh?.Mesh is { } inst )
			{
				long t = 0;
				for ( var i = 0; i < inst.GetSurfaceCount(); i++ ) { var a = inst.SurfaceGetArrays( i ); var idx = a[(int)Mesh.ArrayType.Index].AsInt32Array(); t += idx.Length > 0 ? idx.Length / 3 : a[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length / 3; }
				tris.Add( (level.GetPathTo( mm ) + $" (x{mm.Multimesh.VisibleInstanceCount switch { < 0 => mm.Multimesh.InstanceCount, var v => v }})", t * (mm.Multimesh.VisibleInstanceCount < 0 ? mm.Multimesh.InstanceCount : mm.Multimesh.VisibleInstanceCount)) );
			}
			foreach ( var c in n.GetChildren() ) Count( c );
		}
		Count( GetTree().Root );
		GD.Print( $"[autotest] shipperf: triangles in the ship {tris.Where( t => t.Path.Contains( "Sunken Liner" ) ).Sum( t => t.Tris ) / 1000}k, everywhere {tris.Sum( t => t.Tris ) / 1000}k" );
		foreach ( var (path, t) in tris.OrderByDescending( t => t.Tris ).Take( 15 ) ) GD.Print( $"[autotest] shipperf:   {t / 1000,5}k tris {path}" );
		var worst = 0f;
		foreach ( var (name, local) in ShipWreck.Rooms.Take( OS.GetCmdlineUserArgs().Contains( "quick" ) ? 0 : 99 ) )
		{
			var at = ShipWreck.World( local );
			player.GlobalPosition = at;
			player.Velocity = Vector3.Zero;
			for ( var turn = 0; turn < 4; turn++ )
			{
				player.EyeAngles = new Angles( 0f, turn * 90f, 0f );
				await Wait( 0.3f );
				var times = new List<double>();
				double calls = 0, objects = 0, prims = 0;
				for ( var f = 0; f < 20; f++ )
				{
					var t0 = Time.GetTicksUsec();
					await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
					times.Add( (Time.GetTicksUsec() - t0) / 1000.0 );
					calls += Performance.GetMonitor( Performance.Monitor.RenderTotalDrawCallsInFrame );
					objects += Performance.GetMonitor( Performance.Monitor.RenderTotalObjectsInFrame );
					prims += Performance.GetMonitor( Performance.Monitor.RenderTotalPrimitivesInFrame );
				}
				times.Sort();
				worst = MathF.Max( worst, (float)times[times.Count / 2] );
				GD.Print( $"[autotest] shipperf: {name,-16} yaw {turn * 90,3}: {times[times.Count / 2],6:0.0} ms, draw calls {calls / 20,5:0}, objects {objects / 20,5:0}, primitives {prims / 20000,6:0}k" );
			}
		}
		GD.Print( $"[autotest] shipperf: worst room median {worst:0.0} ms" );
		// The same views without the occluder and with the sun's shadows back: what ShipOcclusion saves.
		Check( ShipOcclusion.Current is { Triangles: > 100 }, "the ship stage has no occluder" );
		var with = await Look( ShipWreck.Rooms[0].Local );
		ShipOcclusion.Current?.Free();
		await Wait( 0.2f );
		var without = await Look( ShipWreck.Rooms[0].Local );
		GD.Print( $"[autotest] shipperf: at the breach, worst way: {with.Calls:0} draw calls with the occluder, {without.Calls:0} without" );
		Check( with.Calls < without.Calls * 0.5f, "the ship occluder does not cut the draw calls behind the hull" );
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}

	async Task<(double Ms, double Calls)> Look( Vector3 local )
	{
		var worst = (Ms: 0.0, Calls: 0.0);
		for ( var turn = 0; turn < 4; turn++ )
		{
			player.GlobalPosition = ShipWreck.World( local );
			player.Velocity = Vector3.Zero;
			player.EyeAngles = new Angles( 0f, turn * 90f, 0f );
			await Wait( 0.3f );
			double calls = 0, ms = 0;
			for ( var f = 0; f < 6; f++ )
			{
				var t0 = Time.GetTicksUsec();
				await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
				ms += (Time.GetTicksUsec() - t0) / 1000.0;
				calls += Performance.GetMonitor( Performance.Monitor.RenderTotalDrawCallsInFrame );
			}
			if ( calls / 6 > worst.Calls ) worst = (ms / 6, calls / 6);
		}
		return worst;
	}
}
