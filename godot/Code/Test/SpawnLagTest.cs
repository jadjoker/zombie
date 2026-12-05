using Godot;

/// <summary>
/// --spawnlag (a window, vsync off; `--warmup` runs the dock warm-up as in play): the wave-start lag spikes. Spawns every
/// enemy kind in front of the player twice and prints what each cost: the spawn call, the worst frame after it, and the
/// render pipelines and collections in that time. Run it with a fresh user folder (APPDATA elsewhere) for a cold shader cache.
/// </summary>
public partial class AutoTest
{
	async Task SpawnLagTest()
	{
		DisplayServer.WindowSetVsyncMode( DisplayServer.VSyncMode.Disabled );
		Engine.MaxFps = 0;
		var boot = Clock.Real;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		var director = WaveDirector.Current;
		director.SpawningPaused = true;
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		if ( ShaderPrep.Active ) { await Wait( 1f ); await Shot( "shader_prep" ); }
		await Wait( 3f );
		if ( ShaderPrep.Active ) await Shot( "shader_prep" );
		while ( ShaderPrep.Active ) await Wait( 0.2f );
		GD.Print( $"[autotest] spawnlag: shader prep {ShaderPrep.Looks} looks in {ShaderPrep.Seconds:0.0} s" );
		if ( OS.GetCmdlineUserArgs().Contains( "--preponly" ) ) { Finish(); return; }
		var record = OS.GetCmdlineUserArgs().Contains( "--record" );
		var (spot, yaw) = OpenLane( 14f );
		player.GlobalPosition = spot + Vector3.Up * 0.1f;
		player.EyeAngles = new Angles( 0f, yaw, 0f );
		DevFlags.FreezeEnemies = true;
		await Wait( 2f );
		var ahead = new Vector3( -MathF.Sin( MathX.Rad( yaw ) ), 0f, -MathF.Cos( MathX.Rad( yaw ) ) );
		double Mon( Performance.Monitor m ) => Performance.GetMonitor( m );
		double[] Pipes() => new[] { Mon( Performance.Monitor.PipelineCompilationsMesh ), Mon( Performance.Monitor.PipelineCompilationsSurface ), Mon( Performance.Monitor.PipelineCompilationsDraw ), Mon( Performance.Monitor.PipelineCompilationsSpecialization ) };
		async Task<string> Frames( float seconds, Action first )
		{
			var p0 = Pipes();
			var gc = GC.CollectionCount( 2 );
			var t0 = Time.GetTicksUsec();
			first();
			var call = (Time.GetTicksUsec() - t0) / 1000.0;
			var last = t0; var worst = 0.0; var at = 0.0; var over = 0;
			while ( (Time.GetTicksUsec() - t0) / 1e6 < seconds )
			{
				await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
				var now = Time.GetTicksUsec();
				var ms = (now - last) / 1000.0;
				if ( ms > worst ) { worst = ms; at = (now - t0) / 1000.0; }
				if ( ms > 40 ) over++;
				last = now;
			}
			var p1 = Pipes();
			return $"call {call:0} ms, worst frame {worst:0} ms (at {at:0}), {over} over 40 ms, pipelines mesh {p1[0] - p0[0]:0} surface {p1[1] - p0[1]:0} draw {p1[2] - p0[2]:0} spec {p1[3] - p0[3]:0}, full gc {GC.CollectionCount( 2 ) - gc}";
		}
		GD.Print( $"[autotest] spawnlag: nothing: {await Frames( 2f, () => { } )}" );
		for ( var round = 1; round <= (record ? 1 : 2); round++ )
			foreach ( var kind in Enum.GetValues<WaveDirector.EnemyKind>() )
			{
				var at = Nav.Closest( player, spot + ahead * 8f ) + Vector3.Up * 0.4f;
				Node3D node = null;
				var text = await Frames( 2f, () => { try { node = director.SpawnAt( kind, at, spot ); } catch ( Exception e ) { GD.Print( $"[autotest] spawnlag: {kind} threw {e.Message}" ); } } );
				GD.Print( $"[autotest] spawnlag {round} {kind}: {(node is null ? "not spawned, " : "")}{text}" );
				if ( record && round == 1 )
				{
					ShaderPrep.RecordFrom( GetTree().Root );
					// Its mutant glow (alien goo, Mutation), over every mesh of its look.
					if ( node is Creature mob && Mutation.Apply( mob ) ) { await Wait( 1.7f ); ShaderPrep.RecordFrom( GetTree().Root ); }
					// The Deep Diver's wounded variants (WoundCarve): a shot into every one of its parts.
					if ( node is DeepDiver diver )
					{
						var who = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
						foreach ( var p in CreaturePart.All.ToArray() )
						{
							if ( p.Creature != diver || !IsInstanceValid( p ) ) continue;
							var from = p.GlobalPosition + diver.Forward * 12f + Vector3.Up * 2f;
							diver.ReceiveShot( p.Index, 0.1f, (p.GlobalPosition - from).Normalized(), p.GlobalPosition, from, who, true );
						}
						await Wait( 0.3f );
						ShaderPrep.RecordFrom( diver );
					}
					// Random looks: enough of them to see every one.
					if ( kind is WaveDirector.EnemyKind.FishSwarm or WaveDirector.EnemyKind.HermitCrab )
						for ( var i = 0; i < 14; i++ )
						{
							if ( director.SpawnAt( kind, at, spot ) is not { } extra ) continue;
							await Wait( 0.1f );
							ShaderPrep.RecordFrom( extra );
							extra.QueueFree();
						}
				}
				if ( node is Creature c && IsInstanceValid( c ) )
				{
					if ( c is Leviathan or Kraken || text.Contains( "never" ) ) { c.QueueFree(); await Wait( 0.5f ); continue; }
					if ( round == 1 ) GD.Print( $"[autotest] spawnlag {round} {kind} dies: {await Frames( 1.5f, () => c.ReceiveShot( 0, 999999f, ahead, c.GlobalPosition, player.Camera.GlobalPosition, player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ), false ) )}" );
				}
				if ( IsInstanceValid( node ) ) node.QueueFree();
				await Wait( 0.3f );
			}
		if ( record )
		{
			// One-off effects nothing above spawns: the ally spider's laser and its impact.
			var eye = player.Camera.GlobalTransform;
			var from = eye.Origin - eye.Basis.Z * 3f;
			var laser = SpiderLaser.Create( player, new Color( 0.3f, 1f, 0.9f ) );
			laser.Pose( from, from + eye.Basis.X * 3f, SpiderLaser.Charge * 0.5f, 0.016f );
			laser.Pose( from, from + eye.Basis.X * 3f, SpiderLaser.Charge + 0.05f, 0.016f );
			// The spider egg, whole and cracked, and a hatched cup with shards.
			var eggs = new[] { new EggNest(), new EggNest() };
			for ( var i = 0; i < eggs.Length; i++ )
			{
				GetTree().CurrentScene.AddChild( eggs[i] );
				eggs[i].GlobalPosition = from + eye.Basis.X * (i - 0.5f) * 1.5f - eye.Basis.Y * 0.5f;
			}
			eggs[0].PoseCracked();
			eggs[1].PoseHatched();
			// A garden eel up out of its trash can, the lid open (#58): eels only live past the first stage, so nothing above has them.
			var bed = EelBed.MakeAt( GetTree().CurrentScene as Node3D, new[] { from + eye.Basis.X * 2.5f - eye.Basis.Y * 0.8f } );
			await Wait( 0.1f );
			foreach ( var e in bed?.Eels ?? new List<GardenEel>() ) e?.ForceUp();
			await Wait( 1.2f );
			await Wait( 0.1f );
			ShaderPrep.RecordFrom( GetTree().Root );
			// The robot picker's tanks and painted robots.
			if ( ClassPicker.Find( GetTree() ) is { } picker )
			{
				picker.SetOpen( true );
				await Wait( 0.5f );
				ShaderPrep.RecordFrom( picker );
				picker.SetOpen( false );
			}
			ShaderPrep.SaveRecord();
		}
		Finish();
	}
}
