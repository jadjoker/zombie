using Godot;

/// <summary>
/// --poseidonatlantis: Poseidon's third phase where he really fights, in Atlantis among the halls and arches (user's ask
/// 12/7: nothing may clip through the buildings). With the player under a roof, his lightning circles and tentacles go
/// only on open floor (none under the roof, none against a wall); out in the open they still come; his Last Stand never
/// rises into anything; the riptide and the maelstrom run there; he goes into phase 3 at a quarter of his health and the
/// Last Stand starts at 6%.
/// </summary>
public partial class AutoTest
{
	async Task PoseidonAtlantisTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var d = WaveDirector.Current;
		d.SpawningPaused = true;
		d.SuitMalfunctionEvery = 0;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		AtlantisArea.Go( GetTree().CurrentScene as Node3D, player );
		await Wait( 1f );
		await WaitForNav();
		Check( SeaTerrain.Area == SeaTerrain.Globe, "did not get to Atlantis" );
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.ResetTo( 5000f );

		// A spot under a roof (in a hall or under an arch) with open floor near it, and an open spot.
		bool Roofed( Vector3 at ) => Trace.Ray( player, at + Vector3.Up * 0.3f, at + Vector3.Up * 12f, Layers.World ).Hit;
		Vector3 indoors = Vector3.Zero, open = Vector3.Zero;
		for ( var x = -90f; x <= 90f && indoors == Vector3.Zero; x += 5f )
			for ( var z = -90f; z <= 90f; z += 5f )
			{
				if ( new Vector2( x, z ).Length() > 75f ) continue;   // a hall or arch, not the low glass at the globe's rim
				var at = Nav.Closest( player, new Vector3( x, Atlantis.Land, z ) );
				if ( at == Vector3.Zero || at.Flat().DistanceTo( new Vector3( x, 0f, z ) ) > 1f || !Roofed( at ) ) continue;
				for ( var a = 0; a < 16 && open == Vector3.Zero; a++ )
				{
					var near = Nav.Closest( player, at + new Vector3( MathF.Cos( a * 0.4f ), 0f, MathF.Sin( a * 0.4f ) ) * 14f );
					if ( near != Vector3.Zero && !Roofed( near ) ) open = near;
				}
				if ( open != Vector3.Zero ) { indoors = at; break; }
			}
		GD.Print( $"[autotest] poseidon atlantis: under a roof at {indoors}, open floor at {open}" );
		Check( indoors != Vector3.Zero, "found no roofed floor with open floor near it in Atlantis" );
		if ( indoors == Vector3.Zero ) { GD.Print( "[autotest] done" ); GetTree().Quit(); return; }

		async Task Stand( Vector3 at )
		{
			player.GlobalPosition = at + Vector3.Up * 0.1f;
			player.Velocity = Vector3.Zero;
			survivor.Health.ResetTo( 5000f );
			await Wait( 0.5f );
		}
		await Stand( indoors );
		var p = Poseidon.Spawn( GetTree().CurrentScene, open + Vector3.Up * 4.5f, 90000f );
		await Wait( 1.5f );
		p.OnlyWhenTold = true;
		p.Health.OnDamage( new DamageInfo { Damage = p.Health.MaxHealth * 0.45f } );   // 55%: phase 2
		await Wait( 2.5f );
		p.Health.OnDamage( new DamageInfo { Damage = p.Health.Current - p.Health.MaxHealth * 0.26f } );
		await Wait( 1f );
		Check( p.Phase == 2, "Poseidon went into phase 3 above a quarter of his health" );
		p.Health.OnDamage( new DamageInfo { Damage = p.Health.Current - p.Health.MaxHealth * 0.245f } );
		await Wait( 2f );
		GD.Print( $"[autotest] poseidon atlantis: phase {p.Phase} at {p.HealthFraction:P0}" );
		Check( p.Phase == 3, "Poseidon did not go into phase 3 at a quarter of his health" );

		// Every circle and tentacle on open floor: nothing over it, no wall against a tentacle.
		var covered = 0;
		void CheckSpots( string what )
		{
			foreach ( var m in StormMark.All )
				if ( Trace.Ray( player, m.GlobalPosition + Vector3.Up * 0.3f, m.GlobalPosition + Vector3.Up * Poseidon.BoltSky, Layers.World ).Hit ) covered++;
			foreach ( var t in PoseidonTentacle.All )
			{
				var at = t.GlobalPosition;
				if ( Trace.Ray( player, at + Vector3.Up * 0.3f, at + Vector3.Up * Poseidon.TentacleSky, Layers.World ).Hit ) covered++;
				for ( var i = 0; i < 8; i++ )
				{
					var a = i * MathF.Tau / 8f;
					if ( Trace.Ray( player, at + Vector3.Up * 1.2f, at + Vector3.Up * 1.2f + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * Poseidon.TentacleClear * 0.9f, Layers.World ).Hit ) { covered++; break; }
				}
			}
			GD.Print( $"[autotest] poseidon atlantis {what}: {StormMark.All.Count} circles, {PoseidonTentacle.All.Count} tentacles, {covered} under cover or against a wall" );
		}

		foreach ( var (where, at) in new[] { ("under a roof", indoors), ("in the open", open) } )
		{
			await Stand( at );
			var bolts = Poseidon.Bolts;
			p.ForceAttack( "lightning" );
			await Wait( Poseidon.LightningRaise + 0.3f );
			CheckSpots( $"lightning {where}" );
			await Wait( Poseidon.LightningWarn + 2.5f );
			if ( where == "in the open" ) Check( Poseidon.Bolts > bolts, "Poseidon's lightning struck nothing with the player in the open in Atlantis" );

			await Stand( at );
			var raised = PoseidonTentacle.Raised;
			p.ForceAttack( "kraken" );
			await Wait( Poseidon.KrakenSlamAt + 0.2f );
			CheckSpots( $"kraken {where}" );
			if ( where == "in the open" ) Check( PoseidonTentacle.Raised > raised, "Poseidon raised no tentacle with the player in the open in Atlantis" );
			await Wait( 1.5f );
			foreach ( var t in PoseidonTentacle.All.ToList() ) t.Sink();
			await Wait( 1f );
		}
		Check( covered == 0, $"{covered} of Poseidon's circles or tentacles were under cover or against a wall in Atlantis" );

		// The riptide and the maelstrom run among the buildings.
		await Stand( open );
		p.ForceAttack( "riptide" );
		await Wait( Poseidon.RiptideRaise + Poseidon.RiptideTime + 0.5f );
		await Stand( open );
		p.ForceAttack( "maelstrom" );
		await Wait( Poseidon.MaelstromTime + 0.5f );
		foreach ( var h in Seahorse.All.ToList() ) h.Health.OnDamage( new DamageInfo { Damage = 1000f } );

		// The Last Stand at 10%: he rises, never into a roof or arch.
		await Stand( open );
		p.Health.OnDamage( new DamageInfo { Damage = p.Health.Current - p.Health.MaxHealth * 0.105f } );
		p.OnlyWhenTold = false;
		await Wait( 2f );
		Check( !p.InLastStand, "Poseidon started his Last Stand above 10%" );
		p.OnlyWhenTold = true;
		p.Health.OnDamage( new DamageInfo { Damage = p.Health.Current - p.Health.MaxHealth * 0.095f } );
		p.OnlyWhenTold = false;
		for ( var t = 0f; t < 12f && !p.InLastStand; t += 0.2f ) await Wait( 0.2f );
		p.OnlyWhenTold = true;
		Check( p.InLastStand, "Poseidon did not start his Last Stand at 10% of his health" );
		await Wait( 3f );
		var roof = Trace.Ray( player, p.GlobalPosition, p.GlobalPosition + Vector3.Up * 3.5f, Layers.World ).Hit;
		GD.Print( $"[autotest] poseidon atlantis last stand: charging {p.InLastStand}, {p.GlobalPosition.Y - Atlantis.Land:0.0} m up, something just over him {roof}" );
		Check( !roof, "Poseidon's Last Stand rose into a roof or arch" );

		p.Health.OnDamage( new DamageInfo { Damage = 1_000_000f } );
		await Wait( 3.6f );
		Check( PoseidonTentacle.All.Count == 0 && !player.Scripted, "Poseidon's tentacles were left behind when he died" );
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
