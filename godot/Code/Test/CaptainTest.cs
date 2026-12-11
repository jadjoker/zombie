using System.Linq;
using Godot;

/// <summary>
/// --captainbot (user's ask 12/11): a chain shot hits the crab it flies at and swings its second ball into the crab beside
/// (or round the same one again when alone); Powder Keg blasts where the balls land, Hog-Tied stuns both, Skip Shot carries on
/// to a third, Cannonade fires a fan; the Anchor Flail (moved from Kraken-Bot with its tree) swings, casts and sinks; Drop
/// Anchor hops and plunges, slamming the crab below, Ship's Bell drags one in, Fire at Will shoots on landing; the uniform
/// is on the rig; Brass Buttons adds health.
/// </summary>
public partial class AutoTest
{
	async Task CaptainBotTest()
	{
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var a = await ToyArena( RobotClass.CaptainBot, "captainbot_portrait" );
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var cannon = inventory.Weapons.FirstOrDefault( w => w.ChainGun );
		var anchor = inventory.Weapons.FirstOrDefault( w => w.Anchor );
		Check( cannon is not null && anchor is not null, "Captain-Bot has no chain shot cannon or anchor flail" );
		Check( me.Health.MaxHealth == RobotClass.CaptainBot.BaseHealth, $"Captain-Bot's health is {me.Health.MaxHealth}" );
		if ( cannon is null || anchor is null ) { Done(); return; }
		var skills = PlayerSkills.Of( player );
		var jet = player.GetNode<Jetpack>( "Jetpack" );
		inventory.Select( cannon, force: true );
		cannon.InfiniteAmmo = true;
		await Wait( 0.5f );
		var hp = 0f;
		player.ThirdPerson = true;   // the rig (and its uniform) is only built while it shows
		await Wait( 0.4f );
		if ( shots is not null ) await Shot( "captain_uniform" );
		Check( player.FindChild( "Captain Cap", true, false ) is not null, "Captain-Bot is not wearing its cap" );
		player.ThirdPerson = false;
		await Wait( 0.2f );

		// Fires once the cannon is ready and waits for every chain shot to finish.
		async Task Shoot()
		{
			for ( var t = 0f; t < 2f && cannon.TimeSinceShot < 1f / cannon.CurrentFireRate; t += 0.05f ) await Wait( 0.05f );
			cannon.FireChainShot();
			for ( var t = 0f; t < 3f && ChainShot.All.Any( s => IsInstanceValid( s ) && !s.Done ); t += 0.05f ) await Wait( 0.05f );
			await Wait( 0.1f );
		}

		// ---- A chain shot: the first ball hits the crab it flies at, the second swings into the crab beside ----
		var first = Crab( a, a.Spot + a.Ahead * 7f, 800f );
		var second = Crab( a, a.Spot + a.Ahead * 7f + a.Side * 2.5f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( first ) + a.Side * -0.4f );   // a little off: the shot steers in
		hp = Hp( first );
		var hp2 = Hp( second );
		await Shoot();
		if ( shots is not null ) await Shot( "captain_chainshot" );
		GD.Print( $"[autotest] captainbot: shots {CaptainFx.Shots}, homed {CaptainFx.Homed}, first hits {CaptainFx.FirstHits}, second hits {CaptainFx.SecondHits}; the crabs lost {hp - Hp( first ):0} and {hp2 - Hp( second ):0} (ball {CaptainFx.LastBallDamage:0})" );
		Check( CaptainFx.Homed >= 1 && CaptainFx.FirstHits == 1 && hp - Hp( first ) >= CaptainFx.BallDamage * 0.9f, "the chain shot did not hit the crab it flew at" );
		Check( CaptainFx.SecondHits == 1 && hp2 - Hp( second ) >= CaptainFx.BallDamage * 0.9f, "the chain shot's second ball did not swing into the crab beside" );
		Clear( a );
		// Alone, the second ball wraps round the same crab for half.
		var alone = Crab( a, a.Spot + a.Ahead * 7f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( alone ) );
		hp = Hp( alone );
		var wraps = CaptainFx.Wraps;
		await Shoot();
		GD.Print( $"[autotest] captainbot: wraps {CaptainFx.Wraps - wraps}; the lone crab lost {hp - Hp( alone ):0}" );
		Check( CaptainFx.Wraps == wraps + 1 && hp - Hp( alone ) >= CaptainFx.BallDamage * 1.15f, "the chain shot did not wrap round a lone crab" );
		Clear( a );

		// ---- Powder Keg and Hog-Tied: a blast at each ball, both crabs stunned ----
		skills.Set( SkillId.PowderKeg, 1 );
		skills.Set( SkillId.HogTied, 1 );
		first = Crab( a, a.Spot + a.Ahead * 7f, 800f );
		second = Crab( a, a.Spot + a.Ahead * 7f + a.Side * 2.5f, 800f );
		var bystander = Crab( a, a.Spot + a.Ahead * 7f + a.Side * 4f, 800f );   // past the second, in its blast
		await Wait( 0.8f );
		await Face( a, CrabBody( first ) );
		var kegs = CaptainFx.Kegs;
		var tied = CaptainFx.Tied;
		var hp3 = Hp( bystander );
		await Shoot();
		var stunned = first.StunnedUntil > Clock.Now && second.StunnedUntil > Clock.Now - 0.1;
		if ( shots is not null ) await Shot( "captain_keg" );
		GD.Print( $"[autotest] captainbot: kegs {CaptainFx.Kegs - kegs}, tied {CaptainFx.Tied - tied}, both stunned {stunned}; the bystander lost {hp3 - Hp( bystander ):0}" );
		Check( CaptainFx.Kegs - kegs >= 2 && hp3 - Hp( bystander ) >= CaptainFx.KegDamage( 1 ) * 0.9f, "Powder Keg did not blast where the balls hit" );
		Check( CaptainFx.Tied == tied + 1 && stunned, "Hog-Tied did not stun the two crabs" );
		skills.Set( SkillId.PowderKeg, 0 );
		skills.Set( SkillId.HogTied, 0 );
		Clear( a );

		// ---- Skip Shot: the pair goes on to a third ----
		skills.Set( SkillId.SkipShot, 1 );
		first = Crab( a, a.Spot + a.Ahead * 7f, 800f );
		second = Crab( a, a.Spot + a.Ahead * 7f + a.Side * 3f, 800f );
		var third = Crab( a, a.Spot + a.Ahead * 7f + a.Side * 6f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( first ) );
		var skips = CaptainFx.Skips;
		hp3 = Hp( third );
		await Shoot();
		GD.Print( $"[autotest] captainbot: skips {CaptainFx.Skips - skips}; the third crab lost {hp3 - Hp( third ):0}" );
		Check( CaptainFx.Skips == skips + 1 && hp3 - Hp( third ) >= CaptainFx.BallDamage * CaptainFx.SkipShare * 0.85f, "Skip Shot did not carry on to a third crab" );
		skills.Set( SkillId.SkipShot, 0 );
		Clear( a );

		// ---- Cannonade: every few shots a fan of three ----
		skills.Set( SkillId.Cannonade, 3 );
		var cannonades = CaptainFx.Cannonades;
		var before = ChainShot.All.Count;
		await Face( a, a.Spot + a.Ahead * 20f + Vector3.Up * 2f );
		var most = 0;
		for ( var i = 0; i < CaptainFx.CannonadeEvery( 3 ) && CaptainFx.Cannonades == cannonades; i++ )
		{
			for ( var t = 0f; t < 2f && cannon.TimeSinceShot < 1f / cannon.CurrentFireRate; t += 0.05f ) await Wait( 0.05f );
			cannon.FireChainShot();
			most = Math.Max( most, ChainShot.All.Count( s => IsInstanceValid( s ) && !s.Done ) );
		}
		GD.Print( $"[autotest] captainbot: cannonades {CaptainFx.Cannonades - cannonades}, most shots out at once {most}" );
		Check( CaptainFx.Cannonades == cannonades + 1 && most >= 3, "Cannonade did not fire a fan of three" );
		skills.Set( SkillId.Cannonade, 0 );
		await Wait( 2f );

		// ---- The anchor: a swing hits, a cast goes out and comes back, Sunken Ship lands ----
		inventory.Select( anchor, force: true );
		await Wait( 0.5f );
		var batted = Crab( a, a.Spot + a.Ahead * 3.2f, 800f );   // under the anchor head, not the robot's nose (#54)
		var chained = Crab( a, a.Spot + a.Ahead * 1.5f + a.Side * 0.6f, 800f );   // close in, on the floor: the chain hits it (12/4)
		await Wait( 0.8f );
		await Face( a, CrabBody( batted ) );
		hp = Hp( batted );
		var chainedHp = Hp( chained );
		anchor.StartAnchorSwing();
		await Wait( 0.35f );
		var swingSlow = anchor.SwingSlowNow;
		await Wait( 0.35f );
		if ( shots is not null ) await Shot( "captain_anchor" );
		GD.Print( $"[autotest] captainbot: swings {KrakenFx.Swings}, swing hits {KrakenFx.SwingHits}; the crab lost {hp - Hp( batted ):0}, the close one {chainedHp - Hp( chained ):0}" );
		Check( KrakenFx.SwingHits >= 1 && hp - Hp( batted ) >= KrakenFx.SwingDamage * 0.9f, "the anchor swing did not hit the crab" );
		Check( chainedHp - Hp( chained ) >= KrakenFx.SwingDamage * 0.9f, "the anchor's chain did not hit the crab close in on the floor" );
		await Wait( 1.2f );
		GD.Print( $"[autotest] captainbot: move speed while swinging x{swingSlow:0.00}, after x{anchor.SwingSlowNow:0.00}" );
		Check( swingSlow < 0.9f && swingSlow > 0.75f && anchor.SwingSlowNow > 0.98f, "Captain-Bot did not slow a touch while swinging, or stayed slow" );
		Clear( a );
		var cast = Crab( a, a.Spot + a.Ahead * 7f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( cast ) );
		hp = Hp( cast );
		anchor.CastAnchor();
		var wentOut = false;
		for ( var t = 0f; t < 3f; t += 0.05f ) { await Wait( 0.05f ); wentOut |= anchor.CastLeg is 2 or 3; if ( wentOut && anchor.CastLeg == 0 ) break; }
		GD.Print( $"[autotest] captainbot: casts {KrakenFx.Casts}, cast hits {KrakenFx.CastHits}, leg {anchor.CastLeg}; the crab lost {hp - Hp( cast ):0}" );
		Check( wentOut && anchor.CastLeg == 0, "the cast anchor did not go out and come back" );
		Check( KrakenFx.CastHits >= 1 && hp - Hp( cast ) >= KrakenFx.CastDamage * 0.9f, "the cast anchor did not hit the crab" );
		Clear( a );
		skills.Set( SkillId.SunkenShip, 1 );
		var sunk = Crab( a, a.Spot + a.Ahead * 8f, 800f );
		await Wait( 0.8f );
		await Face( a, sunk.GlobalPosition );
		hp = Hp( sunk );
		anchor.TestRight = true;   // right click fires Sunken Ship when it's ready (#54), not the cast
		await Wait( 0.06f );
		anchor.TestRight = false;
		for ( var t = 0f; t < 2f && KrakenFx.Sinks == 0; t += 0.05f ) await Wait( 0.05f );
		await Wait( 0.1f );
		GD.Print( $"[autotest] captainbot: sinks {KrakenFx.Sinks}, cooldown {anchor.SinkCooldownLeft:0.0} s; the crab lost {hp - Hp( sunk ):0}" );
		Check( KrakenFx.Sinks == 1 && KrakenFx.Casts == 1 && hp - Hp( sunk ) >= KrakenFx.SinkDamage( 1 ) * 0.9f, "Sunken Ship did not land on the crab" );
		Check( anchor.SinkCooldownLeft > KrakenFx.SinkCooldown - 3f, "Sunken Ship has no cooldown" );
		for ( var t = 0f; t < 3f && anchor.CastLeg != 0; t += 0.05f ) await Wait( 0.05f );
		anchor.TestRight = true;   // cooling down: right click no longer falls back to the cast (12/4)
		await Wait( 0.06f );
		anchor.TestRight = false;
		await Wait( 0.2f );
		Check( KrakenFx.Casts == 1 && anchor.CastLeg == 0, "right click cast the anchor after Sunken Ship was learned" );
		for ( var t = 0f; t < 3f && anchor.CastLeg != 0; t += 0.05f ) await Wait( 0.05f );
		Check( anchor.CastLeg == 0, "the anchor was not hauled back after Sunken Ship" );
		Clear( a );

		// ---- Drop Anchor: a hop, a plunge and a slam on the crab below ----
		inventory.Select( cannon, force: true );
		await Wait( 0.4f );
		Stand( a );
		await Wait( 0.4f );
		var under = Crab( a, a.Spot + a.Ahead * 1.6f, 800f );
		await Wait( 0.8f );
		await Face( a, a.Spot + a.Ahead * 10f );
		hp = Hp( under );
		var y0 = player.GlobalPosition.Y;
		var drops = jet.Drops;
		jet.TestDropAnchor();
		var peak = 0f;
		for ( var t = 0f; t < 3f && (jet.Dropping || t < 0.2f); t += 0.03f ) { await Wait( 0.03f ); peak = MathF.Max( peak, player.GlobalPosition.Y - y0 ); }
		await Wait( 0.2f );
		if ( shots is not null ) await Shot( "captain_drop" );
		GD.Print( $"[autotest] captainbot: drops {jet.Drops - drops}, hop {peak:0.00} m, landed {!jet.Dropping}, drop hits {CaptainFx.DropHits}; the crab lost {hp - Hp( under ):0}" );
		Check( jet.Drops == drops + 1 && peak > 0.4f && !jet.Dropping, "Drop Anchor did not hop up and come down" );
		Check( hp - Hp( under ) >= CaptainFx.DropDamage * 0.9f, "Drop Anchor's slam did not hit the crab" );
		Clear( a );
		// Ship's Bell drags a crab in toward the landing; Fire at Will shoots on landing.
		skills.Set( SkillId.ShipsBell, 1 );
		skills.Set( SkillId.FireAtWill, 1 );
		await Wait( 1f );
		Stand( a );
		var rung = Crab( a, a.Spot + a.Ahead * 4.6f, 800f );
		var far = Crab( a, a.Spot + a.Ahead * 12f + a.Side * 3f, 800f );
		await Wait( 0.8f );
		await Face( a, a.Spot + a.Ahead * 10f );
		var gap = (rung.GlobalPosition - player.GlobalPosition).Flat().Length();
		var nearest = gap;
		var firstHits = CaptainFx.FirstHits;
		var bells = CaptainFx.Bells;
		var volleys = CaptainFx.Volleys;
		hp = Hp( far );
		jet.TestDropAnchor();
		for ( var t = 0f; t < 3f && (jet.Dropping || t < 0.2f); t += 0.03f ) { await Wait( 0.03f ); nearest = MathF.Min( nearest, (rung.GlobalPosition - player.GlobalPosition).Flat().Length() ); }
		var drawn = gap - nearest;
		for ( var t = 0f; t < 2f && CaptainFx.FirstHits == firstHits; t += 0.05f ) await Wait( 0.05f );
		GD.Print( $"[autotest] captainbot: bells {CaptainFx.Bells - bells}, the crab drawn {drawn:0.0} m in; volleys {CaptainFx.Volleys - volleys}, chain shot hits {CaptainFx.FirstHits - firstHits}" );
		Check( CaptainFx.Bells == bells + 1 && drawn > 2f, "Ship's Bell did not drag the crab toward the landing" );
		Check( CaptainFx.Volleys >= volleys + 1 && CaptainFx.FirstHits > firstHits, "Fire at Will did not fire a chain shot on landing" );
		Clear( a );
		skills.Set( SkillId.BrassButtons, 2 );
		await Wait( 0.1f );
		Check( me.Health.MaxHealth >= RobotClass.CaptainBot.BaseHealth + 2 * SkillFx.PlatingPer - 0.5f, $"Brass Buttons did not add health ({me.Health.MaxHealth})" );
		Done();
	}
}
