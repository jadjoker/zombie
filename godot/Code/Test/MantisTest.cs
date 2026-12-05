using Godot;

/// <summary>
/// The Glass Knuckle, the mantis shrimp (--mantis, issue #57): it comes in the wave mix from wave 11, at most two; its eyes
/// lock on before a punch; the one-two lands on a close player, each punch twice (the club, then the bubble's pop); a
/// player who backs off after the club dodges the pop; its hits go through a perk shield; the haymaker launches; a club
/// shot during the wind-up cancels it; the Tail Coil stops shots from in front but not behind; the meral spread resists
/// 40%; its eyes take double; a club shot apart leaves a slap; dug in it shows only its eyes and lunges out at a close
/// player; it dies spilling trash. With --shots (a window): front, side, back, the head, the club, the taunt, dug in.
/// </summary>
public partial class AutoTest
{
	async Task MantisTest()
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
		Check( WaveDirector.Spawners.ContainsKey( WaveDirector.EnemyKind.Mantis ), "the wave director cannot spawn the mantis" );
		Check( d.MantisFromWave == 11 && d.MaxMantis == 2, "the mantis doesn't come from wave 11, two at most" );

		MantisShrimp Make( Vector3 at )
		{
			var m = MantisShrimp.Spawn( GetTree().CurrentScene, Nav.Closest( player, at ), 800f );
			m.GlobalBasis = Shapes.LookAt( (player.GlobalPosition - m.GlobalPosition).Flat().SafeNormal() );
			m.Surface();
			return m;
		}
		var champ = Make( open + ahead * 4f );
		await Wait( 0.3f );

		if ( shots is not null )
		{
			DevFlags.FreezeEnemies = true;
			HideHud();
			Transform3D? view = null;
			player.CameraOverride = _ => view;
			player.ThirdPerson = true;
			async Task From( string name, Vector3 offset, float lookUp = 0.9f )
			{
				var centre = champ.GlobalPosition + Vector3.Up * lookUp;
				var eye = centre + champ.GlobalBasis * offset;
				view = new Transform3D( Shapes.LookAt( centre - eye ), eye );
				await Wait( 0.15f );
				await Shot( name );
			}
			await From( "mantis_front", new Vector3( 0.5f, 0.2f, -2.4f ) );
			await From( "mantis_side", new Vector3( 2.4f, 0.2f, 0.1f ) );
			await From( "mantis_back", new Vector3( -1.2f, 0.5f, 2f ) );
			await From( "mantis_head", new Vector3( 0.3f, 0.4f, -1.2f ), 1.5f );
			await From( "mantis_club", new Vector3( 0.6f, 0.0f, -0.9f ), 1.0f );
			DevFlags.FreezeEnemies = false;
			champ.Force( MantisShrimp.Act.Taunt );
			await Wait( 0.6f );
			DevFlags.FreezeEnemies = true;
			await From( "mantis_taunt", new Vector3( 0.6f, 0.3f, -2.4f ) );
			DevFlags.FreezeEnemies = false;
			champ.Force( MantisShrimp.Act.Burrowed );
			await Wait( 2.5f );
			DevFlags.FreezeEnemies = true;
			await From( "mantis_burrowed", new Vector3( 0.5f, 0.6f, -2f ), 0.2f );
			DevFlags.FreezeEnemies = false;
			player.CameraOverride = null;
			player.ThirdPerson = false;
			await Wait( 1.5f );
			champ.QueueFree();
			champ = Make( open + ahead * 4f );
			await Wait( 0.3f );
		}

		// The one-two: the eyes lock on first, it dashes in and lands on the player, each punch twice (the club, then the pop).
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 2.5f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		var hits = MantisShrimp.PunchHits;
		var punches = MantisShrimp.Punches;
		var popHits = MantisShrimp.PopHits;
		var locks = MantisShrimp.Locks;
		champ.Force( MantisShrimp.Act.Combo );
		var lockedBefore = champ.EyesLocked && MantisShrimp.Punches == punches;
		for ( var t = 0f; t < 1.2f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] mantis: one-two, locks {MantisShrimp.Locks - locks} (before the punch {lockedBefore}), punches {MantisShrimp.Punches - punches}, club hits {MantisShrimp.PunchHits - hits}, pop hits {MantisShrimp.PopHits - popHits}" );
		Check( MantisShrimp.Locks > locks && lockedBefore, "the mantis's eyes did not lock on before the one-two" );
		Check( MantisShrimp.Punches - punches >= 2, "the mantis's one-two did not throw two punches" );
		Check( MantisShrimp.PunchHits > hits, "the mantis's one-two did not land on a close player" );
		Check( MantisShrimp.PopHits > popHits, "the punches' bubbles did not pop on the player (the double tap)" );
		await Wait( 1.6f );

		// Back off after the club: the pop misses.
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 2.5f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		popHits = MantisShrimp.PopHits;
		hits = MantisShrimp.PunchHits;
		champ.Force( MantisShrimp.Act.Combo );
		for ( var t = 0f; t < 2f && MantisShrimp.PunchHits == hits; t += 0.02f ) { Stand(); await Wait( 0.02f ); }
		// Straight back out of reach the moment the club lands (and stay there).
		var away = open - ahead * 4f;
		for ( var t = 0f; t < 1f; t += 0.02f ) { player.GlobalPosition = Nav.Closest( player, away ) + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; await Wait( 0.02f ); }
		GD.Print( $"[autotest] mantis: backed off after the club, pop hits {MantisShrimp.PopHits - popHits}" );
		Check( MantisShrimp.PunchHits > hits && MantisShrimp.PopHits == popHits, "backing off after the club did not dodge the pop" );
		await Wait( 1f );

		// The shell cracker: its hits go straight through a perk shield.
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var perks = PlayerPerks.Of( player );
		perks.Give( PerkKind.Shield );
		var shield0 = perks.Shield;
		me.Health.Invulnerable = false;
		me.Health.Current = me.Health.MaxHealth;
		var health0 = me.Health.Current;
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 2.5f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		hits = MantisShrimp.PunchHits;
		champ.Force( MantisShrimp.Act.Combo );
		for ( var t = 0f; t < 1.2f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		var lostHealth = health0 - me.Health.Current;
		GD.Print( $"[autotest] mantis: through a {shield0:0} shield, health lost {lostHealth:0}, shield {perks.Shield:0}" );
		Check( MantisShrimp.PunchHits > hits && lostHealth > 5f && perks.Shield >= shield0 - 0.5f, "the mantis's punches did not go through the shield" );
		me.Health.Invulnerable = true;
		me.Health.Current = me.Health.MaxHealth;
		perks.Clear();
		await Wait( 1.6f );

		// The haymaker launches the player.
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 2.5f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		var hayHits = MantisShrimp.HaymakerHits;
		var before = player.GlobalPosition;
		var thrown = 0f;
		champ.Force( MantisShrimp.Act.Haymaker );
		for ( var t = 0f; t < champ.HaymakerWindup - 0.15f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		before = player.GlobalPosition;
		for ( var t = 0f; t < 0.9f; t += 0.05f ) { thrown = MathF.Max( thrown, (player.GlobalPosition - before).Flat().Length() ); await Wait( 0.05f ); }
		GD.Print( $"[autotest] mantis: haymaker, hits {MantisShrimp.HaymakerHits - hayHits}, thrown {thrown:0.0} m" );
		Check( MantisShrimp.HaymakerHits > hayHits && thrown > 1.5f, "the haymaker did not launch the player" );
		await Wait( 1.6f );

		// Shoot the club during the wind-up: it is knocked off balance and the haymaker never lands.
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 2.5f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		hayHits = MantisShrimp.HaymakerHits;
		var staggers = MantisShrimp.Staggers;
		var hayPunches = MantisShrimp.Punches;
		champ.Force( MantisShrimp.Act.Haymaker );
		await Wait( champ.HaymakerWindup * 0.4f );
		champ.ReceiveShot( 6, champ.Health.MaxHealth * champ.HaymakerBreakShare * 1.4f, ahead, champ.ClubAt( 1 ), player.GlobalPosition, null, false );
		for ( var t = 0f; t < champ.HaymakerWindup + 0.6f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] mantis: club shot in the wind-up, staggers {MantisShrimp.Staggers - staggers}, haymaker hits {MantisShrimp.HaymakerHits - hayHits}" );
		Check( MantisShrimp.Staggers > staggers && MantisShrimp.HaymakerHits == hayHits && champ.Doing != MantisShrimp.Act.Haymaker, "a club shot in the wind-up did not cancel the haymaker" );
		await Wait( 1f );

		// The Tail Coil: coiled up, shots from in front are stopped; from behind they land.
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 6f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		float Took( int part, Vector3 dir ) { var h0 = champ.Health.Current; champ.ReceiveShot( part, 20f, dir, champ.GlobalPosition + Vector3.Up, player.GlobalPosition, null, false ); return h0 - champ.Health.Current; }
		champ.Force( MantisShrimp.Act.Guard );
		await Wait( 0.1f );
		var front = Took( 1, ahead );         // the shot travels away from the player: into its front
		var back = Took( 1, -ahead );         // from behind it
		GD.Print( $"[autotest] mantis: guard, 20 from in front took {front:0.0}, from behind {back:0.0}" );
		Check( champ.Doing == MantisShrimp.Act.Guard && front < back * 0.4f && back > 15f, "the mantis's tail coil did not stop shots from in front only" );
		await Wait( champ.GuardTime + 0.5f );

		// The meral spread: it resists 40%; the eyes take double.
		champ.Force( MantisShrimp.Act.Taunt );
		await Wait( 0.1f );
		var taunt = Took( 1, -ahead );
		await Wait( champ.TauntTime + 0.3f );
		champ.Force( MantisShrimp.Act.Stagger );
		var plain = Took( 1, -ahead );
		var eyes = Took( 2, -ahead );
		GD.Print( $"[autotest] mantis: taunt took {taunt:0.0}, plain {plain:0.0}, eyes {eyes:0.0}" );
		Check( taunt < plain * 0.75f && taunt > 0f, "the mantis did not resist 40% in its meral spread" );
		Check( eyes > plain * 1.5f, "the mantis's eyes are not a weak spot" );
		await Wait( 1f );

		// A club shot apart: that arm only slaps.
		for ( var i = 0; i < 30 && !champ.ClubGone( 0 ); i++ ) champ.ReceiveShot( 5, 20f, -ahead, champ.ClubAt( 0 ), player.GlobalPosition, null, false );
		Check( champ.ClubGone( 0 ) && !champ.IsDead, "the left club did not shatter before it died" );
		await Wait( 1f );
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 2.5f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		var slaps = MantisShrimp.Slaps;
		champ.Force( MantisShrimp.Act.Combo );
		for ( var t = 0f; t < 1.2f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] mantis: clubs shattered {MantisShrimp.ClubsOff}, slaps {MantisShrimp.Slaps - slaps}" );
		Check( MantisShrimp.Slaps > slaps, "the shattered arm did not slap" );
		await Wait( 1f );

		// The burrow ambush: dug in, only the eyes are out of the sand; a player walking up gets lunged at.
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 9f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		champ.Force( MantisShrimp.Act.Burrowed );
		await Wait( 2.5f );
		var ground = SeaTerrain.HeightAt( champ.GlobalPosition.X, champ.GlobalPosition.Z );
		var bodyPart = champ.FindChild( "Mantis Body", true, false ) as Node3D;
		var eyePart = champ.FindChild( "Mantis Eye L", true, false ) as Node3D;
		var bodyY = bodyPart?.GlobalPosition.Y - ground ?? 9f;
		var eyeY = eyePart?.GlobalPosition.Y - ground ?? -9f;
		Check( champ.Doing == MantisShrimp.Act.Burrowed && bodyY < 0f && eyeY > 0f, $"dug in, the mantis is not under the sand with its eyes out (body {bodyY:0.00} m, eye {eyeY:0.00} m)" );
		var ambushes = MantisShrimp.Ambushes;
		hits = MantisShrimp.PunchHits;
		var near = champ.GlobalPosition - ahead * 3f;
		for ( var t = 0f; t < 2f; t += 0.05f ) { player.GlobalPosition = Nav.Closest( player, near ) + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; await Wait( 0.05f ); }
		GD.Print( $"[autotest] mantis: dug in, body {bodyY:0.00} m, eye {eyeY:0.00} m; ambushes {MantisShrimp.Ambushes - ambushes}, hits {MantisShrimp.PunchHits - hits}" );
		Check( MantisShrimp.Ambushes > ambushes && MantisShrimp.PunchHits > hits, "the dug in mantis did not lunge out at a close player" );
		await Wait( 1f );

		// It dies, spilling trash.
		var spilled = TrashBits.Spilled;
		champ.ReceiveShot( 1, 99999f, ahead, champ.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.3f );
		Check( MantisShrimp.All.Count == 0, "the mantis is still there after it died" );
		Check( TrashBits.Spilled - spilled >= 3, "the mantis spilled no trash when it died" );
		Done();
	}
}
