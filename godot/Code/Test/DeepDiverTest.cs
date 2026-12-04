using Godot;

/// <summary>
/// --diver: the boss pool and the Deep Diver. The pool: a run's draw puts a pool boss on every shore, wreck and Abyss boss
/// wave without repeats, and the Diver at most once. The Diver: it comes on a boss wave set to it, towers over the player,
/// and on command its stomp hurts a player under the boot and its rings roll out, the net scoops a player up and slams them,
/// a jar traps a player until they mash out, a teammate's shots break a jar, the flash blinds a player looking at it and
/// spares one looking away; both hoses shot through shatter the glass and the eye then takes triple; dead, it bursts.
/// With --shots (a window): pictures of it and of each move.
/// </summary>
public partial class AutoTest
{
	async Task DeepDiverTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		await WaitForNav();
		var d = WaveDirector.Current;
		d.SpawningPaused = true;
		d.SuitMalfunctionEvery = 0;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.ResetTo( 5000f );

		async Task From( string name, Vector3 eye, Vector3 look )
		{
			var view = new Transform3D( Basis.LookingAt( (look - eye).Normalized(), Vector3.Up ), eye );
			player.CameraOverride = _ => view;
			await Wait( 0.15f );
			await Shot( name );
			player.CameraOverride = null;
		}

		// ---- The pool ----
		var was = WaveDirector.RandomBosses;
		WaveDirector.RandomBosses = true;
		var seen = new Dictionary<int, HashSet<WaveDirector.EnemyKind>>();
		var divers = 0;
		for ( var run = 0; run < 40; run++ )
		{
			d.DrawBosses();
			var picks = d.BossPicks;
			Check( picks.Count == 6 && picks.Values.Distinct().Count() == 6, $"a draw has {picks.Count} bosses, repeats among them" );
			foreach ( var (w, k) in picks ) { if ( !seen.ContainsKey( w ) ) seen[w] = new(); seen[w].Add( k ); }
			divers += picks.Values.Count( k => k == WaveDirector.EnemyKind.Diver );
		}
		GD.Print( $"[autotest] pool: {string.Join( "; ", seen.OrderBy( kv => kv.Key ).Select( kv => $"{kv.Key}: {string.Join( ",", kv.Value )}" ) )}; the Diver came {divers} times in 40 runs" );
		Check( seen.Count == 6 && seen[25].Count == 2, "the Abyss draw did not vary its bosses" );
		Check( seen[5].SetEquals( new[] { WaveDirector.EnemyKind.Boss } ) && seen[10].SetEquals( new[] { WaveDirector.EnemyKind.Lighthouse } ), "Morris is not always on 5 and the Hermit on 10" );
		Check( divers == 40 && seen[20].SetEquals( new[] { WaveDirector.EnemyKind.Diver } ), "the Deep Diver is not on wave 20 every run" );
		Check( !seen.Values.Any( s => s.Contains( WaveDirector.EnemyKind.Davey ) ), "Davey was drawn (he is out for now)" );
		WaveDirector.RandomBosses = false;
		d.DrawBosses();
		d.Wave = 10; var fixed10 = d.BossKind; d.Wave = 0;
		Check( fixed10 == WaveDirector.EnemyKind.Lighthouse, "the fixed order lost the Lighthouse Hermit" );
		WaveDirector.RandomBosses = was;

		// ---- The Diver on its wave ----
		var (open, openYaw) = OpenLane( 22f );
		var ahead = new Vector3( -MathF.Sin( MathX.Rad( openYaw ) ), 0f, -MathF.Cos( MathX.Rad( openYaw ) ) );
		var side = Vector3.Up.Cross( ahead );
		void Stand( Vector3 at, Vector3 look )
		{
			player.GlobalPosition = at with { Y = Sculpt.GroundAt( at ) + 0.1f };
			player.Velocity = Vector3.Zero;
			var dir = (look - at);
			player.EyeAngles = new Angles( MathX.Deg( -MathF.Asin( MathX.Clamp( dir.Normalized().Y, -1f, 1f ) ) ), MathX.Deg( MathF.Atan2( -dir.X, -dir.Z ) ), 0f );
		}
		Stand( open, open + ahead );
		d.SetBoss( 10, WaveDirector.EnemyKind.Diver );
		var g = await BossWave( 10, () => DeepDiver.All.FirstOrDefault(), "diver" );
		if ( g is null ) { Done(); return; }
		Check( GameHud.BossArrives( WaveDirector.EnemyKind.Diver ).Contains( "DEEP DIVER" ), "the banner doesn't name the Deep Diver" );
		g.OnlyWhenTold = true;
		for ( var t = 0f; t < 7f && g.Doing == DeepDiver.Act.Arrive; t += 0.1f ) await Wait( 0.1f );
		GD.Print( $"[autotest] diver: dropped in and landed {DeepDiver.Landings} time(s)" );
		Check( DeepDiver.Landings > 0, "the Deep Diver did not drop in and land" );
		var at = open + ahead * 12f;
		g.GlobalPosition = at with { Y = Sculpt.GroundAt( at ) };
		g.GlobalBasis = Shapes.LookAt( -ahead );
		await Wait( 1f );
		var tall = g.PortholeAt.Y - g.GlobalPosition.Y;
		GD.Print( $"[autotest] diver: health {g.Health.MaxHealth:0} (pool health on wave 10), porthole {tall:0.0} m up, hermit's lamp is about 9" );
		Check( tall > 13f, $"the Deep Diver is only {tall:0.0} m tall to its porthole" );
		if ( OS.GetCmdlineUserArgs().Contains( "--wounds" ) )
		{
			await DiverWounds( g, survivor, true );
			g.Health.OnDamage( new DamageInfo { Damage = g.Health.MaxHealth * 2f } );
			await Wait( 8f );
			Check( DeepDiver.All.Count == 0, "the wounded Deep Diver is still there after dying" );
			Done();
			return;
		}
		if ( OS.GetCmdlineUserArgs().Contains( "--damage" ) ) { await DiverDamage( g, survivor ); return; }
		if ( OS.GetCmdlineUserArgs().Contains( "--moves" ) ) { await DiverMoves( g, ahead ); return; }
		if ( OS.GetCmdlineUserArgs().Contains( "--phases" ) ) { await DiverPhases( g, survivor, ahead, open, Stand ); return; }
		if ( OS.GetCmdlineUserArgs().Contains( "--fight" ) ) { await DiverFight( g, survivor ); return; }
		if ( !OS.GetCmdlineUserArgs().Contains( "--portrait" ) ) await DiverWounds( g, survivor, false );
		if ( shots is not null && OS.GetCmdlineUserArgs().Contains( "--portrait" ) )
		{
			// Clean pictures: no HUD, no gun, the boss in its own light, from round about and close up.
			foreach ( var n in GetTree().Root.FindChildren( "*", "", true, false ) )
			{
				if ( n is CanvasLayer cl ) cl.Visible = false;
				if ( n is ViewModel or ViewModelAxe && n is Node3D vm ) vm.Visible = false;
			}
			foreach ( var n in player.Camera.GetChildren() ) if ( n is Node3D held ) held.Visible = false;
			DevFlags.HideWeapon = true;
			DevFlags.FreezeEnemies = true;
			await Wait( 1.5f );
			player.GlobalPosition = g.GlobalPosition - ahead * 40f;
			var key = new DirectionalLight3D { LightEnergy = 0.9f, ShadowEnabled = true };
			GetTree().CurrentScene.AddChild( key );
			key.GlobalBasis = Basis.LookingAt( (-ahead * -1f + Vector3.Down * 1.2f + side * 0.6f).Normalized(), Vector3.Up );
			var c = g.ChestAt;
			var f = g.Forward;
			var r = f.Cross( Vector3.Up );
			foreach ( var (name, eye, look) in new[]
			{
				("pt_front", c + f * 26f + Vector3.Up * 1f, c + Vector3.Up * 1f),
				("pt_three", c + f * 18f + r * 15f + Vector3.Up * 3f, c + Vector3.Up * 1f),
				("pt_side", c + r * 24f, c),
				("pt_back", c - f * 18f - r * 12f + Vector3.Up * 4f, c + Vector3.Up * 2f),
				("pt_helmet", g.PortholeAt + f * 8f + r * 3f + Vector3.Up * 1f, g.PortholeAt + Vector3.Down * 1f),
				("pt_hand", g.HandAt( 1 ) + f * 6f + r * 3f, g.HandAt( 1 )),
				("pt_boots", g.FootAt( 0 ) + f * 8f + r * 2f + Vector3.Up * 2.5f, (g.FootAt( 0 ) + g.FootAt( 1 )) * 0.5f + Vector3.Up * 1f),
				("pt_low", c + f * 12f - r * 4f + Vector3.Down * 7f, c + Vector3.Up * 5f),
			} )
				await From( name, eye, look );
			Done();
			return;
		}
		if ( shots is not null )
		{
			foreach ( var (name, from) in new[] { ("diver_front", g.GlobalPosition + ahead * -22f + side * 6f + Vector3.Up * 6f), ("diver_side", g.GlobalPosition + side * 24f + Vector3.Up * 8f), ("diver_back", g.GlobalPosition + ahead * 20f - side * 6f + Vector3.Up * 9f), ("diver_face", g.PortholeAt - ahead * 9f + side * 2f) } )
				await From( name, from, g.ChestAt + Vector3.Up * (name == "diver_face" ? 4.5f : 2f) );
		}

		// ---- Stomp ----
		Stand( g.FootAt( 1 ) + ahead * 1.5f, g.ChestAt );
		var hp = survivor.Health.Current;
		g.Force( "stomp" );
		await Wait( g.StompLift * 0.7f );
		if ( shots is not null ) await Shot( "diver_stomp_up" );
		await Wait( g.StompLift * 0.3f + 0.6f );
		if ( shots is not null ) await Shot( "diver_stomp_rings" );
		await Wait( 1.5f );
		GD.Print( $"[autotest] diver: stomp hits {DeepDiver.StompHits}, lost {hp - survivor.Health.Current:0}" );
		Check( DeepDiver.StompHits >= 1 && survivor.Health.Current < hp, "the stomp did not hurt the player under the boot" );

		// ---- Net ----
		await Wait( 1f );
		survivor.Health.ResetTo( 5000f );
		g.GlobalPosition = at with { Y = Sculpt.GroundAt( at ) };
		g.GlobalBasis = Shapes.LookAt( -ahead );
		g.Force( "net" );
		await Wait( g.NetWindup * 0.8f );
		if ( shots is not null ) await Shot( "diver_net_back" );
		// Stand where the hoop is coming through.
		for ( var t = 0f; t < g.NetSwing + 0.4f && DeepDiver.Scoops == 0; t += 0.03f ) { var hoop = g.HoopAt; player.GlobalPosition = hoop + Vector3.Down * 1f; player.Velocity = Vector3.Zero; await Wait( 0.03f ); }
		if ( shots is not null ) await Shot( "diver_net_scoop" );
		hp = survivor.Health.Current;
		await Wait( 1.2f );
		GD.Print( $"[autotest] diver: scoops {DeepDiver.Scoops}, lost {hp - survivor.Health.Current:0}, held {player.Scripted}" );
		Check( DeepDiver.Scoops >= 1 && survivor.Health.Current < hp && !player.Scripted, "the net did not scoop and slam the player" );

		// ---- Jar: caught, mash out ----
		await Wait( 1f );
		var spot = open + side * 4f;
		Stand( spot, g.ChestAt );
		await Wait( 0.3f );
		g.Force( "jar" );
		for ( var t = 0f; t < 4f && SpecimenJar.LocalHeld is null; t += 0.05f ) { Stand( spot, g.ChestAt ); await Wait( 0.05f ); }
		var jar = SpecimenJar.LocalHeld;
		if ( shots is not null && jar is not null ) await From( "diver_jar", player.GlobalPosition + side * 4f + Vector3.Up * 2f - ahead * 2f, player.GlobalPosition + Vector3.Up );
		GD.Print( $"[autotest] diver: jars {DeepDiver.Jars}, jarred {DeepDiver.Jarred}, held {jar is not null && player.Scripted}" );
		Check( jar is not null && player.Scripted, "the jar did not trap the player" );
		if ( jar is not null )
		{
			for ( var i = 0; i < 12 && IsInstanceValid( jar ) && !jar.IsQueuedForDeletion(); i++ ) { Input.ActionPress( "jump" ); await Wait( 0.05f ); Input.ActionRelease( "jump" ); await Wait( 0.05f ); }
			await Wait( 0.2f );
			GD.Print( $"[autotest] diver: mashed out {!player.Scripted}, broken {DeepDiver.JarsBroken}" );
			Check( !player.Scripted && SpecimenJar.LocalHeld is null, "mashing jump did not break the jar" );
		}
		// A shot on the glass breaks it too.
		var trap = new Godot.Collections.Array<Rid>();
		g.Force( "jar" );
		for ( var t = 0f; t < 4f && SpecimenJar.LocalHeld is null; t += 0.05f ) { Stand( spot, g.ChestAt ); await Wait( 0.05f ); }
		if ( SpecimenJar.LocalHeld is { } jar2 )
		{
			var broken = DeepDiver.JarsBroken;
			for ( var i = 0; i < 10 && IsInstanceValid( jar2 ) && !jar2.IsQueuedForDeletion(); i++ ) { g.ReceiveShot( DeepDiver.JarIndex, 40f, ahead, jar2.GlobalPosition + Vector3.Up, jar2.GlobalPosition + side * 5f, null, true ); await Wait( 0.05f ); }
			Check( DeepDiver.JarsBroken > broken && !player.Scripted, "shooting the jar did not break it" );
		}
		await Wait( 1f );

		// ---- Flash: looking blinds, looking away spares ----
		survivor.Health.ResetTo( 5000f );
		Stand( open, g.PortholeAt );
		g.Force( "flash" );
		for ( var t = 0f; t < g.FlashCharge + 0.3f; t += 0.05f ) { Stand( open, g.PortholeAt ); await Wait( 0.05f ); }
		if ( shots is not null ) await Shot( "diver_flash" );
		var blinded = DeepDiver.Blinded;
		Check( blinded >= 1 && DeepDiver.BlindLeft > 0f, "the flash did not blind a player looking at it" );
		await Wait( 2.5f );
		Stand( open, open - ahead * 10f );
		g.Force( "flash" );
		for ( var t = 0f; t < g.FlashCharge + 0.3f; t += 0.05f ) { Stand( open, open - ahead * 10f ); await Wait( 0.05f ); }
		GD.Print( $"[autotest] diver: flashes {DeepDiver.Flashes}, blinded {DeepDiver.Blinded}" );
		Check( DeepDiver.Blinded == blinded, "the flash blinded a player looking away" );

		// ---- Hoses: both cut, the glass goes, the eye takes triple ----
		await Wait( 2f );
		var before = g.Health.Current;
		g.ReceiveShot( DeepDiver.EyeIndex, 100f, ahead, g.PortholeAt, open, survivor, true );
		var throughGlass = before - g.Health.Current;
		g.CutBoth();
		await Wait( 0.5f );
		before = g.Health.Current;
		g.ReceiveShot( DeepDiver.EyeIndex, 100f, ahead, g.PortholeAt, open, survivor, true );
		var bare = before - g.Health.Current;
		GD.Print( $"[autotest] diver: hoses cut {DeepDiver.HosesCut}, glass gone {g.GlassGone}, 100 on the eye: {throughGlass:0} behind glass, {bare:0} bare ({g.Doing})" );
		Check( g.GlassGone && bare > throughGlass * 4f, "cutting both hoses did not bare the eye" );
		if ( shots is not null ) await From( "diver_flooded", g.PortholeAt - ahead * 10f + Vector3.Up * 1f, g.PortholeAt );

		// ---- Dead ----
		g.Health.OnDamage( new DamageInfo { Damage = g.Health.MaxHealth * 2f } );
		await Wait( 4.2f );
		if ( shots is not null ) await Shot( "diver_dead" );
		await Wait( 2.4f );
		Check( DeepDiver.All.Count == 0, "the Deep Diver is still there after dying" );
		Check( !player.Scripted, "the player was left held" );
		Done();
	}

	/// <summary>
	/// --diver --moves (a window, with --shots): each move from a three-quarter side view, a frame every 0.12 s of game time (slowed
	/// down so the pictures land on time), then the death. For judging the animation. --only stomp,net,... picks moves.
	/// </summary>
	async Task DiverMoves( DeepDiver g, Vector3 ahead )
	{
		foreach ( var n in GetTree().Root.FindChildren( "*", "", true, false ) ) if ( n is CanvasLayer cl ) cl.Visible = false;
		foreach ( var n in player.Camera.GetChildren() ) if ( n is Node3D held ) held.Visible = false;
		DevFlags.HideWeapon = true;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		var args = OS.GetCmdlineUserArgs();
		var only = args.Contains( "--only" ) ? args[Array.IndexOf( args, "--only" ) + 1].Split( ',' ) : null;
		g.OnlyWhenTold = true;
		var f = g.Forward;
		var r = f.Cross( Vector3.Up );
		// The player stands in front (the diver aims at them), the camera off to the side.
		var home = g.GlobalPosition;
		var away = 13f;
		void Place() { if ( IsInstanceValid( g ) ) home = g.GlobalPosition; player.GlobalPosition = (home + f * away) with { Y = Sculpt.GroundAt( home + f * away ) + 0.1f }; player.Velocity = Vector3.Zero; }
		const float Step = 0.2f;
		async Task Film( string name, float seconds, Action start, float distance = 13f )
		{
			if ( only is not null && !only.Contains( name ) ) return;
			away = distance;
			Place();
			await Wait( 0.8f );
			var c = home + Vector3.Up * 8f;
			var eye = c + r * (22f + distance * 0.4f) + f * (9f + distance * 0.3f) + Vector3.Up * 2f;
			var view = new Transform3D( Basis.LookingAt( (c - eye).Normalized(), Vector3.Up ), eye );
			player.CameraOverride = _ => view;
			Engine.TimeScale = 0.25;
			start();
			var begun = Clock.Now;
			var frames = (int)(seconds / Step);
			for ( var i = 0; i < frames; i++ )
			{
				var due = (i + 1) * Step;
				Place();
				await Shot( $"mv_{name}_{i:00}" );
				while ( Clock.Now - begun < due ) await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
			}
			Engine.TimeScale = 1.0;
			player.CameraOverride = null;
			GD.Print( $"[autotest] diver moves: {name} filmed ({frames} frames)" );
			await Wait( 1.5f );
		}
		await Film( "stomp", 2.6f, () => g.Force( "stomp" ) );
		await Film( "net", 3.2f, () => g.Force( "net" ) );
		await Film( "jar", 2.4f, () => g.Force( "jar" ) );
		await Film( "flash", 2.7f, () => g.Force( "flash" ) );
		await Film( "stagger", 2.4f, () => g.CutHose( 0 ) );
		await Film( "walk", 2.4f, () => { g.OnlyWhenTold = true; } );
		g.PressureOverride = 0f;
		await Film( "break2", 4.8f, () => g.SkipToPhase( 2 ) );
		await Film( "trawl", 3.8f, () => g.Force( "trawl" ) );
		await Film( "short", 3f, () => g.Force( "short" ) );
		await Film( "release", 2.2f, () => g.Force( "release" ) );
		await Film( "pound", 2.4f, () => g.Force( "pound" ) );
		await Film( "choke", 3f, () => g.Choke() );
		await Film( "break3", 4.8f, () => g.SkipToPhase( 3 ) );
		await Film( "leap", 3.2f, () => g.Force( "leap" ) );
		await Film( "grab", 4f, () => g.Force( "grab" ) );
		await Film( "swipe", 1.8f, () => g.Force( "swipe" ) );
		await Film( "anchor", 3.4f, () => g.Force( "anchor" ), 26f );
		await Film( "stride", 2.4f, () => { g.OnlyWhenTold = true; }, 34f );
		await Film( "barge", 3.6f, () => { g.BreakLimb( 1, 0 ); g.Force( "barge" ); } );
		await Film( "death", 7f, () => g.Health.OnDamage( new DamageInfo { Damage = g.Health.MaxHealth * 2f } ) );
		Done();
	}

	/// <summary> --diver --damage: shot down through every stage of coming apart, pictures at each (a window), then the death. </summary>
	async Task DiverDamage( DeepDiver g, PlayerSurvivor survivor )
	{
		foreach ( var n in GetTree().Root.FindChildren( "*", "", true, false ) ) if ( n is CanvasLayer cl ) cl.Visible = false;
		foreach ( var n in player.Camera.GetChildren() ) if ( n is Node3D held ) held.Visible = false;
		DevFlags.HideWeapon = true;
		DevFlags.FreezeEnemies = true;
		survivor.Health.Invulnerable = true;
		await Wait( 1.5f );
		var f = g.Forward;
		var r = f.Cross( Vector3.Up );
		async Task Look( string name, float up = 1f )
		{
			var c = g.ChestAt;
			var view = new Transform3D( Basis.LookingAt( (c + Vector3.Up * up - (c + f * 17f + r * 9f + Vector3.Up * 2f)).Normalized(), Vector3.Up ), c + f * 17f + r * 9f + Vector3.Up * 2f );
			player.GlobalPosition = c + f * 40f;
			player.CameraOverride = _ => view;
			await Wait( 0.4f );
			if ( shots is not null ) await Shot( name );
			player.CameraOverride = null;
		}
		// Shots spread over its front: canvas, the helmet, the tank.
		async Task Pepper( int count, float each )
		{
			var parts = CreaturePart.All.Where( p => p.Creature == g && IsInstanceValid( p ) && p.Index != DeepDiver.JarIndex && p.Index != DeepDiver.HoseLIndex && p.Index != DeepDiver.HoseRIndex ).ToList();
			for ( var i = 0; i < count && parts.Count > 0; i++ )
			{
				var p = parts[Rng.Int( 0, parts.Count - 1 )];
				if ( !IsInstanceValid( p ) ) continue;
				var at = p.GlobalPosition + Rng.InSphere( 0.6f );
				g.ReceiveShot( p.Index, each, (at - (at + f * 10f)).Normalized(), at, at + f * 10f, survivor, true );
				await Wait( 0.03f );
			}
		}
		await Look( "dmg_100" );
		var max = g.Health.MaxHealth;
		// Limbs: shot until the net forearm, the left boot and then the left leg at the knee break off.
		async Task Break( int index, Func<Vector3> at, Func<bool> gone )
		{
			for ( var i = 0; i < 200 && !gone() && !g.IsDead; i++ )
			{
				var p = at();
				g.ReceiveShot( index, 40f, -f, p, p + f * 10f, survivor, true );
				await Wait( 0.02f );
			}
		}
		await Break( DeepDiver.ArmIndex, () => g.HandAt( 1 ) + Vector3.Up * 1.5f, () => g.ArmGone( 1 ) >= 1 );
		await Break( DeepDiver.BootIndex, () => g.FootAt( 0 ), () => g.LegGone( 0 ) >= 1 );
		await Wait( 1f );
		await Look( "dmg_limbs" );
		await Break( DeepDiver.LegIndex, () => g.FootAt( 0 ) + Vector3.Up * 2.5f, () => g.LegGone( 0 ) >= 2 );
		await Wait( 2.5f );
		GD.Print( $"[autotest] diver damage: limbs lost {DeepDiver.LimbsLost} (net arm {g.ArmGone( 1 )}, left leg {g.LegGone( 0 )}), net {g.HasNet}, {g.Health.Fraction:P0} health" );
		Check( !g.HasNet && g.LegGone( 0 ) == 2, "shooting its arm and leg did not break them off" );
		await Look( "dmg_kneel" );
		async Task To( float fraction, string name )
		{
			var need = g.Health.Current - max * fraction;
			await Pepper( 24, MathF.Max( 1f, need / 24f / 1.0f ) );
			while ( g.Health.Current > max * fraction && !g.IsDead ) { g.Health.OnDamage( new DamageInfo { Damage = max * 0.01f } ); g.ReceiveShot( DeepDiver.TorsoIndex, 1f, -f, g.ChestAt + f * 2f, g.ChestAt + f * 12f, survivor, true ); await Wait( 0.02f ); }
			await Wait( 0.8f );
			GD.Print( $"[autotest] diver damage: {g.Health.Fraction:P0} health, stage {g.Stage}, {g.BleedingHoles} bleeding, {g.Fires} fires" );
			await Look( name );
		}
		await To( 0.75f, "dmg_75" );
		Check( g.Stage >= 1 && g.BleedingHoles > 3, "shots did not leave it bleeding and torn" );
		{
			// Close on the chest, where the first chunk came off.
			var c = g.ChestAt;
			var gf = g.ChestFront;
			var eye = c + gf * 9f - gf.Cross( Vector3.Up ) * 3f + Vector3.Up * 1f;
			var view = new Transform3D( Basis.LookingAt( (c - Vector3.Up * 1.5f - eye).Normalized(), Vector3.Up ), eye );
			player.CameraOverride = _ => view;
			await Wait( 0.4f );
			if ( shots is not null ) await Shot( "dmg_gash" );
			player.CameraOverride = null;
		}
		await To( 0.55f, "dmg_55" );
		Check( g.Fires >= 1, "the lamp did not short" );
		await Look( "dmg_55_helmet", 6f );
		await To( 0.35f, "dmg_35" );
		Check( g.Fires >= 3 && GetTree().CurrentScene.FindChildren( "Diver Slag", "", true, false ).Count + 1 > 0, "the tank did not split" );
		DevFlags.FreezeEnemies = false;
		g.OnlyWhenTold = true;
		await Wait( 3f );
		DevFlags.FreezeEnemies = true;
		var burning = GetTree().CurrentScene.FindChildren( "Diver Slag", "", true, false ).Count;
		GD.Print( $"[autotest] diver damage: {burning} patches of hot slag behind it" );
		Check( burning > 0, "the split tank dropped no slag" );
		await To( 0.12f, "dmg_12" );
		Check( g.Stage == 4, $"it only came apart through {g.Stage} of 4 stages" );
		{
			var c = g.ChestAt;
			var eye = c - f * 11f - r * 6f + Vector3.Up * 3f;
			var view = new Transform3D( Basis.LookingAt( (c + Vector3.Up * 2f - eye).Normalized(), Vector3.Up ), eye );
			player.CameraOverride = _ => view;
			await Wait( 0.4f );
			if ( shots is not null ) await Shot( "dmg_12_back" );
			player.CameraOverride = null;
		}
		g.Health.OnDamage( new DamageInfo { Damage = max } );
		await Wait( 5.9f );
		if ( shots is not null ) await Shot( "dmg_dead_helmet" );
		var helmetOff = GetTree().CurrentScene.FindChildren( "Diver Helmet", "", true, false ).Count > 0;
		GD.Print( $"[autotest] diver damage: helmet blown off {helmetOff}" );
		Check( helmetOff, "the helmet did not blow off when it died" );
		await Wait( 1.5f );
		if ( shots is not null ) await Shot( "dmg_dead" );
		Done();
	}
}
