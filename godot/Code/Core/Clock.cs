using Godot;

/// <summary>
/// Game time (scaled by Engine.TimeScale, like s&box Time.Now). Autoloaded so it ticks before gameplay nodes.
/// </summary>
public partial class Clock : Node
{
	public static double Now { get; private set; }

	/// <summary> Unscaled wall-clock seconds (s&box RealTime.Now). </summary>
	public static double Real => Time.GetTicksUsec() / 1_000_000.0;

	public override void _Ready()
	{
		ProcessPriority = -1000;
		ProcessPhysicsPriority = -1000;
		// Physics interpolation smooths bodies that move on physics ticks (the player, gibs, ragdolls). Most of the
		// game (creatures, effects, the camera, the player rig) moves every frame, where interpolation makes it
		// lag and stutter, so it is off by default and those bodies opt in.
		GetTree().Root.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		// The saved settings (volume, fullscreen, look speed, field of view).
		AddChild( new Controls() );   // controller bindings and device switching (issue #33)
		AddChild( new Radio() );      // the dock radio's music (issue #42)
		AddChild( new Net() );        // online co-op (host or join); the same node path on every machine
		// Collections that don't stop the game for long (fewer, shorter full pauses; the Deck's CPU is slower).
		System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
		GD.Print( $"[version] {GameVersion.Full}" );
		GD.Print( $"[memory] machine {MemoryLoad()}" );
		GameSettings.Load();
		GameSettings.Apply();
		if ( !AutoTest.Requested ) { GameSettings.FitWindow(); GD.Print( $"[display] screen {DisplayServer.ScreenGetSize()}, window {DisplayServer.WindowGetSize()} {DisplayServer.WindowGetMode()}, gamescope {GameSettings.Gamescope}, handheld {GameSettings.Handheld}" ); }
		Sfx.PreloadAll();   // every sound loads in the background now, not on the frame it is first heard
		// Tests on an exported build (which cannot take a scene path): -- --scene res://scenes/forest.tscn
		var args = OS.GetCmdlineUserArgs();
		var i = System.Array.IndexOf( args, "--scene" );
		if ( i >= 0 && i + 1 < args.Length ) GetTree().CallDeferred( SceneTree.MethodName.ChangeSceneToFile, args[i + 1] );
	}

	double lastPhysics;
	bool testWindowAway;

	int hitchGc0, hitchGc2;
	long hitchBytes;
	double hitchPipes, lastHitchLog;

	/// <summary>
	/// A frame that took far too long goes in the log with what was going on (garbage collections, shaders built for the
	/// first time, how many enemies), so a Steam Deck's lag spikes can be read back from its godot.log.
	/// </summary>
	void WatchHitches( double delta )
	{
		var gc0 = GC.CollectionCount( 0 ); var gc2 = GC.CollectionCount( 2 );
		var pipes = Performance.GetMonitor( Performance.Monitor.PipelineCompilationsMesh ) + Performance.GetMonitor( Performance.Monitor.PipelineCompilationsSurface ) + Performance.GetMonitor( Performance.Monitor.PipelineCompilationsSpecialization ) + Performance.GetMonitor( Performance.Monitor.PipelineCompilationsCanvas );
		if ( delta > 0.07 && Real > 8.0 && !ShaderPrep.Active && Real - lastHitchLog > 0.5 && !AutoTest.Requested )
		{
			lastHitchLog = Real;
			GD.Print( $"[hitch] {delta * 1000:0} ms: gc {gc0 - hitchGc0} (full {gc2 - hitchGc2}), shaders built {pipes - hitchPipes:0}, script {Performance.GetMonitor( Performance.Monitor.TimeProcess ) * 1000:0} physics {Performance.GetMonitor( Performance.Monitor.TimePhysicsProcess ) * 1000:0} nav {Performance.GetMonitor( Performance.Monitor.TimeNavigationProcess ) * 1000:0} ms, busy: {Perf.FrameTop( 4 )}, spawned {Creature.SpawnedThisFrame}, enemies {Creature.Everyone.Count}, wave {WaveDirector.Current?.Wave ?? 0}, fps {Engine.GetFramesPerSecond():0}, graphics {(GameSettings.FullGraphics ? "full" : "light")}, machine memory {MemoryLoad()}" );
		}
		// A storm of collections in one frame (something made a mountain of garbage at once): logged in tests too, with
		// how much this thread allocated that frame.
		var allocated = GC.GetAllocatedBytesForCurrentThread();
		if ( gc0 - hitchGc0 >= 20 ) GD.Print( $"[gc storm] {gc0 - hitchGc0} collections (full {gc2 - hitchGc2}) in a {delta * 1000:0} ms frame, {(allocated - hitchBytes) / 1e6:0} MB allocated, busy: {Perf.FrameTop( 4 )}, wave {WaveDirector.Current?.Wave ?? 0}, enemies {Creature.Everyone.Count}" );
		hitchBytes = allocated;
		hitchGc0 = gc0; hitchGc2 = gc2; hitchPipes = pipes;
		Perf.Watch = true;
		Perf.MainThread = System.Environment.CurrentManagedThreadId;
		Perf.Frame.Clear();
		Creature.SpawnedThisFrame = 0;
	}

	/// <summary> How full the whole machine's memory is, and where the garbage collector starts to panic. </summary>
	static string MemoryLoad()
	{
		var mem = GC.GetGCMemoryInfo();
		return mem.TotalAvailableMemoryBytes <= 0 ? "?" : $"{mem.MemoryLoadBytes * 100 / mem.TotalAvailableMemoryBytes}% (panics at {mem.HighMemoryLoadThresholdBytes * 100 / mem.TotalAvailableMemoryBytes}%)";
	}

	// The last minute's frame times (no allocations per frame), for the minute summary.
	readonly double[] minute = new double[20000];
	int minuteFrames;
	double minuteStart;

	/// <summary>
	/// Once a minute in a wave: how smooth it was (median and slowest 1% of frames), what is alive by type, whether
	/// hosting, and the creature snapshot size. A host's lag can be read back from its godot.log (user's ask, 12/6).
	/// </summary>
	void WatchMinute( double delta )
	{
		if ( AutoTest.Requested || WaveDirector.Current is not { Wave: > 0 } director ) { minuteFrames = 0; minuteStart = Real; return; }
		if ( minuteFrames < minute.Length ) minute[minuteFrames++] = delta * 1000.0;
		if ( Real - minuteStart < 60.0 ) return;
		minuteStart = Real;
		var frames = minute.AsSpan( 0, minuteFrames ).ToArray();
		minuteFrames = 0;
		if ( frames.Length < 10 ) return;
		System.Array.Sort( frames );
		var types = string.Join( ", ", Creature.Everyone.GroupBy( c => c.GetType().Name ).OrderByDescending( g => g.Count() ).Take( 8 ).Select( g => $"{g.Key} {g.Count()}" ) );
		var role = Net.IsHost ? $"hosting {Net.Peers.Count()}" : Net.IsClient ? "joined" : "solo";
		var mem = GC.GetGCMemoryInfo();
		GD.Print( $"[memory] process {System.Environment.WorkingSet / 1e9:0.00} GB, managed heap {GC.GetTotalMemory( false ) / 1e6:0} MB, Godot {OS.GetStaticMemoryUsage() / 1e6:0} MB, video {Performance.GetMonitor( Performance.Monitor.RenderVideoMemUsed ) / 1e9:0.00} GB, machine load {mem.MemoryLoadBytes / 1e9:0.0} of {mem.TotalAvailableMemoryBytes / 1e9:0.0} GB (GC gets aggressive past {mem.HighMemoryLoadThresholdBytes / 1e9:0.0})" );
		GD.Print( $"[perf] wave {director.Wave}, {role}: frames {frames.Length}, median {frames[frames.Length / 2]:0.0} ms, slowest 1% {frames[(int)(frames.Length * 0.99)]:0.0} ms, creatures {Creature.Everyone.Count} ({types}), nodes {Performance.GetMonitor( Performance.Monitor.ObjectNodeCount ):0}" );
	}

	public override void _Process( double delta )
	{
		WatchHitches( delta );
		WatchMinute( delta );
		// Tests with a window (shots, GPU timings) run while the user is at the PC: off their screen, never taking the
		// mouse or the keyboard focus.
		if ( AutoTest.Requested && DisplayServer.GetName() != "headless" )
		{
			if ( Input.MouseMode != Input.MouseModeEnum.Visible ) Input.MouseMode = Input.MouseModeEnum.Visible;
			if ( !testWindowAway )
			{
				testWindowAway = true;
				DisplayServer.WindowSetFlag( DisplayServer.WindowFlags.NoFocus, true );
				DisplayServer.WindowSetPosition( new Vector2I( -20000, -20000 ) );
			}
		}
		Now += delta;
		Sfx.CollectLoaded();
		Creature.RunLateDeaths();
	}

	public override void _PhysicsProcess( double delta )
	{
		// Physics ticks can run several times per frame; keep Now moving with them so timers inside ticks advance.
		lastPhysics += delta;
		if ( lastPhysics > Now ) Now = lastPhysics;
	}
}
