using Godot;

/// <summary>
/// --goobot and --pinballbot: the physics robots (Eel-Bot and Chef-Bot are in EelChefTest.cs). Goo-Bot: goo blobs stack on a crab (each
/// harder), a blob restarts the clock, the ball pops and splashes, a 6th blob pops it at once (Big Ball Energy), the
/// jelly springs from crab to crab (Mother Jelly, Volatile), the splat jump glues a crab (Gooquake). Pinball-Bot: a ball bounces
/// off a crab (Multiball splits it), the flippers whack a crab and slap a ball back out (Ramp), the roll bowls a line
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

	// ---------------------------------------------------------------- Goo-Bot

	static Vector3 CrabBody( Creature c ) => SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up * 0.9f );

	async Task GooBotTest()
	{
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var a = await ToyArena( RobotClass.GooBot, "goobot_portrait" );
		var goo = inventory.Weapons.FirstOrDefault( w => w.Goo );
		var golems = inventory.Weapons.FirstOrDefault( w => w.Golems );
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		Check( goo is not null && golems is not null, "Goo-Bot has no goo gun or golem launcher" );
		Check( me.Health.MaxHealth == RobotClass.GooBot.BaseHealth, $"Goo-Bot's health is {me.Health.MaxHealth}" );
		if ( goo is null || golems is null ) { Done(); return; }
		Check( goo.Ammo == 32 && goo.MagazineSize == 32 && goo.Reserve == 320, $"the goo gun holds {goo.Ammo}/{goo.Reserve}, not 32/320" );
		inventory.Select( goo, force: true );
		await Wait( 0.4f );
		var skills = PlayerSkills.Of( player );
		var jet = player.GetNode<Jetpack>( "Jetpack" );
		if ( shots is not null )
		{
			// The back: the goo tank.
			player.ThirdPerson = true;
			await Wait( 0.3f );
			var body = player.GlobalPosition + Vector3.Up * 1.1f;
			var face = new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward;
			var eye = body - face * 2f + face.Cross( Vector3.Up ) * 0.8f + Vector3.Up * 0.4f;
			var view = new Transform3D( Basis.LookingAt( (body - eye).Normalized(), Vector3.Up ), eye );
			player.CameraOverride = _ => view;
			await Wait( 0.3f );
			await Shot( "goobot_back" );
			player.CameraOverride = null;
			player.ThirdPerson = false;
			await Wait( 0.3f );
		}

		// ---- Blobs stack on a crab, each harder than the last; another blob restarts the clock; the pop splashes ----
		var crab = Crab( a, a.Spot + a.Ahead * 8f, 3000f );
		var side = Crab( a, a.Spot + a.Ahead * 8f + a.Side * 1.8f, 3000f );
		await Wait( 0.8f );
		await Face( a, CrabBody( crab ) );
		async Task SprayTo( int blobs )
		{
			for ( var i = 0; i < 80 && (GooBall.Of( crab )?.Blobs ?? 0) < blobs; i++ )
			{
				AimAt( CrabBody( crab ) );
				goo.TestSpray( 1f / 12f );
				await Wait( 1f / 12f );
			}
			await Wait( 0.6f );   // (what is still in the air lands)
		}
		var sprayedHp = Hp( crab );
		await SprayTo( 3 );
		var ball = GooBall.Of( crab );
		var spent = goo.MagazineSize - goo.Ammo;
		GD.Print( $"[autotest] goobot: {spent} ammo of stream, ball {ball?.Blobs ?? 0}, the crab lost {sprayedHp - Hp( crab ):0}" );
		Check( ball is { Blobs: >= 3 } && spent < 28, "the stream did not build a goo ball" );
		Check( goo.BlobDamage( 3 ) > goo.BlobDamage( 1 ) && sprayedHp - Hp( crab ) > 60f, "the stream did not hurt the crab" );
		if ( shots is not null ) await Shot( "goo_ball3" );
		await Wait( ball?.PopTime - 2f ?? 3f );
		Check( GooFx.Pops == 0, "the ball popped before its time" );
		goo.InfiniteAmmo = true;
		await SprayTo( 4 );
		var left = GooBall.Of( crab )?.Left ?? 0f;
		Check( left > GooFx.PopTime - 2f, $"more goo did not restart the clock ({left:0.0} s left)" );
		var crabHp = Hp( crab );
		var sideHp = Hp( side );
		for ( var k = 0; k < 220 && GooFx.Pops == 0; k++ ) await Wait( 0.05f );
		await Wait( 0.1f );
		GD.Print( $"[autotest] goobot: pops {GooFx.Pops}; the crab lost {crabHp - Hp( crab ):0} to the pop, the one beside it {sideHp - Hp( side ):0}" );
		Check( GooFx.Pops == 1, "the goo ball never popped" );
		Check( crabHp - Hp( crab ) >= GooFx.PopPerBlob * 4f * 0.6f, "the pop did not hurt the crab by its 4 blobs" );
		Check( sideHp - Hp( side ) > 0f, "the pop's splash missed the crab beside it" );

		// ---- The 6th blob pops it at once; Big Ball Energy rolls a boulder on ----
		goo.InfiniteAmmo = true;
		skills.Set( SkillId.BigBallEnergy, 1 );
		await SprayTo( 6 );
		if ( shots is not null ) await Shot( "goo_ball5" );
		await Wait( 1f );
		Check( GooFx.Pops == 1 && GooBall.Of( crab ) is { Blobs: 6 }, "the full ball did not wait to be set off" );
		var before6 = Hp( crab );
		GooFx.Detonate( player );
		await Wait( 0.5f );
		GD.Print( $"[autotest] goobot: setting off the full ball took {before6 - Hp( crab ):0}" );
		Check( before6 - Hp( crab ) >= GooFx.PopPerBlob * 6f * 0.6f, "setting off the full ball did not hurt the crab" );
		await Wait( 0.1f );
		if ( shots is not null ) await Shot( "goo_bigpop" );
		GD.Print( $"[autotest] goobot: big pops {GooFx.BigPops}, boulders {GooFx.Boulders}, most blobs {GooFx.MostBlobs}" );
		Check( GooFx.BigPops == 1, "right click did not set off the full ball" );
		Check( GooFx.Boulders == 1, "Big Ball Energy did not roll a boulder" );
		await Wait( 1.5f );
		skills.Set( SkillId.BigBallEnergy, 0 );
		Clear( a );
		foreach ( var b in BotBall.All.ToList() ) b.End();

		// ---- The stream coats the sand, and the coat goes off under an enemy ----
		await Wait( 0.5f );
		Stand( a );
		AimAt( a.Spot + a.Ahead * 6f );
		goo.TestHoldGoo = true;
		for ( var k = 0; k < 30; k++ ) { AimAt( a.Spot + a.Ahead * 6f + a.Side * MathF.Sin( k * 0.2f ) * 1.5f ); await Wait( 1f / 30f ); if ( k == 20 && shots is not null ) await Shot( "goo_stream" ); }
		goo.TestHoldGoo = false;
		await Wait( 0.8f );
		if ( shots is not null ) await Shot( "goo_coat" );
		var coats = GooCoat.Find( player )?.Count ?? 0;
		var stood = Crab( a, a.Spot + a.Ahead * 6f, 3000f );
		await Wait( 0.6f );
		var stoodHp = Hp( stood );
		GooFx.Detonate( player );
		await Wait( 0.15f );
		if ( shots is not null ) await Shot( "goo_coat_burst" );
		await Wait( 0.6f );
		GD.Print( $"[autotest] goobot: {coats} patches of goo; set off, the crab in them lost {stoodHp - Hp( stood ):0}, {GooCoat.Find( player )?.Count ?? 0} left" );
		Check( coats > 4 && stoodHp - Hp( stood ) > 0f && (GooCoat.Find( player )?.Count ?? 0) == 0, "the goo on the ground did not go off under the crab" );
		Clear( a );

		// ---- The slam takes a swimmer down with it ----
		Stand( a );
		AimAt( player.GlobalPosition + a.Ahead * 4f );
		await Wait( 0.3f );
		var drags = GooFx.Dragged;
		var dropSplats = GooFx.Splats;
		jet.TestRefill();
		jet.TestSplat();
		await Wait( 0.5f );
		var floater = Crab( a, a.Spot + a.Ahead * 2f, 900f );
		floater.Grabbed = true;   // held up in the water like a swimmer
		floater.Pull( Vector3.Zero );
		var floatHp = 0f;
		for ( var k = 0; k < 300 && GooFx.Splats == dropSplats; k++ )
		{
			await Wait( 0.016f );
			AimAt( a.Spot + a.Ahead * 4f );
			if ( GooFx.Dragged > drags ) continue;
			var highUp = player.GlobalPosition.Y - SeaTerrain.HeightAt( a.Spot.X, a.Spot.Z );
			if ( highUp < 8f && player.Velocity.Y < 0f ) continue;
			floater.GlobalPosition = player.GlobalPosition with { Y = player.GlobalPosition.Y - highUp + 6f };
			floatHp = Hp( floater );
			floater.Grabbed = player.Velocity.Y > -5f;
		}
		if ( shots is not null ) { await Wait( 0.12f ); await Shot( "splat_wave" ); }
		await Wait( 0.5f );
		var floatY = floater.GlobalPosition.Y - SeaTerrain.HeightAt( floater.GlobalPosition.X, floater.GlobalPosition.Z );
		GD.Print( $"[autotest] goobot: the slam took down {GooFx.Dragged - drags} (hits {GooFx.DragHits}); it lost {floatHp - Hp( floater ):0}, is {floatY:0.0} m up, held {floater.Grabbed}" );
		Check( GooFx.Dragged == drags + 1 && floatHp - Hp( floater ) > GooFx.SplatDamage && floatY < 1.5f && !floater.Grabbed, "the slam did not take the floating enemy down with it" );
		Clear( a );
		GooFx.Splats = 0;
		await Wait( 2f );

		// ---- Goo golems: one hops to a crab, swallows it (held still), digests it, goos it and pops; a big one; set off; Mother Gloop ----
		inventory.Select( golems, force: true );
		golems.InfiniteAmmo = true;
		await Wait( 0.5f );
		var prey = Crab( a, a.Spot + a.Ahead * 11f + a.Side * 3f, 800f );
		DevFlags.FreezeEnemies = false;
		await Wait( 0.6f );
		DevFlags.FreezeEnemies = true;
		await Face( a, a.Spot + a.Ahead * 6f );
		var preyHp = Hp( prey );
		var golem = golems.TestGolem( false );
		if ( shots is not null && golem is not null )
		{
			await Wait( 1.1f );
			var at = golem.GlobalPosition + Vector3.Up * 0.4f;
			var path = (prey.GlobalPosition - at).Flat().Normalized();
			var eye = at + path.Cross( Vector3.Up ) * 3.2f + path * 0.8f + Vector3.Up * 0.7f;
			var view = new Transform3D( Basis.LookingAt( (at - eye).Normalized(), Vector3.Up ), eye );
			DevFlags.HideWeapon = true;
			player.CameraOverride = _ => view;
			await Wait( 0.12f );
			await Shot( "golem_hop" );
			player.CameraOverride = null;
			DevFlags.HideWeapon = false;
		}
		Check( golem is not null, "the Golem Launcher spat no golem" );
		for ( var k = 0; k < 120 && golem is not null && IsInstanceValid( golem ) && !golem.Holding; k++ ) await Wait( 0.05f );
		var held = golem is not null && IsInstanceValid( golem ) && golem.Holding && golem.Target == prey;
		await Wait( 0.6f );
		if ( shots is not null && golem is not null && IsInstanceValid( golem ) )
		{
			var at = golem.GlobalPosition + Vector3.Up * 0.6f;
			var eye = at + (player.GlobalPosition - at).Flat().Normalized() * 2.6f + Vector3.Up * 0.9f;
			var view = new Transform3D( Basis.LookingAt( (at - eye).Normalized(), Vector3.Up ), eye );
			DevFlags.HideWeapon = true;
			player.CameraOverride = _ => view;
			await Wait( 0.12f );
			await Shot( "golem_hold" );
			player.CameraOverride = null;
			DevFlags.HideWeapon = false;
		}
		var stunned = prey.StunnedUntil > Clock.Now;
		await Wait( 1.5f );
		GD.Print( $"[autotest] goobot: golem held the crab {held}, kept it still {stunned}, it lost {preyHp - Hp( prey ):0}, goo {GooBall.Of( prey )?.Blobs ?? 0}, golem damage {GooFx.GolemDamage:0}" );
		Check( held && stunned, "the golem did not hop to the crab and swallow it" );
		Check( preyHp - Hp( prey ) > 20f && GooBall.Of( prey ) is not null, "the golem did not digest and goo the crab" );
		for ( var k = 0; k < 120 && golem is not null && IsInstanceValid( golem ); k++ ) await Wait( 0.05f );
		Check( GooFx.GolemPops >= 1, "the golem never popped" );
		foreach ( var b in GooBall.All.ToList() ) b.QueueFree();
		// A big one, set off early by right click.
		await Wait( 0.5f );
		golems.TestGolem( true );
		await Wait( 2.5f );
		var pops = GooFx.GolemPops;
		var bigHeld = GooGolem.All.Any( g => g.Holding && g.Size > 1.5f );
		GooFx.Detonate( player );
		await Wait( 0.3f );
		GD.Print( $"[autotest] goobot: big golem holding {bigHeld}, set off {GooFx.GolemPops - pops}" );
		Check( GooFx.GolemPops > pops && GooGolem.All.Count == 0, "right click did not set the golem off" );
		// Mother Gloop: a pop splits into little golems.
		skills.Set( SkillId.MotherJelly, 1 );
		golems.TestGolem( false );
		await Wait( 1.5f );
		GooFx.Detonate( player );
		await Wait( 0.4f );
		GD.Print( $"[autotest] goobot: golems made {GooFx.GolemsMade}, split {GooFx.GolemSplits}, left {GooGolem.All.Count}" );
		Check( GooFx.GolemSplits == 2 && GooGolem.All.Count == 2, "Mother Gloop did not split the golem" );
		if ( shots is not null ) await Shot( "golem_split" );
		skills.Set( SkillId.MotherJelly, 0 );
		foreach ( var g in GooGolem.All.ToList() ) g.QueueFree();
		Clear( a );
		foreach ( var b in BotBall.All.ToList() ) b.End();
		inventory.Select( goo, force: true );
		await Wait( 0.5f );

		// ---- The splat jump glues and goos a crab; Gooquake ----
		var near = Crab( a, a.Spot + a.Ahead * 2.5f, 600f );
		await Wait( 0.8f );
		Stand( a );
		await Wait( 0.1f );
		var hp = Hp( near );
		var from = player.GlobalPosition;
		jet.TestRefill();
		jet.TestSplat();
		await Wait( 0.35f );
		if ( shots is not null ) await Shot( "splat_air" );
		var took = 0f;
		for ( var k = 0; k < 120 && GooFx.Splats == 0; k++ ) { await Wait( 0.03f ); took += 0.03f; }
		GD.Print( $"[autotest] goobot: the splat jump took {took + 0.35f:0.0} s and landed {(player.GlobalPosition - from).Flat().Length():0.0} m from the start" );
		await Wait( 0.05f );
		if ( shots is not null ) await Shot( "splat_land" );
		GD.Print( $"[autotest] goobot: splats {GooFx.Splats}; the crab lost {hp - Hp( near ):0}, glued {near.StunnedUntil > Clock.Now}, goo {GooBall.Of( near )?.Blobs ?? 0}" );
		Check( GooFx.Splats == 1 && Hp( near ) < hp, "the splat did not land on and hurt the crab" );
		Check( near.StunnedUntil > Clock.Now && GooBall.Of( near ) is not null, "the splat did not glue and goo the crab" );
		skills.Set( SkillId.Gooquake, 2 );
		await Wait( 1.5f );
		Stand( a );
		hp = Hp( near );
		jet.TestRefill();
		jet.TestSplat();
		for ( var k = 0; k < 120 && GooFx.Splats == 1; k++ ) await Wait( 0.03f );
		await Wait( 0.5f );
		GD.Print( $"[autotest] goobot: quakes {GooFx.Quakes}; the crab lost {hp - Hp( near ):0}" );
		Check( GooFx.Quakes == 1 && (hp - Hp( near ) > GooFx.QuakeDamage( 2 ) * 0.8f || !IsInstanceValid( near ) || near.IsDead), "Gooquake did not fling and hurt the crab" );
		Clear( a );
		skills.Set( SkillId.Gooquake, 0 );

		// ---- The splat jump goes 14 m up, and the slam lands where you look ----
		await Wait( 1f );
		Stand( a );
		await Wait( 0.2f );
		var spot = a.Spot + a.Ahead * 7f;
		AimAt( spot );
		var start = player.GlobalPosition;
		var splats = GooFx.Splats;
		jet.TestRefill();
		jet.TestSplat();
		// It costs `SplatCost` of the bar: a second one at once is refused (no spamming it).
		var powerAfter = jet.PowerFraction;
		await Wait( 0.05f );
		jet.TestSplat();
		Check( Math.Abs( powerAfter - (1f - GooFx.SplatCost) ) < 0.03f, $"the splat jump left {powerAfter:P0} of the bar, not {1f - GooFx.SplatCost:P0}" );
		for ( var k = 0; k < 200 && GooFx.Splats == splats; k++ ) { await Wait( 0.03f ); if ( jet.Splatting ) AimAt( spot ); }
		var miss = (player.GlobalPosition - spot).Flat().Length();
		var below = SeaTerrain.HeightAt( player.GlobalPosition.X, player.GlobalPosition.Z ) - player.GlobalPosition.Y;
		GD.Print( $"[autotest] goobot: the splat jump peaked {jet.SplatPeak:0.0} m up and landed {miss:0.0} m from the spot looked at ({(spot - start).Flat().Length():0.0} m out), feet {-below:0.00} m over the ground" );
		Check( jet.SplatPeak > GooFx.SplatHeight - 1.5f, $"the splat jump only got {jet.SplatPeak:0.0} m up" );
		Check( miss < 2.5f, $"the slam landed {miss:0.0} m from where it was aimed" );
		Check( below < 0.3f, "the slam left the robot in the floor" );

		// ---- A slam into a V of steep slabs (too steep to stand on) still lands at once, not pinned for seconds ----
		await Wait( 1.5f );
		Stand( a );
		var vee = new Node3D { Name = "Test Vee" };
		GetTree().CurrentScene.AddChild( vee );
		vee.GlobalPosition = player.GlobalPosition + Vector3.Up * 1.2f;
		vee.GlobalBasis = Basis.LookingAt( a.Ahead.Flat().Normalized(), Vector3.Up );   // (long along the way the jump drifts)
		foreach ( var sideways in new[] { -1f, 1f } )
		{
			var slab = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0 };
			slab.AddChild( new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3( 3f, 0.3f, 14f ) } } );
			vee.AddChild( slab );
			slab.Position = new Vector3( sideways * 0.8f, 0.9f, 0f );   // (the bottom edges meet: no gap to drop through)
			slab.Rotation = new Vector3( 0f, 0f, sideways * Mathf.DegToRad( 60f ) );
		}
		player.GlobalPosition += Vector3.Up * 3.2f;   // over the V
		AimAt( player.GlobalPosition + Vector3.Down * 10f + a.Ahead * 0.1f );
		await Wait( 0.1f );
		splats = GooFx.Splats;
		var veeFrom = Clock.Now;
		jet.TestRefill();
		jet.TestSplat();
		var veeMiddle = vee.GlobalPosition + Vector3.Up * 0.3f;
		for ( var k = 0; k < 250 && GooFx.Splats == splats; k++ ) { await Wait( 0.03f ); if ( jet.Splatting && player.GlobalPosition.Y > veeMiddle.Y + 4f ) AimAt( veeMiddle ); }
		var veeTook = Clock.Now - veeFrom;
		GD.Print( $"[autotest] goobot: the slam into the V landed {GooFx.Splats - splats} in {veeTook:0.0} s, splatting {jet.Splatting}, came down on {Jetpack.LastSlamHit}" );
		Check( Jetpack.LastSlamHit.Contains( "StaticBody" ), "the slam missed the V" );
		Jetpack.LastSlamHit = "";
		Check( GooFx.Splats > splats && veeTook < GooFx.RiseMax + GooFx.SlamMax + 0.5f && !jet.Splatting, "the slam into the steep V pinned the robot" );
		vee.QueueFree();

		// ---- With a fish swarm biting, the splat jump still goes up and lands on the floor ----
		await Wait( 1.5f );
		Stand( a );
		DevFlags.FreezeEnemies = false;   // (the swarm must bite)
		var swarm = FishSwarm.SpawnHunter( GetTree().CurrentScene, a.Spot + a.Ahead * 3f + Vector3.Up * 1.4f, FishLooks.Colours[0], 50, 400f );
		var bites = FishSwarm.Bites;
		for ( var k = 0; k < 100 && FishSwarm.Bites < bites + 3; k++ ) await Wait( 0.05f );
		AimAt( player.GlobalPosition + a.Ahead * 3f );
		splats = GooFx.Splats;
		await Wait( 1.5f );   // (the power back)
		jet.TestRefill();
		jet.TestSplat();
		var lowest = 99f;
		for ( var k = 0; k < 200 && GooFx.Splats == splats; k++ )
		{
			await Wait( 0.03f );
			var p = player.GlobalPosition;
			lowest = MathF.Min( lowest, p.Y - SeaTerrain.HeightAt( p.X, p.Z ) );
		}
		await Wait( 0.5f );
		var p2 = player.GlobalPosition;
		var skid = player.Velocity.Flat().Length();
		var over = p2.Y - SeaTerrain.HeightAt( p2.X, p2.Z );
		GD.Print( $"[autotest] goobot: with fish biting ({FishSwarm.Bites - bites} bites) the splat peaked {jet.SplatPeak:0.0} m, landed {GooFx.Splats - splats}, lowest {lowest:0.00} m, after {over:0.00} m over the ground, on ground {player.IsOnGround}, came down on {Jetpack.LastSlamHit}, moving {skid:0.0} m/s" );
		Check( skid < 3f, $"the robot skidded on at {skid:0.0} m/s after the splat" );
		Check( jet.SplatPeak > GooFx.SplatHeight - 1.5f, $"with fish biting the splat jump only got {jet.SplatPeak:0.0} m up" );
		Check( GooFx.Splats > splats && over > -0.3f && lowest > -0.5f, "with fish biting the splat jump left the robot in the floor" );
		if ( IsInstanceValid( swarm ) ) swarm.QueueFree();
		DevFlags.FreezeEnemies = true;
		BalanceLine( goo );
		GD.Print( $"[autotest] balance: a full goo ball is {string.Join( " + ", Enumerable.Range( 1, 6 ).Select( b => goo.BlobDamage( b ).ToString( "0" ) ) )} = {Enumerable.Range( 1, 6 ).Sum( b => goo.BlobDamage( b ) ):0} from its blobs and {GooFx.PopPerBlob * 6:0} from the pop" );
		Done();
	}

	// ---------------------------------------------------------------- Pinball-Bot

	async Task PinballBotTest()
	{
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var a = await ToyArena( RobotClass.PinballBot, "pinballbot_portrait" );
		var launcher = inventory.Weapons.FirstOrDefault( w => w.Pinball );
		var flippers = inventory.Weapons.FirstOrDefault( w => w.Flippers );
		Check( launcher is not null && flippers is not null, "Pinball-Bot has no launcher or flippers" );
		if ( launcher is null || flippers is null ) { Done(); return; }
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

		// ---- The flippers: a tip hit is PERFECT and launches a human pinball into the crab behind ----
		inventory.Select( flippers, force: true );
		await Wait( 0.5f );
		var close = Crab( a, a.Spot + a.Ahead * 2.6f, 600f );
		var behind = Crab( a, a.Spot + a.Ahead * 6.5f, 600f );
		await Wait( 0.8f );
		await Face( a, close.GlobalPosition + Vector3.Up * 0.3f );
		var closeAt = (close.GlobalPosition - player.GlobalPosition).Flat().Length();
		hp = Hp( close );
		var hpBehind = Hp( behind );
		flippers.Flip( true );
		if ( shots is not null ) { await Wait( 0.03f ); await Shot( "pinball_flip" ); }
		var thrown = 0f;
		for ( var i = 0; i < 12; i++ ) { await Wait( 0.05f ); if ( IsInstanceValid( close ) ) thrown = MathF.Max( thrown, (close.GlobalPosition - player.GlobalPosition).Flat().Length() ); }
		GD.Print( $"[autotest] pinballbot: flips {PinballFx.Flips}, hits {PinballFx.FlipHits}, perfects {PinballFx.Perfects}, launched {PinballFx.Launched}, human pinball hits {PinballFx.HumanHitsDone}; the crab flew from {closeAt:0.0} m out to {thrown:0.0} m and lost {hp - Hp( close ):0}, the one behind lost {hpBehind - Hp( behind ):0}" );
		Check( PinballFx.FlipHits == 1 && PinballFx.Perfects == 1 && PinballFx.Launched == 1 && thrown > closeAt + 1.5f && hp - Hp( close ) > 50f, "the flipper did not send the crab flying with a PERFECT tip hit" );
		Check( PinballFx.HumanHitsDone >= 1 && hpBehind - Hp( behind ) > 20f, "the human pinball did not hit the crab behind" );
		Clear( a );
		await Wait( 0.3f );

		// ---- A loose ball slapped out; a ball cradled on a held flipper, then a skill shot as it rolls off ----
		var eye = player.Camera.GlobalPosition;
		var slow = Pinball.Fire( launcher, player, eye + (-player.Camera.GlobalBasis.Z) * 1.2f, Vector3.Up * 0.5f, 40f );
		flippers.Flip( false );
		await Wait( 0.05f );
		GD.Print( $"[autotest] pinballbot: balls flipped {PinballFx.BallsFlipped}, its speed {(IsInstanceValid( slow ) ? slow.Velocity.Length() : 0f):0.0} m/s" );
		Check( PinballFx.BallsFlipped == 1, "the flipper did not slap the ball" );
		await Wait( 0.4f );
		flippers.TestHoldLeft = true;
		flippers.Raise( true );
		await Wait( 0.35f );
		eye = player.Camera.GlobalPosition;
		var caught = Pinball.Fire( launcher, player, eye + (-player.Camera.GlobalBasis.Z) * 2.5f + Vector3.Up * 0.3f, player.Camera.GlobalBasis.Z * 3f, 40f );
		await Wait( 0.4f );
		if ( shots is not null ) await Shot( "pinball_cradle" );
		var cradled = IsInstanceValid( caught ) && caught.OnFlipper == 1;
		flippers.TestHoldLeft = false;
		flippers.Lower( true );
		await Wait( 0.12f );
		flippers.Raise( false );
		flippers.Lower( false );
		await Wait( 0.05f );
		GD.Print( $"[autotest] pinballbot: cradles {PinballFx.Cradles} (held: {cradled}), skill shots {PinballFx.SkillShots}, its speed {(IsInstanceValid( caught ) ? caught.Velocity.Length() : 0f):0.0} m/s" );
		Check( cradled && PinballFx.SkillShots == 1, "the held flipper did not cradle the ball for a skill shot" );
		foreach ( var b in BotBall.All.ToList() ) b.End();

		// ---- Ramp: the human pinball comes down in a crash ----
		skills.Set( SkillId.Ramp, 2 );
		await Wait( 0.5f );
		var ramped = Crab( a, a.Spot + a.Ahead * 2.6f, 600f );
		await Wait( 0.8f );
		await Face( a, ramped.GlobalPosition + Vector3.Up * 0.3f );
		hp = Hp( ramped );
		await Wait( 0.35f );
		flippers.Flip( true );
		await Wait( 2f );
		GD.Print( $"[autotest] pinballbot: ramps {PinballFx.Ramps}; the crab lost {hp - Hp( ramped ):0}" );
		Check( PinballFx.Ramps == 1 && hp - Hp( ramped ) > PinballFx.RampDamage( 2 ), "Ramp did not crash the human pinball down" );
		Clear( a );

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
		GD.Print( $"[autotest] pinballbot: rolls {PinballFx.Rolls}, third person {wentThird} (after {player.ThirdPerson}), bowled {PinballFx.Bowled - bowledBefore}, High Scores {PinballFx.HighScores}; rolled {travelled:0.0} m at up to {fastest:0.0} m/s; the view dropped {low:0.00} m; crabs {string.Join( ", ", hps.Select( h => h.ToString( "0" ) ) )} -> {string.Join( ", ", line.Select( c => Hp( c ).ToString( "0" ) ) )}, the weak one {(IsInstanceValid( weak ) && !weak.IsDead ? "lived" : "died")}" );
		Check( wentThird && !player.ThirdPerson, "the roll did not go to third person and back" );
		Check( PinballFx.Bowled - bowledBefore >= 3 && travelled > 5f && low > 0.5f, "the roll did not bowl the line of crabs over" );
		Check( !IsInstanceValid( weak ) || weak.IsDead, "the roll did not kill a weak crab" );
		Check( PinballFx.HighScores == 1, "High Score did not go off after bowling three" );
		Clear( a );
		foreach ( var b in BotBall.All.ToList() ) b.End();
		await Wait( 0.3f );
		BalanceLine( launcher );
		BalanceLine( flippers );
		SoundsPlayed( "pinballbot", "plunger_pull", "plunger_launch" );
		Done();
	}
}
