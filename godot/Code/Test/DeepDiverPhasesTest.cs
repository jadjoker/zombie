using Godot;

/// <summary>
/// --diver --phases: the Deep Diver's fight in phases. The chest panel cracks and leaks air; at 70% it breaks (the tank splits,
/// geysers burst and launch a player, an air line comes down and plugs in); shot hard at rest it guards the coupling with a
/// hand; the coupling shot through, the line whips away and it suffocates (taking more damage), then the line comes back; at
/// 40% it breaks again (the glass goes, the line is torn away); each later move runs (trawl, short, release, leap, grab,
/// pound, barge) and a grab can be mashed out of; then the limbs: no net arm, no net moves; no left hand, no jars or grabs;
/// a boot gone, it stomps with the other.
/// --diver --fight: a simulated fight against a bot that shoots like a fair player (a rifle's worth, at 55%, picking weak
/// spots when they are open), the boss free to choose; logs how long each phase took, the moves it chose and the windows.
/// </summary>
public partial class AutoTest
{
	IEnumerable<CreaturePart> DiverParts( DeepDiver g, int index ) => CreaturePart.All.Where( p => IsInstanceValid( p ) && p.Creature == g && p.Index == index );

	/// <summary> A shot into a part of the diver at its hit sphere (or a fallback spot). </summary>
	void ShootDiver( DeepDiver g, int index, float damage, PlayerSurvivor who, Vector3? fallback = null )
	{
		var part = DiverParts( g, index ).FirstOrDefault();
		var at = part?.GlobalPosition ?? fallback ?? g.ChestAt;
		var from = who?.RealPosition + Vector3.Up * 1.5f ?? at + g.Forward * 12f;
		g.ReceiveShot( index, damage, (at - from).Normalized(), at, from, who, true );
	}

	async Task DiverPhases( DeepDiver g, PlayerSurvivor survivor, Vector3 ahead, Vector3 open, Action<Vector3, Vector3> stand )
	{
		survivor.Health.ResetTo( 50000f );
		g.OnlyWhenTold = true;
		g.PressureOverride = 0.5f;
		var max = g.Health.MaxHealth;
		// Pictures from off to the side, framing the diver and the player.
		Transform3D Side()
		{
			if ( !IsInstanceValid( g ) ) return player.Camera.GlobalTransform;
			var mid = (g.GlobalPosition + player.GlobalPosition) * 0.5f + Vector3.Up * 7f;
			var across = (player.GlobalPosition - g.GlobalPosition).Flat().SafeNormal();
			if ( across == Vector3.Zero ) across = g.Forward;
			var eye = mid + Vector3.Up.Cross( across ) * 34f - across * 6f + Vector3.Up * 6f;
			return new Transform3D( Basis.LookingAt( (mid - eye).Normalized(), Vector3.Up ), eye );
		}
		if ( shots is not null )
		{
			foreach ( var n in player.Camera.GetChildren() ) if ( n is Node3D held ) held.Visible = false;
			DevFlags.HideWeapon = true;
			player.CameraOverride = _ => Side();
		}
		async Task From( string name, Vector3 eye, Vector3 look )
		{
			var view = new Transform3D( Basis.LookingAt( (look - eye).Normalized(), Vector3.Up ), eye );
			player.CameraOverride = _ => view;
			await Wait( 0.15f );
			await Shot( name );
			player.CameraOverride = _ => Side();
		}

		// ---- Phase 1: the panel ----
		Check( g.Phase == 1 && g.Air > 0.99f, $"it began in phase {g.Phase} with air {g.Air:0.00}" );
		for ( var i = 0; i < 150 && !g.PanelCracked; i++ ) { ShootDiver( g, DeepDiver.PanelIndex, 30f, survivor ); await Wait( 0.05f ); }
		await Wait( 2f );
		GD.Print( $"[autotest] diver phases: panel cracked {g.PanelCracked}, air {g.Air:0.000}" );
		Check( g.PanelCracked && g.Air < 0.99f, "the chest panel did not crack and leak" );
		if ( shots is not null ) { await Wait( 0.3f ); await Shot( "ph_panel" ); }

		// ---- Break into phase 2 ----
		g.Health.OnDamage( new DamageInfo { Damage = g.Health.Current - max * 0.69f } );
		ShootDiver( g, DeepDiver.TorsoIndex, 1f, survivor );
		for ( var t = 0f; t < 1f && g.Doing != DeepDiver.Act.Break; t += 0.05f ) await Wait( 0.05f );
		Check( g.Doing == DeepDiver.Act.Break && g.Phase == 2, $"no break at 70% ({g.Doing}, phase {g.Phase})" );
		await Wait( g.BreakHit + 0.4f );
		if ( shots is not null ) await Shot( "ph_break2" );
		var beforeBreakHit = g.Health.Current;
		ShootDiver( g, DeepDiver.TorsoIndex, 100f, survivor );
		var breakHit = beforeBreakHit - g.Health.Current;
		for ( var t = 0f; t < 8f && !g.LineOn; t += 0.1f ) await Wait( 0.1f );
		GD.Print( $"[autotest] diver phases: tank split {g.TankSplit}, line {g.LineState} on {g.LineOn}, 100 in the break took {breakHit:0}" );
		Check( g.TankSplit && g.LineOn, "the break did not split the tank and plug in the air line" );
		Check( breakHit > 140f, "the break was no damage window" );
		if ( shots is not null ) { await Wait( 0.5f ); await Shot( "ph_line" ); }

		// Geysers: one under the player throws them up.
		stand( open, g.ChestAt );
		await Wait( 0.3f );
		var launches = DeepDiver.GeyserLaunches;
		DiverGeyser.Spawn( GetTree().CurrentScene, player.GlobalPosition, g, true, 0f );
		var y0 = player.GlobalPosition.Y;
		var top = y0;
		for ( var t = 0f; t < DiverGeyser.Warn + 1.2f; t += 0.05f ) { await Wait( 0.05f ); top = MathF.Max( top, player.GlobalPosition.Y ); if ( shots is not null && MathF.Abs( t - DiverGeyser.Warn - 0.2f ) < 0.03f ) await Shot( "ph_geyser" ); }
		GD.Print( $"[autotest] diver phases: geyser launched {DeepDiver.GeyserLaunches - launches}, up {top - y0:0.0} m; geysers on their own {DeepDiver.Geysers}" );
		Check( DeepDiver.GeyserLaunches > launches && top - y0 > 2f, "a geyser did not launch the player" );

		// ---- Guard: shot hard in the coupling while it rests, it covers it ----
		await Wait( 1f );
		for ( var i = 0; i < 12 && g.GuardIndex < 0; i++ ) { ShootDiver( g, DeepDiver.CouplingIndex, 25f, survivor ); await Wait( 0.05f ); }
		var beforeGuard = g.Health.Current;
		ShootDiver( g, DeepDiver.CouplingIndex, 100f, survivor );
		var guarded = beforeGuard - g.Health.Current;
		GD.Print( $"[autotest] diver phases: guarding {g.GuardIndex} (coupling {DeepDiver.CouplingIndex}), 100 into it took {guarded:0}" );
		Check( g.GuardIndex == DeepDiver.CouplingIndex && guarded < 60f, "it did not cover the coupling it was being shot in" );
		await Wait( 0.4f );
		if ( shots is not null ) await From( "ph_guard", g.CouplingAt + g.Forward * -14f + Vector3.Up * 2f + g.GlobalBasis.X * 5f, g.CouplingAt );
		for ( var t = 0f; t < 4f && g.GuardIndex >= 0; t += 0.1f ) await Wait( 0.1f );

		// ---- The line cut: it suffocates, takes more, and the line comes back ----
		for ( var i = 0; i < 60 && g.LineOn; i++ ) { ShootDiver( g, DeepDiver.CouplingIndex, 40f, survivor ); await Wait( 0.03f ); }
		var cutAt = Clock.Now;
		GD.Print( $"[autotest] diver phases: line cut {DeepDiver.LinesCut}, frantic {g.Frantic}" );
		Check( !g.LineOn && g.Frantic, "shooting the coupling did not cut the line" );
		if ( shots is not null ) { await Wait( 0.4f ); await Shot( "ph_cut" ); }
		for ( var t = 0f; t < 20f && g.Doing != DeepDiver.Act.Suffocate; t += 0.1f ) await Wait( 0.1f );
		var took = Clock.Now - cutAt;
		Check( g.Doing == DeepDiver.Act.Suffocate, "it never suffocated after the line was cut" );
		await Wait( 1.5f );
		if ( shots is not null ) await Shot( "ph_choke" );
		var beforeChoke = g.Health.Current;
		ShootDiver( g, DeepDiver.TorsoIndex, 100f, survivor );
		var choked = beforeChoke - g.Health.Current;
		GD.Print( $"[autotest] diver phases: suffocated {took:0.0} s after the cut, 100 while choking took {choked:0}" );
		Check( choked > 140f, "suffocating was no damage window" );
		for ( var t = 0f; t < 14f && !g.LineOn; t += 0.1f ) await Wait( 0.1f );
		GD.Print( $"[autotest] diver phases: line back {g.LineOn}, air {g.Air:0.00}" );
		Check( g.LineOn && g.Air > 0.35f, "the line did not come back after it choked" );

		// ---- The moves of phase 2 ----
		async Task Run( string move, float limit = 7f )
		{
			stand( g.GlobalPosition + g.Forward * 13f, g.ChestAt );
			await Wait( 0.2f );
			g.Force( move );
			var frame = 0;
			for ( var t = 0f; t < limit && g.Doing != DeepDiver.Act.Walk; t += 0.05f )
			{
				await Wait( 0.05f );
				if ( shots is not null && frame < 4 && t > 0.6f + frame * 0.7f ) { await Shot( $"ph_{move}_{frame}" ); frame++; }
			}
			Check( g.Doing == DeepDiver.Act.Walk, $"{move} never finished ({g.Doing})" );
			await Wait( 0.6f );
		}
		survivor.Health.ResetTo( 50000f );
		// No random geysers under the player while each move is checked.
		g.HoldGeysers( 9999f );
		foreach ( var gy in DiverGeyser.All.ToList() ) gy.QueueFree();
		var hp = survivor.Health.Current;
		var hoopNear = 99f; var hoopLow = 99f;
		stand( g.GlobalPosition + g.Forward * 13f, g.ChestAt );
		await Wait( 0.2f );
		g.Force( "trawl" );
		for ( var t = 0f; t < 5f && g.Doing == DeepDiver.Act.Trawl; t += 0.05f )
		{
			await Wait( 0.05f );
			if ( g.SinceAct > g.TrawlWindup && g.SinceAct < g.TrawlWindup + g.TrawlSwing ) { hoopNear = MathF.Min( hoopNear, (g.HoopAt - g.GlobalPosition).Flat().Length() ); hoopLow = MathF.Min( hoopLow, g.HoopAt.Y - g.GlobalPosition.Y ); }
			if ( shots is not null && MathF.Abs( g.SinceAct - g.TrawlWindup - g.TrawlSwing * 0.5f ) < 0.03f ) await Shot( "ph_trawl" );
		}
		GD.Print( $"[autotest] diver phases: trawl hoop {hoopNear:0.0} m out, {hoopLow:0.0} m up at its lowest" );
		await Wait( 1.2f );
		GD.Print( $"[autotest] diver phases: trawl {DeepDiver.Trawls}, hit {DeepDiver.TrawlHits}, lost {hp - survivor.Health.Current:0}" );
		Check( DeepDiver.TrawlHits > 0, "the trawl did not catch a player standing in front" );
		hp = survivor.Health.Current;
		await Run( "short" );
		GD.Print( $"[autotest] diver phases: short {DeepDiver.Shorts}, hit {DeepDiver.ShortHits}" );
		Check( DeepDiver.ShortHits > 0, "the short circuit did not hit a player standing on a line" );
		g.PressureOverride = 0.9f;
		await Run( "release" );
		GD.Print( $"[autotest] diver phases: released {DeepDiver.AddsSpawned} adds" );
		Check( DeepDiver.AddsSpawned > 0, "the specimen release let nothing out" );
		g.PressureOverride = 0.5f;
		await Run( "pound" );
		Check( DeepDiver.Pounds > 0, "no ground pound" );
		await Run( "swipe" );
		GD.Print( $"[autotest] diver phases: swipes {DeepDiver.Swipes}, hit {DeepDiver.SwipeHits}" );
		Check( DeepDiver.SwipeHits > 0, "the swipe did not hit a player close in front (it should step in)" );

		// The anchor: thrown at a player far off, reeled in, then a swipe.
		stand( g.GlobalPosition + g.Forward * 30f, g.ChestAt );
		await Wait( 0.3f );
		var hooks = DeepDiver.AnchorHooks;
		var swipes = DeepDiver.Swipes;
		g.Force( "anchor" );
		var reeled = 99f;
		for ( var t = 0f; t < 6f && (g.Doing is DeepDiver.Act.Anchor or DeepDiver.Act.Swipe); t += 0.05f )
		{
			await Wait( 0.05f );
			if ( g.Hooking ) reeled = MathF.Min( reeled, (player.GlobalPosition - g.GlobalPosition).Flat().Length() );
			if ( shots is not null && g.Doing == DeepDiver.Act.Anchor && MathF.Abs( g.SinceAct - 1.1f ) < 0.03f ) await Shot( "ph_anchor" );
		}
		GD.Print( $"[autotest] diver phases: anchors {DeepDiver.Anchors}, closest {g.AnchorMissBy:0.0} m, last {g.LastPick}, anchor hooked {DeepDiver.AnchorHooks - hooks}, reeled to {reeled:0.0} m, swiped after {DeepDiver.Swipes - swipes}, held {player.Scripted}" );
		Check( DeepDiver.AnchorHooks > hooks && reeled < 10f, "the anchor did not hook and reel in a player 30 m off" );
		Check( DeepDiver.Swipes > swipes && !player.Scripted, "after the reel it did not swipe, or left the player held" );

		// Walk away and it comes after you in a fast stride.
		g.OnlyWhenTold = true;
		stand( g.GlobalPosition - g.Forward * 45f, g.ChestAt );
		await Wait( 0.5f );
		var gap0 = (player.GlobalPosition - g.GlobalPosition).Flat().Length();
		var topStride = 0f;
		for ( var t = 0f; t < 3f; t += 0.1f ) { await Wait( 0.1f ); topStride = MathF.Max( topStride, g.Striding ); }
		var gap1 = (player.GlobalPosition - g.GlobalPosition).Flat().Length();
		GD.Print( $"[autotest] diver phases: chase closed {gap0 - gap1:0.0} m in 3 s, stride {topStride:0.00}" );
		Check( topStride > 0.8f && gap0 - gap1 > 14f, "it did not stride after a player who walked off" );

		// ---- Break into phase 3 ----
		g.Health.OnDamage( new DamageInfo { Damage = g.Health.Current - max * 0.39f } );
		ShootDiver( g, DeepDiver.TorsoIndex, 1f, survivor );
		for ( var t = 0f; t < 1f && g.Doing != DeepDiver.Act.Break; t += 0.05f ) await Wait( 0.05f );
		Check( g.Phase == 3, "no break at 40%" );
		await Wait( g.BreakHit + 0.3f );
		if ( shots is not null ) await Shot( "ph_break3" );
		for ( var t = 0f; t < 6f && g.Doing == DeepDiver.Act.Break; t += 0.1f ) await Wait( 0.1f );
		GD.Print( $"[autotest] diver phases: phase {g.Phase}, glass gone {g.GlassGone}, line gone {g.LineGone}" );
		Check( g.GlassGone && g.LineGone && !g.LineOn, "the second break did not bare the eye and tear the line away" );

		var landings = DeepDiver.LeapHops;
		g.PressureOverride = 0.9f;
		await Run( "leap", 14f );
		GD.Print( $"[autotest] diver phases: leaps {DeepDiver.Leaps}, extra hops {DeepDiver.LeapHops - landings}, landing hits {DeepDiver.LeapHits}" );
		Check( DeepDiver.LeapHops > landings, "a cruising team did not get a chain of leaps" );

		// The grab: caught, lifted, mashed out of.
		g.PressureOverride = 0.5f;
		stand( g.GlobalPosition + g.Forward * 7f, g.ChestAt );
		await Wait( 0.2f );
		g.Force( "grab" );
		for ( var t = 0f; t < 2.5f && g.Grabbing is null; t += 0.05f ) { stand( g.GlobalPosition + g.Forward * 7f, g.ChestAt ); await Wait( 0.05f ); }
		GD.Print( $"[autotest] diver phases: the hand closed {g.GrabMissBy:0.0} m from the player" );
		Check( g.Grabbing == survivor && player.Scripted, "the grab did not catch the player in front" );
		await Wait( 1f );
		if ( shots is not null ) { await Shot( "ph_grab" ); await From( "ph_grab_side", player.GlobalPosition + g.GlobalBasis.X * 10f + Vector3.Up * 1f, player.GlobalPosition ); }
		var lifted = player.GlobalPosition.Y - g.GlobalPosition.Y;
		for ( var i = 0; i < 14 && g.Grabbing is not null; i++ ) { Input.ActionPress( "jump" ); await Wait( 0.05f ); Input.ActionRelease( "jump" ); await Wait( 0.05f ); }
		await Wait( 0.3f );
		GD.Print( $"[autotest] diver phases: grabbed {DeepDiver.Grabbed}, lifted {lifted:0.0} m, escaped {DeepDiver.GrabEscapes}, held {player.Scripted}" );
		Check( lifted > 8f, "the grab did not lift the player up to its eye" );
		Check( DeepDiver.GrabEscapes > 0 && !player.Scripted, "mashing jump did not break the grab" );
		for ( var t = 0f; t < 4f && g.Doing != DeepDiver.Act.Walk; t += 0.1f ) await Wait( 0.1f );
		// And teammates shooting the hand.
		g.Force( "grab" );
		for ( var t = 0f; t < 2.5f && g.Grabbing is null; t += 0.05f ) { stand( g.GlobalPosition + g.Forward * 7f, g.ChestAt ); await Wait( 0.05f ); }
		var escapes = DeepDiver.GrabEscapes;
		for ( var i = 0; i < 40 && g.Grabbing is not null; i++ ) { g.ReceiveShot( DeepDiver.ArmIndex, 20f, g.Forward, g.HandAt( 0 ), g.HandAt( 0 ) + g.Forward * 10f, null, true ); await Wait( 0.05f ); }
		Check( DeepDiver.GrabEscapes > escapes && !player.Scripted, "shooting the hand did not free the player" );
		await Wait( 3.5f );

		// Phase 3 drowns: it suffocates on its own.
		var choked3 = DeepDiver.Suffocations;
		for ( var t = 0f; t < 45f && DeepDiver.Suffocations == choked3; t += 0.2f ) await Wait( 0.2f );
		GD.Print( $"[autotest] diver phases: drowning, choked again {DeepDiver.Suffocations > choked3}" );
		Check( DeepDiver.Suffocations > choked3, "the drowning man never choked in phase 3" );
		for ( var t = 0f; t < 8f && g.Doing == DeepDiver.Act.Suffocate; t += 0.1f ) await Wait( 0.1f );

		// ---- Limbs change what it can do ----
		g.BreakLimb( 1, 0 );
		var picks = new List<string>();
		for ( var i = 0; i < 60; i++ ) picks.Add( g.PickFor( survivor ) );
		g.BreakLimb( 0, 0 );
		var picks2 = new List<string>();
		for ( var i = 0; i < 60; i++ ) picks2.Add( g.PickFor( survivor ) );
		GD.Print( $"[autotest] diver phases: no net arm: {string.Join( ",", picks.GroupBy( x => x ).Select( x => $"{x.Key} {x.Count()}" ) )}; no hands: {string.Join( ",", picks2.GroupBy( x => x ).Select( x => $"{x.Key} {x.Count()}" ) )}" );
		Check( !picks.Contains( "net" ) && !picks.Contains( "trawl" ), "with no net arm it still picked net moves" );
		Check( !picks2.Contains( "jar" ) && !picks2.Contains( "grab" ), "with no left hand it still picked jars or grabs" );
		Check( picks.Distinct().Count() >= 3, "with no net arm it had fewer than three moves" );
		await Run( "net" );
		Check( DeepDiver.Barges > 0, "asked for the net with no net arm, it did not barge" );
		g.BreakLimb( 1, 2 );
		await Run( "stomp" );
		GD.Print( $"[autotest] diver phases: right boot gone, stomped {DeepDiver.Stomps} (boot {g.LegGone( 1 )})" );

		// Dead in phase 3, limbs gone and the pieces long settled (playtest: it shook on the sand and never burst).
		g.BreakLimb( 0, 2 );
		await Wait( 30f );   // (past the gib lifetime: the shin is gone)
		g.Health.OnDamage( new DamageInfo { Damage = g.Health.MaxHealth * 2f } );
		for ( var t = 0f; t < 9f && DeepDiver.All.Count > 0; t += 0.1f ) await Wait( 0.1f );
		Check( DeepDiver.All.Count == 0, "dead in phase 3 with limbs gone, it never burst" );
		Done();
	}

	async Task DiverFight( DeepDiver g, PlayerSurvivor survivor )
	{
		var args = OS.GetCmdlineUserArgs();
		var speed = args.Contains( "--speed" ) ? float.Parse( args[Array.IndexOf( args, "--speed" ) + 1] ) : 3f;
		var dps = args.Contains( "--dps" ) ? float.Parse( args[Array.IndexOf( args, "--dps" ) + 1] ) : 270f * 0.55f;
		g.Health.ResetTo( WaveDirector.Current.DiverHealth );
		survivor.Health.ResetTo( 100000f );
		g.OnlyWhenTold = false;
		DeepDiver.Picks.Clear();
		var start = Clock.Now;
		double p2 = 0, p3 = 0;
		var spin = 0f;
		var radius = 14f;
		var choice = DeepDiver.TorsoIndex;
		var choiceFor = 0f;
		Engine.TimeScale = speed;
		const float Tick = 0.1f;
		// Which attacks landed on the bot (each attack counted once, by its number).
		var landed = new Dictionary<string, HashSet<int>>();
		var farFor = 0f;
		var spent = new Dictionary<DeepDiver.Act, float>();
		survivor.Health.Damaged += hit =>
		{
			if ( !IsInstanceValid( g ) || g.IsDead ) return;
			var move = g.LastPick ?? "?";
			if ( !landed.TryGetValue( move, out var set ) ) landed[move] = set = new HashSet<int>();
			set.Add( DeepDiver.Picks.Values.Sum() );
		};
		while ( IsInstanceValid( g ) && !g.IsDead && Clock.Now - start < 600 )
		{
			// The bot moves round it, now near, now far.
			// Strafing round it at a running pace, as players do.
			spin += Tick * 6f / radius;
			if ( Rng.Float() < 0.01f ) radius = Rng.Float( 8f, 32f );
			if ( radius > 22f ) farFor += Tick;
			spent[g.Doing] = spent.GetValueOrDefault( g.Doing ) + Tick;
			var home = g.GlobalPosition + new Vector3( MathF.Cos( spin ), 0f, MathF.Sin( spin ) ) * radius;
			if ( !player.Scripted ) { player.GlobalPosition = Sculpt.InBounds( home ) with { Y = Sculpt.GroundAt( home ) + 0.1f }; player.Velocity = new Vector3( -MathF.Sin( spin ), 0f, MathF.Cos( spin ) ) * 6f; }
			else if ( Rng.Float() < 0.3f ) { Input.ActionPress( "jump" ); await Wait( 0.02f ); Input.ActionRelease( "jump" ); }
			// It picks a spot as a decent player would, and keeps on it a while.
			choiceFor -= Tick;
			if ( choiceFor <= 0f )
			{
				choiceFor = Rng.Float( 1f, 3f );
				choice = DeepDiver.TorsoIndex;
				if ( g.LineOn && Rng.Float() < 0.7f ) choice = DeepDiver.CouplingIndex;
				else if ( g.GlassGone && Rng.Float() < 0.5f ) choice = DeepDiver.EyeIndex;
				else if ( (!g.HoseCut( 0 ) || !g.HoseCut( 1 )) && Rng.Float() < 0.35f ) choice = !g.HoseCut( 0 ) ? DeepDiver.HoseLIndex : DeepDiver.HoseRIndex;
				else if ( !g.PanelCracked && Rng.Float() < 0.25f ) choice = DeepDiver.PanelIndex;
				else if ( Rng.Float() < 0.3f ) choice = DeepDiver.ArmIndex;
				if ( g.Grabbing is not null ) choice = DeepDiver.ArmIndex;
			}
			var index = choice == g.GuardIndex ? DeepDiver.TorsoIndex : choice;
			if ( !DiverParts( g, index ).Any() ) index = DeepDiver.TorsoIndex;
			// Small spots are harder to hit.
			var hit = index is DeepDiver.EyeIndex or DeepDiver.HoseLIndex or DeepDiver.HoseRIndex ? 0.6f : 1f;
			ShootDiver( g, index, dps * Tick * hit, survivor );
			if ( p2 == 0 && g.Phase >= 2 ) p2 = Clock.Now - start;
			if ( p3 == 0 && g.Phase >= 3 ) p3 = Clock.Now - start;
			await Wait( Tick );
		}
		Engine.TimeScale = 1.0;
		var total = Clock.Now - start;
		var picks = DeepDiver.Picks;
		var count = picks.Values.Sum();
		GD.Print( $"[autotest] diver fight: {total:0} s (phase 1 {p2:0}, phase 2 {p3 - p2:0}, phase 3 {total - p3:0}), dps {dps:0}, pressure at the end {g.Pressure:0.00}" );
		GD.Print( $"[autotest] diver fight: moves {string.Join( ", ", picks.OrderByDescending( x => x.Value ).Select( x => $"{x.Key} {x.Value} (hit {(landed.TryGetValue( x.Key, out var l ) ? l.Count : 0)})" ) )}" );
		var hits = landed.Values.Sum( x => x.Count );
		GD.Print( $"[autotest] diver fight: {count} attacks, one every {total / MathF.Max( 1, count ):0.0} s, {hits} landed ({100f * hits / MathF.Max( 1, count ):0}%), bot far off for {farFor:0} s" );
		GD.Print( $"[autotest] diver fight: time in {string.Join( ", ", spent.OrderByDescending( x => x.Value ).Select( x => $"{x.Key} {x.Value:0}" ) )}" );
		GD.Print( $"[autotest] diver fight: suffocations {DeepDiver.Suffocations}, lines cut {DeepDiver.LinesCut}, guards {DeepDiver.Guards}, combos {DeepDiver.Combos}, geysers {DeepDiver.Geysers}, adds {DeepDiver.AddsSpawned}, grabs {DeepDiver.Grabbed}, limbs lost {DeepDiver.LimbsLost} (arms {g.ArmGone( 0 )}/{g.ArmGone( 1 )}, legs {g.LegGone( 0 )}/{g.LegGone( 1 )})" );
		Check( g.IsDead || !IsInstanceValid( g ), "the simulated fight did not end in ten minutes" );
		Check( total is > 150 and < 330, $"the fight took {total:0} s, not about three to four minutes" );
		Check( p2 > 25 && p3 - p2 > 25 && total - p3 > 25, "a phase went by in under 25 s" );
		Check( picks.Count >= 7, $"it only used {picks.Count} different moves" );
		Check( count > 0 && picks.Values.Max() <= count * 0.35f, "one move made up over a third of its attacks" );
		// Dead after a real fight, still being shot (playtest: it shook on the sand and never burst).
		for ( var t = 0f; t < 9f && IsInstanceValid( g ) && DeepDiver.All.Count > 0; t += Tick ) { ShootDiver( g, DeepDiver.TorsoIndex, dps * Tick, survivor ); await Wait( Tick ); }
		GD.Print( $"[autotest] diver fight: dead for {(IsInstanceValid( g ) ? g.DeadFor : -1f):0.0} s, left {DeepDiver.All.Count}" );
		Check( DeepDiver.All.Count == 0, "after the fight it died but never burst" );
		Done();
	}
}
