using Godot;

/// <summary>
/// The oil slick sting ray (user's design, reworked for the no dumping theme in issue #64; the wreck site and Atlantis,
/// from the second stage, at most <see cref="WaveDirector.MaxStingrays"/> alive): an alien ray with a black oily back and a
/// rainbow sheen that glides low over the sea bed leaking fuel, leaving a thin trail of <see cref="OilSlick"/> that slows
/// players, sneaking up on them (watched from afar it lies still in its own slick with only its eyes showing, and comes
/// round behind). The Flint Flick (replaces the zap): it rears up, scrapes the lump of alien flint in its tail in a shower
/// of sparks and flicks a fireball; a direct hit sets the player on fire, and the sparks light any slick where it bursts.
/// From further off it flaps up above the player, then nose dives at them spinning inside a whirlpool (taking half damage
/// while it dives) and splashes a puddle of oil where it pulls out. Its eyes are the weak spots.
///
/// The ground (user's ask: some mobs glitch into it): its height comes from the highest ground under its nose, wing tips,
/// tail and the spot it is heading to (rays and the worked out terrain height, whichever is higher), it tilts to the
/// slope, and it is never let below that ground; walls are felt ahead with a sphere and slid along.
/// </summary>
public partial class Stingray : Creature
{
	public override bool OwnGore => true;   // its own full death burst (MobBurst)
	public override string Voice => "spot_ray";
	public static readonly List<Stingray> All = new();

	public float Speed = 3.6f;              // m/s gliding
	public float CruiseHeight = 0.34f;      // body centre over the highest ground under it
	public const float MinClear = 0.14f;    // never lower than this over the ground (centre)
	public float FlickRange = 7f;           // flat distance it starts a Flint Flick from
	public float FlickDamage = 12f;         // a direct hit (and the burn affliction)
	public float FlickCooldown = 4.2f;
	public float FlickSpeed = 13f;          // the fireball's speed
	public float FlickSize = 1f;            // the fireball's size (the king's is bigger)
	public const float FlickWindup = 0.7f;
	// The oil it leaks: the trail (a slick every `TrailSpacing` m), the puddle where a dive pulls out, the slick it hides in.
	public float TrailSpacing = 2.2f, TrailRadius = 0.7f, TrailLife = 8f;
	public float SplashRadius = 1.6f, SplashLife = 14f, HideRadius = 1.1f;
	public float DiveMin = 4.5f, DiveMax = 12f;
	public float DiveHeight = 6.5f;         // how high over the player's floor it climbs
	public float DiveSpeed = 13f;
	public float DiveDamage = 26f;
	public float DiveCooldown = 8.5f;
	public float DiveHitRadius = 1.25f;
	public const float ClimbTime = 1.8f, AimTime = 0.45f;
	public float ClimbSeconds = ClimbTime;
	public float DiveShove = 6f;
	public const float DiveDamageScale = 0.5f;   // user's ask: half damage while nose diving
	public float EyeMultiplier = 2.2f;
	/// <summary> How much bigger than a sting ray it is (King Raymond IV is a few times bigger). </summary>
	public float Size = 1f;
	/// <summary> King Raymond IV: a boss with three more attacks (<see cref="StingrayKing"/>). </summary>
	protected bool King;
	/// <summary> The lowest its middle may go over the ground. </summary>
	float Clear => MinClear * Size;

	/// <summary> Tests: Flint Flicks, dives that landed, oil splashes and hides, lowest clearance over the ground seen. </summary>
	public static int Flicks, DiveHits, Dives, Splashes, Hides;
	public static float LowestClearance = 99f;
	public static string LowestWhen = "", LowestWhere = "";
	public static bool TrackClearance;   // tests: measure it every frame (five rays a frame)

	// The king's own acts come after the sting ray's (sent online by number).
	enum Act { Prowl, Flick, Climb, Aim, Dive, Recover, BombClimb, BombMark, BombRun, Burrow, Buried, Erupt, ShockRise, ShockSlam, SpillRun, SparkRise, Break, RainRise, Rain, Call }
	Act act = Act.Prowl;
	TimeSince sinceAct = 99f, sinceFlick = 99f, sinceDive = 99f, sinceHit = 99f, sinceGround = 99f, sincePuff;
	bool struck, watched;
	float phase;
	Vector3 velocity, diveDir;
	float ySpeed;

	// The ground under it: the highest of its samples, and the slope (pitch, roll) it tilts to.
	float groundMax, groundPitch, groundRoll;
	float rayGround = float.MinValue;
	/// <summary> In the ship (looked at with the rays): its floor rays start at the body's height, not a raised nose's. </summary>
	bool inShip;
	/// <summary> In the ship: the floor straight under its middle and the ceiling over it (from the last rays). </summary>
	float shipFloor, shipCeiling = float.MaxValue;

	public static Stingray Spawn( Node parent, Vector3 position, float maxHealth ) =>
		Place( new Stingray { Name = "Stingray" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Setup()
	{
		BeginSetup( 370f );
		GoreSetup();
		phase = Rng.Float( 0f, MathF.Tau );
		sinceFlick = Rng.Float( 0f, FlickCooldown );
		sinceDive = Rng.Float( 2f, DiveCooldown );
		Build();
		lastPos = GlobalPosition;
		lastYaw = GlobalBasis.GetEuler().Y;
		SampleGround();
		// Spawned in the air or the sand: settle onto the ground at once.
		var y = MathF.Max( GlobalPosition.Y, groundMax + CruiseHeight );
		GlobalPosition = GlobalPosition with { Y = MathF.Min( y, groundMax + CruiseHeight + 1.5f * Size ) };
		if ( King ) KingSetup();
	}

	/// <summary> Whether it is nose diving (half damage). </summary>
	public bool Diving => act is Act.Aim or Act.Dive;
	public override float AreaDamageScale => Diving ? DiveDamageScale : 1f;
	public bool Charging => act == Act.Flick && sinceAct < FlickWindup;
	public float Charge => charge;
	public bool Watched => watched;
	public float GroundUnder => groundMax;
	/// <summary>
	/// Tests: the lowest point of the disc (its belly or a wing tip, with the most the wings dip as they wave) over the
	/// ground under it.
	/// </summary>
	/// <summary> In the ship: the deck's height under a point, on the heeled plane through the floor under its middle. </summary>
	float DeckAt( Vector3 w )
	{
		var n = ShipWreck.Turn * Vector3.Up;
		var p = GlobalPosition;
		return shipFloor - (n.X * (w.X - p.X) + n.Z * (w.Z - p.Z)) / MathF.Max( n.Y, 0.2f );
	}

	public float Clearance
	{
		get
		{
			var lowest = float.MaxValue;
			var dip = 0.11f * 1.6f + 0.16f * MathF.Abs( bankV ) + 0.34f * droop;
			foreach ( var (p, d) in new[] { (new Vector3( 0f, -0.06f, 0f ), 0f), (new Vector3( -HalfSpan, 0f, 0.12f ), dip), (new Vector3( HalfSpan, 0f, 0.12f ), dip), (new Vector3( 0f, 0f, -HalfLength ), 0f), (new Vector3( 0f, 0f, HalfLength ), 0f) } )
			{
				var w = body.GlobalTransform * p;
				// In the ship against its deck: its wings may brush the saloon's tables (kept clear of them it was lifted out through the roof).
				lowest = MathF.Min( lowest, w.Y - d * ModelScale - (inShip ? DeckAt( w ) : Ground( w )) );
			}
			return lowest;
		}
	}

	// ---- The ground ----

	/// <summary> The ground under a point: a ray down (the wreck's decks, rocks) or the worked out terrain, whichever is higher. </summary>
	float Ground( Vector3 at, bool ray = true )
	{
		var g = Sculpt.GroundAt( at );
		// In the heeled ship the worked out ground is its deck's plane (the sand under the hull let a banked wing into the deck between rays).
		if ( inShip ) g = MathF.Max( g, DeckAt( at ) );
		if ( ray ) g = MathF.Max( g, Sculpt.FloorBelow( this, at + Vector3.Up * 0.6f, 30f ) );
		return g == float.MinValue ? at.Y - 30f : g;
	}

	/// <summary>
	/// Looks at the ground under its nose, wing tips, tail and where it is heading. Each point must clear its own ground
	/// where it really is (tilted, a wing tip dipping as it waves), so the highest need sets how low the middle may go;
	/// the slope sets its tilt. Rays every tenth of a second; the worked out terrain every frame.
	/// </summary>
	void SampleGround()
	{
		var p = GlobalPosition;
		var pose = body is not null && IsInstanceValid( body ) ? body.GlobalTransform : GlobalTransform.ScaledLocal( Vector3.One * ModelScale );
		var dip = (0.11f * 1.6f + 0.16f * MathF.Abs( bankV ) + 0.34f * droop + 0.42f * MathF.Abs( stroke )) * ModelScale;
		var rays = sinceGround > 0.1f;
		if ( rays )
		{
			sinceGround = 0f;
			inShip = ShipWreck.Placed && ShipWreck.Inside( p );
			if ( inShip )
			{
				shipFloor = Sculpt.FloorBelow( this, p, 30f );
				var up = Trace.Ray( this, p, p + Vector3.Up * 30f, Layers.World );
				shipCeiling = up.Hit ? up.HitPosition.Y : float.MaxValue;
			}
		}
		var need = float.MinValue;
		float Need( Vector3 local, float extra )
		{
			var w = pose * local;
			// Under a ceiling (the ship, 12/7) a nose pitched up through it found the deck above as its ground, and the
			// king was lifted out through the roof: there the rays start at the body's height.
			var from = inShip ? p.Y : MathF.Max( w.Y, p.Y );
			var g = Ground( w with { Y = from }, rays );
			// Where this point will be in a moment too (a wing tip swinging onto a rock between rays).
			if ( rays && velocity.LengthSquared() > 0.25f ) g = MathF.Max( g, Ground( (w + velocity.Flat() * 0.3f) with { Y = from }, true ) );
			// The middle has to be this high for this point to clear its ground.
			need = MathF.Max( need, g - (w.Y - pose.Origin.Y) + extra );
			return g;
		}
		var hN = Need( new Vector3( 0f, 0f, -HalfLength ), 0f );
		var hT = Need( new Vector3( 0f, 0f, HalfLength ), 0f );
		var hL = Need( new Vector3( -HalfSpan, 0f, 0.3f ), dip );
		var hR = Need( new Vector3( HalfSpan, 0f, 0.3f ), dip );
		Need( new Vector3( 0f, -0.06f, 0f ), 0f );
		need = MathF.Max( need, Ground( p + velocity.Flat() * 0.45f, rays ) );
		if ( rays ) rayGround = need;
		// Between rays: the analytic heights, never below what the last rays saw near here.
		groundMax = rays ? need : MathF.Max( need, rayGround - 0.05f );
		// In the ship (12/7): tables and chandeliers under a wing tip ratcheted it up until its nose found the deck above
		// and it was lifted out through the roof. There its ground is at most a little over the floor under its middle.
		if ( inShip ) groundMax = MathF.Min( groundMax, shipFloor + 1.2f * Size );
		var s = ModelScale;
		groundPitch = MathX.Clamp( MathF.Atan2( hN - hT, 2f * HalfLength * s ), -0.45f, 0.45f );
		groundRoll = MathX.Clamp( MathF.Atan2( hR - hL, 2f * HalfSpan * s ), -0.45f, 0.45f );
	}

	// ---- Every frame ----

	public override void _Process( double delta )
	{
		if ( health is null || body is null ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		SampleGround();
		if ( !IsDead && !Frozen ) Think( dt );
		Pose( dt );
		KeepOut();
		OilFrame( dt );
		if ( King ) KingFrame( dt );
		GoreFrame( dt );
		if ( TrackClearance && !IsDead && !Puppet && !Underground && Clearance is var clear && clear < LowestClearance ) { LowestClearance = clear; LowestWhen = $"{act}{(watched ? " watched" : "")} at {(float)sinceAct:0.00} s"; LowestWhere = inShip ? "in the ship" : "outside"; }
	}

	/// <summary>
	/// After posing: the pose (a pitch or roll spring, the dive's turn coming back) can swing a wing tip or the tail lower
	/// than the height was worked out for, so look again with the new pose and lift it clear.
	/// </summary>
	void KeepOut()
	{
		if ( IsDead || Puppet || Underground || body is null ) return;
		SampleGround();
		// Under the ship's ceilings, never up through them.
		var over = GlobalPosition.Y - (shipCeiling - 0.6f * Size);
		if ( inShip && over > 0f )
		{
			GlobalPosition += Vector3.Down * over;
			body.GlobalPosition += Vector3.Down * over;
			ySpeed = MathF.Min( ySpeed, 0f );
		}
		var lift = groundMax + Clear - GlobalPosition.Y;
		if ( lift <= 0f ) return;
		GlobalPosition += Vector3.Up * lift;
		body.GlobalPosition += Vector3.Up * lift;
		ySpeed = MathF.Max( ySpeed, 0f );
	}

	/// <summary> Its nose leads the dive: the player is hit within <see cref="DiveHitRadius"/> of the line from its middle to its nose. </summary>
	float DiveReach( Vector3 chest )
	{
		var p = GlobalPosition;
		var nose = p + diveDir * HalfLength * ModelScale;
		var seg = nose - p;
		var t = MathX.Clamp( (chest - p).Dot( seg ) / MathF.Max( seg.LengthSquared(), 1e-4f ), 0f, 1f );
		return chest.DistanceTo( p + seg * t );
	}

	void Think( float dt )
	{
		var prey = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		var pos = GlobalPosition;
		var wish = Vector3.Zero;
		var wantY = groundMax + CruiseHeight;
		if ( prey is null ) { watched = false; if ( act != Act.Prowl ) End(); }
		else
		{
			var feet = Seen( prey );
			var chest = feet + Vector3.Up * 1.1f;
			var flat = (feet - pos).Flat();
			var dist = flat.Length();
			var dir = flat.SafeNormal();
			var a = (float)sinceAct;
			switch ( act )
			{
				case Act.Prowl:
				{
					// Sneaking: from afar it comes round behind the player, and freezes flat while they look at it.
					watched = !King && dist > 4f && IsWatched( prey, pos );
					var target = feet;
					if ( dist > MathF.Max( 6f, FlickRange + 3f ) ) target = feet - ViewForward( prey ).Flat().SafeNormal() * FlickRange * 1.15f;
					var to = (target - pos).Flat();
					var way = to.SafeNormal();
					// Watched: it lies still in its own slick, only its eyes showing.
					if ( watched ) wantY = groundMax + Clear + 0.03f * Size;
					var speed = watched ? 0f : Speed;
					var keep = King ? FlickRange * 0.75f : 3.2f;
					wish = dist > keep ? way * speed : -dir * 0.6f;
					Face( dist > FlickRange * 1.15f ? way : dir, 2.4f / MathF.Sqrt( Size ), dt );
					var free = prey.Controller is { Scripted: false };
					if ( King ) { KingChoose( prey, dist, free ); break; }
					if ( free && !watched && dist < FlickRange && sinceFlick > FlickCooldown && MathF.Abs( chest.Y - pos.Y ) < 4f ) Begin( Act.Flick );
					else if ( dist > DiveMin && dist < DiveMax && sinceDive > DiveCooldown && !watched && SkyClear( pos, DiveHeight + 1f ) ) Begin( Act.Climb );
					break;
				}
				case Act.Flick:
				{
					// It rears up and scrapes the flint in its tail (the sparks are in OilFrame); then the flick.
					Face( dir, 5f, dt );
					wantY = MathF.Max( wantY, groundMax + CruiseHeight + 0.3f * Size );
					wish = dist < 2.5f * Size ? -dir * 1.2f : Vector3.Zero;
					if ( !struck && a >= FlickWindup ) { struck = true; Flick( chest, prey.Controller?.Velocity ?? Vector3.Zero ); }
					if ( a > FlickWindup + 0.6f ) Begin( Act.Recover );
					break;
				}
				case Act.Climb:
				{
					// Flapping up above the player, keeping a few metres off.
					Face( dir, 3f, dt );
					var floor = Ground( feet, false );
					wantY = MathF.Max( floor, groundMax ) + DiveHeight;
					wish = dist < DiveMin ? -dir * 2.6f : dist > DiveMin + 2.5f * Size ? dir * 2.6f : Vector3.Zero;
					var high = pos.Y > wantY - 0.5f;
					var roof = Trace.Ray( this, pos, pos + Vector3.Up * 1.2f * Size, Layers.World ).Hit;
					if ( (high && a > 0.7f) || a > ClimbSeconds || roof ) Begin( Act.Aim );
					break;
				}
				case Act.Aim:
				{
					// Hanging above, nose turning down at the player, starting to spin in its whirlpool.
					Face( dir, 4f, dt );
					wantY = pos.Y;
					diveDir = (chest - pos).SafeNormal();
					if ( a > AimTime ) Begin( Act.Dive );
					break;
				}
				case Act.Dive:
				{
					// Down along its path, steering a little after the player while they are still ahead.
					var toChest = chest - pos;
					if ( toChest.Dot( diveDir ) > 0.5f )
					{
						var want = toChest.SafeNormal();
						var angle = diveDir.AngleTo( want );
						if ( angle > 0.001f ) diveDir = diveDir.Slerp( want, MathF.Min( 1f, 1.1f * dt / angle ) ).Normalized();
					}
					velocity = diveDir * DiveSpeed;
					if ( !struck && DiveReach( chest ) < DiveHitRadius ) { struck = true; DiveHit( prey, chest ); }
					var next = pos + velocity * dt;
					var wall = Trace.Sphere( this, 0.3f * Size, pos, next + diveDir * 0.4f * Size, Layers.World );
					var floorNext = Ground( next, true );
					// Out before any of it (the nose, a wing tip as it spins: groundMax is worked out from its pose) reaches the ground.
					if ( next.Y < MathF.Max( floorNext + 0.75f * Size, groundMax + Clear ) || wall.Hit || a > 1.8f ) { PullOut( floorNext ); break; }
					GlobalPosition = Sculpt.InBounds( next );
					return;
				}
				case Act.Recover:
				{
					// Pulled out low, skidding on and settling to the sand.
					Face( velocity.Flat().IsNearlyZero() ? dir : velocity.Flat(), 2f, dt );
					if ( a > 1f ) End();
					break;
				}
				default:
					// The king's own attacks; true when it placed itself this frame.
					if ( KingThink( prey, feet, chest, dist, dir, a, dt, ref wish, ref wantY ) ) return;
					break;
			}
		}

		Move( wish, wantY, dt );
	}

	/// <summary> Moves it: across on its velocity (walls slid along), up and down on a spring to the height it wants, never into the ground. </summary>
	void Move( Vector3 wish, float wantY, float dt )
	{
		var rate = act == Act.Recover ? 1.2f : act is Act.Climb or Act.BombClimb ? 2.5f : 3f;
		var flatV = velocity.Flat().Lerp( wish.Flat(), 1f - MathF.Exp( -rate * dt ) );
		// Keep clear of other rays and of the player's body (except in its attacks).
		var p = GlobalPosition;
		void KeepOff( Stingray other )
		{
			if ( other == this || other.IsDead ) return;
			var away = (p - other.GlobalPosition).Flat();
			var d = away.Length();
			var room = 1.2f * (Size + other.Size);
			if ( d < room && d > 0.01f ) flatV += away / d * (room - d) * 3f * dt;
		}
		foreach ( var other in All ) KeepOff( other );
		foreach ( var other in KingRaymond.All ) KeepOff( other );
		// Walls ahead: feel with a small sphere at body height and slide along (the floor itself is the height's job).
		if ( flatV.LengthSquared() > 0.01f )
		{
			var from = p + Vector3.Up * 0.12f * Size;
			var hit = Trace.Sphere( this, 0.28f * Size, from, from + flatV.SafeNormal() * 1.1f * Size, Layers.World );
			if ( hit.Hit && MathF.Abs( hit.Normal.Y ) < 0.6f ) flatV = flatV.Slide( hit.Normal.Flat().SafeNormal() );
		}
		velocity = new Vector3( flatV.X, 0f, flatV.Z );
		var next = p + velocity * dt;
		// Up and down: a soft spring to the height it wants.
		var climbing = act is Act.Climb or Act.BombClimb;
		var k = climbing ? 2.2f : act is Act.Flick or Act.ShockRise ? 3.4f : 2.4f;
		var scale = MathF.Sqrt( Size );
		ySpeed = MathX.Lerp( ySpeed, (wantY - p.Y) * k, 1f - MathF.Exp( -6f * dt ) );
		ySpeed = MathX.Clamp( ySpeed, -4f * scale, (climbing ? 5.5f : 3f) * scale );
		next.Y = p.Y + ySpeed * dt;
		// Never into the ground.
		var floor = MathF.Max( groundMax, Ground( next, false ) );
		if ( next.Y < floor + Clear ) { next.Y = floor + Clear; ySpeed = MathF.Max( ySpeed, 0f ); }
		GlobalPosition = Sculpt.InBounds( next );
		// Gliding low and fast it stirs up a little sand.
		if ( act == Act.Prowl && !watched && sincePuff > 0.18f && velocity.Length() > 1.5f && next.Y - floor < CruiseHeight + 0.15f * Size )
		{
			sincePuff = 0f;
			var side = Rng.Float() < 0.5f ? -1f : 1f;
			var at = body.GlobalTransform * new Vector3( side * HalfSpan * 0.8f, -0.05f, 0.25f );
			at.Y = floor + 0.05f;
			GpuFx.SandPuff( at, (Vector3.Up * 0.3f + Rng.InSphere( 0.3f ).Flat()) * 0.6f * Size, new Color( 0.62f, 0.58f, 0.5f, 0.55f ), Rng.Float( 3f, 6f ) * Size, Rng.Float( 0.6f, 1.1f ) );
		}
	}

	/// <summary> The dive ends near the ground or at a wall: it flattens out low, skidding on (and kicking up sand). </summary>
	void PullOut( float floor )
	{
		Begin( Act.Recover );
		var p = GlobalPosition;
		p.Y = MathF.Max( MathF.Max( p.Y, floor + Clear + 0.1f * Size ), groundMax + Clear );
		GlobalPosition = Sculpt.InBounds( p );
		velocity = diveDir.Flat().SafeNormal() * DiveSpeed * 0.35f;
		ySpeed = 0f;
		for ( var i = 0; i < 14 * Size; i++ )
		{
			var dir = (Rng.OnSphere().Flat() + Vector3.Up * 0.5f).SafeNormal();
			GpuFx.SandPuff( p with { Y = floor + 0.08f } + Rng.InSphere( 0.5f * (Size - 1f) ).Flat(), dir * Rng.Float( 0.6f, 1.8f ) * Size, new Color( 0.62f, 0.58f, 0.5f, 0.7f ), Rng.Float( 5f, 10f ) * Size, Rng.Float( 0.7f, 1.3f ) );
		}
		Sfx.Play( "land", p, 0.8f, 0.7f / MathF.Sqrt( Size ) );
		if ( King ) DiveShock( p with { Y = floor } );
	}

	static Vector3 ViewForward( PlayerSurvivor p ) => p.Controller is { } c ? new Angles( c.EyeAngles.Pitch, c.EyeAngles.Yaw, 0f ).Forward : Vector3.Forward;

	/// <summary> Is the player looking its way (and can see it)? </summary>
	bool IsWatched( PlayerSurvivor prey, Vector3 at )
	{
		if ( prey.Controller is not { } c ) return false;
		var eye = c.GlobalPosition + Vector3.Up * 1.6f;
		var to = (at - eye).SafeNormal();
		return ViewForward( prey ).Dot( to ) > 0.82f;
	}

	/// <summary> Where the flint is (the lump on its tail), or its back if the tail is gone. </summary>
	public Vector3 FlintAt => barb is not null && IsInstanceValid( barb ) && barb.IsInsideTree() && !tailGone ? barb.GlobalPosition : body.GlobalTransform * new Vector3( 0f, 0.1f, HalfLength * 0.8f );

	/// <summary> The Flint Flick: a fireball off the flint at the player's chest (leading them a little). </summary>
	void Flick( Vector3 chest, Vector3 lead )
	{
		sinceFlick = 0f;
		Flicks++;
		var from = FlintAt + Vector3.Up * 0.25f * Size;
		var flight = from.DistanceTo( chest ) / FlickSpeed;
		var aim = chest + lead.Flat() * flight * 0.5f;
		var v = (aim - from) / MathF.Max( flight, 0.05f );
		v.Y += 2.5f * flight * 0.5f;   // the fireball's arc
		FlintFireball.Flick( this, from, v, Puppet ? 0f : FlickDamage, FlickSize );
	}

	void DiveHit( PlayerSurvivor prey, Vector3 chest )
	{
		DiveHits++;
		if ( prey.Health is { } h ) h.OnDamage( new DamageInfo { Damage = DiveDamage, Attacker = this, Position = chest, Origin = GlobalPosition } );
		if ( prey.Controller is { } c )
		{
			if ( !c.Scripted ) { c.Jump( Vector3.Up * DiveShove / 3f ); c.Velocity += diveDir.Flat().SafeNormal() * DiveShove; }
			c.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.8f );
		}
		Sfx.Play( "crab_snap", chest, 1f, 0.6f );
		Sfx.Play( "hit_flesh", chest, 0.9f, 0.7f );
	}

	void Begin( Act next )
	{
		act = next;
		sinceAct = 0f;
		struck = false;
		switch ( next )
		{
			case Act.Flick: sinceFlick = 0f; Sfx.Play( "flint_scrape", GlobalPosition, 0.9f, Rng.Float( 0.95f, 1.1f ) / MathF.Sqrt( Size ) ); if ( King ) Say( "FLINT FLICK!" ); break;
			case Act.Climb: sinceDive = 0f; Sfx.Play( "swim", GlobalPosition, 0.8f, 0.7f ); if ( King ) Say( "ROYAL DIVE!" ); break;
			case Act.Aim: Sfx.Play( "whirlpool", GlobalPosition, 0.7f, 1.4f / MathF.Sqrt( Size ) ); break;
			case Act.Dive: Dives++; Sfx.Play( "dive_whoosh", GlobalPosition, 1f, 1.2f / MathF.Sqrt( Size ) ); break;
			default: KingBegin( next ); break;
		}
	}

	void End() { act = Act.Prowl; sinceAct = 0f; }

	/// <summary> Tests: start an attack now. </summary>
	public void ForceFlick() { sinceFlick = 99f; Begin( Act.Flick ); }
	public void ForceDive() { sinceDive = 99f; Begin( Act.Climb ); }
	/// <summary> Tests: back to gliding, its attacks just used. </summary>
	public void Calm() { End(); sinceDive = 0f; sinceFlick = 0f; KingCalm(); }

	/// <summary> Nothing over it this high (room to climb). </summary>
	bool SkyClear( Vector3 at, float height ) => !Trace.Ray( this, at + Vector3.Up * 0.3f * Size, at + Vector3.Up * height, Layers.World ).Hit;
	public string ActName => act.ToString();

	// ---- Online: a joiner's copy draws the host's attacks ----

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( struck ? 1f : 0f );
		s.Add( diveDir.X ); s.Add( diveDir.Y ); s.Add( diveDir.Z );
		s.Add( watched ? 1f : 0f );
		if ( King ) KingWrite( s );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 7 ) return;
		var next = (Act)(int)s[0];
		var changed = next != act;
		if ( changed ) { act = next; if ( next is Act.Flick or Act.Climb or Act.Aim or Act.Dive ) Begin( next ); }
		NetTimer( ref sinceAct, s[1], changed );
		var nowStruck = s[2] > 0.5f;
		if ( act == Act.Flick && nowStruck && !struck ) PuppetFlick();
		struck = nowStruck;
		diveDir = new Vector3( s[3], s[4], s[5] );
		watched = s[6] > 0.5f;
		if ( King && s.Length > 7 ) KingRead( s[7..] );
	}

	/// <summary> A joiner's copy: the host's Flint Flick went off. A harmless fireball at the nearest robot (the host's lands the hit). </summary>
	void PuppetFlick()
	{
		var target = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		if ( target is null ) return;
		Flick( target.RealPosition + Vector3.Up * 1.1f, Vector3.Zero );
	}

	// ---- Hits ----

	/// <summary> The eyes are the weak spots. </summary>
	public override bool WeakSpot( int index ) => index is 2 or 3;

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;
		if ( IsDead ) return;
		NoteShot( direction, position, origin );
		sinceHit = 0f;
		var weak = index is 2 or 3;
		var scale = (weak ? EyeMultiplier : 1f) * (Diving ? DiveDamageScale : 1f) * (King && index == 7 && CrownLoose ? CrownBonus : 1f);
		var wasAlive = !IsDead;
		if ( !Lethal( damage * scale ) ) HitGore( index, damage * scale, position, direction );
		health.OnDamage( new DamageInfo { Damage = damage * scale, Position = position, Origin = origin, Attacker = shooter } );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, weak, scoreHit );
	}

	protected override void OnDied()
	{
		RaiseKilled();
		if ( zapLight is not null ) zapLight.Visible = false;
		OilSlick.ClearFrom( this );
		if ( vortex is not null ) vortex.Visible = false;
		if ( King )
		{
			KingDied();
			// The king swells and bursts like the Kraken (user's ask) before he falls apart.
			var look = new BossBurst.Look { Goo = GooColor, Flesh = new[] { BellyColour, new Color( 0.85f, 0.45f, 0.5f ), SandColour }, Gibs = Gibs, Size = Size * 0.6f, Guts = 4 };
			BossBurst.Swell( this, body, () => body.GlobalPosition, look, () =>
			{
				var core = body.GlobalPosition;
				FallApart( lastShotDirection );
				BossBurst.Explode( this, core, GlobalPosition, lastShotDirection, look, "King R. Rockefeller IV" );
				QueueFree();
			} );
			return;
		}
		FallApart( lastShotDirection );
		QueueFree();
	}
}
