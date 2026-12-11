using Godot;

/// <summary> The Eel-Bot's numbers (the base kit and what one skill point does). </summary>
public static class EelFx
{
	// The Arc Lance: a held beam that arcs on to enemies near the one it holds, building Charge on each.
	public const float TickTime = 0.1f, BeamDamage = 10.5f, BeamReach = 15f, ChainReach = 5f, ChainShare = 0.6f, AimWidth = 1.3f;
	public const int Chains = 2;
	public const float ChargeMain = 4f, ChargeChain = 3f, ChargeMax = 100f, ChargeHold = 2.5f, ChargeDecay = 10f;
	public const float DischargePer = 1.2f, DischargeReach = 25f, DischargeCooldown = 1.5f;
	public const float AmperagePer = 0.1f, LongLeadPer = 1.5f, StaticPer = 0.15f, BatteryPer = 0.2f, GroundedPer = 0.15f;
	public static int MoreChains( int n ) => (n + 1) / 2;
	public static float OverloadDamage( int n ) => 60f + 40f * n;
	public const float OverloadRadius = 4f, OverloadSpread = 30f;
	// The Capacitor Mine: lobbed onto the floor, it zaps the nearest enemies every pulse and blows on right click.
	public const float MineRadius = 6f, PulseTime = 1f, PulseDamage = 18f, PulseCharge = 15f, MineLife = 12f, MineDamage = 80f, MineChargePer = 1f;
	public const int PulseTargets = 3;
	public const float CapacitancePer = 0.15f, FieldPer = 0.6f, QuickPulsePer = 0.1f, MagneticPer = 0.6f, SiphonPer = 3f;
	public static int ThunderBolts( int n ) => 2 + n;
	public static float ThunderDamage( int n ) => 40f + 30f * n;
	public const float ThunderReach = 12f;
	// Ride the Current (mouse 4): a bolt along the aim, through every enemy in the way.
	public const float RideCost = 40f, RideRange = 16f, RideSpeed = 34f, RideDamage = 45f, RideCharge = 25f, RideWidth = 1.6f;
	public const float FastCurrentPer = 0.1f, LongCurrentPer = 2f, GalvanicPer = 0.15f, GalvanicChargePer = 10f, RechargeBackPer = 4f;
	public static float StormTime( int n ) => 2f + n;
	public static float StormDps( int n ) => 15f + 10f * n;

	public static readonly Color Arc = new( 0.45f, 0.85f, 1f ), Hot = new( 0.85f, 1f, 1f ), Hide = new( 0.12f, 0.2f, 0.32f ), Belly = new( 0.95f, 0.85f, 0.3f ), Copper = new( 0.85f, 0.5f, 0.25f );

	/// <summary> Tests: how often each thing happened. </summary>
	public static int Ticks, ChainHits, Discharges, Overloads, Mines, Pulses, Detonations, Thunders, Rides, RideHits;
}

/// <summary>
/// The Charge on enemies (Eel-Bot): the beam, the mines and the ride build it up to `ChargeMax`; it holds for
/// `ChargeHold` after the last top up, then drains. A discharge, a mine going off or Shock and Awe's overload spends it.
/// Each machine keeps its own (online the owner's copy is the one whose damage counts).
/// </summary>
public partial class EelCharge : Node
{
	sealed class Entry { public float Amount; public PlayerController Owner; public double Topped; public float Spark; }
	static readonly Dictionary<Creature, Entry> charges = new();
	static EelCharge driver;

	public static float Of( Creature c ) => c is not null && charges.TryGetValue( c, out var e ) ? e.Amount : 0f;
	public static IEnumerable<Creature> ChargedBy( PlayerController owner ) => charges.Where( kv => kv.Value.Owner == owner && kv.Value.Amount > 0.5f && GodotObject.IsInstanceValid( kv.Key ) && !kv.Key.IsDead ).Select( kv => kv.Key ).ToList();

	public static void Add( Creature c, float amount, PlayerController owner )
	{
		if ( c is null || c.IsDead || amount <= 0f ) return;
		Ensure( owner );
		if ( !charges.TryGetValue( c, out var e ) ) charges[c] = e = new Entry();
		e.Amount = MathF.Min( EelFx.ChargeMax, e.Amount + amount * (1f + EelFx.StaticPer * Skills.Rank( owner, SkillId.StaticBuild )) );
		e.Owner = owner;
		e.Topped = Clock.Now;
		if ( e.Amount >= EelFx.ChargeMax && Skills.Rank( owner, SkillId.ShockAndAwe ) is var awe && awe > 0 ) Overload( c, owner, awe );
	}

	/// <summary> Spends an enemy's charge (all of it), returning how much there was. </summary>
	public static float Take( Creature c )
	{
		if ( c is null || !charges.TryGetValue( c, out var e ) ) return 0f;
		charges.Remove( c );
		return e.Amount;
	}

	/// <summary> Shock and Awe: a full enemy blows, hurting the ones round it and charging them. </summary>
	static void Overload( Creature c, PlayerController owner, int n )
	{
		Take( c );
		EelFx.Overloads++;
		var at = SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up * 0.5f );
		var scale = EelWeapon( owner )?.UpgradeScale ?? 1f;
		SkillFx.HitPart( c, EelFx.OverloadDamage( n ) * scale, at, owner );
		foreach ( var o in Creature.Everyone.ToList() )
		{
			if ( o == c || !GodotObject.IsInstanceValid( o ) || !o.IsEnemy || o.IsDead || o.GlobalPosition.DistanceTo( at ) > EelFx.OverloadRadius ) continue;
			SkillFx.HitPart( o, EelFx.OverloadDamage( n ) * 0.5f * scale, at, owner );
			SkillFx.Zap( at, SkillFx.NearestPart( o, at ) );
			Callable.From( () => { if ( GodotObject.IsInstanceValid( o ) ) Add( o, EelFx.OverloadSpread, owner ); } ).CallDeferred();
		}
		Shockwave.Spawn( (Engine.GetMainLoop() as SceneTree)?.CurrentScene, at, EelFx.OverloadRadius, EelFx.Arc );
		Sfx.Play( "eel_overload", at, 0.8f, Rng.Float( 0.95f, 1.1f ) );
	}

	public static PlayerWeapon EelWeapon( PlayerController owner ) => owner is not null && GodotObject.IsInstanceValid( owner ) ? owner.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => w.Lance ) : null;

	static void Ensure( PlayerController owner )
	{
		if ( driver is not null && GodotObject.IsInstanceValid( driver ) && driver.IsInsideTree() ) return;
		driver = new EelCharge { Name = "EelCharge" };
		owner.GetTree().CurrentScene.AddChild( driver );
	}

	public override void _ExitTree() { if ( driver == this ) { driver = null; charges.Clear(); } }

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		var root = GetTree().CurrentScene;
		foreach ( var (c, e) in charges.ToList() )
		{
			if ( !GodotObject.IsInstanceValid( c ) || c.IsDead ) { charges.Remove( c ); continue; }
			if ( Clock.Now - e.Topped > EelFx.ChargeHold ) e.Amount -= EelFx.ChargeDecay * dt;
			if ( e.Amount <= 0f ) { charges.Remove( c ); continue; }
			// Crackling: more often the fuller it is.
			e.Spark -= dt * (0.5f + 3f * e.Amount / EelFx.ChargeMax);
			if ( e.Spark <= 0f ) { e.Spark = 1f; LightningArc.Spark( root, SkillFx.NearestPart( c, c.GlobalPosition + Rng.InSphere( 1f ) ) ); }
		}
	}
}

/// <summary>
/// The Eel-Bot's guns. The Arc Lance (slot 1): hold left click for a beam on the enemy under the crosshair (aim assist
/// picks one just beside it) that arcs on to `Chains` more near it; every tick builds Charge on each. Right click
/// discharges every enemy you charged: each takes its charge times `DischargePer`. The Capacitor Mine (slot 2): left
/// click lobs a mine onto the floor that zaps the nearest enemies each pulse (charging them); right click blows them
/// all, each soaking up the charge of the enemies near it.
/// </summary>
public partial class PlayerWeapon
{
	public bool Lance, CapMine;
	float beamTick, dischargeReady;
	EelBeam beam;

	public static PlayerWeapon ArcLance( int slot = 1 ) => new()
	{
		Name = "ArcLance", DisplayName = "Arc Lance", Slot = slot, ModelName = "arclance", Lance = true,
		Damage = EelFx.BeamDamage, FireRate = 10f, Range = EelFx.BeamReach, SpreadDegrees = 0f, Recoil = 0f,
		MagazineSize = 60, StartingReserve = 600, ReloadTime = 2f, Automatic = true,
		MuzzleFlashScale = 0f, ShakePerShot = 0.02f, FovKickPerShot = 0f, ShootSound = "eel_beam",
	};

	public static PlayerWeapon CapacitorMines( int slot = 2 ) => new()
	{
		Name = "CapacitorMine", DisplayName = "Capacitor Mine", Slot = slot, ModelName = "capmine", CapMine = true,
		Damage = EelFx.MineDamage, FireRate = 1.2f, Range = 30f, SpreadDegrees = 0f, Recoil = 1f,
		MagazineSize = 2, StartingReserve = 16, ReloadTime = 2.2f, Automatic = false,
		MuzzleFlashScale = 0f, ShakePerShot = 0.15f, FovKickPerShot = 1f, ShootSound = "eel_mine_throw",
	};

	public float BeamScale => 1f + EelFx.AmperagePer * Skill( SkillId.Amperage );
	public float BeamReachNow => EelFx.BeamReach + EelFx.LongLeadPer * Skill( SkillId.LongLead );
	public bool Beaming { get; private set; }

	/// <summary> Testing: hold the beam down without the mouse. </summary>
	public bool TestBeam;

	void UpdateEel( float dt, bool free )
	{
		if ( controller.In.JustPressed( "reload" ) ) StartReload();
		if ( Lance ) UpdateLance( dt, free );
		else
		{
			if ( free && controller.In.JustPressed( "attack1" ) && BotShot( 0.8f, Rng.Float( 0.9f, 1.1f ) ) ) ThrowMine();
			if ( free && controller.In.JustPressed( "attack2" ) ) CapacitorMine.DetonateAll( controller );
		}
	}

	void UpdateLance( float dt, bool free )
	{
		var held = free && (controller.In.Pressed( "attack1" ) || TestBeam) && !IsReloading;
		if ( held && Ammo <= 0 && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); held = false; }
		Beaming = held;
		dischargeReady -= dt;
		if ( free && controller.In.JustPressed( "attack2" ) && dischargeReady <= 0f ) Discharge();
		beam ??= EelBeam.Make( controller );
		if ( !held ) { beam.Hide(); beamTick = 0f; return; }
		beamTick -= dt;
		var targets = BeamTargets();
		// The arc jumps on to a teammate near the last enemy it holds (#97): a buzz and a jolt, no harm.
		var mate = targets.Count > 0 && IsInstanceValid( targets[^1] ) ? TeamPlay.Nearest( controller, targets[^1].GlobalPosition + Vector3.Up * 0.5f, EelFx.ChainReach ) : null;
		beam.Show( BeamFrom(), targets, mate is not null ? TeamPlay.Body( mate ) : null );
		if ( mate is not null ) TeamPlay.Zap( controller, mate, targets[^1].GlobalPosition );
		if ( beamTick > 0f ) return;
		beamTick += EelFx.TickTime;
		if ( beamTick < 0f ) beamTick = 0f;
		if ( !InfiniteAmmo ) Ammo--;
		TimeSinceShot = 0f;
		EelFx.Ticks++;
		if ( EelFx.Ticks % 4 == 0 ) Sfx.Play2D( "eel_beam", 0.5f, Rng.Float( 0.94f, 1.08f ), Sfx.GunBus );
		juice?.Shake( ShakePerShot );
		var damage = CurrentDamage * BeamScale;
		var first = true;
		foreach ( var c in targets )
		{
			if ( !IsInstanceValid( c ) || c.IsDead ) continue;
			SkillFx.HitPart( c, first ? damage : damage * EelFx.ChainShare, BeamFrom(), controller );
			if ( !first ) EelFx.ChainHits++;
			if ( c.IsDead ) { MarkKill(); continue; }
			MarkHit();
			EelCharge.Add( c, first ? EelFx.ChargeMain : EelFx.ChargeChain, controller );
			first = false;
		}
	}

	Vector3 BeamFrom()
	{
		if ( ViewModel is not null && ViewModel.Visible ) return ViewModel.Muzzle().Origin;
		if ( controller.SeenFromOutside && controller.GetNodeOrNull<PlayerRig>( "PlayerRig" )?.WorldMuzzle() is { } held ) return held.Origin;
		return Eye + Aim * 0.5f;
	}

	/// <summary> The enemy the beam holds (under the crosshair or just beside it, in sight), then the ones it arcs on to. </summary>
	List<Creature> BeamTargets()
	{
		var list = new List<Creature>();
		var eye = Eye;
		var aim = Aim;
		var reach = BeamReachNow;
		var exclude = new Godot.Collections.Array<Rid> { controller.GetRid() };
		var tr = Trace.Ray( controller, eye, eye + aim * reach, Layers.World | Layers.Creature, exclude );
		var first = tr.Hit ? SkillFx.EnemyOf( tr.Node ) : null;
		if ( first is null )
		{
			var wall = tr.Hit ? tr.Distance : reach;
			var best = EelFx.AimWidth;
			foreach ( var p in CreaturePart.All )
			{
				if ( !IsInstanceValid( p ) || p.Creature is not Creature { IsEnemy: true, IsDead: false } c ) continue;
				var to = p.GlobalPosition - eye;
				var along = to.Dot( aim );
				if ( along < 0.5f || along > MathF.Min( reach, wall + 1f ) ) continue;
				var off = (to - aim * along).Length() - along * 0.02f;
				if ( off < best ) { best = off; first = c; }
			}
		}
		if ( first is null ) return list;
		list.Add( first );
		var chains = EelFx.Chains + EelFx.MoreChains( Skill( SkillId.ForkedBolt ) );
		var last = first;
		for ( var i = 0; i < chains; i++ )
		{
			var from = last.GlobalPosition;
			Creature next = null;
			var bestD = EelFx.ChainReach;
			foreach ( var c in Creature.Everyone )
			{
				if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || list.Contains( c ) ) continue;
				var d = c.GlobalPosition.DistanceTo( from );
				if ( d < bestD ) { bestD = d; next = c; }
			}
			if ( next is null ) break;
			list.Add( next );
			last = next;
		}
		return list;
	}

	/// <summary> Right click with the lance: every enemy you charged lets it go at once. </summary>
	public void Discharge()
	{
		dischargeReady = EelFx.DischargeCooldown;
		var any = false;
		var scale = UpgradeScale * (1f + EelFx.GroundedPer * Skill( SkillId.Grounded ));
		foreach ( var c in EelCharge.ChargedBy( controller ) )
		{
			if ( c.GlobalPosition.DistanceTo( controller.GlobalPosition ) > EelFx.DischargeReach ) continue;
			var charge = EelCharge.Take( c );
			if ( charge <= 0f ) continue;
			any = true;
			EelFx.Discharges++;
			var at = SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up * 0.5f );
			SkillFx.HitPart( c, charge * EelFx.DischargePer * scale, at, controller );
			SkillFx.Zap( at + Vector3.Up * 2.5f, at );
			LightningArc.Spark( GetTree().CurrentScene, at );
			if ( c.IsDead ) MarkKill(); else { MarkHit(); c.Stun( 0.25f ); }
		}
		if ( !any ) { Sfx.Play2D( "dry_fire", 0.5f, 1.4f ); return; }
		Sfx.Play2D( "eel_discharge", 0.85f, Rng.Float( 0.95f, 1.05f ), Sfx.GunBus );
		juice?.Shake( 0.3f );
		Controls.Rumble( 0.4f );
	}

	void ThrowMine()
	{
		EelFx.Mines++;
		var aim = Aim;
		CapacitorMine.Throw( this, controller, ShotFrom( aim, 0.6f ), aim );
	}

	/// <summary> Testing aids. </summary>
	public void TestMine() { TimeSinceShot = 999f; if ( BotShot() ) ThrowMine(); }
}

/// <summary> The beam drawn from the lance to each enemy in its chain: a jagged bright bolt, redrawn each frame. </summary>
public partial class EelBeam : Node3D
{
	const int Segments = 5, MaxLinks = 6;
	readonly List<MeshInstance3D> bolts = new(), cores = new();
	OmniLight3D light;

	public static EelBeam Make( PlayerController owner )
	{
		var b = new EelBeam { Name = "Arc Beam", TopLevel = true };
		owner.AddChild( b );
		var outer = Sculpt.Glow( EelFx.Arc, 5f );
		var inner = Sculpt.Glow( EelFx.Hot, 7f );
		outer.SetMeta( "no_caustics", true );
		inner.SetMeta( "no_caustics", true );
		for ( var i = 0; i < Segments * MaxLinks; i++ )
		{
			b.bolts.Add( GunKit.Line( b, outer, 0.045f ) );
			b.cores.Add( GunKit.Line( b, inner, 0.016f ) );
		}
		b.light = new OmniLight3D { LightColor = EelFx.Arc, LightEnergy = 2.5f, OmniRange = 6f, ShadowEnabled = false };
		b.AddChild( b.light );
		b.Hide();
		return b;
	}

	public void Show( Vector3 from, List<Creature> chain, Vector3? extra = null )
	{
		Visible = true;
		var used = 0;
		var start = from;
		var points = new List<Vector3>();
		if ( chain.Count == 0 ) points.Add( from + (GetParent<PlayerController>().Camera is { } cam ? -cam.GlobalBasis.Z : Vector3.Forward) * 3f );
		foreach ( var c in chain ) if ( IsInstanceValid( c ) ) points.Add( SkillFx.NearestPart( c, start ) );
		if ( extra is { } e ) points.Add( e );
		foreach ( var end in points.Take( MaxLinks ) )
		{
			var last = start;
			var length = start.DistanceTo( end );
			for ( var i = 1; i <= Segments; i++ )
			{
				var next = i == Segments ? end : start.Lerp( end, i / (float)Segments ) + Rng.InSphere( MathF.Min( 0.4f, length * 0.1f ) );
				bolts[used].Visible = cores[used].Visible = true;
				GunKit.Lay( bolts[used], last, next );
				GunKit.Lay( cores[used], last, next );
				used++;
				last = next;
			}
			start = end;
		}
		for ( var i = used; i < bolts.Count; i++ ) bolts[i].Visible = cores[i].Visible = false;
		light.GlobalPosition = points.Count > 0 ? points[0] : from;
	}

	public new void Hide() { Visible = false; }
}

/// <summary>
/// A capacitor mine: lobbed in an arc, it sits on the floor humming. Each pulse it zaps the `PulseTargets` nearest
/// enemies within reach for a little and charges them. It blows on right click (or at the end of its life): every enemy
/// within reach takes `MineDamage` plus the charge it held (soaked up). Magnetic pulls enemies in; Siphon heals the
/// thrower; Thunderhead calls bolts down on enemies near by.
/// </summary>
public partial class CapacitorMine : Node3D
{
	public static readonly List<CapacitorMine> All = new();
	PlayerController owner;
	PlayerWeapon weapon;
	Vector3 velocity;
	bool landed, gone;
	float age, flight, pulse;
	Node3D look, ring;

	public bool Landed => landed;
	int Skill( SkillId id ) => Skills.Rank( owner, id );
	float Radius => EelFx.MineRadius + EelFx.FieldPer * Skill( SkillId.WideField );

	public static CapacitorMine Throw( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 forward )
	{
		var m = new CapacitorMine { Name = "Capacitor Mine", weapon = weapon, owner = owner, velocity = forward * 15f + Vector3.Up * 3.5f };
		owner.GetTree().CurrentScene.AddChild( m );
		m.GlobalPosition = from;
		m.look = EelModels.Mine( m );
		All.Add( m );
		return m;
	}

	public override void _ExitTree() => All.Remove( this );

	public static int DetonateAll( PlayerController owner )
	{
		var mine = All.Where( m => m.owner == owner && IsInstanceValid( m ) && !m.gone ).ToList();
		foreach ( var m in mine ) m.Detonate();
		if ( mine.Count == 0 ) Sfx.Play2D( "dry_fire", 0.5f, 1.3f );
		return mine.Count;
	}

	public override void _PhysicsProcess( double delta )
	{
		var dt = (float)delta;
		if ( gone ) return;
		if ( !IsInstanceValid( owner ) ) { QueueFree(); return; }
		if ( !landed )
		{
			flight += dt;
			velocity += Vector3.Down * 9f * dt;
			var at = GlobalPosition;
			var step = velocity * dt;
			var tr = Trace.Sphere( owner, 0.15f, at, at + step, Layers.World | Layers.Creature, new Godot.Collections.Array<Rid> { owner.GetRid() } );
			if ( tr.Hit || flight > 3f ) Land( tr.Hit ? tr.HitPosition : at );
			else { GlobalPosition = at + step; look.Rotation += new Vector3( 6f * dt, 4f * dt, 0f ); }
			return;
		}
		age += dt;
		look.Rotation = new Vector3( 0f, age * 2f, 0f );
		ring.Scale = Vector3.One * Radius * (1f + 0.04f * MathF.Sin( age * 9f ));
		var magnetic = Skill( SkillId.Magnetic );
		if ( magnetic > 0 )
			foreach ( var c in Near() )
				if ( c.Pullable ) c.Pull( (GlobalPosition - c.GlobalPosition).Flat().SafeNormal() * EelFx.MagneticPer * magnetic * dt );
		pulse -= dt;
		if ( pulse <= 0f )
		{
			pulse = EelFx.PulseTime * (1f - EelFx.QuickPulsePer * Skill( SkillId.QuickPulse ));
			Pulse();
		}
		if ( age >= EelFx.MineLife ) Detonate();
	}

	List<Creature> Near() => Creature.Everyone.Where( c => IsInstanceValid( c ) && c.IsEnemy && !c.IsDead && c.GlobalPosition.DistanceTo( GlobalPosition ) < Radius ).ToList();

	void Land( Vector3 at )
	{
		var floor = Trace.Ray( owner, at + Vector3.Up * 0.3f, at + Vector3.Down * 30f, Layers.World, new Godot.Collections.Array<Rid> { owner.GetRid() } );
		GlobalPosition = floor.Hit ? floor.HitPosition : at;
		landed = true;
		pulse = 0.3f;
		look.Rotation = Vector3.Zero;
		Sfx.Play( "eel_mine_land", GlobalPosition, 0.7f, Rng.Float( 0.95f, 1.05f ) );
		ring = new Node3D { Name = "Field", Position = Vector3.Up * 0.05f };
		AddChild( ring );
		var glow = Sculpt.Glow( EelFx.Arc with { A = 0.35f }, 1.5f );
		glow.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		for ( var i = 0; i < 24; i++ )
		{
			var a = i * MathF.Tau / 24f;
			Sculpt.Blob( ring, new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ), new Vector3( 0.1f, 0.02f, 0.1f ), glow, null, "Rim" );
		}
		ring.Scale = Vector3.One * Radius;
	}

	void Pulse()
	{
		var near = Near().OrderBy( c => c.GlobalPosition.DistanceTo( GlobalPosition ) ).Take( EelFx.PulseTargets ).ToList();
		if ( near.Count == 0 ) return;
		EelFx.Pulses++;
		var top = GlobalPosition + Vector3.Up * 0.5f;
		var scale = weapon is not null && IsInstanceValid( weapon ) ? weapon.UpgradeScale : 1f;
		foreach ( var c in near )
		{
			var at = SkillFx.NearestPart( c, top );
			SkillFx.Zap( top, at );
			SkillFx.HitPart( c, EelFx.PulseDamage * scale, top, owner );
			if ( !c.IsDead ) EelCharge.Add( c, EelFx.PulseCharge, owner );
		}
		Sfx.Play( "eel_pulse", top, 0.5f, Rng.Float( 0.9f, 1.1f ) );
	}

	public void Detonate()
	{
		if ( gone ) return;
		gone = true;
		All.Remove( this );
		EelFx.Detonations++;
		var centre = GlobalPosition + Vector3.Up * 0.3f;
		var scale = (weapon is not null && IsInstanceValid( weapon ) ? weapon.UpgradeScale : 1f) * (1f + EelFx.CapacitancePer * Skill( SkillId.Capacitance ));
		var hits = 0;
		foreach ( var c in Near() )
		{
			var soaked = EelCharge.Take( c );
			var d = c.GlobalPosition.DistanceTo( centre );
			SkillFx.HitPart( c, (EelFx.MineDamage * (1f - 0.35f * d / Radius) + soaked * EelFx.MineChargePer) * scale, centre, owner );
			SkillFx.Zap( centre, SkillFx.NearestPart( c, centre ) );
			SkillFx.Shove( c, (c.GlobalPosition - centre).Flat().SafeNormal() * 1.2f );
			if ( !c.IsDead ) c.Stun( 0.4f );
			if ( c.IsDead ) weapon?.MarkKill(); else weapon?.MarkHit();
			hits++;
		}
		var siphon = Skill( SkillId.Siphon );
		if ( siphon > 0 && hits > 0 ) owner.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.Health?.Heal( EelFx.SiphonPer * siphon * hits );
		var thunder = Skill( SkillId.Thunderhead );
		if ( thunder > 0 )
		{
			var struck = Creature.Everyone.Where( c => IsInstanceValid( c ) && c.IsEnemy && !c.IsDead && c.GlobalPosition.DistanceTo( centre ) < EelFx.ThunderReach )
				.OrderBy( _ => Rng.Float() ).Take( EelFx.ThunderBolts( thunder ) ).ToList();
			foreach ( var c in struck )
			{
				EelFx.Thunders++;
				var at = SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up );
				SkillFx.Zap( at + Vector3.Up * 9f, at );
				SkillFx.HitPart( c, EelFx.ThunderDamage( thunder ) * scale, at + Vector3.Up, owner );
			}
			if ( struck.Count > 0 ) Sfx.Play( "eel_thunder", centre, 0.9f, Rng.Float( 0.9f, 1.05f ) );
		}
		Shockwave.Spawn( GetTree().CurrentScene, centre, Radius, EelFx.Arc );
		Sfx.Play( "eel_mine_blast", centre, 0.85f, Rng.Float( 0.95f, 1.05f ) );
		owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.3f );
		for ( var i = 0; i < 6; i++ ) LightningArc.Spark( GetTree().CurrentScene, centre + Rng.InSphere( 1f ) );
		QueueFree();
	}
}

/// <summary> The Eel-Bot's models: the mine and its two guns (on the Blaster's rig). </summary>
public static class EelModels
{
	public static readonly Vector3 LanceMuzzle = new( 27f, 0f, 3.4f ), MineMuzzle = new( 20f, 0f, 5f );

	/// <summary> A puck mine: dark casing, copper coil, a glowing cell on top. </summary>
	public static Node3D Mine( Node3D parent )
	{
		var n = new Node3D { Name = "Mine Look" };
		parent.AddChild( n );
		var shell = GunKit.Paint( EelFx.Hide, 0.4f, 0.4f );
		var copper = GunKit.Paint( EelFx.Copper, 0.3f, 0.8f );
		var cell = Sculpt.Glow( EelFx.Arc, 3f );
		Sculpt.Blob( n, new Vector3( 0f, 0.08f, 0f ), new Vector3( 0.42f, 0.16f, 0.42f ), shell, null, "Casing" );
		Sculpt.Blob( n, new Vector3( 0f, 0.1f, 0f ), new Vector3( 0.46f, 0.06f, 0.46f ), copper, null, "Coil" );
		Sculpt.Blob( n, new Vector3( 0f, 0.2f, 0f ), new Vector3( 0.14f, 0.14f, 0.14f ), cell, null, "Cell" );
		for ( var i = 0; i < 3; i++ )
		{
			var a = i * MathF.Tau / 3f;
			Sculpt.Limb( n, new Vector3( 0f, 0.15f, 0f ), new Vector3( MathF.Cos( a ) * 0.18f, 0.32f, MathF.Sin( a ) * 0.18f ), 0.012f, 0.008f, copper, "Prong" );
		}
		return n;
	}

	/// <summary>
	/// The Arc Lance (weapon redesign, user's ask "go bolder"): an eel's body of a gun with a finned crest down its back
	/// and a yellow belly, a glowing glass rod out the front threaded through tesla rings that grow toward the tip, and a
	/// big copper fork crackling with an arc.
	/// </summary>
	public static void Lance( Node3D gun )
	{
		var hide = GunKit.Paint( EelFx.Hide, 0.4f, 0.3f );
		var belly = GunKit.Paint( EelFx.Belly, 0.5f );
		var copper = GunKit.Paint( EelFx.Copper, 0.3f, 0.8f );
		var glow = GunKit.Paint( EelFx.Arc, 0.2f, 0f, 3f );
		var dark = GunKit.Paint( new Color( 0.07f, 0.08f, 0.1f ), 0.55f );
		GunKit.Grip( gun, hide );
		// The eel body, its yellow belly, and the crest of fins down its back.
		GunKit.Hull( gun, new[] { (-2.6f, 1.1f, 1.2f, 3.2f), (0.5f, 2.0f, 2.3f, 3.4f), (5f, 2.3f, 2.6f, 3.5f), (9.5f, 1.8f, 2.0f, 3.4f), (11.2f, 1.2f, 1.3f, 3.4f) }, hide, 2.2f, 32, "Body" );
		GunKit.Hull( gun, new[] { (-1.5f, 1.2f, 0.9f, 2.0f), (5f, 2.0f, 1.3f, 1.7f), (10f, 1.3f, 0.8f, 2.4f) }, belly, 2.2f, 32, "Belly" );
		for ( var i = 0; i < 6; i++ )
		{
			var x = -0.6f + i * 1.9f;
			var h = 2.6f - MathF.Abs( i - 2f ) * 0.4f;
			GunKit.Block( gun, new Vector3( x, 0f, 5.6f + h * 0.4f ), new Vector3( 1.5f, 0.3f, h ), i % 2 == 0 ? hide : belly, -28f, 0.12f );
		}
		// The glowing rod, its socket, and the tesla rings growing toward the tip.
		GunKit.Barrel( gun, new Vector3( 11.6f, 0f, 3.4f ), 1.3f, 1.4f, copper, 1.0f, 20 );
		GunKit.Barrel( gun, new Vector3( 16.5f, 0f, 3.4f ), 0.7f, 10f, glow, 0.7f, 14 );
		for ( var i = 0; i < 4; i++ )
		{
			var r = 1.5f + i * 0.35f;
			GunKit.Part( gun, new TorusMesh { InnerRadius = r - 0.45f, OuterRadius = r, Rings = 28, RingSegments = 10 }, copper, new Vector3( 12.8f + i * 2.4f, 0f, 3.4f ), new Basis( Vector3.Back, -MathF.PI * 0.5f ), "Coil" );
			GunKit.Band( gun, new Vector3( 12.8f + i * 2.4f, 0f, 3.4f ), 0.95f, 0.5f, dark );
		}
		// The fork: two heavy copper prongs bowed apart, a bead of light and a zigzag arc between them.
		foreach ( var y in new[] { -1f, 1f } )
		{
			GunKit.Pipe( gun, new[] { new Vector3( 21f, y * 0.6f, 3.4f ), new Vector3( 23.5f, y * 1.9f, 3.4f ), new Vector3( 27f, y * 1.6f, 3.4f ) }, 0.55f, copper );
			GunKit.Spike( gun, new Vector3( 27f, y * 1.6f, 3.4f ), new Vector3( 28.6f, y * 1.2f, 3.4f ), 0.55f, copper, 10 );
		}
		GunKit.Barrel( gun, new Vector3( 21.2f, 0f, 3.4f ), 1.15f, 1.0f, copper, 0.95f, 18 );
		GunKit.Ball( gun, new Vector3( 24.8f, 0f, 3.4f ), 0.7f, glow );
		var zig = new[] { new Vector3( 26.4f, -1.5f, 3.4f ), new Vector3( 25.8f, -0.6f, 3.9f ), new Vector3( 26.6f, 0.2f, 2.9f ), new Vector3( 25.9f, 0.9f, 3.8f ), new Vector3( 26.4f, 1.5f, 3.4f ) };
		for ( var i = 0; i + 1 < zig.Length; i++ ) GunKit.Strut( gun, zig[i], zig[i + 1], 0.13f, glow, 6 );
		GunKit.Lamp( gun, new Vector3( -2.3f, 0f, 3.7f ), new Vector3( -1f, 0f, 0.4f ), 0.4f, EelFx.Arc );
	}

	/// <summary>
	/// The Capacitor Mine launcher (weapon redesign): a battery cannon. A chunky square-shouldered cell with a yellow
	/// band, a red plus and a black minus terminal standing up on top, copper coils round its back, and a copper funnel
	/// with four claws holding the next mine ("Loaded").
	/// </summary>
	public static void MineLauncher( Node3D gun )
	{
		var hide = GunKit.Paint( EelFx.Hide, 0.4f, 0.3f );
		var belly = GunKit.Paint( EelFx.Belly, 0.5f );
		var copper = GunKit.Paint( EelFx.Copper, 0.3f, 0.8f );
		var glow = GunKit.Paint( EelFx.Arc, 0.2f, 0f, 3f );
		var red = GunKit.Paint( new Color( 0.9f, 0.16f, 0.14f ), 0.45f );
		var black = GunKit.Paint( new Color( 0.06f, 0.065f, 0.07f ), 0.5f );
		GunKit.Grip( gun, hide );
		// The cell: square shoulders, a yellow band round its middle, copper coils at the back, a glowing window.
		GunKit.Hull( gun, new[] { (-2.6f, 1.6f, 1.6f, 3.3f), (-1f, 2.7f, 2.7f, 3.3f), (11f, 2.7f, 2.7f, 3.3f), (12.4f, 2.1f, 2.1f, 3.3f) }, hide, 4.5f, 36, "Cell" );
		GunKit.Hull( gun, new[] { (4f, 2.82f, 2.82f, 3.3f), (7.4f, 2.82f, 2.82f, 3.3f) }, belly, 4.5f, 36, "Band" );
		foreach ( var x in new[] { 0f, 1.1f, 2.2f } ) GunKit.Hull( gun, new[] { (x - 0.3f, 2.85f, 2.85f, 3.3f), (x + 0.3f, 2.85f, 2.85f, 3.3f) }, copper, 4.5f, 36, "Coil" );
		foreach ( var y in new[] { -1f, 1f } )
		{
			GunKit.Block( gun, new Vector3( 9.4f, y * 2.72f, 3.3f ), new Vector3( 2.2f, 0.12f, 3.2f ), black, 0f, 0.05f );
			GunKit.Block( gun, new Vector3( 9.4f, y * 2.76f, 3.3f ), new Vector3( 1.6f, 0.1f, 2.6f ), glow, 0f, 0.04f );
		}
		// The terminals: a red plus and a black minus on copper posts.
		foreach ( var (x, cap, plus) in new[] { (1.8f, red, true), (8.4f, black, false) } )
		{
			GunKit.Strut( gun, new Vector3( x, 0f, 5.6f ), new Vector3( x, 0f, 6.8f ), 0.75f, copper, 18 );
			GunKit.Strut( gun, new Vector3( x, 0f, 6.8f ), new Vector3( x, 0f, 7.8f ), 1.15f, cap, 20 );
			GunKit.Block( gun, new Vector3( x, 0f, 7.95f ), new Vector3( 1.2f, 0.32f, 0.2f ), belly, 0f, 0.08f );
			if ( plus ) GunKit.Block( gun, new Vector3( x, 0f, 7.95f ), new Vector3( 0.32f, 1.2f, 0.2f ), belly, 0f, 0.08f );
		}
		GunKit.Pipe( gun, new[] { new Vector3( 1.8f, 0.9f, 6.4f ), new Vector3( 5.1f, 1.6f, 7.2f ), new Vector3( 8.4f, 0.9f, 6.4f ) }, 0.22f, glow );
		// The funnel and its four claws round the loaded mine.
		GunKit.Barrel( gun, new Vector3( 14.2f, 0f, 3.4f ), 2.0f, 3.8f, copper, 2.6f, 24 );
		for ( var k = 0; k < 4; k++ )
		{
			var a = k * MathF.Tau / 4f + MathF.PI / 4f;
			var dir = new Vector3( 0f, MathF.Cos( a ), MathF.Sin( a ) );
			var root = new Vector3( 15.8f, 0f, 3.4f ) + dir * 2.3f;
			GunKit.Pipe( gun, new[] { root, root + new Vector3( 1.6f, 0f, 0f ) + dir * 0.6f, root + new Vector3( 3.2f, 0f, 0f ) - dir * 0.3f }, 0.36f, copper );
			GunKit.Spike( gun, root + new Vector3( 3.2f, 0f, 0f ) - dir * 0.3f, root + new Vector3( 4.0f, 0f, 0f ) - dir * 1.0f, 0.36f, copper, 8 );
		}
		var loaded = new Node3D { Name = "Loaded" };
		gun.AddChild( loaded );
		GunKit.Barrel( loaded, new Vector3( 16.8f, 0f, 3.4f ), 1.9f, 1.6f, hide, -1f, 20 );
		GunKit.Band( loaded, new Vector3( 16.8f, 0f, 3.4f ), 1.98f, 0.5f, belly );
		GunKit.Ball( loaded, new Vector3( 18f, 0f, 3.4f ), 0.95f, glow );
		GunKit.Dial( gun, new Vector3( -2.65f, 0f, 3.8f ), new Vector3( -1f, 0f, 0f ), 1.0f, copper, 20f );
	}
}
