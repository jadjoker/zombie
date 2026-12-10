using Godot;

/// <summary>
/// The Kraken-Bot's Anchor Flail (slot 2, issue #52). Left click: a big slow swing of the anchor on its chain, wound back
/// over the shoulder then swept across; each mob is hit as the anchor reaches it. Right click tap: Cast Anchor, flung out
/// along the crosshair and hauled back, hitting on both legs (Undertow drags what it hit on the way out back in with it,
/// rule 3). Once Sunken Ship (the Anchor tree's capstone) is learned, right click is that instead: the anchor arcs onto the
/// aimed spot and lands like a ship going down. The anchor is drawn in the world from the gun's mouth, so it reads the same in both views.
/// </summary>
public partial class PlayerWeapon
{
	float anchorClock = 99f, castCooldown, sinkCooldown, anchorHeld = -1f, castThud, castReach, sinkClock;
	int anchorSide = 1, castLeg;   // castLeg: 0 home, 1 out, 2 thud, 3 back, 4 sinking
	bool anchorHitting;
	Vector3 castAt, castDir, sinkFrom, sinkTo;
	readonly HashSet<Creature> anchorHit = new(), castOutHit = new(), castBackHit = new();
	KrakenFlail flail;
	public float WinchTurn { get; private set; }
	/// <summary> The anchor is off the gun (swinging, cast or sinking): the model's own is hidden. </summary>
	public bool AnchorOut => Anchor && (castLeg != 0 || anchorClock < AnchorCooldownNow);
	public float AnchorCooldownNow => KrakenFx.SwingCooldown * (1f - KrakenFx.QuickHaulPer * Skill( SkillId.QuickHaul ));
	float SwingArcNow => KrakenFx.SwingArc + KrakenFx.BroadsidePer * Skill( SkillId.Broadside );
	float CastRangeNow => KrakenFx.CastRange + KrakenFx.LongChainPer * Skill( SkillId.LongChain );
	float SwingReachNow => KrakenFx.SwingReach + KrakenFx.LongChainReachPer * Skill( SkillId.LongChain );
	/// <summary> How much bigger Long Chain makes the swing's hit box. </summary>
	float SwingBoxScale => KrakenFx.SwingBoxBase + KrakenFx.LongChainSwingPer * Skill( SkillId.LongChain );
	float IronBonus => 1f + KrakenFx.IronWeightPer * Skill( SkillId.IronWeight );
	/// <summary> Tests: where the cast anchor is (0 home, 1 out, 2 thud, 3 back, 4 sinking). </summary>
	public int CastLeg => castLeg;
	public float SinkCooldownLeft => MathF.Max( 0f, sinkCooldown );

	public static PlayerWeapon AnchorFlail( int slot = 2 ) => new()
	{
		Name = "AnchorFlail", DisplayName = "Anchor Flail", Slot = slot, ModelName = "anchor", Anchor = true,
		Damage = KrakenFx.SwingDamage, FireRate = 1f / KrakenFx.SwingCooldown, Range = KrakenFx.SwingReach,
		MagazineSize = 1, StartingReserve = 0, Automatic = true,
		MuzzleFlashScale = 0f, ShakePerShot = 0.2f, FovKickPerShot = 0f,
	};

	void UpdateAnchor( float dt, bool free )
	{
		anchorClock += dt;
		castCooldown -= dt;
		sinkCooldown -= dt;
		flail ??= KrakenFlail.Make( controller );
		if ( free && controller.In.Pressed( "attack1" ) && anchorClock >= AnchorCooldownNow && castLeg == 0 ) StartAnchorSwing();
		UpdateAnchorRight( dt, free );
		if ( castLeg is 1 or 2 or 3 ) UpdateCast( dt );
		else if ( castLeg == 4 ) UpdateSink( dt );
		else UpdateAnchorSwing( dt );
		WinchTurn += dt * (castLeg is 1 ? -14f : castLeg is 3 or 4 ? 18f : 0f);
	}

	// ---- Swing ----

	float swingSlow = 1f;
	/// <summary> Move speed scale while the anchor swings (user's ask 12/6: a touch slower, more open), eased in and out. </summary>
	float AnchorSwingSlow( float dt )
	{
		var swinging = castLeg == 0 && anchorClock < KrakenFx.SwingWindUp + KrakenFx.SwingStrike + KrakenFx.SwingFollow;
		swingSlow = MathX.Lerp( swingSlow, swinging ? KrakenFx.SwingMoveScale : 1f, 1f - MathF.Exp( -12f * dt ) );
		return swingSlow;
	}
	public float SwingSlowNow => swingSlow;

	/// <summary> A swing as if clicked (and the testing hook). </summary>
	public void StartAnchorSwing()
	{
		anchorClock = 0f;
		anchorSide = -anchorSide;
		anchorHit.Clear();
		anchorHitting = true;
		TimeSinceShot = 0f;
		KrakenFx.Swings++;
		Sfx.Play2D( "anchor_swing", 0.8f, Rng.Float( 0.92f, 1.05f ), Sfx.GunBus );
	}

	/// <summary>
	/// Wound back over the shoulder through `SwingWindUp`, then swept across the arc in `SwingStrike`, then let swing on
	/// past and drawn back in. The anchor and its chain are where the sweep is, so a hit is where it touches.
	/// </summary>
	void UpdateAnchorSwing( float dt )
	{
		var t = anchorClock;
		var cool = AnchorCooldownNow;
		if ( t >= cool || DevFlags.HideWeapon ) { flail?.Hide(); KrakenTwist = MathX.Lerp( KrakenTwist, 0f, 1f - MathF.Exp( -10f * dt ) ); return; }
		var wind = KrakenFx.SwingWindUp;
		var strike = KrakenFx.SwingStrike;
		var end = wind + strike;
		var half = SwingArcNow * 0.5f;
		var eye = KEye;
		var aim = KAim;
		var hand = KMuzzle();
		var side = Vector3.Up.Cross( aim ).SafeNormal();   // to the left
		if ( side == Vector3.Zero ) side = Vector3.Left;
		float AngleAt( float time ) => time < end ? anchorSide * half * (1f - 2f * MathX.Clamp( (time - wind) / strike, 0f, 1f )) : -anchorSide * half * (1f + 0.25f * MathX.Clamp( (time - end) / KrakenFx.SwingFollow, 0f, 1f ));
		var reach = SwingReachNow;
		Vector3 at, heading;
		if ( t < wind )
		{
			// Wound back: up over the shoulder on the side it will come from, rising as it winds.
			var w = t / wind;
			at = eye - aim * 0.4f * w + side * anchorSide * 0.8f + Vector3.Up * (0.1f + 0.5f * w);
			heading = (Vector3.Up * 0.6f - aim).SafeNormal();
			KrakenTwist = anchorSide * 30f * w;
		}
		else
		{
			var angle = AngleAt( t );
			var dir = Sweep( aim, angle );
			// Out on the full chain through the strike, then drawn back in as it swings past.
			var pull = t < end ? 1f : MathX.Clamp( 1f - (t - end) / (cool - end), 0.15f, 1f );
			at = eye + dir * reach * pull + Vector3.Down * 0.25f;
			heading = Sweep( aim, angle - anchorSide * 90f );
			var s = MathX.Clamp( (t - wind) / strike, 0f, 1f );
			KrakenTwist = t < end ? anchorSide * 30f * (1f - 2f * s) : -anchorSide * 30f * (1f - (t - end) / (cool - end));
		}
		flail.Place( hand, at, heading );
		if ( anchorHitting && t >= wind )
		{
			// Through the strike and the follow-through after it: everywhere the anchor is seen to go (12/4: hits stopped
			// at the end of the strike while it was still swinging on past).
			var stop = end + KrakenFx.SwingFollow;
			var before = AngleAt( MathF.Max( wind, t - dt ) );
			var now = AngleAt( MathF.Min( t, stop ) );
			var pullNow = t < end ? 1f : MathX.Clamp( 1f - (MathF.Min( t, stop ) - end) / (cool - end), 0.15f, 1f );
			AnchorSweep( eye, aim, hand, reach * pullNow, before, now );
			if ( t >= stop ) anchorHitting = false;
		}
	}

	/// <summary>
	/// The swing's hits: anything the anchor or its chain passes through (user's ask 12/4: the whole chain hits, not just
	/// the head; it was hard to land in first person). Each step of the sweep between two angles, a mob is hit if it is in
	/// the diamond round the anchor head (along its length and out to the flukes) or within `SwingChainRadius` of the chain
	/// anywhere from the hand to the head. Both reach `SwingBelow` down (a crab on the floor under a level swing) and
	/// `SwingHeadTall` up. Long Chain makes the box bigger. Hits come in the order the anchor reaches them.
	/// </summary>
	void AnchorSweep( Vector3 eye, Vector3 aim, Vector3 hand, float reach, float fromAngle, float toAngle )
	{
		krakenExclude ??= new Godot.Collections.Array<Rid> { controller.GetRid() };
		var g = SwingBoxScale;
		var longHalf = KrakenFx.SwingHeadLong * g;
		var wideHalf = KrakenFx.SwingHeadWide * g;
		var above = KrakenFx.SwingHeadTall * g;
		var below = KrakenFx.SwingBelow * g;
		var chainR = KrakenFx.SwingChainRadius * g;
		bool Tall( float dy ) => dy <= above && dy >= -below;
		var steps = Math.Max( 1, (int)MathF.Ceiling( MathF.Abs( toAngle - fromAngle ) / 4f ) );
		for ( var k = 0; k <= steps; k++ )
		{
			var angle = MathX.Lerp( fromAngle, toAngle, k / (float)steps );
			var dir = Sweep( aim, angle );
			var head = eye + dir * reach + Vector3.Down * 0.25f;
			var radial = dir.Flat().SafeNormal();
			if ( radial == Vector3.Zero ) radial = Vector3.Forward;
			var along = Vector3.Up.Cross( radial ).SafeNormal();   // the anchor's length lies along the sweep
			var seg = head - hand;
			var flatSeg = seg.Flat();
			sweepHits.Clear();
			foreach ( var c in Creature.Everyone )
			{
				if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || anchorHit.Contains( c ) ) continue;
				var part = SkillFx.NearestPart( c, head );
				var off = part - head;
				var inHead = MathF.Abs( off.Dot( along ) ) / longHalf + MathF.Abs( off.Dot( radial ) ) / wideHalf <= 1f && Tall( off.Y );
				if ( !inHead )
				{
					// The chain: the point on it nearest the mob (seen from above), then the mob's part nearest that.
					var u = MathX.Clamp( (c.GlobalPosition - hand).Flat().Dot( flatSeg ) / MathF.Max( 0.0001f, flatSeg.LengthSquared() ), 0f, 1f );
					var onChain = hand + seg * u;
					part = SkillFx.NearestPart( c, onChain );
					var v = MathX.Clamp( (part - hand).Flat().Dot( flatSeg ) / MathF.Max( 0.0001f, flatSeg.LengthSquared() ), 0f, 1f );
					var near = hand + seg * v;
					if ( (part - near).Flat().Length() > chainR || !Tall( part.Y - near.Y ) ) continue;
				}
				var wall = Trace.Ray( controller, eye, part, Layers.World, krakenExclude );
				if ( wall.Hit && wall.Distance < eye.DistanceTo( part ) - 0.5f ) continue;
				anchorHit.Add( c );
				sweepHits.Add( (c, angle, part) );
			}
			// Hit after the scan (a hit can kill, and so change the list).
			foreach ( var (c, a, part) in sweepHits ) if ( IsInstanceValid( c ) && !c.IsDead ) AnchorHit( c, part, dir, a );
		}
	}

	void AnchorHit( Creature c, Vector3 part, Vector3 dir, float angle )
	{
		KrakenFx.SwingHits++;
		var airborne = KrakenFlight.Airborne( c );
		var bonus = KrakenFx.Bonus( IronBonus, airborne ? KrakenFx.SpikeScale : 1f );
		SkillFx.HitPart( c, CurrentDamage * bonus, part - dir, controller );
		var across = Vector3.Up.Cross( dir ).SafeNormal() * -anchorSide;
		Fx.ImpactFlesh( part, -dir, new Color( 0.9f, 0.3f, 0.2f ) );
		Sfx.Play( "anchor_slam", part, 0.9f, Rng.Float( 0.88f, 1.05f ) );
		juice?.Shake( 0.35f );
		juice?.KickFov( 3f );
		Controls.Rumble( 0.5f );
		KrakenFx.HitStop( controller, 0.05f );
		if ( c.IsDead ) { MarkKill(); return; }
		MarkHit();
		Barnacle( c );
		if ( KrakenFx.Launchable( c ) )
		{
			// Batted: a big arc out the way the anchor was going (one in the air goes further: a home run).
			var knock = KrakenFx.SwingKnock * (1f + KrakenFx.BroadsideKnockPer * Skill( SkillId.Broadside )) * (airborne ? 1.4f : 1f);
			KrakenFlight.Launch( controller, this, c, (across * 0.8f + dir * 0.6f).SafeNormal() * knock + Vector3.Up * KrakenFx.SwingKnockUp );
			if ( airborne ) PinballPopup.Show( part + Vector3.Up * 0.6f, "HOME RUN!", KrakenFx.Brass, 0.9f );
			return;
		}
		KrakenSqueeze.Release( c );
		SkillFx.Shove( c, (across + dir).SafeNormal() * 0.6f );
		KrakenFx.Stagger( c, 0.5f );
	}

	/// <summary> Tetanus Bleed (skill id BarnacleCrust): the anchor's rust and barnacles leave a bleed. </summary>
	void Barnacle( Creature c )
	{
		var n = Skill( SkillId.BarnacleCrust );
		if ( n > 0 && !c.IsDead ) Affliction.Apply( c, Affliction.Kind.Bleed, KrakenFx.BarnaclePer * n * UpgradeScale, KrakenFx.BarnacleTimeAt( n ), controller );
	}

	// ---- Right click: Cast Anchor (tap) or Sunken Ship (hold, once unlocked) ----

	/// <summary> Right click: Cast Anchor, or once Sunken Ship is learned, Sunken Ship (user's ask 12/4: it replaces the cast; a click while it cools down only clanks). </summary>
	void UpdateAnchorRight( float dt, bool free )
	{
		if ( !(free && RightPressed) ) { anchorHeld = -1f; return; }
		if ( anchorHeld >= 0f ) { anchorHeld += dt; return; }
		anchorHeld = 0f;
		if ( Skill( SkillId.SunkenShip ) <= 0 ) { CastAnchor(); return; }
		if ( sinkCooldown <= 0f && castLeg == 0 ) SinkShip();
		else Sfx.Play2D( "dry_fire", 0.5f, 0.8f, Sfx.GunBus );
	}

	bool AnchorBusy => castLeg != 0 || castCooldown > 0f || anchorClock < KrakenFx.SwingWindUp + KrakenFx.SwingStrike;

	/// <summary> Cast Anchor as if right clicked (and the testing hook). </summary>
	public void CastAnchor()
	{
		if ( AnchorBusy ) return;
		anchorClock = 99f;
		anchorHitting = false;
		castLeg = 1;
		castAt = KMuzzle();
		castDir = KAim;
		castReach = CastRangeNow;
		castOutHit.Clear();
		castBackHit.Clear();
		TimeSinceShot = 0f;
		KrakenFx.Casts++;
		Sfx.Play2D( "anchor_chain", 0.8f, Rng.Float( 0.95f, 1.05f ), Sfx.GunBus );
		juice?.Shake( 0.2f );
		juice?.KickFov( 3f );
	}

	/// <summary> Out along the aim, a thud at the end of the chain (or on a wall), back to the hand. </summary>
	void UpdateCast( float dt )
	{
		var hand = KMuzzle();
		krakenExclude ??= new Godot.Collections.Array<Rid> { controller.GetRid() };
		var exclude = krakenExclude;
		if ( castLeg == 1 )
		{
			var step = castDir * KrakenFx.CastOut * dt;
			var tr = Trace.Ray( controller, castAt, castAt + step, Layers.World, exclude );
			CastSweep( castAt, tr.Hit ? tr.HitPosition : castAt + step, castOutHit, true );
			castAt = tr.Hit ? tr.HitPosition - castDir * 0.3f : castAt + step;
			if ( tr.Hit || castAt.DistanceTo( hand ) >= castReach ) CastThud( tr.Hit );
		}
		else if ( castLeg == 2 )
		{
			castThud -= dt;
			if ( castThud <= 0f ) castLeg = 3;
		}
		else
		{
			var to = hand - castAt;
			var speed = KrakenFx.CastBack * (1f + KrakenFx.QuickHaulPer * Skill( SkillId.QuickHaul ));
			var step = to.LimitLength( speed * dt );
			var from = castAt;
			castAt += step;
			CastSweep( from, castAt, castBackHit, false );
			Undertow( step, dt );
			if ( to.Length() < 0.6f ) { castLeg = 0; castCooldown = KrakenFx.CastCooldown * (1f - KrakenFx.QuickHaulPer * Skill( SkillId.QuickHaul )); Sfx.Play2D( "anchor_chain", 0.45f, 1.3f, Sfx.GunBus ); flail?.Hide(); return; }
		}
		var heading = castLeg == 3 ? (castAt - hand).SafeNormal() : castDir;
		if ( !DevFlags.HideWeapon ) flail.Place( hand, castAt, heading );
		KrakenTwist = MathX.Lerp( KrakenTwist, castLeg == 1 ? 12f : 0f, 1f - MathF.Exp( -10f * dt ) );
	}

	void CastThud( bool wall )
	{
		castLeg = 2;
		castThud = KrakenFx.CastThud;
		Sfx.Play( "anchor_thud", castAt, wall ? 0.9f : 0.6f, Rng.Float( 0.9f, 1.05f ) );
		SeaStir.SiltRing( castAt, 0.35f );
		if ( wall ) Fx.ImpactWorld( castAt, -castDir );
	}

	/// <summary> The mobs the anchor's head passed between two points, each once a leg. </summary>
	void CastSweep( Vector3 from, Vector3 to, HashSet<Creature> done, bool outward )
	{
		var seg = to - from;
		var len = seg.Length();
		foreach ( var c in Creature.Everyone )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || done.Contains( c ) ) continue;
			var part = SkillFx.NearestPart( c, (from + to) * 0.5f );
			var t = len < 0.001f ? 0f : MathX.Clamp( (part - from).Dot( seg ) / (len * len), 0f, 1f );
			var near = from + seg * t;
			if ( part.DistanceTo( near ) > KrakenFx.CastRadius ) continue;
			done.Add( c );
			KrakenFx.CastHits++;
			var dir = outward ? castDir : -seg.SafeNormal();
			var airborne = KrakenFlight.Airborne( c );
			var dmg = (outward ? KrakenFx.CastDamage : KrakenFx.CastBackDamage) * ShotScale * KrakenFx.Bonus( IronBonus, airborne ? KrakenFx.SpikeScale : 1f );
			SkillFx.HitPart( c, dmg, part - dir * 0.3f, controller );
			Fx.ImpactFlesh( part, -dir, new Color( 0.9f, 0.3f, 0.2f ) );
			Sfx.Play( "anchor_slam", part, 0.7f, Rng.Float( 1f, 1.15f ) );
			juice?.Shake( 0.2f );
			if ( c.IsDead ) { MarkKill(); continue; }
			MarkHit();
			Barnacle( c );
			if ( outward )
			{
				// Out: it rams them back along the throw.
				if ( KrakenFx.Launchable( c ) && Skill( SkillId.AnchorUndertow ) == 0 ) KrakenFlight.Launch( controller, this, c, dir * 6f + Vector3.Up * 2.5f );
				else KrakenFx.Stagger( c, 0.35f );
			}
			else if ( !KrakenFx.Launchable( c ) ) KrakenFx.Stagger( c, 0.3f );
		}
	}

	/// <summary> Undertow: what the anchor hit on the way out rides back in with it (small and mid mobs; host side). </summary>
	void Undertow( Vector3 step, float dt )
	{
		var n = Skill( SkillId.AnchorUndertow );
		if ( n <= 0 ) return;
		var hand = KMuzzle();
		foreach ( var c in castOutHit )
		{
			if ( !IsInstanceValid( c ) || c.IsDead || c.Puppet || !KrakenFx.Launchable( c ) || KrakenFlight.Airborne( c ) || c.Grabbed ) continue;
			// Dragged behind the anchor, never past the robot (it stops a couple of metres short).
			var to = (hand - c.GlobalPosition).Flat();
			if ( to.Length() < 2f ) continue;
			var pull = step.Flat().Length() * KrakenFx.UndertowPull( n );
			c.Pull( to.SafeNormal() * MathF.Min( pull, to.Length() - 2f ) );
			KrakenFx.Daze( c, 0.2f );
		}
	}

	// ---- Sunken Ship ----

	/// <summary> Sunken Ship as if held (and the testing hook): the anchor arcs onto the aimed spot. </summary>
	public void SinkShip()
	{
		if ( castLeg != 0 || sinkCooldown > 0f || Skill( SkillId.SunkenShip ) <= 0 ) return;
		var eye = KEye;
		var aim = KAim;
		var exclude = new Godot.Collections.Array<Rid> { controller.GetRid() };
		var tr = Trace.Ray( controller, eye, eye + aim * KrakenFx.SinkRange, Layers.World, exclude );
		sinkTo = KrakenFx.Ground( controller, tr.Hit ? tr.HitPosition - aim * 0.2f : eye + aim * KrakenFx.SinkRange );
		sinkFrom = KMuzzle();
		sinkClock = 0f;
		castLeg = 4;
		castAt = sinkFrom;
		anchorClock = 99f;
		anchorHitting = false;
		sinkCooldown = KrakenFx.SinkCooldown;
		TimeSinceShot = 0f;
		Sfx.Play2D( "anchor_chain", 1f, 0.75f, Sfx.GunBus );
		juice?.Shake( 0.3f );
	}

	void UpdateSink( float dt )
	{
		sinkClock += dt;
		var t = MathX.Clamp( sinkClock / KrakenFx.SinkFlight, 0f, 1f );
		var hand = KMuzzle();
		var height = 3f + sinkFrom.DistanceTo( sinkTo ) * 0.25f;
		var before = castAt;
		castAt = sinkFrom.Lerp( sinkTo, t * t ) + Vector3.Up * height * 4f * t * (1f - t);
		if ( !DevFlags.HideWeapon ) flail.Place( hand, castAt, t < 0.5f ? (castAt - before).SafeNormal() : Vector3.Down );
		if ( t < 1f ) return;
		SinkLand();
		castLeg = 3;   // hauled back in
		castBackHit.Clear();
		castOutHit.Clear();
	}

	/// <summary> The landing: a ring of damage, the small mobs thrown up, the nearest big one or boss staggered. </summary>
	void SinkLand()
	{
		KrakenFx.Sinks++;
		var n = Skill( SkillId.SunkenShip );
		var at = sinkTo;
		Sfx.Play( "anchor_slam", at, 1f, 0.7f );
		Sfx.Play( "kraken_erupt", at, 0.8f, 0.6f );
		Shockwave.Spawn( GetTree().CurrentScene, at + Vector3.Up * 0.2f, KrakenFx.SinkRadius, KrakenFx.Brass );
		SeaStir.Blast( at, 1f );
		for ( var i = 0; i < 30; i++ ) WaterBubble.Create( at + Rng.InSphere( 1.5f ) with { Y = Rng.Float( 0f, 1f ) }, Rng.Float( 0.6f, 1.3f ), 0f, Rng.Float( 0.6f, 1.2f ) );
		juice?.Shake( MathX.Clamp( 0.9f - controller.GlobalPosition.DistanceTo( at ) * 0.03f, 0.15f, 0.9f ) );
		Controls.Rumble( 0.8f );
		Creature big = null;
		var bigD = float.MaxValue;
		foreach ( var c in KrakenFx.Near( at + Vector3.Up * 0.5f, KrakenFx.SinkRadius ) )
		{
			SkillFx.HitPart( c, KrakenFx.SinkDamage( n ) * UpgradeScale, at, controller );
			if ( c.IsDead ) { MarkKill(); continue; }
			MarkHit();
			if ( KrakenFx.Launchable( c ) )
			{
				var out_ = (c.GlobalPosition - at).Flat().SafeNormal();
				KrakenFlight.Launch( controller, this, c, Vector3.Up * 7f + out_ * 3f );
				continue;
			}
			var d = c.GlobalPosition.DistanceTo( at );
			if ( d < bigD ) { bigD = d; big = c; }
		}
		if ( big is not null ) KrakenFx.Stagger( big, KrakenFx.SinkStagger );
	}
}
