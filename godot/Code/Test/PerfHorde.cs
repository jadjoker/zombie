using Godot;

/// <summary>
/// --perfhorde [shore|wreck|abyss] (default abyss; headless measures the CPU side, which is what the host carries alone):
/// real waves in that area build up round the (unhurt) player, then frame times, Godot's process and physics times and
/// what is alive by type; then each type's own cost, by switching that type off for a moment (paired with a frame on).
/// Checks nothing; it is for comparing before and after a change.
/// </summary>
public partial class AutoTest
{
	async Task PerfHordeTest()
	{
		DisplayServer.WindowSetVsyncMode( DisplayServer.VSyncMode.Disabled );
		Engine.MaxFps = 0;
		var args = OS.GetCmdlineUserArgs();
		var area = args.Contains( "shore" ) ? "shore" : args.Contains( "wreck" ) ? "wreck" : "abyss";
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var level = GetTree().CurrentScene as Node3D;
		var director = WaveDirector.Current;
		if ( area != "shore" ) { AreaTwo.Go( level, player ); await Wait( 1f ); }
		if ( area == "abyss" ) { AbyssArea.Go( level, player ); await Wait( 1f ); }
		await WaitForNav();
		director.JumpToWave( area switch { "shore" => 8, "wreck" => 17, _ => 24 } );
		director.SpawningPaused = false;
		// Let the wave fill up (the player stands still and can't be hurt). Meanwhile,
		// the worst storm of collections in one frame.
		var storm = 0;
		var stormAt = 0.0;
		var fillStart = Clock.Real;
		while ( Clock.Real - fillStart < 40.0 )
		{
			var g0 = GC.CollectionCount( 0 );
			await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
			var n = GC.CollectionCount( 0 ) - g0;
			if ( n > storm ) { storm = n; stormAt = Clock.Real - fillStart; }
		}
		GD.Print( $"[autotest] horde {area}: worst frame had {storm} collections (at {stormAt:0.0} s)" );
		GD.Print( $"[autotest] horde {area}: wave {director.Wave}, wave alive {director.AliveCount}, creatures {Creature.Everyone.Count}, nodes {Performance.GetMonitor( Performance.Monitor.ObjectNodeCount ):0}, physics bodies active {Performance.GetMonitor( Performance.Monitor.Physics3DActiveObjects ):0}" );
		foreach ( var g in Creature.Everyone.GroupBy( c => c.GetType().Name ).OrderByDescending( g => g.Count() ) )
			GD.Print( $"[autotest] horde {area}:   {g.Key,-18} x{g.Count()}" );

		// The whole frame: frame time, Godot's process and physics times, and the code labels.
		Perf.Clear();
		Perf.Enabled = true;
		var (frames, process, physics) = await Measure( 8.0 );
		Perf.Enabled = false;
		GD.Print( $"[autotest] horde {area}: frame median {Pct( frames, 0.5 ):0.0} ms, p95 {Pct( frames, 0.95 ):0.0}, max {frames.Max():0.0}; process {process:0.0} ms, physics {physics:0.0} ms (Godot's monitors)" );
		foreach ( var (label, (ms, calls)) in Perf.Totals.OrderByDescending( t => t.Value.Ms ).Take( 15 ) )
			GD.Print( $"[autotest] horde {area}:   {label,-22} {ms / frames.Count:0.00} ms/frame ({calls / (double)frames.Count:0.0} calls)" );

		// Each type's own cost: off for a moment, on for a moment, the difference.
		director.SpawningPaused = true;
		foreach ( var g in Creature.Everyone.GroupBy( c => c.GetType().Name ).OrderByDescending( g => g.Count() ).ToList() )
		{
			var group = g.Where( c => IsInstanceValid( c ) ).ToList();
			if ( group.Count == 0 ) continue;
			var (on, _, _) = await Measure( 1.5 );
			foreach ( var c in group ) if ( IsInstanceValid( c ) ) c.ProcessMode = ProcessModeEnum.Disabled;
			await Wait( 0.3f );
			var (off, _, _) = await Measure( 1.5 );
			foreach ( var c in group ) if ( IsInstanceValid( c ) ) c.ProcessMode = ProcessModeEnum.Inherit;
			GD.Print( $"[autotest] horde {area}: {g.Key,-18} x{group.Count}: costs {Pct( on, 0.5 ) - Pct( off, 0.5 ):0.00} ms ({Pct( on, 0.5 ):0.0} on, {Pct( off, 0.5 ):0.0} off)" );
		}
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}

	static double Pct( List<double> sorted, double p ) => sorted.Count == 0 ? 0 : sorted[Math.Min( sorted.Count - 1, (int)(sorted.Count * p) )];

	/// <summary> Frame times for `seconds` (sorted), and Godot's average process and physics times over them. </summary>
	async Task<(List<double> Frames, double Process, double Physics)> Measure( double seconds )
	{
		var frames = new List<double>();
		double process = 0, physics = 0;
		var last = Time.GetTicksUsec();
		var start = last;
		while ( (Time.GetTicksUsec() - start) / 1e6 < seconds )
		{
			await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
			var now = Time.GetTicksUsec();
			frames.Add( (now - last) / 1000.0 );
			last = now;
			process += Performance.GetMonitor( Performance.Monitor.TimeProcess ) * 1000.0;
			physics += Performance.GetMonitor( Performance.Monitor.TimePhysicsProcess ) * 1000.0;
		}
		frames.Sort();
		return (frames, process / frames.Count, physics / frames.Count);
	}
}
