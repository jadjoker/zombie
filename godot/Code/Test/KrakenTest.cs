using System.Linq;
using Godot;

/// <summary>
/// --krakenbot (issue #52): a left hold grips the crab in front (lifted, not hurt), the power bar runs to red and back, letting
/// go slams it for more the fuller the bar, a tap slams for little and costs a shared round, a Cave Warden is never gripped; an eruption launches a crab and only
/// staggers a heavy one (the shared boss stagger refuses a second inside its gap); a right click tap fires a stake and a
/// hold squeezes (a crush kill pops and splashes the crab beside it, an airborne crab can't be squeezed); siphon darts
/// stick (three a mob) and drain, healing within the cap, a rip pops them all and pulls, Spreading Suckers jump, Feeding Frenzy heals; the vault flings the robot forward and lands; Call of the Deep comes with the vault and lands where it lands; nothing is squeezed before Squeezin', and a squeezed mob is held still, then thrown by an eruption.
/// What flies is the Whiplash's list (`HookFx.WhipThrowable`), whatever its health: a Cave Warden only staggers.
/// </summary>
public partial class AutoTest
{
	async Task KrakenBotTest()
	{
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var a = await ToyArena( RobotClass.KrakenBot, "krakenbot_portrait" );
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var gun = inventory.Weapons.FirstOrDefault( w => w.OctoGun );
		var siphon = inventory.Weapons.FirstOrDefault( w => w.Siphon );
		Check( gun is not null && siphon is not null, "Kraken-Bot has no octopus gun or siphon gun" );
		Check( inventory.Weapons.All( w => !w.Anchor ), "Kraken-Bot still carries the anchor (it is Captain-Bot's)" );
		Check( me.Health.MaxHealth == RobotClass.KrakenBot.BaseHealth, $"Kraken-Bot's health is {me.Health.MaxHealth}" );
		Check( MathF.Abs( KrakenFx.Bonus( 2f, 2f, 2f ) - KrakenFx.BonusCap ) < 0.001f, "stacked kraken bonuses are not capped" );
		if ( gun is null || siphon is null ) { Done(); return; }
		var skills = PlayerSkills.Of( player );
		var jet = player.GetNode<Jetpack>( "Jetpack" );
		inventory.Select( gun, force: true );
		gun.InfiniteAmmo = true;
		await Wait( 0.4f );
		// The paint rides the skin: rest pose UVs, no triplanar (it slid over the limbs as they bent, PaintUv).
		var bodies = player.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().Where( m => PaintUv.IsPinned( m.Mesh ) ).ToList();
		var sliding = bodies.SelectMany( m => Enumerable.Range( 0, m.Mesh.GetSurfaceCount() ).Select( i => m.GetSurfaceOverrideMaterial( i ) ) ).OfType<StandardMaterial3D>().Count( m => m.Uv1Triplanar );
		GD.Print( $"[autotest] krakenbot: paint pinned on {bodies.Count} meshes, {sliding} surfaces still triplanar" );
		Check( bodies.Count > 0 && sliding == 0, "the robot's paint is not pinned to its skin" );

		// ---- Grip: a left hold grabs the crab in front (auto aim), lifts it, and the bar runs up and back down ----
		var gripped = Crab( a, a.Spot + a.Ahead * 6f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( gripped ) );
		var launched = KrakenFx.Launched;
		var floorY = gripped.GlobalPosition.Y;
		gun.TestLeft = true;
		for ( var i = 0; i < 60 && !gun.GripHolding; i++ ) await Wait( 0.02f );
		Check( gun.GripHolding && gun.GripVictim == gripped && KrakenSqueeze.Of( gripped )?.Gripping == true, "a left hold did not grab the crab in front" );
		await Wait( 0.4f );
		var lifted = gripped.GlobalPosition.Y - floorY;
		Check( lifted > 0.5f, $"the gripped crab was not lifted ({lifted:0.00} m)" );
		Check( Hp( gripped ) >= 799f, "the grip squeezed the crab (it should only hold)" );
		// The bar bounces: it rises to red, then falls back toward green.
		var hp = 0f;
		var barPeak = 0f;
		var fell = false;
		float lowAt = 99f, highAt = -99f;
		for ( var t = 0f; t < KrakenFx.GripCycle * 1.6f; t += 0.03f )
		{
			var p = gun.GripPower;
			var y = gripped.GlobalPosition.Y - floorY;
			if ( p < 0.25f ) lowAt = MathF.Min( lowAt, y );
			if ( p > 0.85f ) highAt = MathF.Max( highAt, y );
			if ( p > barPeak ) barPeak = p;
			else if ( barPeak > 0.9f && p < barPeak - 0.15f ) fell = true;
			await Wait( 0.03f );
		}
		if ( shots is not null ) await Shot( "kraken_grip" );
		Check( barPeak > 0.9f && fell, $"the grip bar did not run up to red and bounce back (peak {barPeak:0.00})" );
		GD.Print( $"[autotest] krakenbot: held {lowAt:0.00} m up near green, {highAt:0.00} m near red" );
		Check( highAt > lowAt + 1f, $"the gripped crab did not rise with the bar ({lowAt:0.00} m at green, {highAt:0.00} m at red)" );
		// Let go near the top: thrown to the floor for close to full damage.
		for ( var i = 0; i < 120 && gun.GripHolding && gun.GripPower < 0.92f; i++ ) await Wait( 0.01f );
		var before = Hp( gripped );
		gun.TestLeft = false;
		await Wait( 0.1f );
		var lost = before - Hp( gripped );
		var want = MathX.Lerp( KrakenFx.GripMin, KrakenFx.GripMax, gun.LastGripPower ) * (gun.CurrentDamage / KrakenFx.GripMax);
		GD.Print( $"[autotest] krakenbot: grips {KrakenFx.Grips}, grabs {KrakenFx.Grabs}, slams {KrakenFx.Slams}, lifted {lifted:0.00} m, bar peak {barPeak:0.00}, let go at {gun.LastGripPower:0.00}, the crab lost {lost:0} (want {want:0})" );
		Check( lost >= want * 0.9f && gun.LastGripPower > 0.85f, "letting go near red did not slam the crab for near full damage" );
		Check( KrakenFx.Launched > launched, "the slam did not throw the crab" );
		await Wait( 1.5f );
		Clear( a );

		// ---- Tap: grabs and slams at once, at the bar's bottom (low damage); it costs one shared round ----
		var tapped = Crab( a, a.Spot + a.Ahead * 4f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( tapped ) );
		gun.InfiniteAmmo = false;
		gun.SetNetAmmo( 1 );
		var reserve = gun.Reserve;
		var tapHp = Hp( tapped );
		gun.TestLeft = true;
		await Wait( 0.05f );
		gun.TestLeft = false;
		for ( var i = 0; i < 60 && gun.LastGripPower > 0.3f; i++ ) await Wait( 0.02f );
		await Wait( 0.6f );
		var tapLost = tapHp - Hp( tapped );
		GD.Print( $"[autotest] krakenbot: tap let go at {gun.LastGripPower:0.00}, the crab lost {tapLost:0}; ammo {gun.Ammo}/{gun.Reserve} (was 1/{reserve}), reloading {gun.IsReloading}" );
		Check( tapLost > 0f && tapLost < KrakenFx.GripMax * 0.6f * (gun.CurrentDamage / KrakenFx.GripMax), "a tap did not slam the crab for low damage" );
		Check( gun.Ammo == 0 || gun.IsReloading || gun.Reserve < reserve, "a grab did not cost a round from the shared 3/36" );
		gun.InfiniteAmmo = true;
		gun.SetNetAmmo( gun.MagazineSize );
		await Wait( 1f );
		Clear( a );

		// ---- A slam that kills: smashed into the floor first, the burst goes off down there (user's ask) ----
		var doomed = Crab( a, a.Spot + a.Ahead * 5f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( doomed ) );
		var smashKills = KrakenFlight.SmashKills;
		gun.TestLeft = true;
		for ( var i = 0; i < 60 && !gun.GripHolding; i++ ) await Wait( 0.02f );
		Check( gun.GripHolding && gun.GripVictim == doomed, "a left hold did not grab the crab to smash" );
		doomed.Health.ResetTo( 20f );
		await Wait( 0.7f );
		gun.TestLeft = false;
		for ( var i = 0; i < 100 && KrakenFlight.SmashKills == smashKills; i++ ) await Wait( 0.02f );
		GD.Print( $"[autotest] krakenbot: killing slam, dead {doomed.IsDead}, burst {KrakenFlight.LastSmashHeight:0.00} m off the floor" );
		Check( KrakenFlight.SmashKills > smashKills && doomed.IsDead, "a killing slam did not smash the crab into the floor and burst it there" );
		Check( KrakenFlight.LastSmashHeight < 1.2f, $"the killing slam burst {KrakenFlight.LastSmashHeight:0.00} m up, not on the floor" );
		await Wait( 0.5f );
		Clear( a );

		// ---- A slammed eel rests up off the floor; one under the map comes back up (playtest: they sank into the sand) ----
		var pack = SixPack.Spawn( GetTree().CurrentScene, a.Spot + a.Ahead * 5f + Vector3.Up * 2.5f, 600f );
		await Wait( 0.3f );
		pack.ForceSnap();
		await Wait( 0.3f );
		var slammed = pack.Eels.First( e => IsInstanceValid( e ) && !e.IsDead );
		var sunkEel = pack.Eels.Last( e => IsInstanceValid( e ) && !e.IsDead );
		KrakenFlight.Launch( player, gun, slammed, Vector3.Down * 20f );
		var unstuck = Creature.Unstuck;
		var under = sunkEel.GlobalPosition with { Y = KrakenFx.Ground( sunkEel, sunkEel.GlobalPosition ).Y - 3f };
		sunkEel.GlobalPosition = under;
		await Wait( 1.2f );
		float Above( Bloober e ) => IsInstanceValid( e ) && !e.IsDead ? e.GlobalPosition.Y - KrakenFx.Ground( e, e.GlobalPosition ).Y : 9f;
		GD.Print( $"[autotest] krakenbot: slammed eel {Above( slammed ):0.00} m up, sunkEel eel {Above( sunkEel ):0.00} m up, unstuck {Creature.Unstuck - unstuck}" );
		Check( Above( slammed ) > 0.3f, "a slammed eel sank into the floor" );
		Check( Above( sunkEel ) > 0.3f && IsInstanceValid( sunkEel ) && sunkEel.GlobalPosition.Y > under.Y + 2f, "an eel under the floor did not come back up" );
		foreach ( var e in pack.Eels ) if ( IsInstanceValid( e ) ) e.QueueFree();
		if ( IsInstanceValid( pack ) ) pack.QueueFree();

		// ---- A shark batted or slammed into the sand comes back up (playtest: anchored sharks glitched into the floor) ----
		var shark = RockyShark.Spawn( GetTree().CurrentScene, a.Spot + a.Ahead * 6f + Vector3.Up * 2f, 5000f );
		await Wait( 0.3f );
		var sharkFlight = KrakenFlight.Launch( player, gun, shark, Vector3.Down * 20f );
		for ( var i = 0; i < 100 && IsInstanceValid( sharkFlight ); i++ ) await Wait( 0.02f );
		float SharkUp() => IsInstanceValid( shark ) ? shark.GlobalPosition.Y - KrakenFx.Ground( shark, shark.GlobalPosition ).Y : 9f;
		var sharkLanded = SharkUp();
		shark.GlobalPosition = shark.GlobalPosition with { Y = KrakenFx.Ground( shark, shark.GlobalPosition ).Y - 1.5f };
		await Wait( 0.6f );
		GD.Print( $"[autotest] krakenbot: slammed shark {sharkLanded:0.00} m up, sunk shark back to {SharkUp():0.00} m" );
		Check( sharkFlight is not null && sharkLanded > 0.5f, $"a slammed shark landed {sharkLanded:0.00} m up, in the sand" );
		Check( SharkUp() > 0.2f, "a shark under the floor did not come back up" );
		if ( IsInstanceValid( shark ) ) shark.QueueFree();

		// ---- A mob batted at a rock stops at its face, never inside it (playtest: the anchor knocked mobs into walls) ----
		var rock = GetTree().CurrentScene.FindChildren( "*", "Node3D", true, false ).OfType<Node3D>()
			.Where( n => n.GetParent() is { } par && Level.Kind( par ) == "Dressing" && Level.Kind( n ) is var k && (k.StartsWith( "Cliff" ) || k.StartsWith( "Reef" )) && n.HasMeta( VegetationColliders.SolidMeta ) )
			.OrderBy( n => n.GlobalPosition.DistanceSquaredTo( a.Spot ) ).FirstOrDefault();
		Check( rock is not null, "no rock to bat a mob at" );
		if ( rock is not null )
		{
			var space = player.GetWorld3D().DirectSpaceState;
			bool InRock( Vector3 p ) => space.IntersectPoint( new PhysicsPointQueryParameters3D { Position = p, CollisionMask = Layers.Plant | Layers.RockCore, CollideWithBodies = true }, 1 ).Count > 0;
			// Out from the rock's middle along a flat line until clear, then a few metres more.
			var mid = rock.GlobalPosition;
			var outDir = (a.Spot - mid).Flat().SafeNormal();
			if ( outDir == Vector3.Zero ) outDir = Vector3.Right;
			var stand = mid;
			for ( var d = 0f; d < 40f; d += 0.5f ) { stand = mid + outDir * d; stand.Y = SeaTerrain.HeightAt( stand.X, stand.Z ); if ( !InRock( stand + Vector3.Up * 0.5f ) ) break; }
			stand += outDir * 3f;
			stand.Y = SeaTerrain.HeightAt( stand.X, stand.Z );
			var crabAtRock = Crab( a, stand, 5000f );
			await Wait( 0.3f );
			var hitRock = 0;
			for ( var shot = 0; shot < 3 && IsInstanceValid( crabAtRock ); shot++ )
			{
				var flight = KrakenFlight.Launch( player, gun, crabAtRock, -outDir * 14f + Vector3.Up * 2f );
				var inside = false;
				for ( var i = 0; i < 120 && IsInstanceValid( flight ); i++ ) { await Wait( 0.02f ); if ( IsInstanceValid( crabAtRock ) && InRock( CrabBody( crabAtRock ) ) ) inside = true; }
				if ( inside ) hitRock++;
				await Wait( 0.2f );
				if ( IsInstanceValid( crabAtRock ) ) { crabAtRock.GlobalPosition = stand; crabAtRock.Pull( Vector3.Zero ); }
			}
			GD.Print( $"[autotest] krakenbot: crab batted at a rock 3 times, inside it {hitRock}, unrocked {KrakenFlight.Unrocked}" );
			Check( hitRock == 0, $"a batted crab went inside a rock {hitRock} of 3 times" );
			if ( IsInstanceValid( crabAtRock ) ) crabAtRock.QueueFree();
		}

		// ---- A Cave Warden (not on the throw list) is never grabbed ----
		var warden = WaveDirector.Current.SpawnAt( WaveDirector.EnemyKind.Warden, Nav.Closest( player, a.Spot + a.Ahead * 5f ), a.Spot ) as Creature;
		warden?.Health.ResetTo( 5000f );
		await Wait( 0.8f );
		if ( warden is not null ) await Face( a, warden.GlobalPosition + Vector3.Up * 0.8f );
		gun.TestLeft = true;
		await Wait( 0.6f );
		Check( !gun.GripHolding, "the grip grabbed a Cave Warden" );
		gun.TestLeft = false;
		await Wait( 0.5f );
		Clear( a );
		// A crab in the air can't be squeezed or gripped (rule 2).
		var air = Crab( a, a.Spot + a.Ahead * 3f, 800f );
		await Wait( 0.8f );
		KrakenFlight.Launch( player, gun, air, Vector3.Up * 4f );
		Check( KrakenFlight.Airborne( air ), "the test crab did not go up" );
		Check( KrakenSqueeze.Grab( gun, player, air, air.GlobalPosition, 1 ) is null && KrakenSqueeze.Hold( gun, player, air ) is null, "a crab in the air could be squeezed or gripped (rule 2)" );
		await Wait( 1.5f );
		Clear( a );

		// ---- Eruption: a stake launches a light crab and a 2000 health one (the Whiplash list, not weight), only staggers a Cave Warden ----
		var light = Crab( a, a.Spot + a.Ahead * 6f, 800f );
		var tough = Crab( a, a.Spot + a.Ahead * 6f + a.Side * 1.2f, 2000f );
		var heavy = WaveDirector.Current.SpawnAt( WaveDirector.EnemyKind.Warden, Nav.Closest( player, a.Spot + a.Ahead * 6.5f - a.Side * 1.6f ), a.Spot ) as Creature;
		Check( heavy is not null && !KrakenFx.Launchable( heavy ) && KrakenFx.Launchable( tough ), "the launch list is not the Whiplash's (a Cave Warden can't fly, a 2000 health crab can)" );
		heavy?.Health.ResetTo( 5000f );
		await Wait( 0.8f );
		var feet = light.GlobalPosition;
		await Face( a, feet );
		var staggers = KrakenFx.BossStaggers;
		var lightHp = Hp( light );
		var toughHp = Hp( tough );
		var heavyHp = heavy is not null ? Hp( heavy ) : 0f;
		gun.FireStake();
		bool lightFlew = false, toughFlew = false, heavyFlew = false;
		for ( var t = 0f; t < 1.6f; t += 0.05f )
		{
			await Wait( 0.05f );
			lightFlew |= KrakenFlight.Airborne( light );
			toughFlew |= KrakenFlight.Airborne( tough );
			heavyFlew |= heavy is not null && KrakenFlight.Airborne( heavy );
		}
		if ( shots is not null ) await Shot( "kraken_erupt" );
		GD.Print( $"[autotest] krakenbot: fired {KrakenFx.Fired}, eruptions {KrakenFx.Eruptions}; light lost {lightHp - Hp( light ):0} flew {lightFlew}, tough lost {toughHp - Hp( tough ):0} flew {toughFlew}, warden lost {heavyHp - (heavy is not null ? Hp( heavy ) : 0f):0} flew {heavyFlew}, boss staggers {KrakenFx.BossStaggers - staggers}" );
		Check( KrakenFx.Eruptions >= 1, "the stake never erupted" );
		Check( lightFlew && lightHp - Hp( light ) >= KrakenFx.EruptDamage * 0.9f, "the eruption did not hurt and launch the light crab" );
		Check( toughFlew, "the eruption did not launch the 2000 health crab" );
		if ( heavy is not null && heavyHp - Hp( heavy ) > 0f )
		{
			Check( !heavyFlew && KrakenFx.BossStaggers > staggers, "the eruption launched the Cave Warden or didn't stagger it" );
			var refused = KrakenFx.BossStaggerRefused;
			Check( !KrakenFx.Stagger( heavy, 1f ) && KrakenFx.BossStaggerRefused > refused, "the Cave Warden was staggered twice inside the shared gap (rule 5)" );
		}
		else if ( heavy is not null )
		{
			// Out of the ring: check the shared stagger gap directly.
			Check( !heavyFlew, "the Cave Warden flew" );
			Check( KrakenFx.Stagger( heavy, 1f ) && !KrakenFx.Stagger( heavy, 1f ), "the Cave Warden was staggered twice inside the shared gap (rule 5)" );
		}
		if ( heavy is not null && IsInstanceValid( heavy ) ) heavy.QueueFree();
		await Wait( 1f );
		Clear( a );

		// ---- Before Squeezin' nothing is squeezed: a stake on a crab throws it ----
		var notYet = Crab( a, a.Spot + a.Ahead * 6f, 800f );
		await Wait( 0.8f );
		await Face( a, notYet.GlobalPosition );
		var squeezesBefore = KrakenFx.Squeezes;
		var fired = KrakenFx.Fired;
		gun.TestRight = true;   // right click fires a stake on the press (no holding, user's ask 12/4)
		await Wait( 0.1f );
		gun.TestRight = false;
		var notYetFlew = false;
		for ( var t = 0f; t < 1.6f; t += 0.05f ) { await Wait( 0.05f ); notYetFlew |= KrakenFlight.Airborne( notYet ); }
		Check( KrakenFx.Fired == fired + 1, "right click did not fire a stake" );
		Check( KrakenFx.Squeezes == squeezesBefore && gun.Squeezing == 0 && notYetFlew, "a mob was squeezed before Squeezin' was bought" );
		await Wait( 1.5f );
		Clear( a );

		// ---- Squeezin': the eruption's tentacles wrap everything throwable in the circle, crush it, then fling it out ----
		skills.Set( SkillId.Squeezin, 1 );
		var left = Crab( a, a.Spot + a.Ahead * 6f + a.Side * 0.7f, 800f );
		var right = Crab( a, a.Spot + a.Ahead * 6f - a.Side * 0.7f, 800f );
		await Wait( 0.8f );
		await Face( a, (left.GlobalPosition + right.GlobalPosition) * 0.5f );
		var squeezes = KrakenFx.Squeezes;
		var flung = KrakenFx.Flung;
		var hpLeft = Hp( left );
		var hpRight = Hp( right );
		gun.FireStake();
		for ( var t = 0f; t < 2f && gun.Squeezing < 2; t += 0.05f ) await Wait( 0.05f );
		var grabbedAt = left.GlobalPosition;
		// A part the mob turns itself while squeezed (an animation setting only its rotation): it must not grow (12/4:
		// the squeeze's stretch was taken as its rest and grew every frame, and the pop's gore came out 50 times the size).
		var turned = left.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().FirstOrDefault( m => m.Mesh is not null && m.GetParent() is not KrakenTentacle );
		var restSize = turned?.GlobalBasis.Scale.Length() ?? 1f;
		var biggest = 0f;
		for ( var t = 0f; t < 0.8f; t += 0.05f )
		{
			if ( turned is not null && GodotObject.IsInstanceValid( turned ) )
			{
				turned.Rotation = turned.Rotation + new Vector3( 0f, 0.001f, 0f );
				biggest = MathF.Max( biggest, turned.GlobalBasis.Scale.Length() / restSize );
			}
			await Wait( 0.05f );
		}
		var holding = gun.Squeezing;
		var drift = left.GlobalPosition.DistanceTo( grabbedAt );
		var grip = KrakenSqueeze.Of( left );
		var scale = grip?.Swell ?? 1f;
		var wrapped = grip?.FindChildren( "*", "MeshInstance3D", true, false ).Count( n => n is MeshInstance3D { Visible: true } ) ?? 0;
		var stayed = !KrakenFlight.Airborne( left ) && !KrakenFlight.Airborne( right );
		if ( shots is not null ) await Shot( "kraken_squeeze" );
		GD.Print( $"[autotest] krakenbot: squeezes {KrakenFx.Squeezes - squeezes}, holding {holding}, swell {scale:0.00}, wrap pieces {wrapped}, lying {grip?.Lying}, crushed {hpLeft - Hp( left ):0} and {hpRight - Hp( right ):0}" );
		Check( KrakenFx.Squeezes >= squeezes + 2 && holding == 2, "the eruption's tentacles did not wrap both crabs in the circle" );
		Check( stayed, "a wrapped crab was thrown instead of held" );
		Check( drift < 0.05f, $"a wrapped crab moved {drift:0.00} m while held (12/4: held still)" );
		GD.Print( $"[autotest] krakenbot: a self-turned part grew to {biggest:0.00}x while squeezed" );
		Check( biggest < 2f, $"a squeezed mob's own moving part grew {biggest:0.0}x (the stretch built up frame on frame)" );
		Check( wrapped >= 40, "the wrapping tentacle is not drawn round the crab" );
		Check( scale > 1.2f, "the squeezed crab did not swell" );
		Check( hpLeft - Hp( left ) > KrakenFx.EruptDamage * 0.9f + KrakenFx.CrushMin * 0.5f, "the squeeze did not crush the crab" );
		for ( var t = 0f; t < KrakenFx.SqueezeHold + 1f && gun.Squeezing > 0; t += 0.05f ) await Wait( 0.05f );
		await Wait( 0.1f );
		var thrown = KrakenFlight.Airborne( left ) || KrakenFlight.Airborne( right );
		GD.Print( $"[autotest] krakenbot: after the hold {gun.Squeezing} held, flung {KrakenFx.Flung - flung}, in the air {thrown}" );
		Check( thrown, "the squeezed crabs were not thrown up by the eruption at the end of the hold" );
		Check( gun.Squeezing == 0 && KrakenSqueeze.Of( left ) is null, "the squeeze held on past its time" );
		Check( KrakenFx.Flung >= flung + 2, "the squeezed crabs were not flung out at the end" );
		await Wait( 1.5f );
		Clear( a );

		// ---- A crush kill pops and splashes the crab beside (rule 7: only once) ----
		var melon = Crab( a, a.Spot + a.Ahead * 6f, 800f );
		var beside = Crab( a, a.Spot + a.Ahead * 6f + a.Side * 2.2f, 800f );   // wrapped too; the splash lands on top of its crush
		await Wait( 0.8f );
		await Face( a, melon.GlobalPosition );
		var pops = KrakenFx.Pops;
		gun.FireStake();
		for ( var t = 0f; t < 2f && KrakenSqueeze.Of( melon ) is null; t += 0.05f ) await Wait( 0.05f );
		var besideHp = Hp( beside );
		if ( IsInstanceValid( melon ) && !melon.IsDead ) melon.Health.ResetTo( 1f );
		for ( var t = 0f; t < 1.5f && KrakenFx.Pops == pops; t += 0.05f ) await Wait( 0.05f );
		await Wait( 0.2f );
		GD.Print( $"[autotest] krakenbot: pops {KrakenFx.Pops - pops}; the crab beside lost {besideHp - Hp( beside ):0}" );
		Check( KrakenFx.Pops == pops + 1, "a crush kill did not pop the crab" );
		Check( besideHp - Hp( beside ) >= KrakenFx.PopDamage * 0.9f, "the pop did not splash the crab beside" );
		await Wait( KrakenFx.SqueezeHold );
		Clear( a );

		// ---- The Siphon Gun: darts stick and drain (healing, capped), three a mob at most; a rip pops them all and pulls ----
		foreach ( var c in Creature.Everyone.ToList() ) if ( IsInstanceValid( c ) && c.IsEnemy ) c.QueueFree();   // the warden from the eruption
		inventory.Select( siphon, force: true );
		siphon.InfiniteAmmo = true;
		await Wait( 0.5f );
		var leech = Crab( a, a.Spot + a.Ahead * 6f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( leech ) );
		hp = Hp( leech );
		var stuck = SiphonFx.Stuck;
		for ( var i = 0; i < 5; i++ ) { siphon.FireDart(); await Wait( 0.36f ); }
		await Wait( 0.3f );
		if ( shots is not null ) await Shot( "kraken_siphon" );
		int On( Creature c ) => Sucker.Of( player ).Count( s => s.Victim == c );
		GD.Print( $"[autotest] krakenbot: darts {SiphonFx.Darts}, stuck {SiphonFx.Stuck - stuck}, refused {SiphonFx.Refused}, on the crab {On( leech )}; it lost {hp - Hp( leech ):0}" );
		Check( On( leech ) == SiphonFx.MaxPerMob && SiphonFx.Refused >= 1, $"the siphon darts did not stick {SiphonFx.MaxPerMob} suckers on the crab (and no more)" );
		Check( hp - Hp( leech ) >= SiphonFx.DartDamage * SiphonFx.MaxPerMob * 0.9f, "the siphon darts did not hurt the crab" );
		me.Health.Current = 100f;
		var healed = SiphonFx.Healed;
		hp = Hp( leech );
		await Wait( 2f );
		var gotBack = SiphonFx.Healed - healed;
		GD.Print( $"[autotest] krakenbot: in 2 s the suckers drained {hp - Hp( leech ):0} and healed {gotBack:0} (health {me.Health.Current:0})" );
		Check( hp - Hp( leech ) >= SiphonFx.Drain * SiphonFx.MaxPerMob * 1.5f, "the suckers did not drain the crab" );
		Check( gotBack > 5f && me.Health.Current > 100f, "the drain did not heal the robot" );
		Check( gotBack <= SiphonFx.HealCap * 3.05f, $"the drain healed past its cap ({gotBack:0} in 2 s)" );
		var from_ = (leech.GlobalPosition - player.GlobalPosition).Flat().Length();
		hp = Hp( leech );
		var popped = siphon.Rip();
		await Wait( 0.5f );
		var nowAt = (leech.GlobalPosition - player.GlobalPosition).Flat().Length();
		GD.Print( $"[autotest] krakenbot: rip popped {popped}, the crab lost {hp - Hp( leech ):0} and came {from_ - nowAt:0.0} m closer" );
		Check( popped == SiphonFx.MaxPerMob && Sucker.Of( player ).Count == 0, "the rip did not pop every sucker" );
		Check( hp - Hp( leech ) >= SiphonFx.RipDamage * popped * 0.9f, "the rip did not hurt the crab once a sucker" );
		Check( from_ - nowAt > 0.8f, "the rip did not pull the crab in" );
		Clear( a );
		await Wait( 0.5f );
		// Spreading Suckers: a sucker on a dying crab leaps to the one beside it.
		skills.Set( SkillId.SpreadingSuckers, 1 );
		var dying = Crab( a, a.Spot + a.Ahead * 6f, 30f );
		var next = Crab( a, a.Spot + a.Ahead * 6f + a.Side * 2.5f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( dying ) );
		siphon.FireDart();
		var spread = SiphonFx.Spread;
		for ( var t = 0f; t < 6f && SiphonFx.Spread == spread; t += 0.1f ) await Wait( 0.1f );
		GD.Print( $"[autotest] krakenbot: spread {SiphonFx.Spread - spread}, dying crab dead {dying.IsDead}, suckers on the next {On( next )}" );
		Check( SiphonFx.Spread > spread && On( next ) >= 1, "Spreading Suckers did not jump to the crab beside" );
		Clear( a );
		Sucker.Of( player ).ForEach( s => s.QueueFree() );
		await Wait( 0.5f );
		// Feeding Frenzy: a rip of six or more heals to full.
		skills.Set( SkillId.FeedingFrenzy, 1 );
		var f1 = Crab( a, a.Spot + a.Ahead * 6f, 800f );
		var f2 = Crab( a, a.Spot + a.Ahead * 6f + a.Side * 2f, 800f );
		await Wait( 0.8f );
		foreach ( var c in new[] { f1, f2 } )
		{
			await Face( a, CrabBody( c ) );
			for ( var i = 0; i < SiphonFx.MaxPerMob; i++ ) { siphon.FireDart(); await Wait( 0.36f ); }
		}
		await Wait( 0.3f );
		GD.Print( $"[autotest] krakenbot: frenzy suckers {On( f1 )} and {On( f2 )}" );
		me.Health.Current = 60f;
		var frenzies = SiphonFx.Frenzies;
		await Wait( SiphonFx.RipCooldown );
		var ripped = siphon.Rip();
		GD.Print( $"[autotest] krakenbot: frenzy rip of {ripped}, frenzies {SiphonFx.Frenzies - frenzies}, health {me.Health.Current:0}/{me.Health.MaxHealth:0}, cooldown {siphon.FrenzyCooldownLeft:0} s" );
		Check( ripped >= SiphonFx.FrenzyNeeds && SiphonFx.Frenzies == frenzies + 1 && me.Health.Current >= me.Health.MaxHealth - 0.5f, "Feeding Frenzy did not heal to full on a big rip" );
		Check( siphon.FrenzyCooldownLeft > SiphonFx.FrenzyCooldown( 1 ) - 3f, "Feeding Frenzy has no cooldown" );
		skills.Set( SkillId.BigDrum, 2 );
		await Wait( 0.2f );
		Check( siphon.MagazineSize == SiphonFx.Drum + 2, $"Big Drum did not add darts ({siphon.MagazineSize})" );
		Clear( a );
		await Wait( 0.3f );

		// ---- Tentacle Vault: forward and up, then down ----
		Stand( a );
		await Wait( 0.4f );
		await Face( a, a.Spot + a.Ahead * 10f + Vector3.Up * 1.5f );
		var from = player.GlobalPosition;
		var vaults = jet.Vaults;
		jet.TestVault();
		var peak = 0f;
		for ( var t = 0f; t < 3f && (jet.Vaulting || t < 0.3f); t += 0.05f ) { await Wait( 0.05f ); peak = MathF.Max( peak, player.GlobalPosition.Y - from.Y ); }
		var went = (player.GlobalPosition - from).Flat().Dot( a.Ahead );
		GD.Print( $"[autotest] krakenbot: vaults {jet.Vaults - vaults}, forward {went:0.0} m, up {peak:0.0} m, landed {!jet.Vaulting}" );
		Check( jet.Vaults == vaults + 1 && went > 2f && peak > 0.5f, "the tentacle vault did not fling the robot forward and up" );
		Check( !jet.Vaulting, "the tentacle vault never landed" );

		// ---- Call of the Deep (#54): rises with the vault and crashes down where it lands ----
		skills.Set( SkillId.CallOfTheDeep, 1 );
		skills.Set( SkillId.BottomFeeder, 1 );
		var fed = SiphonFx.Fed;
		Stand( a );
		var called = Crab( a, a.Spot + a.Ahead * MathF.Max( went, 2f ), 800f );
		await Wait( 0.8f );
		await Face( a, a.Spot + a.Ahead * 10f + Vector3.Up * 1.5f );
		hp = Hp( called );
		var calls = KrakenFx.Calls;
		jet.TestVault();
		for ( var t = 0f; t < 3f && (jet.Vaulting || t < 0.3f); t += 0.05f ) await Wait( 0.05f );
		var landed = player.GlobalPosition;
		for ( var t = 0f; t < 1.5f && hp - Hp( called ) < KrakenFx.CallDamage( 1 ) * 0.9f; t += 0.05f ) await Wait( 0.05f );   // (a Bottom Feeder sucker drains it too)
		if ( shots is not null ) await Shot( "kraken_call" );
		GD.Print( $"[autotest] krakenbot: calls {KrakenFx.Calls - calls}, cooldown {jet.CallCooldownLeft:0} s, landed {(landed - called.GlobalPosition).Flat().Length():0.0} m from the crab; it lost {hp - Hp( called ):0}" );
		GD.Print( $"[autotest] krakenbot: bottom feeder stuck {SiphonFx.Fed - fed}" );
		Check( SiphonFx.Fed > fed, "Bottom Feeder did not stick a sucker on the crab by the landing" );
		Check( KrakenFx.Calls == calls + 1 && hp - Hp( called ) >= KrakenFx.CallDamage( 1 ) * 0.9f, "Call of the Deep did not come with the vault and crash down where it landed" );
		Clear( a );
		skills.Set( SkillId.ThickHide, 2 );
		await Wait( 0.1f );
		Check( me.Health.MaxHealth >= RobotClass.KrakenBot.BaseHealth + 2 * SkillFx.PlatingPer - 0.5f, $"Thick Hide did not add health ({me.Health.MaxHealth})" );
		Done();
	}
}
