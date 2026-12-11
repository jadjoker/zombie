using Godot;

/// <summary>
/// --teamplay: teammate horseplay (#97) on one machine, with `TeamPlay.TestSelf` so the player's own tools act on their
/// own robot as a teammate's would: a pinball bumper pops it off, a Kraken eruption launches it, a black hole sucks it in
/// and spits it out, an Eel arc jumps to it from a crab beside it. --netteamplay (`--host` and `--join 127.0.0.1`): the
/// host's harpoon reels the joiner in, then Whiplash throws the joiner into the slam on a crab.
/// </summary>
public partial class AutoTest
{
	async Task TeamPlayTest()
	{
		await BotSetup( RobotClass.PinballBot );
		TeamPlay.TestSelf = true;
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var (spot, yaw) = OpenLane( 14f );
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		void Stand( Vector3 at ) { player.GlobalPosition = at + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; player.EyeAngles = new Angles( -5f, yaw, 0f ); }
		var scene = GetTree().CurrentScene;
		WeaponInventory Inv() => player.GetNode<WeaponInventory>( "WeaponInventory" );

		// Pinball bumper: walk into it and get popped off.
		Stand( spot );
		var pin = Inv().Weapons.FirstOrDefault( w => w.Bumpers ) ?? Inv().Current;
		var bumper = PopBumper.Throw( pin, player, spot + ahead * 3f + Vector3.Up * 0.5f, Vector3.Down * 0.1f );
		for ( var i = 0; i < 60 && !bumper.Landed; i++ ) await Wait( 0.05f );
		Stand( bumper.GlobalPosition - ahead * 0.7f );
		var rose = 0f;
		var from = player.GlobalPosition;
		for ( var i = 0; i < 30; i++ ) { await Wait( 0.03f ); rose = MathF.Max( rose, player.GlobalPosition.Y - from.Y ); }
		var pushed = player.GlobalPosition.Flat().DistanceTo( from.Flat() );
		GD.Print( $"[autotest] teamplay: bumper pops {TeamPlay.Bumps}, rose {rose:0.0} m, pushed {pushed:0.0} m" );
		Check( TeamPlay.Bumps > 0 && rose > 0.5f && pushed > 1f, "a pop bumper did not pop a teammate off it" );
		bumper.Break();

		// Kraken eruption under the robot: up it goes.
		RobotClass.Pick( RobotClass.KrakenBot, player );
		await Wait( 0.5f );
		Stand( spot );
		await Wait( 0.3f );
		var launches = TeamPlay.Launches;
		from = player.GlobalPosition;
		KrakenEruption.Fire( Inv().Current, player, from + Vector3.Up * 1.2f, Vector3.Down * 4f, 10f, KrakenFx.EruptRadius );
		rose = 0f;
		for ( var i = 0; i < 60; i++ ) { await Wait( 0.03f ); rose = MathF.Max( rose, player.GlobalPosition.Y - from.Y ); }
		GD.Print( $"[autotest] teamplay: eruption launches {TeamPlay.Launches - launches}, rose {rose:0.0} m" );
		Check( TeamPlay.Launches > launches && rose > 1.5f, "a Kraken eruption did not launch a teammate standing in it" );

		// Black hole: sucked in, then spat out.
		Stand( spot );
		await Wait( 0.8f );
		var hole = spot + ahead * 4.5f + Vector3.Up * 1.2f;
		BlackHole.Open( scene, hole, 50f, 3f, 1f, new Color( 0.5f, 1f, 0.3f ), player, null, 0 );
		var start = (player.GlobalPosition + Vector3.Up * 0.9f).DistanceTo( BlackHole.LastAt );
		var closest = start;
		for ( var i = 0; i < 60 && BlackHole.Detonated == 0; i++ ) { await Wait( 0.03f ); closest = MathF.Min( closest, (player.GlobalPosition + Vector3.Up * 0.9f).DistanceTo( BlackHole.LastAt ) ); }
		for ( var i = 0; i < 40 && BlackHole.Current is not null && IsInstanceValid( BlackHole.Current ); i++ ) await Wait( 0.05f );
		await Wait( 0.3f );
		var after = (player.GlobalPosition + Vector3.Up * 0.9f).DistanceTo( BlackHole.LastAt );
		GD.Print( $"[autotest] teamplay: black hole sucks {TeamPlay.Sucks}, spits {TeamPlay.Spits}; {start:0.0} m, closest {closest:0.0} m, after {after:0.0} m" );
		Check( TeamPlay.Sucks > 0 && closest < start - 1.5f, "a black hole did not suck a teammate in" );
		Check( TeamPlay.Spits > 0 && after > closest + 1.5f, "a black hole did not spit a teammate back out" );
		Check( !me.Health.IsDead && me.Health.Current >= me.Health.MaxHealth - 1f, "the black hole hurt a teammate" );

		// Eel arc: the beam on a crab beside the robot jumps to it.
		RobotClass.Pick( RobotClass.EelBot, player );
		await Wait( 0.5f );
		Stand( spot );
		var crab = JunkCrab.Spawn( scene, Nav.Closest( player, spot + ahead * 4f ), 5000f );
		await Wait( 0.6f );
		player.GlobalPosition = Nav.Closest( player, crab.GlobalPosition - ahead * 3f ) + Vector3.Up * 0.1f;
		LookAt( crab.GlobalPosition + Vector3.Up * 0.3f );
		var lance = Inv().Current;
		lance.TestBeam = true;
		var stunned = false;
		for ( var i = 0; i < 40 && TeamPlay.Zaps == 0; i++ ) { await Wait( 0.05f ); LookAt( crab.GlobalPosition + Vector3.Up * 0.3f ); }
		stunned = player.StunLeft > 0f;
		lance.TestBeam = false;
		GD.Print( $"[autotest] teamplay: eel zaps {TeamPlay.Zaps}, stunned {stunned}, health {me.Health.Current:0}" );
		Check( TeamPlay.Zaps == 1 && stunned, "the Eel's arc did not jump to a teammate by the crab" );
		Check( me.Health.Current >= me.Health.MaxHealth - 1f, "the Eel's arc hurt a teammate" );
		crab.QueueFree();
		// With --shots: how the pancake and the siphon's sucker look on a robot, from the side (third person).
		if ( shots is not null )
		{
			Stand( spot );
			await Wait( 0.5f );
			player.ThirdPerson = true;
			var at = player.GlobalPosition + Vector3.Up * 0.8f;
			var eye = at + ahead.Cross( Vector3.Up ) * 3.2f + ahead * 1.6f + Vector3.Up * 0.6f;
			var view = new Transform3D( Basis.LookingAt( (at - eye).Normalized(), Vector3.Up ), eye );
			player.CameraOverride = _ => view;
			await Wait( 0.3f );
			await Shot( "team_normal_local" );
			player.GetNode<PlayerRig>( "PlayerRig" ).Pancake( 1f );
			await Wait( 0.3f );
			await Shot( "team_pancake_local" );
			await Wait( 1.5f );
			TeamSucker.Stick( me, me, player.GlobalTransform.AffineInverse() * (TeamPlay.Body( me ) + ahead.Cross( Vector3.Up ) * 0.5f) );
			await Wait( 0.3f );
			await Shot( "team_siphon_local" );
			player.CameraOverride = null;
			player.ThirdPerson = false;
		}
		TeamPlay.TestSelf = false;
		await Wait( 0.5f );
		Finish();
	}

	async Task NetTeamPlayTest()
	{
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		var host = Net.IsHost;
		PlayerController Other() { foreach ( var id in Net.Peers ) if ( Net.RemoteOf( id ) is { } r && IsInstanceValid( r ) ) return r; return null; }
		for ( var t = 0f; t < 40f && Other() is null; t += 0.25f ) await Wait( 0.25f );
		Check( Other() is not null, "the other player's robot never showed up" );
		if ( Other() is null ) { Finish(); return; }
		DevFlags.FreezeEnemies = true;
		async Task<bool> Until( Func<bool> done, float seconds )
		{
			for ( var t = 0f; t < seconds; t += 0.05f ) { if ( done() ) return true; await Wait( 0.05f ); }
			return done();
		}
		// Where the joiner stands for each of the host's robots: metres ahead of the host (negative: behind).
		static float Ahead( RobotClass r ) => r == RobotClass.HookBot ? 9f : r == RobotClass.RamBot ? 4f : r == RobotClass.TridentBot ? -1.3f : r == RobotClass.ChefBot ? 1.6f : r == RobotClass.KrakenBot ? 4f : 1.5f;
		if ( host )
		{
			var (spot, yaw) = OpenLane( 22f );
			var ahead = new Angles( 0f, yaw, 0f ).Forward;
			var side = ahead.Cross( Vector3.Up ).SafeNormal();
			WeaponInventory Inv() => player.GetNode<WeaponInventory>( "WeaponInventory" );
			async Task<PlayerWeapon> Become( RobotClass robot, Func<PlayerWeapon, bool> which )
			{
				RobotClass.Pick( robot, player );
				await Wait( 0.6f );
				player.GlobalPosition = spot + Vector3.Up * 0.1f;
				player.Velocity = Vector3.Zero;
				player.EyeAngles = new Angles( 0f, yaw, 0f );
				var gun = Inv().Weapons.FirstOrDefault( which );
				Check( gun is not null, $"{robot.Name} has no weapon for its teammate test" );
				if ( gun is not null ) Inv().Select( gun );
				await Wait( 0.5f );
				return gun;
			}
			// Waits for the joiner to stand where it should for this robot, then a beat for the copy here to settle.
			async Task<bool> JoinerInPlace( RobotClass robot )
			{
				var want = spot + ahead * Ahead( robot );
				var ok = await Until( () => Other() is { } o && o.GlobalPosition.Flat().DistanceTo( want.Flat() ) < 1f, 25f );
				Check( ok, $"the joiner never stood in place for {robot.Name}" );
				player.GlobalPosition = spot + Vector3.Up * 0.1f;
				player.Velocity = Vector3.Zero;
				player.EyeAngles = new Angles( 0f, yaw, 0f );
				await Wait( 1f );
				return ok;
			}
			// With --shots: a still from the side of the joiner's robot (third person view of what this machine shows).
			async Task Look( string name )
			{
				if ( shots is null || Other() is not { } o ) return;
				var at = o.GlobalPosition + Vector3.Up * 0.8f;
				var eye = at + side * 4.5f + ahead * -1.5f + Vector3.Up * 1.2f;
				var view = new Transform3D( Basis.LookingAt( (at - eye).Normalized(), Vector3.Up ), eye );
				player.CameraOverride = _ => view;
				player.ThirdPerson = true;   // no gun in view
				await Wait( 0.05f );
				await Shot( name );
				player.CameraOverride = null;
				player.ThirdPerson = false;
			}
			// What this machine sees the joiner's robot do after a teammate tool: how far its copy moves and rises.
			async Task<(float Moved, float Rose)> Watch( float seconds, Vector3? start = null )
			{
				var from = start ?? Other().GlobalPosition;
				float moved = 0f, rose = 0f;
				for ( var t = 0f; t < seconds; t += 0.05f )
				{
					await Wait( 0.05f );
					if ( Other() is not { } o ) continue;
					moved = MathF.Max( moved, o.GlobalPosition.DistanceTo( from ) );
					rose = MathF.Max( rose, o.GlobalPosition.Y - from.Y );
				}
				return (moved, rose);
			}

			// 1. Hook-Bot's harpoon reels the joiner in.
			var harpoon = await Become( RobotClass.HookBot, w => w.HarpoonGun );
			await JoinerInPlace( RobotClass.HookBot );
			for ( var i = 0; i < 4; i++ ) { LookAt( Other().GlobalPosition + Vector3.Up * 0.9f ); await Wait( 0.05f ); }
			var sent = TeamPlay.Sent;
			harpoon.TestHarpoon();
			var seen = await Watch( 2.5f );
			GD.Print( $"[autotest] teamplay: host saw the harpooned joiner move {seen.Moved:0.0} m (sent {TeamPlay.Sent - sent})" );
			Check( TeamPlay.Sent > sent && seen.Moved > 4f, "the host never saw its harpoon reel the joiner in" );
			// 2. Whiplash throws the joiner into the slam on a crab.
			PlayerSkills.Of( player ).Set( SkillId.Whiplash, 1 );
			await JoinerInPlace( RobotClass.HookBot );
			var crab = JunkCrab.Spawn( GetTree().CurrentScene, Nav.Closest( player, spot + ahead * 8f + side * 2.5f ), 5000f );
			for ( var i = 0; i < 80 && (harpoon.IsReloading || harpoon.Ammo < harpoon.MagazineSize || harpoon.ActiveHarpoon is not null); i++ ) { if ( harpoon.Ammo < harpoon.MagazineSize && !harpoon.IsReloading && harpoon.ActiveHarpoon is null ) harpoon.TestReload(); await Wait( 0.05f ); }
			await Wait( 1f );
			for ( var i = 0; i < 4; i++ ) { LookAt( (Other().GlobalPosition + crab.GlobalPosition) * 0.5f + Vector3.Up * 0.5f ); await Wait( 0.05f ); }
			sent = TeamPlay.Sent;
			harpoon.TestHarpoon();
			seen = await Watch( 3f );
			GD.Print( $"[autotest] teamplay: host whip slams {HookFx.WhipSlams}, saw the joiner thrown {seen.Moved:0.0} m (sent {TeamPlay.Sent - sent})" );
			Check( HookFx.WhipSlams > 0 && TeamPlay.Sent > sent && seen.Moved > 1.5f, "the host never saw Whiplash throw the joiner into the slam" );
			crab.QueueFree();
			// 3. Rocket-Bot: a rocket at the joiner's feet throws it.
			var launcher = await Become( RobotClass.RamBot, w => w.Rocket );
			await JoinerInPlace( RobotClass.RamBot );
			for ( var i = 0; i < 4; i++ ) { LookAt( Other().GlobalPosition + ahead * 0.3f ); await Wait( 0.05f ); }
			var before = Other().GlobalPosition;
			launcher.TestFire();
			if ( shots is not null ) { await Wait( 0.35f ); await Look( "team_rocket" ); }
			seen = await Watch( 2f, before );
			GD.Print( $"[autotest] teamplay: host saw the rocketed joiner rise {seen.Rose:0.0} m, move {seen.Moved:0.0} m" );
			Check( seen.Rose > 1f, "the host never saw its rocket throw the joiner" );
			// 4. Trident-Bot surges with the joiner behind it: the joiner surfs along.
			await Become( RobotClass.TridentBot, w => true );
			await JoinerInPlace( RobotClass.TridentBot );
			var jet = player.GetNode<Jetpack>( "Jetpack" );
			jet.TestSurge( 0.7f );
			if ( shots is not null ) { await Wait( 0.3f ); await Look( "team_surf" ); }
			seen = await Watch( 3f );
			GD.Print( $"[autotest] teamplay: host surged {player.GlobalPosition.Flat().DistanceTo( spot.Flat() ):0.0} m, saw the joiner ride {seen.Moved:0.0} m" );
			Check( seen.Moved > 5f, "the host never saw the joiner surf its surge" );
			// 5. Chef-Bot's mallet squashes the joiner flat (seen here too).
			var mallet = await Become( RobotClass.ChefBot, w => w.Mallet );
			await JoinerInPlace( RobotClass.ChefBot );
			var squashed = TeamPlay.Squashed;
			var flat = 0f;
			mallet.TestSmash();
			var shot = false;
			for ( var t = 0f; t < 2f; t += 0.03f )
			{
				await Wait( 0.03f );
				if ( Other()?.GetNodeOrNull<PlayerRig>( "PlayerRig" ) is { } rig ) flat = MathF.Max( flat, rig.Flatness );
				if ( flat > 0.95f && !shot ) { shot = true; await Look( "team_pancake" ); }
			}
			GD.Print( $"[autotest] teamplay: host squashed {TeamPlay.Squashed - squashed}, saw the joiner's robot {flat:0.00} flat" );
			Check( TeamPlay.Squashed > squashed && flat > 0.9f, "the host never saw the mallet squash the joiner flat" );
			// 6. Captain-Bot fires the joiner from the cannon.
			var cannon = await Become( RobotClass.CaptainBot, w => w.ChainGun );
			await JoinerInPlace( RobotClass.CaptainBot );
			var shotsBefore = CaptainFx.Shots;
			before = Other().GlobalPosition;
			cannon.FireChainShot();
			if ( shots is not null ) { await Wait( 0.25f ); await Look( "team_fastball" ); }
			seen = await Watch( 2.5f, before );
			GD.Print( $"[autotest] teamplay: host fired the joiner {seen.Moved:0.0} m (shots {CaptainFx.Shots - shotsBefore}, chain shots in flight {GetTree().CurrentScene.FindChildren( "*", "ChainShot", true, false ).Count})" );
			Check( seen.Moved > 6f, "the host never saw its cannon fire the joiner" );
			// 7. Kraken-Bot's Siphon Gun on the joiner: a sucker drains it for ammo (the troll).
			var siphon = await Become( RobotClass.KrakenBot, w => w.Siphon );
			await JoinerInPlace( RobotClass.KrakenBot );
			for ( var i = 0; i < 4; i++ ) { LookAt( Other().GlobalPosition + Vector3.Up * 0.9f ); await Wait( 0.05f ); }
			var reserve = siphon.Reserve;
			var refuelled = TeamPlay.Refuelled;
			siphon.FireDart();
			var stuck = await Until( () => Other()?.GetNodeOrNull( "Team Sucker" ) is not null, 2f );
			if ( shots is not null && stuck ) { await Wait( 0.3f ); await Look( "team_siphon" ); }
			await Until( () => Other()?.GetNodeOrNull( "Team Sucker" ) is null, TeamPlay.SiphonTime + 3f );
			await Wait( 1f );
			GD.Print( $"[autotest] teamplay: host saw a sucker on the joiner {stuck}, refuelled {TeamPlay.Refuelled - refuelled} darts, reserve {reserve} to {siphon.Reserve}" );
			Check( stuck, "the host never saw its sucker on the joiner" );
			Check( TeamPlay.Refuelled - refuelled >= 6 && siphon.Reserve >= reserve + 6, "siphoning the joiner gave the Siphon Gun no ammo" );
			await Wait( 3f );
		}
		else
		{
			// Stands where the host's robot wants it (in front, or behind a Trident-Bot), facing the host's way.
			async Task Place()
			{
				var h = Other();
				var ahead = new Angles( 0f, h.EyeAngles.Yaw, 0f ).Forward;
				player.GlobalPosition = Nav.Closest( player, h.GlobalPosition + ahead * Ahead( h.Robot ) ) + Vector3.Up * 0.1f;
				player.Velocity = Vector3.Zero;
				player.EyeAngles = new Angles( 0f, h.EyeAngles.Yaw, 0f );
			}
			async Task Step( string what, RobotClass robot, Func<int> count, float minMove, bool rise = false )
			{
				await Until( () => Other() is { } h && h.GlobalPosition.Y < 100f && h.Robot == robot, 40f );
				await Wait( 1.2f );
				await Place();
				var before = count();
				var at = player.GlobalPosition;
				var got = await Until( () => count() > before, 30f );
				var moved = 0f;
				var rose = 0f;
				for ( var t = 0f; t < 2.5f; t += 0.05f ) { await Wait( 0.05f ); moved = MathF.Max( moved, player.GlobalPosition.DistanceTo( at ) ); rose = MathF.Max( rose, player.GlobalPosition.Y - at.Y ); }
				GD.Print( $"[autotest] teamplay: joiner {what} {got}, moved {moved:0.0} m, rose {rose:0.0} m, health {PlayerSurvivor.Local.Health.Current:0}" );
				Check( got && moved >= minMove && (!rise || rose > 1f), $"the joiner was not {what} ({got}, moved {moved:0.0} m, rose {rose:0.0} m)" );
				Check( PlayerSurvivor.Local.Health.Current >= PlayerSurvivor.Local.Health.MaxHealth - 1f, $"being {what} hurt the joiner" );
			}
			await Step( "reeled in by the harpoon", RobotClass.HookBot, () => TeamPlay.Yanks, 4f );
			await Wait( 1f );
			await Step( "thrown into the whip", RobotClass.HookBot, () => TeamPlay.Throws, 1.5f );
			await Step( "rocket jumped", RobotClass.RamBot, () => TeamPlay.Rockets, 0f, rise: true );
			await Step( "surfing the surge", RobotClass.TridentBot, () => TeamPlay.Surfs, 5f );
			var flat = 0f;
			var stunned = false;
			var before = TeamPlay.Pancakes;
			await Until( () => Other() is { } h && h.Robot == RobotClass.ChefBot, 40f );
			await Wait( 1.2f );
			await Place();
			var rig = player.GetNodeOrNull<PlayerRig>( "PlayerRig" );
			await Until( () => TeamPlay.Pancakes > before, 45f );
			for ( var t = 0f; t < 0.6f; t += 0.03f ) { flat = MathF.Max( flat, rig?.Flatness ?? 0f ); stunned |= player.StunLeft > 0f; await Wait( 0.03f ); }
			GD.Print( $"[autotest] teamplay: joiner pancaked {TeamPlay.Pancakes - before}, {flat:0.00} flat, stunned {stunned}" );
			Check( TeamPlay.Pancakes > before && flat > 0.9f && stunned, "the joiner was not squashed flat by the mallet" );
			await Step( "fired from the cannon", RobotClass.CaptainBot, () => TeamPlay.Fastballs, 6f );
			// The siphon: drained, never below the floor.
			await Until( () => Other() is { } k && k.Robot == RobotClass.KrakenBot, 40f );
			await Wait( 1.2f );
			await Place();
			var me = PlayerSurvivor.Local;
			me.Health.Current = me.Health.MaxHealth * 0.4f;   // near the floor, so it bottoms out
			var low = me.Health.Current;
			var got = await Until( () => TeamPlay.Siphoned > 0, 30f );
			for ( var t = 0f; t < TeamPlay.SiphonTime + 1f; t += 0.05f ) { await Wait( 0.05f ); low = MathF.Min( low, me.Health.Current ); }
			GD.Print( $"[autotest] teamplay: joiner siphoned {got}, lost {TeamPlay.SiphonedHealth:0} health, lowest {low:0} of {me.Health.MaxHealth:0}" );
			Check( got && TeamPlay.SiphonedHealth > 20f, "the Kraken's siphon never drained the joiner" );
			Check( low >= me.Health.MaxHealth * TeamPlay.SiphonFloor - 0.5f && !me.Downed, "the siphon drained the joiner past its floor" );
		}
		await Wait( 2f );
		Finish();
	}
}
