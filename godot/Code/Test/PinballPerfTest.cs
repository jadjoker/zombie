using Godot;

/// <summary>
/// --pinballperf (best in a window, so the lights and draws count): a pack of 30 walking crabs and Pinball-Bot with
/// Multiball 3 firing as fast as the launcher goes (2.4 a second, four balls each), so 30 or more balls are out at once (the user's lag). Prints frame times and
/// the ball code's own time (`Perf` labels) for crabs alone and for the barrage.
/// </summary>
public partial class AutoTest
{
	async Task PinballPerfTest()
	{
		DisplayServer.WindowSetVsyncMode( DisplayServer.VSyncMode.Disabled );
		Engine.MaxFps = 0;
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var a = await ToyArena( RobotClass.PinballBot, "pinballperf_portrait" );
		var launcher = inventory.Weapons.FirstOrDefault( w => w.Pinball );
		if ( launcher is null ) { Check( false, "Pinball-Bot has no launcher" ); Done(); return; }
		inventory.Select( launcher, force: true );
		launcher.InfiniteAmmo = true;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		PlayerSkills.Of( player ).Set( SkillId.Multiball, 3 );
		for ( var i = 0; i < 30; i++ ) Crab( a, a.Spot + a.Ahead * (8f + (i / 6) * 1.6f) + a.Side * ((i % 6) - 2.5f) * 1.6f, 1e7f );
		await Wait( 1f );
		await Face( a, a.Spot + a.Ahead * 11f + Vector3.Up * 0.3f );

		async Task<double> Measure( string name, float seconds, Action everyFrame = null )
		{
			Perf.Clear();
			Perf.Enabled = true;
			var frames = new List<double>();
			var balls = 0;
			double process = 0, physics = 0, draws = 0, lights = 0;
			var last = Time.GetTicksUsec();
			var start = last;
			while ( (Time.GetTicksUsec() - start) / 1e6 < seconds )
			{
				everyFrame?.Invoke();
				await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
				var now = Time.GetTicksUsec();
				frames.Add( (now - last) / 1000.0 );
				last = now;
				balls = Math.Max( balls, BotBall.All.Count );
				process += Performance.GetMonitor( Performance.Monitor.TimeProcess ) * 1000.0;
				physics += Performance.GetMonitor( Performance.Monitor.TimePhysicsProcess ) * 1000.0;
				draws += Performance.GetMonitor( Performance.Monitor.RenderTotalDrawCallsInFrame );
				if ( frames.Count % 10 == 0 ) lights = Math.Max( lights, GetTree().CurrentScene.FindChildren( "*", "OmniLight3D", true, false ).Count );
			}
			Perf.Enabled = false;
			var n = Math.Max( 1, frames.Count );
			var sorted = frames.OrderBy( f => f ).ToList();
			var p95 = sorted[(int)Math.Min( sorted.Count - 1, sorted.Count * 0.95 )];
			GD.Print( $"[autotest] pinballperf {name}: {n} frames, avg {frames.Average():0.00} ms ({1000.0 / frames.Average():0} fps), p95 {p95:0.00} ms, worst {sorted[^1]:0.00} ms, most balls out {balls}, most omni lights {lights:0} | process {process / n:0.00} ms, physics {physics / n:0.00} ms, draws {draws / n:0}, nodes {Performance.GetMonitor( Performance.Monitor.ObjectNodeCount ):0}" );
			foreach ( var (label, t) in Perf.Totals.OrderByDescending( kv => kv.Value.Ms ) )
				GD.Print( $"[autotest] pinballperf {name}:   {label,-16} {t.Ms / n:0.000} ms/frame ({t.Calls / (double)n:0.0} calls/frame)" );
			return frames.Average();
		}

		DevFlags.FreezeEnemies = false;
		var crabsOnly = await Measure( "30 crabs", 3f, () => Stand( a ) );
		var since = 0.0;
		var gap = 1.0 / 2.4;   // the launcher's fire rate, tapped as fast as it goes
		var lastAt = Time.GetTicksMsec();
		void Fire()
		{
			Stand( a );
			var now = Time.GetTicksMsec();
			since += (now - lastAt) / 1000.0;
			lastAt = now;
			if ( since < gap ) return;
			since = 0;
			AimAt( a.Spot + a.Ahead * 11f + a.Side * Rng.Float( -4f, 4f ) + Vector3.Up * 0.3f );
			launcher.TestLaunch( 1f );
		}
		var barrage = await Measure( "barrage", 8f, Fire );
		if ( OS.GetCmdlineUserArgs().Contains( "--split" ) )
			foreach ( var off in new[] { "lights", "flash", "popup", "streak" } )
			{
				foreach ( var b in BotBall.All.ToList() ) b.End();
				await Wait( 1f );
				PinballFx.PerfOff = off;
				await Measure( $"barrage without {off}", 5f, Fire );
				PinballFx.PerfOff = null;
			}
		if ( shots is not null ) await Shot( "pinballperf_barrage" );
		GD.Print( $"[autotest] pinballperf: the barrage cost {barrage - crabsOnly:0.00} ms a frame over the crabs alone" );
		DevFlags.FreezeEnemies = true;
		Clear( a );
		Done();
	}
}
