using Godot;

/// <summary>
/// The Pop Bumper (Pinball-Bot's slot 2, user's design 12/5, replacing the Flipper Arms): throw a pinball table's pop
/// bumper onto the floor. It pops enemies that touch it (light ones fly off as human pinballs), pops everything round it
/// when it lands on a pack, and lures light enemies in. It is also the Pinball Launcher's partner: a ball with no enemy
/// left to chain to goes to your nearest bumper, which kicks it back at the nearest enemy (a lone boss gets the ball
/// again and again, each pass harder), and with no enemy at all it kicks the ball on to your other bumper.
/// </summary>
public static partial class PinballFx
{
	public const float BumperThrow = 13f, BumperThrowUp = 4f, BumperRadius = 0.5f, PopReach = 1.5f, LandPop = 2.4f, PopRehit = 0.7f;
	public const float LureRange = 8f, LurePull = 2.4f, ManualPopReach = 2.6f, ManualPopCooldown = 1.2f;
	public const float BumperLife = 30f, RallyRange = 24f, KickSpeed = 30f, RallyBonus = 0.1f;
	public const int BumperMax = 2, BumperHits = 15;
	// Its skills.
	public const float HardKickPer = 0.15f, BigBumperPer = 0.12f, BrightLightsPer = 0.2f, RallyPer = 0.06f, SteelPostLife = 10f;
	public const int SteelPostHits = 5;
	public const float LaneRange = 14f, LaneWidth = 0.9f, LaneTick = 0.4f;
	public static float LaneDamage( int n ) => 12f + 10f * n;

	/// <summary> Tests: how often each thing happened. </summary>
	public static int BumpersThrown, Pops, LandPops, ManualPops, BumperKicks, Rallies, LaneZaps, Lured;
}

public partial class PlayerWeapon
{
	public bool Bumpers;
	TimeSince sinceManualPop = 9f;

	public static PlayerWeapon PopBumpers( int slot = 2 ) => new()
	{
		Name = "PopBumper", DisplayName = "Pop Bumper", Slot = slot, ModelName = "bumper", Bumpers = true,
		Damage = 60f, FireRate = 1.4f, Range = 30f, SpreadDegrees = 0f, Recoil = 0.8f,
		MagazineSize = 1, StartingReserve = 0, ReloadTime = 0.1f, Automatic = false,
		MuzzleFlashScale = 0f, ShakePerShot = 0.15f, FovKickPerShot = 1f, ShootSound = "plunger_launch",
	};

	/// <summary> Bumpers you can have down at once (Spare Bumper adds one). </summary>
	public int BumperCap => PinballFx.BumperMax + Skill( SkillId.SpareBumper );
	public int BumpersDown => PopBumper.Of( controller ).Count;

	/// <summary> Left click throws a bumper (the oldest goes if you have them all down); right click pops them all. </summary>
	void UpdateBumpers( bool free )
	{
		Ammo = MagazineSize;
		if ( free && controller.In.JustPressed( "attack1" ) ) ThrowBumper();
		if ( free && controller.In.JustPressed( "attack2" ) ) PopAll();
		if ( ViewModel is not null ) PinballModels.PoseBumper( ViewModel, TimeSinceShot );
	}

	void ThrowBumper()
	{
		if ( !BotShot( 0.7f, 1.4f ) ) return;
		PinballFx.BumpersThrown++;
		var mine = PopBumper.Of( controller );
		while ( mine.Count >= BumperCap ) { mine[0].Break(); mine.RemoveAt( 0 ); }
		var aim = Aim;
		PopBumper.Throw( this, controller, ShotFrom( aim, 0.6f ), aim );
	}

	void PopAll()
	{
		if ( sinceManualPop < PinballFx.ManualPopCooldown ) return;
		var mine = PopBumper.Of( controller ).Where( b => b.Landed ).ToList();
		if ( mine.Count == 0 ) { Sfx.Play2D( "dry_fire", 0.5f, 1.3f ); return; }
		sinceManualPop = 0f;
		PinballFx.ManualPops++;
		foreach ( var b in mine ) b.Pop( PinballFx.ManualPopReach );
	}

	/// <summary> Testing aids. </summary>
	public PopBumper TestThrow() { TimeSinceShot = 999f; ThrowBumper(); return PopBumper.Of( controller ).LastOrDefault(); }
	public void TestPopAll() { sinceManualPop = 9f; PopAll(); }
}

/// <summary> A thrown pop bumper: see the PinballFx notes above. </summary>
public partial class PopBumper : Node3D
{
	public static readonly List<PopBumper> All = new();
	/// <summary> Testing: no lure, so a crab stays where it was put. </summary>
	public static bool TestNoLure;
	PlayerController owner;
	PlayerWeapon weapon;
	Vector3 velocity;
	bool landed, gone;
	float age, flight, squash, laneTick;
	int hitsLeft;
	Node3D look, cap, skirt;
	OmniLight3D light;
	MeshInstance3D lane;
	readonly Dictionary<Creature, double> lastPop = new();

	public bool Landed => landed && !gone;
	public int HitsLeft => hitsLeft;
	public PlayerController Owner => owner;
	/// <summary> The middle of the cap, where balls are kicked from. </summary>
	public Vector3 Top => GlobalPosition + Vector3.Up * 0.45f;
	int Skill( SkillId id ) => Skills.Rank( owner, id );
	float Reach => PinballFx.PopReach * (1f + PinballFx.BigBumperPer * Skill( SkillId.BigBumper ));
	float Damage => (weapon is not null && IsInstanceValid( weapon ) ? weapon.CurrentDamage : 60f) * (1f + PinballFx.HardKickPer * Skill( SkillId.HardKick ));

	/// <summary> Your bumpers, oldest first. </summary>
	public static List<PopBumper> Of( PlayerController owner ) => All.Where( b => b.owner == owner && IsInstanceValid( b ) && !b.gone ).ToList();

	/// <summary> Your nearest bumper on the floor within `range` of `from` (not `skip`). </summary>
	public static PopBumper Nearest( PlayerController owner, Vector3 from, float range, PopBumper skip = null )
	{
		PopBumper best = null;
		var bestD = range;
		foreach ( var b in All )
		{
			if ( b == skip || b.owner != owner || !b.Landed || !IsInstanceValid( b ) ) continue;
			var d = b.Top.DistanceTo( from );
			if ( d < bestD ) { bestD = d; best = b; }
		}
		return best;
	}

	public static PopBumper Throw( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 forward )
	{
		var b = new PopBumper { Name = "Pop Bumper", weapon = weapon, owner = owner, velocity = forward * PinballFx.BumperThrow + Vector3.Up * PinballFx.BumperThrowUp };
		owner.GetTree().CurrentScene.AddChild( b );
		b.GlobalPosition = from;
		b.look = PinballModels.Bumper( b );
		b.look.Scale = Vector3.One * 0.45f;
		b.cap = b.look.GetNodeOrNull<Node3D>( "Cap" );
		b.skirt = b.look.GetNodeOrNull<Node3D>( "Skirt" );
		b.hitsLeft = PinballFx.BumperHits + PinballFx.SteelPostHits * Skills.Rank( owner, SkillId.SteelPost );
		All.Add( b );
		return b;
	}

	public override void _ExitTree() => All.Remove( this );

	public override void _PhysicsProcess( double delta )
	{
		var dt = (float)delta;
		if ( gone ) return;
		if ( !IsInstanceValid( owner ) ) { QueueFree(); return; }
		using var counts = NetCreatures.OwnerRuns( owner );
		using var remoteSounds = Sfx.Remote( owner );
		if ( !landed )
		{
			flight += dt;
			velocity += Vector3.Down * 12f * dt;
			var at = GlobalPosition;
			var step = velocity * dt;
			var tr = Trace.Sphere( owner, 0.2f, at, at + step, Layers.World | Layers.Creature, new Godot.Collections.Array<Rid> { owner.GetRid() } );
			if ( tr.Hit || flight > 3f ) Land( tr.Hit ? tr.HitPosition : at );
			else { GlobalPosition = at + step; look.Rotation += new Vector3( 0f, 9f * dt, 0f ); }
			return;
		}
		age += dt;
		if ( age > PinballFx.BumperLife + PinballFx.SteelPostLife * Skill( SkillId.SteelPost ) ) { Break(); return; }
		Animate( dt );
		Lure( dt );
		// Enemies that touch it are popped.
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || c.Grabbed ) continue;
			if ( SkillFx.NearestPart( c, Top ).DistanceTo( Top ) > Reach ) continue;
			if ( lastPop.TryGetValue( c, out var at ) && Clock.Now - at < PinballFx.PopRehit ) continue;
			PopOne( c );
		}
		// A teammate who walks into it is popped off it (#97).
		var sent = TeamPlay.Sent;
		TeamPlay.Bumper( owner, Top, GlobalPosition, Reach + 0.4f, 8f );
		if ( TeamPlay.Sent != sent ) { Flash( PinballFx.Neon, 1.1f ); Sfx.Play( "pinball_ding", Top, 0.7f, 1.3f ); }
		// Your pinballs that reach it are kicked on.
		foreach ( var ball in BotBall.All.OfType<Pinball>().ToList() )
			if ( ball.Owner == owner && !ball.Ended && ball.GlobalPosition.DistanceTo( Top ) < PinballFx.BumperRadius + PinballFx.Radius + 0.15f && ball.SinceBumper > 0.15f )
			{
				Kick( ball );
				if ( gone ) return;
			}
		Lane( dt );
	}

	void Land( Vector3 at )
	{
		var floor = Trace.Ray( owner, at + Vector3.Up * 0.3f, at + Vector3.Down * 30f, Layers.World, new Godot.Collections.Array<Rid> { owner.GetRid() } );
		GlobalPosition = floor.Hit ? floor.HitPosition : at;
		landed = true;
		look.Rotation = Vector3.Zero;
		look.Scale = Vector3.One;
		squash = 1f;
		light = new OmniLight3D { Name = "Glow", LightColor = PinballFx.Neon, LightEnergy = 1.2f, OmniRange = 3f, ShadowEnabled = false, Position = Vector3.Up * 0.6f };
		AddChild( light );
		Sfx.Play( "pinball_ding", Top, 0.8f, 0.8f );
		SeaStir.SiltRing( GlobalPosition, 0.5f );
		// Thrown onto a pack: it pops everything round it at once.
		var near = Creature.Everyone.Where( c => IsInstanceValid( c ) && c.IsEnemy && !c.IsDead && !c.Grabbed && SkillFx.NearestPart( c, Top ).DistanceTo( Top ) < PinballFx.LandPop ).ToList();
		if ( near.Count > 0 )
		{
			PinballFx.LandPops++;
			foreach ( var c in near ) PopOne( c );
			Shockwave.Spawn( GetTree().CurrentScene, GlobalPosition + Vector3.Up * 0.2f, PinballFx.LandPop, PinballFx.Neon );
		}
	}

	/// <summary> A pop of everything within `reach` (right click). </summary>
	public void Pop( float reach )
	{
		if ( !Landed ) return;
		var reachNow = reach * (1f + PinballFx.BigBumperPer * Skill( SkillId.BigBumper ));
		foreach ( var c in Creature.Everyone.ToList() )
			if ( IsInstanceValid( c ) && c.IsEnemy && !c.IsDead && !c.Grabbed && SkillFx.NearestPart( c, Top ).DistanceTo( Top ) < reachNow ) PopOne( c );
		TeamPlay.Bumper( owner, Top, GlobalPosition, reachNow + 0.4f, 11f );
		Shockwave.Spawn( GetTree().CurrentScene, GlobalPosition + Vector3.Up * 0.2f, reachNow, PinballFx.Yellow );
		Flash( PinballFx.Yellow, 1.4f );
		Sfx.Play( "pinball_ding", Top, 0.9f, 1.2f );
	}

	/// <summary> One enemy popped: hurt, and a light one flung away as a human pinball (a heavy one shoved and dazed). </summary>
	void PopOne( Creature c )
	{
		lastPop[c] = Clock.Now;
		PinballFx.Pops++;
		var part = SkillFx.NearestPart( c, Top );
		var away = (part - GlobalPosition).Flat().SafeNormal();
		if ( away == Vector3.Zero ) away = Rng.OnSphere().Flat().SafeNormal();
		var damage = Damage;
		SkillFx.HitPart( c, damage, Top, owner );
		PinballFx.HitSound( part, 2, 1f, heavy: true );
		Flash( PinballFx.Neon, 1.1f );
		if ( c.IsDead ) { weapon?.MarkKill(); return; }
		weapon?.MarkHit();
		if ( c.Pullable && !c.Carried )
		{
			// Off toward the next enemy along, as a bumper sends a ball.
			if ( PinballFx.NextTarget( part, away, PinballFx.ChainRange, c ) is { } next ) away = away.Lerp( (SkillFx.NearestPart( next, part ) - part).Flat().SafeNormal(), 0.5f ).SafeNormal();
			HumanPinball.Launch( weapon, owner, c, (away + Vector3.Up * 0.35f).SafeNormal() * PinballFx.LaunchSpeed * 1.1f, damage );
		}
		else
		{
			SkillFx.Shove( c, away * 1.5f + Vector3.Up * 0.3f );
			c.Stun( PinballFx.HumanStun );
		}
	}

	/// <summary> A ball hit it: kicked at the nearest enemy (a lone boss gets it back), else on to your other bumper. </summary>
	void Kick( Pinball ball )
	{
		PinballFx.BumperKicks++;
		// The nearest enemy it can see (issue #69: one behind a rock got the ball, which hit the rock).
		var target = PinballFx.NextTarget( Top, Vector3.Forward, PinballFx.ChainRange * 1.6f, null, null, -1f, nearest: true );
		var other = target is null ? Nearest( owner, Top, PinballFx.LaneRange * 1.5f, this ) : null;
		var speed = MathF.Max( ball.Velocity.Length() * 1.1f, PinballFx.KickSpeed );
		Vector3 dir;
		if ( target is not null ) dir = (PinballFx.AimAt( target, Top ) - Top).SafeNormal();
		else if ( other is not null ) dir = (other.Top - Top).SafeNormal();
		else dir = (ball.GlobalPosition - Top).Flat().SafeNormal() + Vector3.Up * 0.15f;
		if ( dir == Vector3.Zero ) dir = Vector3.Forward;
		ball.Bumped( this, Top + dir.SafeNormal() * (PinballFx.BumperRadius + PinballFx.Radius + 0.1f), dir.SafeNormal() * speed, target, other,
			1f + PinballFx.RallyBonus + PinballFx.RallyPer * Skill( SkillId.Rally ) );
		Flash( target is not null ? PinballFx.Yellow : PinballFx.Cyan, 1.2f );
		PinballFx.HitSound( Top, ball.Rallies + 1, 1f );
		if ( --hitsLeft <= 0 ) Break();
	}

	/// <summary> Light enemies near by drift in toward it (Bright Lights: further and faster). </summary>
	void Lure( float dt )
	{
		if ( TestNoLure ) return;
		var lights = Skill( SkillId.BrightLights );
		var range = PinballFx.LureRange * (1f + PinballFx.BrightLightsPer * lights);
		var pull = PinballFx.LurePull * (1f + PinballFx.BrightLightsPer * lights);
		foreach ( var c in Creature.Everyone )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || !c.Pullable || c.Carried ) continue;
			var to = (GlobalPosition - c.GlobalPosition).Flat();
			var d = to.Length();
			if ( d > range || d < Reach * 0.6f ) continue;
			c.Pull( to / d * MathF.Min( d, pull * dt ) );
			PinballFx.Lured++;
		}
	}

	/// <summary> Bumper Lane: two of your bumpers within reach of each other zap what crosses the line between them. </summary>
	void Lane( float dt )
	{
		var rank = Skill( SkillId.BumperLane );
		var partner = rank > 0 ? Of( owner ).Where( b => b != this && b.Landed && b.GetInstanceId() > GetInstanceId() && b.GlobalPosition.DistanceTo( GlobalPosition ) < PinballFx.LaneRange ).FirstOrDefault() : null;
		if ( partner is null ) { if ( lane is not null ) lane.Visible = false; return; }
		if ( lane is null )
		{
			var glow = Sculpt.Glow( PinballFx.Cyan with { A = 0.55f }, 2.5f );
			glow.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
			lane = GunKit.Line( this, glow, 0.05f );
		}
		var a = Top;
		var b = partner.Top;
		GunKit.Lay( lane, a, b );
		if ( (laneTick -= dt) > 0f ) return;
		laneTick = PinballFx.LaneTick;
		var line = b - a;
		var length = line.Length();
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
			var p = SkillFx.NearestPart( c, (a + b) * 0.5f );
			var t = MathX.Clamp( (p - a).Dot( line ) / (length * length), 0f, 1f );
			var on = a + line * t;
			if ( on.DistanceTo( p ) > PinballFx.LaneWidth ) continue;
			PinballFx.LaneZaps++;
			SkillFx.Zap( on, p );
			SkillFx.HitPart( c, PinballFx.LaneDamage( rank ) * (weapon?.UpgradeScale ?? 1f), on, owner );
			if ( c.IsDead ) weapon?.MarkKill(); else weapon?.MarkHit();
		}
	}

	void Flash( Color colour, float size )
	{
		squash = 1f;
		if ( light is not null ) { light.LightColor = colour; light.LightEnergy = 5f; }
		BumperFlash.Spawn( Top, Vector3.Up, colour, size );
	}

	/// <summary> The cap squashes down and springs back on each pop; the skirt glows and the light settles. </summary>
	void Animate( float dt )
	{
		squash = MathF.Max( 0f, squash - dt * 6f );
		if ( cap is not null ) cap.Scale = new Vector3( 1f + 0.18f * squash, 1f - 0.35f * squash, 1f + 0.18f * squash );
		if ( skirt is not null ) skirt.Scale = Vector3.One * (1f + 0.12f * squash);
		if ( light is not null ) light.LightEnergy = MathX.Approach( light.LightEnergy, 1.2f + 0.3f * MathF.Sin( age * 4f ), dt * 10f );
	}

	/// <summary> Worn out (or replaced): a last pop of light and it's gone. </summary>
	public void Break()
	{
		if ( gone ) return;
		gone = true;
		All.Remove( this );
		BumperFlash.Spawn( Top, Vector3.Up, PinballFx.Neon, 1.6f );
		Sfx.Play( "pinball_hit_6", Top, 0.6f, 0.7f );
		QueueFree();
	}
}

public static partial class PinballModels
{
	public static readonly Vector3 BumperMuzzle = new( 14f, 0f, 6f );

	/// <summary>
	/// A pinball table's pop bumper, in metres: a dark base, a neon skirt ring that springs out on a pop, a chrome post,
	/// and a big white-and-neon cap with a star on top. Its "Cap" and "Skirt" nodes move.
	/// </summary>
	public static Node3D Bumper( Node3D parent )
	{
		var n = new Node3D { Name = "Bumper Look" };
		parent.AddChild( n );
		var dark = GunKit.Paint( new Color( 0.08f, 0.06f, 0.12f ), 0.5f );
		var chrome = GunKit.Paint( PinballFx.Chrome, 0.08f, 1f );
		var neon = Sculpt.Glow( PinballFx.Neon, 3f );
		var white = GunKit.Paint( new Color( 0.95f, 0.95f, 1f ), 0.3f, 0f, 0.4f );
		var yellow = Sculpt.Glow( PinballFx.Yellow, 2.5f );
		GunKit.Part( n, new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.5f, Height = 0.14f, RadialSegments = 28, Rings = 1 }, dark, new Vector3( 0f, 0.07f, 0f ), null, "Base" );
		var skirt = new Node3D { Name = "Skirt", Position = new Vector3( 0f, 0.2f, 0f ) };
		n.AddChild( skirt );
		GunKit.Part( skirt, new TorusMesh { InnerRadius = 0.38f, OuterRadius = 0.5f, Rings = 28, RingSegments = 10 }, neon, Vector3.Zero, null, "Ring" );
		GunKit.Part( n, new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.15f, Height = 0.3f, RadialSegments = 16, Rings = 1 }, chrome, new Vector3( 0f, 0.3f, 0f ), null, "Post" );
		var cap = new Node3D { Name = "Cap", Position = new Vector3( 0f, 0.42f, 0f ) };
		n.AddChild( cap );
		GunKit.Part( cap, new CylinderMesh { TopRadius = 0.4f, BottomRadius = 0.44f, Height = 0.12f, RadialSegments = 28, Rings = 1 }, white, Vector3.Zero, null, "Cap Rim" );
		GunKit.Part( cap, new SphereMesh { Radius = 0.4f, Height = 0.36f, RadialSegments = 28, Rings = 10, IsHemisphere = true }, neon, new Vector3( 0f, 0.05f, 0f ), null, "Dome" );
		// A star on the dome.
		for ( var i = 0; i < 5; i++ )
		{
			var a = i * MathF.Tau / 5f;
			GunKit.Part( cap, new BoxMesh { Size = new Vector3( 0.05f, 0.03f, 0.22f ) }, yellow, new Vector3( MathF.Sin( a ) * 0.09f, 0.24f, MathF.Cos( a ) * 0.09f ), new Basis( Vector3.Up, a ), "Star" );
		}
		NoShadows( n );
		return n;
	}

	/// <summary> The Pop Bumper in hand: a stubby launcher cradling the next bumper on top ("Loaded", gone a beat after a throw). </summary>
	public static void BumperGun( Node3D gun )
	{
		var dark = GunKit.Paint( new Color( 0.12f, 0.08f, 0.2f ), 0.5f );
		var chrome = GunKit.Paint( PinballFx.Chrome, 0.1f, 1f );
		GunKit.Grip( gun, dark );
		GunKit.Block( gun, new Vector3( 5f, 0f, 3f ), new Vector3( 12f, 3.4f, 2.6f ), dark, 0f, 0.6f );
		GunKit.Barrel( gun, new Vector3( 11.5f, 0f, 3f ), 1.3f, 2f, chrome, 1.5f, 24 );
		GunKit.Lamp( gun, new Vector3( 0f, 1.75f, 3.4f ), Vector3.Back, 0.4f, PinballFx.Neon );
		GunKit.Lamp( gun, new Vector3( 0f, -1.75f, 3.4f ), Vector3.Forward, 0.4f, PinballFx.Neon );
		// The bumper on top (built in metres, so scaled to inches: 1 m is 39.4).
		var loaded = new Node3D { Name = "Loaded", Position = new Vector3( 6f, 0f, 4.3f ), RotationDegrees = new Vector3( 90f, 0f, 0f ), Scale = Vector3.One * 9f };
		gun.AddChild( loaded );
		Bumper( loaded );
	}

	/// <summary> The next bumper sits on the gun, gone for a beat after a throw and popping back in. </summary>
	public static void PoseBumper( Node3D root, float sinceShot )
	{
		if ( Find( root, "Loaded" ) is not { } loaded ) return;
		loaded.Visible = sinceShot > 0.35f;
		var t = MathX.Clamp( (sinceShot - 0.35f) / 0.15f, 0f, 1f );
		loaded.Scale = Vector3.One * 9f * (0.3f + 0.7f * t);
	}
}
