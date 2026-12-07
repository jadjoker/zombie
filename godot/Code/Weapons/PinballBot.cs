using Godot;

/// <summary> The Pinball-Bot's numbers (what one skill point does, and the base kit). </summary>
public static partial class PinballFx
{
	// The Pinball Launcher: hold to pull the spring back, let go to launch a steel ball that bounces off everything.
	public const float PullTime = 0.6f, MinSpeed = 18f, MaxSpeed = 34f, RefSpeed = 26f, Radius = 0.14f;
	public const int MaxEnemyHits = 12, ReboundPer = 2;   // a ball chains through a crowd (user's ask), each hit lighter
	// Off an enemy a ball is kicked out like off a pop bumper: it sits in it a beat (`BumpPause`), then leaves at least
	// `BumperKick` fast (`BumperGain` faster than it came, up to `MaxBallSpeed`), steered `ChainAim` of the way (most of it) toward
	// the next enemy within `ChainRange` ahead of it, so a good shot chains through a crowd.
	// A lone boss with no bumper about: a ball comes back at it up to `BossReturns` times, after `BossReturnOut` s out (issue #69).
	public const int BossReturns = 2;
	public const float BossReturnOut = 0.3f;
	public static int BossReturned;
	public const float BumperGain = 1.1f, BumperKick = 20f, MaxBallSpeed = 46f, ChainAim = 0.97f, ChainRange = 14f, ChainCone = 0.15f, BumpPause = 0.035f;
	public const float HeavySteelPer = 0.1f, SpringPer = 0.1f, BumperPer = 0.04f, JackpotPer = 0.04f, RicochetAimPer = 0.04f;
	public static int MultiballSplit( int n ) => n;
	// A human pinball: an enemy sent flying (by a Pop Bumper or the roll) along a low arc, hitting the others it meets.
	public const float HumanStun = 0.45f, LaunchSpeed = 12f, FlightMax = 1.5f, HumanRadius = 1.1f, HumanShare = 0.8f;
	public const int HumanHits = 3;
	// The roll (mouse 4).
	// The roll is its own physics (user's ask): momentum you steer, faster downhill, bouncing off walls, a hop on jump;
	// enemies it meets take damage by its speed (`RollDamagePer` a m/s), light ones fly off as human pinballs and slow it
	// a little, heavy ones bounce it off. Third person while it lasts.
	public const float RollCost = 30f, RollTime = 3.5f, RollStart = 9f, RollTop = 12f, RollAccel = 16f, RollGravity = 14f, RollHop = 5.5f;
	public const float RollReach = 1.25f, RollDamagePer = 9f, RollMinSpeed = 3f, RollRehit = 0.45f, EyeDrop = 0.75f;
	public const float SpinUpPer = 0.15f, LongRollPer = 0.6f, StrikePer = 0.15f, TiltPer = 3f;
	// Bumper Shell (user's pick): an enemy the ball meets is kicked off like off a pop bumper (the pinball's own hit
	// sounds), light ones `ShellKick` faster, and each bump speeds the ball up `ShellGain` (to twice its top speed).
	public const float ShellKick = 1.45f, ShellGain = 1.08f;
	// Tilt Slam (user's pick): jump in the air to slam down; the landing is a bumper shockwave (`SlamDamage` within
	// `SlamRadius`, less at the edge) that throws light enemies out as human pinballs, then a bounce back up.
	public const float SlamSpeed = 24f, SlamRadius = 4.5f, SlamDamage = 90f, SlamBounce = 4f;
	// Plunger Launch (user's pick): hold mouse 4 to pull the plunger (`RollChargeTime`), let go to launch the roll, up to
	// `LaunchBoost` x its start speed (more speed is more damage).
	public const float RollChargeTime = 0.7f, LaunchBoost = 1.3f;
	// Held past the full pull you stay in the ball while mouse 4 is (issue #67), draining this much power a second.
	public const float RollHoldDrain = 8f;
	public const int HighScoreNeeds = 3;
	public static float HighScoreDamage( int n ) => 70f + 45f * n;
	public const float HighScoreRadius = 4f;

	public static readonly Color Chrome = new( 0.88f, 0.9f, 0.95f ), Neon = new( 1f, 0.3f, 0.85f ), Yellow = new( 1f, 0.86f, 0.15f ), Purple = new( 0.36f, 0.14f, 0.72f ), Cyan = new( 0.3f, 0.95f, 1f );

	/// <summary> Tests: how often each thing happened. </summary>
	/// <summary> Testing (--pinballperf --split): one look switched off. </summary>
	public static string PerfOff;
	public static int PackBounces, Assisted, Balls, BallHits, Chains, LongestChain, Splits, Launched, HumanHitsDone, Rolls, Bowled, HighScores, ShellBumps, Slams, SlamHits;
	public static float FastestBall;

	/// <summary>
	/// The next enemy a ball (or a flung enemy) could go on to: in front of `dir` within `range`, not `skip`, near and
	/// straight ahead first (`nearest`: just the nearest). One behind a wall is passed over for the next (issue #69: balls
	/// were sent into the rock).
	/// </summary>
	public static Creature NextTarget( Vector3 from, Vector3 dir, float range, Creature skip, Func<Creature, bool> exclude = null, float minDot = ChainCone, bool nearest = false )
	{
		blocked.Clear();
		for ( var tries = 0; tries < 3; tries++ )
		{
			Creature best = null;
			var bestScore = float.MaxValue;
			foreach ( var c in Creature.Everyone )
			{
				if ( c == skip || !GodotObject.IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || blocked.Contains( c ) || (exclude?.Invoke( c ) ?? false) ) continue;
				var to = SkillFx.NearestPart( c, from ) - from;
				var d = to.Length();
				if ( d > range || d < 0.2f ) continue;
				var dot = (to / d).Dot( dir );
				if ( dot < minDot ) continue;
				var score = nearest ? d : d * (2f - dot);   // near and straight ahead
				if ( score < bestScore ) { bestScore = score; best = c; }
			}
			if ( best is null || Clear( best, from, AimAt( best, from ) ) ) return best;
			blocked.Add( best );
			LineBlocked++;
		}
		return null;
	}
	static readonly HashSet<Creature> blocked = new();
	/// <summary> Tests: targets passed over because a wall was in the way. </summary>
	public static int LineBlocked;

	/// <summary> Nothing solid (the world: rock, wrecks, the sea floor) between the two points. </summary>
	static bool Clear( Node3D context, Vector3 from, Vector3 to ) => !Trace.Ray( context, from, to, Layers.World ).Hit;

	// Each creature's parts, gathered once a frame (every ball asked all the parts in the game for its target, every frame).
	static readonly Dictionary<Creature, List<CreaturePart>> partsOf = new();
	static ulong partsFrame = ulong.MaxValue;
	static int partsBuilds;

	/// <summary> A creature's shootable parts this frame (null if none). </summary>
	public static List<CreaturePart> PartsOf( Creature c )
	{
		var frame = Engine.GetProcessFrames();
		if ( frame != partsFrame )
		{
			partsFrame = frame;
			if ( ++partsBuilds % 600 == 0 ) partsOf.Clear();   // drop the dead now and then
			foreach ( var list in partsOf.Values ) list.Clear();
			foreach ( var p in CreaturePart.All )
			{
				if ( !GodotObject.IsInstanceValid( p ) || p.Creature is not Creature owner ) continue;
				if ( !partsOf.TryGetValue( owner, out var list ) ) partsOf[owner] = list = new();
				list.Add( p );
			}
		}
		return partsOf.TryGetValue( c, out var parts ) && parts.Count > 0 ? parts : null;
	}

	/// <summary> The middle of an enemy's parts (its nearest part can be a leg tip a ball slips past). </summary>
	public static Vector3 AimPoint( Creature c )
	{
		if ( PartsOf( c ) is not { } parts ) return c.GlobalPosition + Vector3.Up * 0.4f;
		// A part shot off this frame is already gone (a crewman's arm, a shrimp's claw).
		var sum = Vector3.Zero;
		var n = 0;
		foreach ( var p in parts ) if ( GodotObject.IsInstanceValid( p ) ) { sum += p.GlobalPosition; n++; }
		return n > 0 ? sum / n : c.GlobalPosition + Vector3.Up * 0.4f;
	}

	/// <summary> Parts spread further than this from their middle: a big one (a boss), aimed at part by part. </summary>
	public const float BigSpread = 2.5f;

	/// <summary> Whether an enemy is big enough that its middle may be open water (a boss's coils, legs or arms). </summary>
	public static bool IsBig( Creature c )
	{
		if ( PartsOf( c ) is not { } parts ) return false;
		var middle = AimPoint( c );
		foreach ( var p in parts ) if ( GodotObject.IsInstanceValid( p ) && p.GlobalPosition.DistanceSquaredTo( middle ) > BigSpread * BigSpread ) return true;
		return false;
	}

	/// <summary>
	/// Where a ball from `from` should go at an enemy (issue #69). Most: the middle of its parts. A big one: its nearest
	/// weak spot the ball can see, else its nearest part it can see (the middle of a boss can be open water).
	/// </summary>
	public static Vector3 AimAt( Creature c, Vector3 from )
	{
		var middle = AimPoint( c );
		if ( !IsBig( c ) ) return middle;
		var parts = PartsOf( c );
		CreaturePart weak = null, any = null;
		float weakD = float.MaxValue, anyD = float.MaxValue;
		foreach ( var p in parts )
		{
			if ( !GodotObject.IsInstanceValid( p ) ) continue;
			var d = p.GlobalPosition.DistanceSquaredTo( from );
			if ( c.WeakSpot( p.Index ) && d < weakD ) { weakD = d; weak = p; }
			if ( d < anyD ) { anyD = d; any = p; }
		}
		if ( weak is not null && Clear( c, from, weak.GlobalPosition ) ) return weak.GlobalPosition;
		return any?.GlobalPosition ?? middle;
	}

	/// <summary> The pinball hit sounds (cut from the user's recordings), a little higher up a chain. Played well over
	/// full volume (user's ask 12/4: "way louder"), so a hit across the arena still cracks. </summary>
	public const float HitLoudness = 3f;
	public static void HitSound( Vector3 at, int chain, float volume = 0.9f, bool heavy = false )
	{
		Sfx.Play( heavy ? $"pinball_hit_{Rng.Int( 5, 6 )}" : $"pinball_hit_{Rng.Int( 1, 4 )}", at, volume * HitLoudness, MathF.Min( 1.6f, 0.95f + 0.07f * (chain - 1) ) * Rng.Float( 0.97f, 1.03f ) );
		if ( chain >= 3 ) Sfx.Play( "pinball_ding", at, 0.5f + 0.05f * chain, 1f + 0.06f * chain );
	}
}

/// <summary>
/// The Pinball-Bot's guns. The Pinball Launcher (slot 1): hold left click to pull its plunger, let go to launch a
/// steel ball (`Pinball`) that bounces off the world and is kicked off enemies like off pop bumpers, chaining from one
/// to the next. The Pop Bumper (slot 2) is in PopBumper.cs.
/// </summary>
public partial class PlayerWeapon
{
	public bool Pinball;

	/// <summary> A shot for the guns that fire on their own terms (pinball, Eel, Chef): ammo (`cost` a shot), sound, kick. </summary>
	bool BotShot( float volume = 0.9f, float pitch = 1f, int cost = 1 )
	{
		if ( IsReloading || TimeSinceShot < 1f / CurrentFireRate ) return false;
		if ( Ammo < cost && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); else Sfx.Play2D( "dry_fire" ); return false; }
		TimeSinceShot = 0f;
		if ( !InfiniteAmmo ) Ammo -= cost;
		Sfx.Play2D( ShootSound, volume, pitch, Sfx.GunBus );
		SeaStir.Shot( Eye );   // heard like any gun (the Blind Warden, fish)
		if ( ViewModel is not null && ViewModel.Visible ) ViewModel.Fire();
		juice?.Shake( ShakePerShot );
		juice?.KickFov( FovKickPerShot );
		Controls.Rumble( 0.25f );
		controller.EyeAngles += new Angles( -Recoil, Rng.Float( -Recoil, Recoil ) * 0.3f, 0f );
		return true;
	}

	Vector3 Aim => controller.Camera is { } cam ? -cam.GlobalBasis.Z : controller.EyeAngles.Forward;
	Vector3 Eye => controller.Camera?.GlobalPosition ?? controller.EyeTransform.Origin;

	/// <summary> Where a shot leaves from: the muzzle in view, the eye ahead of the robot from outside. </summary>
	Vector3 ShotFrom( Vector3 aim, float ahead ) => controller.SeenFromOutside ? controller.EyeTransform.Origin + aim * (ahead + 0.1f) : Eye + aim * ahead - controller.Camera.GlobalBasis.Y * 0.14f;
	/// <summary> Its shots home in on their own (the pinball, the Gore Vac's balls, bubbles): the pad's aim assist goes easy. </summary>
	public bool SteersShots => Pinball || Vacuum || Bubbles;
	float spring;
	bool pulling;
	public float Spring => spring;
	/// <summary> Testing: hold the launcher's trigger down (pull the plunger). </summary>
	public bool TestHoldPull;

	public static PlayerWeapon PinballLauncher( int slot = 1 ) => new()
	{
		Name = "PinballLauncher", DisplayName = "Pinball Launcher", Slot = slot, ModelName = "pinball", Pinball = true,
		Damage = 33.3f /* 80 a second (12/5, was 34) */, FireRate = 2.4f, Range = 40f, SpreadDegrees = 0f, Recoil = 1.4f,
		MagazineSize = 5, StartingReserve = 60, ReloadTime = 1.8f, Automatic = false,
		MuzzleFlashScale = 0f, ShakePerShot = 0.15f, FovKickPerShot = 1.2f, ShootSound = "plunger_launch",
	};

	float PullSpeed => 1f / PinballFx.PullTime;

	void UpdatePinball( float dt, bool free )
	{
		if ( controller.In.JustPressed( "reload" ) ) StartReload();
		var held = (TestHoldPull || free && controller.In.Pressed( "attack1" )) && !IsReloading && (Ammo > 0 || InfiniteAmmo);
		if ( free && controller.In.JustPressed( "attack1" ) && Ammo <= 0 && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); else Sfx.Play2D( "dry_fire" ); }
		if ( held && TimeSinceShot >= 1f / CurrentFireRate )
		{
			if ( !pulling ) { pulling = true; spring = 0f; Sfx.Play2D( "plunger_pull", 0.6f, bus: Sfx.GunBus ); }
			spring = MathF.Min( 1f, spring + dt * PullSpeed );
		}
		else if ( pulling ) LaunchBall();
		if ( ViewModel is not null ) PinballModels.PoseLauncher( ViewModel, spring, Ammo, MagazineSize, TimeSinceShot );
	}

	/// <summary> Testing aid: launch a ball with the spring pulled this far (0 to 1). </summary>
	public void TestLaunch( float pull ) { pulling = true; spring = pull; TimeSinceShot = 999f; LaunchBall(); }

	void LaunchBall()
	{
		pulling = false;
		var pull = spring;
		spring = 0f;
		if ( !BotShot( 0.8f, 1.3f - 0.3f * pull ) ) return;
		PinballFx.Balls++;
		var speed = MathX.Lerp( PinballFx.MinSpeed, PinballFx.MaxSpeed, pull ) * (1f + PinballFx.SpringPer * Skill( SkillId.SuperSpring ));
		var aim = Aim;
		var from = controller.SeenFromOutside ? controller.EyeTransform.Origin + aim * 0.7f : Eye + aim * 0.6f - controller.Camera.GlobalBasis.Y * 0.12f;
		// Aim assist, the Gore Vac's (user's ask): with no enemy right under the crosshair, one close beside its line is aimed at.
		var eye = controller.Camera?.GlobalPosition ?? Eye;
		var ray = Trace.Ray( controller, eye, eye + aim * 80f, Layers.World | Layers.Creature, new Godot.Collections.Array<Rid> { controller.GetRid() } );
		var reach = ray.Hit ? ray.HitPosition.DistanceTo( eye ) + 1f : 80f;
		if ( Shootables.Find( ray.Node )?.ShotOwner is not Creature && GoreBall.NearestToLine( eye, aim, reach, 1.4f ) is { } assisted ) { aim = (assisted - from).SafeNormal(); PinballFx.Assisted++; }
		global::Pinball.Fire( this, controller, from, aim * speed, CurrentDamage * (1f + PinballFx.HeavySteelPer * Skill( SkillId.HeavySteel )) );
		Sfx.Play2D( "plunger_launch", 0.9f, 0.9f + 0.2f * pull, Sfx.GunBus );
	}

	public float SpringPull => spring;
}

/// <summary>
/// A steel pinball. It bounces off the world and rolls; an enemy it meets is a pop bumper: it sits in it a beat, a
/// flash and a clack (louder up the chain, a DING from the third), its damage (more the faster it goes, and with
/// Jackpot more for each enemy it hit before), and it is kicked out at `BumperKick` or faster toward the next enemy.
/// With no enemy left to chain to it goes to your nearest Pop Bumper, which kicks it back (`Bumped`). Multiball splits
/// it on its first enemy.
/// </summary>
public partial class Pinball : BotBall
{
	float damage, bonus = 1f;
	bool split;
	MeshInstance3D streak;
	OmniLight3D glow;
	/// <summary> The Pop Bumper it is heading for (no enemy left to chain to), and the one that last kicked it. </summary>
	PopBumper toBumper, lastBumper;
	TimeSince sinceBumper = 9f;
	public float SinceBumper => sinceBumper;
	/// <summary> Times a bumper kicked it this flight. </summary>
	public int Rallies { get; private set; }
	/// <summary> The enemy a kick sent it to: it homes on it until it gets there (an enemy that moves, or a bump in the sand, used to end the chain). </summary>
	Creature chasing;
	float chaseLeft;
	public Creature Chasing => chasing;

	public static Pinball Fire( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 velocity, float damage, bool split = false )
	{
		var b = new Pinball { Name = "Pinball", damage = damage, split = split };
		b.Radius = PinballFx.Radius;
		b.Gravity = 3.5f;
		b.Drag = 0.05f;
		b.Restitution = 0.82f;
		b.BumperGain = PinballFx.BumperGain + PinballFx.BumperPer * Skills.Rank( owner, SkillId.Bumper );
		b.MaxBounces = 7;
		b.Life = 6f;
		b.HitGap = 0.25f;
		b.Launch( weapon, owner, from, velocity );
		return b;
	}

	static readonly Dictionary<float, SphereMesh> ballMeshes = new();
	static StandardMaterial3D glint, streakPaint;
	static CylinderMesh streakMesh;
	/// <summary> Balls with a glow light now (lights cost on draw; past `LitMax` balls go unlit). </summary>
	static int lit;
	const int LitMax = 6;

	/// <summary> A chrome ball with a glint (the meshes and paints are shared: dozens can be out at once). </summary>
	public static void Look( Node3D parent, float r )
	{
		var chrome = GunKit.Paint( PinballFx.Chrome, 0.05f, 1f );
		if ( !ballMeshes.TryGetValue( r, out var mesh ) ) ballMeshes[r] = mesh = new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 20, Rings = 10 };
		GunKit.Part( parent, mesh, chrome, Vector3.Zero );
		glint ??= Sculpt.Glow( Colors.White, 2f );
		Sculpt.Blob( parent, new Vector3( -0.35f, 0.45f, 0.4f ) * r, Vector3.One * r * 0.35f, glint, null, "Glint" );
	}

	protected override void Build()
	{
		Look( look, Radius );
		if ( lit < LitMax && PinballFx.PerfOff != "lights" )
		{
			lit++;
			glow = new OmniLight3D { LightColor = PinballFx.Neon, LightEnergy = 0.8f, OmniRange = 1.5f, ShadowEnabled = false };
			AddChild( glow );
		}
		// A neon streak behind it, longer the faster it goes.
		if ( streakPaint is null )
		{
			streakPaint = new StandardMaterial3D
			{
				AlbedoColor = PinballFx.Neon with { A = 0.45f }, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			streakPaint.SetMeta( "no_caustics", true );
			streakMesh = new CylinderMesh { TopRadius = PinballFx.Radius * 0.85f, BottomRadius = 0.01f, Height = 1f, RadialSegments = 10, Rings = 1 };
		}
		streak = new MeshInstance3D { Name = "Streak", Mesh = streakMesh, MaterialOverride = streakPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild( streak );
	}

	public override void _ExitTree()
	{
		base._ExitTree();
		if ( glow is not null ) { lit--; glow = null; }
	}

	protected override void Step( float dt )
	{
		Chase( dt );
		Seek( dt );
		// The streak: from the ball back along where it came from.
		var speed = Cradled || holdFor > 0f ? 0f : Velocity.Length();
		var length = MathX.Clamp( speed * 0.035f, 0f, 1.6f );
		streak.Visible = length > 0.08f && PinballFx.PerfOff != "streak";
		if ( streak.Visible )
		{
			var back = -Velocity.SafeNormal();
			streak.GlobalTransform = new Transform3D( GunKit.Along( -back ) * Basis.FromScale( new Vector3( 1f, length, 1f ) ), GlobalPosition + back * length * 0.5f );
		}
		if ( glow is not null ) glow.LightEnergy = MathX.Approach( glow.LightEnergy, 0.8f, dt * 12f );
	}

	/// <summary>
	/// Homing on the enemy the last kick chose: straight at its middle at its speed (no drop), so the chain carries on
	/// through a moving crowd. If that one dies first it picks the next; after `chaseLeft` it flies on free.
	/// </summary>
	void Chase( float dt )
	{
		if ( Cradled || holdFor > 0f ) return;
		if ( toBumper is not null )
		{
			// On its way to a Pop Bumper: straight at its cap (the bumper kicks it on when it gets there).
			if ( !IsInstanceValid( toBumper ) || !toBumper.Landed ) { toBumper = null; return; }
			var fast = MathF.Max( Velocity.Length(), PinballFx.BumperKick );
			Velocity = Velocity.Lerp( (toBumper.Top - GlobalPosition).SafeNormal() * fast, MathF.Min( 1f, dt * 30f ) ).Normalized() * fast;
			return;
		}
		if ( chasing is null ) return;
		if ( chaseDelay > 0f ) { chaseDelay -= dt; return; }   // out from a lone boss first, then back at it
		chaseLeft -= dt;
		if ( !IsInstanceValid( chasing ) || chasing.IsDead )
		{
			chasing = PinballFx.NextTarget( GlobalPosition, Velocity.SafeNormal(), PinballFx.ChainRange, null, RecentlyHit, -1f );
			chaseLeft = chasing is null ? 0f : 0.6f;
		}
		if ( chasing is null || chaseLeft <= 0f ) { chasing = null; return; }
		var speed = MathF.Max( Velocity.Length(), PinballFx.BumperKick );
		var want = (PinballFx.AimAt( chasing, GlobalPosition ) - GlobalPosition).SafeNormal() * speed;
		Velocity = Velocity.Lerp( want, MathF.Min( 1f, dt * 30f ) ).Normalized() * speed;
	}

	/// <summary>
	/// Its first flight homes gently like a Gore Vac ball (`GoreBall`'s turn, cone and range): onto the enemy nearest its
	/// heading, until the first enemy hit (after that the kicks and `Chase` steer it).
	/// </summary>
	void Seek( float dt )
	{
		if ( hitEnemy || chasing is not null || toBumper is not null || Cradled || holdFor > 0f ) return;
		if ( (sinceSeek += dt) > 0.1f )
		{
			sinceSeek = 0f;
			seeking = null;
			var heading = Velocity.SafeNormal();
			var best = float.MaxValue;
			foreach ( var c in Creature.Everyone )
			{
				if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
				var to = PinballFx.AimAt( c, GlobalPosition ) - GlobalPosition;
				var d = to.Length();
				if ( d > SeekRange || d < 0.01f ) continue;
				var along = heading.Dot( to / d );
				if ( along < SeekCone ) continue;
				var score = d * (2f - along);
				if ( score < best ) { best = score; seeking = c; }
			}
		}
		if ( seeking is null || !IsInstanceValid( seeking ) || seeking.IsDead ) return;
		var speed = Velocity.Length();
		var dir = Velocity / MathF.Max( speed, 0.01f );
		// Already going to hit it: leave the line alone (steering into its middle bounces the ball straight back and ends the chain).
		var off = PinballFx.AimAt( seeking, GlobalPosition ) - GlobalPosition;
		if ( (off - dir * off.Dot( dir )).Length() < SeekHitWidth ) return;
		var want = off.SafeNormal();
		var angle = dir.AngleTo( want );
		Velocity = dir.Slerp( want, MathF.Min( 1f, SeekTurn * dt / MathF.Max( angle, 0.001f ) ) ).Normalized() * speed;
	}

	const float SeekTurn = 3.5f, SeekCone = 0.9f, SeekRange = 40f, SeekHitWidth = 0.3f;
	float chaseDelay;
	int bossReturns;

	bool hitEnemy;
	float sinceSeek = 1f;
	Creature seeking;

	/// <summary>
	/// A Pop Bumper kicked it (see PopBumper.Kick): out from the bumper at `velocity`, homing on `target` (it may be the
	/// enemy it just hit: a lone boss gets the ball back), or on to `next` bumper; each kick makes it hit harder.
	/// </summary>
	public void Bumped( PopBumper by, Vector3 from, Vector3 velocity, Creature target, PopBumper next, float harder )
	{
		Rallies++;
		PinballFx.Rallies++;
		lastBumper = by;
		sinceBumper = 0f;
		GlobalPosition = from;
		Velocity = velocity;
		bonus *= harder;
		bounces = 0;
		holdFor = PinballFx.BumpPause;
		chasing = target;
		chaseLeft = target is null ? 0f : 1.2f;
		toBumper = target is null ? next : null;
		Life = MathF.Max( Life, age + 3f );
		if ( glow is not null ) glow.LightEnergy = 4f;
	}

	protected override Vector3 BounceOffEnemy( Creature c, Vector3 normal, Vector3 at, Vector3 velocity )
	{
		hitEnemy = true;
		var speed = velocity.Length();
		// A pop bumper kicks it away from itself, whatever angle it came in at.
		var dir = (velocity.Bounce( normal ).SafeNormal() * 0.55f + normal * 0.45f).SafeNormal();
		// Out across the floor, as a bumper kicks along its table (a hit on the top or underside of a part would send it into the sand or the sky).
		dir = (dir with { Y = MathX.Clamp( dir.Y * 0.3f, 0.02f, 0.25f ) }).SafeNormal();
		var aim = PinballFx.ChainAim + PinballFx.RicochetAimPer * Skills.Rank( owner, SkillId.Rebound );
		// Off a six-pack's plastic (playtest): the ball snaps it and goes straight on to another mob, not the pack's own eels.
		var pack = offPack;
		offPack = null;
		if ( pack is not null ) { aim = 1f; PinballFx.PackBounces++; }
		var next = PinballFx.NextTarget( GlobalPosition, dir, PinballFx.ChainRange, c, pack is null ? RecentlyHit : x => RecentlyHit( x ) || (x is Bloober b && b.Pack == pack), -1f );   // any way round: a bumper kicks it on to the nearest one, ahead preferred
		if ( next is not null )
		{
			// Aimed a little high, as gravity takes it down on the way.
			var to = PinballFx.AimAt( next, GlobalPosition ) - GlobalPosition;
			var outSpeed = MathX.Clamp( MathF.Max( speed * BumperGain, PinballFx.BumperKick ), 0f, PinballFx.MaxBallSpeed );
			var want = (to + Vector3.Up * 0.5f * Gravity * MathF.Pow( to.Length() / outSpeed, 2f )).SafeNormal();
			dir = dir.Lerp( want, MathF.Min( 1f, aim ) ).SafeNormal();
		}
		else if ( PopBumper.Nearest( owner, GlobalPosition, PinballFx.RallyRange ) is { } bumper )
		{
			// Nothing left to chain to (a lone boss, the last of a wave): off to your Pop Bumper, which sends it back.
			toBumper = bumper;
			dir = (bumper.Top - GlobalPosition).SafeNormal();
		}
		else if ( bossReturns < PinballFx.BossReturns && PinballFx.IsBig( c ) )
		{
			// A lone boss and no bumper (issue #69: the ball just flew off): out, then back at another part of it.
			bossReturns++;
			PinballFx.BossReturned++;
			next = c;
			dir = (dir + Vector3.Up * 0.35f).SafeNormal();
		}
		else dir = (dir + Vector3.Up * 0.08f).SafeNormal();
		holdFor = PinballFx.BumpPause;
		chasing = next;
		chaseDelay = next == c ? PinballFx.BossReturnOut : 0f;
		chaseLeft = next is null ? 0f : 0.9f + chaseDelay;
		if ( next is not null ) toBumper = null;
		return dir * MathX.Clamp( MathF.Max( speed * BumperGain, PinballFx.BumperKick ), 0f, PinballFx.MaxBallSpeed );
	}

	SixPack offPack;

	protected override bool HitEnemy( Creature c, Node3D part, Vector3 at, float speed )
	{
		PinballFx.BallHits++;
		offPack = c is Bloober { Packed: true } eel ? eel.Pack : c is SixPack { Broken: false } sp ? sp : null;
		PinballFx.FastestBall = MathF.Max( PinballFx.FastestBall, speed );
		if ( enemyHits >= 2 ) PinballFx.Chains++;
		PinballFx.LongestChain = Math.Max( PinballFx.LongestChain, enemyHits );
		var jackpot = 1f + PinballFx.JackpotPer * Skills.Rank( owner, SkillId.Jackpot ) * (enemyHits - 1);
		Strike( c, part, at, damage * bonus * jackpot * MathX.Clamp( speed / PinballFx.RefSpeed, 0.6f, 2f ) );
		PinballFx.HitSound( at, enemyHits );
		BumperFlash.Spawn( at, -Velocity.SafeNormal(), enemyHits >= 3 ? PinballFx.Yellow : PinballFx.Neon, 0.8f + 0.15f * enemyHits );
		if ( enemyHits >= 2 ) PinballPopup.Show( at + Vector3.Up * 0.35f, enemyHits % 5 == 0 ? "JACKPOT!" : $"x{enemyHits}", enemyHits >= 3 ? PinballFx.Yellow : PinballFx.Neon, 0.8f + 0.1f * enemyHits );
		CreatureGore.Jiggle( part, 1.2f );
		if ( glow is not null ) glow.LightEnergy = 5f;
		if ( owner.GlobalPosition.DistanceTo( at ) < 8f ) owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.08f );
		if ( c.IsDead ) weapon?.MarkKill();
		else
		{
			weapon?.MarkHit();
			// The bumper's kick goes both ways: a knock along the ball's path and a stagger.
			SkillFx.Shove( c, Velocity.Flat().SafeNormal() * MathX.Clamp( speed / 30f, 0.3f, 1.2f ) );
			c.Stun( 0.2f );
		}
		var multi = Skills.Rank( owner, SkillId.Multiball );
		if ( multi > 0 && !split && enemyHits == 1 )
		{
			// Multiball: it splits into more balls off the first bumper, each heading for an enemy of its own if it can.
			split = true;
			PinballPopup.Show( at + Vector3.Up * 0.6f, "MULTIBALL!", PinballFx.Cyan, 1.1f );
			for ( var i = 0; i < PinballFx.MultiballSplit( multi ); i++ )
			{
				PinballFx.Splits++;
				var dir = (-Velocity.SafeNormal() + Rng.OnSphere() * 0.8f + Vector3.Up * 0.3f).SafeNormal();
				if ( PinballFx.NextTarget( at, dir, PinballFx.ChainRange, c ) is { } t ) dir = (PinballFx.AimAt( t, at ) - at).SafeNormal();
				Fire( weapon, owner, GlobalPosition + dir * 0.3f, dir * MathF.Max( speed, PinballFx.BumperKick ), damage * 0.6f, true );
			}
		}
		Life = MathF.Max( Life, age + 3f );   // still chaining: keep going
		if ( enemyHits >= PinballFx.MaxEnemyHits + PinballFx.ReboundPer * Skills.Rank( owner, SkillId.Rebound ) ) { End(); return true; }
		return true;
	}

	protected override void HitWorld( Vector3 at, Vector3 normal, float speed )
	{
		if ( speed > 3f ) Sfx.Play( "mine_tink", at, MathX.Clamp( speed / 30f, 0.15f, 0.6f ) * 0.3f, Rng.Float( 1.2f, 1.5f ) );   // quiet: the user's pinball hits are the sound
	}

	protected override void Finish()
	{
		if ( WaterFeel.IsOn() ) for ( var i = 0; i < 4; i++ ) WaterBubble.Create( GlobalPosition + Rng.InSphere( 0.1f ), Rng.Float( 0.2f, 0.4f ), 0f, Rng.Float( 0.3f, 0.6f ) );
	}
}

/// <summary>
/// An enemy sent flying (a Pop Bumper, the roll): a human pinball. It flies along a low arc, tumbling; another enemy it meets is hit
/// (both hurt, more the faster it goes), and it bounces off toward the next one, up to `HumanHits` times; walls bounce
/// it, the floor lands it dazed.
/// </summary>
public partial class HumanPinball : Node3D
{
	Creature victim;
	PlayerWeapon weapon;
	PlayerController owner;
	Vector3 velocity, spin, centreOffset;
	Basis restBasis;
	float damage, flying;
	int hits;
	readonly HashSet<Creature> struck = new();

	public static void Launch( PlayerWeapon weapon, PlayerController owner, Creature victim, Vector3 velocity, float damage )
	{
		// Online a joiner's copy of an enemy goes where the host's goes: the host's copy of this robot launches that one.
		if ( !IsInstanceValid( victim ) || victim.Grabbed || victim.Puppet ) return;
		PinballFx.Launched++;
		var h = new HumanPinball { Name = "Human Pinball", weapon = weapon, owner = owner, victim = victim, velocity = velocity, damage = damage };
		victim.Grabbed = true;
		h.restBasis = victim.GlobalBasis;
		var sum = Vector3.Zero;
		var n = 0;
		foreach ( var p in CreaturePart.All ) if ( IsInstanceValid( p ) && p.Creature == victim ) { sum += p.GlobalPosition; n++; }
		h.centreOffset = n > 0 ? sum / n - victim.GlobalPosition : Vector3.Up * 0.4f;
		h.spin = Rng.OnSphere() * MathX.Clamp( velocity.Length() * 0.7f, 3f, 14f );
		owner.GetTree().CurrentScene.AddChild( h );
	}

	Vector3 Centre => victim.GlobalPosition + centreOffset;

	bool Alive()
	{
		if ( victim is not null && IsInstanceValid( victim ) && !victim.IsDead && IsInstanceValid( owner ) ) return true;
		QueueFree();
		return false;
	}

	public override void _ExitTree()
	{
		if ( victim is not null && IsInstanceValid( victim ) && victim.Grabbed ) { victim.Grabbed = false; victim.Pull( Vector3.Zero ); }
	}

	public override void _Process( double delta )
	{
		if ( !Alive() ) return;
		using var counts = NetCreatures.OwnerRuns( owner );
		using var remoteSounds = Sfx.Remote( owner );
		var dt = (float)delta;
		flying += dt;
		velocity += Vector3.Down * 9f * dt;
		velocity *= MathF.Exp( -0.3f * dt );
		victim.GlobalBasis = (new Basis( spin.SafeNormal() == Vector3.Zero ? Vector3.Up : spin.SafeNormal(), spin.Length() * flying ) * restBasis).Orthonormalized();
		var from = Centre;
		var step = velocity * dt;
		// Other enemies in its way: a hit on both, and a bounce on toward the next.
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( c == victim || struck.Contains( c ) || !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
			var p = SkillFx.NearestPart( c, from );
			if ( p.DistanceTo( from ) > PinballFx.HumanRadius ) continue;
			HitOther( c, p, from );
			if ( !Alive() ) return;
			step = velocity * dt;
			break;
		}
		var tr = Trace.Ray( victim, from, from + step + step.SafeNormal() * 0.35f, Layers.World, new Godot.Collections.Array<Rid> { owner.GetRid() } );
		if ( !tr.Hit ) { victim.GlobalPosition += step; if ( flying > PinballFx.FlightMax ) Land(); return; }
		// (A ray that starts inside rock has no normal: Bounce threw every frame and the enemy hung there as a pinball.)
		var normal = tr.Normal.SafeNormal();
		victim.GlobalPosition = tr.HitPosition + normal * 0.35f - centreOffset;
		if ( normal == Vector3.Zero || normal.Y > 0.55f || velocity.Length() < 3f ) { Land(); return; }
		velocity = velocity.Bounce( normal ) * 0.55f;
		Sfx.Play( "dive_impact", tr.HitPosition, 0.5f, 1.3f );
	}

	void HitOther( Creature c, Vector3 at, Vector3 from )
	{
		struck.Add( c );
		hits++;
		PinballFx.HumanHitsDone++;
		var speed = velocity.Length();
		var hurt = damage * PinballFx.HumanShare * MathX.Clamp( speed / PinballFx.LaunchSpeed, 0.5f, 1.8f );
		SkillFx.HitPart( c, hurt, from, owner );
		PlayerPerks.Hurt( victim, hurt * 0.5f, at, at, owner );
		PinballFx.HitSound( at, hits + 1, 1f, heavy: true );
		BumperFlash.Spawn( at, (from - at).SafeNormal(), hits >= 2 ? PinballFx.Yellow : PinballFx.Neon, 1.3f );
		if ( hits >= 2 ) PinballPopup.Show( at + Vector3.Up * 0.5f, $"x{hits + 1}", PinballFx.Yellow, 1f );
		weapon?.MarkHit();
		if ( c.IsDead ) weapon?.MarkKill();
		else { SkillFx.Shove( c, velocity.Flat().SafeNormal() * 1.4f + Vector3.Up * 0.3f ); c.Stun( PinballFx.HumanStun ); }
		owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.15f );
		if ( !Alive() ) return;
		if ( hits >= PinballFx.HumanHits ) { velocity *= 0.3f; return; }
		// Bumped off it toward the next one along, as a ball would be.
		var dir = (from - at).Flat().SafeNormal().Lerp( velocity.Flat().SafeNormal(), 0.4f ).SafeNormal();
		if ( PinballFx.NextTarget( from, dir, PinballFx.ChainRange * 0.7f, victim, x => struck.Contains( x ) ) is { } next )
			dir = dir.Lerp( (SkillFx.NearestPart( next, from ) - from).Flat().SafeNormal(), 0.6f ).SafeNormal();
		velocity = (dir + Vector3.Up * 0.3f).SafeNormal() * MathF.Max( speed * 0.95f, PinballFx.LaunchSpeed );
		flying = MathF.Min( flying, PinballFx.FlightMax * 0.5f );
	}

	void Land()
	{
		if ( Alive() ) SeaStir.SiltRing( Centre with { Y = SeaStir.GroundBelow( Centre ) }, 0.6f );
		if ( Alive() )
		{
			var centre = Centre;
			var floor = Trace.Ray( victim, centre, centre + Vector3.Down * 30f, Layers.World, new Godot.Collections.Array<Rid> { owner.GetRid() } );
			victim.GlobalPosition = floor.Hit ? floor.HitPosition : victim.GlobalPosition with { Y = SeaTerrain.HeightAt( victim.GlobalPosition.X, victim.GlobalPosition.Z ) };
			var flat = (restBasis * Vector3.Forward).Flat().SafeNormal();
			victim.GlobalBasis = flat == Vector3.Zero ? restBasis : Shapes.LookAt( flat );
			victim.Grabbed = false;
			victim.Pull( Vector3.Zero );
			victim.Stun( PinballFx.HumanStun + 0.3f );
		}
		QueueFree();
	}
}

/// <summary>
/// A pop bumper's flash where a ball (or a flipper) hits: a neon ring springing out, and a blink of light. Chaining
/// balls make dozens a second, so the rings share one material a colour (faded by the instance's own transparency),
/// only `LightMax` blink a light at once, and past `LiveMax` alive no new one is made.
/// </summary>
public partial class BumperFlash : Node3D
{
	float age, size;
	MeshInstance3D ring;
	OmniLight3D light;
	static TorusMesh torus;
	static readonly Dictionary<Color, StandardMaterial3D> paints = new();
	static int live, lights;
	const int LiveMax = 16, LightMax = 4;

	public static void Spawn( Vector3 at, Vector3 facing, Color colour, float size = 1f )
	{
		if ( PinballFx.PerfOff == "flash" || live >= LiveMax ) return;
		var root = (Engine.GetMainLoop() as SceneTree)?.CurrentScene;
		if ( root is null ) return;
		var f = new BumperFlash { Name = "Bumper Flash", size = size };
		live++;
		root.AddChild( f );
		f.GlobalPosition = at;
		if ( !paints.TryGetValue( colour, out var paint ) )
		{
			paints[colour] = paint = new StandardMaterial3D
			{
				AlbedoColor = colour, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				EmissionEnabled = true, Emission = colour, EmissionEnergyMultiplier = 3f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			paint.SetMeta( "no_caustics", true );
		}
		torus ??= new TorusMesh { InnerRadius = 0.8f, OuterRadius = 1f, Rings = 24, RingSegments = 6 };
		f.ring = new MeshInstance3D { Mesh = torus, MaterialOverride = paint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		f.AddChild( f.ring );
		f.ring.GlobalBasis = GunKit.Along( facing == Vector3.Zero ? Vector3.Up : facing.Normalized() );
		if ( lights < LightMax )
		{
			lights++;
			f.light = new OmniLight3D { LightColor = colour, LightEnergy = 4f * size, OmniRange = 2.5f * size, ShadowEnabled = false };
			f.AddChild( f.light );
		}
		f.Tick( 0f );
	}

	public override void _ExitTree()
	{
		live--;
		if ( light is not null ) { lights--; light = null; }
	}

	void Tick( float dt )
	{
		age += dt;
		var t = MathF.Min( 1f, age / 0.22f );
		var grow = 1f - (1f - t) * (1f - t);
		ring.Scale = Vector3.One * size * MathX.Lerp( 0.08f, 0.45f, grow );
		ring.Transparency = t;
		if ( light is not null ) light.LightEnergy = 4f * size * (1f - t);
		if ( t >= 1f ) QueueFree();
	}

	public override void _Process( double delta ) => Tick( (float)delta );
}

/// <summary> Pinball-table words over a hit (x2, JACKPOT!, PERFECT!): pop in big, rise and fade. </summary>
public partial class PinballPopup : Label3D
{
	float age, size;
	/// <summary> Words alive now: each is a text mesh, so past `LiveMax` (a flood of chain hits) no more are made. </summary>
	static int live;
	const int LiveMax = 8;

	public override void _ExitTree() => live--;

	public static void Show( Vector3 at, string text, Color colour, float size = 1f )
	{
		var root = (Engine.GetMainLoop() as SceneTree)?.CurrentScene;
		if ( root is null ) return;
		if ( PinballFx.PerfOff == "popup" || live >= LiveMax ) return;
		live++;
		var p = new PinballPopup
		{
			Name = "Pinball Popup", Text = text, Font = UiStyle.Display, FontSize = 64, OutlineSize = 18, Modulate = colour,
			OutlineModulate = new Color( 0.12f, 0.02f, 0.2f ), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
			Shaded = false, PixelSize = 0.0035f, size = size, FixedSize = false,
		};
		root.AddChild( p );
		p.GlobalPosition = at;
		p.Scale = Vector3.One * 0.01f;
	}

	public override void _Process( double delta )
	{
		age += (float)delta;
		var pop = age < 0.08f ? age / 0.08f * 1.35f : MathX.Lerp( 1.35f, 1f, MathF.Min( 1f, (age - 0.08f) / 0.12f ) );
		Scale = Vector3.One * size * pop;
		GlobalPosition += Vector3.Up * (float)delta * 0.7f;
		var fade = MathX.Clamp( (0.75f - age) / 0.25f, 0f, 1f );
		Modulate = Modulate with { A = fade };
		OutlineModulate = OutlineModulate with { A = fade };
		if ( age > 0.75f ) QueueFree();
	}
}

/// <summary>
/// The Pinball-Bot's gun models, on the Blaster's rig: made in Blender (`Tools/blender/pinball_guns.py`, in GunKit's gun
/// space) with its moving parts as named nodes, which `PoseLauncher` moves in view and in third person alike. The Pop
/// Bumper's are in PopBumper.cs.
/// </summary>
public static partial class PinballModels
{
	public static readonly Vector3 LauncherMuzzle = new( 25.5f, 0f, 3f );
	const float PlungerTravel = 2.6f;
	static readonly Vector3 LoadedRest = new( 3.4f, 0f, 5.95f );

	static PackedScene launcher;

	public static void Launcher( Node3D gun )
	{
		launcher ??= GD.Load<PackedScene>( "res://assets/models/weapons/pinball_launcher.glb" );
		if ( launcher?.Instantiate() is not Node3D model ) return;
		gun.AddChild( model );
		NoShadows( model );
	}

	internal static void NoShadows( Node n )
	{
		if ( n is GeometryInstance3D g ) g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		foreach ( var k in n.GetChildren() ) NoShadows( k );
	}

	static readonly Dictionary<(ulong, string), Node3D> found = new();
	internal static Node3D Find( Node3D root, string name )
	{
		var key = (root.GetInstanceId(), name);
		if ( !found.TryGetValue( key, out var n ) || (n is not null && !GodotObject.IsInstanceValid( n )) )
		{
			if ( found.Count > 400 ) found.Clear();
			found[key] = n = root.FindChild( name, true, false ) as Node3D;
		}
		return n;
	}

	/// <summary> The plunger pulled back (0 to 1) with the spring stretching, the ball count lit, the lane's ball shown. </summary>
	public static void PoseLauncher( Node3D root, float pull, int ammo, int magazine, float sinceShot )
	{
		if ( Find( root, "Plunger" ) is { } plunger ) plunger.Position = new Vector3( -PlungerTravel * pull + Wobble( pull, sinceShot ), 0f, 0f );
		if ( Find( root, "Spring" ) is { } spring ) spring.Scale = new Vector3( 1f + 0.85f * pull, 1f, 1f );
		if ( Find( root, "Loaded" ) is { } loaded )
		{
			// The ball rides back down the lane with the plunger as it is pulled (rolling as it goes), and is gone with the shot.
			loaded.Visible = ammo > 0 && sinceShot > 0.25f;
			var back = PlungerTravel * pull + Wobble( pull, sinceShot );
			loaded.Position = LoadedRest - new Vector3( back, 0f, 0f );
			loaded.Rotation = new Vector3( 0f, back / 0.95f, 0f );
		}
		for ( var i = 1; i <= 5; i++ )
			if ( Find( root, $"Ball Light {i} Lit" ) is { } lit ) lit.Visible = i <= Math.Min( ammo, 5 ) && (magazine <= 5 || i <= (int)MathF.Ceiling( ammo * 5f / magazine ));
	}

	/// <summary> Just after a shot the plunger snaps home and shudders. </summary>
	static float Wobble( float pull, float sinceShot ) => pull > 0f || sinceShot > 0.4f ? 0f : MathF.Sin( sinceShot * 60f ) * 0.5f * (1f - sinceShot / 0.4f);
}
