using Godot;

/// <summary>
/// --rocketbot: Ram-Bot (the rifle shot leaves a tracer and a casing), the rocket jump robot. It carries the rifle, the shotgun and the Rocket Launcher (slot 3). A
/// rocket fired at a crab bursts on it and hurts it, and one beside it; a rocket at your feet as you jump throws you
/// well over a plain jump's height and costs no health. With --shots (a window) pictures of the launcher and a blast.
/// </summary>
public partial class AutoTest
{
	async Task RocketBotTest()
	{
		var a = await ToyArena( RobotClass.RamBot, "rocketbot_portrait" );
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var rocket = inventory.Weapons.FirstOrDefault( w => w.Rocket );
		Check( inventory.Weapons.Count == 3 && inventory.Weapons.Any( w => w.DisplayName == "Shotgun" ), $"Rocket-Bot carries {inventory.Weapons.Count} guns, not the rifle, shotgun and launcher" );
		Check( rocket is { Slot: 3 }, "Rocket-Bot has no Rocket Launcher in slot 3" );
		if ( rocket is null ) { Done(); return; }
		// The rifle's shot: a tracer and a casing flipping out.
		var rifle = inventory.Weapons.First( w => w.Slot == 1 );
		var (tracers, casings) = (RifleFeel.Tracers, RifleFeel.Casings);
		AimAt( a.Spot + a.Ahead * 20f + Vector3.Up * 1f );
		await Wait( 0.2f );
		rifle.TestFire();
		await Wait( 0.03f );
		if ( shots is not null ) await Shot( "rifle_tracer" );
		Check( RifleFeel.Tracers > tracers, "the rifle shot left no tracer" );
		Check( RifleFeel.Casings > casings || rifle.ViewModel is null, "the rifle shot threw no casing" );
		inventory.Select( rocket, force: true );
		rocket.InfiniteAmmo = true;
		await Wait( 0.6f );
		if ( shots is not null ) await Shot( "rocket_launcher" );

		// A rocket at a crab: it bursts on the crab, and the blast catches the one beside it.
		var crab = Crab( a, a.Spot + a.Ahead * 12f, 1000f );
		var side = Crab( a, a.Spot + a.Ahead * 12f + a.Side * 2.2f, 1000f );
		await Wait( 0.8f );
		await Face( a, CrabBody( crab ) );
		var blasts = RocketFx.Blasts;
		rocket.TestFire();
		await Wait( 0.1f );
		if ( shots is not null ) await Shot( "rocket_flying" );
		for ( var i = 0; i < 40 && RocketFx.Blasts == blasts; i++ ) await Wait( 0.05f );
		if ( shots is not null ) await Shot( "rocket_blast" );
		var hurt = 1000f - Hp( crab );
		var sideHurt = 1000f - Hp( side );
		GD.Print( $"[autotest] rocketbot: blasts {RocketFx.Blasts - blasts}; the crab lost {hurt:0}, the one beside it {sideHurt:0}" );
		Check( RocketFx.Blasts == blasts + 1, "the rocket never burst" );
		Check( hurt >= RocketFx.Damage * 0.9f, "the rocket did not hurt the crab it hit" );
		Check( sideHurt >= RocketFx.Damage * 0.9f, "the blast missed the crab beside it" );
		Clear( a );
		await Wait( 0.5f );

		// A plain jump, for comparison.
		Stand( a );
		await Wait( 0.4f );
		var ground = player.GlobalPosition.Y;
		player.Jump( Vector3.Up * player.JumpSpeed );
		var plain = 0f;
		for ( var i = 0; i < 60; i++ ) { await ToSignal( GetTree(), SceneTree.SignalName.PhysicsFrame ); plain = MathF.Max( plain, player.GlobalPosition.Y - ground ); }
		await Wait( 0.8f );

		// The rocket jump: jump, look at your feet and fire.
		Stand( a );
		await Wait( 0.4f );
		ground = player.GlobalPosition.Y;
		var health = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Current;
		AimAt( player.GlobalPosition + a.Ahead * 0.3f + Vector3.Down * 0.5f );
		await Wait( 0.1f );
		var jumps = RocketFx.Jumps;
		player.Jump( Vector3.Up * player.JumpSpeed );
		await ToSignal( GetTree(), SceneTree.SignalName.PhysicsFrame );
		rocket.TestFire();
		var high = 0f;
		for ( var i = 0; i < 150; i++ )
		{
			await ToSignal( GetTree(), SceneTree.SignalName.PhysicsFrame );
			high = MathF.Max( high, player.GlobalPosition.Y - ground );
			if ( i == 18 && shots is not null ) await Shot( "rocket_jump" );
		}
		var after = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Current;
		GD.Print( $"[autotest] rocketbot: plain jump {plain:0.00} m, rocket jump {high:0.00} m (throw {RocketFx.LastJump}); health {health:0} -> {after:0}" );
		Check( RocketFx.Jumps == jumps + 1, "the rocket at the robot's feet did not throw it" );
		Check( high > plain * 2.5f && high > 3f, $"the rocket jump only reached {high:0.00} m" );
		Check( after >= health, "the robot's own rocket hurt it" );
		Done();
	}
}
