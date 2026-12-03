using Godot;

/// <summary>
/// The Kraken-Bot's Octopus Gun (slot 1, issue #52). Left click: Swat, a tentacle lashing across a short arc in front;
/// each mob is hit as the tentacle reaches it (not before, not through thin air), knocked flying (small and mid ones),
/// bowling over what it lands on; a mob in the air is spiked down into the crowd for half again. Right click: Eruption,
/// a stake lobbed onto the sea bed that bursts into tentacles a beat later and launches the mobs round it. With Squeeze
/// (the Brawler tree's row 3) a tap still fires a stake and holding right click on a mob close by wraps it instead
/// (rule 1). The Anchor Flail is in KrakenAnchor.cs.
/// </summary>
public partial class PlayerWeapon
{
	public bool OctoGun, Anchor;
	float swatClock = 99f, rightHeld = -1f, squeezeCooldown, eruptCount;
	int swatSide = 1;
	bool swatHitting, rightUsed;
	readonly HashSet<Creature> swatHit = new();
	KrakenTentacle swatArm;
	readonly List<KrakenSqueeze> squeezes = new();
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
	public bool KrakenSwinging => OctoGun ? swatClock < KrakenFx.SwatCooldown * 0.8f : Anchor && anchorClock < AnchorCooldownNow * 0.8f;
	/// <summary> The third person body's twist into the swing (degrees). </summary>
	public float KrakenTwist { get; private set; }

	public static PlayerWeapon OctopusGun( int slot = 1 ) => new()
	{
		Name = "OctopusGun", DisplayName = "Octopus Gun", Slot = slot, ModelName = "octogun", OctoGun = true,
		Damage = KrakenFx.SwatDamage, FireRate = 1f / KrakenFx.SwatCooldown, Range = KrakenFx.SwatReach,
		MagazineSize = KrakenFx.Stakes, StartingReserve = 36, ReloadTime = KrakenFx.StakeReload, Automatic = true,
		MuzzleFlashScale = 0f, ShakePerShot = 0.1f, FovKickPerShot = 0f,
	};

	float SwatReachNow => KrakenFx.SwatReach + KrakenFx.LongReachPer * Skill( SkillId.LongReach );
	float SwatArcNow => KrakenFx.SwatArc + KrakenFx.LongReachArcPer * Skill( SkillId.LongReach );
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
		Anchored();
		if ( ViewModel is not null ) KrakenModels.Pose( this, ViewModel );
	}

	/// <summary> Put away, dead or dropped: the squeeze lets go, the tentacle and anchor are hidden, a cast anchor is home. </summary>
	void KrakenOff()
	{
		if ( squeezes.Count > 0 ) EndSqueeze();
		rightHeld = anchorHeld = -1f;
		rightUsed = false;
		swatClock = anchorClock = 99f;
		swatHitting = anchorHitting = false;
		if ( castLeg != 0 ) { castLeg = 0; castCooldown = KrakenFx.CastCooldown; }
		KrakenTwist = 0f;
		SwatLash = SwatWind = 0f;
		if ( swatArm is not null && IsInstanceValid( swatArm ) ) swatArm.Hide();
		if ( flail is not null && IsInstanceValid( flail ) ) flail.Hide();
	}

	/// <summary> Dropped (another robot was picked): the tentacle and anchor go too (they hang off the robot, not the gun). </summary>
	void KrakenFree()
	{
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
		swatClock += dt;
		squeezeCooldown -= dt;
		DrumTurn = MathX.Lerp( DrumTurn, MathF.Round( DrumTurn / (MathF.Tau / 3f) ) * (MathF.Tau / 3f), 1f - MathF.Exp( -10f * dt ) );
		if ( free && controller.In.Pressed( "attack1" ) && swatClock >= KrakenFx.SwatCooldown && squeezes.Count == 0 ) StartSwat();
		UpdateSwat( dt );
		UpdateRight( dt, free );
		UpdateSqueeze( dt );
	}

	// ---- Swat ----

	/// <summary> A swat as if clicked (and the testing hook). </summary>
	public void StartSwat()
	{
		swatClock = 0f;
		swatSide = -swatSide;
		swatHit.Clear();
		swatHitting = true;
		TimeSinceShot = 0f;
		KrakenFx.Swats++;
		Sfx.Play2D( "kraken_swing", 0.75f, Rng.Float( 0.92f, 1.08f ), Sfx.GunBus );
	}

	/// <summary>
	/// The lash: coiled back on one side through the wind-up, then the tip sweeps the arc in `SwatStrike`; every mob the
	/// sweep passes this frame is hit, in the order the tip reaches them. The tentacle is drawn out to where the tip is.
	/// </summary>
	void UpdateSwat( float dt )
	{
		swatArm ??= KrakenTentacle.Make( controller, "Swat Arm" );
		var half = SwatArcNow * 0.5f;
		var t = swatClock;
		var wind = KrakenFx.SwatWindUp;
		var strike = KrakenFx.SwatStrike;
		var end = wind + strike;
		SwatWind = t < wind ? t / wind : 0f;
		SwatLash = t < wind ? swatSide * SwatWind : t < end ? swatSide * (1f - 2f * (t - wind) / strike) : t < KrakenFx.SwatCooldown ? -swatSide * (1f - (t - end) / (KrakenFx.SwatCooldown - end)) : 0f;
		KrakenTwist = SwatLash * -22f;
		if ( DevFlags.HideWeapon || squeezes.Count > 0 ) { swatArm.Hide(); return; }
		if ( t >= KrakenFx.SwatCooldown ) { IdleArm(); return; }
		var eye = KEye;
		var aim = KAim;
		var reach = SwatReachNow;
		var hand = KMuzzle();
		// The sweep's angle now (degrees round the aim, + to the left), and where it was last frame.
		float AngleAt( float time ) => time < wind ? swatSide * half * (1.15f) : time < end ? swatSide * half * (1f - 2f * (time - wind) / strike) : -swatSide * half;
		var angle = AngleAt( t );
		var dir = Sweep( aim, angle );
		var tipReach = t < wind ? reach * 0.35f : t < end ? reach : MathX.Lerp( reach, 0.3f, (t - end) / (KrakenFx.SwatCooldown - end) );
		var tip = eye + dir * tipReach + Vector3.Down * 0.2f;
		var behind = Sweep( aim, angle + swatSide * 35f );
		swatArm.Curve( hand, hand.Lerp( tip, 0.5f ) + behind * tipReach * 0.25f, tip, 0.11f, 0.035f, 0.06f );
		if ( swatHitting && t >= wind )
		{
			var before = AngleAt( MathF.Max( wind, t - dt ) );
			var now = AngleAt( MathF.Min( t, end ) );
			ArcSweep( eye, aim, reach, before, now, swatSide, SwatArcNow, swatHit, SwatHit );
			if ( t >= end ) swatHitting = false;
		}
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

	/// <summary> The mobs a sweep's tip passed between two angles (the swat's, the anchor's), in the order it reached them. </summary>
	void ArcSweep( Vector3 eye, Vector3 aim, float reach, float fromAngle, float toAngle, int side, float arc, HashSet<Creature> done, Action<Creature, Vector3, Vector3, float> onHit )
	{
		var lo = MathF.Min( fromAngle, toAngle ) - 4f;
		var hi = MathF.Max( fromAngle, toAngle ) + 4f;
		var flatAim = aim.Flat().SafeNormal();
		if ( flatAim == Vector3.Zero ) flatAim = Vector3.Forward;
		krakenExclude ??= new Godot.Collections.Array<Rid> { controller.GetRid() };
		var exclude = krakenExclude;
		var hits = sweepHits;
		hits.Clear();
		foreach ( var c in Creature.Everyone )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || done.Contains( c ) ) continue;
			var part = SkillFx.NearestPart( c, eye + aim * reach * 0.6f );
			var to = part - eye;
			var d = to.Length();
			if ( d > reach + 0.5f || d < 0.01f ) continue;
			// Round the aim (left +) and how far above or below it.
			var flat = to.Flat().SafeNormal();
			var a = MathX.Deg( MathF.Atan2( flatAim.Cross( flat ).Y, flatAim.Dot( flat ) ) );
			var pitch = MathX.Deg( MathF.Asin( MathX.Clamp( to.Y / d, -1f, 1f ) ) ) - MathX.Deg( MathF.Asin( MathX.Clamp( aim.Y, -1f, 1f ) ) );
			if ( d > 1.2f && (a < lo || a > hi || MathF.Abs( pitch ) > 40f) ) continue;
			if ( d <= 1.2f && MathF.Abs( a ) > arc * 0.5f + 25f ) continue;   // right on top of you: the whole arc reaches it
			var wall = Trace.Ray( controller, eye, part, Layers.World, exclude );
			if ( wall.Hit && wall.Distance < d - 0.5f ) continue;
			hits.Add( (c, a, part) );
		}
		hits.Sort( ( x, y ) => (side > 0 ? y.A.CompareTo( x.A ) : x.A.CompareTo( y.A )) );
		foreach ( var (c, a, part) in hits ) { done.Add( c ); onHit( c, part, Sweep( aim, a ), a ); }
	}

	void SwatHit( Creature c, Vector3 part, Vector3 dir, float angle )
	{
		swatHit.Add( c );
		KrakenFx.SwatHits++;
		var airborne = KrakenFlight.Airborne( c );
		var squeezed = KrakenSqueeze.Of( c ) is not null;
		var bonus = KrakenFx.Bonus( 1f + KrakenFx.HeavyArmPer * Skill( SkillId.HeavyArm ), airborne ? KrakenFx.SpikeScale : 1f );
		SkillFx.HitPart( c, CurrentDamage * bonus, part - dir, controller );
		// The swing's travel at that point: across, from the side it started (the tentacle knocks it the way it moves).
		var across = Vector3.Up.Cross( dir ).SafeNormal() * -swatSide;
		var alley = Skill( SkillId.BowlingAlley );
		Fx.ImpactFlesh( part, -dir, new Color( 0.9f, 0.3f, 0.2f ) );
		Sfx.Play( "kraken_swat", part, 0.85f, Rng.Float( 0.9f, 1.1f ) );
		juice?.Shake( 0.22f );
		juice?.KickFov( 2f );
		Controls.Rumble( 0.3f );
		KrakenFx.HitStop( controller, 0.035f );
		if ( c.IsDead ) { MarkKill(); return; }
		MarkHit();
		if ( airborne )
		{
			// Spiked: down and on into the crowd, like a volleyball.
			KrakenFx.Spikes++;
			KrakenFlight.Launch( controller, this, c, (dir + across * 0.3f + Vector3.Down * 0.35f).SafeNormal() * KrakenFx.SpikeSpeed * (1f + KrakenFx.BowlingKnockPer * alley) );
			PinballPopup.Show( part + Vector3.Up * 0.6f, "SPIKE!", KrakenFx.Teal, 0.9f );
			return;
		}
		if ( KrakenFx.Launchable( c ) )
		{
			KrakenFx.Knocked++;
			var knock = KrakenFx.SwatKnock * (1f + KrakenFx.BowlingKnockPer * alley) * (squeezed ? KrakenFx.SwatBreakKnock : 1f);
			KrakenFlight.Launch( controller, this, c, (across * 0.75f + dir * 0.65f).SafeNormal() * knock + Vector3.Up * KrakenFx.SwatLift );
			return;
		}
		KrakenSqueeze.Release( c );
		SkillFx.Shove( c, dir * 0.4f );
		KrakenFx.Stagger( c, KrakenFx.Flinch );
	}

	// ---- Right click: Eruption (tap) or Squeeze (hold on a mob, once unlocked) ----

	bool RightPressed => TestRight ?? controller.In.Pressed( "attack2" );

	void UpdateRight( float dt, bool free )
	{
		var down = free && RightPressed;
		var canSqueeze = Skill( SkillId.Squeeze ) > 0;
		if ( !down )
		{
			// Let go: a tap that didn't squeeze fires a stake; a squeeze ends.
			if ( rightHeld >= 0f && !rightUsed ) FireStake();
			if ( squeezes.Count > 0 ) EndSqueeze();
			rightHeld = -1f;
			rightUsed = false;
			return;
		}
		if ( rightHeld < 0f )
		{
			rightHeld = 0f;
			rightUsed = false;
			// Without Squeeze the stake goes on the press (no wait for a hold that can't happen).
			if ( !canSqueeze ) { FireStake(); rightUsed = true; }
			return;
		}
		rightHeld += dt;
		if ( rightUsed || rightHeld < KrakenFx.HoldTime ) return;
		rightUsed = true;
		if ( squeezeCooldown <= 0f && SqueezeTarget() is { } target ) StartSqueeze( target );
		else FireStake();
	}

	/// <summary> Testing hook: the next stake is Kraken's Wrath's giant. </summary>
	public void PrimeWrath() => eruptCount = KrakenFx.WrathEvery - 1;

	/// <summary> A stake as if right clicked (and the testing hook). </summary>
	public void FireStake()
	{
		if ( IsReloading ) return;
		if ( Ammo <= 0 && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); else Sfx.Play2D( "dry_fire", 0.5f ); return; }
		if ( !InfiniteAmmo ) Ammo--;
		TimeSinceShot = 0f;
		DrumTurn += MathF.Tau / 3f;
		eruptCount++;
		var wrath = Skill( SkillId.KrakensWrath );
		var giant = wrath > 0 && eruptCount % KrakenFx.WrathEvery == 0;
		var radius = EruptRadiusNow * (giant ? KrakenFx.WrathRadius : 1f);
		var damage = KrakenFx.EruptDamage * ShotScale * (giant ? KrakenFx.WrathScale( wrath ) : 1f);
		var aim = KAim;
		var from = KMuzzle();
		KrakenEruption.Fire( this, controller, from, aim * KrakenFx.StakeSpeed + Vector3.Up * 2.2f, giant, damage, radius );
		Sfx.Play2D( "kraken_stake", 0.8f, Rng.Float( 0.94f, 1.06f ), Sfx.GunBus );
		juice?.Shake( 0.18f );
		juice?.KickFov( 3f );
		for ( var i = 0; i < 6; i++ ) WaterBubble.Create( from + Rng.InSphere( 0.12f ), Rng.Float( 0.5f, 1f ), 0f, Rng.Float( 0.3f, 0.6f ) );
		if ( Ammo <= 0 && Reserve > 0 && !InfiniteAmmo ) StartReload();
	}

	/// <summary> The squeezable mob under the crosshair close by (not one in the air: rule 2). </summary>
	Creature SqueezeTarget()
	{
		var eye = KEye;
		var aim = KAim;
		Creature best = null;
		var bestScore = float.MaxValue;
		foreach ( var c in Creature.Everyone )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || KrakenFlight.Airborne( c ) || KrakenSqueeze.Of( c ) is not null || c.Grabbed ) continue;
			var part = SkillFx.NearestPart( c, eye + aim * 2f );
			var to = part - eye;
			var d = to.Length();
			if ( d > KrakenFx.SqueezeReach + 0.6f || d < 0.01f ) continue;
			var off = (to - aim * to.Dot( aim )).Length();
			if ( to.Dot( aim ) <= 0f || off > 0.9f + d * 0.12f ) continue;
			var score = off + d * 0.1f;
			if ( score < bestScore ) { bestScore = score; best = c; }
		}
		return best;
	}

	public void StartSqueeze( Creature target )
	{
		if ( KrakenSqueeze.Grab( this, controller, target ) is not { } s ) return;
		squeezes.Add( s );
		TimeSinceShot = 0f;
		// The second arm (Squeeze rank 3 up): the nearest other squeezable mob by the first.
		if ( Skill( SkillId.Squeeze ) >= KrakenFx.SecondArmAt )
		{
			Creature next = null;
			var best = 3f;
			foreach ( var c in Creature.Everyone )
			{
				if ( c == target || !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || KrakenFlight.Airborne( c ) || KrakenSqueeze.Of( c ) is not null || c.Grabbed ) continue;
				var d = c.GlobalPosition.DistanceTo( target.GlobalPosition );
				if ( d < best ) { best = d; next = c; }
			}
			if ( next is not null && KrakenSqueeze.Grab( this, controller, next ) is { } s2 ) squeezes.Add( s2 );
		}
	}

	void EndSqueeze()
	{
		foreach ( var s in squeezes ) if ( IsInstanceValid( s ) ) s.Let();
		squeezes.Clear();
		squeezeCooldown = KrakenFx.SqueezeCooldown;
	}

	float crushTick;

	/// <summary> The crush: ramps from `CrushMin` to `CrushMax` a second over `SqueezeRamp`; a mob is rooted, a heavy one flinches, a boss is crushed on a limb. </summary>
	void UpdateSqueeze( float dt )
	{
		squeezes.RemoveAll( s => !IsInstanceValid( s ) || s.IsQueuedForDeletion() );
		if ( squeezes.Count == 0 ) return;
		var hand = KMuzzle();
		var eye = KEye;
		for ( var i = squeezes.Count - 1; i >= 0; i-- )
		{
			var s = squeezes[i];
			if ( s.Victim is null || !IsInstanceValid( s.Victim ) || s.Victim.IsDead ) continue;
			if ( SkillFx.NearestPart( s.Victim, eye ).DistanceTo( eye ) > KrakenFx.SqueezeBreak ) { s.Let(); continue; }
			s.Hold( hand, dt );
		}
		crushTick -= dt;
		if ( crushTick > 0f ) return;
		crushTick += KrakenFx.SqueezeTick;
		if ( crushTick < 0f ) crushTick = 0f;
		var rank = Skill( SkillId.Squeeze );
		for ( var i = squeezes.Count - 1; i >= 0; i-- )
		{
			var s = squeezes[i];
			if ( !IsInstanceValid( s ) || s.Victim is not { } c || !IsInstanceValid( c ) || c.IsDead ) continue;
			var boss = KrakenFx.IsBoss( c );
			var dps = MathX.Lerp( KrakenFx.CrushMin, KrakenFx.CrushMax, s.Ramp ) * (1f + KrakenFx.CrushPer * (rank - 1)) * (boss ? 0.5f : KrakenFx.Launchable( c ) ? 1f : 0.5f);
			s.LastCrush = Clock.Now;
			if ( KrakenFx.Launchable( c ) ) KrakenFx.Daze( c, KrakenFx.SqueezeTick + 0.15f );
			var part = SkillFx.NearestPart( c, KEye );
			SkillFx.HitPart( c, dps * KrakenFx.SqueezeTick * UpgradeScale, part + Vector3.Up * 0.3f, controller );
			if ( Rng.Float() < 0.5f ) Sfx.Play( "kraken_squeeze", part, 0.35f + 0.35f * s.Ramp, 0.9f + 0.3f * s.Ramp );
			if ( c.IsDead ) MarkKill(); else MarkHit();
		}
	}

	/// <summary> Tests: the mobs being squeezed now. </summary>
	public int Squeezing => squeezes.Count( s => IsInstanceValid( s ) && !s.IsQueuedForDeletion() );
	public void TestEndSqueeze() => EndSqueeze();
}
