using Godot;

/// <summary>
/// The Champ, the mantis shrimp boxer (--mantis): it comes in the wave mix from wave 11, at most two; the one-two lands on
/// a close player; the haymaker launches them; a glove shot during the wind-up cancels it; Rope-a-Dope's guard stops shots
/// from in front but not behind; the taunt resists 40%; its eyes take double; a glove shot off leaves a slap; it dies.
/// With --shots (a window): front, side, back, the punch and the taunt.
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
		Check( WaveDirector.Spawners.ContainsKey( WaveDirector.EnemyKind.Mantis ), "the wave director cannot spawn the Champ" );
		Check( d.MantisFromWave == 11 && d.MaxMantis == 2, "the Champ doesn't come from wave 11, two at most" );

		MantisShrimp Make( Vector3 at )
		{
			var m = MantisShrimp.Spawn( GetTree().CurrentScene, Nav.Closest( player, at ), 800f );
			m.GlobalBasis = Shapes.LookAt( (player.GlobalPosition - m.GlobalPosition).Flat().SafeNormal() );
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
			await From( "mantis_head", new Vector3( 0.3f, 0.4f, -1.2f ), 1.4f );
			DevFlags.FreezeEnemies = false;
			champ.Force( MantisShrimp.Act.Taunt );
			await Wait( 0.6f );
			DevFlags.FreezeEnemies = true;
			await From( "mantis_taunt", new Vector3( 0.6f, 0.3f, -2.4f ) );
			DevFlags.FreezeEnemies = false;
			player.CameraOverride = null;
			player.ThirdPerson = false;
			await Wait( 1.5f );
			champ.QueueFree();
			champ = Make( open + ahead * 4f );
			await Wait( 0.3f );
		}

		// The one-two: it dashes in and lands on the player.
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 2.5f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		var hits = MantisShrimp.PunchHits;
		var punches = MantisShrimp.Punches;
		champ.Force( MantisShrimp.Act.Combo );
		for ( var t = 0f; t < 1.2f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] mantis: one-two, punches {MantisShrimp.Punches - punches}, hits {MantisShrimp.PunchHits - hits}" );
		Check( MantisShrimp.Punches - punches >= 2, "the Champ's one-two did not throw two punches" );
		Check( MantisShrimp.PunchHits > hits, "the Champ's one-two did not land on a close player" );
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

		// Shoot the glove during the wind-up: it is knocked off balance and the haymaker never lands.
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 2.5f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		hayHits = MantisShrimp.HaymakerHits;
		var staggers = MantisShrimp.Staggers;
		var hayPunches = MantisShrimp.Punches;
		champ.Force( MantisShrimp.Act.Haymaker );
		await Wait( champ.HaymakerWindup * 0.4f );
		champ.ReceiveShot( 6, champ.Health.MaxHealth * champ.HaymakerBreakShare * 1.4f, ahead, champ.GloveAt( 1 ), player.GlobalPosition, null, false );
		for ( var t = 0f; t < champ.HaymakerWindup + 0.6f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] mantis: glove shot in the wind-up, staggers {MantisShrimp.Staggers - staggers}, haymaker hits {MantisShrimp.HaymakerHits - hayHits}" );
		Check( MantisShrimp.Staggers > staggers && MantisShrimp.HaymakerHits == hayHits && champ.Doing != MantisShrimp.Act.Haymaker, "a glove shot in the wind-up did not cancel the haymaker" );
		await Wait( 1f );

		// Rope-a-Dope: covered up, shots from in front are stopped; from behind they land.
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 6f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		float Took( int part, Vector3 dir ) { var h0 = champ.Health.Current; champ.ReceiveShot( part, 20f, dir, champ.GlobalPosition + Vector3.Up, player.GlobalPosition, null, false ); return h0 - champ.Health.Current; }
		champ.Force( MantisShrimp.Act.Guard );
		await Wait( 0.1f );
		var front = Took( 1, ahead );         // the shot travels away from the player: into its front
		var back = Took( 1, -ahead );         // from behind it
		GD.Print( $"[autotest] mantis: guard, 20 from in front took {front:0.0}, from behind {back:0.0}" );
		Check( champ.Doing == MantisShrimp.Act.Guard && front < back * 0.4f && back > 15f, "the Champ's guard did not stop shots from in front only" );
		await Wait( champ.GuardTime + 0.5f );

		// The taunt: it resists 40%; the eyes take double.
		champ.Force( MantisShrimp.Act.Taunt );
		await Wait( 0.1f );
		var taunt = Took( 1, -ahead );
		var sign = champ.GetNodeOrNull<Label3D>( "Taunt Sign" ) is { Visible: true } l ? l.Text : "";
		await Wait( champ.TauntTime + 0.3f );
		champ.Force( MantisShrimp.Act.Stagger );
		var plain = Took( 1, -ahead );
		var eyes = Took( 2, -ahead );
		GD.Print( $"[autotest] mantis: taunt \"{sign}\" took {taunt:0.0}, plain {plain:0.0}, eyes {eyes:0.0}" );
		Check( sign.Length > 0, "no line over the Champ while it taunted" );
		Check( taunt < plain * 0.75f && taunt > 0f, "the Champ did not resist 40% while it taunted" );
		Check( eyes > plain * 1.5f, "the Champ's eyes are not a weak spot" );
		await Wait( 1f );

		// A glove shot off: that arm only slaps.
		for ( var i = 0; i < 30 && !champ.GloveGone( 0 ); i++ ) champ.ReceiveShot( 5, 20f, -ahead, champ.GloveAt( 0 ), player.GlobalPosition, null, false );
		Check( champ.GloveGone( 0 ) && !champ.IsDead, "the left glove did not come off before it died" );
		await Wait( 1f );
		champ.GlobalPosition = Nav.Closest( player, open + ahead * 2.5f );
		champ.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		var slaps = MantisShrimp.Slaps;
		champ.Force( MantisShrimp.Act.Combo );
		for ( var t = 0f; t < 1.2f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] mantis: gloves off {MantisShrimp.GlovesOff}, slaps {MantisShrimp.Slaps - slaps}" );
		Check( MantisShrimp.Slaps > slaps, "the gloveless arm did not slap" );

		// It dies.
		champ.ReceiveShot( 1, 99999f, ahead, champ.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.3f );
		Check( MantisShrimp.All.Count == 0, "the Champ is still there after it died" );
		Done();
	}
}
