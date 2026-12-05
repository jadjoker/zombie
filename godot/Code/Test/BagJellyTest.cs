using Godot;

/// <summary>
/// The bag jelly (--bagjelly, issue #62): a wave mob on the shore and the wreck, one at a time; it drifts to the
/// player's head and wraps it, the robot floats up helpless with the crinkled-plastic edge on screen and the "pop the
/// bag" cue; the robot's own melee pops it and drops them; a shot (a teammate's rescue) pops it too without hurting the
/// wrapped player; drifting it just takes damage and dies as one wave kill. With --shots (a window), pictures of it
/// drifting, wrapped round the robot's head (third person) and of the view from inside.
/// </summary>
public partial class AutoTest
{
	async Task BagJellyTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var d = WaveDirector.Current;
		d.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		await WaitForNav();
		var (open, yaw) = OpenLane( 12f );
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		player.EyeAngles = new Angles( 0f, yaw, 0f );
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		var side = new Vector3( -ahead.Z, 0f, ahead.X );
		void Hold() { if ( !player.Scripted ) player.GlobalPosition = player.GlobalPosition with { X = open.X, Z = open.Z }; }

		// A wave mob of the first two stages, one at a time.
		Check( WaveDirector.Spawners.ContainsKey( WaveDirector.EnemyKind.BagJelly ) && d.MaxBags == 1 && d.SpawnBags, "the bag jelly is not in the wave mix, or more than one can be out" );
		var kills = d.Kills;
		var bag = d.SpawnAt( WaveDirector.EnemyKind.BagJelly, open + ahead * 7f, open ) as BagJelly;
		await Wait( 0.3f );
		GD.Print( $"[autotest] bagjelly: spawned {bag?.GetType().Name ?? "nothing"}, health {bag?.Health?.MaxHealth ?? 0:0}, {bag?.GlobalPosition.Y - open.Y ?? 0:0.0} m up" );
		Check( bag is not null && bag.IsEnemy, "the wave's bag jelly spawn made nothing" );
		if ( bag is null ) { GD.Print( "[autotest] done" ); GetTree().Quit(); return; }
		if ( shots is not null )
		{
			DevFlags.FreezeEnemies = true;
			var eye = bag.Centre + bag.GlobalBasis * new Vector3( 0.5f, 0.2f, -1.6f );
			Transform3D? look = new Transform3D( Shapes.LookAt( bag.Centre - eye ), eye );
			player.CameraOverride = _ => look;
			player.ThirdPerson = true;
			await Wait( 0.2f );
			await Shot( "bagjelly" );
			player.CameraOverride = null;
			player.ThirdPerson = false;
			DevFlags.FreezeEnemies = false;
		}

		// It drifts to the head and wraps it.
		for ( var t = 0f; t < 14f && !bag.Wrapping; t += 0.05f ) { Hold(); await Wait( 0.05f ); }
		var startY = player.GlobalPosition.Y;
		GD.Print( $"[autotest] bagjelly: wrapped {bag.Wrapping}, held {player.Scripted}, this player {bag.WrapsLocal}" );
		Check( bag.Wrapping && player.Scripted && bag.WrapsLocal, "the bag jelly never wrapped the player's head" );

		// Full of gas, the robot floats up, the bag on its head, the screen edge crinkled and the cue up.
		await Wait( 2.6f );
		var risen = player.GlobalPosition.Y - startY;
		var onHead = bag.GlobalPosition.DistanceTo( PlayerRig.HeadOf( player ) );
		GD.Print( $"[autotest] bagjelly: floated {risen:0.0} m up, bag {onHead:0.00} m from the head, fill {bag.Fill:0.00}, screen edge {BagCrinkle.Shown:0.00}, cue {HudOverlays.BagPromptShown}" );
		Check( risen > 1f && player.Scripted, $"the wrapped robot did not float up ({risen:0.0} m)" );
		Check( onHead < 0.7f, $"the bag is not on the robot's head ({onHead:0.00} m off)" );
		Check( BagCrinkle.Shown > 0.3f && HudOverlays.BagPromptShown, "no crinkled plastic on screen or no cue while wrapped" );
		if ( shots is not null )
		{
			await Shot( "bagjelly_view" );
			var head = PlayerRig.HeadOf( player );
			Transform3D? view = new Transform3D( Shapes.LookAt( head - (head + side * 2.2f - ahead * 1.2f + Vector3.Down * 0.3f) ), head + side * 2.2f - ahead * 1.2f + Vector3.Down * 0.3f );
			player.CameraOverride = _ => view;
			player.ThirdPerson = true;
			await Wait( 0.3f );
			await Shot( "bagjelly_wrapped" );
			player.CameraOverride = null;
			player.ThirdPerson = false;
		}

		// The robot's own melee pops it and drops them.
		var melee = player.GetNode<PlayerMelee>( "PlayerMelee" );
		var meleePops = BagJelly.MeleePops;
		var peak = player.GlobalPosition.Y;
		melee.TestSwing();
		for ( var t = 0f; t < 0.8f && IsInstanceValid( bag ) && !bag.IsDead; t += 0.02f ) await Wait( 0.02f );
		await Wait( 1.2f );
		var dropped = peak - player.GlobalPosition.Y;
		GD.Print( $"[autotest] bagjelly: melee pops +{BagJelly.MeleePops - meleePops}, free {!player.Scripted}, dropped {dropped:0.0} m, wave kills +{d.Kills - kills}, crinkle {BagCrinkle.Shown:0.00}" );
		Check( BagJelly.MeleePops > meleePops && (!IsInstanceValid( bag ) || bag.IsDead), "a melee strike did not pop the bag" );
		Check( !player.Scripted && dropped > 0.4f, $"popping the bag did not drop the robot ({dropped:0.0} m)" );
		Check( d.Kills - kills == 1, "the popped bag did not count as a wave kill" );
		Check( !HudOverlays.BagPromptShown && BagCrinkle.Shown < 0.2f, "the cue or the plastic stayed on screen after the pop" );
		for ( var t = 0f; t < 4f && !player.IsOnGround; t += 0.05f ) await Wait( 0.05f );

		// A teammate's shot pops it too, and never hurts the wrapped player.
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		var second = d.SpawnAt( WaveDirector.EnemyKind.BagJelly, open + ahead * 3f, open ) as BagJelly;
		await Wait( 0.3f );
		second?.ForceWrap( survivor );
		await Wait( 1f );
		survivor.Health.Invulnerable = false;
		survivor.Health.Heal( 9999f );
		var hp = survivor.Health.Current;
		var shotPops = BagJelly.ShotPops;
		var part = CreaturePart.All.FirstOrDefault( p => p.Creature == second && p.Index == 0 );
		part?.ReceiveShot( 5f, part, -ahead, part.GlobalPosition, player.GlobalPosition + ahead * 4f, survivor, true );
		await Wait( 0.3f );
		GD.Print( $"[autotest] bagjelly: a 5 shot on the wrapped bag: popped {second is null || !IsInstanceValid( second ) || second.IsDead}, shot pops +{BagJelly.ShotPops - shotPops}, free {!player.Scripted}, player lost {hp - survivor.Health.Current:0.0}" );
		Check( second is not null && BagJelly.ShotPops > shotPops && !player.Scripted, "shooting the bag off the player's head did not pop it" );
		Check( survivor.Health.Current >= hp - 0.01f, "the shot that popped the bag hurt the wrapped player" );
		survivor.Health.Invulnerable = true;

		// Drifting it just takes damage.
		var third = d.SpawnAt( WaveDirector.EnemyKind.BagJelly, open + ahead * 10f, open ) as BagJelly;
		await Wait( 0.3f );
		var body = CreaturePart.All.FirstOrDefault( p => p.Creature == third && p.Index == 0 );
		var before = third?.Health.Current ?? 0f;
		body?.ReceiveShot( 10f, body, -ahead, body.GlobalPosition, player.GlobalPosition, survivor, true );
		await Wait( 0.1f );
		GD.Print( $"[autotest] bagjelly: a 10 shot on a drifting bag took {before - (third?.Health.Current ?? 0f):0.0} of {third?.Health.MaxHealth ?? 0:0}" );
		Check( third is not null && !third.IsDead && before - third.Health.Current > 9f, "a drifting bag did not just take the shot's damage" );
		third?.Health.OnDamage( new DamageInfo { Damage = 1_000_000f, Attacker = survivor } );
		await Wait( 3f );
		GD.Print( $"[autotest] bagjelly: left {BagJelly.All.Count} bags, {GetTree().CurrentScene.FindChildren( "Bag Scrap", "", true, false ).Count} scraps, held {player.Scripted}" );
		Check( BagJelly.All.Count == 0 && !player.Scripted, "bags were left after they died, or the player was left held" );

		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
