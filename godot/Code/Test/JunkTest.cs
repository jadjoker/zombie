using Godot;

/// <summary>
/// Junk piles (--junk, issue #61): laid in area 1 and again in area 2; no navmesh inside one and paths round it; a
/// shot at one stops on it; the rifle wears it down and it sheds junk; at no health it is gone and shots pass.
/// Shots (a window): a pile up close, worn down, gone, and one at the wreck site.
/// </summary>
public partial class AutoTest
{
	async Task JunkTest()
	{
		DevFlags.FreezeEnemies = true;
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		await WaitForNav();

		Check( JunkPile.All.Count >= JunkPile.BasinCount - 2, $"only {JunkPile.All.Count} junk piles in the basin" );
		CheckPilesOnNav( "basin" );
		if ( JunkPile.All.Count == 0 ) { GD.Print( "[autotest] done" ); GetTree().Quit(); return; }

		// The closest pile to the middle: stand back from it on the navmesh and look at it.
		var pile = JunkPile.All.OrderBy( p => p.GlobalPosition.Flat().Length() ).First();
		var centre = pile.GlobalPosition + Vector3.Up * 1.2f;
		var away = (Vector3.Zero - pile.GlobalPosition).Flat();
		away = away.LengthSquared() < 0.01f ? Vector3.Forward : away.Normalized();
		player.GlobalPosition = Nav.Closest( player, pile.GlobalPosition + away * 7f ) + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		await Wait( 0.6f );
		LookAt( centre );
		await Wait( 0.3f );
		await Shot( "junk_pile" );

		// A shot stops on it (cover).
		var eye = player.Camera.GlobalPosition;
		var tr = Trace.Ray( player, eye, eye + (centre - eye) * 3f, Layers.World | Layers.Creature | Layers.Gib );
		Check( tr.Hit && Shootables.Find( tr.Node ) == pile, $"a shot at the junk pile hit {tr.Node?.Name.ToString() ?? "nothing"}" );

		// The rifle wears it down: a quarter of its health sheds the top layer.
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var rifle = inventory.Weapons[0];
		inventory.Select( rifle, force: true );
		await Wait( 0.4f );
		for ( var k = 0; k < 12 && pile.Stage < 1; k++ ) { LookAt( centre ); rifle.TestFire(); await Wait( 0.15f ); }
		GD.Print( $"[autotest] junk: after the rifle {pile.Health:0} health, stage {pile.Stage}, {JunkPile.Shed} pieces shed" );
		Check( pile.Health < JunkPile.MaxHealth, "the rifle did not hurt the junk pile" );
		Check( pile.Stage >= 1 && JunkPile.Shed > 0, "the junk pile shed nothing after a quarter of its health" );
		await Wait( 0.6f );
		await Shot( "junk_stage1" );

		// Worn down to half, then gone.
		pile.ReceiveShot( JunkPile.MaxHealth * 0.26f, pile, Vector3.Forward, centre, eye, player, true );
		await Wait( 1.2f );
		Check( pile.Stage == 2, $"the junk pile at half health is at stage {pile.Stage}" );
		await Shot( "junk_stage2" );
		var shedBefore = JunkPile.Shed;
		pile.ReceiveShot( JunkPile.MaxHealth, pile, Vector3.Forward, centre, eye, player, true );
		await Wait( 1.2f );
		Check( pile.IsDead && pile.Stage == JunkPile.Gone, "the junk pile is not gone at no health" );
		Check( JunkPile.Shed > shedBefore, "the last of the junk did not come off" );
		tr = Trace.Ray( player, eye, centre, Layers.World | Layers.Creature | Layers.Gib );
		Check( !tr.Hit || Shootables.Find( tr.Node ) != pile, "shots still stop on a junk pile that is gone" );
		await Shot( "junk_gone" );

		// The wreck site lays its own.
		var level = GetTree().CurrentScene as Node3D;
		AreaTwo.Go( level, player );
		await Wait( 1f );
		await WaitForNav();
		Check( JunkPile.All.Count >= JunkPile.WreckCount - 2, $"only {JunkPile.All.Count} junk piles at the wreck site" );
		Check( JunkPile.All.All( p => !AreaTwo.OnPlain( p.GlobalPosition, 3f ) ), "a junk pile on the wreck's plain" );
		Check( JunkPile.All.All( p => p.Stage == 0 && IsInstanceValid( p ) ), "the wreck site's piles are not whole" );
		CheckPilesOnNav( "wreck" );
		if ( JunkPile.All.Count > 0 )
		{
			var near = JunkPile.All.OrderBy( p => p.GlobalPosition.Flat().DistanceTo( AreaTwo.ArrivalFlat.Flat() ) ).First();
			var toward = (AreaTwo.ArrivalFlat - near.GlobalPosition).Flat().Normalized();
			player.GlobalPosition = Nav.Closest( player, near.GlobalPosition + toward * 8f ) + Vector3.Up * 0.1f;
			player.Velocity = Vector3.Zero;
			await Wait( 0.6f );
			LookAt( near.GlobalPosition + Vector3.Up * 1.2f );
			await Wait( 0.3f );
			await Shot( "junk_wreck" );
		}
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}

	/// <summary> No navmesh inside any pile, and a path past each one goes round it. </summary>
	void CheckPilesOnNav( string where )
	{
		int inside = 0, through = 0, nopath = 0;
		foreach ( var p in JunkPile.All )
		{
			var c = p.GlobalPosition;
			var near = Nav.Closest( player, c + Vector3.Up * 1f );
			if ( near.Flat().DistanceTo( c.Flat() ) < JunkPile.Radius * 0.6f ) { inside++; GD.Print( $"[autotest] junk: navmesh in {p.Name} at {near - c} (local)" ); }
			var a = Nav.Closest( player, c + new Vector3( 6f, 0f, 0f ) );
			var b = Nav.Closest( player, c - new Vector3( 6f, 0f, 0f ) );
			var path = Nav.Path( player, a, b );
			if ( path.Length < 2 || path[^1].DistanceTo( b ) > 1f ) { nopath++; continue; }
			for ( var k = 1; k < path.Length; k++ )
			{
				// The closest any part of the path comes to the pile's middle (flat).
				var s0 = path[k - 1].Flat(); var s1 = path[k].Flat(); var cf = c.Flat();
				var seg = s1 - s0;
				var t = seg.LengthSquared() < 1e-6f ? 0f : Math.Clamp( (cf - s0).Dot( seg ) / seg.LengthSquared(), 0f, 1f );
				if ( (s0 + seg * t).DistanceTo( cf ) < JunkPile.Radius * 0.6f ) { through++; break; }
			}
		}
		GD.Print( $"[autotest] junk ({where}): {JunkPile.All.Count} piles, {inside} with navmesh inside, {through} paths through, {nopath} with no path past" );
		Check( inside == 0, $"{inside} junk piles have navmesh inside them ({where})" );
		Check( through == 0, $"{through} paths go through a junk pile ({where})" );
		Check( nopath <= 1, $"{nopath} junk piles have no path past them ({where})" );
	}
}
