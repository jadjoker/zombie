using Godot;

/// <summary>
/// The Kraken-Bot's Octopus Gun (slot 1, issue #52). Left hold: Grip (user's ask 12/5, replaced the Swat): the tentacle
/// shoots out to the mob nearest the crosshair (auto aim), wraps it like the squeeze (no crush) and holds it up while a
/// power bar under the crosshair runs green to red and back; letting go slams it into the floor, harder the fuller the
/// bar. One mob at a time; bosses and heavy mobs can't be held. Right click: Eruption,
/// a stake lobbed onto the sea bed that bursts into tentacles a beat later and launches the mobs round it. With Squeezin'
/// (the Brawler capstone; nothing is squeezed before it) the tentacles wrap and crush those mobs instead, then fling
/// them out (`KrakenSqueeze`; user's ask 12/4: no more holding right click). The Anchor Flail is in KrakenAnchor.cs.
/// </summary>
public partial class PlayerWeapon
{
	public bool OctoGun, Anchor;
	float swatClock = 99f;
	bool rightWasDown;
	KrakenTentacle swatArm;
	readonly List<(Creature C, float A, Vector3 Part)> sweepHits = new();
	Godot.Collections.Array<Rid> krakenExclude;
	/// <summary> Tests: right click held as if pressed (true) or let go (false); null leaves the real button. </summary>
	public bool? TestRight;
	/// <summary> The drum's turn (the model turns a notch with each stake). </summary>
	public float DrumTurn { get; private set; }
	/// <summary> -1 to 1 across the swat's lash (0 at rest), and 0 to 1 coiled back in its wind-up. </summary>
	public float SwatLash { get; private set; }
	public float SwatWind { get; private set; }
	/// <summary> Swinging (a swat or the anchor), for Anchored and the third person twist. </summary>
	public bool KrakenSwinging => OctoGun ? gripStage != GripStage.None : Anchor && anchorClock < AnchorCooldownNow * 0.8f;
	/// <summary> The third person body's twist into the swing (degrees). </summary>
	public float KrakenTwist { get; private set; }

	public static PlayerWeapon OctopusGun( int slot = 1 ) => new()
	{
		Name = "OctopusGun", DisplayName = "Octopus Gun", Slot = slot, ModelName = "octogun", OctoGun = true,
		Damage = KrakenFx.GripMax, FireRate = 1f, Range = KrakenFx.GripRange,
		MagazineSize = 3, StartingReserve = 36 /* the grip and the stakes share 3/36 (user's ask 12/5) */, ReloadTime = KrakenFx.StakeReload, Automatic = true,
		MuzzleFlashScale = 0f, ShakePerShot = 0.1f, FovKickPerShot = 0f,
	};

	float EruptRadiusNow => KrakenFx.EruptRadius + KrakenFx.DeepRootsPer * Skill( SkillId.DeepRoots );

	/// <summary> The robot's eye (in third person too: the camera sits well behind it) and the crosshair's line. </summary>
	Vector3 KEye => controller.ThirdPerson || controller.IsRemote ? controller.EyeTransform.Origin : controller.Camera?.GlobalPosition ?? controller.EyeTransform.Origin;
	Vector3 KAim => !controller.IsRemote && controller.Camera is { } cam ? -cam.GlobalBasis.Z : controller.EyeAngles.Forward;

	/// <summary> Where the gun's mouth is in the view being drawn (first person model, the one in the hands, or the eye). </summary>
	Vector3 KMuzzle()
	{
		if ( ViewModel is not null && ViewModel.Visible ) return ViewModel.Muzzle().Origin;
		if ( controller.SeenFromOutside && controller.GetNodeOrNull<PlayerRig>( "PlayerRig" )?.WorldMuzzle() is { } held ) return held.Origin;
		return KEye + KAim * 0.5f + Vector3.Down * 0.25f;
	}

	void UpdateKraken( float dt, bool free )
	{
		if ( OctoGun ) UpdateOctoGun( dt, free );
		else UpdateAnchor( dt, free );
		// Move speed: a touch slower while the anchor swings (the movement kit owns the base speeds).
		var swing = Anchor ? AnchorSwingSlow( dt ) : 1f;
		if ( movement is not null ) { controller.WalkSpeed = movement.MoveSpeed * swing; controller.RunSpeed = movement.SprintSpeed * swing; }
		Anchored();
		if ( ViewModel is not null ) KrakenModels.Pose( this, ViewModel );
	}

	/// <summary> Put away, dead or dropped: the squeeze lets go, the tentacle and anchor are hidden, a cast anchor is home. </summary>
	void KrakenOff()
	{
		anchorHeld = -1f;
		rightWasDown = false;
		swatClock = anchorClock = 99f;
		GripOff();
		anchorHitting = false;
		if ( castLeg != 0 ) { castLeg = 0; castCooldown = KrakenFx.CastCooldown; }
		KrakenTwist = 0f;
		SwatLash = SwatWind = 0f;
		if ( swatArm is not null && IsInstanceValid( swatArm ) ) swatArm.Hide();
		if ( flail is not null && IsInstanceValid( flail ) ) flail.Hide();
	}

	/// <summary> Dropped (another robot was picked): the tentacle and anchor go too (they hang off the robot, not the gun). </summary>
	void KrakenFree()
	{
		GripOff();
		if ( swatArm is not null && IsInstanceValid( swatArm ) ) swatArm.QueueFree();
		if ( flail is not null && IsInstanceValid( flail ) ) flail.QueueFree();
		swatArm = null;
		flail = null;
	}

	/// <summary> Anchored (Abyss tree): while swinging, part of each hit is turned away. </summary>
	void Anchored()
	{
		var n = Skill( SkillId.Anchored );
		if ( n <= 0 || !KrakenSwinging || PlayerPerks.Of( controller ) is not { } perks ) return;
		perks.Guard = MathF.Max( perks.Guard * (Clock.Now < perks.GuardUntil ? 1f : 0f), KrakenFx.AnchoredPer * n );
		perks.GuardUntil = Math.Max( perks.GuardUntil, Clock.Now + 0.1 );
	}

	void UpdateOctoGun( float dt, bool free )
	{
		if ( controller.In.JustPressed( "reload" ) && Ammo < MagazineSize ) StartReload();
		DrumTurn = MathX.Lerp( DrumTurn, MathF.Round( DrumTurn / (MathF.Tau / 3f) ) * (MathF.Tau / 3f), 1f - MathF.Exp( -10f * dt ) );
		UpdateGrip( dt, free );
		UpdateRight( free );
	}

	// ---- Grip (left hold, user's ask 12/5; replaced the Swat) ----

	enum GripStage { None, Reach, Hold, Back }
	GripStage gripStage;
	Creature gripTarget;
	KrakenSqueeze grip;
	float gripClock, gripReach, gripHeld, gripCooldown, gripRetry;
	bool gripLetGo, leftWasDown;
	Vector3 gripTip, gripFloor, gripHoldAt;
	float gripStartUp;   // how high over the floor the mob was when caught: the lift starts there
	/// <summary> Tests: left click held (true) or let go (false); null leaves the real button. </summary>
	public bool? TestLeft;
	bool LeftDown => TestLeft ?? controller.In.Pressed( "attack1" );
	/// <summary> A mob is held now (the HUD's power bar shows). </summary>
	public bool GripHolding => gripStage == GripStage.Hold && grip is not null && IsInstanceValid( grip );
	/// <summary> The power bar, 0 (green) to 1 (red): up and back down again while held (`GripCycle` each way). </summary>
	public float GripPower => GripHolding ? PowerAt( gripHeld ) : 0f;
	/// <summary> Tests: the power the last slam was let go at, and the mob held now. </summary>
	public float LastGripPower { get; private set; }
	public Creature GripVictim => GripHolding ? gripTarget : null;
	float GripRangeNow => KrakenFx.GripRange + KrakenFx.LongReachPer * Skill( SkillId.LongReach );

	static float PowerAt( float held )
	{
		var p = held / KrakenFx.GripCycle % 2f;
		return p <= 1f ? p : 2f - p;
	}

	void UpdateGrip( float dt, bool free )
	{
		swatArm ??= KrakenTentacle.Make( controller, "Swat Arm" );
		gripCooldown -= dt;
		gripRetry -= dt;
		var down = free && LeftDown;
		var pressed = down && !leftWasDown;
		leftWasDown = down;
		swatClock = gripStage == GripStage.None ? swatClock + dt : 0f;
		switch ( gripStage )
		{
			case GripStage.None:
				if ( down && gripCooldown <= 0f && gripRetry <= 0f ) TryGrip( pressed );
				break;
			case GripStage.Reach:
				if ( !down ) gripLetGo = true;
				Reaching( dt );
				break;
			case GripStage.Hold:
				Holding( dt, down );
				break;
			case GripStage.Back:
				Retracting( dt );
				break;
		}
		KrakenTwist = MathX.Lerp( KrakenTwist, gripStage == GripStage.Hold ? -10f + 14f * GripPower : 0f, 1f - MathF.Exp( -10f * dt ) );
		if ( DevFlags.HideWeapon ) { swatArm.Hide(); return; }
		if ( gripStage == GripStage.None ) IdleArm();
	}

	/// <summary>
	/// The auto aim: the mob nearest the crosshair inside `GripCone` and range that can be thrown (the Whiplash's list,
	/// not a school, not one in the air or on another line), in sight. A press with nothing there lashes at thin air.
	/// </summary>
	void TryGrip( bool pressed )
	{
		// One round a grab, from the same 3/36 as the stakes (user's ask 12/5).
		if ( IsReloading ) return;
		if ( Ammo <= 0 && !InfiniteAmmo )
		{
			if ( Reserve > 0 ) StartReload();
			else if ( pressed ) Sfx.Play2D( "dry_fire", 0.5f );
			return;
		}
		var eye = KEye;
		var aim = KAim;
		var range = GripRangeNow;
		krakenExclude ??= new Godot.Collections.Array<Rid> { controller.GetRid() };
		Creature best = null;
		var bestScore = float.MaxValue;
		var bestPart = Vector3.Zero;
		foreach ( var c in Creature.Everyone )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || c is FishSwarm || !KrakenFx.Launchable( c ) ) continue;
			if ( c.Grabbed || KrakenFlight.Airborne( c ) || KrakenSqueeze.Of( c ) is not null ) continue;
			var part = SkillFx.NearestPart( c, eye + aim * MathF.Min( range, eye.DistanceTo( c.GlobalPosition ) ) );
			var to = part - eye;
			var d = to.Length();
			if ( d > range || d < 0.01f ) continue;
			var angle = MathX.Deg( MathF.Acos( MathX.Clamp( to.Normalized().Dot( aim ), -1f, 1f ) ) );
			if ( angle > KrakenFx.GripCone && d > 1.5f ) continue;
			var score = angle + d * 0.4f;
			if ( score >= bestScore ) continue;
			var wall = Trace.Ray( controller, eye, part, Layers.World, krakenExclude );
			if ( wall.Hit && wall.Distance < d - 0.4f ) continue;
			best = c;
			bestScore = score;
			bestPart = part;
		}
		if ( best is null )
		{
			gripRetry = KrakenFx.GripRetry;
			if ( !pressed ) return;
			// Nothing to grab: the tentacle lashes out at the crosshair and comes back.
			var tr = Trace.Ray( controller, eye, eye + aim * range * 0.6f, Layers.World, krakenExclude );
			gripTip = tr.Hit ? tr.HitPosition : eye + aim * range * 0.6f;
			gripTarget = null;
			gripStage = GripStage.Back;
			gripClock = 0f;
			gripCooldown = KrakenFx.GripCooldown;
			Sfx.Play2D( "kraken_swing", 0.6f, Rng.Float( 1f, 1.15f ), Sfx.GunBus );
			return;
		}
		if ( !InfiniteAmmo ) Ammo--;
		gripTarget = best;
		gripStage = GripStage.Reach;
		gripClock = 0f;
		gripLetGo = false;
		gripReach = MathF.Max( 0.08f, KEye.DistanceTo( bestPart ) / KrakenFx.GripReachSpeed );
		gripTip = KMuzzle();
		TimeSinceShot = 0f;
		KrakenFx.Grips++;
		Sfx.Play2D( "kraken_swing", 0.75f, Rng.Float( 0.92f, 1.08f ), Sfx.GunBus );
	}

	bool GripTargetGood => gripTarget is not null && IsInstanceValid( gripTarget ) && !gripTarget.IsDead;

	/// <summary> The tentacle shoots out to the mob (`GripReachSpeed`), then wraps it (the squeeze's coil, no crush). </summary>
	void Reaching( float dt )
	{
		gripClock += dt;
		if ( !GripTargetGood || KrakenFlight.Airborne( gripTarget ) || KrakenSqueeze.Of( gripTarget ) is not null ) { Retract(); return; }
		var hand = KMuzzle();
		var at = SkillFx.NearestPart( gripTarget, gripTarget.GlobalPosition + Vector3.Up * 0.5f );
		var s = MathX.Clamp( gripClock / gripReach, 0f, 1f );
		gripTip = hand.Lerp( at, s * s * (3f - 2f * s) );
		var bow = hand.Lerp( gripTip, 0.5f ) + Vector3.Up * 0.25f * hand.DistanceTo( gripTip ) * 0.2f;
		swatArm.Curve( hand, bow, gripTip, 0.11f, 0.035f, 0.08f );
		if ( s < 1f ) return;
		grip = KrakenSqueeze.Hold( this, controller, gripTarget );
		if ( grip is null ) { Retract(); return; }
		swatArm.Hide();
		gripStage = GripStage.Hold;
		gripHeld = 0f;
		gripFloor = KrakenFx.Ground( controller, gripTarget.GlobalPosition );
		gripHoldAt = gripTarget.GlobalPosition;
		gripStartUp = MathF.Max( 0f, gripTarget.GlobalPosition.Y - gripFloor.Y );
		KrakenFx.Grabs++;
		Sfx.Play( "kraken_squeeze", at, 0.7f, Rng.Float( 1.05f, 1.15f ) );
		juice?.Shake( 0.12f );
		Controls.Rumble( 0.2f );
		MarkHit();
	}

	/// <summary>
	/// Held where it was caught and lifted from that height, dragged along if the robot walks off, while the power bar
	/// runs; letting go (or `GripMaxHold`) slams it. A quick click grabs and slams at once, at the bar's bottom.
	/// </summary>
	void Holding( float dt, bool down )
	{
		if ( grip is null || !IsInstanceValid( grip ) || grip.IsQueuedForDeletion() || !GripTargetGood ) { grip = null; Retract(); return; }
		gripHeld += dt;
		grip.From = KMuzzle();
		// Up from where it was caught (user's ask 12/8: not from a set height), higher as the bar fills toward red (the mob
		// and its coil rise with the bar), kept under any roof and within reach of the robot.
		var up = gripStartUp + KrakenFx.GripRaise * GripPower;
		var roof = Trace.Ray( controller, gripFloor + Vector3.Up * 0.5f, gripFloor + Vector3.Up * (up + 2f), Layers.World );
		if ( roof.Hit ) up = MathF.Max( MathF.Min( gripStartUp, 0.5f ), MathF.Min( up, roof.HitPosition.Y - gripFloor.Y - 2f ) );
		var lift = gripFloor + Vector3.Up * up;
		var flat = (lift - KEye).Flat();
		var most = GripRangeNow;
		if ( flat.Length() > most ) lift -= flat.SafeNormal() * (flat.Length() - most);
		gripHoldAt = gripHoldAt.Lerp( lift, 1f - MathF.Exp( -8f * dt ) );
		gripFloor = gripFloor with { X = gripHoldAt.X, Z = gripHoldAt.Z };
		grip.HoldAt( gripHoldAt );
		if ( !gripTarget.Puppet ) KrakenFx.Daze( gripTarget, 0.3f );
		if ( !down || gripLetGo || gripHeld >= KrakenFx.GripMaxHold ) Slam();
	}

	/// <summary> Let go: thrown down onto the floor, hurt by how full the bar was (`GripMin` at green to the full damage at red). </summary>
	void Slam()
	{
		var c = gripTarget;
		var power = GripPower;
		LastGripPower = power;
		grip?.Let();
		grip = null;
		gripStage = GripStage.Back;
		gripClock = 0f;
		gripCooldown = KrakenFx.GripCooldown;
		TimeSinceShot = 0f;
		ReloadIfEmpty();
		if ( !GripTargetGood ) return;
		var part = SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up * 0.4f );
		gripTip = part;
		var share = MathX.Lerp( KrakenFx.GripMin / KrakenFx.GripMax, 1f, power );
		var bonus = KrakenFx.Bonus( 1f + KrakenFx.HeavyArmPer * Skill( SkillId.HeavyArm ) );
		var damage = CurrentDamage * share * bonus;
		var ahead = KAim.Flat().SafeNormal() * KrakenFx.SlamSkid * (1f + KrakenFx.BowlingKnockPer * Skill( SkillId.BowlingAlley ));
		var down = Vector3.Down * KrakenFx.GripSlamSpeed * (0.7f + 0.3f * power) + ahead;
		// A slam that would kill: smashed into the floor first, the blow (and the burst) lands there (user's ask: it
		// exploded up in the air where it was held).
		if ( c.Health is { } h && damage * 1.5f >= h.Current && KrakenFlight.Launch( controller, this, c, down ) is { } fall )
		{
			KrakenFx.Slams++;
			fall.Smash( damage, dead => { if ( dead ) { KrakenFlight.SmashKills++; MarkKill(); } else MarkHit(); } );
			Sfx.Play( "kraken_swat", part, 0.7f + 0.4f * power, Rng.Float( 0.95f, 1.05f ) - 0.15f * power );
			juice?.Shake( 0.15f + 0.3f * power );
			Controls.Rumble( 0.25f + 0.35f * power );
			return;
		}
		SkillFx.HitPart( c, damage, part + Vector3.Up * 0.3f, controller );
		Fx.ImpactFlesh( part, Vector3.Up, new Color( 0.9f, 0.3f, 0.2f ) );
		Sfx.Play( "kraken_swat", part, 0.7f + 0.4f * power, Rng.Float( 0.95f, 1.05f ) - 0.15f * power );
		juice?.Shake( 0.15f + 0.3f * power );
		juice?.KickFov( 1.5f + 2f * power );
		Controls.Rumble( 0.25f + 0.35f * power );
		KrakenFx.HitStop( controller, 0.02f + 0.04f * power );
		if ( power >= KrakenFx.GripRed ) PinballPopup.Show( part + Vector3.Up * 0.7f, "SLAM!", new Color( 1f, 0.3f, 0.2f ), 1f );
		if ( c.IsDead ) { MarkKill(); return; }
		MarkHit();
		KrakenFx.Slams++;
		// Bowling Alley: it skids on farther along the floor, bowling over what it hits (harder, in KrakenFlight.Bowl).
		KrakenFlight.Launch( controller, this, c, down );
	}

	void Retract()
	{
		ReloadIfEmpty();
		gripStage = GripStage.Back;
		gripClock = 0f;
		gripCooldown = KrakenFx.GripCooldown * 0.5f;
	}

	void ReloadIfEmpty() { if ( Ammo <= 0 && Reserve > 0 && !InfiniteAmmo && !IsReloading ) StartReload(); }

	/// <summary> The tentacle springs back into the gun from where it last was. </summary>
	void Retracting( float dt )
	{
		gripClock += dt;
		var s = MathX.Clamp( gripClock / KrakenFx.GripBack, 0f, 1f );
		if ( s >= 1f ) { gripStage = GripStage.None; gripTarget = null; return; }
		var hand = KMuzzle();
		var tip = gripTip.Lerp( hand, s * s );
		swatArm.Curve( hand, hand.Lerp( tip, 0.5f ) + Vector3.Down * 0.2f * (1f - s), tip, 0.11f, 0.035f, 0.1f );
	}

	/// <summary> Put away or dropped: what is held is let go where it is. </summary>
	void GripOff()
	{
		grip?.Let();
		grip = null;
		gripTarget = null;
		gripStage = GripStage.None;
		leftWasDown = false;
	}

	/// <summary>
	/// The tentacle at rest (user's ask, #54: one live tentacle instead of the model's curled ones): out of the gun's mouth,
	/// writhing and curling slowly, seen in both views (it is drawn in the world from the muzzle of the view being drawn).
	/// </summary>
	void IdleArm()
	{
		// Hidden with the first person gun (a melee swing, the free camera).
		if ( !controller.SeenFromOutside && !controller.IsRemote && ViewModel is { Visible: false } ) { swatArm.Hide(); return; }
		var hand = KMuzzle();
		var aim = KAim;
		var right = aim.Cross( Vector3.Up ).SafeNormal();
		if ( right == Vector3.Zero ) right = Vector3.Right;
		var now = (float)Clock.Now;
		var curl = 0.5f + 0.5f * MathF.Sin( now * 1.3f );
		var tip = hand + aim * (0.42f + 0.1f * MathF.Sin( now * 1.7f )) + right * 0.12f * MathF.Sin( now * 2.1f ) + Vector3.Up * (0.05f + 0.16f * curl);
		var bow = hand + aim * 0.3f + right * 0.08f * MathF.Cos( now * 1.5f ) + Vector3.Down * (0.06f + 0.04f * curl);
		swatArm.Curve( hand, bow, tip, 0.055f, 0.018f, 0.025f );
	}

	/// <summary> The aim turned round the up axis (and kept level-ish) by `degrees`. </summary>
	static Vector3 Sweep( Vector3 aim, float degrees )
	{
		var up = Vector3.Up;
		return aim.Rotated( up, MathX.Rad( degrees ) ).Normalized();
	}

	// ---- Right click: Eruption (with Squeezin' its tentacles wrap what's in the circle, KrakenSqueeze) ----

	bool RightPressed => TestRight ?? controller.In.Pressed( "attack2" );

	void UpdateRight( bool free )
	{
		var down = free && RightPressed;
		if ( down && !rightWasDown ) FireStake();
		rightWasDown = down;
	}

	/// <summary> A stake as if right clicked (and the testing hook). </summary>
	public void FireStake()
	{
		if ( IsReloading ) return;
		if ( Ammo <= 0 && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); else Sfx.Play2D( "dry_fire", 0.5f ); return; }
		if ( !InfiniteAmmo ) Ammo--;
		TimeSinceShot = 0f;
		DrumTurn += MathF.Tau / 3f;
		var radius = EruptRadiusNow;
		var damage = KrakenFx.EruptDamage * ShotScale * (1f + KrakenFx.HeavyStakesPer * Skill( SkillId.HeavyStakes ));
		var aim = KAim;
		var from = KMuzzle();
		KrakenEruption.Fire( this, controller, from, aim * KrakenFx.StakeSpeed + Vector3.Up * 2.2f, damage, radius );
		Sfx.Play2D( "kraken_stake", 0.8f, Rng.Float( 0.94f, 1.06f ), Sfx.GunBus );
		juice?.Shake( 0.18f );
		juice?.KickFov( 3f );
		for ( var i = 0; i < 6; i++ ) WaterBubble.Create( from + Rng.InSphere( 0.12f ), Rng.Float( 0.5f, 1f ), 0f, Rng.Float( 0.3f, 0.6f ) );
		if ( Ammo <= 0 && Reserve > 0 && !InfiniteAmmo ) StartReload();
	}

	/// <summary> Tests: the mobs this robot's tentacles are squeezing now. </summary>
	public int Squeezing => KrakenSqueeze.HeldBy( controller );
}
