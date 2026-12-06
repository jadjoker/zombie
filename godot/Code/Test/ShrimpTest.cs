using Godot;

/// <summary>
/// The pistol shrimp (--shrimp, issue #56): it comes in the wave mix on waves 11 to 30 only; its snap shot cocks and
/// snaps a bubble that hits the player; a shot during the draw staggers it and wastes the shot; rapid snaps snap
/// several; snaps heat the battery and it overheats at 3, steaming; a hit on the bare battery shorts it out; the flash
/// bubble flashes a player it reaches (white-out and blur) and can be shot out of the air; the Snap Blast throws a close
/// player back; its eyes take double; the big claw shot off leaves it only a pinch; it spills trash when it dies.
/// With --shots (a window): close ups (front, side, the battery claw, the draw, the overheat, the flash).
/// </summary>
public partial class AutoTest
{
	async Task ShrimpTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var d = WaveDirector.Current;
		d.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		await WaitForNav();
		var (open, yaw) = OpenLane( 16f );
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		void Stand() { player.GlobalPosition = open + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; player.EyeAngles = new Angles( -8f, yaw, 0f ); }
		Stand();
		Check( WaveDirector.Spawners.ContainsKey( WaveDirector.EnemyKind.Shrimp ), "the wave director cannot spawn pistol shrimps" );
		Check( d.ShrimpFromWave == 11 && d.ShrimpToWave == 30 && d.MaxShrimp > 0, "pistol shrimps don't come on waves 11 to 30" );

		PistolShrimp Make( Vector3 at )
		{
			var s = PistolShrimp.Spawn( GetTree().CurrentScene, Nav.Closest( player, at ), 600f );
			s.GlobalBasis = Shapes.LookAt( (player.GlobalPosition - s.GlobalPosition).Flat().SafeNormal() );
			return s;
		}
		var shrimp = Make( open + ahead * 4f );
		await Wait( 0.3f );

		if ( shots is not null )
		{
			DevFlags.FreezeEnemies = true;
			HideHud();
			Transform3D? view = null;
			player.CameraOverride = _ => view;
			player.ThirdPerson = true;
			async Task From( string name, Vector3 offset, float lookUp = 0.45f )
			{
				var centre = shrimp.GlobalPosition + Vector3.Up * lookUp;
				var eye = centre + shrimp.GlobalBasis * offset;
				view = new Transform3D( Shapes.LookAt( centre - eye ), eye );
				await Wait( 0.15f );
				await Shot( name );
			}
			await From( "shrimp_front", new Vector3( 0.35f, 0.25f, -1.6f ) );
			await From( "shrimp_side", new Vector3( 1.6f, 0.3f, 0.1f ) );
			await From( "shrimp_claw", new Vector3( 0.9f, 0.5f, -0.7f ), 0.6f );
			await From( "shrimp_back", new Vector3( -0.8f, 0.5f, 1.3f ) );
			DevFlags.FreezeEnemies = false;
			shrimp.Force( PistolShrimp.Act.Draw );
			await Wait( shrimp.DrawTime * 0.7f );
			DevFlags.FreezeEnemies = true;
			await From( "shrimp_draw", new Vector3( 0.9f, 0.4f, -1.5f ), 0.6f );
			DevFlags.FreezeEnemies = false;
			shrimp.Force( PistolShrimp.Act.Overheat );
			await Wait( 0.6f );
			DevFlags.FreezeEnemies = true;
			await From( "shrimp_overheat", new Vector3( 0.9f, 0.5f, -1.2f ), 0.6f );
			DevFlags.FreezeEnemies = false;
			player.CameraOverride = null;
			player.ThirdPerson = false;
			await Wait( 1.5f );
			shrimp.QueueFree();
			shrimp = Make( open + ahead * 4f );
			await Wait( 0.3f );
		}

		// Snap shot: the claw cocks, then a snap whose bubble hits the player.
		shrimp.GlobalPosition = Nav.Closest( player, open + ahead * 10f );
		Stand();
		var hits = PistolShrimp.ShotHits;
		var snaps = PistolShrimp.Snaps;
		shrimp.Force( PistolShrimp.Act.Draw );
		await Wait( shrimp.DrawTime * 0.5f );
		for ( var t = 0f; t < 2f && PistolShrimp.ShotHits == hits; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] shrimp: quick draw, snaps {PistolShrimp.Snaps - snaps}, hits {PistolShrimp.ShotHits - hits}" );
		Check( PistolShrimp.Snaps > snaps && PistolShrimp.ShotHits > hits, "the quick draw's bubble did not hit the player" );
		await Wait( 2f );

		// A strafing player (4 m/s across, 12 m off) is led and mostly hit (12/6, user's ask: they missed too often).
		var across = Vector3.Up.Cross( ahead ).SafeNormal();
		var strafeHits = 0;
		for ( var round = 0; round < 3; round++ )
		{
			Stand();
			shrimp.GlobalPosition = Nav.Closest( player, open + ahead * 12f );
			shrimp.Cool();
			await Wait( 0.3f );
			var startHits = PistolShrimp.ShotHits;
			var startSnaps = PistolShrimp.Snaps;
			shrimp.Force( PistolShrimp.Act.Draw );
			var side = round % 2 == 0 ? 1f : -1f;
			for ( var t = 0f; t < 2f && !(PistolShrimp.Snaps > startSnaps && t > shrimp.DrawTime + 0.6f); t += 0.02f )
			{
				player.GlobalPosition = open + across * side * (t * 4f - 3f) + Vector3.Up * 0.1f;
				player.Velocity = across * side * 4f;
				await Wait( 0.02f );
			}
			if ( PistolShrimp.ShotHits > startHits ) strafeHits++;
			GD.Print( $"[autotest] shrimp: strafe round {round}, snaps {PistolShrimp.Snaps - startSnaps}, hits {PistolShrimp.ShotHits - startHits}, read speed {shrimp.PreyVelocity.Length():0.0}, {shrimp.GlobalPosition.DistanceTo( player.GlobalPosition ):0.0} m" );
			await Wait( 1.5f );
		}
		GD.Print( $"[autotest] shrimp: strafing player hit {strafeHits} of 3 (lead {PistolShrimp.LeadShare})" );
		Check( strafeHits >= 2, $"a strafing player was hit only {strafeHits} of 3 times" );
		Stand();

		// Shoot first: a hit during the draw staggers it and wastes the shot.
		shrimp.GlobalPosition = Nav.Closest( player, open + ahead * 10f );
		Stand();
		var staggers = PistolShrimp.Staggers;
		snaps = PistolShrimp.Snaps;
		shrimp.Force( PistolShrimp.Act.Draw );
		await Wait( shrimp.DrawTime * 0.4f );
		shrimp.ReceiveShot( 1, 10f, ahead, shrimp.GlobalPosition + Vector3.Up * 0.4f, player.GlobalPosition, null, false );
		await Wait( shrimp.DrawTime + 0.3f );
		GD.Print( $"[autotest] shrimp: shot during the draw, staggers {PistolShrimp.Staggers - staggers}, snaps {PistolShrimp.Snaps - snaps}" );
		Check( PistolShrimp.Staggers > staggers && PistolShrimp.Snaps == snaps, "shooting first did not stagger the shrimp's draw" );
		await Wait( 1.5f );

		// Rapid snaps: several snaps, and that heats the battery up to an overheat.
		shrimp.Cool();
		snaps = PistolShrimp.Snaps;
		var overheats = PistolShrimp.Overheats;
		shrimp.Force( PistolShrimp.Act.Fan );
		await Wait( shrimp.FanDrawTime + 0.9f );
		GD.Print( $"[autotest] shrimp: rapid snaps, snaps {PistolShrimp.Snaps - snaps}, heat {shrimp.Heat}, overheats {PistolShrimp.Overheats - overheats}, doing {shrimp.Doing}" );
		Check( PistolShrimp.Snaps - snaps >= shrimp.FanShots, "rapid snaps did not snap several times" );
		Check( PistolShrimp.Overheats > overheats && shrimp.Doing == PistolShrimp.Act.Overheat, "three snaps did not overheat the battery" );
		// Overheated: the bare battery takes triple, and a hit there shorts it out.
		var shorts = PistolShrimp.Shorts;
		var hp0 = shrimp.Health.Current;
		shrimp.ReceiveShot( 6, 10f, ahead, shrimp.BatteryAt, player.GlobalPosition, null, false );
		var batteryTook = hp0 - shrimp.Health.Current;
		GD.Print( $"[autotest] shrimp: 10 on the hot battery took {batteryTook:0}, shorts {PistolShrimp.Shorts - shorts}, doing {shrimp.Doing}, heat {shrimp.Heat}" );
		Check( batteryTook >= 25f && PistolShrimp.Shorts > shorts && shrimp.Doing == PistolShrimp.Act.Shorted && shrimp.Heat == 0, "a hit on the overheated battery did not short the shrimp out" );
		snaps = PistolShrimp.Snaps;
		await Wait( shrimp.ShortTime * 0.8f );
		Check( PistolShrimp.Snaps == snaps, "a shorted shrimp snapped" );
		await Wait( 1.5f );
		// Cool: the battery is armoured (less than the shell) and a hit there shorts nothing.
		shrimp.Cool();
		shrimp.Force( PistolShrimp.Act.Strafe );
		hp0 = shrimp.Health.Current;
		shrimp.ReceiveShot( 6, 10f, ahead, shrimp.BatteryAt, player.GlobalPosition, null, false );
		Check( hp0 - shrimp.Health.Current < 10f && shrimp.Doing != PistolShrimp.Act.Shorted, "the cool battery is a weak spot or shorted it" );
		await Wait( 1f );

		// The flash bubble: big and slow; it pops on the player it reaches and flashes them.
		shrimp.Cool();
		shrimp.GlobalPosition = Nav.Closest( player, open + ahead * 8f );
		Stand();
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var pops = ShrimpBubble.FlashPops;
		ShrimpBubble.LastFlash = 0f;
		shrimp.Force( PistolShrimp.Act.Charge );
		for ( var t = 0f; t < 4f && ShrimpBubble.FlashPops == pops; t += 0.05f )
		{
			Stand();
			player.EyeAngles = new Angles( -8f, yaw, 0f );
			await Wait( 0.05f );
		}
		var look = me.Afflictions.FlashLook;
		GD.Print( $"[autotest] shrimp: flash bubble, pops {ShrimpBubble.FlashPops - pops}, flashed {ShrimpBubble.LastFlash:0.00}, {me.Afflictions.FlashLeft:0.00} s left, white {look.White:0.00} blur {look.Blur:0.00}" );
		Check( ShrimpBubble.FlashPops > pops && ShrimpBubble.LastFlash > 0.6f && me.Afflictions.FlashLeft > 0.5f, "the flash bubble did not flash the player it hit square on" );
		Check( me.Afflictions.FlashLeft <= PlayerAfflictions.FlashMax, "the flash lasted longer than the cap" );
		if ( shots is not null ) await Shot( "shrimp_flashed" );
		await Wait( PlayerAfflictions.FlashMax + 0.3f );
		Check( me.Afflictions.FlashLeft == 0f, "the flash did not wear off" );
		// Shot out of the air far off: it pops there and barely flashes.
		await Wait( 1f );
		shrimp.Cool();
		shrimp.GlobalPosition = Nav.Closest( player, open + ahead * 14f );
		Stand();
		var shot = ShrimpBubble.FlashesShot;
		ShrimpBubble.LastFlash = 0f;
		shrimp.Force( PistolShrimp.Act.Charge );
		ShrimpBubble flying = null;
		for ( var t = 0f; t < 3f && flying is null; t += 0.05f ) { Stand(); await Wait( 0.05f ); flying = GetTree().CurrentScene.GetChildren().OfType<ShrimpBubble>().FirstOrDefault( b => b.Name.ToString().Contains( "Flash" ) ); }
		if ( flying is not null )
		{
			await Wait( 0.1f );
			flying.GetNodeOrNull<ShrimpBubbleBody>( "Bubble Body" )?.ReceiveShot( 10f, null, ahead, flying.GlobalPosition, player.GlobalPosition, player, true );
		}
		await Wait( 0.1f );
		GD.Print( $"[autotest] shrimp: flash bubble shot down {ShrimpBubble.FlashesShot - shot}, flashed {ShrimpBubble.LastFlash:0.00}" );
		Check( flying is not null && ShrimpBubble.FlashesShot > shot && ShrimpBubble.LastFlash < 0.4f, "the flash bubble could not be shot out of the air (or still flashed hard far off)" );
		await Wait( 1.5f );

		// Snap Blast: a close player is thrown back.
		shrimp.GlobalPosition = Nav.Closest( player, open + ahead * 2f );
		Stand();
		shrimp.GlobalBasis = Shapes.LookAt( -ahead );
		var blastHits = PistolShrimp.BlastHits;
		var before = player.GlobalPosition;
		shrimp.Force( PistolShrimp.Act.Blast );
		await Wait( 0.8f );
		var thrown = (player.GlobalPosition - before).Flat().Length();
		GD.Print( $"[autotest] shrimp: snap blast, hits {PistolShrimp.BlastHits - blastHits}, thrown {thrown:0.0} m" );
		Check( PistolShrimp.BlastHits > blastHits && thrown > 1f, "the snap blast did not throw a close player back" );
		await Wait( 1f );

		// Weak spots and the claw.
		float Took( int part ) { var h0 = shrimp.Health.Current; shrimp.ReceiveShot( part, 20f, ahead, shrimp.GlobalPosition, player.GlobalPosition, null, false ); return h0 - shrimp.Health.Current; }
		var eyes = Took( 2 ); var shell = Took( 1 );
		GD.Print( $"[autotest] shrimp: 20 on the eyes took {eyes:0}, the shell {shell:0}" );
		Check( eyes > shell * 1.5f, "the shrimp's eyes are not a weak spot" );
		for ( var i = 0; i < 20 && !shrimp.ClawGone; i++ ) shrimp.ReceiveShot( 5, 15f, ahead, shrimp.MuzzleAt, player.GlobalPosition, null, false );
		Check( shrimp.ClawGone && !shrimp.IsDead, "the big claw did not come off before it died" );
		snaps = PistolShrimp.Snaps;
		var pinches = PistolShrimp.Pinches;
		shrimp.Force( PistolShrimp.Act.Draw );
		for ( var t = 0f; t < 6f && PistolShrimp.Pinches == pinches; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] shrimp: clawless, snaps {PistolShrimp.Snaps - snaps}, pinches {PistolShrimp.Pinches - pinches}" );
		Check( PistolShrimp.Snaps == snaps, "the shrimp snapped with no claw" );
		Check( PistolShrimp.Pinches > pinches, "the clawless shrimp never came in to pinch" );
		if ( shots is not null ) { player.EyeAngles = new Angles( -25f, yaw, 0f ); await Wait( 0.1f ); await Shot( "shrimp_clawless" ); }

		// It dies, spilling trash.
		var spilled = TrashBits.Spilled;
		shrimp.ReceiveShot( 1, 99999f, ahead, shrimp.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.3f );
		GD.Print( $"[autotest] shrimp: died, trash spilled {TrashBits.Spilled - spilled}" );
		Check( PistolShrimp.All.Count == 0, "the shrimp is still there after it died" );
		Check( TrashBits.Spilled - spilled >= 3, "the shrimp spilled no trash when it died" );
		Done();
	}
}
