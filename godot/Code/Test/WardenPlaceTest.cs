using Godot;

/// <summary> --wardenplace: the dev menu's way into the Abyss (Teleport to the Abyss), then the Blind Warden placed at the crosshair (Spawn an enemy) must show up. </summary>
public partial class AutoTest
{
	async Task WardenPlaceTest()
	{
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		var d = WaveDirector.Current;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		d.DevGoToArea( player, SeaTerrain.Caves );
		for ( var t = 0f; t < 30f && SeaTerrain.Area != SeaTerrain.Caves; t += 0.25f ) await Wait( 0.25f );
		await Wait( 3f );
		await WaitForNav();
		GD.Print( $"[autotest] wardenplace: area {SeaTerrain.Area}, wave {d.Wave}, player at {player.GlobalPosition}" );
		foreach ( var pitch in new[] { -20f, -8f, 0f, 10f } )
		{
			player.EyeAngles = player.EyeAngles.WithPitch( pitch );
			await Wait( 0.2f );
			var cam = GetViewport().GetCamera3D();
			var from = cam.GlobalPosition;
			var tr = Trace.Ray( player, from, from + -cam.GlobalBasis.Z * 8000f * U.In, Layers.World, new Godot.Collections.Array<Rid> { player.GetRid() } );
			if ( !tr.Hit ) { GD.Print( $"[autotest] wardenplace: pitch {pitch} hit nothing" ); continue; }
			var node = d.SpawnAt( WaveDirector.EnemyKind.Warden, tr.HitPosition + tr.Normal * 2f * U.In, from );
			await Wait( 3f );
			var w = node as BlindWarden;
			var ok = w is not null && IsInstanceValid( w ) && !w.IsDead && w.IsInsideTree() && w.IsVisibleInTree();
			GD.Print( $"[autotest] wardenplace: pitch {pitch} hit {tr.HitPosition} ({tr.Node?.GetType().Name} {tr.Node?.Name}), node {node?.Name ?? "none"}, ok {ok}, at {(w is not null && IsInstanceValid( w ) ? w.GlobalPosition.ToString() : "-")}, dead {w?.IsDead}, everyone {BlindWarden.All.Count}" );
			Check( ok, $"the Blind Warden placed at pitch {pitch} did not show up" );
			if ( w is not null && IsInstanceValid( w ) ) w.QueueFree();
			await Wait( 0.5f );
		}
		// The dev menu's World, Waves, Blind Warden wave, with the waves running.
		d.SpawningPaused = false;
		d.JumpToWave( d.WardenWave );
		BlindWarden boss = null;
		for ( var t = 0f; t < 20f && (boss = BlindWarden.All.FirstOrDefault( b => IsInstanceValid( b ) && !b.IsDead )) is null; t += 0.25f ) await Wait( 0.25f );
		GD.Print( $"[autotest] wardenplace: wave {d.Wave} state {d.State} boss kind {d.BossKind}, warden {(boss is null ? "none" : boss.GlobalPosition.ToString())}, enemies {Creature.Everyone.Count( c => c.IsEnemy )}" );
		Check( boss is not null, "the Blind Warden wave brought no Blind Warden" );
		if ( boss is not null )
		{
			var off = boss.GlobalPosition.DistanceTo( player.GlobalPosition );
			GD.Print( $"[autotest] wardenplace: the wave's Warden came {off:0} m from the player, {boss.GlobalPosition.Flat().Length():0} m from the hub's middle" );
			Check( boss.GlobalPosition.Flat().Length() < Abyss.HubRadius && off < BlindWarden.HearRangeMax, "the wave's Blind Warden came in out of the hub, too far off to hear anyone" );
		}
		Done();
	}
}
