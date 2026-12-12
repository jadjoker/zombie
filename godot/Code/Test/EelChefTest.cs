using Godot;

/// <summary>
/// --eelbot and --chefbot. Eel-Bot: the beam holds a crab and arcs on to the two beside it, charging them; right
/// click discharges the charge; Shock and Awe overloads a full crab; a mine lands, zaps and charges a crab, and blows
/// (Thunderhead); Ride the Current goes through a crab and Storm Trail burns behind it. Chef-Bot: the fryer cooks two
/// crabs to Well Done (Flambé); the mallet smashes and flips; Chef's Kiss drops a meal that heals; the Food Truck bowls
/// a crab over (Grease Trail). Each prints its guns against crabs by wave and its damage a second on paper.
/// </summary>
public partial class AutoTest
{
	async Task EelBotTest()
	{
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var a = await ToyArena( RobotClass.EelBot, "eelbot_portrait" );
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var lance = inventory.Weapons.FirstOrDefault( w => w.Lance );
		var mines = inventory.Weapons.FirstOrDefault( w => w.CapMine );
		Check( lance is not null && mines is not null, "Eel-Bot has no arc lance or capacitor mine" );
		Check( me.Health.MaxHealth == RobotClass.EelBot.BaseHealth, $"Eel-Bot's health is {me.Health.MaxHealth}" );
		if ( lance is null || mines is null ) { Done(); return; }
		var skills = PlayerSkills.Of( player );
		var jet = player.GetNode<Jetpack>( "Jetpack" );
		inventory.Select( lance, force: true );
		lance.InfiniteAmmo = true;
		await Wait( 0.4f );

		// ---- The beam holds one crab and arcs on to the two beside it ----
		var main = Crab( a, a.Spot + a.Ahead * 8f, 2000f );
		var left = Crab( a, a.Spot + a.Ahead * 9f + a.Side * 2.5f, 2000f );
		var right = Crab( a, a.Spot + a.Ahead * 9f - a.Side * 2.5f, 2000f );
		await Wait( 0.8f );
		await Face( a, CrabBody( main ) );
		lance.TestBeam = true;
		for ( var t = 0f; t < 1.5f; t += 0.1f ) { AimAt( CrabBody( main ) ); await Wait( 0.1f ); }
		if ( shots is not null ) await Shot( "eel_beam" );
		lance.TestBeam = false;
		await Wait( 0.1f );
		float lostMain = 2000f - Hp( main ), lostLeft = 2000f - Hp( left ), lostRight = 2000f - Hp( right );
		var charge = EelCharge.Of( main );
		GD.Print( $"[autotest] eelbot: ticks {EelFx.Ticks}, chain hits {EelFx.ChainHits}; main lost {lostMain:0} (charge {charge:0}), the others {lostLeft:0} and {lostRight:0} (charge {EelCharge.Of( left ):0}, {EelCharge.Of( right ):0})" );
		Check( lostMain > 100f && charge > 30f, "the beam did not hurt and charge the crab it held" );
		Check( lostLeft > 30f && lostRight > 30f, "the beam did not arc on to the crabs beside it" );
		var before = Hp( main );
		lance.Discharge();
		await Wait( 0.1f );
		GD.Print( $"[autotest] eelbot: discharges {EelFx.Discharges}; main lost {before - Hp( main ):0} more, charge now {EelCharge.Of( main ):0}" );
		Check( EelFx.Discharges >= 3 && before - Hp( main ) > charge * EelFx.DischargePer * 0.8f && EelCharge.Of( main ) == 0f, "right click did not discharge the charged crabs" );
		// Shock and Awe: a full crab overloads.
		skills.Set( SkillId.ShockAndAwe, 3 );
		lance.TestBeam = true;
		for ( var t = 0f; t < 3.5f && EelFx.Overloads == 0; t += 0.1f ) { AimAt( CrabBody( main ) ); await Wait( 0.1f ); }
		lance.TestBeam = false;
		GD.Print( $"[autotest] eelbot: overloads {EelFx.Overloads}" );
		Check( EelFx.Overloads >= 1, "Shock and Awe never overloaded a full crab" );
		Clear( a );

		// ---- A mine lands, zaps and charges a crab, then blows (Thunderhead) ----
		inventory.Select( mines, force: true );
		mines.InfiniteAmmo = true;
		await Wait( 0.5f );
		await Face( a, a.Spot + a.Ahead * 6f );
		mines.TestMine();
		for ( var i = 0; i < 60 && !CapacitorMine.All.Any( m => m.Landed ); i++ ) await Wait( 0.05f );
		var mine = CapacitorMine.All.FirstOrDefault( m => m.Landed );
		Check( mine is not null, "the capacitor mine did not land" );
		if ( mine is null ) { Done(); return; }
		var zapped = Crab( a, mine.GlobalPosition + a.Side * 2f, 800f );
		var near = Crab( a, mine.GlobalPosition - a.Side * 2.5f + a.Ahead * 2f, 800f );
		await Wait( 1.6f );
		if ( shots is not null ) await Shot( "eel_mine" );
		var pulses = EelFx.Pulses;
		var held = EelCharge.Of( zapped );
		var hp = Hp( zapped );
		skills.Set( SkillId.Thunderhead, 2 );
		CapacitorMine.DetonateAll( player );
		await Wait( 0.2f );
		GD.Print( $"[autotest] eelbot: mines {EelFx.Mines}, pulses {pulses}, the crab held {held:0} charge and lost {hp - Hp( zapped ):0} to the blast; detonations {EelFx.Detonations}, thunder {EelFx.Thunders}" );
		Check( pulses >= 1 && held > 0f, "the mine never zapped and charged the crab near it" );
		Check( EelFx.Detonations == 1 && hp - Hp( zapped ) > EelFx.MineDamage * 0.5f, "the mine blast did not hurt the crab" );
		Check( EelFx.Thunders >= 1 && Hp( near ) < 800f, "Thunderhead did not call bolts down" );
		Clear( a );

		// ---- Ride the Current through a crab; Storm Trail behind it ----
		inventory.Select( lance, force: true );
		skills.Set( SkillId.StormTrail, 2 );
		var rideCrab = Crab( a, a.Spot + a.Ahead * 7f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( rideCrab ) );
		var from = player.GlobalPosition;
		hp = Hp( rideCrab );
		var trailHits = HazardTrail.Hits;
		jet.TestRide();
		await Wait( 0.15f );
		if ( shots is not null ) await Shot( "eel_ride" );
		await Wait( 1.2f );
		GD.Print( $"[autotest] eelbot: rides {EelFx.Rides}, ride hits {EelFx.RideHits}; moved {(player.GlobalPosition - from).Flat().Length():0.0} m, the crab lost {hp - Hp( rideCrab ):0}, trail hits {HazardTrail.Hits - trailHits}" );
		Check( EelFx.Rides == 1 && (player.GlobalPosition - from).Flat().Length() > 5f, "Ride the Current did not carry the robot" );
		Check( EelFx.RideHits >= 1 && hp - Hp( rideCrab ) > EelFx.RideDamage * 0.8f, "the ride did not go through the crab" );
		Check( HazardTrail.Hits > trailHits, "Storm Trail did not hurt the crab it was left over" );
		Clear( a );

		BalanceLine( lance );
		BalanceLine( mines );
		var dps = EelFx.BeamDamage / EelFx.TickTime;
		var fill = EelFx.ChargeMax / (EelFx.ChargeMain / EelFx.TickTime);
		GD.Print( $"[autotest] balance: eelbot beam {dps:0}/s on the one it holds and {dps * EelFx.ChainShare:0}/s on {EelFx.Chains} more; full charge in {fill:0.0} s, a discharge then {EelFx.ChargeMax * EelFx.DischargePer:0}, so one enemy takes {(dps * fill + EelFx.ChargeMax * EelFx.DischargePer) / fill:0}/s over the cycle" );
		SoundsPlayed( "eelbot", "eel_beam", "eel_discharge", "eel_mine_throw", "eel_mine_land", "eel_pulse", "eel_mine_blast", "eel_ride", "eel_overload", "eel_thunder", "eel_storm" );
		Done();
	}

	/// <summary> Each robot's own sounds were played and had a file (`make_sounds.py`). </summary>
	void SoundsPlayed( string who, params string[] names )
	{
		var missing = names.Where( n => !Sfx.Requested.TryGetValue( n, out var r ) || !r.Found ).ToList();
		GD.Print( $"[autotest] {who} sounds: {string.Join( ", ", names.Select( n => $"{n} x{Sfx.Requested.GetValueOrDefault( n ).Count}" ) )}" );
		Check( missing.Count == 0, $"{who} sounds not played or missing: {string.Join( ", ", missing )}" );
	}

	async Task ChefBotTest()
	{
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var a = await ToyArena( RobotClass.ChefBot, "chefbot_portrait" );
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var fryer = inventory.Weapons.FirstOrDefault( w => w.Fryer );
		var mallet = inventory.Weapons.FirstOrDefault( w => w.Mallet );
		Check( fryer is not null && mallet is not null, "Chef-Bot has no fish fryer or meat tenderiser" );
		Check( me.Health.MaxHealth == RobotClass.ChefBot.BaseHealth, $"Chef-Bot's health is {me.Health.MaxHealth}" );
		if ( fryer is null || mallet is null ) { Done(); return; }
		var skills = PlayerSkills.Of( player );
		var jet = player.GetNode<Jetpack>( "Jetpack" );
		inventory.Select( fryer, force: true );
		fryer.InfiniteAmmo = true;
		await Wait( 0.4f );

		// ---- The fryer cooks two crabs in its cone to Well Done ----
		var one = Crab( a, a.Spot + a.Ahead * 4f + a.Side * 0.45f, 2000f );   // inside the 12 degree cone (12/4)
		var two = Crab( a, a.Spot + a.Ahead * 4.5f - a.Side * 0.45f, 2000f );
		await Wait( 0.8f );
		await Face( a, (CrabBody( one ) + CrabBody( two )) * 0.5f );
		var dings = Sfx.Requested.GetValueOrDefault( "cook_ding" ).Count;
		fryer.TestFry = true;
		for ( var t = 0f; t < 2.6f; t += 0.1f ) { AimAt( (CrabBody( one ) + CrabBody( two )) * 0.5f ); await Wait( 0.1f ); }
		if ( shots is not null ) await Shot( "chef_fryer" );
		fryer.TestFry = false;
		GD.Print( $"[autotest] chefbot: ticks {ChefFx.Ticks}, fried {ChefFx.Fried}; the crabs lost {2000f - Hp( one ):0} and {2000f - Hp( two ):0}, stages {ChefCook.Stage( one )} and {ChefCook.Stage( two )}, well done {ChefFx.WellDone}" );
		Check( 2000f - Hp( one ) > 80f && 2000f - Hp( two ) > 80f, "the fryer did not hurt both crabs in its cone" );
		Check( ChefCook.Stage( one ) == 3 && ChefCook.Scale( player, one ) > 1.3f, "the fryer did not cook the crab Well Done" );
		Check( Sfx.Requested.GetValueOrDefault( "cook_ding" ).Count == dings, "the cook timer dinged under the fryer (12/4: no dings while it fries)" );
		Clear( a );
		// Flambé: turning Well Done bursts into flame.
		skills.Set( SkillId.Flambe, 2 );
		var flambe = Crab( a, a.Spot + a.Ahead * 4f, 2000f );
		var beside = Crab( a, a.Spot + a.Ahead * 5f + a.Side * 2f, 2000f );
		await Wait( 0.8f );
		await Face( a, CrabBody( flambe ) );
		fryer.TestFry = true;
		for ( var t = 0f; t < 3f && ChefFx.Flambes == 0; t += 0.1f ) { AimAt( CrabBody( flambe ) ); await Wait( 0.1f ); }
		fryer.TestFry = false;
		await Wait( 0.2f );
		GD.Print( $"[autotest] chefbot: flambes {ChefFx.Flambes}; the crab beside lost {2000f - Hp( beside ):0}" );
		Check( ChefFx.Flambes >= 1 && 2000f - Hp( beside ) > 30f, "Flambé did not burst onto the crab beside" );
		Clear( a );

		// ---- The mallet smashes, then flips ----
		inventory.Select( mallet, force: true );
		await Wait( 0.5f );
		var smashed = Crab( a, a.Spot + a.Ahead * 2f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( smashed ) );
		var hp = Hp( smashed );
		mallet.TestSmash();
		await Wait( 0.5f );
		if ( shots is not null ) await Shot( "chef_mallet" );
		var smashLoss = hp - Hp( smashed );
		await Wait( 0.6f );
		AimAt( CrabBody( smashed ) );
		hp = Hp( smashed );
		mallet.TestFlip();
		await Wait( 0.4f );
		GD.Print( $"[autotest] chefbot: smashes {ChefFx.Smashes}, flips {ChefFx.Flips}, mallet hits {ChefFx.MalletHits}; the smash did {smashLoss:0}, the flip {hp - Hp( smashed ):0}" );
		Check( smashLoss >= ChefFx.MalletDamage * 0.9f, "the mallet smash did not land" );
		Check( ChefFx.MalletHits >= 2 && hp - Hp( smashed ) > ChefFx.FlipDamage * 0.8f, "the spatula flip did not land" );
		Clear( a );

		// The giant mallet reaches as far as its head shows: a crab 3 m out still gets flattened.
		await Wait( 0.6f );
		var far = Crab( a, a.Spot + a.Ahead * 3f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( far ) );
		hp = Hp( far );
		mallet.TestSmash();
		await Wait( 0.5f );
		Check( hp - Hp( far ) >= ChefFx.MalletDamage * 0.9f, "the mallet's long head missed a crab 3 m out" );
		Clear( a );

		// ---- Chef's Kiss: a Well Done kill drops a meal that heals ----
		skills.Set( SkillId.ChefsKiss, 1 );
		var dinner = Crab( a, a.Spot + a.Ahead * 2f, 60f );
		await Wait( 0.8f );
		await Face( a, CrabBody( dinner ) );
		ChefCook.Heat( dinner, ChefFx.CookMax, player );
		mallet.TestSmash();
		for ( var i = 0; i < 30 && ChefFx.Meals == 0; i++ ) await Wait( 0.05f );
		var meal = ChefMeal.All.FirstOrDefault();
		GD.Print( $"[autotest] chefbot: meals {ChefFx.Meals}" );
		Check( meal is not null, "a Well Done kill dropped no meal" );
		if ( meal is not null )
		{
			me.Health.Current = me.Health.MaxHealth - 60f;
			var low = me.Health.Current;
			player.GlobalPosition = meal.GlobalPosition + Vector3.Up * 0.1f;
			await Wait( 0.3f );
			GD.Print( $"[autotest] chefbot: eaten {ChefFx.Eaten}, healed {me.Health.Current - low:0}" );
			Check( ChefFx.Eaten == 1 && me.Health.Current - low >= ChefFx.MealHeal( 1 ) - 1f, "walking over the meal did not heal" );
		}
		Clear( a );

		// ---- The Food Truck bowls a crab over; Grease Trail behind it ----
		skills.Set( SkillId.GreaseTrail, 2 );
		var road = Crab( a, a.Spot + a.Ahead * 6f, 800f );
		await Wait( 0.8f );
		await Face( a, CrabBody( road ) );
		var from = player.GlobalPosition;
		hp = Hp( road );
		var trailHits = HazardTrail.Hits;
		jet.TestTruck();
		await Wait( 0.4f );
		if ( shots is not null ) await Shot( "chef_truck" );
		Check( player.Driving, "the robot is not at the wheel during the truck" );
		await Wait( ChefFx.TruckTime + 0.2f );
		GD.Print( $"[autotest] chefbot: trucks {ChefFx.Trucks}, truck hits {ChefFx.TruckHits}; moved {(player.GlobalPosition - from).Flat().Length():0.0} m, the crab lost {hp - Hp( road ):0}, trail hits {HazardTrail.Hits - trailHits}" );
		Check( ChefFx.Trucks == 1 && (player.GlobalPosition - from).Flat().Length() > 6f, "the food truck did not carry the robot" );
		Check( ChefFx.TruckHits >= 1 && hp - Hp( road ) > ChefFx.TruckDamage * 0.8f, "the food truck did not hit the crab" );
		Check( HazardTrail.Hits > trailHits, "Grease Trail did not hurt the crab" );
		// Once per full bar: straight after a drive there is not enough power for another.
		Check( !player.Driving, "the robot stayed at the wheel after the truck" );
		jet.TestTruck();
		Check( ChefFx.Trucks == 1, "the food truck could be used again straight away" );
		Clear( a );
		// The truck from outside, for a look (shots only): one parked across the view, three-quarter on.
		if ( shots is not null && GetTree().CurrentScene is Node3D stage )
		{
			var parked = ChefModels.Cart( stage );
			var spot = a.Spot + a.Ahead * 8f;
			parked.GlobalPosition = new Vector3( spot.X, SeaTerrain.HeightAt( spot.X, spot.Z ), spot.Z );
			parked.GlobalBasis = Shapes.LookAt( (a.Side + a.Ahead * 0.6f).SafeNormal() );
			await Face( a, parked.GlobalPosition + Vector3.Up * 1.2f );
			await Wait( 0.3f );
			await Shot( "chef_truck_outside" );
			parked.GlobalBasis = Shapes.LookAt( (-a.Side + a.Ahead * 0.6f).SafeNormal() );
			await Wait( 0.2f );
			await Shot( "chef_truck_outside2" );
			parked.QueueFree();
		}

		// ---- The hot oil tube (right click): 40 ammo, a blast that hurts, sizzles and cooks everything splashed ----
		{
			inventory.Select( fryer, force: true );
			fryer.InfiniteAmmo = false;
			await Wait( 0.5f );
			var hit = Crab( a, a.Spot + a.Ahead * 8f, 800f );
			var splashed = Crab( a, a.Spot + a.Ahead * 8f + a.Side * 2f, 800f );
			await Wait( 0.8f );
			await Face( a, CrabBody( hit ) );
			var (hpA, hpB, ammo, blasts) = (Hp( hit ), Hp( splashed ), fryer.Ammo, ChefFx.OilBlasts);
			var fired = fryer.FireOilBomb();
			for ( var t = 0f; t < 3f && ChefFx.OilBlasts == blasts; t += 0.05f ) await Wait( 0.05f );
			if ( shots is not null ) await Shot( "chef_oil_bomb" );
			await Wait( 0.6f );
			var burning = IsInstanceValid( hit ) && hit.GetNodeOrNull( "Burning" ) is not null && IsInstanceValid( splashed ) && splashed.GetNodeOrNull( "Burning" ) is not null;
			GD.Print( $"[autotest] chefbot: oil bomb fired {fired}, ammo {ammo} to {fryer.Ammo}, blasts {ChefFx.OilBlasts - blasts}, the crabs lost {hpA - Hp( hit ):0} and {hpB - Hp( splashed ):0}, both burning {burning}" );
			Check( fired && ammo - fryer.Ammo == ChefFx.OilBombCost, "the hot oil tube did not take 40 ammo" );
			Check( ChefFx.OilBlasts == blasts + 1 && hpA - Hp( hit ) > ChefFx.OilBombDamage * 0.5f && hpB - Hp( splashed ) > ChefFx.OilBombDamage * 0.3f, "the hot oil blast did not hurt both crabs" );
			Check( burning, "the hot oil blast did not set the splashed crabs sizzling" );
			fryer.InfiniteAmmo = true;
			Clear( a );
		}

		BalanceLine( fryer );
		BalanceLine( mallet );
		var dps = ChefFx.FryDamage / ChefFx.TickTime;
		GD.Print( $"[autotest] balance: chefbot fryer {dps:0}/s to every enemy in a {ChefFx.FryReach:0} m cone, {dps * (1f + ChefFx.StageBonus[3]):0}/s Well Done (in {ChefFx.CookMax / (ChefFx.CookPerTick / ChefFx.TickTime):0.0} s); mallet {ChefFx.MalletDamage / ChefFx.MalletCooldown:0}/s, {ChefFx.MalletDamage * (1f + ChefFx.StageBonus[3]) / ChefFx.MalletCooldown:0}/s Well Done" );
		SoundsPlayed( "chefbot", "fry_start", "fry_sizzle", "cook_ding", "flambe", "mallet_swing", "mallet_smash", "spatula_flip", "meal_drop", "meal_eat", "truck_horn", "truck_hit", "grease_burn", "oil_tube", "oil_burst" );
		Done();
	}
}
