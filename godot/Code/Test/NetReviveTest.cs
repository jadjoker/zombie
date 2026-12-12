using Godot;

/// <summary>
/// --revive: downed and rebuilt online (#98). Run one copy with `--host` and one with `--join 127.0.0.1`. The joiner goes
/// down (enemies must leave a downed robot be); the host carries and throws it, then carries it onto the rebuild station.
/// Then the host goes down and the joiner carries it to the station. Then the joiner goes down and crawls onto the pad
/// alone (no rebuild without a teammate), and the host goes down too: nobody is left up, so both die.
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
		// The run's awards (#100): both runs counted, and the carrying and the high five win something.
		async Task Awards()
		{
			var both = await Until( () => RunAwards.Count >= 2, 20f );
			var text = RunAwards.Text;
			GD.Print( $"[autotest] awards: both runs in {both}: {text.Replace( "\n", " | " )}" );
			Check( both, "the teammate's run stats never arrived for the awards" );
			if ( shots is not null ) { await Wait( 0.5f ); await Shot( "run_awards" ); }
			Check( text.Contains( "AMBULANCE" ) && text.Contains( "BEST BUDS" ) && text.Contains( "PROFESSIONAL NAPPER" ), "the awards are missing the carrying, the high five or the downs" );
		}
		async Task Beside( PlayerController who )
		{
			await Wait( 1f );   // its copy here has caught up with where it went down
			var to = who.GlobalPosition + new Vector3( 1.2f, 0.2f, 0.4f );
			player.GlobalPosition = to;
			player.Velocity = Vector3.Zero;
		}
		// Walk (teleport) onto the rebuild station so what we carry hangs over its pad.
		async Task OnStation()
		{
			var at = RebuildStation.At!.Value;
			var ahead = new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward;
			player.GlobalPosition = at - ahead * PlayerSurvivor.CarryAhead + Vector3.Up * 0.1f;
			player.Velocity = Vector3.Zero;
			await Wait( 0.1f );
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
			var droneSeen = await Until( () => GhostDrone.Of( them ) is { Flying: true }, 4f );
			if ( droneSeen && shots is not null ) { await Wait( 1.2f ); await Look( "ghost_drone", GhostDrone.Of( them )!.GlobalPosition, new Vector3( 1.2f, 0f, 1.8f ) ); }
			await Until( () => GhostDrone.BeepsHeard > 0, 3f );
			GD.Print( $"[autotest] drone: the host saw the joiner's ghost drone {droneSeen}, positions heard {GhostDrone.Heard}, beeps heard {GhostDrone.BeepsHeard}" );
			Check( droneSeen && GhostDrone.Heard > 0, "the host never saw the downed joiner's ghost drone" );
			Check( GhostDrone.BeepsHeard > 0, "the host never heard the ghost drone beep" );
			await Look( "carry_floppy", other.GlobalPosition + Vector3.Up * 0.3f, new Vector3( 0f, 0f, 2.6f ) );
			// Carry and throw (user's ask 12/11): pick it up, walk off with it, throw it, then go and revive it.
			me.TestPickUp = them;
			var carried = await Until( () => me.Carrying == them && them.CarriedBy == me, 3f );
			Check( carried && player.HandsFull, "use beside the downed joiner never picked it up" );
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
			// Pick it up again and carry it onto the rebuild station.
			var station = await Until( () => RebuildStation.At is not null, 10f );
			Check( station, "the rebuild station never showed online" );
			await Beside( other );
			me.TestPickUp = them;
			await Until( () => me.Carrying == them, 3f );
			var rebuilt = RebuildStation.Rebuilt;
			var started = Clock.Real;
			await OnStation();
			if ( shots is not null ) { await Wait( 0.15f ); await Look( "rebuild_working", RebuildStation.At!.Value + Vector3.Up * 1.2f, new Vector3( 3.5f, 0f, 3f ) ); }
			var up = await Until( () => !them.Downed, 8f );
			await Wait( 0.3f );
			GD.Print( $"[autotest] rebuild: host carried the joiner onto the station, up {up} in {Clock.Real - started:0.0} s, dings {RebuildStation.Rebuilt - rebuilt}" );
			Check( up, "carrying the downed joiner onto the rebuild station never rebuilt it" );
			Check( RebuildStation.Rebuilt > rebuilt, "the host never saw the station rebuild the joiner" );
			Check( !player.HandsFull && me.Carrying is null, "the host still holds the rebuilt joiner" );
			if ( shots is not null ) await Look( "rebuild_done", them.Controller.GlobalPosition + Vector3.Up * 0.9f, new Vector3( 2.5f, 0f, 2.5f ) );
			// B: the host goes down away from the station; the joiner carries it there.
			await Wait( 2f );
			player.GlobalPosition = Nav.Closest( player, RebuildStation.At!.Value + new Vector3( 8f, 0f, 0f ) ) + Vector3.Up * 0.1f;
			await Wait( 1f );
			Fall();
			GD.Print( $"[autotest] revive: host down {me.Downed}, dead {me.IsDead}" );
			Check( me.Downed && !me.IsDead, "the host's robot died instead of going down with a teammate up" );
			var raised = await Until( () => !me.Downed, 20f );
			GD.Print( $"[autotest] revive: host back up {raised} at {me.Health.Current:0} of {me.Health.MaxHealth:0}" );
			Check( raised && me.IsAlive, "the joiner never carried the host to the station" );
			Check( MathF.Abs( me.Health.Current - me.Health.MaxHealth * RebuildStation.RebuildShare ) < 2f, "a rebuilt robot should get up with the station's share of health" );
			// D (#100): the host holds out a high five beside the joiner and the joiner meets it; then the joiner's fist bump
			// is left hanging.
			await Beside( other );
			await Wait( 0.5f );
			player.PlayEmote( Emote.HighFive );
			var met = await Until( () => DuoEmotes.Met > 0, 12f );
			var hitPose = player.Emote == Emote.HighFiveHit;
			if ( shots is not null ) { await Wait( 0.1f ); await Look( "duo_high_five", (player.GlobalPosition + other.GlobalPosition) * 0.5f + Vector3.Up * 1.4f, new Vector3( 2.6f, 0f, 0.3f ) ); }
			var facing = (other.GlobalPosition - player.GlobalPosition).Flat().Normalized().Dot( new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward.Flat().Normalized() );
			GD.Print( $"[autotest] duo: high five met {met}, the host in the hit pose {hitPose}, facing the joiner {facing:0.00}, {player.GlobalPosition.Flat().DistanceTo( other.GlobalPosition.Flat() ):0.00} m apart" );
			Check( met && hitPose, "the joiner never met the host's high five" );
			Check( facing > 0.9f, "the high fivers didn't face each other" );
			// Proximity voice (#101): the joiner talks (a test tone); it plays here from the joiner's robot.
			var heard = await Until( () => VoiceChat.FramesPlayed > 0 && VoiceChat.IsTalking( them.Controller.PeerId ), 15f );
			var voice = them.Controller.GetNodeOrNull<AudioStreamPlayer3D>( "Voice" );
			GD.Print( $"[autotest] voice: heard the joiner {heard}, packets {VoiceChat.Received}, frames played {VoiceChat.FramesPlayed}, from its robot {voice is not null}" );
			Check( heard && voice is not null, "the joiner's voice never played from its robot here" );
			var hung = await Until( () => DuoEmotes.Hanging > 0, 30f );
			Check( hung, "the host never saw the joiner left hanging" );
			if ( shots is not null ) await Look( "duo_left_hanging", other.GlobalPosition + Vector3.Up * 1.2f, new Vector3( 1.5f, 0f, 2.5f ) );
			// C: the joiner goes down on the pad by itself: no rebuild. Then the host goes down too: nobody is up, both die.
			player.GlobalPosition = Nav.Closest( player, RebuildStation.At!.Value + new Vector3( -8f, 0f, 0f ) ) + Vector3.Up * 0.1f;
			var downAgain = await Until( () => them.Downed, 20f );
			await Wait( 4f );
			var stillDown = them.Downed;
			GD.Print( $"[autotest] rebuild: the joiner alone on the pad still down {stillDown}" );
			Check( downAgain && stillDown, "a robot that crawled onto the pad alone was rebuilt" );
			Fall();
			var bothDead = await Until( () => them.IsDead && me.IsDead, 8f );
			GD.Print( $"[autotest] rebuild: nobody left up, both dead {bothDead} (host dead {me.IsDead}, joiner dead {them.IsDead})" );
			Check( bothDead, "with nobody left up, the downed robots should die" );
			await Awards();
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
			// The ghost drone (#99): pops out, flies off ahead and up, beeps, the camera rides it.
			var droneFlew = 0f;
			var cameraOnDrone = false;
			for ( var t = 0f; t < 60f && !raised; t += 0.05f )
			{
				await Wait( 0.05f );
				if ( GhostDrone.Of( me ) is { Flying: true } drone )
				{
					if ( droneFlew == 0f ) { GhostDrone.TestFly = new Vector3( 0f, 0.5f, 1f ); GhostDrone.TestBeep = true; }
					if ( droneFlew > 3f ) GhostDrone.TestFly = null;
					droneFlew = MathF.Max( droneFlew, MathF.Max( 0.01f, drone.GlobalPosition.DistanceTo( player.GlobalPosition ) ) );
					cameraOnDrone |= player.Camera.GlobalPosition.DistanceTo( drone.GlobalPosition ) < 0.2f;
				}
				helped |= me.RebuildProgress > 0f;
				raised = !me.Downed;
				if ( me.CarriedBy is { } c ) { if ( wasCarried ) maxCarryGap = MathF.Max( maxCarryGap, player.GlobalPosition.DistanceTo( c.HoldPoint() ) ); wasCarried = true; }
				farthest = MathF.Max( farthest, player.GlobalPosition.Flat().DistanceTo( downAt.Flat() ) );
			}
			GhostDrone.TestFly = null;
			GD.Print( $"[autotest] drone: flew up to {droneFlew:0.0} m from the body, camera on it {cameraOnDrone}, beeps {GhostDrone.Beeps}, back in after the rebuild {GhostDrone.Of( me ) is not { Flying: true } && player.DroneView is null}" );
			Check( droneFlew > 2f && droneFlew <= GhostDrone.Leash + 1f, $"the downed joiner's ghost drone never flew off ({droneFlew:0.0} m)" );
			Check( cameraOnDrone, "the downed joiner's camera never rode its ghost drone" );
			Check( GhostDrone.Beeps > 0, "the ghost drone never beeped" );
			Check( GhostDrone.Of( me ) is not { Flying: true } && player.DroneView is null, "the ghost drone stayed out after the rebuild" );
			GD.Print( $"[autotest] carry: joiner carried {wasCarried} (off the hold point by up to {maxCarryGap:0.00} m), went {farthest:0.0} m, landings {PlayerSurvivor.Landings}" );
			Check( wasCarried && maxCarryGap < 0.6f, $"the joiner was never carried here, or hung {maxCarryGap:0.00} m off the host's hold point" );
			Check( PlayerSurvivor.Landings > 0 && farthest > 4f, $"the joiner's throw never landed it away ({farthest:0.0} m, landings {PlayerSurvivor.Landings})" );
			GD.Print( $"[autotest] rebuild: joiner back up {raised} at {me.Health.Current:0} of {me.Health.MaxHealth:0}, saw the rebuild coming {helped}" );
			Check( raised && me.IsAlive, "the host never got the joiner rebuilt" );
			Check( helped, "the joiner never saw its rebuild progress" );
			Check( MathF.Abs( me.Health.Current - me.Health.MaxHealth * RebuildStation.RebuildShare ) < 2f, "a rebuilt robot should get up with the station's share of health" );
			// B: the host goes down; carry it onto the station.
			var down = await Until( () => them.Downed, 20f );
			Check( down, "the host's robot never showed as downed here" );
			await Beside( other );
			me.TestPickUp = them;
			var picked = await Until( () => me.Carrying == them, 3f );
			Check( picked, "the joiner never picked up the downed host" );
			var rebuilt = RebuildStation.Rebuilt;
			await OnStation();
			var up = await Until( () => !them.Downed, 8f );
			await Wait( 0.3f );
			GD.Print( $"[autotest] rebuild: joiner carried the host onto the station, up {up}, dings {RebuildStation.Rebuilt - rebuilt}" );
			Check( up && RebuildStation.Rebuilt > rebuilt, "carrying the downed host onto the station never rebuilt it" );
			// D (#100): meet the host's high five, then hold out a fist bump nobody meets.
			var offered = await Until( () => DuoEmotes.Partner == them && them.Controller.Emote == Emote.HighFive, 15f );
			Check( offered, "the host's high five never showed in reach here" );
			DuoEmotes.TestMeet = true;
			var met = await Until( () => DuoEmotes.Met > 0, 3f );
			GD.Print( $"[autotest] duo: met the host's high five {met}, in the hit pose {player.Emote == Emote.HighFiveHit}" );
			Check( met && player.Emote == Emote.HighFiveHit, "meeting the host's high five didn't play it here" );
			VoiceChat.TestTalk = true;
			await Wait( 1.5f );
			VoiceChat.TestTalk = false;
			GD.Print( $"[autotest] voice: the joiner sent {VoiceChat.Sent} packets" );
			Check( VoiceChat.Sent > 0, "talking never sent any voice" );
			await Wait( 0.5f );
			player.PlayEmote( Emote.FistBump );
			var hung = await Until( () => DuoEmotes.Hanging > 0, 10f );
			GD.Print( $"[autotest] duo: the fist bump was left hanging {hung}" );
			Check( hung, "a fist bump nobody met was never left hanging" );
			// C: down again, then crawl onto the pad alone: it must not rebuild. Then wait to die with the host.
			await Wait( 2f );
			Fall();
			await Wait( 0.5f );
			player.GlobalPosition = RebuildStation.At!.Value + Vector3.Up * 0.3f;
			await Wait( 3f );
			Check( me.Downed && me.RebuildProgress == 0f, "a robot alone on the pad started to rebuild" );
			var dead = await Until( () => me.IsDead, 45f );
			GD.Print( $"[autotest] rebuild: joiner died with nobody up {dead}" );
			Check( dead, "a downed robot with nobody left up never died" );
			await Awards();
		}
		await Wait( 2f );
		Finish();
	}
}
