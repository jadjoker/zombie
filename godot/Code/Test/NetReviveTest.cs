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
		// With --shots: a still from beside, at this point, looking at `at`.
		async Task Look( string name, Vector3 at, Vector3 side )
		{
			if ( shots is null ) return;
			// `side`: X to the host's right, Z ahead of it.
			var face = new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward;
			var eye = at + face.Cross( Vector3.Up ) * side.X + face * side.Z + Vector3.Up * 0.6f;
			var view = new Transform3D( Basis.LookingAt( (at - eye).Normalized(), Vector3.Up ), eye );
			player.ThirdPerson = true;
			player.CameraOverride = _ => view;
			await Wait( 0.05f );
			await Shot( name );
			player.CameraOverride = null;
			player.ThirdPerson = false;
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
			await Wait( 1f );
			await Look( "carry_floppy", other.GlobalPosition + Vector3.Up * 0.3f, new Vector3( 0f, 0f, 2.6f ) );
			// Carry and throw (user's ask 12/11): pick it up, walk off with it, throw it, then go and revive it.
			me.TestPickUp = them;
			var carried = await Until( () => me.Carrying == them && them.CarriedBy == me, 3f );
			Check( carried && player.HandsFull, "tapping use beside the downed joiner never picked it up" );
			for ( var i = 0; i < 20; i++ ) { player.GlobalPosition += new Vector3( 0.15f, 0f, 0f ); await Wait( 0.05f ); }
			await Wait( 0.6f );
			var held = other.GlobalPosition.DistanceTo( me.HoldPoint() );
			GD.Print( $"[autotest] carry: the carried joiner is {held:0.00} m from the host's hold point" );
			Check( held < 0.5f, $"the carried joiner hangs {held:0.00} m from the host's hold point" );
			await Look( "carry_held", player.GlobalPosition + Vector3.Up * 1f, new Vector3( 2.2f, 0f, 2.4f ) );
			var thrownFrom = other.GlobalPosition;
			var frontSide = new Vector3( 5f, 0f, 1.5f );
			me.TestThrow = true;
			if ( shots is not null ) { await Wait( 0.15f ); await Look( "carry_thrown", other.GlobalPosition, frontSide ); }
			await Wait( 2.5f );
			await Look( "carry_landed", other.GlobalPosition + Vector3.Up * 0.3f, new Vector3( 0f, 0f, 2.6f ) );
			var flew = other.GlobalPosition.Flat().DistanceTo( thrownFrom.Flat() );
			GD.Print( $"[autotest] carry: the throw sent the joiner {flew:0.0} m (throws {PlayerSurvivor.Throws}), hands full {player.HandsFull}" );
			Check( PlayerSurvivor.Throws > 0 && !player.HandsFull && me.Carrying is null, "the throw didn't let go of the joiner" );
			Check( flew > 3f, $"the thrown joiner only went {flew:0.0} m" );
			Check( them.Downed, "a thrown robot should still be down" );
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
			var wasCarried = false;
			var downAt = player.GlobalPosition;
			var maxCarryGap = 0f;
			var farthest = 0f;
			for ( var t = 0f; t < 35f && !raised; t += 0.05f )
			{
				await Wait( 0.05f );
				helped |= me.BeingRevived > 0f;
				if ( !raised && !me.Downed ) GD.Print( $"[autotest] carry: joiner raised with {me.BleedLeft:0.0} s of bleed-out left" );
				raised = !me.Downed;
				if ( me.CarriedBy is { } c ) { if ( wasCarried ) maxCarryGap = MathF.Max( maxCarryGap, player.GlobalPosition.DistanceTo( c.HoldPoint() ) ); wasCarried = true; }
				farthest = MathF.Max( farthest, player.GlobalPosition.Flat().DistanceTo( downAt.Flat() ) );
			}
			GD.Print( $"[autotest] carry: joiner carried {wasCarried} (off the hold point by up to {maxCarryGap:0.00} m), went {farthest:0.0} m, landings {PlayerSurvivor.Landings}" );
			Check( wasCarried && maxCarryGap < 0.6f, $"the joiner was never carried here, or hung {maxCarryGap:0.00} m off the host's hold point" );
			Check( PlayerSurvivor.Landings > 0 && farthest > 4f, $"the joiner's throw never landed it away ({farthest:0.0} m, landings {PlayerSurvivor.Landings})" );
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
