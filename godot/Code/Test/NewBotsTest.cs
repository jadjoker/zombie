using Godot;

/// <summary>
/// --hookbot and --coralbot: the two newer robots. Hook-Bot: the grab reel lifts, slams and throws a light crab (a heavy
/// one only takes the beam), Deep Quiver, Whiplash, the lure as the decoy (zaps, bursts, Abyssal Bloom's jaw), the
/// grapple zip and its boot, Leviathan Pull. Coral-Bot: spines grow coral that shatters, Bleach, Fast Growth, a turret
/// that shoots, a wall that blocks shots, Living Reef's veins, Healing Reef, the burrow (untouchable, eye at the sand,
/// the eruption) and Great Barrier. Both print what single hits do to early and late crabs, to keep an eye on balance.
/// With --shots (a window) a picture of each.
/// </summary>
public partial class AutoTest
{
	(Vector3 Spot, Vector3 Ahead, Vector3 Side) BotArena()
	{
		var (spot, yaw) = OpenLane( 18f );
		var ahead = new Vector3( -MathF.Sin( MathX.Rad( yaw ) ), 0f, -MathF.Cos( MathX.Rad( yaw ) ) );
		return (spot, ahead, ahead.Cross( Vector3.Up ).Normalized());
	}

	/// <summary> Turns the view onto a point (after a teleport, wait a frame first so the camera has caught up). </summary>
	void AimAt( Vector3 at )
	{
		var to = (at - player.Camera.GlobalPosition).Normalized();
		player.EyeAngles = new Angles( MathX.Deg( -MathF.Asin( to.Y ) ), MathX.Deg( MathF.Atan2( -to.X, -to.Z ) ), 0f );
	}

	/// <summary> A look at the robot from the front in third person, gun in hand (shots only). </summary>
	async Task BotPortrait( string name )
	{
		if ( shots is null ) return;
		player.ThirdPerson = true;
		await Wait( 0.4f );
		var hidden = GetTree().Root.FindChildren( "*", "", true, false ).OfType<CanvasLayer>().Where( c => c.Visible ).ToList();
		foreach ( var cl in hidden ) cl.Visible = false;
		var body = player.GlobalPosition + Vector3.Up * 1f;
		var face = new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward;
		var from = body + face * 2.2f + face.Cross( Vector3.Up ) * 0.9f + Vector3.Up * 0.3f;
		var at = new Transform3D( Basis.LookingAt( (body - from).Normalized(), Vector3.Up ), from );
		player.CameraOverride = _ => at;
		await Wait( 0.3f );
		await Shot( name );
		player.CameraOverride = null;
		foreach ( var cl in hidden ) cl.Visible = true;
		player.ThirdPerson = false;
		await Wait( 0.2f );
	}

	async Task BotSetup( RobotClass robot )
	{
		DevFlags.FreezeEnemies = true;
		if ( WaveDirector.Current is { } director ) director.SpawningPaused = true;
		foreach ( var laid in SeaMine.All.ToList() ) laid.QueueFree();
		RobotClass.Pick( robot, player );
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		await Wait( 0.6f );
	}

	async Task HookBotTest()
	{
		await BotSetup( RobotClass.HookBot );
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var skills = PlayerSkills.Of( player );
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var jet = player.GetNode<Jetpack>( "Jetpack" );
		var harpoon = inventory.Weapons.FirstOrDefault( w => w.HarpoonGun );
		var lure = inventory.Weapons.FirstOrDefault( w => w.Lure );
		Check( harpoon is not null && lure is not null, "Hook-Bot has no harpoon shotgun or lantern lure" );
		Check( RobotClass.All.Length == 10 && me.Health.MaxHealth == RobotClass.HookBot.BaseHealth, $"Hook-Bot's health is {me.Health.MaxHealth}, not {RobotClass.HookBot.BaseHealth}" );
		if ( harpoon is null || lure is null ) { GD.Print( "[autotest] done" ); GetTree().Quit(); return; }
		// The picker fits every robot on screen.
		var picker = ClassPicker.Find( GetTree() );
		picker?.SetOpen( true );
		await Wait( 0.3f );
		var cards = picker?.FindChildren( "Pick*", "Button", true, false ).OfType<Control>().ToList() ?? new();
		var screen = GetViewport().GetVisibleRect();
		GD.Print( $"[autotest] hookbot: the picker shows {cards.Count} robots, all on screen {cards.All( c => screen.Encloses( c.GetGlobalRect() ) )}" );
		Check( cards.Count == RobotClass.All.Length && cards.All( c => screen.Encloses( c.GetGlobalRect() ) ), $"the robot picker does not fit {RobotClass.All.Length} robots on screen" );
		if ( shots is not null ) await Shot( "class_picker" );
		picker?.SetOpen( false );
		await Wait( 0.2f );
		var (spot, ahead, side) = BotArena();
		void Stand() { player.GlobalPosition = spot + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; }
		var crabs = new List<JunkCrab>();
		JunkCrab Crab( Vector3 at, float hp ) { var c = JunkCrab.Spawn( GetTree().CurrentScene, Nav.Closest( player, at ), hp ); crabs.Add( c ); return c; }
		void ClearCrabs() { foreach ( var c in crabs ) if ( IsInstanceValid( c ) ) c.QueueFree(); crabs.Clear(); }

		// ---- The 4 Barrel Harpoon: 4 in, 48 spare; a harpoon reels a light crab in, one out at a time ----
		var gun = harpoon;
		inventory.Select( gun, force: true );
		await Wait( 0.5f );
		Check( gun.MagazineSize == 4 && gun.Ammo == 4 && gun.Reserve == 48 && gun.DisplayName == "4 Barrel Harpoon", $"the {gun.DisplayName} holds {gun.Ammo}/{gun.Reserve} ({gun.MagazineSize} a load), not 4/48" );
		player.GlobalPosition = spot + Vector3.Up * 0.1f;
		await BotPortrait( "hookbot_portrait" );
		Stand();
		if ( shots is not null ) await Shot( "harpoon_idle" );
		var crab = Crab( spot + ahead * 9f, 400f );
		await Wait( 0.8f );
		Stand();
		AimAt( crab.GlobalPosition + Vector3.Up * 0.35f );
		await Wait( 0.2f );
		AimAt( crab.GlobalPosition + Vector3.Up * 0.35f );
		await Wait( 0.1f );
		var before = crab.Health.Current;
		var startGap = (crab.GlobalPosition - player.GlobalPosition).Flat().Length();
		gun.TestHarpoon();
		for ( var i = 0; i < 40 && HookFx.Reels == 0; i++ ) await Wait( 0.03f );
		Check( HookFx.Harpoons == 1 && gun.Ammo == 3, $"right click fired {HookFx.Harpoons} harpoons, leaving {gun.Ammo}" );
		Check( HookFx.Reels == 1 && crab.Grabbed, "the harpoon did not hook the light crab" );
		// One out at a time: another click does nothing while the line is out.
		gun.TestHarpoon();
		await Wait( 0.12f );
		if ( shots is not null ) await Shot( "harpoon_reel" );
		Check( HookFx.Harpoons == 1, "a second harpoon went out while the first was on its line" );
		for ( var i = 0; i < 80 && HookFx.Reeled == 0; i++ ) await Wait( 0.05f );
		var endGap = IsInstanceValid( crab ) ? (crab.GlobalPosition - player.GlobalPosition).Flat().Length() : 0f;
		GD.Print( $"[autotest] hookbot: harpoons {HookFx.Harpoons}, hits {HookFx.HarpoonHits}, reels {HookFx.Reels}, reeled in {HookFx.Reeled}; the crab {startGap:0.0} m -> {endGap:0.0} m, {before:0} -> {(IsInstanceValid( crab ) ? crab.Health.Current : 0f):0} hp" );
		Check( HookFx.Reeled == 1 && endGap < 3.8f, $"the crab was not reeled in (it ended {endGap:0.0} m away)" );
		// Barbed Hooks: a reeled enemy takes 5% more cutlass damage a point (user's ask).
		if ( PlayerSkills.Of( player ) is { } hookSkills && IsInstanceValid( crab ) && !crab.IsDead )
		{
			hookSkills.Set( SkillId.Crusher, 5 );
			var tender = HookFx.SwordScale( player, crab );
			hookSkills.Set( SkillId.Crusher, 0 );
			GD.Print( $"[autotest] hookbot: a reeled crab takes x{tender:0.00} cutlass damage with Barbed Hooks 5" );
			Check( MathF.Abs( tender - 1.25f ) < 0.01f, $"a reeled crab took x{tender:0.00} cutlass damage with Barbed Hooks 5, not x1.25" );
		}
		Check( !IsInstanceValid( crab ) || crab.IsDead || before - crab.Health.Current >= gun.Damage * 0.9f, "the harpoon did not hurt the crab it hooked" );
		for ( var i = 0; i < 40 && gun.ActiveHarpoon is not null; i++ ) await Wait( 0.05f );
		await Wait( 0.6f );
		Check( gun.ActiveHarpoon is null && HookFx.Returns >= 1, "the harpoon never came back to the gun" );
		Check( !IsInstanceValid( crab ) || crab.IsDead || (!crab.Grabbed && MathF.Abs( crab.GlobalPosition.Y - spot.Y ) < 1.2f), "the reeled crab was not set down on the floor" );
		ClearCrabs();

		// A heavy one isn't reeled: the line pulls the robot to it instead (playtest 12/2, as with bosses).
		var heavy = Crab( spot + ahead * 8f, 3000f );
		await Wait( 0.8f );
		Stand();
		AimAt( heavy.GlobalPosition + Vector3.Up * 0.35f );
		await Wait( 0.2f );
		AimAt( heavy.GlobalPosition + Vector3.Up * 0.35f );
		await Wait( 0.1f );
		var heavyAt = heavy.GlobalPosition;
		var pulls = HookFx.BossPulls;
		var gapBefore = (heavyAt - player.GlobalPosition).Flat().Length();
		gun.TestHarpoon();
		await Wait( 1.4f );
		var gapAfter = (heavy.GlobalPosition - player.GlobalPosition).Flat().Length();
		GD.Print( $"[autotest] hookbot: lodged {HookFx.Lodged}, pulls {HookFx.BossPulls - pulls}; the robot {gapBefore:0.0} m -> {gapAfter:0.0} m from the heavy crab, which moved {(heavy.GlobalPosition - heavyAt).Flat().Length():0.00} m, health {heavy.Health.Current:0}; ammo {gun.Ammo}/{gun.Reserve}, reloading {gun.IsReloading}" );
		Check( HookFx.Lodged == 1 && !heavy.Grabbed && (heavy.GlobalPosition - heavyAt).Flat().Length() < 0.5f, "a heavy crab was reeled" );
		Check( HookFx.BossPulls > pulls && gapAfter < gapBefore - 2f, "the harpoon did not pull the robot to a heavy crab" );
		Check( heavy.Health.Current < 3000f - 40f, "the harpoon did not hurt the heavy crab" );
		ClearCrabs();

		// Every barrel spent: it breaks open and reloads by itself. Two are left; fire them at open water.
		player.GlobalPosition = spot + Vector3.Up * 0.1f;
		for ( var shot = 0; shot < 2; shot++ )
		{
			for ( var i = 0; i < 60 && gun.ActiveHarpoon is not null; i++ ) await Wait( 0.05f );
			Stand();
			AimAt( player.GlobalPosition - ahead * 20f + Vector3.Up * 3f );
			await Wait( 0.45f );
			gun.TestHarpoon();
			await Wait( 0.1f );
		}
		for ( var i = 0; i < 40 && !gun.IsReloading; i++ ) await Wait( 0.05f );
		Check( gun.IsReloading && HookFx.Reloads >= 1, "the empty harpoon shotgun did not start reloading" );
		var vmBarrels = gun.ViewModel?.FindChild( "Barrels", true, false ) as Node3D;
		var opened = 0f;
		for ( var i = 0; i < 80 && gun.IsReloading; i++ )
		{
			await Wait( 0.025f );
			opened = MathF.Max( opened, MathF.Abs( vmBarrels?.RotationDegrees.Y ?? 0f ) );
			if ( shots is not null && i % 3 == 0 && i <= 30 ) { Engine.TimeScale = 0.001; for ( var f = 0; f < 3; f++ ) await ToSignal( RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw ); await Shot( $"harpoon_reload_{i:00}" ); Engine.TimeScale = 1.0; }
		}
		await Wait( 0.1f );
		GD.Print( $"[autotest] hookbot: reloaded {gun.Ammo}/{gun.Reserve}, the barrels opened {opened:0} degrees, shut now {MathF.Abs( vmBarrels?.RotationDegrees.Y ?? 0f ):0}" );
		Check( gun.Ammo == 4 && gun.Reserve == 44, $"the reload left {gun.Ammo}/{gun.Reserve}, not 4/44" );   // 48 spare, 4 loaded
		Check( opened > 30f && MathF.Abs( vmBarrels?.RotationDegrees.Y ?? 99f ) < 1f, "the barrels did not break open and shut again" );

		// ---- The cutlass: a click is a swipe; clicks in a row swipe, swipe back, jab ----
		var dummy = Crab( spot + ahead * 2.4f, 3000f );
		await Wait( 0.8f );
		Stand();
		AimAt( dummy.GlobalPosition + Vector3.Up * 0.35f );
		await Wait( 0.2f );
		AimAt( dummy.GlobalPosition + Vector3.Up * 0.35f );
		var swings = HookFx.Swings;
		var dummyBefore = dummy.Health.Current;
		// With pictures, the swings run in slow motion (the test window draws only a few frames a second).
		if ( shots is not null ) Engine.TimeScale = 0.08;
		// Left click held down: swipe, swipe back, jab (playtest 11/30).
		gun.TestHold( true );
		for ( var k = 0; k < 3; k++ )
		{
			var mid = k == 2 ? HookFx.JabHit : HookFx.SwipeHit;
			for ( var i = 0; i < 400 && !(gun.SwingStep == k && gun.SwingClock >= mid); i++ ) await Wait( 0.001f );
			if ( shots is not null )
			{
				Engine.TimeScale = 0.001;
				for ( var f = 0; f < 2; f++ ) await ToSignal( RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw );
				await Shot( $"cutlass_{(k == 2 ? "jab" : k == 0 ? "swipe" : "swipe_back")}" );
				Engine.TimeScale = 0.08;
			}
		}
		Engine.TimeScale = 1.0;
		// Still held after the jab: it goes round again.
		for ( var i = 0; i < 400 && gun.SwingStep == 2; i++ ) await Wait( 0.001f );
		var again = gun.SwingStep == 0;
		gun.TestHold( false );
		for ( var i = 0; i < 100 && gun.Swinging; i++ ) await Wait( 0.02f );
		await Wait( 0.1f );
		Check( again, "holding left click did not start the combo again after the jab" );
		var comboLoss = dummyBefore - dummy.Health.Current;
		var expect = (3f * HookFx.SwipeDamage + HookFx.JabDamage) * gun.ShotScale;
		GD.Print( $"[autotest] hookbot: swings {HookFx.Swings - swings}, jabs {HookFx.Jabs}, sword hits {HookFx.SwordHits}; the crab lost {comboLoss:0} (the combo is {expect:0})" );
		Check( HookFx.Swings - swings == 4 && HookFx.Jabs == 1, "holding left click was not a swipe, a swipe back and a jab, then round again" );
		Check( HookFx.SwordHits >= 3 && comboLoss >= expect * 0.5f, $"the combo did {comboLoss:0}, not {expect:0}" );
		// Quick clicks only swipe left and right, never the jab.
		await Wait( 0.8f );
		var jabs = HookFx.Jabs;
		var steps = new List<int>();
		for ( var k = 0; k < 4; k++ )
		{
			gun.TestSwing();
			await Wait( 0.05f );
			steps.Add( gun.SwingStep );
			for ( var i = 0; i < 100 && gun.Swinging; i++ ) await Wait( 0.01f );
		}
		GD.Print( $"[autotest] hookbot: four quick clicks swung {string.Join( ", ", steps )}" );
		Check( HookFx.Jabs == jabs && steps.SequenceEqual( new[] { 0, 1, 0, 1 } ), $"quick clicks swung {string.Join( ", ", steps )}, not swipe, back, swipe, back" );
		// Clicks far apart are each a plain swipe.
		await Wait( 0.8f );
		gun.TestSwing();
		await Wait( 0.9f );
		gun.TestSwing();
		await Wait( 0.9f );
		Check( gun.SwingStep == -1 && HookFx.Jabs == 1, "slow clicks went on into the jab" );
		// Third person: the strike goes from the robot along the crosshair (it was traced from the camera, 6.5 m back,
		// and fell short of the robot itself), and the cutlass is drawn out along the aim.
		// A fresh crab at 2.4 m: the combo's hits can knock the old one back out of reach.
		ClearCrabs();
		dummy = Crab( spot + ahead * 2.4f, 3000f );
		await Wait( 0.8f );
		Stand();
		player.ThirdPerson = true;
		await Wait( 0.5f );
		AimAt( dummy.GlobalPosition + Vector3.Up * 0.35f );
		await Wait( 0.2f );
		var before3p = dummy.Health.Current;
		gun.TestSwing();
		for ( var i = 0; i < 400 && !(gun.SwingStep == 0 && gun.SwingClock >= HookFx.SwipeHit + 0.02f); i++ ) await Wait( 0.001f );
		var cutlass = GetTree().Root.FindChildren( "World Cutlass", "Node3D", true, false ).OfType<Node3D>().FirstOrDefault( c => c.IsVisibleInTree() );
		var eye3p = player.EyeTransform.Origin;
		var aimLine = player.EyeAngles.Forward;
		var off = cutlass is null ? 99f : (cutlass.GlobalPosition - eye3p - aimLine * aimLine.Dot( cutlass.GlobalPosition - eye3p )).Length();
		for ( var i = 0; i < 100 && gun.Swinging; i++ ) await Wait( 0.02f );
		GD.Print( $"[autotest] hookbot: third person swipe took {before3p - dummy.Health.Current:0}, cutlass {off:0.00} m off the aim line" );
		Check( dummy.Health.Current < before3p - 1f, "a third person swipe at a crab 2.4 m ahead missed it" );
		Check( off < 0.8f, $"the third person cutlass is {off:0.00} m off the aim line mid swipe" );
		player.ThirdPerson = false;
		await Wait( 0.5f );
		if ( shots is not null )
		{
			// The cutlass in third person, mid swipe, and the gun broken open.
			player.ThirdPerson = true;
			await Wait( 0.9f );
			var side3p = new Angles( 0f, player.EyeAngles.Yaw, 0f ).Forward;
			var body3p = player.GlobalPosition + Vector3.Up * 1f;
			var cam3p = body3p + side3p * 2f - side3p.Cross( Vector3.Up ) * 1.4f + Vector3.Up * 0.4f;
			player.CameraOverride = _ => new Transform3D( Basis.LookingAt( (body3p - cam3p).Normalized(), Vector3.Up ), cam3p );
			Engine.TimeScale = 0.08;
			gun.TestSwing();
			for ( var i = 0; i < 400 && !(gun.SwingStep == 0 && gun.SwingClock >= HookFx.SwipeHit); i++ ) await Wait( 0.001f );
			Engine.TimeScale = 0.001;
			for ( var f = 0; f < 2; f++ ) await ToSignal( RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw );
			await Shot( "cutlass_3p" );
			foreach ( var cut in GetTree().Root.FindChildren( "World Cutlass", "Node3D", true, false ).OfType<Node3D>() ) GD.Print( $"[autotest] hookbot: third person cutlass shown {cut.IsVisibleInTree()} {cut.Visible}, {cut.GlobalPosition.DistanceTo( player.GlobalPosition + Vector3.Up ):0.00} m from the chest" );
			Engine.TimeScale = 1.0;
			player.CameraOverride = null;
			player.ThirdPerson = false;
			await Wait( 0.6f );
		}
		ClearCrabs();

		// ---- Skills: Quick Break, Whiplash (issue #51: all four seek, whip together, a gory blast, fling back out) ----
		skills.Set( SkillId.DeepQuiver, 3 );
		skills.Set( SkillId.Whiplash, 3 );
		// The rest of the tree feeds the whip: Strong Arm (faster), Barbed Hooks (tender), Bowling (further).
		skills.Set( SkillId.StrongArm, 2 );
		skills.Set( SkillId.Crusher, 2 );
		skills.Set( SkillId.Bowling, 2 );
		await Wait( 0.3f );
		Check( MathF.Abs( gun.CurrentReloadTime - gun.ReloadTime * 0.7f ) < 0.01f, $"Quick Break 3 left the reload at {gun.CurrentReloadTime:0.00} s" );
		async Task Full()
		{
			for ( var i = 0; i < 40 && gun.ActiveHarpoon is not null; i++ ) await Wait( 0.05f );
			if ( gun.Ammo < gun.MagazineSize && !gun.IsReloading ) gun.TestReload();
			for ( var i = 0; i < 80 && (gun.IsReloading || gun.Ammo < gun.MagazineSize); i++ ) await Wait( 0.05f );
		}
		await Full();
		// One behind the other down the clear lane (OpenLane only clears a strip 1 m wide; 2 m to the side a rock hid one).
		var left = Crab( spot + ahead * 7f - side * 0.3f, 600f );
		var right = Crab( spot + ahead * 11.8f + side * 0.3f, 600f );   // 4.8 m apart: they meet body to body about 2.5 m apart
		await Wait( 0.8f );
		Stand();
		AimAt( (left.GlobalPosition + right.GlobalPosition) * 0.5f + Vector3.Up * 0.35f );
		await Wait( 0.2f );
		AimAt( (left.GlobalPosition + right.GlobalPosition) * 0.5f + Vector3.Up * 0.35f );
		await Wait( 0.1f );
		var leftBefore = left.Health.Current;
		var rightBefore = right.Health.Current;
		var whipGap0 = left.GlobalPosition.DistanceTo( right.GlobalPosition );
		Check( gun.Ammo == 4, $"the gun had {gun.Ammo} in before Whiplash, not 4" );
		gun.TestHarpoon();
		var closest = whipGap0;
		for ( var i = 0; i < 80 && HookFx.WhipSlams == 0; i++ )
		{
			await Wait( 0.02f );
			if ( IsInstanceValid( left ) && IsInstanceValid( right ) ) closest = MathF.Min( closest, left.GlobalPosition.DistanceTo( right.GlobalPosition ) );
		}
		Check( !IsInstanceValid( left ) || left.IsDead || HookFx.Tender( left ), "Whiplash's hooks did not tenderise the crab (Barbed Hooks)" );
		await Wait( 0.5f );
		var whipGap1 = IsInstanceValid( left ) && IsInstanceValid( right ) ? left.GlobalPosition.DistanceTo( right.GlobalPosition ) : -1f;
		GD.Print( $"[autotest] hookbot: whiplash {HookFx.Whips} fired, {HookFx.WhipTargets} hooked, {HookFx.WhipHooks} hooks in, {HookFx.WhipSlams} slams, gore on {HookFx.WhipGore}; gap {whipGap0:0.0} m, closest {closest:0.0} m, after {whipGap1:0.0} m; ammo {gun.Ammo}; lost {leftBefore - left.Health.Current:0} and {rightBefore - right.Health.Current:0}; passed over:{HookFx.WhipSkipped}" );
		Check( HookFx.Whips == 1 && HookFx.WhipTargets == 2 && HookFx.WhipHooks == 4, "Whiplash did not send all four harpoons into the two crabs" );
		Check( gun.Ammo == 0, $"Whiplash left {gun.Ammo} in the barrels (it spends all four)" );
		Check( HookFx.WhipSlams == 1 && HookFx.WhipGore == 2, "the two whipped crabs did not slam together in a gory blast" );
		Check( closest < whipGap0 - 1.5f, $"the whip did not drag the crabs together (closest {closest:0.0} m from {whipGap0:0.0} m)" );
		Check( whipGap1 > closest + 1f, $"the crabs did not ricochet back apart ({closest:0.0} m, then {whipGap1:0.0} m)" );
		Check( left.Health.Current < leftBefore - 150f && right.Health.Current < rightBefore - 150f, "the whip slam did not hurt both crabs" );
		ClearCrabs();
		for ( var i = 0; i < 60 && gun.ActiveWhip is not null; i++ ) await Wait( 0.05f );
		Check( gun.ActiveWhip is null, "the whip's hooks never came home" );

		// One alone is slammed into the floor.
		await Full();
		var lone = Crab( spot + ahead * 8f, 600f );
		await Wait( 0.8f );
		Stand();
		AimAt( lone.GlobalPosition + Vector3.Up * 0.35f );
		await Wait( 0.2f );
		AimAt( lone.GlobalPosition + Vector3.Up * 0.35f );
		await Wait( 0.1f );
		var loneBefore = lone.Health.Current;
		gun.TestHarpoon();
		for ( var i = 0; i < 80 && HookFx.WhipSlams < 2; i++ ) await Wait( 0.02f );
		GD.Print( $"[autotest] hookbot: whiplash alone: {HookFx.WhipTargets} hooked, slams {HookFx.WhipSlams}, lost {loneBefore - lone.Health.Current:0}" );
		Check( HookFx.WhipTargets == 1 && HookFx.WhipSlams == 2 && lone.Health.Current < loneBefore - 150f, "Whiplash on one crab did not slam it into the floor" );
		ClearCrabs();
		for ( var i = 0; i < 60 && gun.ActiveWhip is not null; i++ ) await Wait( 0.05f );

		// The swing out (user's ask): a hooked one swings at another enemy within 3 m of it and swats it first.
		await Full();
		var swung = Crab( spot + ahead * 3.5f, 600f );
		// Beside it, 42 degrees off the aim: its legs stay out of the 32 degree cone (at 35 they reached in and it was hooked).
		var bystander = Crab( spot + ahead * 3.5f + side * 3.2f, 600f );
		await Wait( 0.8f );
		Stand();
		AimAt( swung.GlobalPosition + Vector3.Up * 0.35f );
		await Wait( 0.2f );
		AimAt( swung.GlobalPosition + Vector3.Up * 0.35f );
		await Wait( 0.1f );
		var swats0 = HookFx.WhipSwats;
		var standerBefore = bystander.Health.Current;
		var standerGap = swung.GlobalPosition.DistanceTo( bystander.GlobalPosition );
		gun.TestHarpoon();
		for ( var i = 0; i < 80 && HookFx.WhipSwats == swats0; i++ ) await Wait( 0.02f );
		var standerLost = IsInstanceValid( bystander ) ? standerBefore - bystander.Health.Current : -1f;
		GD.Print( $"[autotest] hookbot: whiplash swing out: {HookFx.WhipTargets} hooked, swats {HookFx.WhipSwats - swats0}, bystander {standerGap:0.0} m off lost {standerLost:0}" );
		Check( HookFx.WhipTargets == 1 && HookFx.WhipSwats - swats0 == 1 && standerLost > 0f, "the whipped crab did not swing out and swat the crab beside it" );
		for ( var i = 0; i < 80 && HookFx.WhipSlams < 3; i++ ) await Wait( 0.02f );
		skills.Set( SkillId.Whiplash, 0 );
		skills.Set( SkillId.StrongArm, 0 );
		skills.Set( SkillId.Crusher, 0 );
		skills.Set( SkillId.Bowling, 0 );
		ClearCrabs();
		for ( var i = 0; i < 60 && gun.ActiveWhip is not null; i++ ) await Wait( 0.05f );

		// ---- The lure: the decoy, its zaps, the burst, Abyssal Bloom ----
		inventory.Select( lure, force: true );
		await Wait( 0.5f );
		Stand();
		AimAt( spot + ahead * 7f + Vector3.Up * 1.5f );
		await Wait( 0.15f );   // the camera turns to the aim on the next frame
		lure.TestFire();
		for ( var i = 0; i < 60 && lure.ActiveLure is not { Planted: true }; i++ ) await Wait( 0.05f );
		var planted = lure.ActiveLure;
		// A crab beside wherever it landed, for its zaps.
		var bait = Crab( (planted?.GlobalPosition ?? spot + ahead * 7f) + side * 1.2f, 2000f );
		await Wait( 1.2f );
		var decoyed = planted is not null && me.WorldPosition.DistanceTo( planted.GlobalPosition ) < 0.01f;
		GD.Print( $"[autotest] hookbot: lure planted {planted is not null} {(planted is null ? 0f : planted.GlobalPosition.DistanceTo( spot )):0.0} m out, enemies aim at it {decoyed}, zaps {HookFx.Zaps}, bait crab {bait.Health.Current:0}" );
		Check( decoyed, "enemies do not go for the planted lure" );
		Check( HookFx.Zaps >= 1, "the lure zapped nothing near it" );
		if ( shots is not null ) await Shot( "hook_lure" );
		var baitBefore = bait.Health.Current;
		lure.TestBurstLure();
		await Wait( 0.2f );
		Check( HookFx.Bursts == 1 && me.WorldPosition.DistanceTo( player.GlobalPosition ) < 0.01f, "the lure did not burst, or enemies still go for it" );
		Check( bait.Health.Current < baitBefore, "the lure's burst did not hurt the crab beside it" );
		skills.Set( SkillId.AbyssalBloom, 3 );
		lure.InfiniteAmmo = true;
		await Wait( 0.5f );
		AimAt( bait.GlobalPosition + Vector3.Up * 1.2f );
		await Wait( 0.1f );
		lure.TestFire();
		for ( var i = 0; i < 60 && lure.ActiveLure is not { Planted: true }; i++ ) await Wait( 0.05f );
		baitBefore = bait.Health.Current;
		lure.TestBurstLure();
		await Wait( 0.5f );
		if ( shots is not null ) await Shot( "hook_bloom" );
		await Wait( 0.6f );
		GD.Print( $"[autotest] hookbot: Abyssal Bloom jaws {HookFx.Blooms}, the crab {baitBefore:0} -> {bait.Health.Current:0}" );
		Check( HookFx.Blooms == 1 && baitBefore - bait.Health.Current > HookFx.BloomDamage( 3 ) * 0.9f, "Abyssal Bloom's jaw did not bite the crab" );
		ClearCrabs();

		// ---- The grapple: zip to a crab and boot it; Leviathan Pull ----
		skills.Set( SkillId.LeviathanPull, 2 );
		var mark = Crab( spot + ahead * 12f, 950f );
		var friend = Crab( spot + ahead * 12f + side * 2.5f, 950f );
		await Wait( 0.8f );
		Stand();
		await Wait( 0.1f );
		AimAt( mark.GlobalPosition + Vector3.Up * 0.4f );
		var from = player.GlobalPosition;
		var markHp = mark.Health.Current;
		var friendAt = friend.GlobalPosition;
		await Wait( 0.1f );
		// Counted from here: the heavy crab's harpoon zip above ends in a boot of its own.
		var kicks0 = HookFx.Kicks;
		var slams0 = HookFx.Slams;
		jet.TestGrapple();
		await Wait( 1.2f );
		var moved = (player.GlobalPosition - from).Flat().Length();
		GD.Print( $"[autotest] hookbot: zips {HookFx.Zips}, kicks {HookFx.Kicks - kicks0}, slams {HookFx.Slams - slams0}; the player moved {moved:0.0} m; the crab {markHp:0} -> {mark.Health.Current:0}; the one beside it was pulled {(friend.GlobalPosition - friendAt).Flat().Length():0.0} m" );
		Check( HookFx.Zips == 1 && moved > 7f, "the grapple did not zip the player to the crab" );
		Check( HookFx.Kicks - kicks0 == 1 && HookFx.Slams - slams0 == 1 && (mark.IsDead || mark.Health.Current < markHp - HookFx.LeviathanDamage( 2 )), "the zip did not end in a boot and Leviathan Pull's slam" );
		Check( (friend.GlobalPosition - friendAt).Flat().Length() > 0.5f, "Leviathan Pull did not drag the crab beside it" );
		ClearCrabs();
		// ---- A harpoon in a boss pulls you to it (playtest 11/30) ----
		inventory.Select( gun, force: true );
		await Wait( 0.5f );
		for ( var i = 0; i < 80 && (gun.IsReloading || gun.Ammo == 0); i++ ) { if ( gun.Ammo == 0 && !gun.IsReloading ) gun.TestReload(); await Wait( 0.05f ); }
		DevFlags.FreezeEnemies = true;
		var king = KingRaymond.Spawn( GetTree().CurrentScene, Nav.Closest( player, spot + ahead * 15f ) + Vector3.Up * 1.5f, 14000f );
		await Wait( 1f );
		Stand();
		var kingPart = SkillFx.NearestPart( king, player.GlobalPosition );
		AimAt( kingPart );
		await Wait( 0.2f );
		AimAt( kingPart );
		await Wait( 0.1f );
		var pullFrom = (king.GlobalPosition - player.GlobalPosition).Flat().Length();
		var bossPulls0 = HookFx.BossPulls;
		gun.TestHarpoon();
		await Wait( 1.2f );
		var pullTo = (king.GlobalPosition - player.GlobalPosition).Flat().Length();
		GD.Print( $"[autotest] hookbot: boss pulls {HookFx.BossPulls - bossPulls0}; King Raymond {pullFrom:0.0} m -> {pullTo:0.0} m" );
		Check( HookFx.BossPulls - bossPulls0 == 1 && pullTo < pullFrom - 5f, $"a harpoon in a boss did not pull the robot to it ({pullFrom:0.0} m -> {pullTo:0.0} m)" );
		king.QueueFree();
		DevFlags.FreezeEnemies = false;
		for ( var i = 0; i < 40 && gun.ActiveHarpoon is not null; i++ ) await Wait( 0.05f );

		SoundsPlayed( "hookbot", "harpoon_shotgun", "harpoon_reel", "harpoon_unhook", "lure_throw", "lure_land", "grapple_fire", "whip_swing", "whip_crack", "whip_boom" );
		BalanceLine( harpoon );
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}

	async Task CoralBotTest()
	{
		await BotSetup( RobotClass.CoralBot );
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var skills = PlayerSkills.Of( player );
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var jet = player.GetNode<Jetpack>( "Jetpack" );
		var gun = inventory.Weapons.FirstOrDefault( w => w.Spines );
		var seeds = inventory.Weapons.FirstOrDefault( w => w.Seeds );
		Check( gun is not null && seeds is not null, "Coral-Bot has no spine gun or reef seeds" );
		if ( gun is null || seeds is null ) { GD.Print( "[autotest] done" ); GetTree().Quit(); return; }
		var (spot, ahead, side) = BotArena();
		void Stand() { player.GlobalPosition = spot + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; }
		var crabs = new List<JunkCrab>();
		JunkCrab Crab( Vector3 at, float hp ) { var c = JunkCrab.Spawn( GetTree().CurrentScene, Nav.Closest( player, at ), hp ); crabs.Add( c ); return c; }
		void ClearCrabs() { foreach ( var c in crabs ) if ( IsInstanceValid( c ) ) c.QueueFree(); crabs.Clear(); }

		// ---- Spines grow coral; at 12 it shatters ----
		inventory.Select( gun, force: true );
		gun.InfiniteAmmo = true;
		await Wait( 0.5f );
		player.GlobalPosition = spot + Vector3.Up * 0.1f;
		await BotPortrait( "coralbot_portrait" );
		var crab = Crab( spot + ahead * 6f, 3000f );
		await Wait( 0.8f );
		Stand();
		await Wait( 0.1f );
		var hp = crab.Health.Current;
		gun.ForceAim = true;
		var fired = 0;
		var most = 0;
		for ( ; fired < 30 && CoralFx.Shatters == 0; fired++ )
		{
			AimAt( crab.GlobalPosition + Vector3.Up * 0.35f );
			gun.TestFire();
			await Wait( 0.05f );
			most = Math.Max( most, CoralGrowth.Of( crab )?.Stacks ?? 0 );
			if ( most == 9 && shots is not null ) await Shot( "coral_encrusted" );
		}
		await Wait( 0.1f );
		GD.Print( $"[autotest] coralbot: coral grew to {most}, shattered {CoralFx.Shatters} after {fired} spines ({CoralFx.Stacks} landed); the crab lost {hp - crab.Health.Current:0}" );
		Check( most >= CoralFx.ShatterAt( 0 ) - 1 && CoralFx.Shatters == 1 && CoralFx.Stacks == CoralFx.ShatterAt( 0 ), "spines did not grow coral that shatters at 12" );
		Check( hp - crab.Health.Current > 12 * 18f, "the shatter did not add its damage" );
		ClearCrabs();

		// Fast Growth, Bleach: a crab at a quarter health turns to stone.
		skills.Set( SkillId.FastGrowth, 5 );
		skills.Set( SkillId.Bleach, 3 );
		crab = Crab( spot + ahead * 6f, 1000f );
		await Wait( 0.8f );
		Stand();
		crab.Health.ResetTo( 1000f );
		crab.Health.Current = 400f;
		for ( var i = 0; i < 20 && IsInstanceValid( crab ) && !crab.IsDead; i++ ) { AimAt( crab.GlobalPosition + Vector3.Up * 0.35f ); gun.TestFire(); await Wait( 0.05f ); }
		gun.ForceAim = false;
		GD.Print( $"[autotest] coralbot: Fast Growth 5 shatters at {CoralFx.ShatterAt( 5 )}; bleached {CoralFx.Bleached}, the crab dead {!IsInstanceValid( crab ) || crab.IsDead}" );
		Check( CoralFx.Bleached == 1 && (!IsInstanceValid( crab ) || crab.IsDead), "Bleach did not turn a weak crab to stone" );
		ClearCrabs();

		// ---- Reef Seeds: a turret shoots, a wall blocks shots ----
		inventory.Select( seeds, force: true );
		seeds.InfiniteAmmo = true;
		await Wait( 0.5f );
		Stand();
		var target = Crab( spot + ahead * 9f, 2000f );
		await Wait( 0.8f );
		Stand();
		await Wait( 0.1f );
		AimAt( spot + ahead * 4f + side * 2f );
		seeds.TestFire();
		await Wait( 2.2f );
		GD.Print( $"[autotest] coralbot: turrets {CoralFx.Turrets}, shots {CoralFx.TurretShots}; the crab {target.Health.Current:0}" );
		Check( CoralFx.Turrets == 1 && CoralFx.TurretShots >= 3 && target.Health.Current < 2000f, "the polyp turret did not shoot the crab" );
		AimAt( spot + ahead * 4f - side * 2f );
		seeds.TestPlantWall();
		await Wait( 0.6f );
		var wall = ReefPiece.All.OfType<CoralWall>().FirstOrDefault();
		var through = wall is not null && Trace.Ray( player, wall.GlobalPosition + Vector3.Up * 1f - wall.GlobalBasis.Z * 2f, wall.GlobalPosition + Vector3.Up * 1f + wall.GlobalBasis.Z * 2f, Layers.World ).Hit;
		GD.Print( $"[autotest] coralbot: walls {CoralFx.Walls}, a shot through it is stopped {through}" );
		Check( CoralFx.Walls == 1 && through, "the coral wall did not grow, or shots go through it" );
		// It holds enemies back too (they don't move by physics): a crab behind it walks at the player and stays behind it.
		if ( wall is not null )
		{
			var n = wall.GlobalBasis.Z;
			var playerSide = MathF.Sign( (player.GlobalPosition - wall.GlobalPosition).Dot( n ) );
			if ( playerSide == 0 ) playerSide = 1;
			var froze = DevFlags.FreezeEnemies;
			DevFlags.FreezeEnemies = false;
			var walker = WaveDirector.Current.SpawnAt( WaveDirector.EnemyKind.Crab, Nav.Closest( player, wall.GlobalPosition - n * playerSide * 2.2f ) + Vector3.Up * 0.3f, player.GlobalPosition ) as Creature;
			var blocked = CoralWall.Blocked;
			// Going round an end is fine; crossing the wall's line inside its width is walking through it.
			var stayed = true;
			var before = walker is not null ? (walker.GlobalPosition - wall.GlobalPosition).Dot( n ) * playerSide : -1f;
			for ( var t = 0f; t < 4f && walker is not null && IsInstanceValid( walker ) && !walker.IsDead; t += 0.05f )
			{
				await Wait( 0.05f );
				var rel = walker.GlobalPosition - wall.GlobalPosition;
				var across = rel.Dot( n ) * playerSide;
				if ( before < 0f && across >= 0f && MathF.Abs( rel.Dot( wall.GlobalBasis.X ) ) < CoralFx.WallWidth * 0.5f - 0.3f ) stayed = false;
				before = across;
			}
			GD.Print( $"[autotest] coralbot: a crab walking at the wall was held back {CoralWall.Blocked - blocked} times; it stayed behind it {stayed}" );
			Check( stayed && CoralWall.Blocked > blocked, "enemies walk straight through the coral wall" );
			if ( walker is not null && IsInstanceValid( walker ) ) walker.QueueFree();
			DevFlags.FreezeEnemies = froze;
		}
		if ( shots is not null ) { AimAt( spot + ahead * 6f ); await Wait( 0.1f ); await Shot( "coral_reef" ); }

		// Living Reef: a crab between the turret and the wall is hurt by the vein; Healing Reef heals near it.
		skills.Set( SkillId.LivingReef, 3 );
		skills.Set( SkillId.HealingReef, 5 );
		var pieces = ReefPiece.All.Take( 2 ).ToList();
		var middle = pieces.Count == 2 ? (pieces[0].GlobalPosition + pieces[1].GlobalPosition) * 0.5f : spot + ahead * 4f;
		var between = Crab( middle, 2000f );
		await Wait( 1.2f );
		player.GlobalPosition = Nav.Closest( player, spot + ahead * 4f + side * 2.6f ) + Vector3.Up * 0.1f;
		await Wait( 0.1f );
		me.Health.OnDamage( new DamageInfo { Damage = me.Health.Current * 0.5f, Attacker = this, Position = player.GlobalPosition + Vector3.Up } );   // real damage: the usual regen waits
		var low = me.Health.Current;
		await Wait( 1.1f );
		GD.Print( $"[autotest] coralbot: veins {ReefLinks.Pairs}, pieces {string.Join( ", ", ReefPiece.All.Select( p => $"{p.Name} {(p.Heart - between.GlobalPosition).Flat().Length():0.0} m" ) )}; vein hits {CoralFx.VeinHits}; health {low:0} -> {me.Health.Current:0} by the reef" );
		Check( CoralFx.VeinHits >= 1, "Living Reef's vein did not hurt the crab crossing it" );
		Check( me.Health.Current > low + 4f && me.Health.Current < low + 15f, $"Healing Reef healed {me.Health.Current - low:0} in 1.1 s, not about {CoralFx.HealingPer * 5f * 1.1f:0}" );
		ReefPiece.ClearAll();
		ClearCrabs();

		// ---- The burrow: untouchable, eye at the sand, the eruption; Great Barrier ----
		skills.Set( SkillId.GreatBarrier, 1 );
		Stand();
		var foe = Crab( spot + ahead * 2f, 2000f );
		await Wait( 0.8f );
		Stand();
		await Wait( 0.3f );
		me.Health.ResetTo( me.Health.MaxHealth );
		jet.TestBurrow();
		await Wait( 0.35f );
		me.Health.OnDamage( new DamageInfo { Damage = 30f, Attacker = this, Position = player.GlobalPosition + Vector3.Up } );
		var untouched = me.Health.Current == me.Health.MaxHealth;
		GD.Print( $"[autotest] coralbot: burrowed {jet.Burrowed}, eye drop {player.EyeDrop:0.00} m, untouched {untouched}" );
		Check( jet.Burrowed && player.EyeDrop > 0.6f && untouched, "the burrow did not dig in (eye at the sand, untouchable)" );
		var foeHp = foe.Health.Current;
		var walls = CoralFx.Walls;
		await Wait( CoralFx.BurrowTime + 0.3f );
		if ( shots is not null ) await Shot( "coral_barrier" );
		GD.Print( $"[autotest] coralbot: eruptions {CoralFx.Eruptions}, barriers {CoralFx.Barriers} ({CoralFx.Walls - walls} walls); the crab {foeHp:0} -> {foe.Health.Current:0}" );
		Check( CoralFx.Eruptions == 1 && !jet.Burrowed, "the burrow did not end in an eruption" );
		Check( foe.Health.Current < foeHp - CoralFx.EruptDamage * 0.5f, "the eruption did not hurt the crab beside it" );
		Check( CoralFx.Barriers == 1 && CoralFx.Walls - walls == 8, "Great Barrier did not raise its ring of walls" );
		ReefPiece.ClearAll();
		ClearCrabs();
		SoundsPlayed( "coralbot", "spine_shot", "seed_lob", "coral_grow", "coral_shatter" );
		BalanceLine( gun );
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}

	/// <summary> What a weapon's hits come to against a crab on wave 1, 10, 20 and 30 (base damage, no upgrades). </summary>
	public void BalanceLine( PlayerWeapon w )
	{
		var director = WaveDirector.Current;
		if ( director is null ) return;
		var waves = new[] { 1, 10, 20, 30 };
		var line = string.Join( ", ", waves.Select( wave => $"wave {wave} crab {director.CrabBaseHealth + director.CrabHealthPerWave * (wave - 1):0} hp = {(director.CrabBaseHealth + director.CrabHealthPerWave * (wave - 1)) / w.Damage:0.0} hits" ) );
		GD.Print( $"[autotest] balance: {w.DisplayName} {w.Damage:0} a hit at {w.FireRate:0.0}/s: {line}" );
	}
}
