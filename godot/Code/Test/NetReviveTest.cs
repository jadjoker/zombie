using Godot;

/// <summary>
/// --revive: downed and revived online. Run one copy with `--host` and one with `--join 127.0.0.1`. The joiner goes
/// down and the host revives it (enemies must leave a downed robot be); then the host goes down and the joiner revives
/// it; then the joiner goes down again and nobody comes, so it bleeds out.
/// </summary>
public partial class AutoTest
{
	async Task NetReviveTest()
	{
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		var host = Net.IsHost;
		GD.Print( $"[autotest] revive: {(host ? "hosting" : "joining")}" );
		PlayerController other = null;
		for ( var t = 0f; t < 40f && other is null; t += 0.25f )
		{
			await Wait( 0.25f );
			foreach ( var id in Net.Peers ) other = Net.RemoteOf( id ) ?? other;
		}
		Check( other is not null, "the other player's robot never showed up" );
		if ( other is null ) { Finish(); return; }
		DevFlags.FreezeEnemies = true;
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var them = other.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		// Both on the sea floor, a few metres apart (SkipDive leaves the robots up on the dock).
		if ( host ) { var (spot, _) = OpenLane( 10f ); player.GlobalPosition = spot + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; }
		else
		{
			for ( var t = 0f; t < 20f && other.GlobalPosition.Y > 100f; t += 0.1f ) await Wait( 0.1f );
			player.GlobalPosition = Nav.Closest( player, other.GlobalPosition + new Vector3( 5f, 0f, 0f ) ) + Vector3.Up * 0.1f;
			player.Velocity = Vector3.Zero;
		}
		await Wait( 3f );

		async Task<bool> Until( Func<bool> done, float seconds )
		{
			for ( var t = 0f; t < seconds; t += 0.05f ) { if ( done() ) return true; await Wait( 0.05f ); }
			return done();
		}
		async Task Beside( PlayerController who )
		{
			await Wait( 1f );   // its copy here has caught up with where it went down
			var to = who.GlobalPosition + new Vector3( 1.2f, 0.2f, 0.4f );
			player.GlobalPosition = to;
			player.Velocity = Vector3.Zero;
		}
		void Fall() => me.Health.OnDamage( new DamageInfo { Damage = 99999f, Position = player.GlobalPosition, Origin = player.GlobalPosition + Vector3.Forward } );

		if ( host )
		{
			// A: the joiner goes down; the host walks over and revives it.
			var seen = await Until( () => them.Downed, 20f );
			Check( seen, "the joiner's robot never showed as downed here" );
			Check( !them.IsAlive && !them.IsDead, "a downed robot should be neither up nor dead" );
			Check( PlayerSurvivor.FindNearestAlive( them.RealPosition ) != them, "enemies would still go for a downed robot" );
			await Beside( other );
			me.TestHoldUse = true;
			var started = Clock.Real;
			var up = await Until( () => !them.Downed, 8f );
			me.TestHoldUse = false;
			GD.Print( $"[autotest] revive: host revived the joiner {up} in {Clock.Real - started:0.0} s" );
			Check( up, "holding use beside the downed joiner never revived it" );
			// B: the host goes down; the joiner comes over.
			await Wait( 2f );
			player.GlobalPosition += new Vector3( 4f, 0f, 0f );
			Fall();
			GD.Print( $"[autotest] revive: host down {me.Downed}, dead {me.IsDead}" );
			Check( me.Downed && !me.IsDead, "the host's robot died instead of going down with a teammate up" );
			var raised = await Until( () => !me.Downed, 20f );
			GD.Print( $"[autotest] revive: host back up {raised} at {me.Health.Current:0} of {me.Health.MaxHealth:0}" );
			Check( raised && me.IsAlive, "the joiner never revived the host" );
			// C: the joiner goes down again and nobody comes.
			player.GlobalPosition += new Vector3( 15f, 0f, 0f );
			var downAgain = await Until( () => them.Downed, 20f );
			var dead = await Until( () => them.IsDead, PlayerSurvivor.BleedOutTime + 8f );
			GD.Print( $"[autotest] revive: the joiner down again {downAgain}, bled out {dead}" );
			Check( downAgain && dead, "the joiner left alone never bled out" );
		}
		else
		{
			// A: down, and wait for the host.
			Fall();
			GD.Print( $"[autotest] revive: joiner down {me.Downed}, dead {me.IsDead}" );
			Check( me.Downed && !me.IsDead, "the joiner's robot died instead of going down with a teammate up" );
			var helped = false;
			var raised = false;
			for ( var t = 0f; t < 25f && !raised; t += 0.05f )
			{
				await Wait( 0.05f );
				helped |= me.BeingRevived > 0f;
				raised = !me.Downed;
			}
			GD.Print( $"[autotest] revive: joiner back up {raised} at {me.Health.Current:0} of {me.Health.MaxHealth:0}, saw the revive coming {helped}" );
			Check( raised && me.IsAlive, "the host never revived the joiner" );
			Check( helped, "the joiner never saw the host's revive progress" );
			Check( MathF.Abs( me.Health.Current - me.Health.MaxHealth * PlayerSurvivor.ReviveShare ) < 2f, "a revived robot should get up with its revive share of health" );
			// B: the host goes down; go and get it up.
			var down = await Until( () => them.Downed, 20f );
			Check( down, "the host's robot never showed as downed here" );
			await Beside( other );
			me.TestHoldUse = true;
			var up = await Until( () => !them.Downed, 8f );
			me.TestHoldUse = false;
			Check( up, "holding use beside the downed host never revived it" );
			// C: down again, alone.
			await Wait( 2f );
			Fall();
			var dead = await Until( () => me.IsDead, PlayerSurvivor.BleedOutTime + 5f );
			GD.Print( $"[autotest] revive: joiner bled out {dead} (bleed-outs {PlayerSurvivor.BleedOuts})" );
			Check( dead && PlayerSurvivor.BleedOuts > 0, "a downed robot nobody came for never bled out" );
		}
		await Wait( 2f );
		Finish();
	}
}
