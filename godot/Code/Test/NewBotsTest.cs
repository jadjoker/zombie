using Godot;

/// <summary>
/// --hookbot: the grab reel lifts, slams and throws a light crab (a heavy one only takes the beam), Deep Quiver,
/// Whiplash, the lure as the decoy (zaps, bursts, Abyssal Bloom's jaw), the grapple zip and its boot, Leviathan Pull.
/// It prints what single hits do to early and late crabs, to keep an eye on balance. Also the shared robot test helpers.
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
		Check( RobotClass.All.Length == 9 && me.Health.MaxHealth == RobotClass.HookBot.BaseHealth, $"Hook-Bot's health is {me.Health.MaxHealth}, not {RobotClass.HookBot.BaseHealth}" );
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
		// Barbed Hooks: a reeled enemy takes 5% more hook damage a point (user's ask).
		if ( PlayerSkills.Of( player ) is { } hookSkills && IsInstanceValid( crab ) && !crab.IsDead )
		{
			hookSkills.Set( SkillId.Crusher, 5 );
			var tender = HookFx.SwordScale( player, crab );
			hookSkills.Set( SkillId.Crusher, 0 );
			GD.Print( $"[autotest] hookbot: a reeled crab takes x{tender:0.00} hook damage with Barbed Hooks 5" );
			Check( MathF.Abs( tender - 1.25f ) < 0.01f, $"a reeled crab took x{tender:0.00} hook damage with Barbed Hooks 5, not x1.25" );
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

		// ---- The hook hand: a click is a slash; clicks in a row slash, backhand, hook and yank ----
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
				await Shot( $"hook_{(k == 2 ? "yank" : k == 0 ? "slash" : "backhand")}" );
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
		// The yank (user's ask 12/11): a crab the hook catches out at 3.8 m is dragged in to the robot's feet.
		ClearCrabs();
		var far = Crab( spot + ahead * 3.8f, 600f ); // light enough to pull (weight is max health)
		await Wait( 0.8f );
		Stand();
		AimAt( far.GlobalPosition + Vector3.Up * 0.3f );
		await Wait( 0.2f );
		AimAt( far.GlobalPosition + Vector3.Up * 0.3f );
		var farFrom = (far.GlobalPosition - player.GlobalPosition).Flat().Length();
		var yanked = HookFx.Yanked;
		gun.TestYank();
		for ( var i = 0; i < 150 && HookFx.Yanked == yanked; i++ ) await Wait( 0.02f );
		await Wait( 0.3f );
		var farTo = (far.GlobalPosition - player.GlobalPosition).Flat().Length();
		GD.Print( $"[autotest] hookbot: the yank dragged a crab from {farFrom:0.0} m to {farTo:0.0} m (yanks {HookFx.Yanks}, done {HookFx.Yanked})" );
		Check( HookFx.Yanked > yanked && farTo < farFrom - 1f, $"the hook's yank did not drag the crab in ({farFrom:0.0} m to {farTo:0.0} m)" );
		// Third person: the strike goes from the robot along the crosshair (it was traced from the camera, 6.5 m back,
		// and fell short of the robot itself), and the hook hand goes out along the aim.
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
		var hookHand = player.FindChildren( "Hook Hand", "Node3D", true, false ).OfType<Node3D>().FirstOrDefault( c => c.IsVisibleInTree() );
		var eye3p = player.EyeTransform.Origin;
		var aimLine = player.EyeAngles.Forward;
		var off = hookHand is null ? 99f : (hookHand.GlobalPosition - eye3p - aimLine * aimLine.Dot( hookHand.GlobalPosition - eye3p )).Length();
		for ( var i = 0; i < 100 && gun.Swinging; i++ ) await Wait( 0.02f );
		GD.Print( $"[autotest] hookbot: third person swipe took {before3p - dummy.Health.Current:0}, hook {off:0.00} m off the aim line" );
		Check( dummy.Health.Current < before3p - 1f, "a third person swipe at a crab 2.4 m ahead missed it" );
		Check( off < 0.8f, $"the third person hook is {off:0.00} m off the aim line mid slash" );
		player.ThirdPerson = false;
		await Wait( 0.5f );
		if ( shots is not null )
		{
			// The hook in third person, mid slash, and the gun broken open.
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
			await Shot( "hook_3p" );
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
