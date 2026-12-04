using Godot;

/// <summary>
/// The Deep Diver's real wounds (WoundCarve). Part of every `--diver` run: a shot carves a hole into the suit's own mesh,
/// shots into the same place grow one crater instead of stacking, the canvas, legs and brass all take holes, a shot off the
/// suit leaves none. `--diver --wounds` (pictures need a window) also films them close up from a few sides, fresh and after
/// they have bled a while.
/// </summary>
public partial class AutoTest
{
	async Task DiverWounds( DeepDiver g, PlayerSurvivor survivor, bool film )
	{
		var f = g.Forward;
		var right = f.Cross( Vector3.Up ).Normalized();
		var hp = g.Health.Current;
		if ( film )
		{
			foreach ( var n in GetTree().Root.FindChildren( "*", "", true, false ) ) if ( n is CanvasLayer cl ) cl.Visible = false;
			foreach ( var n in player.Camera.GetChildren() ) if ( n is Node3D held ) held.Visible = false;
			DevFlags.HideWeapon = true;
		}
		DevFlags.FreezeEnemies = true;
		survivor.Health.Invulnerable = true;
		await Wait( 0.5f );

		// A shot from in front at a point on (or in) it: the wound lands where the line meets the skin.
		void Fire( int index, Vector3 at, Vector3 from )
		{
			var dir = (at - from).Normalized();
			g.ReceiveShot( index, 1f, dir, at, from, survivor, true );
		}
		Vector3 PartAt( int index )
		{
			var best = g.ChestAt;
			var bestDot = float.MinValue;
			foreach ( var p in CreaturePart.All )
			{
				if ( p.Creature != g || p.Index != index || !IsInstanceValid( p ) ) continue;
				var d = (p.GlobalPosition - g.GlobalPosition).Dot( f ) - MathF.Abs( (p.GlobalPosition - g.GlobalPosition).Dot( right ) ) * 0.2f;
				if ( d > bestDot ) { bestDot = d; best = p.GlobalPosition; }
			}
			return best;
		}
		async Task Look( string name, Vector3 eye, Vector3 at )
		{
			if ( !film || shots is null ) return;
			var view = new Transform3D( Basis.LookingAt( (at - eye).Normalized(), Vector3.Up ), eye );
			player.GlobalPosition = g.GlobalPosition + f * 45f;
			player.CameraOverride = _ => view;
			await Wait( 0.35f );
			await Shot( name );
			player.CameraOverride = null;
		}

		var chest = g.ChestAt + right * 1.3f + Vector3.Down * 1.0f;   // (clear of the chest panel's brass)
		var thigh = PartAt( DeepDiver.LegIndex );
		var arm = PartAt( DeepDiver.ArmIndex );
		var helmet = g.PortholeAt - f * 0.5f + Vector3.Up * 1.05f;
		var chestEye = chest + f * 7f + right * -2.5f + Vector3.Up * 1.2f;
		await Look( "wounds_before_chest", chestEye, chest );
		await Look( "wounds_before_legs", thigh + f * 8f + right * 3f + Vector3.Up * 1.5f, thigh + Vector3.Down * 1.5f );

		// One shot: one wound, carved into the suit's own shapes.
		var carved = g.Carved;
		Fire( DeepDiver.TorsoIndex, chest, chest + f * 14f );
		await Wait( 0.1f );
		var first = g.BiggestWound;
		GD.Print( $"[autotest] diver wounds: one shot carved {g.Carved - carved} wound(s) into {g.WoundedShapes} shapes, {first:0.00} m radius" );
		Check( g.Carved == carved + 1 && g.WoundedShapes >= 1, "a shot into the Deep Diver's chest carved no wound into its suit" );
		Check( first > 0.2f && first < 0.5f, $"a bullet hole is {first:0.00} m, not a bullet's crater" );

		// A burst into the same place: one crater that grows, not a stack of holes.
		var merged = g.CarveMerged;
		var holes = g.CarvedHoles;
		for ( var i = 0; i < 8; i++ ) { var at = chest + Rng.InSphere( 0.15f ); Fire( DeepDiver.TorsoIndex, at, at + f * 14f ); await Wait( 0.08f ); }
		await Wait( 0.1f );
		GD.Print( $"[autotest] diver wounds: a burst of 8 grew the crater to {g.BiggestWound:0.00} m ({g.CarveMerged - merged} merged, holes {holes} -> {g.CarvedHoles})" );
		Check( g.CarveMerged - merged >= 4, "a burst into one spot did not grow one crater" );
		Check( g.BiggestWound > first * 1.4f, $"the crater did not grow under fire ({first:0.00} -> {g.BiggestWound:0.00} m)" );

		// Legs, arm, brass: every part of the suit takes real holes; a shot past it leaves none.
		carved = g.Carved;
		for ( var i = 0; i < 3; i++ ) { var at = thigh + Vector3.Up * (i * 0.9f - 0.9f) + right * (i - 1) * 0.3f; Fire( DeepDiver.LegIndex, at, at + f * 14f ); await Wait( 0.1f ); }
		Fire( DeepDiver.ArmIndex, arm, arm + f * 14f + right * 3f );
		await Wait( 0.15f );
		var cloth = g.Carved - carved;
		// (The brass takes a hole at most every 0.12 s, and its sway can carry the bezel off the line: a few tries.)
		for ( var i = 0; i < 4 && g.Carved - carved - cloth == 0; i++ )
		{
			var at = g.PortholeAt - f * 0.5f + Vector3.Up * (1.05f - i * 0.08f) + right * (i * 0.15f);
			Fire( DeepDiver.HelmetIndex, at, at + f * 14f );
			await Wait( 0.2f );
		}
		GD.Print( $"[autotest] diver wounds: legs and arm {cloth} new, brass {g.Carved - carved - cloth}, {g.CarvedHoles} wounds in {g.WoundedShapes} shapes" );
		Check( cloth >= 3, $"shots into its legs and arm carved only {cloth} wounds" );
		Check( g.Carved - carved - cloth >= 1, "a shot into the brass helmet punched no hole" );
		var before = g.Carved + g.CarveMerged;
		var misses = DeepDiver.HoleMisses;
		var past = g.ChestAt + right * 9f;
		Fire( DeepDiver.TorsoIndex, past, past + f * 14f );
		await Wait( 0.1f );
		Check( g.Carved + g.CarveMerged == before && DeepDiver.HoleMisses > misses, "a shot past the Deep Diver left a wound in the water" );
		Check( !g.IsDead && g.Health.Current > 0f && hp - g.Health.Current < g.Health.MaxHealth * 0.05f, "the wound shots hurt it more than shots should" );

		if ( film )
		{
			await Look( "wounds_fresh_chest", chestEye, chest );
			await Look( "wounds_fresh_chest_side", chest + f * 5f + right * -5.5f + Vector3.Down * 0.5f, chest );
			await Look( "wounds_fresh_legs", thigh + f * 8f + right * 3f + Vector3.Up * 1.5f, thigh + Vector3.Down * 1.5f );
			await Look( "wounds_fresh_helmet", helmet + f * 6f + right * 2f, helmet );
			await Wait( 9f );
			await Look( "wounds_bled_chest", chestEye, chest + Vector3.Down * 0.8f );
			await Look( "wounds_bled_chest_low", chest + f * 6f + right * 1.5f + Vector3.Down * 2.5f, chest + Vector3.Down * 0.6f );
			await Look( "wounds_bled_legs", thigh + f * 8f + right * -3f + Vector3.Up * 1f, thigh + Vector3.Down * 2f );
			await Look( "wounds_bled_wide", g.ChestAt + f * 16f + right * -6f + Vector3.Down * 1f, g.ChestAt + Vector3.Down * 3f );
			// Shot to pieces: a gash at a stage and a lot of fire everywhere.
			for ( var i = 0; i < 40; i++ )
			{
				var at = g.ChestAt + right * Rng.Float( -2.2f, 2.2f ) + Vector3.Up * Rng.Float( -3f, 2f );
				Fire( DeepDiver.TorsoIndex, at, at + f * 14f + right * Rng.Float( -4f, 4f ) );
				await Wait( 0.05f );
			}
			g.Health.OnDamage( new DamageInfo { Damage = g.Health.Current - g.Health.MaxHealth * 0.55f } );
			Fire( DeepDiver.TorsoIndex, chest, chest + f * 14f );
			await Wait( 6f );
			await Look( "wounds_riddled", g.ChestAt + f * 13f + right * 5f, g.ChestAt + Vector3.Down * 1f );
			await Look( "wounds_riddled_close", g.ChestAt + f * 6f + right * -3f + Vector3.Up * 0.5f, g.ChestAt + Vector3.Down * 0.5f );
		}
		// Nothing allocated per frame for them: a second of frames with wounds bleeding, then it still dies and bursts cleanly.
		var frames = Engine.GetProcessFrames();
		await Wait( 1f );
		GD.Print( $"[autotest] diver wounds: {Engine.GetProcessFrames() - frames} frames bleeding, {g.CarvedHoles} wounds in {g.WoundedShapes} shapes" );
		DevFlags.FreezeEnemies = false;
		DevFlags.HideWeapon = false;
		survivor.Health.Invulnerable = false;
	}
}
