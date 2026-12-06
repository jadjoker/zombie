using Godot;

/// <summary>
/// --pinballbot (Eel-Bot and Chef-Bot are in EelChefTest.cs): a ball bounces
/// off a crab (Multiball splits it), a Pop Bumper pops a crab, lures one and rallies balls (Bumper Lane), the roll bowls a line
/// of crabs over (High Score). Each prints its guns against crabs by wave. With --shots (a window) pictures.
/// </summary>
public partial class AutoTest
{
	sealed class Arena
	{
		public Vector3 Spot, Ahead, Side;
		public readonly List<JunkCrab> Crabs = new();
	}

	async Task<Arena> ToyArena( RobotClass robot, string portrait )
	{
		await BotSetup( robot );
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		if ( inventory.Weapons.FirstOrDefault( w => w.Slot == 1 ) is { } first ) inventory.Select( first, force: true );
		await Wait( 0.5f );
		var (spot, ahead, side) = BotArena();
		var a = new Arena { Spot = spot, Ahead = ahead, Side = side };
		player.GlobalPosition = spot + Vector3.Up * 0.1f;
		await Wait( 0.3f );
		await BotPortrait( portrait );
		return a;
	}

	void Stand( Arena a ) { player.GlobalPosition = a.Spot + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; }
	JunkCrab Crab( Arena a, Vector3 at, float hp ) { var c = JunkCrab.Spawn( GetTree().CurrentScene, Nav.Closest( player, at ), hp ); a.Crabs.Add( c ); return c; }
	void Clear( Arena a ) { foreach ( var c in a.Crabs ) if ( IsInstanceValid( c ) ) c.QueueFree(); a.Crabs.Clear(); }
	static float Hp( Creature c ) => IsInstanceValid( c ) && !c.IsDead ? c.Health.Current : 0f;

	async Task Face( Arena a, Vector3 at )
	{
		Stand( a );
		await Wait( 0.1f );
		AimAt( at );
		await Wait( 0.1f );
		AimAt( at );
	}

	/// <summary> The end of a run: the balls still out are put away a few frames before the quit. </summary>
	async void Done()
	{
		GD.Print( "[autotest] done" );
		foreach ( var b in BotBall.All.ToList() ) b.End();
		for ( var i = 0; i < 3; i++ ) await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
		GetTree().Quit();
	}

	static Vector3 CrabBody( Creature c ) => SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up * 0.9f );

	// ---------------------------------------------------------------- Pinball-Bot

	async Task PinballBotTest()
	{
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var a = await ToyArena( RobotClass.PinballBot, "pinballbot_portrait" );
		var launcher = inventory.Weapons.FirstOrDefault( w => w.Pinball );
		var bumpers = inventory.Weapons.FirstOrDefault( w => w.Bumpers );
		Check( launcher is not null && bumpers is not null, "Pinball-Bot has no launcher or Pop Bumper" );
		if ( launcher is null || bumpers is null ) { Done(); return; }
		inventory.Select( launcher, force: true );
		launcher.InfiniteAmmo = true;
		await Wait( 0.4f );
		var skills = PlayerSkills.Of( player );
		var jet = player.GetNode<Jetpack>( "Jetpack" );

		// ---- The plunger pulls back on its own as the trigger is held ----
		launcher.TestHoldPull = true;
		await Wait( 0.7f );
		var pulled = launcher.SpringPull;
		if ( shots is not null ) await Shot( "pinball_pull" );
		launcher.TestHoldPull = false;
		await Wait( 0.3f );
		GD.Print( $"[autotest] pinballbot: the plunger pulled to {pulled:0.00}" );
		Check( pulled > 0.9f, "holding the trigger did not pull the plunger back" );
		foreach ( var b in BotBall.All.ToList() ) b.End();
		await Wait( 0.5f );

		// ---- A ball off a crab, kicked on to the next like off a pop bumper; Multiball ----
		var crab = Crab( a, a.Spot + a.Ahead * 8f, 2000f );
		var second = Crab( a, a.Spot + a.Ahead * 8f + a.Side * 4f, 2000f );
		var third = Crab( a, a.Spot + a.Ahead * 12f + a.Side * 0.5f, 2000f );   // clear of the station that stands off to one side
		await Wait( 0.8f );
		await Face( a, crab.GlobalPosition + Vector3.Up * 0.3f );
		var hp = Hp( crab );
		var hp2 = Hp( second ) + Hp( third );
		launcher.TestLaunch( 1f );
		if ( shots is not null ) { await Wait( 0.12f ); await Shot( "pinball_ball" ); await Wait( 0.18f ); await Shot( "pinball_bumper" ); }
		await Wait( 1.2f );
		GD.Print( $"[autotest] pinballbot: balls {PinballFx.Balls}, hits {PinballFx.BallHits}, longest chain {PinballFx.LongestChain}, fastest {PinballFx.FastestBall:0.0} m/s; the crab lost {hp - Hp( crab ):0}, the other two {hp2 - Hp( second ) - Hp( third ):0}" );
		Check( PinballFx.BallHits >= 1 && hp - Hp( crab ) > 12f && hp - Hp( crab ) < 260f, "the pinball did not hit the crab for a fair amount" );
		Check( PinballFx.LongestChain >= 4 && hp2 - Hp( second ) - Hp( third ) > 5f, "the pinball was not kicked on to another crab" );
		foreach ( var b in BotBall.All.ToList() ) b.End();
		Clear( a );
		// A crowd walking in (the user's case: one shot into a pack should bounce round it many times).
		DevFlags.FreezeEnemies = false;
		var pack = new[] { (9f, 0f), (10.2f, 1.1f), (10.2f, -1.1f), (11.4f, 0.4f), (8.6f, -1.6f) }.Select( p => Crab( a, a.Spot + a.Ahead * p.Item1 + a.Side * p.Item2, 2000f ) ).ToList();
		await Wait( 0.9f );
		await Face( a, pack[0].GlobalPosition + Vector3.Up * 0.3f );
		var longestBefore = PinballFx.LongestChain;
		PinballFx.LongestChain = 0;
		launcher.TestLaunch( 1f );
		if ( shots is not null ) { await Wait( 0.5f ); await Shot( "pinball_pack" ); }
		await Wait( 2.5f );
		var packHurt = pack.Count( c => IsInstanceValid( c ) && Hp( c ) < 2000f );
		GD.Print( $"[autotest] pinballbot: into a walking pack of 5: chain {PinballFx.LongestChain}, crabs hit {packHurt}" );
		Check( PinballFx.LongestChain >= 8 && packHurt >= 4, "a ball into a pack didn't bounce round it" );
		PinballFx.LongestChain = Math.Max( PinballFx.LongestChain, longestBefore );
		DevFlags.FreezeEnemies = true;
		foreach ( var b in BotBall.All.ToList() ) b.End();
		Clear( a );
		// Aim assist (the Gore Vac's): a shot a little wide of a crab still finds it.
		var wide = Crab( a, a.Spot + a.Ahead * 12f, 2000f );
		await Wait( 0.8f );
		Stand( a );
		await Face( a, wide.GlobalPosition + Vector3.Up * 0.3f + a.Side * 1.1f );
		var wideHp = Hp( wide );
		var assistedBefore = PinballFx.Assisted;
		launcher.TestLaunch( 1f );
		await Wait( 1f );
		GD.Print( $"[autotest] pinballbot: aimed 1.1 m wide of a crab: assisted {PinballFx.Assisted - assistedBefore}, the crab lost {wideHp - Hp( wide ):0}" );
		Check( PinballFx.Assisted > assistedBefore && wideHp - Hp( wide ) > 5f, "a pinball aimed just wide of a crab did not home onto it" );
		foreach ( var b in BotBall.All.ToList() ) b.End();
		Clear( a );
		crab = Crab( a, a.Spot + a.Ahead * 8f, 2000f );
		await Wait( 0.8f );
		skills.Set( SkillId.Multiball, 2 );
		await Wait( 2f );
		Stand( a );
		await Face( a, crab.GlobalPosition + Vector3.Up * 0.3f );   // (the pack may have shoved the player about)
		var splitsBefore = PinballFx.Splits;
		launcher.TestLaunch( 1f );
		await Wait( 0.8f );
		PinballFx.Splits -= splitsBefore;
		GD.Print( $"[autotest] pinballbot: Multiball split {PinballFx.Splits}" );
		Check( PinballFx.Splits == 2, "Multiball did not split the ball in three" );
		Clear( a );
		foreach ( var b in BotBall.All.ToList() ) b.End();

		await PopBumperTest( a, launcher, bumpers, skills );

		// ---- The roll: third person, a ball with its own momentum that bowls a line of crabs over (and kills a weak
		// one at the end); High Score ----
		skills.Set( SkillId.HighScore, 2 );
		var line = new[] { 3f, 5.5f, 8f }.Select( d => Crab( a, a.Spot + a.Ahead * d, 600f ) ).ToList();
		var weak = Crab( a, a.Spot + a.Ahead * 10.5f, 100f );
		await Wait( 0.8f );
		Stand( a );
		await Face( a, a.Spot + a.Ahead * 10f + Vector3.Up * 0.5f );
		await Wait( 0.1f );
		var hps = line.Select( Hp ).ToList();
		var bowledBefore = PinballFx.Bowled;
		var start = player.GlobalPosition;
		jet.TestRoll();
		var wentThird = player.ThirdPerson;
		var low = 0f;
		var fastest = 0f;
		for ( var i = 0; i < 40 && jet.Rolling; i++ )
		{
			low = MathF.Max( low, player.EyeDrop );
			fastest = MathF.Max( fastest, player.Velocity.Flat().Length() );
			if ( i == 8 && shots is not null ) await Shot( "pinball_roll" );
			await Wait( 0.05f );
		}
		var travelled = (player.GlobalPosition - start).Flat().Length();
		if ( jet.Rolling ) jet.TestRoll();
		await Wait( 0.3f );
		GD.Print( $"[autotest] pinballbot: rolls {PinballFx.Rolls}, third person {wentThird} (after {player.ThirdPerson}), bowled {PinballFx.Bowled - bowledBefore}, High Scores {PinballFx.HighScores}; rolled {travelled:0.0} m at up to {fastest:0.0} m/s; the view dropped {low:0.00} m; crabs {string.Join( ", ", hps.Select( h => h.ToString( "0" ) ) )} -> {string.Join( ", ", line.Select( c => Hp( c ).ToString( "0" ) ) )}, the weak one {(IsInstanceValid( weak ) && !weak.IsDead ? $"lived ({Hp( weak ):0} hp, grabbed {weak.Grabbed})" : "died")}" );
		Check( wentThird && !player.ThirdPerson, "the roll did not go to third person and back" );
		Check( PinballFx.Bowled - bowledBefore >= 3 && travelled > 5f && low > 0.5f, "the roll did not bowl the line of crabs over" );
		Check( !IsInstanceValid( weak ) || weak.IsDead, "the roll did not kill a weak crab" );
		Check( PinballFx.HighScores == 1, "High Score did not go off after bowling three" );
		Check( PinballFx.ShellBumps >= 3, "the Bumper Shell did not bump the crabs" );
		Clear( a );
		foreach ( var b in BotBall.All.ToList() ) b.End();
		await Wait( 0.3f );

		// ---- Plunger Launch: a full pull launches the roll much faster than a tap ----
		jet.TestRefill();
		Stand( a );
		await Face( a, a.Spot + a.Ahead * 10f + Vector3.Up * 0.5f );
		jet.TestRollCharged( 1f );
		var launched = jet.RollLaunch;
		var launchFastest = 0f;
		for ( var i = 0; i < 6; i++ ) { await Wait( 0.05f ); launchFastest = MathF.Max( launchFastest, player.Velocity.Flat().Length() ); }
		if ( jet.Rolling ) jet.TestRoll();
		GD.Print( $"[autotest] pinballbot: Plunger Launch at full pull {launched:0.0} m/s (a tap {PinballFx.RollStart:0.0}), reached {launchFastest:0.0} m/s" );
		Check( launched > PinballFx.RollStart * 2f && launchFastest > PinballFx.RollStart * 1.6f, "a full plunger pull did not launch the roll faster" );
		await Wait( 0.5f );

		// ---- Held (issue #67): past a full pull it launches, and stays a ball while mouse 4 is held ----
		jet.TestRefill();
		Stand( a );
		var hold = PinballFx.RollTime + 1.5f;
		jet.TestRollHold( hold );
		await Wait( PinballFx.RollChargeTime + 0.2f );
		var heldLaunch = jet.Rolling && jet.HoldingRoll;
		await Wait( hold - PinballFx.RollChargeTime - 0.4f );
		var stillIn = jet.Rolling;
		await Wait( 0.6f );
		var letGo = jet.Rolling && !jet.HoldingRoll;
		await Wait( PinballFx.RollTime + 0.4f );
		var over = !jet.Rolling;
		if ( jet.Rolling ) jet.TestRoll();
		GD.Print( $"[autotest] pinballbot: held roll: launched on its own {heldLaunch}, still a ball after {hold - 0.2f:0.0} s held {stillIn}, rolling on after letting go {letGo}, over a roll later {over}" );
		Check( heldLaunch && stillIn && letGo && over, "holding mouse 4 did not keep the Pinball-Bot in the ball, or letting go did not end it" );
		await Wait( 0.5f );

		// ---- Tilt Slam: a hop, jump again in the air, and the landing throws the crabs round it ----
		jet.TestRefill();
		Stand( a );
		// The magnet would drag the side crabs into the roll and bowl them away before the slam: test the slam alone.
		var assist = Jetpack.RollAssist;
		Jetpack.RollAssist = Jetpack.RollAssists.None;
		var ring = new[] { 2.2f, -2.2f }.Select( x => Crab( a, a.Spot + a.Ahead * 3f + a.Side * x, 600f ) ).Append( Crab( a, a.Spot + a.Ahead * 5.5f, 600f ) ).ToList();
		await Wait( 0.8f );
		Stand( a );
		await Face( a, a.Spot + a.Ahead * 10f + Vector3.Up * 0.5f );
		var ringHp = ring.Sum( Hp );
		var slamsBefore = PinballFx.Slams;
		var slamHitsBefore = PinballFx.SlamHits;
		jet.TestRoll();
		await Wait( 0.12f );
		jet.TestRollJump();
		await Wait( 0.2f );
		var slammed = !player.IsOnGround;
		jet.TestRollJump();
		if ( shots is not null ) { await Wait( 0.08f ); await Shot( "pinball_slam" ); }
		for ( var i = 0; i < 20 && PinballFx.Slams == slamsBefore; i++ ) await Wait( 0.05f );
		await Wait( 0.3f );
		if ( jet.Rolling ) jet.TestRoll();
		GD.Print( $"[autotest] pinballbot: Tilt Slam {PinballFx.Slams - slamsBefore} (airborne {slammed}), crabs hit {PinballFx.SlamHits - slamHitsBefore}, they lost {ringHp - ring.Sum( Hp ):0}" );
		Check( PinballFx.Slams - slamsBefore == 1 && PinballFx.SlamHits - slamHitsBefore >= 2, "the Tilt Slam did not hit the crabs round its landing" );
		Jetpack.RollAssist = assist;
		Clear( a );
		await Wait( 0.3f );
		BalanceLine( launcher );
		BalanceLine( bumpers );
		SoundsPlayed( "pinballbot", "plunger_pull", "plunger_launch" );
		Done();
	}

	/// <summary>
	/// The Pop Bumper: thrown onto a crab it pops it away at once; a crab near one is lured in; a ball with no other crab
	/// to chain to goes to the bumper and comes back to the lone crab, again and again; with no crab at all two bumpers
	/// rally a ball between them; Bumper Lane zaps a crab between two; right click pops what is round them.
	/// </summary>
	async Task PopBumperTest( Arena a, PlayerWeapon launcher, PlayerWeapon bumpers, PlayerSkills skills )
	{
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		inventory.Select( bumpers, force: true );
		await Wait( 0.5f );
		if ( shots is not null ) await Shot( "bumper_gun" );

		// Thrown onto a crab: it pops it away the moment it lands.
		var target = Crab( a, a.Spot + a.Ahead * 5f, 600f );
		await Wait( 0.8f );
		await Face( a, CrabBody( target ) );
		var hp = Hp( target );
		var (landPops, launched) = (PinballFx.LandPops, PinballFx.Launched);
		var thrown = bumpers.TestThrow();
		for ( var i = 0; i < 40 && IsInstanceValid( thrown ) && !thrown.Landed; i++ ) await Wait( 0.05f );
		if ( shots is not null ) { await Wait( 0.05f ); await Shot( "bumper_land" ); }
		await Wait( 0.6f );
		GD.Print( $"[autotest] pinballbot: bumper landed {IsInstanceValid( thrown ) && thrown.Landed}, land pops {PinballFx.LandPops - landPops}, launched {PinballFx.Launched - launched}; the crab lost {hp - Hp( target ):0}" );
		Check( PinballFx.LandPops > landPops && PinballFx.Launched > launched && hp - Hp( target ) > 30f, "a bumper thrown onto a crab did not pop it away" );
		Clear( a );
		foreach ( var b in PopBumper.Of( player ) ) b.Break();
		await Wait( 0.3f );

		// The lure: a crab 5 m off drifts in and gets popped.
		var spot = a.Spot + a.Ahead * 4f + a.Side * 3f;
		var post = PopBumper.Throw( bumpers, player, spot + Vector3.Up * 0.6f, Vector3.Down );
		await Wait( 0.4f );
		var lured = Crab( a, spot + a.Ahead * 5f, 600f );
		await Wait( 0.3f );
		var startGap = (lured.GlobalPosition - post.GlobalPosition).Flat().Length();
		var nearest = startGap;
		var pops = PinballFx.Pops;
		for ( var i = 0; i < 60 && PinballFx.Pops == pops; i++ ) { await Wait( 0.05f ); if ( IsInstanceValid( lured ) ) nearest = MathF.Min( nearest, (lured.GlobalPosition - post.GlobalPosition).Flat().Length() ); }
		if ( shots is not null ) await Shot( "bumper_lure" );
		GD.Print( $"[autotest] pinballbot: lure: the crab came from {startGap:0.0} m to {nearest:0.0} m, pops {PinballFx.Pops - pops}" );
		Check( nearest < startGap - 2f && PinballFx.Pops > pops, "the bumper did not lure the crab in and pop it" );
		Clear( a );
		foreach ( var b in PopBumper.Of( player ) ) b.Break();
		await Wait( 0.3f );

		// Issue #69: a bumper kicks at the nearest enemy it can see, not one behind a wall.
		{
			var from = a.Spot + a.Ahead * 4f + Vector3.Up * 1.2f;
			var hidden = Crab( a, from + a.Ahead * 3f, 600f );
			var seen = Crab( a, from + a.Side * 6f, 600f );
			await Wait( 0.8f );
			var wallAt = (from + CrabBody( hidden )) * 0.5f;
			var wall = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0 };
			wall.AddChild( new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3( 4f, 4f, 0.3f ) } } );
			GetTree().CurrentScene.AddChild( wall );
			wall.GlobalPosition = wallAt;
			wall.LookAt( wallAt + a.Ahead, Vector3.Up );
			await Wait( 0.1f );
			var lineBlocked = PinballFx.LineBlocked;
			var picked = PinballFx.NextTarget( from, Vector3.Forward, 12f, null, null, -1f, nearest: true );
			GD.Print( $"[autotest] pinballbot: wall test: picked {(picked == seen ? "the one in sight" : picked == hidden ? "the one behind the wall" : "none")}, passed over {PinballFx.LineBlocked - lineBlocked}" );
			Check( picked == seen && PinballFx.LineBlocked > lineBlocked, "the bumper's target pick went for a crab behind a wall" );
			wall.QueueFree();
			Clear( a );
			await Wait( 0.3f );
		}

		// Issue #69: a big boss is aimed at by its parts, and with no bumper a ball comes back at it.
		{
			var crabNow = Crab( a, a.Spot + a.Ahead * 6f, 600f );
			var kraken = Kraken.Spawn( GetTree().CurrentScene, Nav.Closest( player, a.Spot + a.Ahead * 12f ), 50000f );
			await Wait( 1.5f );
			var big = PinballFx.IsBig( kraken );
			var aim = PinballFx.AimAt( kraken, player.GlobalPosition + Vector3.Up * 1.2f );
			var nearPart = float.MaxValue;
			foreach ( var part in PinballFx.PartsOf( kraken ) ?? new() ) nearPart = MathF.Min( nearPart, part.GlobalPosition.DistanceTo( aim ) );
			GD.Print( $"[autotest] pinballbot: big: kraken {big}, crab {PinballFx.IsBig( crabNow )}; aim {nearPart:0.00} m from a part" );
			Check( big && !PinballFx.IsBig( crabNow ) && nearPart < 0.05f, "a big boss was not aimed at by its parts" );
			Clear( a );
			foreach ( var b in PopBumper.Of( player ) ) b.Break();
			inventory.Select( launcher, force: true );
			await Wait( 0.4f );
			await Face( a, aim );
			var returned = PinballFx.BossReturned;
			var bossHits = PinballFx.BallHits;
			launcher.TestLaunch( 1f );
			await Wait( 3f );
			GD.Print( $"[autotest] pinballbot: lone boss, no bumper: returns {PinballFx.BossReturned - returned}, ball hits {PinballFx.BallHits - bossHits}" );
			Check( PinballFx.BossReturned > returned && PinballFx.BallHits - bossHits >= 2, "a ball did not come back at a lone boss" );
			foreach ( var b in BotBall.All.ToList() ) b.End();
			kraken.QueueFree();
			inventory.Select( bumpers, force: true );
			await Wait( 0.4f );
		}

		// A lone crab (a boss stand-in): the ball goes to the bumper and back, again and again.
		PopBumper.TestNoLure = true;
		inventory.Select( launcher, force: true );
		await Wait( 0.4f );
		var side = PopBumper.Throw( bumpers, player, a.Spot + a.Ahead * 5f + a.Side * 4f + Vector3.Up * 0.6f, Vector3.Down );
		var lone = Crab( a, a.Spot + a.Ahead * 9f, 3000f );
		await Wait( 0.8f );
		await Face( a, CrabBody( lone ) );
		hp = Hp( lone );
		var (kicks, hits) = (PinballFx.BumperKicks, PinballFx.BallHits);
		launcher.TestLaunch( 1f );
		if ( shots is not null ) { await Wait( 0.6f ); await Shot( "bumper_rally_boss" ); }
		await Wait( 3f );
		GD.Print( $"[autotest] pinballbot: lone crab: bumper kicks {PinballFx.BumperKicks - kicks}, ball hits {PinballFx.BallHits - hits}, it lost {hp - Hp( lone ):0}" );
		Check( PinballFx.BumperKicks - kicks >= 2 && PinballFx.BallHits - hits >= 3, "the ball did not go bumper to lone crab and back" );
		foreach ( var b in BotBall.All.ToList() ) b.End();
		Clear( a );
		await Wait( 0.3f );

		// No crab at all: a second bumper, and a ball shot at the first rallies between them.
		var far = PopBumper.Throw( bumpers, player, a.Spot + a.Ahead * 12f + a.Side * 4f + Vector3.Up * 0.6f, Vector3.Down );
		await Wait( 0.5f );
		await Face( a, side.Top );
		var rallies = PinballFx.Rallies;
		launcher.TestLaunch( 1f );
		await Wait( 2.5f );
		GD.Print( $"[autotest] pinballbot: two bumpers, no crabs: rallies {PinballFx.Rallies - rallies}" );
		Check( PinballFx.Rallies - rallies >= 3, "two bumpers did not rally a ball between them" );
		foreach ( var b in BotBall.All.ToList() ) b.End();
		// Kicks wear bumpers out (BumperHits), so the rest gets a fresh pair.
		foreach ( var b in PopBumper.Of( player ) ) b.Break();
		await Wait( 0.3f );
		side = PopBumper.Throw( bumpers, player, a.Spot + a.Ahead * 5f + a.Side * 4f + Vector3.Up * 0.6f, Vector3.Down );
		far = PopBumper.Throw( bumpers, player, a.Spot + a.Ahead * 12f + a.Side * 4f + Vector3.Up * 0.6f, Vector3.Down );
		await Wait( 0.5f );

		// Bumper Lane: a crab between the two is zapped.
		skills.Set( SkillId.BumperLane, 2 );
		var between = Crab( a, (side.GlobalPosition + far.GlobalPosition) * 0.5f, 600f );
		await Wait( 0.8f );
		hp = Hp( between );
		var zaps = PinballFx.LaneZaps;
		await Wait( 1.5f );
		if ( shots is not null ) { await Face( a, between.GlobalPosition ); await Shot( "bumper_lane" ); }
		GD.Print( $"[autotest] pinballbot: Bumper Lane zaps {PinballFx.LaneZaps - zaps}; the crab lost {hp - Hp( between ):0}" );
		Check( PinballFx.LaneZaps > zaps && hp - Hp( between ) > 10f, "Bumper Lane did not zap the crab between the bumpers" );
		skills.Set( SkillId.BumperLane, 0 );
		Clear( a );

		// Right click: every bumper pops what is round it.
		var near = Crab( a, side.GlobalPosition + a.Ahead * 2.1f, 600f );
		await Wait( 0.8f );
		hp = Hp( near );
		var manual = PinballFx.ManualPops;
		bumpers.TestPopAll();
		await Wait( 0.3f );
		GD.Print( $"[autotest] pinballbot: manual pops {PinballFx.ManualPops - manual}; the crab lost {hp - Hp( near ):0}" );
		Check( PinballFx.ManualPops > manual && hp - Hp( near ) > 30f, "right click did not pop the crab by the bumper" );
		Clear( a );
		PopBumper.TestNoLure = false;
		foreach ( var b in PopBumper.Of( player ) ) b.Break();
		await Wait( 0.3f );
	}
}
