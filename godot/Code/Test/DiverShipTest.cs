using Godot;

/// <summary>
/// The Deep Diver on the ship stage (--divership, 12/9, user's ask: fight it outside): its wave knocks the sand out of
/// the breach, it comes down on the sand off the hull and never walks into the ship, and a player can walk out to it.
/// </summary>
public partial class AutoTest
{
	async Task DiverShipTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var director = WaveDirector.Current;
		director.SpawningPaused = true;
		director.SuitMalfunctionEvery = 0;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		AreaTwo.Go( GetTree().CurrentScene as Node3D, player );
		await Wait( 1.5f );
		await WaitForShipNav();
		var inside = player.GlobalPosition;
		Check( ShipWreck.BreachPlug is not null && !ShipWreck.BreachOpen, "the ship stage's breach is not sealed before the Diver's wave" );
		var bakes = Nav.Rebakes;
		director.Spawn( WaveDirector.EnemyKind.Diver );
		await Wait( 0.1f );
		var diver = DeepDiver.All.FirstOrDefault();
		Check( diver is not null, "the Deep Diver did not spawn on the ship stage" );
		if ( diver is null ) { GD.Print( "[autotest] done" ); GetTree().Quit(); return; }
		Check( ShipWreck.BreachOpen && ShipWreck.BreachPlug is null, "the Diver's wave did not open the breach" );
		var arena = ShipWreck.ArenaSpot;
		var off = diver.GlobalPosition.Flat().DistanceTo( arena.Flat() );
		GD.Print( $"[autotest] divership: lands {off:0.0} m from the arena spot {arena}, inside the hull {ShipWreck.Inside( arena + Vector3.Up * 3f )}" );
		Check( off < 3f && !ShipWreck.Inside( arena + Vector3.Up * 3f ), "the Diver does not come down on the sand outside the ship" );

		// It walks at the player, who stays in the ship: it must stop at the hull.
		var deepest = 0f;
		var landedY = float.MaxValue;
		for ( var t = 0f; t < 20f; t += 0.25f )
		{
			await Wait( 0.25f );
			if ( !IsInstanceValid( diver ) ) break;
			var p = diver.GlobalPosition;
			if ( t > 3f ) landedY = MathF.Min( landedY, p.Y );
			var kept = ShipWreck.KeepOut( p, DeepDiver.ShipMargin - 0.5f );
			deepest = MathF.Max( deepest, kept.Flat().DistanceTo( p.Flat() ) );
			player.GlobalPosition = inside;
			player.Velocity = Vector3.Zero;
		}
		GD.Print( $"[autotest] divership: after 20 s at {diver.GlobalPosition}, {diver.GlobalPosition.Flat().DistanceTo( inside.Flat() ):0.0} m from the player inside, deepest past its margin {deepest:0.00} m, lowest {landedY:0.0} (sand {SeaTerrain.HeightAt( diver.GlobalPosition ):0.0})" );
		Check( deepest < 0.5f, "the Diver walked into the ship's hull" );

		// The navmesh is baked again through the gap: a path from inside out to the arena.
		for ( var i = 0; i < 120 && Nav.Rebakes == bakes; i++ ) await Wait( 0.25f );
		Check( Nav.Rebakes > bakes, "the navmesh was not baked again once the breach opened" );
		var outside = Nav.Closest( player, arena + (inside - arena).Flat().Normalized() * 12f );
		var path = Nav.Path( player, inside, outside );
		var reach = path.Length > 1 && path[^1].DistanceTo( outside ) < 1.5f;
		GD.Print( $"[autotest] divership: path out {path.Length} points, ends {(path.Length > 0 ? path[^1].DistanceTo( outside ) : -1f):0.0} m from {outside}, outside the hull {!ShipWreck.Inside( outside + Vector3.Up )}" );
		Check( reach && !ShipWreck.Inside( outside + Vector3.Up ), "no walk from inside the ship out to the Diver's sand" );

		// The baked path itself is the proof the gap is open: the bake reads the colliders, the plug's wall among them.
		player.GlobalPosition = outside + Vector3.Up * 0.1f;
		LookAt( diver.GlobalPosition + Vector3.Up * 8f );
		await Wait( 0.5f );
		await Shot( "divership_outside" );
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
