using Godot;

/// <summary>
/// The pistol shrimp (--shrimp): it comes in the wave mix on waves 11 to 30 only; its Quick Draw shows DRAW!, cocks and
/// snaps a bubble that hits the player; a shot during the draw staggers it and wastes the shot; Fan the Hammer snaps
/// several; the Snap Blast throws a close player back; its eyes take double; the hat is knocked off; the big claw shot
/// off leaves it only a pinch. With --shots (a window): close ups (front, side, the hat and boots, the draw).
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
			await From( "shrimp_hat", new Vector3( 0.3f, 0.6f, -0.9f ), 0.7f );
			await From( "shrimp_boots", new Vector3( 0.6f, 0.05f, -0.8f ), 0.15f );
			await From( "shrimp_back", new Vector3( -0.8f, 0.5f, 1.3f ) );
			DevFlags.FreezeEnemies = false;
			shrimp.Force( PistolShrimp.Act.Draw );
			await Wait( shrimp.DrawTime * 0.7f );
			DevFlags.FreezeEnemies = true;
			await From( "shrimp_draw", new Vector3( 0.9f, 0.4f, -1.5f ), 0.6f );
			DevFlags.FreezeEnemies = false;
			player.CameraOverride = null;
			player.ThirdPerson = false;
			await Wait( 1.5f );
			shrimp.QueueFree();
			shrimp = Make( open + ahead * 4f );
			await Wait( 0.3f );
		}

		// Quick Draw: DRAW!, then a snap whose bubble hits the player.
		shrimp.GlobalPosition = Nav.Closest( player, open + ahead * 10f );
		Stand();
		var hits = PistolShrimp.ShotHits;
		var snaps = PistolShrimp.Snaps;
		shrimp.Force( PistolShrimp.Act.Draw );
		await Wait( shrimp.DrawTime * 0.5f );
		var sign = shrimp.GetNodeOrNull<Label3D>( "Draw Sign" )?.Visible ?? false;
		for ( var t = 0f; t < 2f && PistolShrimp.ShotHits == hits; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] shrimp: quick draw, sign {sign}, snaps {PistolShrimp.Snaps - snaps}, hits {PistolShrimp.ShotHits - hits}" );
		Check( sign, "no DRAW! over the shrimp while it drew" );
		Check( PistolShrimp.Snaps > snaps && PistolShrimp.ShotHits > hits, "the quick draw's bubble did not hit the player" );
		await Wait( 2f );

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

		// Fan the Hammer: several snaps.
		snaps = PistolShrimp.Snaps;
		shrimp.Force( PistolShrimp.Act.Fan );
		await Wait( shrimp.FanDrawTime + 0.9f );
		GD.Print( $"[autotest] shrimp: fan the hammer, snaps {PistolShrimp.Snaps - snaps}" );
		Check( PistolShrimp.Snaps - snaps >= shrimp.FanShots, "fan the hammer did not snap several times" );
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

		// Weak spots, the hat and the claw.
		float Took( int part ) { var h0 = shrimp.Health.Current; shrimp.ReceiveShot( part, 20f, ahead, shrimp.GlobalPosition, player.GlobalPosition, null, false ); return h0 - shrimp.Health.Current; }
		var eyes = Took( 2 ); var shell = Took( 1 );
		Took( 6 );
		GD.Print( $"[autotest] shrimp: 20 on the eyes took {eyes:0}, the shell {shell:0}, hat off {shrimp.HatGone}" );
		Check( eyes > shell * 1.5f, "the shrimp's eyes are not a weak spot" );
		Check( shrimp.HatGone && PistolShrimp.HatsOff > 0, "a shot on the hat did not knock it off" );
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

		// It dies.
		shrimp.ReceiveShot( 1, 99999f, ahead, shrimp.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.3f );
		Check( PistolShrimp.All.Count == 0, "the shrimp is still there after it died" );
		Done();
	}
}
