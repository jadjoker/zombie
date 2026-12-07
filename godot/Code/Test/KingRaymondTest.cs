using Godot;

/// <summary>
/// King R. Rockefeller IV (--kingray, issue #64), on the wreck site: he must be wave 15's boss (not MC-51) with his
/// health, wear his crown, and land his attacks on a player standing still: the Flint Flick (a fireball that burns), the
/// nose dive (half damage while diving, a shockwave and a ring of oil on landing), the carpet bomb (marks that follow and
/// lock, then oil drums that spill), the oil seep ambush (under the sand with only his crown and eyes showing, a seep, then
/// he bursts up and launches the player), the shock rings (warning rings first; a player on the ground is hit, one in the
/// air jumps them; the rings light oil) and Spill and Spark (a line of oil, then a flick lights it). At half health he
/// breaks into phase 2, Crude Awakening: the crown cracks (bonus damage) and comes off, his belly spills, a burning ring
/// creeps in, he does Oil Rain and Calls the Slicks (2 at most), carpet bombs in 4 rows and sends his rings in pairs.
/// Burning puddles stay under their caps. No part of him may go into the ground except while buried, and he comes apart
/// when he dies, leaving nothing behind. With --shots (a window), pictures of him and of each attack.
/// </summary>
public partial class AutoTest
{
	async Task KingRaymondTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var d = WaveDirector.Current;
		d.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		var level = GetTree().CurrentScene as Node3D;
		AreaTwo.Go( level, player );
		await Wait( 1f );
		Check( SeaTerrain.Area == 2, "did not get to the wreck site" );
		await WaitForNav();
		var (open, yaw) = OpenLane( 22f );
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		player.EyeAngles = new Angles( 0f, yaw, 0f );
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		var side = new Vector3( -ahead.Z, 0f, ahead.X );

		// Wave 15 is his (the others keep theirs).
		var waveWas = d.Wave;
		d.Wave = 15; var on15 = d.BossKind;
		d.Wave = 10; var on10 = d.BossKind;
		d.Wave = 20; var on20 = d.BossKind;
		d.Wave = waveWas;
		Check( on15 == WaveDirector.EnemyKind.KingRaymond && on10 == WaveDirector.EnemyKind.Boss && on20 == WaveDirector.EnemyKind.Diver, $"the boss waves are wrong (10 {on10}, 15 {on15}, 20 {on20})" );
		// The real thing: wave 15 starts and he comes.
		d.JumpToWave( 15 );
		d.SpawningPaused = false;
		for ( var t = 0f; t < 8f && KingRaymond.All.Count == 0; t += 0.1f ) await Wait( 0.1f );
		var banner = GameHud.BossArrives( d.BossKind );
		GD.Print( $"[autotest] kingray: wave {d.Wave} banner \"{banner}\", MC-51s {MC61.All.Count}" );
		Check( d.BossWave && banner.Contains( "ROCKEFELLER" ) && !banner.Contains( "MORRIS" ), $"wave 15's banner says \"{banner}\"" );
		Check( MC61.All.Count == 0, "MC-51 came on wave 15 as well as the king" );
		d.SpawningPaused = true;
		foreach ( var c in Creature.Everyone.Where( c => c is not KingRaymond ).ToList() ) c.QueueFree();
		var king = KingRaymond.All.FirstOrDefault();
		GD.Print( $"[autotest] kingray: wave {d.Wave}, kings {KingRaymond.All.Count}, MC-51s {MC61.All.Count}, health {king?.Health?.MaxHealth ?? 0:0}" );
		Check( king is not null, "King Raymond IV did not come on wave 15" );
		Check( MC61.All.Count == 0, "MC-51 came on wave 15 too" );
		if ( king is null ) { GD.Print( "[autotest] done" ); GetTree().Quit(); return; }
		Check( MathF.Abs( king.Health.MaxHealth - d.KingRaymondHealth ) < 1f && d.KingRaymondHealth >= 10000f, $"King Raymond's health is {king.Health.MaxHealth:0}" );
		Check( king.HasCrown, "King Raymond has no crown" );
		Check( king.Size >= 2.5f, "King Raymond is not much bigger than a sting ray" );

		Stingray.TrackClearance = true;
		Stingray.LowestClearance = 99f;
		void Place( Vector3 at, Vector3 face )
		{
			king.GlobalPosition = at with { Y = Sculpt.GroundAt( at ) + king.CruiseHeight };
			if ( !face.Flat().IsNearlyZero() ) king.GlobalBasis = Shapes.LookAt( face.Flat() );
		}
		var stand = open;
		void Hold() => player.GlobalPosition = player.GlobalPosition with { X = stand.X, Z = stand.Z };
		// Left to fight on his own (playtest: on wave 15 he lay on the floor and never carpet bombed): he gets off the sand
		// and picks his big attacks, the carpet bomb among them.
		{
			survivor.Health.Invulnerable = true;
			// The ship stage (issue #77): he comes in the dining saloon, so the player stands there with him.
			if ( AreaTwo.ShipLevel && ShipWreck.Placed )
			{
				stand = ShipWreck.World( ShipWreck.Rooms.First( r => r.Name == "dining" ).Local );
				player.GlobalPosition = stand;
				player.Velocity = Vector3.Zero;
			}
			var acts = new HashSet<string>();
			var bombsWere = KingRaymond.BombsDropped;
			var last = "";
			var high = 0f;
			var log = new System.Text.StringBuilder();
			// Off the floor under him: the sand, or the ship's deck in the ship stage.
			float Up() { var p = king.GlobalPosition; return p.Y - (ShipWreck.Placed && ShipWreck.Inside( p ) ? Sculpt.FloorBelow( king, p, 30f ) : Sculpt.GroundAt( p )); }
			// A run cut short by the saloon's pillars can be over between two looks: the bombs it dropped count too.
			bool Bombed() => acts.Contains( "BombRun" ) || KingRaymond.BombsDropped > bombsWere;
			for ( var t = 0f; t < 60f && !(Bombed() && high > 2f); t += 0.1f )
			{
				Hold();
				var name = king.ActName;
				if ( name != last ) { log.Append( $"{t:0.0}s {name} y+{Up():0.0} in {ShipWreck.Inside( king.GlobalPosition )} at {ShipWreck.Frame.AffineInverse() * king.GlobalPosition:0.0}, " ); last = name; }
				acts.Add( name );
				high = MathF.Max( high, Up() );
				await Wait( 0.1f );
			}
			GD.Print( $"[autotest] kingray: on his own: {log}highest {high:0.0} m off the floor, {king.GlobalPosition.DistanceTo( player.GlobalPosition ):0.0} m from the player at the end" );
			Check( high > 2f, $"the king never got off the sand on his own ({high:0.0} m)" );
			Check( Bombed(), "the king never carpet bombed on his own in 60 s" );
		}

		stand = open;
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		Place( open + ahead * 9f, -ahead );
		king.Calm();
		DevFlags.FreezeEnemies = true;
		await Wait( 1f );

		Transform3D? view = null;
		if ( shots is not null )
		{
			foreach ( var n in GetTree().Root.FindChildren( "*", "", true, false ) )
				if ( n is ViewModel or ViewModelAxe && n is Node3D vm ) vm.Visible = false;
			player.CameraOverride = _ => view;
			player.ThirdPerson = true;
			async Task From( string name, Vector3 offset, Vector3? lookAt = null )
			{
				var centre = lookAt ?? king.GlobalPosition;
				var eye = centre + king.GlobalBasis * offset;
				view = new Transform3D( Shapes.LookAt( centre - eye ), eye );
				await Wait( 0.15f );
				await Shot( name );
			}
			await From( "kingray_front", new Vector3( 1.8f, 1.6f, -7f ) );
			await From( "kingray_above", new Vector3( 3f, 7f, 4f ) );
			await From( "kingray_crown", new Vector3( 0.9f, 1.2f, -2.6f ), king.GlobalPosition + king.GlobalBasis * new Vector3( 0f, 0.5f, -0.9f ) );
			await From( "kingray_side", new Vector3( 8f, 1.2f, 0.5f ) );
			view = null;
			player.ThirdPerson = false;
		}
		DevFlags.FreezeEnemies = false;

		// 1. The Flint Flick: a big fireball that hits and sets the player on fire.
		var burns = survivor.Afflictions;
		OilSlick.PeakCount = OilSlick.PeakBurning = 0;
		Place( open + ahead * 8f, -ahead );
		king.Calm();
		burns?.Clear();
		FlintFireball.Hits = 0;
		king.ForceAttack( "Flint Flick" );
		for ( var t = 0f; t < 6f && FlintFireball.Hits == 0; t += 0.02f ) { Hold(); await Wait( 0.02f ); }
		await Wait( 0.05f );
		if ( shots is not null ) await ShotFrom( "kingray_flick", king.GlobalPosition + side * 7f + Vector3.Up * 2f, king.GlobalPosition );
		GD.Print( $"[autotest] kingray: flick hits {FlintFireball.Hits}, burning {burns?.BurnLeft ?? 0f:0.0} s, line \"{king.Line}\"" );
		Check( FlintFireball.Hits > 0, "the king's Flint Flick never hit" );
		Check( (burns?.BurnLeft ?? 0f) > 0f, "the king's Flint Flick did not set the player on fire" );
		Check( !player.Scripted, "the player was left stuck after the flick" );
		burns?.Clear();

		// 2. The nose dive: half damage while diving, a shockwave where he lands.
		await Wait( 1f );
		Place( open + ahead * 13f, -ahead );
		king.Calm();
		Stingray.DiveHits = 0;
		var dives = Stingray.Dives;
		var shocks = Stingray.DiveShocks;
		var splashes = Stingray.Splashes;
		var diveOil = OilSlick.Spilled;
		var body = CreaturePart.All.FirstOrDefault( p => p.Creature == king && p.Index == 1 );
		var normalLoss = 0f;
		var diveLoss = 0f;
		if ( body is not null )
		{
			var before = king.Health.Current;
			body.ReceiveShot( 10f, body, Vector3.Forward, body.GlobalPosition, player.GlobalPosition, player, false );
			normalLoss = before - king.Health.Current;
		}
		king.ForceAttack( "Dive" );
		var peak = 0f;
		var halfChecked = false;
		var shotDive = false;
		for ( var t = 0f; t < 8f && (Stingray.DiveHits == 0 || king.Diving); t += 0.02f )
		{
			Hold();
			peak = MathF.Max( peak, king.GlobalPosition.Y - king.GroundUnder );
			if ( king.Diving && !halfChecked && body is not null && IsInstanceValid( body ) )
			{
				halfChecked = true;
				var before = king.Health.Current;
				body.ReceiveShot( 10f, body, Vector3.Forward, body.GlobalPosition, player.GlobalPosition, player, false );
				diveLoss = before - king.Health.Current;
			}
			if ( shots is not null && !shotDive && king.ActName == "Dive" ) { shotDive = true; await ShotFrom( "kingray_dive", player.GlobalPosition + side * 9f + Vector3.Up * 3f - ahead * 4f, king.GlobalPosition ); }
			await Wait( 0.02f );
		}
		await Wait( 1.2f );
		GD.Print( $"[autotest] kingray: dives {Stingray.Dives - dives}, hits {Stingray.DiveHits}, climbed {peak:0.0} m, landing shockwaves {Stingray.DiveShocks - shocks}, a 10 shot took {normalLoss:0.0} normally and {diveLoss:0.0} diving" );
		Check( Stingray.Dives > dives && Stingray.DiveHits > 0, "King Raymond's nose dive never hit" );
		Check( peak > 8f, $"King Raymond only climbed {peak:0.0} m to dive" );
		Check( halfChecked && MathF.Abs( diveLoss - normalLoss * Stingray.DiveDamageScale ) < 0.6f, $"King Raymond does not take half damage while diving ({diveLoss:0.0} vs {normalLoss:0.0})" );
		Check( Stingray.DiveShocks > shocks, "King Raymond's dive landing threw no shockwave" );
		GD.Print( $"[autotest] kingray: dive splashes {Stingray.Splashes - splashes}, slicks since the dive {OilSlick.Spilled - diveOil}" );
		Check( Stingray.Splashes > splashes && OilSlick.Spilled - diveOil >= 7, "the king's dive did not splash a ring of oil" );

		// 3. The carpet bomb: the marks follow, lock, and nine bombs fall along them onto the player.
		await Wait( 1f );
		Place( open + ahead * 12f, -ahead );
		king.Calm();
		var dropped = Stingray.BombsDropped;
		var drumOil = OilSlick.Spilled;
		Stingray.BombHits = 0;
		king.ForceAttack( "Carpet bomb" );
		bool sawFollow = false, sawLock = false, lockedBeforeRun = false, shotMarks = false, shotBombs = false;
		for ( var t = 0f; t < 14f && king.ActName != "Prowl"; t += 0.02f )
		{
			Hold();
			if ( king.ActName == "BombMark" && king.CueShowing ) { if ( king.LineLocked ) sawLock = true; else sawFollow = true; }
			if ( king.ActName == "BombRun" && !lockedBeforeRun ) lockedBeforeRun = sawLock;
			if ( shots is not null && !shotMarks && king.LineLocked && king.ActName == "BombMark" ) { shotMarks = true; await ShotFrom( "kingray_bomb_marks", open - ahead * 9f + side * 5f + Vector3.Up * 6f, open + ahead * 2f ); }
			if ( shots is not null && !shotBombs && king.BombsOut >= 5 ) { shotBombs = true; await ShotFrom( "kingray_bombs", open - ahead * 10f + side * 8f + Vector3.Up * 4f, open + Vector3.Up * 3f ); }
			await Wait( 0.02f );
		}
		await Wait( 1.5f );
		GD.Print( $"[autotest] kingray: carpet bomb: marks followed {sawFollow}, locked {sawLock} (before the run {lockedBeforeRun}), bombs {Stingray.BombsDropped - dropped}, hits {Stingray.BombHits}, bombs left {RayBomb.All.Count}" );
		Check( sawFollow && sawLock && lockedBeforeRun, "the carpet bomb's marks did not show, follow and lock before the run" );
		Check( Stingray.BombsDropped - dropped == king.Marks, $"King Raymond dropped {Stingray.BombsDropped - dropped} bombs, not {king.Marks}" );
		Check( Stingray.BombHits > 0, "the carpet bomb never hit the player standing on the line" );
		Check( RayBomb.All.Count == 0 && !king.CueShowing, "bombs or marks were left after the carpet bomb" );
		GD.Print( $"[autotest] kingray: oil drums spilled {OilSlick.Spilled - drumOil} slicks" );
		Check( OilSlick.Spilled - drumOil >= king.Marks / 2, "the carpet bomb's oil drums did not spill" );

		// 4. The sand ambush: under the sand (only the crown and eyes showing), a glowing spot, then he bursts up and launches the player.
		await Wait( 1f );
		Place( open + ahead * 14f, -ahead );
		king.Calm();
		var eruptions = Stingray.Eruptions;
		var seeps = Stingray.Seeps;
		Stingray.EruptHits = 0;
		king.ForceAttack( "Oil seep ambush" );
		bool sawBuried = false, hidden = true, crownUp = true, sawCue = false, shotBuried = false, shotCue = false, shotBurst = false;
		var deepest = 0f;
		var launched = 0f;
		for ( var t = 0f; t < 14f && king.ActName != "Prowl"; t += 0.02f )
		{
			Hold();
			if ( king.ActName == "Buried" )
			{
				sawBuried = true;
				hidden &= !king.DiscShowing;
				var sand = Sculpt.GroundAt( king.GlobalPosition );
				deepest = MathF.Max( deepest, sand - king.GlobalPosition.Y );
				var top = CreaturePart.All.FirstOrDefault( p => p.Creature == king && p.Index == 7 );
				crownUp &= top is not null && top.GlobalPosition.Y > sand;
				if ( shots is not null && !shotBuried && t > 1.5f ) { shotBuried = true; await ShotFrom( "kingray_buried", king.GlobalPosition + side * 4f + Vector3.Up * 2.2f - ahead * 3f, king.GlobalPosition ); }
			}
			if ( king.ActName == "Erupt" && king.Underground && king.CueShowing )
			{
				sawCue = true;
				if ( shots is not null && !shotCue ) { shotCue = true; await ShotFrom( "kingray_erupt_cue", open + side * 6f - ahead * 5f + Vector3.Up * 4f, open ); }
			}
			if ( Stingray.Eruptions > eruptions ) launched = MathF.Max( launched, player.GlobalPosition.Y - Sculpt.GroundAt( player.GlobalPosition ) );
			if ( shots is not null && !shotBurst && king.ActName == "Erupt" && !king.Underground && launched > 1f ) { shotBurst = true; await ShotFrom( "kingray_erupt", open + side * 8f - ahead * 6f + Vector3.Up * 3f, open + Vector3.Up * 2f ); }
			await Wait( 0.02f );
		}
		await Wait( 1.5f );
		GD.Print( $"[autotest] kingray: ambush: buried {sawBuried} ({deepest:0.00} m under), wings hidden {hidden}, crown showing {crownUp}, cue {sawCue}, bursts {Stingray.Eruptions - eruptions}, hits {Stingray.EruptHits}, player thrown {launched:0.0} m up" );
		Check( sawBuried && hidden && deepest > 0.1f, "King Raymond did not go under the sand" );
		Check( crownUp, "King Raymond's crown did not show over the sand while buried" );
		Check( sawCue, "no glowing spot before King Raymond burst up" );
		Check( Stingray.Eruptions > eruptions && Stingray.EruptHits > 0 && launched > 1.5f, $"King Raymond's ambush did not launch the player ({launched:0.0} m)" );
		Check( king.DiscShowing && king.GlobalPosition.Y - king.GroundUnder > 0.2f, "King Raymond stayed in the sand after the ambush" );
		Check( Stingray.Seeps > seeps, "the ambush left no oil seep" );

		// 5. The shock rings: warning rings, then rings that hit a player on the ground...
		await Wait( 1f );
		Place( open + ahead * 6f, -ahead );
		king.Calm();
		var sent = Stingray.RingsSent;
		var ringLit = OilSlick.Lit;
		var ringSlick = open + ahead * 3f;
		OilSlick.Spill( king, ringSlick with { Y = Sculpt.GroundAt( ringSlick ) }, 1.2f, 10f, 0f );
		Stingray.RingHits = 0;
		Stingray.RingJumps = 0;
		Electrocuted.Stuns = 0;
		king.ForceAttack( "Shock rings" );
		var warned = false;
		bool shotWarn = false, shotRings = false;
		for ( var t = 0f; t < 6f && king.ActName != "Prowl"; t += 0.02f )
		{
			Hold();
			if ( king.ActName == "ShockRise" && king.CueShowing ) warned = true;
			if ( shots is not null && !shotWarn && king.ActName == "ShockRise" && king.CueShowing && t > 0.7f ) { shotWarn = true; await ShotFrom( "kingray_ring_warning", open - ahead * 6f + side * 6f + Vector3.Up * 6f, king.GlobalPosition ); }
			if ( shots is not null && !shotRings && ShockRing.All.Count >= 2 ) { shotRings = true; await ShotFrom( "kingray_rings", open - ahead * 5f + side * 7f + Vector3.Up * 2.5f, king.GlobalPosition ); }
			await Wait( 0.02f );
		}
		await Wait( 2f );
		var groundHits = Stingray.RingHits;
		GD.Print( $"[autotest] kingray: rings sent {Stingray.RingsSent - sent}, warned {warned}, hits standing {groundHits}, stuns {Electrocuted.Stuns}" );
		Check( warned, "no warning rings before the shock rings" );
		Check( Stingray.RingsSent - sent == Stingray.RingCount, $"King Raymond sent {Stingray.RingsSent - sent} rings, not {Stingray.RingCount}" );
		Check( groundHits > 0 && Electrocuted.Stuns > 0, "the shock rings never hit (and stunned) a player on the ground" );
		Check( OilSlick.Lit > ringLit, "the shock rings did not light the oil they crossed" );
		// ...and that a player in the air (a jump) clears.
		await Wait( 1f );
		Place( open + ahead * 6f, -ahead );
		king.Calm();
		Stingray.RingHits = 0;
		Stingray.RingJumps = 0;
		king.ForceAttack( "Shock rings" );
		for ( var t = 0f; t < 6f && king.ActName != "Prowl"; t += 0.02f )
		{
			player.GlobalPosition = new Vector3( open.X, Sculpt.GroundAt( open ) + 1f, open.Z );
			player.Velocity = Vector3.Zero;
			await Wait( 0.02f );
		}
		await Wait( 2f );
		GD.Print( $"[autotest] kingray: in the air: rings jumped {Stingray.RingJumps}, hits {Stingray.RingHits}, rings left {ShockRing.All.Count}" );
		Check( Stingray.RingJumps >= Stingray.RingCount && Stingray.RingHits == 0, "a player in the air did not clear the shock rings" );
		Check( ShockRing.All.Count == 0, "shock rings were left running" );
		Check( !player.Scripted, "the player is still held after the rings" );

		// 6. Spill and Spark: a fast run laying a line of oil, then a flick lights it.
		await Wait( 1f );
		foreach ( var s in OilSlick.All.ToList() ) s.Dry();
		Place( open + ahead * 12f, -ahead );
		king.Calm();
		var runs = Stingray.SpillRuns;
		var runSlicks = Stingray.SpillSlicks;
		var sparks = Stingray.SparkFlicks;
		var runLit = OilSlick.Lit;
		king.ForceAttack( "Spill and Spark" );
		var shotSpill = false;
		for ( var t = 0f; t < 10f && king.ActName != "Prowl"; t += 0.02f )
		{
			Hold();
			if ( shots is not null && !shotSpill && OilSlick.Lit > runLit ) { shotSpill = true; await ShotFrom( "kingray_spill_spark", open - ahead * 6f + side * 8f + Vector3.Up * 5f, open + ahead * 4f ); }
			await Wait( 0.02f );
		}
		await Wait( 1f );
		GD.Print( $"[autotest] kingray: spill runs {Stingray.SpillRuns - runs}, slicks {Stingray.SpillSlicks - runSlicks}, spark flicks {Stingray.SparkFlicks - sparks}, lit {OilSlick.Lit - runLit}" );
		Check( Stingray.SpillRuns > runs && Stingray.SpillSlicks - runSlicks >= 4, "Spill and Spark laid no line of oil" );
		Check( Stingray.SparkFlicks > sparks && OilSlick.Lit > runLit, "Spill and Spark's flick did not light the oil" );
		Check( king.KingPhase == 1, "the king went to phase 2 before half health" );

		// 7. Phase 2, Crude Awakening: at half health he breaks (the crown cracks for bonus damage, then comes off; his
		// belly spills), and a burning ring creeps in.
		await Wait( 1f );
		Place( open + ahead * 10f, -ahead );
		king.Calm();
		burns?.Clear();
		var breaks = Stingray.KingBreaks;
		var bellyOil = OilSlick.Spilled;
		king.Health.OnDamage( new DamageInfo { Damage = king.Health.Current - king.Health.MaxHealth * (Stingray.Phase2At - 0.05f), Attacker = player } );
		var crownTested = false;
		float crownLoss = 0f, crownBody = 0f;
		for ( var t = 0f; t < 8f && (king.KingPhase == 1 || king.ActName == "Break"); t += 0.02f )
		{
			Hold();
			if ( king.CrownLoose && !crownTested )
			{
				crownTested = true;
				var crownPart = CreaturePart.All.FirstOrDefault( p => p.Creature == king && p.Index == 7 );
				var bodyPart = CreaturePart.All.FirstOrDefault( p => p.Creature == king && p.Index == 1 );
				if ( crownPart is not null && bodyPart is not null )
				{
					var hp = king.Health.Current;
					bodyPart.ReceiveShot( 10f, bodyPart, Vector3.Forward, bodyPart.GlobalPosition, player.GlobalPosition, player, false );
					crownBody = hp - king.Health.Current;
					hp = king.Health.Current;
					crownPart.ReceiveShot( 10f, crownPart, Vector3.Forward, crownPart.GlobalPosition, player.GlobalPosition, player, false );
					crownLoss = hp - king.Health.Current;
				}
				if ( shots is not null ) await ShotFrom( "kingray_break", king.GlobalPosition + side * 8f + Vector3.Up * 3f - ahead * 3f, king.GlobalPosition );
			}
			await Wait( 0.02f );
		}
		var ring = king.FireRing;
		var ringStart = ring?.Radius ?? 0f;
		GD.Print( $"[autotest] kingray: phase {king.KingPhase} (breaks {Stingray.KingBreaks - breaks}), a 10 shot took {crownLoss:0.0} off the cracked crown and {crownBody:0.0} off the body, belly slicks {OilSlick.Spilled - bellyOil}, crown on {king.HasCrown}, fire ring {ringStart:0.0} m" );
		Check( king.KingPhase == 2 && Stingray.KingBreaks > breaks, "the king did not break into phase 2 at half health" );
		Check( crownTested && crownLoss > crownBody * 1.5f, $"the cracked crown took no bonus damage ({crownLoss:0.0} vs {crownBody:0.0})" );
		Check( OilSlick.Spilled - bellyOil >= 3, "the king's belly did not spill when he crashed" );
		Check( !king.HasCrown, "the king's crown did not come off in phase 2" );
		Check( ring is not null, "no burning ring in phase 2" );
		var inside = ring is null ? 0f : ring.Radius - (player.GlobalPosition - ring.Centre).Flat().Length();
		Check( ring is not null && inside >= Stingray.FireMargin - 0.5f, $"the burning ring lit with the player outside it or on its edge ({inside:0.0} m in)" );
		Check( king.Rows == 4, $"the phase 2 carpet bomb has {king.Rows} rows, not 4" );

		// Oil Rain: drops fall round the player and spill.
		Place( open + ahead * 8f, -ahead );
		king.Calm();
		var drops = Stingray.RainDropsOut;
		king.ForceAttack( "Oil rain" );
		for ( var t = 0f; t < 8f && king.ActName != "Prowl"; t += 0.02f ) { Hold(); await Wait( 0.02f ); }
		await Wait( 1.5f );
		GD.Print( $"[autotest] kingray: oil rain drops {Stingray.RainDropsOut - drops}, drops left {OilDrop.All.Count}" );
		Check( Stingray.RainDropsOut - drops >= Stingray.RainDrops / 2, "the Oil Rain dropped nothing" );
		Check( OilDrop.All.Count == 0, "oil drops were left falling" );

		// Call the Slicks: rays come, never more than 2 alive.
		var calledBefore = Stingray.RaysCalled;
		for ( var i = 0; i < 2; i++ )
		{
			Place( open + ahead * 8f, -ahead );
			king.Calm();
			king.ForceAttack( "Call the slicks" );
			for ( var t = 0f; t < 4f && king.ActName != "Prowl"; t += 0.02f ) { Hold(); await Wait( 0.02f ); }
		}
		GD.Print( $"[autotest] kingray: called {Stingray.RaysCalled - calledBefore} rays, alive {king.CalledAlive}" );
		Check( Stingray.RaysCalled > calledBefore, "Call the Slicks brought no rays" );
		Check( king.CalledAlive <= Stingray.CallMax, $"{king.CalledAlive} called rays alive (most {Stingray.CallMax})" );

		// Paired shock rings.
		Place( open + ahead * 6f, -ahead );
		king.Calm();
		var pairSent = Stingray.RingsSent;
		king.ForceAttack( "Shock rings" );
		for ( var t = 0f; t < 6f && king.ActName != "Prowl"; t += 0.02f ) { Hold(); await Wait( 0.02f ); }
		await Wait( 1f );
		var ringEnd = king.FireRing?.Radius ?? ringStart;
		GD.Print( $"[autotest] kingray: phase 2 rings {Stingray.RingsSent - pairSent}, fire ring {ringStart:0.0} m to {ringEnd:0.0} m, slicks peak {OilSlick.PeakCount} (burning {OilSlick.PeakBurning})" );
		Check( Stingray.RingsSent - pairSent == Stingray.RingCount * 2, $"phase 2 sent {Stingray.RingsSent - pairSent} rings, not {Stingray.RingCount * 2} in pairs" );
		Check( ringEnd < ringStart - 0.5f && ringEnd >= Stingray.FireMin - 0.01f, $"the burning ring did not creep in ({ringStart:0.0} to {ringEnd:0.0} m)" );
		Check( OilSlick.PeakCount <= OilSlick.Max && OilSlick.PeakBurning <= OilSlick.MaxBurning, $"too many slicks ({OilSlick.PeakCount}, burning {OilSlick.PeakBurning})" );
		burns?.Clear();

		// A player coming back outside the fire (a respawn far off) is taken in, not burned.
		if ( king.FireRing is { } fire )
		{
			var widened = OilFireRing.Widened;
			var burnt = OilFireRing.Burns;
			var away = fire.Centre + ahead * (fire.Radius + 12f);
			survivor.Respawn( away with { Y = SeaTerrain.HeightAt( away.X, away.Z ) + 0.1f }, fullReset: false );
			await Wait( 0.6f );
			var gap = fire.Radius - (player.GlobalPosition - fire.Centre).Flat().Length();
			GD.Print( $"[autotest] kingray: respawned outside the fire: widened {OilFireRing.Widened - widened}, now {gap:0.0} m inside, burns {OilFireRing.Burns - burnt}" );
			Check( OilFireRing.Widened > widened && gap > 0.5f && OilFireRing.Burns == burnt, "a player respawned outside the fire was burned instead of taken in" );
			Place( open + ahead * 6f, -ahead );
			player.GlobalPosition = fire.Centre + Vector3.Up * 0.1f;
			await Wait( 0.3f );
		}

		// The ground: nothing of him went into it (except while buried).
		GD.Print( $"[autotest] kingray: lowest clearance over the ground {Stingray.LowestClearance:0.00} m ({Stingray.LowestWhen}, {Stingray.LowestWhere})" );
		Check( Stingray.LowestClearance > 0f, $"part of King Raymond went into the ground ({Stingray.LowestClearance:0.00} m)" );

		// He dies: crown and all come apart, and nothing of his attacks stays.
		var pieces = Stingray.DeathPieces;
		if ( shots is not null ) view = new Transform3D( Shapes.LookAt( king.GlobalPosition - (king.GlobalPosition + side * 8f + Vector3.Up * 3f) ), king.GlobalPosition + side * 8f + Vector3.Up * 3f );
		king.ForceAttack( "Shock rings" );
		await Wait( 1.5f );
		king.Health.OnDamage( new DamageInfo { Damage = 1_000_000f, Attacker = player } );
		if ( shots is not null )
		{
			player.CameraOverride = _ => view;
			player.ThirdPerson = true;
			await Wait( BossBurst.SwellSeconds + 0.2f );
			await Shot( "kingray_death" );
			player.CameraOverride = null;
			player.ThirdPerson = false;
		}
		await Wait( 0.8f + BossBurst.SwellSeconds );
		GD.Print( $"[autotest] kingray: came apart into {Stingray.DeathPieces - pieces} pieces, kings left {KingRaymond.All.Count}, rings {ShockRing.All.Count}, bombs {RayBomb.All.Count}" );
		Check( Stingray.DeathPieces - pieces >= 2, "King Raymond did not come apart when he died" );
		Check( KingRaymond.All.Count == 0 && ShockRing.All.Count == 0 && RayBomb.All.Count == 0, "King Raymond or his attacks were left after he died" );
		await Wait( OilSlick.FadeTime + 0.5f );
		GD.Print( $"[autotest] kingray: after death: fire rings {OilFireRing.All.Count}, drops {OilDrop.All.Count}, rays {Stingray.All.Count}, slicks {OilSlick.All.Count}" );
		Check( OilFireRing.All.Count == 0 && OilDrop.All.Count == 0 && Stingray.All.Count == 0 && OilSlick.All.Count == 0, "the king's fire, oil or called rays were left after he died" );
		Check( !player.Scripted, "the player is still held" );

		GD.Print( "[autotest] done" );
		GetTree().Quit();

		async Task ShotFrom( string name, Vector3 eye, Vector3 at )
		{
			view = new Transform3D( Shapes.LookAt( at - eye ), eye );
			player.CameraOverride = _ => view;
			var third = player.ThirdPerson;
			player.ThirdPerson = true;
			await Wait( 0.05f );
			await Shot( name );
			player.ThirdPerson = third;
			player.CameraOverride = null;
		}
	}
}
