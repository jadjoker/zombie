using Godot;

/// <summary>
/// Captain-Bot's numbers (user's ask 12/11): the Chain Shot Cannon (slot 1), the Anchor Flail (slot 2, KrakenAnchor.cs,
/// moved from Kraken-Bot with its whole tree) and Drop Anchor on mouse 4 (JetpackCaptain.cs).
/// </summary>
public static class CaptainFx
{
	// ---- Chain Shot Cannon: two iron balls on a chain, spinning as they fly at the enemy nearest the crosshair. The first
	// ball hits it, then the chain swings the second ball into the nearest other enemy (or round the same one again). ----
	public const float BallDamage = 64f, FireRate = 1.25f, ReloadTime = 2f, ShotSpeed = 30f, ShotGravity = 2.5f, SpinRate = 16f;
	public const int Magazine = 4, Reserve = 40;
	public const float ChainHalf = 0.55f, BallRadius = 0.15f, ShotLife = 3f, HomeCone = 10f, HomeRange = 45f, HomeTurn = 5f;
	public const float SwingTime = 0.2f, WrapShare = 0.5f;
	public const float HeavyShotPer = 0.1f, PowderMonkeyPer = 0.06f;
	public static float TetherReach( int n ) => 7f + 1.2f * n;
	public static float HogTiedTime( int n ) => 0.35f + 0.15f * n;
	public static float KegDamage( int n ) => 12f + 6f * n;
	public const float KegRadius = 2.2f, SkipShare = 0.7f, CannonadeSpread = 9f;
	public static int CannonadeEvery( int n ) => 7 - n;
	// ---- Drop Anchor (mouse 4): a hop, then a plunge straight down that slams the floor. ----
	public const float DropCost = 30f, DropHop = 6.5f, DropHopTime = 0.28f, DropSpeed = 28f, DropRadius = 3.2f, DropDamage = 70f, DropStagger = 0.5f, DropThrow = 6f;
	public const float DeepDraftPer = 0.12f, QuickMoorPer = 0.08f, OverboardPer = 0.15f, BellPull = 16f, BellTime = 0.45f;
	public static float OverboardDaze( int n ) => 0.3f + 0.2f * n;
	public static float BellRange( int n ) => 4f + 1.5f * n;

	public static readonly Color Navy = new( 0.08f, 0.11f, 0.26f ), Gold = new( 0.95f, 0.75f, 0.25f ), Iron = new( 0.16f, 0.16f, 0.18f ),
		White = new( 0.93f, 0.93f, 0.9f ), Wood = new( 0.42f, 0.26f, 0.14f ), Red = new( 0.7f, 0.1f, 0.12f );

	/// <summary> Tests: how often each thing happened. </summary>
	public static int Shots, Homed, FirstHits, SecondHits, Wraps, Kegs, Skips, Tied, Cannonades, Drops, DropHits, Bells, Volleys;
	public static float LastBallDamage;

	/// <summary>
	/// The enemy a chain shot flies at: the one nearest the crosshair's line within `HomeCone` degrees and `HomeRange`,
	/// in sight. Null if none.
	/// </summary>
	public static Creature AimTarget( Node3D context, Vector3 eye, Vector3 aim, float cone = HomeCone )
	{
		Creature best = null;
		var bestAngle = cone;
		foreach ( var c in Creature.Everyone )
		{
			if ( !GodotObject.IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
			var to = PinballFx.AimPoint( c ) - eye;
			var d = to.Length();
			if ( d < 0.5f || d > HomeRange ) continue;
			var angle = MathX.Deg( MathF.Acos( MathX.Clamp( (to / d).Dot( aim ), -1f, 1f ) ) );
			if ( angle >= bestAngle ) continue;
			if ( Trace.Ray( context, eye, eye + to, Layers.World ).Hit ) continue;
			bestAngle = angle;
			best = c;
		}
		return best;
	}

	/// <summary> The nearest live enemy to a point within `reach`, not in `skip`, in sight of the point. </summary>
	public static Creature NearestTo( Node3D context, Vector3 at, float reach, HashSet<Creature> skip )
	{
		Creature best = null;
		var bestD = reach;
		foreach ( var c in Creature.Everyone )
		{
			if ( !GodotObject.IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || skip.Contains( c ) ) continue;
			var to = PinballFx.AimPoint( c ) - at;
			var d = to.Length();
			if ( d >= bestD ) continue;
			if ( Trace.Ray( context, at, at + to, Layers.World ).Hit ) continue;
			bestD = d;
			best = c;
		}
		return best;
	}

	/// <summary> Powder Keg: a small blast where a ball hit (hurts every enemy in it, never a robot). </summary>
	public static void Keg( Node context, Vector3 at, float damage, PlayerController owner )
	{
		Kegs++;
		var scene = context.GetTree().CurrentScene;
		var holder = new Node3D { Name = "Powder Keg", Scale = Vector3.One * 0.5f };
		scene.AddChild( holder );
		holder.GlobalPosition = at;
		RocketBlast.Spawn( holder, at );
		Fx.Expire( holder, 2f );
		Sfx.Play( "missile_boom", at, 0.6f, Rng.Float( 1.25f, 1.4f ) );
		PlayerPerks.HurtCreatures( at, KegRadius, damage, owner );
	}
}

/// <summary>
/// Captain-Bot's Chain Shot Cannon (slot 1, user's ask 12/11). Hold left click to fire: two iron balls on a chain leave
/// the muzzle spinning like a propeller and steer at the enemy nearest the crosshair. The first ball strikes it, then the
/// chain swings the second ball into the nearest other enemy (`TetherReach`); with nobody near it wraps round the same one
/// for half. Its tree: Heavy Shot, Powder Monkey, Long Tether, Hog-Tied, Powder Keg (each ball explodes), Skip Shot, Cannonade.
/// Online each machine flies its own copy of every shot; hits go through the usual shot routing (the shooter's land, the
/// host's copy only holds and dazes), like every other robot's projectiles.
/// </summary>
public partial class PlayerWeapon
{
	public bool ChainGun;
	int cannonShots;

	public static PlayerWeapon ChainCannon( int slot = 1 ) => new()
	{
		Name = "ChainCannon", DisplayName = "Chain Shot Cannon", Slot = slot, ModelName = "chaincannon", ChainGun = true,
		Damage = CaptainFx.BallDamage, FireRate = CaptainFx.FireRate, Range = CaptainFx.HomeRange, SpreadDegrees = 0f, Recoil = 2.2f,
		MagazineSize = CaptainFx.Magazine, StartingReserve = CaptainFx.Reserve, ReloadTime = CaptainFx.ReloadTime, Automatic = true,
		MuzzleFlashScale = 0f, ShakePerShot = 0.35f, FovKickPerShot = 2.5f, ShootSound = "cannon_fire",
	};

	/// <summary> Powder Monkey: loads and reloads faster. </summary>
	float PowderScale => MathF.Max( 0.5f, 1f - CaptainFx.PowderMonkeyPer * Skill( SkillId.PowderMonkey ) );

	void UpdateChainCannon( float dt, bool free )
	{
		if ( controller.In.JustPressed( "reload" ) && Ammo < MagazineSize ) StartReload();
		if ( free && controller.In.JustPressed( "attack1" ) && Ammo <= 0 && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); else Sfx.Play2D( "dry_fire" ); }
		else if ( free && controller.In.Pressed( "attack1" ) && !IsReloading && (Ammo > 0 || InfiniteAmmo) ) FireChainShot();
		if ( ViewModel is not null ) CaptainModels.PoseCannon( ViewModel, TimeSinceShot, 1f / CurrentFireRate );
	}

	/// <summary> Fires a chain shot (three in a fan on a Cannonade shot) as if clicked; the testing hook. </summary>
	public bool FireChainShot()
	{
		if ( !BotShot( 0.9f, Rng.Float( 0.92f, 1.05f ) ) ) return false;
		CaptainFx.Shots++;
		cannonShots++;
		var aim = Aim;
		// Fastball special (#97): a teammate at the cannon's mouth is fired instead of the shot.
		if ( controller.IsRemote ? TeamPlay.Loaded( controller, aim ) : TeamPlay.Fastball( controller, aim ) )
		{
			juice?.Shake( 0.5f );
			return true;
		}
		var eye = controller.Camera is { } cam && !controller.IsRemote ? cam.GlobalPosition : controller.EyeTransform.Origin;
		var from = ShotFrom( aim, 0.7f );
		var damage = CurrentDamage * (1f + CaptainFx.HeavyShotPer * Skill( SkillId.HeavyShot ));
		var volley = Skill( SkillId.Cannonade ) is var n && n > 0 && cannonShots % CaptainFx.CannonadeEvery( n ) == 0;
		if ( volley )
		{
			CaptainFx.Cannonades++;
			Sfx.Play2D( "cannon_fire", 0.8f, 0.8f, Sfx.GunBus );
			juice?.Shake( 0.5f );
		}
		var side = Vector3.Up.Cross( aim ).SafeNormal();
		if ( side == Vector3.Zero ) side = Vector3.Left;
		for ( var i = volley ? -1 : 0; i <= (volley ? 1 : 0); i++ )
		{
			var dir = i == 0 ? aim : new Basis( Vector3.Up, MathX.Rad( CaptainFx.CannonadeSpread * i ) ) * aim;
			var target = CaptainFx.AimTarget( controller, eye, dir );
			ChainShot.Fire( this, controller, from + side * 0.25f * i, dir, target, damage );
		}
		Sfx.Play2D( "anchor_chain", 0.5f, 1.4f, Sfx.GunBus );
		SeaStir.Shot( eye, 1.2f );
		return true;
	}

	/// <summary> Fire at Will (Captain-Bot's capstone): a free chain shot from the robot at an enemy (no ammo). </summary>
	public void FreeChainShot( Creature at )
	{
		var from = controller.GlobalPosition + Vector3.Up * 1.4f;
		var dir = (PinballFx.AimPoint( at ) - from).SafeNormal();
		if ( dir == Vector3.Zero ) return;
		CaptainFx.Volleys++;
		ChainShot.Fire( this, controller, from + dir * 0.6f, dir, at, CurrentDamage * (1f + CaptainFx.HeavyShotPer * Skill( SkillId.HeavyShot )) );
		Sfx.Play( "cannon_fire", from, 0.7f, Rng.Float( 1.05f, 1.2f ) );
	}
}

/// <summary>
/// One chain shot: two iron balls joined by a chain, spinning round the way it flies and steering at its target. On the
/// first enemy it meets ball A strikes and holds there while ball B swings round to the nearest other enemy; Skip Shot
/// sends the pair on again, the balls taking turns. Then it falls and fades.
/// </summary>
public partial class ChainShot : Node3D
{
	enum Phase { Fly, Swing, Fall }
	Phase phase;
	PlayerController owner;
	PlayerWeapon weapon;
	Creature target, holder, swingTo;
	Vector3 velocity, centre, aOffset, bFrom, aAt, bAt, swingTarget;
	float spin, age, swingClock, damage, fallClock;
	int skipsLeft;
	bool swingIsWrap;
	readonly HashSet<Creature> struck = new();
	Godot.Collections.Array<Rid> exclude;
	MeshInstance3D ballA, ballB;
	readonly MeshInstance3D[] links = new MeshInstance3D[7];

	public static readonly List<ChainShot> All = new();
	public bool Done => phase == Phase.Fall;

	static SphereMesh ballMesh;
	static TorusMesh linkMesh;

	public static ChainShot Fire( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 dir, Creature target, float damage )
	{
		var s = new ChainShot { Name = "Chain Shot", weapon = weapon, owner = owner, target = target, damage = damage };
		owner.GetTree().CurrentScene.AddChild( s );
		s.centre = from;
		s.GlobalPosition = from;
		s.velocity = dir * CaptainFx.ShotSpeed;
		s.spin = Rng.Float( 0f, MathF.Tau );
		s.skipsLeft = Skills.Rank( owner, SkillId.SkipShot );
		s.exclude = new Godot.Collections.Array<Rid> { owner.GetRid() };
		if ( target is not null ) CaptainFx.Homed++;
		s.Build();
		All.Add( s );
		return s;
	}

	public override void _ExitTree() => All.Remove( this );

	void Build()
	{
		ballMesh ??= new SphereMesh { Radius = CaptainFx.BallRadius, Height = CaptainFx.BallRadius * 2f, RadialSegments = 14, Rings = 7 };
		linkMesh ??= new TorusMesh { InnerRadius = 0.035f, OuterRadius = 0.065f, Rings = 10, RingSegments = 5 };
		var iron = GunKit.Paint( CaptainFx.Iron, 0.5f, 0.6f );
		ballA = new MeshInstance3D { Name = "Ball A", Mesh = ballMesh, MaterialOverride = iron, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		ballB = new MeshInstance3D { Name = "Ball B", Mesh = ballMesh, MaterialOverride = iron, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild( ballA );
		AddChild( ballB );
		for ( var i = 0; i < links.Length; i++ )
		{
			links[i] = new MeshInstance3D { Name = "Link", Mesh = linkMesh, MaterialOverride = iron, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			AddChild( links[i] );
		}
		TopLevel = true;
		Place();
	}

	public override void _PhysicsProcess( double delta )
	{
		var dt = (float)delta;
		age += dt;
		if ( !IsInstanceValid( owner ) ) { QueueFree(); return; }
		using var remoteSounds = Sfx.Remote( owner );
		switch ( phase )
		{
			case Phase.Fly: Fly( dt ); break;
			case Phase.Swing: Swing( dt ); break;
			default: Fall( dt ); break;
		}
		if ( IsQueuedForDeletion() ) return;
		Place();
	}

	/// <summary> Where the two balls are while flying: either side of the middle, turning round the way it goes. </summary>
	(Vector3 A, Vector3 B) Spun()
	{
		var fwd = velocity.SafeNormal();
		if ( fwd == Vector3.Zero ) fwd = Vector3.Forward;
		var side = Vector3.Up.Cross( fwd ).SafeNormal();
		if ( side == Vector3.Zero ) side = Vector3.Right;
		var up = fwd.Cross( side );
		var arm = (side * MathF.Cos( spin ) + up * MathF.Sin( spin )) * CaptainFx.ChainHalf;
		return (centre + arm, centre - arm);
	}

	void Fly( float dt )
	{
		spin += CaptainFx.SpinRate * dt;
		if ( target is not null && (!IsInstanceValid( target ) || target.IsDead) ) target = null;
		if ( target is not null )
		{
			// Steered at the target (a few turns a second), never slower.
			var want = (PinballFx.AimPoint( target ) - centre).SafeNormal();
			var speed = velocity.Length();
			var now = velocity / MathF.Max( 0.001f, speed );
			var angle = MathF.Acos( MathX.Clamp( now.Dot( want ), -1f, 1f ) );
			var turn = MathF.Min( angle, CaptainFx.HomeTurn * dt );
			var axis = now.Cross( want ).SafeNormal();
			if ( angle > 0.001f && axis != Vector3.Zero ) now = new Basis( axis, turn ) * now;
			velocity = now * speed;
		}
		else velocity += Vector3.Down * CaptainFx.ShotGravity * dt;
		var step = velocity * dt;
		// The spinning pair sweeps a ball the width of the chain.
		var tr = Trace.Sphere( owner, CaptainFx.ChainHalf * 0.75f, centre, centre + step, Layers.World | Layers.Creature, exclude );
		if ( tr.Hit && !tr.StartedSolid )
		{
			var at = tr.HitPosition;
			if ( SkillFx.EnemyOf( tr.Node ) is { } c ) { centre += step * tr.Fraction; FirstHit( c, tr.Node, at ); return; }
			if ( Shootables.Find( tr.Node ) is GlowBulb bulb ) bulb.ReceiveShot( 40f, tr.Node, velocity.SafeNormal(), at, owner.GlobalPosition, owner, true );
			centre += step * tr.Fraction;
			Fx.ImpactWorld( at, tr.Normal );
			Sfx.Play( "anchor_thud", at, 0.6f, Rng.Float( 1.1f, 1.25f ) );
			ToFall();
			return;
		}
		centre += step;
		if ( age > CaptainFx.ShotLife ) ToFall();
	}

	/// <summary> Ball A hits the first enemy; the chain starts swinging ball B. </summary>
	void FirstHit( Creature c, Node part, Vector3 at )
	{
		CaptainFx.FirstHits++;
		var (a, b) = Spun();
		// The ball nearer the enemy is the one that hits.
		if ( b.DistanceSquaredTo( at ) < a.DistanceSquaredTo( at ) ) (a, b) = (b, a);
		aAt = at;
		bAt = b;
		Strike( c, part, at, damage );
		holder = c;
		aOffset = IsInstanceValid( c ) ? aAt - c.GlobalPosition : Vector3.Zero;
		NextSwing();
	}

	/// <summary> Picks where the free ball swings: the nearest other enemy, else round the same one (the first time only). </summary>
	void NextSwing()
	{
		var reach = CaptainFx.TetherReach( Skills.Rank( owner, SkillId.LongTether ) );
		var next = CaptainFx.NearestTo( owner, aAt, reach, struck );
		if ( next is null && holder is not null && IsInstanceValid( holder ) && !holder.IsDead && struck.Count == 1 && !swingIsWrap )
		{
			swingIsWrap = true;
			next = holder;
		}
		if ( next is null ) { ToFall(); return; }
		swingTo = next;
		bFrom = bAt;
		swingClock = 0f;
		phase = Phase.Swing;
		Sfx.Play( "anchor_swing", aAt, 0.5f, Rng.Float( 1.4f, 1.6f ) );
	}

	void Swing( float dt )
	{
		swingClock += dt;
		if ( holder is not null && IsInstanceValid( holder ) && !holder.IsDead ) aAt = holder.GlobalPosition + aOffset;
		if ( swingTo is null || !IsInstanceValid( swingTo ) || swingTo.IsDead ) { ToFall(); return; }
		var goal = swingIsWrap && swingTo == holder ? aAt + (aAt - (swingTo.GlobalPosition + Vector3.Up * 0.4f)).SafeNormal() * -0.9f : PinballFx.AimPoint( swingTo );
		var t = MathX.Clamp( swingClock / CaptainFx.SwingTime, 0f, 1f );
		// Round in an arc about ball A, the chain swinging it.
		var lift = Vector3.Up * MathF.Sin( t * MathF.PI ) * 0.8f;
		bAt = bFrom.Lerp( goal, t * t * (3f - 2f * t) ) + lift;
		if ( t < 1f ) return;
		var wrap = swingIsWrap && swingTo == holder;
		var hitDamage = wrap ? damage * CaptainFx.WrapShare : damage;
		if ( wrap ) CaptainFx.Wraps++; else CaptainFx.SecondHits++;
		var part = (Node)(PinballFx.PartsOf( swingTo ) is { } parts && parts.Count > 0 ? NearestPartNode( parts, goal ) : null);
		var other = holder;
		var hitAt = goal;
		Strike( swingTo, part, hitAt, hitDamage );
		// Hog-Tied: the two it joined are tied up for a moment (bosses only on the shared stagger cooldown).
		var tied = Skills.Rank( owner, SkillId.HogTied );
		if ( tied > 0 )
		{
			CaptainFx.Tied++;
			var hold = CaptainFx.HogTiedTime( tied );
			if ( IsInstanceValid( swingTo ) && !swingTo.IsDead ) KrakenFx.Stagger( swingTo, hold );
			if ( other is not null && IsInstanceValid( other ) && !other.IsDead && other != swingTo ) KrakenFx.Stagger( other, hold );
		}
		// Skip Shot: the pair goes on, the ball that just hit holding and the other swinging.
		if ( !wrap && skipsLeft > 0 )
		{
			skipsLeft--;
			CaptainFx.Skips++;
			damage *= CaptainFx.SkipShare;
			holder = swingTo;
			(aAt, bAt) = (hitAt, aAt);
			aOffset = IsInstanceValid( holder ) ? aAt - holder.GlobalPosition : Vector3.Zero;
			NextSwing();
			return;
		}
		ToFall();
	}

	static Node NearestPartNode( List<CreaturePart> parts, Vector3 at )
	{
		CreaturePart best = null;
		var bestD = float.MaxValue;
		foreach ( var p in parts )
		{
			if ( !IsInstanceValid( p ) ) continue;
			var d = p.GlobalPosition.DistanceSquaredTo( at );
			if ( d < bestD ) { bestD = d; best = p; }
		}
		return best;
	}

	/// <summary> A ball's blow: like a shot on the part it hit (weak spots count), then Powder Keg's blast. </summary>
	void Strike( Creature c, Node part, Vector3 at, float amount )
	{
		struck.Add( c );
		CaptainFx.LastBallDamage = amount;
		var dir = (at - centre).SafeNormal();
		if ( dir == Vector3.Zero ) dir = velocity.SafeNormal();
		var shootable = part is not null ? Shootables.Find( part ) : null;
		if ( shootable is not null && !shootable.IsDead ) shootable.ReceiveShot( amount, part as Node3D, dir, at, owner.GlobalPosition, owner, true );
		else SkillFx.HitPart( c, amount, at - dir * 0.4f, owner );
		Fx.ImpactFlesh( at, -dir, new Color( 0.9f, 0.3f, 0.2f ) );
		Sfx.Play( "anchor_slam", at, 0.75f, Rng.Float( 1.15f, 1.3f ) );
		if ( IsInstanceValid( weapon ) ) { if ( c.IsDead ) weapon.MarkKill(); else weapon.MarkHit(); }
		if ( IsInstanceValid( c ) && !c.IsDead ) SkillFx.Shove( c, dir * 0.4f );
		var keg = Skills.Rank( owner, SkillId.PowderKeg );
		if ( keg > 0 ) CaptainFx.Keg( owner, at, CaptainFx.KegDamage( keg ) * (IsInstanceValid( weapon ) ? weapon.UpgradeScale : 1f), owner );
	}

	void ToFall()
	{
		if ( phase == Phase.Fall ) return;
		if ( phase == Phase.Fly ) (aAt, bAt) = Spun();
		phase = Phase.Fall;
		fallClock = 0f;
		velocity = velocity.Flat() * 0.2f;
	}

	void Fall( float dt )
	{
		fallClock += dt;
		velocity += Vector3.Down * 9f * dt;
		aAt += velocity * dt;
		bAt += velocity * dt;
		var fade = 1f - MathX.Clamp( (fallClock - 0.5f) / 0.5f, 0f, 1f );
		Scale = Vector3.One * MathF.Max( 0.01f, fade );
		if ( fallClock > 1f ) QueueFree();
	}

	/// <summary> Draws the balls and the chain links between them. </summary>
	void Place()
	{
		Vector3 a, b;
		if ( phase == Phase.Fly ) (a, b) = Spun();
		else { a = aAt; b = bAt; }
		var mid = (a + b) * 0.5f;
		GlobalPosition = mid;
		var s = Scale.X;
		ballA.Position = (a - mid) / s;
		ballB.Position = (b - mid) / s;
		var along = (b - a).SafeNormal();
		if ( along == Vector3.Zero ) along = Vector3.Right;
		var across = along.Cross( Vector3.Up ).SafeNormal();
		if ( across == Vector3.Zero ) across = Vector3.Forward;
		for ( var i = 0; i < links.Length; i++ )
		{
			var u = (i + 1f) / (links.Length + 1f);
			var at = a.Lerp( b, u );
			// Each link turned a quarter from the last, its ring along the chain (a torus's ring lies across its Y).
			var up = i % 2 == 0 ? across : along.Cross( across );
			links[i].Transform = new Transform3D( new Basis( along * 1.5f, up, along.Cross( up ) ), (at - mid) / s );
		}
	}
}

/// <summary> The Chain Shot Cannon: an iron naval cannon on a wooden stock with gold bands, a chain shot in the mouth. </summary>
public static class CaptainModels
{
	public static readonly Vector3 Muzzle = new( 17f, 0f, 3.2f );
	public static StandardMaterial3D Navy => GunKit.Paint( CaptainFx.Navy, 0.5f );
	public static StandardMaterial3D Gold => GunKit.Paint( CaptainFx.Gold, 0.3f, 0.85f );
	public static StandardMaterial3D Iron => GunKit.Paint( CaptainFx.Iron, 0.6f, 0.6f );
	public static StandardMaterial3D Wood => GunKit.Paint( CaptainFx.Wood, 0.8f );

	public static void Cannon( Node3D gun )
	{
		GunKit.Grip( gun, Wood, Gold );
		// The stock: a wooden carriage under the barrel.
		GunKit.Block( gun, new Vector3( 3f, 0f, 1.3f ), new Vector3( 11f, 2.4f, 1.6f ), Wood );
		GunKit.Block( gun, new Vector3( -0.6f, 0f, 1.6f ), new Vector3( 1.6f, 2.2f, 1.4f ), Wood );
		// The barrel: a body that kicks back on a shot, so it is its own node.
		var barrel = new Node3D { Name = "Barrel" };
		gun.AddChild( barrel );
		GunKit.AlongX( barrel, new Vector3( 1f, 0f, 3.2f ), 2.1f, 4f, Iron, 1.9f, 24 );
		GunKit.AlongX( barrel, new Vector3( 8f, 0f, 3.2f ), 1.9f, 10f, Iron, 1.5f, 24 );
		GunKit.Cap( barrel, new Vector3( -1.1f, 0f, 3.2f ), Vector3.Left, 2.1f, 0.6f, Iron );
		GunKit.Ball( barrel, new Vector3( -1.9f, 0f, 3.2f ), 0.8f, Iron );   // the cascabel knob
		// The muzzle swell and gold bands.
		GunKit.Band( barrel, new Vector3( 15.6f, 0f, 3.2f ), 1.75f, 1f, Iron );
		GunKit.Band( barrel, new Vector3( 16.4f, 0f, 3.2f ), 1.6f, 0.4f, Gold );
		GunKit.Band( barrel, new Vector3( 3f, 0f, 3.2f ), 2.05f, 0.5f, Gold );
		GunKit.Band( barrel, new Vector3( 9f, 0f, 3.2f ), 1.85f, 0.4f, Gold );
		GunKit.Cap( barrel, new Vector3( 16.65f, 0f, 3.2f ), Vector3.Right, 1.1f, 0.05f, GunKit.Paint( new Color( 0.03f, 0.03f, 0.04f ), 0.8f ) );
		// The chain shot waiting in the mouth: two balls peeking out, a link between.
		var shot = new Node3D { Name = "Shot", Position = new Vector3( 16.2f, 0f, 3.2f ) };
		barrel.AddChild( shot );
		GunKit.Ball( shot, new Vector3( 0f, 0.55f, 0f ), 0.5f, Iron );
		GunKit.Ball( shot, new Vector3( 0f, -0.55f, 0f ), 0.5f, Iron );
		GunKit.Rod( shot, new Vector3( 0f, 0.55f, 0f ), new Vector3( 0f, -0.55f, 0f ), 0.12f, Gold );
		// Trunnions and a touch hole with a gold anchor badge on the side.
		foreach ( var side in new[] { 1f, -1f } )
		{
			GunKit.Rod( gun, new Vector3( 4.5f, side * 1.8f, 3f ), new Vector3( 4.5f, side * 2.6f, 3f ), 0.45f, Gold );
			GunKit.Cap( gun, new Vector3( 7f, side * 1.4f, 1.3f ), new Vector3( 0f, side, 0f ), 0.9f, 0.15f, Gold );
		}
		GunKit.Ball( barrel, new Vector3( 0f, 0f, 5.2f ), 0.35f, Gold );
		GunKit.Bolts( gun, new Vector3( -1f, 1.25f, 1.1f ), new Vector3( 8f, 1.25f, 1.1f ), 4, 0.22f, Vector3.Left, Gold );
	}

	/// <summary> The barrel kicks back on a shot and rolls forward again; the shot in the mouth shows when loaded. </summary>
	public static void PoseCannon( Node3D root, float sinceShot, float interval )
	{
		if ( root.FindChild( "Barrel", true, false ) is not Node3D barrel ) return;
		var t = MathX.Clamp( sinceShot / MathF.Max( 0.1f, interval * 0.8f ), 0f, 1f );
		barrel.Position = new Vector3( -2.2f * (1f - t) * (1f - t), 0f, 0f );
		if ( barrel.FindChild( "Shot", false, false ) is Node3D shot ) shot.Visible = t > 0.6f;
	}
}
