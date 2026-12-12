using Godot;

/// <summary> Kraken-Bot's Siphon Gun numbers (slot 2, user's pick 12/11; it took the Anchor Flail's place). </summary>
public static class SiphonFx
{
	// Darts: tap left click; each one that hits an enemy sticks a sucker on it (up to `MaxPerMob` of yours on one).
	public const float FireRate = 3f, ReloadTime = 1.6f, DartSpeed = 45f, DartGravity = 3f, DartDamage = 8f, DartLife = 1.2f;
	public const int Drum = 4, Reserve = 48, MaxPerMob = 3;
	// A sucker drains `Drain` a second (health upgrades scale it) for `SuckerLife` s; `HealShare` of it heals you, at most
	// `HealCap` a second from every sucker together (user's ok: so a late, crowded wave can't make Kraken-Bot unkillable).
	public const float Drain = 8f, SuckerLife = 8f, DrainTick = 0.25f, HealShare = 0.5f, HealCap = 20f;
	// Right click, Rip: every sucker of yours comes out at once for `RipDamage` each, and pulls the mob toward you.
	public const float RipDamage = 35f, RipPull = 3f, RipPullPer = 1.5f, RipCooldown = 0.4f;
	public const float DeepSuckersPer = 0.12f, BloodthirstPer = 0.08f, BarbedPer = 0.12f, YankPer = 0.25f;
	public static float SpreadRange( int n ) => 4f + 2f * n;
	public const int FrenzyNeeds = 6;
	public static float FrenzyCooldown( int n ) => 35f - 5f * n;
	public static float FeederRadius( int n ) => 2f + 0.5f * n;

	public static readonly Color Blood = new( 0.75f, 0.06f, 0.1f );

	/// <summary> Tests: how often each thing happened. </summary>
	public static int Darts, Stuck, Refused, Rips, Ripped, Spread, Frenzies, Fed;
	public static float Drained, Healed;

	// The heal budget, per robot: `HealCap` a second, banked up to one second's worth.
	static readonly Dictionary<PlayerController, (float Left, double At)> budget = new();

	/// <summary> Heals the robot (its own machine only) by `amount`, within the cap. Returns what was healed. </summary>
	public static float Heal( PlayerController owner, float amount )
	{
		if ( owner is null || !GodotObject.IsInstanceValid( owner ) || owner.IsRemote || amount <= 0f ) return 0f;
		if ( owner.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" ) is not { IsAlive: true, Health: { } health } ) return 0f;
		var now = Clock.Now;
		var (left, at) = budget.TryGetValue( owner, out var b ) ? b : (HealCap, now);
		left = MathF.Min( HealCap, left + (float)(now - at) * HealCap );
		var give = MathF.Min( amount, MathF.Min( left, health.MaxHealth - health.Current ) );
		budget[owner] = (left - MathF.Max( 0f, give ), now);
		if ( give <= 0f ) return 0f;
		health.Heal( give );
		Healed += give;
		return give;
	}

	/// <summary> The siphon gun a robot carries (for its upgrade scale), or null. </summary>
	public static PlayerWeapon GunOf( PlayerController owner ) => owner?.GetNodeOrNull<WeaponInventory>( "WeaponInventory" )?.Weapons.FirstOrDefault( w => w.Siphon );
}

/// <summary>
/// Kraken-Bot's Siphon Gun (slot 2, user's pick 12/11). Left click fires sucker darts (4 a drum) that stick to enemies and
/// drain them, half of it healing you (capped). Right click rips every one of your suckers out at once: a hit each and a
/// pull toward you. Its tree is Leech: Deep Suckers, Big Drum, Bloodthirst, Barbed Suckers, Spreading Suckers, Yank,
/// Feeding Frenzy. Online every machine flies its own copy of each dart and sticks its own suckers; only the shooter's
/// drain and rips land (the host's copy pulls the mobs, which only the host moves), and only the shooter's machine heals it.
/// </summary>
public partial class PlayerWeapon
{
	public bool Siphon;
	float ripCooldown, frenzyCooldown;
	/// <summary> The drum's turn (a notch a dart). </summary>
	public float SiphonTurn { get; private set; }
	/// <summary> Tests: how many suckers the last rip pulled. </summary>
	public int LastRip { get; private set; }

	public static PlayerWeapon SiphonGun( int slot = 2 ) => new()
	{
		Name = "SiphonGun", DisplayName = "Siphon Gun", Slot = slot, ModelName = "siphon", Siphon = true,
		Damage = SiphonFx.DartDamage, FireRate = SiphonFx.FireRate, Range = 40f, SpreadDegrees = 0f, Recoil = 0.8f,
		MagazineSize = SiphonFx.Drum, StartingReserve = SiphonFx.Reserve, ReloadTime = SiphonFx.ReloadTime, Automatic = false,
		MuzzleFlashScale = 0f, ShakePerShot = 0.08f, FovKickPerShot = 0.6f, ShootSound = "siphon_shoot",
	};

	void UpdateSiphon( float dt, bool free )
	{
		ripCooldown -= dt;
		frenzyCooldown -= dt;
		if ( controller.In.JustPressed( "reload" ) && Ammo < MagazineSize ) StartReload();
		if ( free && controller.In.JustPressed( "attack1" ) )
		{
			if ( Ammo <= 0 && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); else Sfx.Play2D( "dry_fire" ); }
			else FireDart();
		}
		if ( free && controller.In.JustPressed( "attack2" ) ) Rip();
		SiphonTurn = MathX.Lerp( SiphonTurn, MathF.Round( SiphonTurn / (MathF.Tau / SiphonFx.Drum) ) * (MathF.Tau / SiphonFx.Drum), 1f - MathF.Exp( -12f * dt ) );
		if ( ViewModel is not null ) SiphonModels.Pose( this, ViewModel );
	}

	/// <summary> Fires a sucker dart as if clicked (and the testing hook). </summary>
	public bool FireDart()
	{
		if ( !BotShot( 0.85f, Rng.Float( 0.95f, 1.08f ) ) ) return false;
		SiphonFx.Darts++;
		SiphonTurn += MathF.Tau / SiphonFx.Drum + 0.4f;
		var aim = Aim;
		var eye = controller.Camera is { } cam && !controller.IsRemote ? cam.GlobalPosition : controller.EyeTransform.Origin;
		// A light aim assist like the pinball's: an enemy close beside the line is aimed at.
		var ray = Trace.Ray( controller, eye, eye + aim * 60f, Layers.World | Layers.Creature | Layers.Player, new Godot.Collections.Array<Rid> { controller.GetRid() } );
		var from = ShotFrom( aim, 0.6f );
		var dir = aim;
		if ( Shootables.Find( ray.Node )?.ShotOwner is not Creature && TeamPlay.Of( ray.Node ) is null && CaptainFx.AimTarget( controller, eye, aim, 4f ) is { } helped )
			dir = (PinballFx.AimPoint( helped ) - from).SafeNormal();
		else if ( ray.Hit ) dir = (ray.HitPosition - from).SafeNormal();
		SuckerDart.Fire( this, controller, from, dir * SiphonFx.DartSpeed );
		return true;
	}

	/// <summary> Rip: every sucker of this robot's comes out at once (and the testing hook). Returns how many. </summary>
	public int Rip()
	{
		if ( ripCooldown > 0f ) return 0;
		var mine = Sucker.Of( controller );
		LastRip = mine.Count;
		if ( mine.Count == 0 ) { Sfx.Play2D( "dry_fire", 0.4f, 1.3f, Sfx.GunBus ); return 0; }
		ripCooldown = SiphonFx.RipCooldown;
		SiphonFx.Rips++;
		var damage = SiphonFx.RipDamage * UpgradeScale * (1f + SiphonFx.BarbedPer * Skill( SkillId.BarbedSuckers ));
		var yank = 1f + SiphonFx.YankPer * Skill( SkillId.Yank );
		// Per mob: its suckers come out together, then it is pulled (harder the more came out).
		var perMob = new Dictionary<Creature, int>();
		foreach ( var s in mine )
		{
			if ( s.Victim is { } v && IsInstanceValid( v ) && !v.IsDead ) perMob[v] = perMob.GetValueOrDefault( v ) + 1;
			s.Pop();
		}
		var at = controller.GlobalPosition;
		foreach ( var (c, count) in perMob )
		{
			if ( !IsInstanceValid( c ) || c.IsDead ) continue;
			SiphonFx.Ripped += count;
			SkillFx.HitPart( c, damage * count, at + Vector3.Up, controller );
			if ( c.IsDead ) { MarkKill(); continue; }
			MarkHit();
			var to = (at - c.GlobalPosition).Flat();
			var dist = to.Length();
			if ( KrakenFx.Launchable( c ) && dist > 2.2f )
			{
				// Pulled in toward the robot, never past it.
				var speed = MathF.Min( (SiphonFx.RipPull + SiphonFx.RipPullPer * count) * yank, dist * 1.6f );
				KrakenFlight.Launch( controller, this, c, to / dist * speed + Vector3.Up * 3f );
			}
			else KrakenFx.Stagger( c, 0.25f );
		}
		Sfx.Play2D( "gorevac_splat", 0.8f, Rng.Float( 0.9f, 1.05f ), Sfx.GunBus );
		juice?.Shake( 0.15f + 0.05f * Math.Min( 6, mine.Count ) );
		// Feeding Frenzy: a big rip heals to full now and then.
		var frenzy = Skill( SkillId.FeedingFrenzy );
		if ( frenzy > 0 && mine.Count >= SiphonFx.FrenzyNeeds && frenzyCooldown <= 0f )
		{
			frenzyCooldown = SiphonFx.FrenzyCooldown( frenzy );
			if ( !controller.IsRemote && controller.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" ) is { IsAlive: true, Health: { } h } )
			{
				SiphonFx.Frenzies++;
				h.Heal( h.MaxHealth );
				PinballPopup.Show( at + Vector3.Up * 2.2f, "FEEDING FRENZY!", SiphonFx.Blood, 1f );
			}
		}
		return mine.Count;
	}

	public float FrenzyCooldownLeft => MathF.Max( 0f, frenzyCooldown );
}

/// <summary> A sucker dart in flight: a short arc, and a sucker on the first enemy it meets. </summary>
public partial class SuckerDart : Node3D
{
	PlayerController owner;
	PlayerWeapon weapon;
	Vector3 velocity;
	float age;
	Godot.Collections.Array<Rid> exclude;
	static CylinderMesh shaft;
	static SphereMesh cup;

	public static void Fire( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 velocity )
	{
		var d = new SuckerDart { Name = "Sucker Dart", weapon = weapon, owner = owner, velocity = velocity };
		owner.GetTree().CurrentScene.AddChild( d );
		d.GlobalPosition = from;
		d.exclude = new Godot.Collections.Array<Rid> { owner.GetRid() };
		shaft ??= new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.02f, Height = 0.3f, RadialSegments = 6, Rings = 1 };
		cup ??= new SphereMesh { Radius = 0.07f, Height = 0.09f, RadialSegments = 12, Rings = 4 };
		var look = new Node3D { Name = "Look" };
		d.AddChild( look );
		look.AddChild( new MeshInstance3D { Mesh = shaft, MaterialOverride = KrakenModels.Hide, Rotation = new Vector3( MathF.PI * 0.5f, 0f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		look.AddChild( new MeshInstance3D { Mesh = cup, MaterialOverride = KrakenModels.Pale, Position = new Vector3( 0f, 0f, -0.16f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		d.Face();
	}

	void Face()
	{
		var dir = velocity.SafeNormal();
		if ( dir != Vector3.Zero ) GlobalBasis = Basis.LookingAt( dir, MathF.Abs( dir.Y ) > 0.95f ? Vector3.Forward : Vector3.Up );
	}

	public override void _PhysicsProcess( double delta )
	{
		var dt = (float)delta;
		age += dt;
		if ( !IsInstanceValid( owner ) || age > SiphonFx.DartLife ) { QueueFree(); return; }
		using var remoteSounds = Sfx.Remote( owner );
		velocity += Vector3.Down * SiphonFx.DartGravity * dt;
		var from = GlobalPosition;
		var to = from + velocity * dt;
		var tr = Trace.Ray( owner, from, to, Layers.World | Layers.Creature | Layers.Player, exclude );
		if ( !tr.Hit ) { GlobalPosition = to; Face(); return; }
		// A teammate (a troll, #97): a sucker on them drains their health into this robot's Siphon Gun ammo.
		if ( TeamPlay.Of( tr.Node ) is { } mate )
		{
			TeamPlay.Siphon( owner, mate, tr.HitPosition );
			QueueFree();
			return;
		}
		if ( SkillFx.EnemyOf( tr.Node ) is { } c && tr.Node is Node3D part )
		{
			var dir = velocity.SafeNormal();
			var shootable = Shootables.Find( tr.Node );
			if ( shootable is not null && !shootable.IsDead ) shootable.ReceiveShot( SiphonFx.DartDamage * (IsInstanceValid( weapon ) ? weapon.UpgradeScale : 1f), tr.Node, dir, tr.HitPosition, owner.GlobalPosition, owner, true );
			if ( IsInstanceValid( c ) && !c.IsDead ) Sucker.Stick( owner, c, part, tr.HitPosition, -dir );
			Sfx.Play( "siphon_stick", tr.HitPosition, 0.8f, Rng.Float( 0.92f, 1.1f ) );
		}
		else
		{
			if ( Shootables.Find( tr.Node ) is GlowBulb bulb ) bulb.ReceiveShot( 20f, tr.Node, velocity.SafeNormal(), tr.HitPosition, owner.GlobalPosition, owner, true );
			Fx.ImpactWorld( tr.HitPosition, tr.Normal );
		}
		QueueFree();
	}
}

/// <summary>
/// A sucker stuck on an enemy: it rides the part it hit and drains the enemy for `SuckerLife` s, a little red pulse
/// running down it each tick. A sucker on an enemy that dies jumps on with Spreading Suckers, or drops off.
/// </summary>
public partial class Sucker : Node3D
{
	public Creature Victim { get; private set; }
	PlayerController owner;
	float age, tick;
	MeshInstance3D pulse;
	Node3D cup;
	static CylinderMesh stalk;
	static SphereMesh cupMesh, pulseMesh;
	static TorusMesh rimMesh;
	static StandardMaterial3D bloodGlow;

	public static readonly List<Sucker> All = new();

	public override void _EnterTree() => All.Add( this );
	public override void _ExitTree() => All.Remove( this );

	/// <summary> This robot's live suckers. </summary>
	public static List<Sucker> Of( PlayerController owner )
	{
		var list = new List<Sucker>();
		foreach ( var s in All ) if ( s.owner == owner && IsInstanceValid( s ) && !s.IsQueuedForDeletion() ) list.Add( s );
		return list;
	}

	static int CountOn( PlayerController owner, Creature c )
	{
		var n = 0;
		foreach ( var s in All ) if ( s.owner == owner && s.Victim == c && !s.IsQueuedForDeletion() ) n++;
		return n;
	}

	/// <summary> Sticks a sucker of `owner`'s on `c` at a point of `part` (none past `MaxPerMob` of theirs on one enemy). </summary>
	public static Sucker Stick( PlayerController owner, Creature c, Node3D part, Vector3 at, Vector3 normal )
	{
		if ( c is null || !IsInstanceValid( c ) || c.IsDead || part is null || !IsInstanceValid( part ) ) return null;
		if ( CountOn( owner, c ) >= SiphonFx.MaxPerMob ) { SiphonFx.Refused++; return null; }
		SiphonFx.Stuck++;
		var s = new Sucker { Name = "Sucker", Victim = c, owner = owner, TopLevel = true };
		c.GetTree().CurrentScene.AddChild( s );
		var n = normal.SafeNormal();
		if ( n == Vector3.Zero ) n = Vector3.Up;
		s.GlobalTransform = new Transform3D( Basis.LookingAt( -n, MathF.Abs( n.Y ) > 0.95f ? Vector3.Forward : Vector3.Up ), at );
		s.Anchor( part );
		s.Build();
		return s;
	}

	/// <summary> Sticks a sucker on `c` at its nearest part to `near` (Bottom Feeder, Spreading Suckers). </summary>
	public static Sucker StickNear( PlayerController owner, Creature c, Vector3 near )
	{
		if ( PinballFx.PartsOf( c ) is not { } parts ) return null;
		CreaturePart best = null;
		var bestD = float.MaxValue;
		foreach ( var p in parts )
		{
			if ( !IsInstanceValid( p ) ) continue;
			var d = p.GlobalPosition.DistanceSquaredTo( near );
			if ( d < bestD ) { bestD = d; best = p; }
		}
		if ( best is null ) return null;
		var at = best.GlobalPosition;
		return Stick( owner, c, best, at, (near - at).SafeNormal() );
	}

	void Build()
	{
		// Big enough to read from across a fight (12/12, user's ask): a wide pale cup with a thick rim, a fat stalk.
		stalk ??= new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.065f, Height = 0.3f, RadialSegments = 8, Rings = 1 };
		cupMesh ??= new SphereMesh { Radius = 0.14f, Height = 0.12f, RadialSegments = 14, Rings = 4, IsHemisphere = true };
		rimMesh ??= new TorusMesh { InnerRadius = 0.1f, OuterRadius = 0.17f, Rings = 16, RingSegments = 8 };
		pulseMesh ??= new SphereMesh { Radius = 0.045f, Height = 0.09f, RadialSegments = 8, Rings = 4 };
		bloodGlow ??= new StandardMaterial3D { AlbedoColor = SiphonFx.Blood, EmissionEnabled = true, Emission = SiphonFx.Blood, EmissionEnergyMultiplier = 2.5f, Roughness = 0.4f };
		// Forward (-Z) is into the body: the cup sits on the skin, the stalk sticks out behind it.
		// The cup squeezes with each drain tick and pops in when it lands (`cup`'s scale, in _Process).
		cup = new Node3D { Name = "Cup", Scale = Vector3.One * 0.01f };
		AddChild( cup );
		cup.AddChild( new MeshInstance3D { Mesh = cupMesh, MaterialOverride = KrakenModels.Pale, Rotation = new Vector3( -MathF.PI * 0.5f, 0f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		cup.AddChild( new MeshInstance3D { Mesh = rimMesh, MaterialOverride = KrakenModels.Pale, Position = new Vector3( 0f, 0f, -0.01f ), Rotation = new Vector3( MathF.PI * 0.5f, 0f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		cup.AddChild( new MeshInstance3D { Mesh = stalk, MaterialOverride = KrakenModels.Hide, Position = new Vector3( 0f, 0f, 0.2f ), Rotation = new Vector3( MathF.PI * 0.5f, 0f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		pulse = new MeshInstance3D { Mesh = pulseMesh, MaterialOverride = bloodGlow, Position = new Vector3( 0f, 0f, 0.08f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		cup.AddChild( pulse );
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		age += dt;
		if ( !IsInstanceValid( owner ) ) { QueueFree(); return; }
		if ( Victim is null || !IsInstanceValid( Victim ) || Victim.IsDead ) { Jump(); return; }
		if ( age > SiphonFx.SuckerLife ) { QueueFree(); return; }
		Follow();
		if ( IsQueuedForDeletion() ) return;
		// The pulse runs from the body up the stalk, once a tick.
		var k = 1f - tick / SiphonFx.DrainTick;
		if ( pulse is not null ) pulse.Position = new Vector3( 0f, 0f, 0.04f + 0.3f * MathX.Clamp( k, 0f, 1f ) );
		// Pops in over 0.12 s, then squeezes flat and wide as each tick pulls.
		if ( cup is not null )
		{
			var squeeze = MathF.Sin( MathX.Clamp( k, 0f, 1f ) * MathF.PI ) * 0.2f;
			var grow = MathF.Min( 1f, age / 0.12f );
			cup.Scale = new Vector3( 1f + squeeze, 1f + squeeze, 1f - squeeze ) * grow;
		}
		tick -= dt;
		if ( tick > 0f ) return;
		tick += SiphonFx.DrainTick;
		var gun = SiphonFx.GunOf( owner );
		var rate = SiphonFx.Drain * (gun?.UpgradeScale ?? 1f) * (1f + SiphonFx.DeepSuckersPer * Skills.Rank( owner, SkillId.DeepSuckers ));
		var amount = rate * SiphonFx.DrainTick;
		var at = GlobalPosition;
		var hpBefore = Victim.Health?.Current ?? 0f;
		PlayerPerks.Hurt( Victim, amount, at, at, owner );
		SiphonFx.Drained += amount;
		// Only what really came off heals (a shielded or armoured mob gives less), on the owner's machine.
		var took = MathF.Max( 0f, hpBefore - (IsInstanceValid( Victim ) ? Victim.Health?.Current ?? 0f : 0f) );
		if ( owner.IsRemote || Net.Online && !Net.IsHost ) took = amount;   // a joiner's puppet only drops when the host says so
		var share = SiphonFx.HealShare + SiphonFx.BloodthirstPer * Skills.Rank( owner, SkillId.Bloodthirst );
		SiphonFx.Heal( owner, took * share );
	}

	Node3D anchor;
	Transform3D onAnchor;
	static Transform3D Frame( Node3D n ) => new( n.GlobalBasis.Orthonormalized(), n.GlobalPosition );

	/// <summary> Rides `part` from where it is now (the sucker sits in the scene, so a part shot off never takes it along). </summary>
	void Anchor( Node3D part )
	{
		anchor = part;
		onAnchor = Frame( part ).AffineInverse() * GlobalTransform;
	}

	/// <summary> Keeps to its part; if the part is gone or no longer the enemy's (shot off), moves to the nearest one left. </summary>
	void Follow()
	{
		var lost = anchor is null || !IsInstanceValid( anchor ) || !anchor.IsInsideTree() || anchor.IsQueuedForDeletion();
		if ( !lost && tick <= 0f && PinballFx.PartsOf( Victim ) is { } parts && !parts.Contains( anchor as CreaturePart ) && anchor is CreaturePart ) lost = true;
		if ( lost )
		{
			CreaturePart best = null;
			var bestD = float.MaxValue;
			if ( PinballFx.PartsOf( Victim ) is { } left )
				foreach ( var p in left )
				{
					if ( !IsInstanceValid( p ) || !p.IsInsideTree() ) continue;
					var d = p.GlobalPosition.DistanceSquaredTo( GlobalPosition );
					if ( d < bestD ) { bestD = d; best = p; }
				}
			if ( best is null ) { QueueFree(); return; }
			GlobalPosition = best.GlobalPosition;
			Anchor( best );
		}
		GlobalTransform = Frame( anchor ) * onAnchor;
	}

	/// <summary> The enemy died: with Spreading Suckers the sucker leaps to the nearest enemy in reach, else it drops off. </summary>
	void Jump()
	{
		var n = Skills.Rank( owner, SkillId.SpreadingSuckers );
		var at = GlobalPosition;
		QueueFree();
		if ( n <= 0 ) return;
		var skip = new HashSet<Creature>();
		if ( Victim is not null ) skip.Add( Victim );
		var next = CaptainFx.NearestTo( owner, at, SiphonFx.SpreadRange( n ), skip );
		if ( next is null ) return;
		if ( StickNear( owner, next, at ) is { } s )
		{
			SiphonFx.Spread++;
			SkillFx.Zap( at, s.GlobalPosition );
		}
	}

	/// <summary> Ripped out: a spurt of blood and gone. </summary>
	public void Pop()
	{
		var at = GlobalPosition;
		for ( var i = 0; i < 4; i++ ) GooDroplet.Spawn( at + Rng.InSphere( 0.05f ), Rng.InSphere( 1.5f ) + Vector3.Up, SiphonFx.Blood, Rng.Float( 0.8f, 1.3f ) );
		QueueFree();
	}
}

/// <summary>
/// The Siphon Gun: a maroon dart gun with a revolving drum of sucker darts ("Drum") and a glass tank of drained blood on
/// top, built in gun space like the other code-built guns.
/// </summary>
public static class SiphonModels
{
	public static readonly Vector3 Muzzle = new( 15.5f, 0f, 2.6f );

	public static void Gun( Node3D gun )
	{
		GunKit.Grip( gun, KrakenModels.Purple, KrakenModels.Brass );
		// The body: a long tapered maroon hull with brass bands.
		GunKit.Hull( gun, new[] { (-3.5f, 1.4f, 1.4f, 2.6f), (-1.5f, 2.2f, 2.0f, 2.6f), (5f, 2.0f, 1.8f, 2.6f), (11f, 1.3f, 1.2f, 2.6f), (14.5f, 0.9f, 0.9f, 2.6f) }, KrakenModels.Hide, 2f, 28, "Body" );
		GunKit.Band( gun, new Vector3( -1.4f, 0f, 2.6f ), 2.25f, 0.4f, KrakenModels.Brass );
		GunKit.Band( gun, new Vector3( 11f, 0f, 2.6f ), 1.38f, 0.4f, KrakenModels.Brass );
		// The mouth: a pale sucker ring with a dark throat.
		GunKit.Band( gun, new Vector3( 14.9f, 0f, 2.6f ), 1.2f, 0.6f, KrakenModels.Pale );
		GunKit.Cap( gun, new Vector3( 15.25f, 0f, 2.6f ), Vector3.Right, 0.75f, 0.05f, GunKit.Paint( new Color( 0.05f, 0.02f, 0.03f ), 0.6f ) );
		// The drum of darts under the body, turning a notch a dart.
		var drum = new Node3D { Name = "Drum", Position = new Vector3( 3f, 0f, 0.3f ) };
		gun.AddChild( drum );
		GunKit.AlongX( drum, Vector3.Zero, 1.6f, 3.4f, KrakenModels.Iron, -1f, 20 );
		for ( var k = 0; k < SiphonFx.Drum; k++ )
		{
			var a = k / (float)SiphonFx.Drum * MathF.Tau;
			var o = new Vector3( 0f, MathF.Cos( a ) * 1.65f, MathF.Sin( a ) * 1.65f );
			GunKit.Ball( drum, o + new Vector3( 1.8f, 0f, 0f ), 0.5f, KrakenModels.Pale );
		}
		// The tank on top: glass with drained blood in it, brass ends.
		var glass = new StandardMaterial3D { AlbedoColor = new Color( 0.85f, 0.9f, 1f, 0.22f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f, RimEnabled = true, Rim = 0.6f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		var blood = GunKit.Paint( SiphonFx.Blood, 0.3f, 0f, 1.2f );
		GunKit.AlongX( gun, new Vector3( 8f, 0f, 4.4f ), 0.8f, 4.4f, glass, -1f, 20 );
		GunKit.AlongX( gun, new Vector3( 8f, 0f, 4.2f ), 0.55f, 4f, blood, -1f, 16 );
		GunKit.Cap( gun, new Vector3( 5.75f, 0f, 4.4f ), Vector3.Left, 0.9f, 0.4f, KrakenModels.Brass );
		GunKit.Cap( gun, new Vector3( 10.25f, 0f, 4.4f ), Vector3.Right, 0.9f, 0.4f, KrakenModels.Brass );
		GunKit.Strut( gun, new Vector3( 6.5f, 0f, 3.7f ), new Vector3( 6.5f, 0f, 3.1f ), 0.25f, KrakenModels.Brass );
		GunKit.Strut( gun, new Vector3( 9.5f, 0f, 3.7f ), new Vector3( 9.5f, 0f, 3.1f ), 0.25f, KrakenModels.Brass );
		// Suction cups down the other side, big at the back and small toward the mouth (12/12, user's ask).
		var throat = GunKit.Paint( new Color( 0.35f, 0.12f, 0.16f ), 0.6f );
		for ( var i = 0; i < 6; i++ )
		{
			var x = -0.5f + 2f * i;
			var r = i < 3 ? 2.15f - 0.05f * i : 2.0f - 0.2f * (i - 2);
			var size = 0.55f - 0.06f * i;
			GunKit.Cap( gun, new Vector3( x, r - 0.05f, 2.4f ), Vector3.Up, size, 0.18f, KrakenModels.Pale );
			GunKit.Cap( gun, new Vector3( x, r + 0.1f, 2.4f ), Vector3.Up, size * 0.5f, 0.06f, throat );
		}
		// A tentacle curled along the side.
		for ( var i = 0; i < 6; i++ )
		{
			var t = i / 5f;
			GunKit.Ball( gun, new Vector3( -1f + 12f * t, -1.9f + 0.4f * t, 2.4f + MathF.Sin( t * MathF.PI * 2f ) * 0.6f ), 0.55f - 0.25f * t, KrakenModels.Hide );
			GunKit.Ball( gun, new Vector3( -1f + 12f * t, -2.3f + 0.35f * t, 2.4f + MathF.Sin( t * MathF.PI * 2f ) * 0.6f ), 0.22f - 0.08f * t, KrakenModels.Pale );
		}
	}

	/// <summary> The drum's turn, first person and in the robot's hands alike. </summary>
	public static void Pose( PlayerWeapon weapon, Node3D root )
	{
		if ( root is null || !GodotObject.IsInstanceValid( root ) ) return;
		if ( root.FindChild( "Drum", true, false ) is Node3D drum ) drum.Rotation = new Vector3( weapon.SiphonTurn, 0f, 0f );
	}
}
