using Godot;

/// <summary>
/// The Hook-Bot's slot 1 (user's design): the 4 Barrel Harpoon (a sawn-off four barrel harpoon gun, playtest 12/2) in the right hand and a cutlass in
/// the left. Right click fires one harpoon on a line (one out at a time, `HarpoonLine`): a light enemy it hits is reeled
/// in to the player and dropped dazed in front of them; a heavy one or a boss pulls the player to it instead. Left
/// click swings the cutlass: one click is a swipe; keep clicking for a swipe, a swipe back and a jab. Four harpoons in
/// the barrels, 44 spare: the reload breaks the gun open, kicks the spent shells out, puts the sword away a moment to
/// push new shells in and snaps it shut (`HarpoonModel.PoseView`).
/// </summary>
public partial class PlayerWeapon
{
	public bool HarpoonGun;
	HarpoonLine harpoon;
	HarpoonWhip whip;
	/// <summary> Whiplash under way (every harpoon out at once), or null. </summary>
	public HarpoonWhip ActiveWhip => whip is not null && IsInstanceValid( whip ) && !whip.IsQueuedForDeletion() ? whip : null;
	/// <summary>
	/// The cutlass: which swing is going (0 swipe, 1 swipe back, 2 jab; -1 none) and how far in it is. Clicks swipe left and
	/// right; holding left click runs the whole combo (swipe, swipe back, jab) over and over (playtest 11/30).
	/// </summary>
	int swingStep = -1, nextSwing;
	float swingClock;
	bool swingStruck, swingQueued, forceSwing, forceHarpoon, testHold;
	double swingEndedAt = -99;
	float lastReloadPhase;
	public int SwingStep => swingStep;
	public float SwingClock => swingClock;
	public float SwingLength => swingStep == 2 ? HookFx.JabTime : HookFx.SwipeTime;
	public bool Swinging => swingStep >= 0;
	/// <summary> The harpoon out on its line, or null. </summary>
	public HarpoonLine ActiveHarpoon => harpoon is not null && IsInstanceValid( harpoon ) && !harpoon.IsQueuedForDeletion() ? harpoon : null;
	/// <summary> How far through the break-open reload it is, 0 to 1 (0 when not reloading). </summary>
	public float ReloadPhase => IsReloading ? MathX.Clamp( 1f - (float)reloadFinished / MathF.Max( 0.01f, CurrentReloadTime ), 0f, 1f ) : 0f;
	float HeavyHands => 1f + HookFx.HeavyHandsPer * Skill( SkillId.HeavyHands );
	public float HarpoonDamage => CurrentDamage * HeavyHands;
	/// <summary> Whiplash bought: the loaded and flying heads wear the explosive charge. </summary>
	public bool Whiplashed => Skill( SkillId.Whiplash ) > 0;
	public float HarpoonReach => HookFx.HarpoonRange + HookFx.LongArmPer * Skill( SkillId.LongArm );
	public float ReelSpeed => HookFx.ReelSpeed * (1f + HookFx.StrongArm( Skill( SkillId.StrongArm ) ));
	/// <summary> Testing aids: a click of either button. </summary>
	public void TestSwing() => forceSwing = true;
	/// <summary> Testing aid: left click held down (true) or let go. </summary>
	public void TestHold( bool down ) { testHold = down; if ( down ) forceSwing = true; }
	public void TestHarpoon() => forceHarpoon = true;
	public void TestReload() => StartReload();

	public static PlayerWeapon HarpoonShotgun( int slot = 1 ) => new()
	{
		Name = "HarpoonGun", DisplayName = "4 Barrel Harpoon", Slot = slot, ModelName = "harpoongun", HarpoonGun = true,
		Damage = 64f /* a harpoon, 160 a second (12/5; 60, 70, then 65, then 55 before, user's asks) */, FireRate = 2.5f, Range = HookFx.HarpoonRange, SpreadDegrees = 0f, Recoil = 2.2f,
		MagazineSize = HarpoonModel.Barrels /* four barrels, playtest 12/2 (two before) */, StartingReserve = 48 /* +8, then +4, user's asks */, ReloadTime = 1.536f /* 4% faster, user's ask */, Automatic = false,
		MuzzleFlashScale = 0.3f, ShakePerShot = 0.35f, FovKickPerShot = 2.5f, ShootSound = "harpoon_shotgun",
	};

	void UpdateHarpoonGun( float dt, bool free )
	{
		ReloadCues();
		if ( free && controller.In.JustPressed( "reload" ) && ActiveHarpoon is null && ActiveWhip is null ) StartReload();

		// The cutlass. A click during the reload stops it (with a harpoon still in), so the sword is never locked away.
		var swing = forceSwing || (free && controller.In.JustPressed( "attack1" ));
		forceSwing = false;
		if ( swing && IsReloading && Ammo > 0 ) CancelReload();
		if ( swing && !IsReloading ) QueueSwing();
		swordHeld = testHold || (free && controller.In.Pressed( "attack1" ));
		StepSword( dt );

		// The harpoon: one out at a time.
		var fire = forceHarpoon || (free && controller.In.JustPressed( "attack2" ));
		forceHarpoon = false;
		if ( fire && !IsReloading && TimeSinceShot >= 1f / CurrentFireRate )
		{
			if ( ActiveHarpoon is not null || ActiveWhip is not null ) Sfx.Play2D( "dry_fire", 0.3f, 1.5f );
			else if ( Ammo >= MagazineSize && Skill( SkillId.Whiplash ) > 0 ) FireWhip();
			else if ( Ammo > 0 ) FireHarpoon();
			else if ( Reserve > 0 ) StartReload();
			else Sfx.Play2D( "dry_fire" );
		}
		// Every barrel spent and the line home: break it open.
		if ( !IsReloading && Ammo == 0 && Reserve > 0 && ActiveHarpoon is null && ActiveWhip is null && TimeSinceShot > 0.35f && !Swinging ) StartReload();
		if ( ViewModel is not null ) HarpoonModel.PoseView( ViewModel, this, dt );
	}

	void FireHarpoon()
	{
		TimeSinceShot = 0f;
		if ( !InfiniteAmmo ) Ammo--;
		HookFx.Harpoons++;
		Sfx.Play2D( ShootSound, 1f, Rng.Float( 0.92f, 1.04f ), Sfx.GunBus );
		Controls.Rumble( 0.4f );
		var eye = controller.Camera?.GlobalPosition ?? controller.EyeTransform.Origin;
		var forward = -(controller.Camera?.GlobalBasis ?? controller.EyeTransform.Basis).Z;
		SeaStir.Shot( eye, 1.2f );
		var exclude = new Godot.Collections.Array<Rid> { controller.GetRid() };
		var aim = Trace.Ray( controller, eye, eye + forward * HarpoonReach, Layers.World | Layers.Creature, exclude );
		var target = aim.Hit ? aim.HitPosition : eye + forward * HarpoonReach;
		// It leaves the gun's mouth for whatever is under the crosshair (in third person, from in front of the robot).
		var from = controller.SeenFromOutside && controller.GetNodeOrNull<PlayerRig>( "PlayerRig" )?.WorldMuzzle() is null ? controller.EyeTransform.Origin + forward * 0.6f : LinePoint();
		if ( ViewModel is not null && ViewModel.Visible )
		{
			ViewModel.Fire();
			var barrel = ViewModel.Muzzle();
			Fx.MuzzleFlash( barrel.Origin, barrel.Basis.Y, MuzzleFlashScale, ViewModel, new Color( 0.6f, 1f, 0.6f ) );
		}
		var dir = (target - from).SafeNormal();
		if ( dir == Vector3.Zero || dir.Dot( forward ) < 0.2f ) dir = forward;
		harpoon = HarpoonLine.Fire( this, controller, from, dir, eye );
		juice?.Shake( ShakePerShot );
		juice?.KickFov( FovKickPerShot );
		controller.EyeAngles += new Angles( -Recoil, Rng.Float( -Recoil, Recoil ) * 0.3f, 0f );
	}

	/// <summary> Whiplash: all four barrels at once, every harpoon seeking its own enemy (`HarpoonWhip`). </summary>
	void FireWhip()
	{
		TimeSinceShot = 0f;
		if ( !InfiniteAmmo ) Ammo = 0;
		HookFx.Harpoons += HarpoonModel.Barrels;
		Sfx.Play2D( ShootSound, 1f, 0.82f, Sfx.GunBus );
		Sfx.Play2D( ShootSound, 0.4f, 0.95f, Sfx.GunBus );
		Controls.Rumble( 0.7f );
		var eye = controller.Camera?.GlobalPosition ?? controller.EyeTransform.Origin;
		var forward = -(controller.Camera?.GlobalBasis ?? controller.EyeTransform.Basis).Z;
		SeaStir.Shot( eye, 2f );
		if ( ViewModel is not null && ViewModel.Visible )
		{
			ViewModel.Fire();
			var barrel = ViewModel.Muzzle();
			Fx.MuzzleFlash( barrel.Origin, barrel.Basis.Y, MuzzleFlashScale * 2f, ViewModel, new Color( 0.5f, 0.75f, 1f ) );
		}
		whip = HarpoonWhip.Fire( this, controller, eye, forward );
		juice?.Shake( ShakePerShot * 2f );
		juice?.KickFov( FovKickPerShot * 2f );
		controller.EyeAngles += new Angles( -Recoil * 2f, Rng.Float( -Recoil, Recoil ) * 0.3f, 0f );
	}

	/// <summary> Put away or dropped: the line is cut and whatever was on it drops. </summary>
	void DropHarpoon()
	{
		ActiveWhip?.QueueFree();
		whip = null;
		ActiveHarpoon?.Cut();
		harpoon = null;
		swingStep = -1;
		swingQueued = false;
	}

	void BeginBreakReload()
	{
		HookFx.Reloads++;
		lastReloadPhase = 0f;
		Sfx.Play2D( "break_open", 0.9f, Rng.Float( 0.96f, 1.04f ) );
	}

	/// <summary> The reload's sounds, as the pose passes each beat. </summary>
	void ReloadCues()
	{
		var p = ReloadPhase;
		if ( !IsReloading ) { lastReloadPhase = 0f; return; }
		bool Passed( float at ) => lastReloadPhase < at && p >= at;
		if ( Passed( HarpoonModel.EjectAt ) )
		{
			var spent = HarpoonModel.Barrels - Ammo;
			for ( var i = 0; i < Math.Clamp( spent, 1, 2 ); i++ ) Sfx.Play2D( "shell_eject", 0.7f, Rng.Float( 0.92f, 1.08f ) );
			if ( ViewModel is not null ) HarpoonModel.EjectShells( ViewModel, spent );
		}
		if ( Passed( HarpoonModel.InsertAt ) ) Sfx.Play2D( "shell_insert", 0.85f );
		if ( Passed( HarpoonModel.CloseAt ) ) { Sfx.Play2D( "break_close", 0.9f ); juice?.Shake( 0.08f ); Controls.Rumble( 0.15f ); }
		lastReloadPhase = p;
	}

	bool swordHeld;

	void QueueSwing()
	{
		if ( swingStep < 0 ) BeginSwing( Clock.Now - swingEndedAt < HookFx.ComboWindow ? nextSwing : 0 );
		else if ( swingClock > SwingLength * 0.35f ) swingQueued = true;
	}

	void BeginSwing( int step )
	{
		swingStep = step;
		swingClock = 0f;
		swingStruck = false;
		swingQueued = false;
		HookFx.Swings++;
		if ( step == 2 ) HookFx.Jabs++;
		Sfx.Play2D( step == 2 ? "sword_jab" : "sword_swish", 0.9f, Rng.Float( 0.94f, 1.08f ) );
	}

	void StepSword( float dt )
	{
		if ( swingStep < 0 ) return;
		swingClock += dt * HookFx.SwordSpeed;
		var jab = swingStep == 2;
		if ( !swingStruck && swingClock >= (jab ? HookFx.JabHit : HookFx.SwipeHit) )
		{
			swingStruck = true;
			var damage = (jab ? HookFx.JabDamage : HookFx.SwipeDamage) * ShotScale * HeavyHands;
			var melee = controller.GetNodeOrNull<PlayerMelee>( "PlayerMelee" );
			var hitsBefore = TimeSinceHit;
			melee?.StrikeWith( jab ? HookFx.JabReach : HookFx.SwipeReach, jab ? HookFx.JabRadius : HookFx.SwipeRadius, damage, this, jab ? HookFx.JabArc : HookFx.SwipeArc );
			var landed = TimeSinceHit < 0.05f;
			if ( landed ) HookFx.SwordHits++;
			juice?.Shake( landed ? (jab ? 0.4f : 0.3f) : 0.08f );
			juice?.KickFov( landed ? (jab ? 3.5f : 2f) : 0.5f );
			if ( landed ) Controls.Rumble( jab ? 0.35f : 0.22f );
		}
		if ( swingClock >= SwingLength )
		{
			var done = swingStep;
			swingStep = -1;
			swingEndedAt = Clock.Now;
			// Held: on round the combo into the jab. Clicked: the other way's swipe.
			if ( swordHeld && !IsReloading ) BeginSwing( (done + 1) % 3 );
			else
			{
				nextSwing = done == 0 ? 1 : 0;
				if ( swingQueued ) BeginSwing( nextSwing );
			}
		}
	}
}

/// <summary>
/// A harpoon on its line: it flies from the gun's mouth, and the line is drawn from the gun to its tail all the while.
/// Into a light enemy it hooks and reels it in (`GrabbedBody` on the line, toward the player's chest at the reel's speed),
/// letting it go dazed at `ReelStop`; into a heavy enemy, a puppet (online, the host reels the real one) or the world it
/// lodges a moment; then it comes back to the gun. Whiplash (`HarpoonWhip`) fires all four at once.
/// </summary>
public partial class HarpoonLine : Node3D
{
	enum State { Flying, Hooked, Lodged, Returning }
	State state;
	PlayerWeapon weapon;
	PlayerController owner;
	Vector3 dir, eye;
	float travelled, lodged, reelTime;
	bool pulling;
	Node3D stuckTo;
	Vector3 stuckLocal;
	/// <summary> Online, a joiner: stuck in the host's enemy, which the host's copy of this robot reels in. </summary>
	Creature puppetHooked;
	float puppetFrom;
	GrabbedBody reel;
	MeshInstance3D line;
	readonly Godot.Collections.Array<Rid> exclude = new();

	public bool IsHooked => state == State.Hooked;
	public bool IsReturning => state == State.Returning;
	public Creature Victim => reel is not null && IsInstanceValid( reel ) ? reel.Victim : null;

	static StandardMaterial3D ropeMaterial;
	static StandardMaterial3D Rope => ropeMaterial ??= new StandardMaterial3D { AlbedoColor = new Color( 0.86f, 0.74f, 0.5f ), Roughness = 0.9f };

	public static HarpoonLine Fire( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 dir, Vector3 eye )
	{
		var h = new HarpoonLine { Name = "Harpoon", weapon = weapon, owner = owner, dir = dir, eye = eye };
		owner.GetTree().CurrentScene.AddChild( h );
		h.GlobalPosition = from;
		h.GlobalBasis = GunKit.Along( dir );
		h.exclude.Add( owner.GetRid() );
		HarpoonModel.BuildHead( h, 1f, weapon.Whiplashed );
		h.line = GunKit.Line( h, Rope, 0.008f );
		return h;
	}

	/// <summary> The line is cut (the gun put away, the robot gone): what is on it drops, the harpoon goes. </summary>
	public void Cut()
	{
		if ( reel is not null && IsInstanceValid( reel ) && reel.IsHeld ) reel.Release( Vector3.Down );
		reel = null;
		QueueFree();
	}

	public override void _Process( double delta )
	{
		if ( !IsInstanceValid( owner ) || !IsInstanceValid( weapon ) ) { Cut(); return; }
		using var remoteSounds = Sfx.Remote( owner );
		var dt = (float)delta;
		switch ( state )
		{
			case State.Flying: Fly( dt ); break;
			case State.Hooked: Reel( dt ); break;
			case State.Lodged:
				lodged += dt;
				if ( stuckTo is not null && IsInstanceValid( stuckTo ) && stuckTo.IsInsideTree() ) GlobalPosition = stuckTo.GlobalTransform * stuckLocal;
				if ( puppetHooked is not null ) { FollowPuppet(); break; }
				// Pulling the robot to a boss: stays in until the zip is over.
				var holding = pulling && owner.GetNodeOrNull<Jetpack>( "Jetpack" ) is { Zipping: true } && lodged < 1.5f;
				if ( (lodged >= HookFx.LodgeTime && !holding) || stuckTo is not null && !IsInstanceValid( stuckTo ) ) Return();
				break;
			case State.Returning:
			{
				var home = weapon.LinePoint();
				var to = home - GlobalPosition;
				// Far from the gun (the robot was carried off: out of the Leviathan's stomach, a teleporter): it is home at once.
				if ( to.Length() > HookFx.HarpoonRange * 2f ) { HookFx.Returns++; QueueFree(); return; }
				var step = HookFx.ReturnSpeed * dt;
				if ( to.Length() <= step + 0.05f ) { HookFx.Returns++; QueueFree(); return; }
				GlobalPosition += to / to.Length() * step;
				GlobalBasis = GunKit.Along( -to.Normalized() );
				break;
			}
		}
		if ( IsInstanceValid( this ) && !IsQueuedForDeletion() && line is not null ) GunKit.Lay( line, weapon.LinePoint(), GlobalPosition - GlobalBasis.Y * 0.32f );
	}

	void Fly( float dt )
	{
		var at = GlobalPosition;
		var step = HookFx.HarpoonSpeed * dt;
		var tr = Trace.Sphere( owner, HookFx.HeadRadius, at, at + dir * step, Layers.World | Layers.Creature, exclude );
		// Enemies are caught by a fatter head, so a near miss on a crab low on the sand still latches.
		var wide = Trace.Sphere( owner, HookFx.CatchRadius, at, at + dir * step, Layers.Creature, exclude );
		if ( wide.Hit && Shootables.Find( wide.Node )?.ShotOwner is Creature { IsEnemy: true }
			&& (!tr.Hit || wide.HitPosition.DistanceSquaredTo( at ) < tr.HitPosition.DistanceSquaredTo( at )) ) tr = wide;
		if ( !tr.Hit )
		{
			GlobalPosition = at + dir * step;
			travelled += step;
			if ( travelled >= weapon.HarpoonReach ) Return();
			return;
		}
		GlobalPosition = tr.HitPosition;
		Strike( tr );
	}

	void Strike( TraceResult tr )
	{
		var shootable = Shootables.Find( tr.Node );
		var damage = weapon.HarpoonDamage;
		// A junk pile wears down, and the harpoon hits it like the sea floor.
		if ( shootable is JunkPile pile ) { pile.ReceiveShot( damage, tr.Node, dir, tr.HitPosition, eye, owner, true ); shootable = null; }
		if ( shootable is GlowBulb bulb ) { bulb.ReceiveShot( damage, tr.Node, dir, tr.HitPosition, eye, owner, true ); Return(); return; }
		if ( shootable is not null && shootable.ShotOwner is not null )
		{
			HookFx.HarpoonHits++;
			var wasAlive = !shootable.IsDead;
			Fx.ImpactFlesh( tr.HitPosition, -dir, new Color( 0.9f, 0.3f, 0.2f ) );
			Sfx.Play( "trident_pierce", tr.HitPosition, 1f, Rng.Float( 0.95f, 1.1f ) );
			Sfx.Play( "trident_flesh", tr.HitPosition, 0.9f, Rng.Float( 0.9f, 1.1f ) );
			Sfx.Play2D( "trident_pierce", 0.3f, Rng.Float( 0.95f, 1.1f ) );
			shootable.ReceiveShot( damage, tr.Node, dir, tr.HitPosition, eye, owner, true );
			if ( wasAlive ) { weapon.MarkHit(); if ( shootable.IsDead ) weapon.MarkKill(); }
			if ( shootable.ShotOwner is Creature c && c.IsEnemy && !c.IsDead && c.Pullable && !c.Puppet && !c.Grabbed )
			{
				// Hooked: reel it in.
				HookFx.Reels++;
				var chest = Chest();
				reel = GrabbedBody.Grab( weapon, owner, c, c.GlobalPosition.DistanceTo( chest ) );
				reel.StunOnLand = HookFx.ReelStun;
				state = State.Hooked;
				Sfx.Play2D( "harpoon_reel", 0.75f );
				Controls.Rumble( 0.25f );
				return;
			}
			HookFx.Lodged++;
			Lodge( tr.Node as Node3D, tr.HitPosition );
			// A boss, or any enemy too heavy to reel (the Charioteer, an angler: playtest 12/2): the line pulls you to it.
			if ( shootable.ShotOwner is Creature boss && boss.IsEnemy && (HookFx.IsBoss( boss ) || !boss.Pullable) && !boss.IsDead && !owner.IsRemote
				&& owner.GetNodeOrNull<Jetpack>( "Jetpack" ) is { } jet && jet.HarpoonZip( boss, tr.HitPosition ) )
				pulling = true;
			// Online, a joiner: the host reels its enemy in; the line stays in it while it comes.
			if ( shootable.ShotOwner is Creature p && p.Puppet && p.IsEnemy && !p.IsDead && p.Pullable )
			{
				puppetHooked = p;
				HookFx.Tenderise( p, HookFx.TenderTime + 3f );   // the host reels it; about the reel's time plus the window
				puppetFrom = p.GlobalPosition.DistanceTo( Chest() );
			}
			return;
		}
		// The world (or a gib, a mine): it sticks in a moment.
		Fx.ImpactWorld( tr.HitPosition, tr.Normal );
		Sfx.Play( "hit_world", tr.HitPosition, 0.7f, 1.2f );
		Lodge( null, tr.HitPosition );
	}

	void Lodge( Node3D on, Vector3 at )
	{
		state = State.Lodged;
		lodged = 0f;
		stuckTo = on;
		if ( on is not null ) stuckLocal = on.GlobalTransform.AffineInverse() * at;
	}

	Vector3 Chest() => (owner.Camera is { } cam && !owner.IsRemote ? cam.GlobalPosition : owner.EyeTransform.Origin) + Vector3.Down * 0.55f;

	void Reel( float dt )
	{
		if ( reel is null || !IsInstanceValid( reel ) || !reel.IsHeld || reel.Victim is null || !IsInstanceValid( reel.Victim ) || reel.Victim.IsDead ) { reel = null; Return(); return; }
		reelTime += dt;
		var chest = Chest();
		var toward = reel.Centre - chest;
		var d = MathF.Max( 0.01f, toward.Length() );
		reel.Distance = MathX.Approach( MathF.Min( reel.Distance, d + 0.5f ), HookFx.ReelStop, weapon.ReelSpeed * dt );
		var point = chest + toward / d * reel.Distance;
		point.Y = MathF.Max( point.Y, chest.Y - 0.25f );   // drawn up off the sand and through the water, not dragged along it
		reel.HoldAt( point, dt );
		if ( !IsInstanceValid( reel ) || !reel.IsHeld ) { reel = null; Return(); return; }
		GlobalPosition = reel.Centre;
		GlobalBasis = GunKit.Along( (reel.Centre - weapon.LinePoint()).SafeNormal() == Vector3.Zero ? dir : (reel.Centre - weapon.LinePoint()).SafeNormal() );
		// In at the player's feet (or stuck on the way for too long): let go, dazed.
		if ( (reel.Distance <= HookFx.ReelStop + 0.02f && d < HookFx.ReelStop + 0.8f) || reelTime > 3f )
		{
			HookFx.Reeled++;
			reel.Release( toward.SafeNormal() * -1.5f + Vector3.Down );
			reel = null;
			Sfx.Play2D( "harpoon_unhook", 0.6f, Rng.Float( 0.95f, 1.05f ) );
			Return();
		}
	}

	/// <summary> Stuck in a puppet: in until it is reeled close, dies, or shows no sign of coming (the host's copy missed). </summary>
	void FollowPuppet()
	{
		var p = puppetHooked;
		var gone = !IsInstanceValid( p ) || p.IsDead || stuckTo is null || !IsInstanceValid( stuckTo ) || !stuckTo.IsInsideTree();
		var d = gone ? 0f : p.GlobalPosition.DistanceTo( Chest() );
		var coming = d < puppetFrom - 1f;
		if ( gone || d < HookFx.ReelStop + 1f || lodged > 3f || (lodged > 0.6f && !coming) ) { puppetHooked = null; Return(); }
	}

	void Return()
	{
		state = State.Returning;
	}
}

/// <summary>
/// The harpoon shotgun's look (built in code on the Blaster's rig like the trident shooter): a sawn-off double barrel in
/// navy steel with a brass rib and orange muzzle bands, a barbed harpoon head poking out of each loaded barrel, a walnut
/// pistol grip and fore-end, twin hammers, a brass line reel; and the cutlass (a curved steel blade, a brass D-guard, a
/// navy grip with orange cord). The barrels hinge open at `Barrels` for the reload. `SwordArm` puts the left hand on the
/// cutlass. Gun space is the Blender rifle's: inches, +X forward, +Z up, the grip at the origin.
/// </summary>
public static class HarpoonModel
{
	static readonly Color Navy = new( 0.1f, 0.13f, 0.2f ), Orange = new( 0.95f, 0.5f, 0.16f ), Brass = new( 0.8f, 0.64f, 0.3f );
	static readonly Color Wood = new( 0.45f, 0.27f, 0.14f ), Steel = new( 0.62f, 0.66f, 0.7f ), Rope = new( 0.86f, 0.74f, 0.5f );
	/// <summary> The hinge pin (gun space), and the mouth between the barrels. </summary>
	static readonly Vector3 Hinge = new( 5.8f, 0f, 1.2f );
	const float HeadOut = 10.5f;   // how far the loaded harpoon's point stands out of the barrel
	public static readonly Vector3 Muzzle = new( 27.8f + HeadOut, 0f, 3.6f );
	const float BarrelLength = 22f, BarrelSide = 0.95f, BarrelUp = 2.4f, BarrelStack = 0.97f, OpenDegrees = 42f;
	/// <summary> Four barrels in a square (two over two), each with its own harpoon. </summary>
	public const int Barrels = 4;
	/// <summary> Where barrel i's middle is across the gun (y) and up it (z): 0 and 1 the top pair, 2 and 3 under them. </summary>
	static (float Y, float Z) BarrelAt( int i ) => (i % 2 == 0 ? BarrelSide : -BarrelSide, BarrelUp + (i < 2 ? BarrelStack : -BarrelStack));
	// The reload's beats (fractions of it).
	public const float OpenBy = 0.1f, EjectAt = 0.12f, InsertAt = 0.66f, CloseFrom = 0.73f, CloseAt = 0.78f;

	public static void Attach( Skeleton3D skeleton )
	{
		GunKit.Attach( skeleton, "Harpoon Shotgun", Build, Muzzle );
		skeleton.AddChild( new SwordArm { Name = "Sword Arm" } );
	}

	static void Build( Node3D gun )
	{
		var navy = GunKit.Paint( Navy, 0.4f, 0.5f );
		var orange = GunKit.Paint( Orange, 0.45f );
		var brass = GunKit.Paint( Brass, 0.3f, 0.75f );
		var wood = GunKit.Paint( Wood, 0.65f );
		var steel = GunKit.Paint( Steel, 0.3f, 0.8f );
		var chrome = GunKit.Paint( new Color( 0.93f, 0.95f, 0.98f ), 0.15f, 0.6f );   // the loaded harpoon points
		var rope = GunKit.Paint( Rope, 0.85f );
		// The pistol grip (sawn-off: no stock) and its brass cap.
		GunKit.Block( gun, new Vector3( -0.6f, 0f, -3.4f ), new Vector3( 2.9f, 2.5f, 7.2f ), wood, 18f );
		GunKit.Block( gun, new Vector3( -1.7f, 0f, -7.0f ), new Vector3( 3.2f, 2.7f, 0.7f ), brass, 18f );
		// The action, sized to the four barrels' square (user's ask 12/3: it was the old two barrel action, the top pair
		// stood over it): tall and wide enough to back the whole block, brass side plates, a brass-rimmed breech face with
		// a firing pin behind each barrel, a hammer for each barrel (the top pair on top, the bottom pair on the sides)
		// and the top lever on top.
		var mid = Hinge.Z + BarrelUp;   // the block's middle, up the gun
		var half = BarrelStack + 0.95f + 0.25f;   // half the block's height, with a lip
		var wide = BarrelSide + 0.95f + 0.2f;      // half its width
		var roof = mid + half;
		const float Floor = 0.9f;   // down to the trigger guard and the grip, as the old action
		GunKit.Block( gun, new Vector3( 2.4f, 0f, (Floor + roof) * 0.5f ), new Vector3( 6.2f, wide * 2f, roof - Floor ), navy );
		foreach ( var y in new[] { -wide - 0.04f, wide + 0.04f } ) GunKit.Block( gun, new Vector3( 2.6f, y, (Floor + roof) * 0.5f ), new Vector3( 4.4f, 0.08f, roof - Floor - 0.6f ), brass );
		GunKit.Block( gun, new Vector3( 5.55f, 0f, (Floor + roof) * 0.5f ), new Vector3( 0.12f, wide * 2f + 0.1f, roof - Floor + 0.1f ), brass );
		for ( var i = 0; i < Barrels; i++ )
		{
			var (y, z) = BarrelAt( i );
			GunKit.Barrel( gun, new Vector3( 5.62f, y, Hinge.Z + z ), 0.22f, 0.12f, steel, -1f, 10 );
		}
		foreach ( var y in new[] { -BarrelSide, BarrelSide } )
		{
			GunKit.Block( gun, new Vector3( 0.2f, y, roof + 0.4f ), new Vector3( 1.1f, 0.5f, 1.4f ), steel, -25f );
			GunKit.Block( gun, new Vector3( -0.4f, y, roof + 0.95f ), new Vector3( 0.9f, 0.55f, 0.35f ), steel );
			GunKit.Block( gun, new Vector3( 0.4f, y * (wide + 0.3f) / BarrelSide, mid - BarrelStack ), new Vector3( 1.1f, 0.4f, 1.2f ), steel, -25f );
			GunKit.Block( gun, new Vector3( -0.2f, y * (wide + 0.35f) / BarrelSide, mid - BarrelStack + 0.55f ), new Vector3( 0.8f, 0.45f, 0.3f ), steel );
		}
		GunKit.Block( gun, new Vector3( 2.2f, 0f, roof + 0.15f ), new Vector3( 2.6f, 0.6f, 0.3f ), brass );
		// The trigger guard and trigger.
		GunKit.Strut( gun, new Vector3( 0.6f, 0f, 0.8f ), new Vector3( 0.9f, 0f, -1.5f ), 0.2f, brass );
		GunKit.Strut( gun, new Vector3( 0.9f, 0f, -1.5f ), new Vector3( 3.6f, 0f, -1.4f ), 0.2f, brass );
		GunKit.Strut( gun, new Vector3( 3.6f, 0f, -1.4f ), new Vector3( 4.2f, 0f, 0.9f ), 0.2f, brass );
		GunKit.Strut( gun, new Vector3( 2.4f, 0f, 0.8f ), new Vector3( 2.0f, 0f, -0.7f ), 0.16f, steel );
		// The line reel on the side, its rope coil, and the hinge pin.
		GunKit.Part( gun, GunKit.Rimmed( 1.6f, 1.6f, 0.9f, 24 ), brass, new Vector3( 3.2f, -2.75f, 1.0f ), null, "Reel" );
		GunKit.Part( gun, GunKit.Rimmed( 1.3f, 1.3f, 1.0f, 24 ), rope, new Vector3( 3.2f, -2.75f, 1.0f ), null, "Rope Coil" );
		// The reel's hub and a little crank with a wooden knob.
		GunKit.Cap( gun, new Vector3( 3.2f, -3.2f, 1.0f ), new Vector3( 0f, -1f, 0f ), 0.55f, 0.3f, steel, 14 );
		GunKit.Strut( gun, new Vector3( 3.2f, -3.45f, 1.0f ), new Vector3( 4.2f, -3.45f, 1.9f ), 0.16f, steel, 10 );
		GunKit.Strut( gun, new Vector3( 4.2f, -3.45f, 1.9f ), new Vector3( 4.2f, -4.2f, 1.9f ), 0.24f, wood, 10 );
		GunKit.Part( gun, GunKit.Rimmed( 0.45f, 0.45f, (BarrelSide + 1.15f) * 2f + 0.3f, 14 ), brass, Hinge, null, "Hinge Pin" );
		// A big brass porthole on the action's back, facing the player: rim, glowing glass, four bolts.
		var glass = GunKit.Paint( new Color( 0.4f, 0.85f, 1f ), 0.2f, 0f, 1.5f );
		var back = 2.4f - 3.1f;
		GunKit.Cap( gun, new Vector3( back, 0f, mid ), new Vector3( -1f, 0f, 0f ), 1.7f, 0.45f, brass, 28 );
		GunKit.Cap( gun, new Vector3( back - 0.3f, 0f, mid ), new Vector3( -1f, 0f, 0f ), 1.2f, 0.25f, glass, 28 );
		for ( var k = 0; k < 4; k++ )
		{
			var a = k * MathF.PI * 0.5f + MathF.PI * 0.25f;
			GunKit.Bolts( gun, new Vector3( back - 0.45f, MathF.Cos( a ) * 1.45f, mid + MathF.Sin( a ) * 1.45f ), Vector3.Zero, 1, 0.2f, Vector3.Left, steel );
		}
		// A brass porthole on each side of the action with a glowing glass.
		foreach ( var y in new[] { -1f, 1f } )
		{
			GunKit.Cap( gun, new Vector3( 2.8f, y * (wide + 0.08f), mid ), new Vector3( 0f, y, 0f ), 1.15f, 0.35f, brass, 24 );
			GunKit.Cap( gun, new Vector3( 2.8f, y * (wide + 0.3f), mid ), new Vector3( 0f, y, 0f ), 0.82f, 0.18f, GunKit.Paint( new Color( 0.4f, 0.85f, 1f ), 0.2f, 0f, 1.5f ), 24 );
		}
		// Rivets on the brass side plates, and a brass bead on the top lever.
		foreach ( var y in new[] { -1f, 1f } )
			foreach ( var z in new[] { Floor + 0.7f, roof - 0.7f } )
				GunKit.Bolts( gun, new Vector3( 1.0f, y * (wide + 0.08f), z ), new Vector3( 4.2f, y * (wide + 0.08f), z ), 3, 0.16f, new Vector3( 0f, y, 0f ), steel );

		// The barrels, on their hinge.
		var barrels = new Node3D { Name = "Barrels", Position = Hinge };
		gun.AddChild( barrels );
		for ( var i = 0; i < Barrels; i++ )
		{
			var (y, top) = BarrelAt( i );
			GunKit.Barrel( barrels, new Vector3( BarrelLength * 0.5f, y, top ), 0.95f, BarrelLength, navy, -1f, 18 );
			GunKit.Barrel( barrels, new Vector3( BarrelLength - 0.7f, y, top ), 1.04f, 1.4f, orange, -1f, 18 );
			GunKit.Barrel( barrels, new Vector3( 0.12f, y, top ), 1.0f, 0.24f, brass, -1f, 18 );
			// The shell in its chamber (shown at the breech when it is open), and the harpoon's head out of the mouth.
			var chamber = new Node3D { Name = $"Chamber {i}" };
			barrels.AddChild( chamber );
			GunKit.Barrel( chamber, new Vector3( 0.55f, y, top ), 0.72f, 1.0f, orange, -1f, 14 );
			GunKit.Barrel( chamber, new Vector3( 0.06f, y, top ), 0.8f, 0.14f, brass, -1f, 14 );
			var head = new Node3D { Name = $"Head {i}" };
			barrels.AddChild( head );
			// Big, bright and well out of the mouth so a loaded barrel reads from behind (user's ask: they hid behind the
			// muzzle rings): a shaft, an orange collar, a polished point wider than the barrel and four orange barbs swept back
			// past the barrel's outline.
			GunKit.Barrel( head, new Vector3( BarrelLength + 1.6f, y, top ), 0.42f, 3.2f, chrome, -1f, 10 );
			GunKit.Barrel( head, new Vector3( BarrelLength + 3.5f, y, top ), 0.85f, 0.7f, orange, 0.6f, 12 );
			GunKit.Spike( head, new Vector3( BarrelLength + 3.8f, y, top ), new Vector3( BarrelLength + HeadOut, y, top ), 1.2f, chrome, 6 );
			foreach ( var (dy, dz) in new[] { (0.75f, 0.75f), (-0.75f, 0.75f), (0.75f, -0.75f), (-0.75f, -0.75f) } )
				GunKit.Spike( head, new Vector3( BarrelLength + 6.4f, y, top ), new Vector3( BarrelLength + 4f, y + dy * 2.4f, top + dz * 2.4f ), 0.38f, orange, 4 );
			BuildCharge( head, i, y, top );
		}
		GunKit.Block( barrels, new Vector3( BarrelLength * 0.5f, 0f, BarrelUp + BarrelStack + 0.95f ), new Vector3( BarrelLength, 0.5f, 0.25f ), brass );
		// A brass band round all four at the mouth and the breech holds them together.
		foreach ( var x in new[] { 1.2f, BarrelLength - 2.2f } )
			GunKit.Block( barrels, new Vector3( x, 0f, BarrelUp ), new Vector3( 0.6f, BarrelSide * 2f + 2.05f, BarrelStack * 2f + 2.05f ), brass );
		GunKit.Block( barrels, new Vector3( 5.5f, 0f, BarrelUp - BarrelStack - 1.3f ), new Vector3( 9f, BarrelSide * 2f + 1.4f, 1.2f ), wood );
		// Weapon redesign (user's ask "go bolder"): a navy shark fin of a sight riding the barrels, an orange tip on it,
		// and rope lashed round the bundle in two places.
		var finTop = BarrelUp + BarrelStack + 0.95f;
		GunKit.Block( barrels, new Vector3( BarrelLength * 0.62f, 0f, finTop + 1.3f ), new Vector3( 4.6f, 0.45f, 2.8f ), navy, -32f, 0.18f );
		GunKit.Block( barrels, new Vector3( BarrelLength * 0.62f + 1.5f, 0f, finTop + 2.3f ), new Vector3( 1.4f, 0.5f, 0.9f ), orange, -32f, 0.18f );
		foreach ( var x in new[] { 7.5f, 13.5f } )
			GunKit.Hull( barrels, new[] { (x - 0.6f, BarrelSide + 1.1f, BarrelStack + 1.1f, BarrelUp), (x + 0.6f, BarrelSide + 1.1f, BarrelStack + 1.1f, BarrelUp) }, rope, 4f, 32, "Lashing" );
		barrels.AddChild( new Node3D { Name = "Breech", Position = new Vector3( 0f, 0f, BarrelUp ) } );
	}

	// Whiplash's charged heads (issue #51, user's ask: once it is bought the loaded hooks look explosive and upgraded). Own
	// materials (not GunKit's shared paints) so PoseGun can pulse their glow.
	static StandardMaterial3D chargeHot, chargeCore;
	static readonly Color ChargeRed = new( 0.95f, 0.16f, 0.08f ), ChargeBlue = new( 0.35f, 0.85f, 1f );
	static StandardMaterial3D Glow( Color c, float energy ) => new()
	{
		AlbedoColor = c, Roughness = 0.35f, Metallic = 0.2f, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = energy,
		RimEnabled = true, Rim = 0.4f, RimTint = 0.7f,
	};
	static StandardMaterial3D Hot => chargeHot ??= Glow( ChargeRed, 1.2f );
	static StandardMaterial3D Core => chargeCore ??= Glow( ChargeBlue, 2.5f );

	/// <summary>
	/// The Whiplash charge on loaded head i (gun inches, hidden until the skill is bought): a red blasting canister with
	/// glowing blue bands round the shaft, a brass detonator cap on the collar, the barbs gone hot red, blue seams up the
	/// point to a glowing bead, and red fins at the back.
	/// </summary>
	static void BuildCharge( Node3D head, int i, float y, float top )
	{
		var charge = new Node3D { Name = $"Charge {i}", Visible = false };
		head.AddChild( charge );
		var brass = GunKit.Paint( Brass, 0.25f, 0.8f );
		var dark = GunKit.Paint( new Color( 0.12f, 0.12f, 0.14f ), 0.4f, 0.6f );
		var x = BarrelLength;
		GunKit.Barrel( charge, new Vector3( x + 2.0f, y, top ), 0.74f, 1.9f, Hot, -1f, 14 );
		foreach ( var at in new[] { 1.0f, 2.0f, 3.0f } ) GunKit.Barrel( charge, new Vector3( x + at, y, top ), 0.8f, 0.2f, Core, -1f, 14 );
		GunKit.Barrel( charge, new Vector3( x + 3.95f, y, top ), 1.0f, 0.35f, brass, 0.9f, 12 );
		GunKit.Barrel( charge, new Vector3( x + 4.2f, y, top ), 0.55f, 0.25f, dark, 0.4f, 10 );
		foreach ( var (dy, dz) in new[] { (0.75f, 0.75f), (-0.75f, 0.75f), (0.75f, -0.75f), (-0.75f, -0.75f) } )
		{
			GunKit.Spike( charge, new Vector3( x + 6.4f, y, top ), new Vector3( x + 3.7f, y + dy * 2.9f, top + dz * 2.9f ), 0.44f, Hot, 4 );
			GunKit.Spike( charge, new Vector3( x + 4.2f, y + dy * 1.1f, top + dz * 1.1f ), new Vector3( x + 9.4f, y + dy * 0.12f, top + dz * 0.12f ), 0.13f, Core, 4 );
			GunKit.Spike( charge, new Vector3( x + 0.9f, y, top ), new Vector3( x - 0.4f, y + dy * 1.6f, top + dz * 1.6f ), 0.3f, Hot, 4 );
		}
		GunKit.Ball( charge, new Vector3( x + HeadOut - 0.7f, y, top ), 0.42f, Core );
	}

	/// <summary> Pulses the charged heads' glow (one shared pair of materials, so any gun's call does it). </summary>
	static void PulseCharge()
	{
		var t = (float)Clock.Now;
		Hot.EmissionEnergyMultiplier = 1.0f + 0.7f * (0.5f + 0.5f * MathF.Sin( t * 7f ));
		Core.EmissionEnergyMultiplier = 2.2f + 1.4f * (0.5f + 0.5f * MathF.Sin( t * 7f + 1.3f ));
	}

	/// <summary> A harpoon head and shaft along +Y (metres) at `size`: steel shaft, orange collar, barbed point. Charged
	/// (Whiplash bought) adds the red canister, blue bands and a glowing bead at the tip. </summary>
	public static void BuildHead( Node3D parent, float size, bool charged = false )
	{
		var steel = GunKit.Paint( Steel, 0.3f, 0.8f );
		var orange = GunKit.Paint( Orange, 0.45f );
		var s = size;
		Sculpt.Limb( parent, new Vector3( 0f, -0.34f * s, 0f ), new Vector3( 0f, 0.02f * s, 0f ), 0.014f * s, 0.014f * s, steel, "Shaft" );
		Sculpt.Limb( parent, new Vector3( 0f, -0.04f * s, 0f ), new Vector3( 0f, 0.02f * s, 0f ), 0.022f * s, 0.022f * s, orange, "Collar" );
		Sculpt.Cone( parent, new Vector3( 0f, 0.02f * s, 0f ), new Vector3( 0f, 0.14f * s, 0f ), 0.03f * s, steel, 4, "Point" );
		foreach ( var a in new[] { 0f, MathF.PI } )
		{
			var side = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			Sculpt.Cone( parent, new Vector3( 0f, 0.07f * s, 0f ), side * 0.035f * s + new Vector3( 0f, 0.01f * s, 0f ), 0.009f * s, steel, 4, "Barb" );
		}
		if ( !charged ) return;
		Sculpt.Limb( parent, new Vector3( 0f, -0.16f * s, 0f ), new Vector3( 0f, -0.05f * s, 0f ), 0.026f * s, 0.026f * s, Hot, "Charge" );
		foreach ( var at in new[] { -0.15f, -0.105f, -0.06f } )
			Sculpt.Limb( parent, new Vector3( 0f, (at - 0.006f) * s, 0f ), new Vector3( 0f, (at + 0.006f) * s, 0f ), 0.029f * s, 0.029f * s, Core, "Band" );
		GunKit.Ball( parent, new Vector3( 0f, 0.12f * s, 0f ), 0.014f * s, Core );
	}

	// ---- The cutlass ----

	/// <summary> The cutlass along +Y from its grip's middle (metres), the edge toward -Z. </summary>
	public static Node3D BuildCutlass( Node parent, string name, float size )
	{
		var root = new Node3D { Name = name };
		parent.AddChild( root );
		var s = size;
		var brass = GunKit.Paint( Brass, 0.3f, 0.75f );
		var navy = GunKit.Paint( Navy, 0.6f );
		var orange = GunKit.Paint( Orange, 0.45f );
		var blade = new StandardMaterial3D { AlbedoColor = new Color( 0.82f, 0.86f, 0.9f ), Metallic = 0.9f, Roughness = 0.22f, CullMode = BaseMaterial3D.CullModeEnum.Disabled, RimEnabled = true, Rim = 0.4f };
		root.AddChild( new MeshInstance3D { Name = "Blade", Mesh = BladeMesh( 0.42f * s, 0.038f * s, 0.0045f * s ), MaterialOverride = blade } );
		// The grip, wrapped navy with orange cord rings, a brass pommel; a brass guard and D-shaped knuckle bow.
		Sculpt.Limb( root, new Vector3( 0f, -0.065f * s, 0f ), new Vector3( 0f, 0.05f * s, 0f ), 0.016f * s, 0.014f * s, navy, "Grip" );
		foreach ( var y in new[] { -0.04f, -0.005f, 0.03f } )
			Sculpt.Limb( root, new Vector3( 0f, (y - 0.004f) * s, 0f ), new Vector3( 0f, (y + 0.004f) * s, 0f ), 0.018f * s, 0.018f * s, orange, "Cord" );
		Sculpt.Blob( root, new Vector3( 0f, -0.075f * s, 0f ), Vector3.One * 0.034f * s, brass, name: "Pommel" );
		Sculpt.Limb( root, new Vector3( 0f, 0.06f * s, 0.035f * s ), new Vector3( 0f, 0.06f * s, -0.05f * s ), 0.009f * s, 0.009f * s, brass, "Guard" );
		var bow = new[] { new Vector3( 0f, 0.06f, -0.05f ), new Vector3( 0f, 0.03f, -0.065f ), new Vector3( 0f, -0.02f, -0.068f ), new Vector3( 0f, -0.06f, -0.05f ), new Vector3( 0f, -0.075f, -0.02f ) };
		for ( var i = 0; i < bow.Length - 1; i++ ) Sculpt.Limb( root, bow[i] * s, bow[i + 1] * s, 0.006f * s, 0.006f * s, brass, "Knuckle Bow" );
		Sculpt.Blob( root, new Vector3( 0f, 0.06f * s, 0.035f * s ), Vector3.One * 0.018f * s, brass, name: "Quillon" );
		return root;
	}

	/// <summary> A closed robot fist round the grip (white plates, black joints), for the view, where the rig's open hand is hidden. </summary>
	static Node3D BuildFist( Node parent, string name, float s )
	{
		var root = new Node3D { Name = name };
		parent.AddChild( root );
		var white = GunKit.Paint( new Color( 0.92f, 0.93f, 0.95f ), 0.4f );
		var black = GunKit.Paint( new Color( 0.07f, 0.07f, 0.08f ), 0.5f );
		var hand = new Node3D { Name = "Fist", Scale = Vector3.One * s * 1.25f };
		root.AddChild( hand );
		Sculpt.Blob( hand, new Vector3( 0.004f, -0.004f, 0.034f ), new Vector3( 0.058f, 0.088f, 0.042f ), white, name: "Palm" );
		Sculpt.Blob( hand, new Vector3( 0.004f, -0.004f, 0.056f ), new Vector3( 0.042f, 0.05f, 0.02f ), black, name: "Wrist Joint" );
		for ( var j = 0; j < 4; j++ )
		{
			var y = -0.033f + j * 0.021f;
			var a = new Vector3( 0.026f, y, 0.026f );
			var b = new Vector3( 0.03f, y, -0.006f );
			var c = new Vector3( 0.012f, y, -0.028f );
			var d = new Vector3( -0.012f, y, -0.022f );
			Sculpt.Limb( hand, a, b, 0.0105f, 0.0105f, white, "Finger" );
			Sculpt.Limb( hand, b, c, 0.0105f, 0.0095f, white, "Finger" );
			Sculpt.Limb( hand, c, d, 0.0095f, 0.009f, white, "Finger" );
			Sculpt.Blob( hand, b, Vector3.One * 0.0215f, black, name: "Knuckle" );
			Sculpt.Blob( hand, c, Vector3.One * 0.0195f, black, name: "Knuckle" );
		}
		var t0 = new Vector3( -0.022f, 0.03f, 0.03f );
		var t1 = new Vector3( -0.026f, 0.042f, 0.002f );
		var t2 = new Vector3( -0.01f, 0.046f, -0.016f );
		Sculpt.Limb( hand, t0, t1, 0.012f, 0.011f, white, "Thumb" );
		Sculpt.Limb( hand, t1, t2, 0.011f, 0.0095f, white, "Thumb" );
		Sculpt.Blob( hand, t1, Vector3.One * 0.022f, black, name: "Knuckle" );
		return root;
	}

	/// <summary> A curved, tapering single-edged blade (spine toward +Z, edge toward -Z) from y = 0.06 to `length`. </summary>
	static ArrayMesh BladeMesh( float length, float width, float thick )
	{
		var st = new SurfaceTool();
		st.Begin( Mesh.PrimitiveType.Triangles );
		const int n = 16;
		var spineL = new Vector3[n + 1];
		var spineR = new Vector3[n + 1];
		var edge = new Vector3[n + 1];
		var start = length * 0.13f;
		for ( var i = 0; i <= n; i++ )
		{
			var t = i / (float)n;
			var y = start + (length - start) * t;
			var curve = 0.18f * width * t * t * 4f;            // the blade sweeps back toward its spine
			var w = width * (t < 0.82f ? 1f - 0.2f * t : MathX.Lerp( 0.84f, 0f, (t - 0.82f) / 0.18f ));
			var spineZ = curve + w * 0.35f;
			var edgeZ = curve - w * 0.65f + (t > 0.82f ? (t - 0.82f) / 0.18f * w * 0.5f : 0f);   // the point rises to the spine
			var th = thick * (1f - 0.6f * t);
			spineL[i] = new Vector3( -th, y, spineZ );
			spineR[i] = new Vector3( th, y, spineZ );
			edge[i] = new Vector3( 0f, y, edgeZ );
		}
		void Tri( Vector3 a, Vector3 b, Vector3 c ) { st.AddVertex( a ); st.AddVertex( b ); st.AddVertex( c ); }
		for ( var i = 0; i < n; i++ )
		{
			Tri( spineR[i], edge[i], edge[i + 1] ); Tri( spineR[i], edge[i + 1], spineR[i + 1] );
			Tri( edge[i], spineL[i], spineL[i + 1] ); Tri( edge[i], spineL[i + 1], edge[i + 1] );
			Tri( spineL[i], spineR[i], spineR[i + 1] ); Tri( spineL[i], spineR[i + 1], spineL[i + 1] );
		}
		Tri( spineL[0], edge[0], spineR[0] );
		st.GenerateNormals();
		return st.Commit();
	}

	/// <summary> Fresh harpoon shells held together (metres), pointing along +Y: one, a pair, or up to four in a block (one a barrel). </summary>
	static Node3D BuildShells( Node parent, string name, int count = 2 )
	{
		var root = new Node3D { Name = name };
		root.SetMeta( "n", count );
		parent.AddChild( root );
		var orange = GunKit.Paint( Orange, 0.45f );
		var brass = GunKit.Paint( Brass, 0.3f, 0.75f );
		for ( var i = 0; i < count; i++ )
		{
			// Side by side in pairs, the second pair stacked behind the first.
			var x = count == 1 ? 0f : (i % 2 == 0 ? -0.01f : 0.01f);
			var z = i < 2 ? 0f : 0.02f;
			Sculpt.Limb( root, new Vector3( x, -0.022f, z ), new Vector3( x, 0.022f, z ), 0.0095f, 0.0095f, orange, "Hull" );
			Sculpt.Limb( root, new Vector3( x, -0.027f, z ), new Vector3( x, -0.019f, z ), 0.0105f, 0.0105f, brass, "Rim" );
		}
		return root;
	}

	// ---- Posing (first person) ----

	readonly record struct Key( float T, Vector3 At, Vector3 Blade, Vector3 Edge );
	static readonly Vector3 RestAt = new( -0.26f, -0.25f, -0.44f ), RestBlade = new( 0.42f, 0.82f, -0.42f ), RestEdge = new( 0.4f, 0.1f, -1f );
	static readonly Vector3 AwayAt = new( -0.32f, -0.85f, -0.3f ), AwayBlade = new( 0.1f, -0.2f, -1f ), AwayEdge = new( 0f, -1f, 0.2f );
	static readonly Key[][] Swings =
	{
		new Key[]   // the swipe: wound up high on the right, across the middle to low on the left
		{
			new( 0f, RestAt, RestBlade, RestEdge ),
			new( 0.07f, new Vector3( 0.14f, 0.02f, -0.42f ), new Vector3( 0.6f, 0.75f, -0.25f ), new Vector3( -0.6f, 0.3f, -0.75f ) ),
			new( 0.15f, new Vector3( -0.18f, -0.08f, -0.52f ), new Vector3( -0.9f, 0.2f, -0.4f ), new Vector3( -0.4f, -0.3f, -0.85f ) ),
			new( 0.22f, new Vector3( -0.38f, -0.22f, -0.4f ), new Vector3( -0.8f, -0.3f, -0.3f ), new Vector3( -0.3f, -0.6f, -0.3f ) ),
			new( HookFx.SwipeTime, RestAt, RestBlade, RestEdge ),
		},
		new Key[]   // the swipe back: from high on the left, across the middle to the right
		{
			new( 0f, RestAt, RestBlade, RestEdge ),
			new( 0.07f, new Vector3( -0.4f, 0.02f, -0.4f ), new Vector3( -0.6f, 0.75f, -0.25f ), new Vector3( 0.6f, 0.3f, -0.75f ) ),
			new( 0.15f, new Vector3( 0.1f, -0.08f, -0.52f ), new Vector3( 0.9f, 0.2f, -0.4f ), new Vector3( 0.4f, -0.3f, -0.85f ) ),
			new( 0.22f, new Vector3( 0.2f, -0.22f, -0.4f ), new Vector3( 0.8f, -0.3f, -0.3f ), new Vector3( 0.3f, -0.6f, -0.3f ) ),
			new( HookFx.SwipeTime, RestAt, RestBlade, RestEdge ),
		},
		new Key[]   // the jab: drawn back, then driven straight out at the crosshair
		{
			new( 0f, RestAt, RestBlade, RestEdge ),
			new( 0.09f, new Vector3( -0.2f, -0.17f, -0.32f ), new Vector3( 0.12f, 0.12f, -1f ), new Vector3( 0f, -1f, 0f ) ),
			new( 0.16f, new Vector3( -0.07f, -0.09f, -0.64f ), new Vector3( 0.1f, 0.06f, -1f ), new Vector3( 0f, -1f, 0f ) ),
			new( 0.27f, new Vector3( -0.08f, -0.1f, -0.6f ), new Vector3( 0.1f, 0.06f, -1f ), new Vector3( 0f, -1f, 0f ) ),
			new( HookFx.JabTime, RestAt, RestBlade, RestEdge ),
		},
	};

	/// <summary> A sword basis: +Y along the blade, -Z toward the edge. </summary>
	public static Basis SwordBasis( Vector3 blade, Vector3 edge )
	{
		var y = blade.Normalized();
		var e = (edge - y * edge.Dot( y )).Normalized();
		if ( e.LengthSquared() < 0.01f ) e = y.Cross( Vector3.Right ).Normalized();
		var z = -e;
		return new Basis( y.Cross( z ), y, z ).Orthonormalized();
	}

	static float Smooth( float x ) { x = MathX.Clamp( x, 0f, 1f ); return x * x * (3f - 2f * x); }

	static (Vector3 At, Basis Rot) Sample( Key[] keys, float t )
	{
		var i = 0;
		while ( i < keys.Length - 2 && t > keys[i + 1].T ) i++;
		var a = keys[i];
		var b = keys[i + 1];
		var u = Smooth( b.T > a.T ? (t - a.T) / (b.T - a.T) : 1f );
		var qa = SwordBasis( a.Blade, a.Edge ).GetRotationQuaternion();
		var qb = SwordBasis( b.Blade, b.Edge ).GetRotationQuaternion();
		return (a.At.Lerp( b.At, u ), new Basis( qa.Slerp( qb, u ) ));
	}

	/// <summary> Where the cutlass hand is in the weapon's swing (view space), whatever the reload is doing. </summary>
	public static (Vector3 At, Basis Rot) SwingPose( PlayerWeapon w )
	{
		if ( w.SwingStep >= 0 ) return Sample( Swings[w.SwingStep], w.SwingClock );
		// A slow idle drift so it reads as held.
		var t = (float)Clock.Now;
		return (RestAt + new Vector3( 0f, MathF.Sin( t * 1.3f ) * 0.006f, 0f ), SwordBasis( RestBlade, RestEdge ));
	}

	/// <summary> How open the barrels are (0 shut, 1 broken open) at a point in the reload. </summary>
	public static float Open( float p ) => p <= 0f ? 0f : p < OpenBy ? Smooth( p / OpenBy ) : p < CloseFrom ? 1f : 1f - Smooth( (p - CloseFrom) / (CloseAt - CloseFrom) );

	/// <summary> Hinges the barrels and shows the heads and shells that are in (first and third person). </summary>
	public static void PoseGun( Node3D root, PlayerWeapon w )
	{
		if ( root.FindChild( "Barrels", true, false ) is not Node3D barrels ) return;
		var p = w.ReloadPhase;
		barrels.Rotation = new Vector3( 0f, MathX.Rad( OpenDegrees * Open( p ) ), 0f );
		var loadedIn = w.IsReloading && p >= InsertAt;
		var spentOut = w.IsReloading && p >= EjectAt && p < InsertAt;
		var charged = w.Whiplashed;
		if ( charged ) PulseCharge();
		// Barrel i holds a harpoon while more than i are left (the last barrel empties first).
		for ( var i = 0; i < Barrels; i++ )
		{
			var full = loadedIn || w.Ammo > i;
			if ( barrels.GetNodeOrNull<Node3D>( $"Head {i}" ) is { } head )
			{
				head.Visible = full;
				if ( head.GetNodeOrNull<Node3D>( $"Charge {i}" ) is { } charge ) charge.Visible = charged;
			}
			if ( barrels.GetNodeOrNull<Node3D>( $"Chamber {i}" ) is { } chamber ) chamber.Visible = !spentOut;
		}
	}

	/// <summary>
	/// The first person pose each frame: the cutlass (or, mid reload, the hand fetching two shells) where `SwordArm` puts
	/// the left hand, and the gun tipped and broken open for the reload.
	/// </summary>
	public static void PoseView( ViewModel vm, PlayerWeapon w, float dt )
	{
		if ( vm.GetChildCount() == 0 || vm.GetChild( 0 ) is not Node3D model ) return;
		PoseGun( model, w );
		var p = w.ReloadPhase;
		var open = Open( p );
		// Tipped muzzle down and turned in so the breech faces the eye while it is open; a kick at the snap shut.
		var tip = w.IsReloading ? Smooth( MathX.Clamp( p / 0.12f, 0f, 1f ) ) * (1f - Smooth( MathX.Clamp( (p - 0.8f) / 0.18f, 0f, 1f ) )) : 0f;
		var snap = w.IsReloading && p > CloseFrom && p < CloseAt + 0.08f ? MathF.Sin( (p - CloseFrom) / (CloseAt + 0.08f - CloseFrom) * MathF.PI ) : 0f;
		// Turned about the breech (where it was at rest), so the gun stays where it is held.
		if ( !w.IsReloading && model.FindChild( "Breech", true, false ) is Node3D rest ) model.SetMeta( "pivot", model.Transform.AffineInverse() * vm.ToLocal( rest.GlobalPosition ) );
		var pivot = model.HasMeta( "pivot" ) ? (Vector3)model.GetMeta( "pivot" ) : Vector3.Zero;
		var turn = Basis.FromEuler( new Vector3( -0.42f * tip + 0.06f * snap, 0.3f * tip, 0.4f * tip ) );
		model.Transform = new Transform3D( turn, pivot - turn * pivot + new Vector3( -0.06f, 0.05f, 0.02f ) * tip );

		var target = vm.GetNodeOrNull<Node3D>( "Sword Target" );
		if ( target is null ) { target = new Node3D { Name = "Sword Target" }; vm.AddChild( target ); }
		var cutlass = vm.GetNodeOrNull<Node3D>( "Hook Cutlass" ) ?? ViewLayered( BuildCutlass( vm, "Hook Cutlass", 1f ) );
		var fist = vm.GetNodeOrNull<Node3D>( "Hook Fist" ) ?? ViewLayered( BuildFist( vm, "Hook Fist", 1f ) );
		// The hand brings as many shells as barrels it fills (up to four, user's ask 12/3).
		var fill = Math.Clamp( Math.Min( Barrels - w.Ammo, w.Reserve ), 1, Barrels );
		var shells = vm.GetNodeOrNull<Node3D>( "Hand Shells" );
		if ( w.IsReloading && shells is not null && (int)shells.GetMeta( "n", 2 ) != fill && !shells.Visible ) { vm.RemoveChild( shells ); shells.QueueFree(); shells = null; }
		shells ??= ViewLayered( BuildShells( vm, "Hand Shells", fill ) );
		var (at, rot) = SwingPose( w );
		var showSword = true;
		var showShells = false;
		if ( w.IsReloading )
		{
			// Sword down and away, the hand back up with two shells, in at the breech, away again, the sword back.
			var away = (AwayAt, SwordBasis( AwayBlade, AwayEdge ));
			var breech = model.FindChild( "Breech", true, false ) is Node3D b ? vm.ToLocal( b.GlobalPosition ) : RestAt;
			var barrelDir = model.FindChild( "Barrels", true, false ) is Node3D bar ? (vm.GlobalBasis.Inverse() * (bar.GlobalBasis * Vector3.Right)).Normalized() : Vector3.Forward;
			var feed = SwordBasis( barrelDir, Vector3.Down );
			Vector3 A( float from, float to, Vector3 x, Vector3 y ) => x.Lerp( y, Smooth( (p - from) / (to - from) ) );
			Basis R( float from, float to, Basis x, Basis y ) => new( x.GetRotationQuaternion().Slerp( y.GetRotationQuaternion(), Smooth( (p - from) / (to - from) ) ) );
			var behind = breech - barrelDir * 0.07f + new Vector3( 0f, 0.015f, 0f );
			var pushed = breech - barrelDir * 0.035f;
			if ( p < 0.18f ) { at = A( 0f, 0.18f, at, away.AwayAt ); rot = R( 0f, 0.18f, rot, away.Item2 ); showSword = p < 0.14f; }
			else if ( p < 0.42f ) { at = away.AwayAt; rot = away.Item2; showSword = false; showShells = p > 0.3f; }
			else if ( p < 0.6f ) { at = A( 0.42f, 0.6f, away.AwayAt, behind ); rot = R( 0.42f, 0.6f, away.Item2, feed ); showSword = false; showShells = true; }
			else if ( p < InsertAt ) { at = A( 0.6f, InsertAt, behind, pushed ); rot = feed; showSword = false; showShells = true; }
			else if ( p < 0.82f ) { at = A( InsertAt, 0.82f, pushed, away.AwayAt ); rot = R( InsertAt, 0.82f, feed, away.Item2 ); showSword = false; }
			else { at = A( 0.82f, 1f, away.AwayAt, RestAt ); rot = R( 0.82f, 1f, away.Item2, SwordBasis( RestBlade, RestEdge ) ); showSword = p > 0.86f; }
		}
		target.Transform = new Transform3D( rot, at );
		cutlass.Visible = showSword;
		shells.Visible = showShells;
		fist.Visible = showSword || showShells;
		// Spent shells flying out.
		foreach ( var node in vm.GetChildren() )
			if ( node is Node3D { Name: var n } spent && ((string)n).StartsWith( "Spent" ) )
			{
				var v = (Vector3)spent.GetMeta( "v" );
				v += Vector3.Down * 3f * dt;
				spent.SetMeta( "v", v );
				spent.Position += v * dt;
				spent.Rotation += new Vector3( 9f, 4f, 0f ) * dt;
				if ( spent.Position.Y < -0.9f ) spent.QueueFree();
			}
	}

	/// <summary> The spent shells (one a fired barrel, up to four, user's ask 12/3) kicked up and back out of the open breech, tumbling. </summary>
	public static void EjectShells( ViewModel vm, int count )
	{
		if ( vm.GetChildCount() == 0 || vm.GetChild( 0 ) is not Node3D model || model.FindChild( "Breech", true, false ) is not Node3D breech ) return;
		var at = vm.ToLocal( breech.GlobalPosition );
		count = Math.Clamp( count, 1, Barrels );
		for ( var i = 0; i < count; i++ )
		{
			var shell = ViewLayered( BuildShells( vm, $"Spent {i}", 1 ) );
			var side = (i % 2) - 0.5f;
			shell.Position = at + new Vector3( side * 0.02f, 0.02f, (i / 2) * 0.02f );
			shell.SetMeta( "v", new Vector3( side * 0.35f + 0.15f + Rng.Float( -0.06f, 0.06f ), 1.2f + 0.15f * i + Rng.Float( 0f, 0.15f ), 0.45f + Rng.Float( -0.1f, 0.1f ) ) );
		}
	}

	static Node3D ViewLayered( Node3D root )
	{
		foreach ( var mesh in root.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
		{
			mesh.Layers = ViewModel.ViewLayer;
			mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		}
		return root;
	}
}

/// <summary>
/// Bends the rig's left arm (upper_L, lower_L, hand_L) to the view model's "Sword Target" after the animation has posed
/// it, then puts the cutlass (and, mid reload, the hand's two shells) in the fist where the wrist really got to, turned
/// as the target says. Without it the left hand would stay on the gun's fore-end.
/// </summary>
public partial class SwordArm : SkeletonModifier3D
{
	/// <summary> From the wrist to the middle of the grip, in the target's (the sword's) own frame. </summary>
	public static Vector3 GripOffset = new( 0.0f, 0.0f, 0.045f );
	int upper = -1, lower = -1, hand = -1;
	ViewModel vm;

	public override void _ProcessModificationWithDelta( double delta )
	{
		var skeleton = GetSkeleton();
		if ( skeleton is null ) return;
		if ( upper < 0 ) { upper = skeleton.FindBone( "upper_L" ); lower = skeleton.FindBone( "lower_L" ); hand = skeleton.FindBone( "hand_L" ); }
		if ( upper < 0 || lower < 0 || hand < 0 ) return;
		vm ??= FindViewModel();
		if ( vm?.GetNodeOrNull<Node3D>( "Sword Target" ) is not { } target ) return;
		var toSkeleton = skeleton.GlobalTransform.AffineInverse();
		var goal = target.GlobalTransform;
		var wristGoal = goal * -GripOffset;
		var pole = (toSkeleton.Basis * (vm.GlobalBasis * new Vector3( -1f, -1.1f, 0.4f ))).Normalized();
		if ( !ShieldArm.ReachTo( skeleton, upper, lower, hand, toSkeleton * wristGoal, pole, out var wrist, out _ ) ) return;
		// The rig's hand is shaped for a fore-end (open): the cutlass brings its own closed fist.
		skeleton.SetBonePoseScale( hand, Vector3.One * 0.001f );
		var reached = skeleton.GlobalTransform * wrist;
		var held = new Transform3D( goal.Basis, reached + goal.Basis * GripOffset );
		if ( vm.GetNodeOrNull<Node3D>( "Hook Cutlass" ) is { } cutlass ) cutlass.GlobalTransform = held;
		if ( vm.GetNodeOrNull<Node3D>( "Hand Shells" ) is { } shells ) shells.GlobalTransform = held.TranslatedLocal( new Vector3( 0f, 0.045f, -0.01f ) );
		if ( vm.GetNodeOrNull<Node3D>( "Hook Fist" ) is { } fist ) fist.GlobalTransform = held;
	}

	ViewModel FindViewModel()
	{
		for ( Node n = this; n is not null; n = n.GetParent() ) if ( n is ViewModel found ) return found;
		return null;
	}
}
