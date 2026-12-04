using Godot;

/// <summary>
/// The ally spider's brain (12/3 deep pass, user's ask; test `--allyai`). Host only (joiners get a puppet).
/// Follow: a slot behind and to one side of its robot (out of the line of fire), led by the robot's speed; it sprints to
/// catch up (up to <see cref="SprintScale"/> x), keeps out from underfoot, and when the robot stands still it pokes about
/// near it and looks where the robot looks. Fight: picks the enemy that matters (near the robot first, sticks with its
/// pick), stabs up close with a sidestep between jabs, lasers enemies out of reach or too high, and won't chase further
/// than <see cref="LeashRange"/> from the robot. A downed robot is guarded. Stuck: replans, steps aside, and as a last
/// resort (or far behind and out of sight) pops back beside the robot in a puff of bubbles.
/// </summary>
public partial class SeaSpider
{
	const float FollowDistance = 3.2f;   // m from the robot to its slot
	const float FollowSlack = 1.4f;      // m off the slot before it moves
	const float SprintScale = 2.6f;      // top speed when far behind, x MoveSpeed (5 m/s; a running robot does 12)
	const float LeashRange = 16f;        // follow: no chasing enemies further than this from the robot
	const float GuardRange = 7f;         // robot downed: only enemies this close to it
	const float TeleportRange = 30f;
	const float LaserMin = 4.5f;         // m: ranged shots at enemies on the ground further than this

	int slotSide = 1;
	Vector3 ownerLast, ownerVelocity;
	bool ownerKnown, settling;
	Vector3 idleSpot;
	TimeUntil nextIdle;
	TimeSince ownerStill;
	Vector3 progressAt;
	TimeSince progressTimer;
	float stuckTime;
	TimeUntil nextTargetScan, nextSidestep;
	TimeSince sidestepping = 999f;
	Vector3 sidestepTo;
	readonly List<Vector3> trail = new();
	/// <summary> Tests: times it popped back to its robot. </summary>
	public int Teleports { get; private set; }

	void ThinkAlly( float dt )
	{
		Stabbing = false;
		var mine = OwnerPlayer?.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" );
		var guarding = mine is not null && mine.Controller.Downed && mine.Health is { IsDead: false };
		var owner = mine is not null && (mine.IsAlive || guarding) ? mine : PlayerSurvivor.FindNearestAlive( GlobalPosition );
		var ownerPos = owner?.WorldPosition ?? GlobalPosition;
		TrackOwner( ownerPos, dt );
		if ( HatchThink( owner, dt ) ) return;
		var facing = owner?.Controller.EyeAngles.WithPitch( 0f ).Forward.Flat().SafeNormal() ?? -GlobalBasis.Z;
		if ( facing.LengthSquared() < 0.5f ) facing = Vector3.Forward;

		var shooting = UpdateLaser( dt, steer: climbPhase == ClimbPhase.None );
		if ( ClimbThink( owner, ownerPos, dt ) ) { NetVelocity = climbVelocity; return; }
		if ( shooting ) { NetVelocity = Vector3.Zero; WatchProgress( false, default, ownerPos, facing ); return; }

		PickTarget( ownerPos, guarding );
		var speedScale = 1f;
		Vector3? goal = null;
		var faceTo = Vector3.Zero;
		if ( currentEnemy is not null )
		{
			var enemyPos = currentEnemy.GlobalPosition;
			var toEnemy = (enemyPos - GlobalPosition).Flat();
			var distance = toEnemy.Length();
			var high = LowestRise( currentEnemy ) > ReachHeight * S;
			var reach = AttackRange * S * 0.9f;
			// Out of reach (or over its head): the laser, whenever it is ready.
			if ( (high || distance > LaserMin) && timeSinceHarpoon >= HarpoonCooldown ) Harpoon( currentEnemy, owner );
			if ( Lasering ) { NetVelocity = Vector3.Zero; agent.Stop(); return; }
			faceTo = toEnemy;
			if ( high )
			{
				// Can't stab it: keep near the robot, facing it, and shoot when the laser is back.
				goal = FollowSlot( ownerPos, facing );
			}
			else if ( distance <= reach )
			{
				// Up close: jab, and between jabs a quick step round it so it isn't a statue.
				if ( sidestepping < 0.45f ) { goal = sidestepTo; speedScale = 0.9f; }
				else
				{
					agent.Stop();
					Stabbing = true;
					if ( timeSinceAttack >= AttackCooldown ) { timeSinceAttack = 0f; timeSinceStab = 0f; Strike( currentEnemy, owner ); nextSidestep = Rng.Float( 0.25f, 0.6f ); }
					else if ( nextSidestep <= 0f && timeSinceAttack < AttackCooldown * 0.6f )
					{
						nextSidestep = 999f;
						var round = (-toEnemy.SafeNormal()).Rotated( Vector3.Up, MathX.Rad( Rng.Float( 30f, 55f ) * (Rng.Float() < 0.5f ? -1f : 1f) ) );
						sidestepTo = Nav.Closest( this, enemyPos + round * reach * 0.8f );
						sidestepping = 0f;
					}
				}
			}
			else
			{
				// Closing in: to the near side of it, quicker from further off.
				goal = enemyPos - toEnemy.SafeNormal() * reach * 0.6f;
				speedScale = distance > 6f ? 1.7f : 1.25f;
			}
		}
		else if ( AllyMode == ModeHold )
		{
			goal = HoldPoint;
			faceTo = (HoldPoint - ownerPos).Flat();
		}
		else
		{
			goal = FollowGoal( ownerPos, facing );
			faceTo = ownerStill > 1.2f ? facing : (ownerPos - GlobalPosition).Flat();
		}

		var moving = false;
		if ( goal is { } g )
		{
			var target = Nav.Closest( this, g );
			if ( target == Vector3.Zero ) target = g;
			var off = (target - GlobalPosition).Flat().Length();
			// Settle once there, set off again only past the slack (no shuffling on the spot).
			var slack = currentEnemy is not null ? 0.4f : AllyMode == ModeHold ? 1f : FollowSlack;
			if ( off < 0.45f ) settling = false;
			else if ( off > slack ) settling = true;
			if ( settling )
			{
				moving = true;
				if ( currentEnemy is null ) speedScale = CatchUpScale( ownerPos );
				if ( nextMove <= 0f ) { nextMove = 0.2f; agent.MoveTo( target ); }
			}
			else agent.Stop();
			WatchProgress( settling, target, ownerPos, facing );
		}
		else WatchProgress( false, default, ownerPos, facing );

		// Too far behind and out of the robot's sight: pop back beside it.
		if ( AllyMode == ModeFollow && owner is not null && (ownerPos - GlobalPosition).Flat().Length() > TeleportRange && !SeenBy( owner ) )
			PopTo( ownerPos, facing );

		var v = agent.Velocity.Flat();
		if ( moving && v.Length() > 10f * U.In && currentEnemy is null ) Face( v, 8f, dt );
		else if ( !faceTo.IsNearlyZero() ) Face( faceTo, currentEnemy is not null ? 10f : 4f, dt );
		agent.MaxSpeed = MoveSpeed * speedScale * S;
		NetVelocity = agent.Velocity;
	}

	void TrackOwner( Vector3 ownerPos, float dt )
	{
		if ( !ownerKnown || dt <= 0f ) { ownerKnown = true; ownerLast = ownerPos; return; }
		var v = (ownerPos - ownerLast) / dt;
		ownerLast = ownerPos;
		if ( v.Length() > 40f ) v = Vector3.Zero;   // a teleport, not a walk
		ownerVelocity = ownerVelocity.Lerp( v.Flat(), MathX.Clamp( dt * 6f, 0f, 1f ) );
		if ( ownerVelocity.Length() > 0.8f ) ownerStill = 0f;
		// Breadcrumbs of where the robot walked, for corridors where the spot beside it is through a wall.
		if ( trail.Count == 0 || (ownerPos - trail[^1]).Length() > 0.6f )
		{
			if ( trail.Count > 0 && (ownerPos - trail[^1]).Length() > 8f ) trail.Clear();
			trail.Add( ownerPos );
			if ( trail.Count > 40 ) trail.RemoveAt( 0 );
		}
	}

	/// <summary> The point this far back along the robot's trail. </summary>
	Vector3 TrailBack( float distance )
	{
		for ( var i = trail.Count - 1; i > 0; i-- )
		{
			var step = trail[i].DistanceTo( trail[i - 1] );
			if ( step >= distance ) return trail[i].Lerp( trail[i - 1], distance / MathF.Max( step, 1e-3f ) );
			distance -= step;
		}
		return trail.Count > 0 ? trail[0] : GlobalPosition;
	}

	bool WallBetween( Vector3 a, Vector3 b ) => Trace.Ray( this, a + Vector3.Up * 0.8f, b + Vector3.Up * 0.8f, Layers.World ).Hit;

	/// <summary> Behind the robot and to one side (the side it is on already), led by the robot's walk. </summary>
	Vector3 FollowSlot( Vector3 ownerPos, Vector3 facing )
	{
		var heading = ownerVelocity.Length() > 2f ? ownerVelocity.SafeNormal() : facing;
		var right = heading.Cross( Vector3.Up ).SafeNormal();
		var side = (GlobalPosition - ownerPos).Dot( right );
		if ( side > 1f ) slotSide = 1; else if ( side < -1f ) slotSide = -1;
		var slot = (-heading * 0.55f + right * slotSide * 0.85f).SafeNormal();
		var spot = ownerPos + slot * FollowDistance + ownerVelocity * 0.35f;
		// In a corridor the spot can be through a wall (and the path round the other way): follow the trail instead.
		if ( WallBetween( ownerPos, spot ) ) return trail.Count > 1 ? TrailBack( FollowDistance ) : ownerPos;
		return spot;
	}

	Vector3 FollowGoal( Vector3 ownerPos, Vector3 facing )
	{
		// Out from underfoot.
		var away = (GlobalPosition - ownerPos).Flat();
		if ( away.Length() < 1.3f ) return ownerPos + (away.IsNearlyZero() ? -facing : away.SafeNormal()) * 2.6f;
		if ( ownerStill < 2.5f ) { nextIdle = Rng.Float( 1f, 2.5f ); idleSpot = default; return FollowSlot( ownerPos, facing ); }
		// The robot stands still: poke about near it, never in front of its sights.
		if ( nextIdle <= 0f || idleSpot == default )
		{
			nextIdle = Rng.Float( 3.5f, 7f );
			var right = facing.Cross( Vector3.Up ).SafeNormal();
			if ( Rng.Float() < 0.25f ) slotSide = -slotSide;   // mostly keeps to its side
			var dir = (-facing * 0.4f + right * slotSide).SafeNormal().Rotated( Vector3.Up, MathX.Rad( Rng.Float( -40f, 40f ) ) );
			if ( dir.Dot( facing ) > 0.5f ) dir = -dir;
			idleSpot = Nav.Closest( this, ownerPos + dir * Rng.Float( 2.5f, 4.5f ) );
			if ( idleSpot == Vector3.Zero ) idleSpot = FollowSlot( ownerPos, facing );
		}
		return idleSpot;
	}

	/// <summary> Further behind, faster: walking pace up close, up to <see cref="SprintScale"/> x far off or keeping up with a runner. </summary>
	float CatchUpScale( Vector3 ownerPos )
	{
		var behind = (ownerPos - GlobalPosition).Flat().Length();
		var far = 1f + (SprintScale - 1f) * MathX.Clamp( (behind - FollowDistance) / 8f, 0f, 1f );
		var keep = behind > FollowDistance ? ownerVelocity.Length() * 1.15f / MathF.Max( 0.1f, MoveSpeed * S ) : 0f;
		return MathX.Clamp( MathF.Max( far, keep ), 1f, SprintScale );
	}

	void PickTarget( Vector3 ownerPos, bool guarding )
	{
		if ( AllyMode == ModeAttack )
		{
			currentEnemy = AttackTarget;
			if ( EnemyDead( currentEnemy ) ) { AllyMode = ModeFollow; currentEnemy = null; }
			return;
		}
		if ( currentEnemy is not null && EnemyDead( currentEnemy ) ) { currentEnemy = null; nextTargetScan = 0f; }
		if ( nextTargetScan > 0f ) return;
		nextTargetScan = 0.3f;
		var center = AllyMode == ModeHold ? HoldPoint : ownerPos;
		var range = AllyMode == ModeHold ? 10f : guarding ? GuardRange : LeashRange;
		Node3D best = null;
		var bestScore = float.MaxValue;
		foreach ( var c in Enemies() )
		{
			if ( EnemyDead( c ) ) continue;
			var fromCenter = (c.GlobalPosition - center).Flat().Length();
			// The one it is on gets a little longer leash, so it doesn't drop it at the line.
			if ( fromCenter > range + (c == currentEnemy ? 3f : 0f) ) continue;
			var rise = LowestRise( c );
			if ( rise > HarpoonRise ) continue;
			var score = (c.GlobalPosition - GlobalPosition).Flat().Length() * 0.6f + fromCenter * 0.8f;
			if ( fromCenter < 4f ) score -= 3f;                 // on the robot: first
			if ( c == currentEnemy ) score -= 4f;               // sticks with its pick
			if ( rise > ReachHeight * S ) score += 2f;           // only the laser reaches it
			if ( score < bestScore ) { bestScore = score; best = c; }
		}
		currentEnemy = best;
	}

	/// <summary> Not getting anywhere: plan again, then step aside, then pop back to the robot. </summary>
	void WatchProgress( bool wantsMove, Vector3 goal, Vector3 ownerPos, Vector3 facing )
	{
		if ( !wantsMove ) { stuckTime = 0f; progressAt = GlobalPosition; progressTimer = 0f; return; }
		if ( progressTimer < 0.6f ) return;
		var moved = (GlobalPosition - progressAt).Flat().Length();
		stuckTime = moved < 0.35f ? stuckTime + (float)progressTimer : 0f;
		progressAt = GlobalPosition;
		progressTimer = 0f;
		if ( stuckTime <= 0f ) return;
		if ( stuckTime < 1.5f ) agent.MoveTo( goal, force: true );
		else if ( stuckTime < 3.2f && Nav.RandomPoint( this, GlobalPosition, 2.5f ) is { } aside ) agent.MoveTo( aside, force: true );
		else if ( AllyMode == ModeFollow ) PopTo( ownerPos, facing );
	}

	bool SeenBy( PlayerSurvivor owner )
	{
		var eye = owner.RealPosition + Vector3.Up * 1.6f;
		var to = GlobalPosition + Vector3.Up * 0.5f - eye;
		if ( to.SafeNormal().Dot( owner.Controller.EyeAngles.Forward ) < 0.55f ) return false;
		return !Trace.Ray( this, eye, eye + to, Layers.World ).Hit;
	}

	void PopTo( Vector3 ownerPos, Vector3 facing )
	{
		var right = facing.Cross( Vector3.Up ).SafeNormal();
		var spot = Nav.Closest( this, ownerPos - facing * 2.5f + right * slotSide * 1.5f );
		if ( spot == Vector3.Zero || (spot - ownerPos).Length() > 6f ) spot = Nav.Closest( this, ownerPos );
		if ( spot == Vector3.Zero ) return;
		for ( var i = 0; i < 10; i++ ) WaterBubble.Create( GlobalPosition + Vector3.Up * 0.4f + Rng.InSphere( 0.6f ), Rng.Float( 0.2f, 0.5f ), 0f, Rng.Float( 0.5f, 1f ) );
		agent.Stop();
		agent.SetAgentPosition( spot );
		for ( var i = 0; i < 10; i++ ) WaterBubble.Create( spot + Vector3.Up * 0.4f + Rng.InSphere( 0.6f ), Rng.Float( 0.2f, 0.5f ), Rng.Float( 0f, 0.1f ), Rng.Float( 0.5f, 1f ) );
		for ( var i = 0; i < LegCount; i++ ) feet[i] = null;
		bodyZ = float.NaN;
		stuckTime = 0f;
		settling = false;
		Teleports++;
	}
}
