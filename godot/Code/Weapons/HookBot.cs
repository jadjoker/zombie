using Godot;
using System;
using System.Collections.Generic;

/// <summary> The Hook-Bot's numbers (what one skill point does, and the base kit). </summary>
public static class HookFx
{
	// The harpoon shotgun (slot 1, user's design): a sawn-off double barrel. Right click fires one harpoon on a line (one
	// out at a time); it reels a light enemy in to you, stunned; a heavy one takes the hit and the harpoon comes back. 2 in
	// the barrels, 36 spare, a break-open reload.
	public const float HarpoonRange = 22f, HarpoonSpeed = 55f, ReturnSpeed = 45f, LodgeTime = 0.45f, HeadRadius = 0.09f, CatchRadius = 0.35f /* enemies: crabs low on the sand were hard to latch, playtest 12/1 */;
	public const float ReelSpeed = 19.4f /* 20% faster again, playtest 12/1 */, ReelStop = 2.3f, ReelStun = 1.1f;
	// A harpoon in a boss pulls you to it (user's ask), at BossPullSpeed (inches a second, 1.6x the grapple), stopping BossPullStop m short.
	public const float BossPullSpeed = 1520f, BossPullStop = 3f;
	/// <summary> Whiplash can throw it: anything but the bosses and the really big ones (user's ask 12/3: the angler and smaller go, not the Cave Warden or the Charioteer). </summary>
	public static bool WhipThrowable( Creature c ) => !IsBoss( c ) && c is not (CaveWarden or Charioteer or OlympianTurtle or GardenEel) && !(c is MimicOctopus && !c.Pullable);
	public static bool IsBoss( Creature c ) => c is MC61 or Kraken or LighthouseHermit or DeepDiver or KingRaymond or DaveyJones or LanternMother or Leviathan or MermaidQueen or Poseidon;
	public const float Follow = 16f, CarryCap = 28f;          // how hard the reeled enemy chases the line's end (1/s), its top speed (m/s)
	public const float ImpactSpeed = 6f, ImpactRef = 14f;     // m/s it was really moving: below this nothing is hurt; at ImpactRef a blow does the gun's damage
	public const float ImpactMax = 2f, ImpactEvery = 0.3f;    // the most a blow can be worth (x damage); slams this far apart
	public const float Gravity = 7f, Drag = 0.35f, FlightMax = 4f;
	public const float BowlRadius = 1.1f, BowlShare = 0.6f, BowlSelf = 0.5f, LandStun = 0.6f;
	// The hook hand (left click; a cutlass until 12/11, user's ask: a classic pirate's hook): a slash; keep clicking for
	// slash, backhand rake, hook and yank. The yank drags a light enemy it catches in to the robot's feet, dazed (`HookYank`).
	// User's asks: +10 damage and +0.3 m reach on every swing, and the swings 5% faster (`SwordSpeed` runs the swing clock).
	public const float SwipeDamage = 67f, JabDamage = 122f;   // +2 base, user's ask 12/3
	public const float SwipeReach = 150f * U.In + 0.3f, JabReach = 200f * U.In + 0.3f, SwipeRadius = 18f * U.In, JabRadius = 12f * U.In;
	public const float SwipeArc = 50f, JabArc = 8f;
	public const float SwipeTime = 0.34f, JabTime = 0.44f, SwipeHit = 0.13f, JabHit = 0.17f, ComboWindow = 0.5f, SwordSpeed = 1.05f;
	public const float YankSpeed = 24f, YankStop = 2f, YankStun = 1f, YankTime = 0.7f;
	// Catch of the Day.
	// Heavy Hands 8/16/24/32/40%, Strong Arm 15/25/35/45/55% (user's ask 12/3).
	public const float HeavyHandsPer = 0.08f, LongArmPer = 2f, CrusherPer = 6f, BowlingPer = 0.2f, QuickBreakPer = 0.1f;
	public static float StrongArm( int n ) => n <= 0 ? 0f : 0.05f + 0.1f * n;
	/// <summary> A harpoon in a boss pulls the player to it this much slower (user's ask 12/3: 30% slower). </summary>
	public const float BossPullScale = 0.7f;
	// Barbed Hooks also tenderises: a reeled enemy takes TenderPer a point more hook damage while on the line and TenderTime after (user's ask).
	public const float TenderPer = 0.05f, TenderTime = 4f;
	static readonly Dictionary<Creature, double> tender = new();
	public static void Tenderise( Creature c, float seconds = TenderTime ) { if ( c is not null ) tender[c] = Math.Max( tender.GetValueOrDefault( c ), Clock.Now + seconds ); }
	public static bool Tender( Creature c )
	{
		if ( c is null || !tender.TryGetValue( c, out var until ) ) return false;
		if ( Clock.Now < until && GodotObject.IsInstanceValid( c ) ) return true;
		tender.Remove( c );
		return false;
	}
	public static float SwordScale( PlayerController player, Creature c ) => Tender( c ) ? 1f + TenderPer * Skills.Rank( player, SkillId.Crusher ) : 1f;
	// Whiplash (the capstone, issue #51; replaced Depth Charge): with four in, all four seek up to four enemies in a WhipCone
	// (degrees off the aim) out to the harpoon's range, whip them together into a blue shockwave and fling them back out.
	public const float WhipCone = 32f, WhipFlyTime = 0.22f, WhipTautTime = 0.12f, WhipLiftTime = 0.22f, WhipTime = 0.6f;
	public const float WhipRadius = 4f, WhipFling = 13f, WhipBlastSize = 2.2f;
	public const int WhipGibs = 9;
	public const float WhipBowlPer = 0.1f;   // Bowling: each point flings the whipped ones 10% further back out
	// The swing out (user's ask): before they whip in, each hooked one swings at another enemy within WhipSwingReach of it
	// (or a little out from the middle if none) and swats it for WhipSwatDamage.
	public const float WhipSwingTime = 0.5f, WhipSwingReach = 4f, WhipSwatDamage = 30f, WhipSwingOut = 2.5f;   // +1 m out, user's ask 12/3; swing 0.3 to 0.5 s, slower and more real
	/// <summary> Why the last Whiplash passed over enemies (for tests). </summary>
	public static string WhipSkipped = "";
	public static float WhipDamage( int n ) => 90f + 55f * n;
	// The Lantern Lure: enemies go for it while it glows (it is the player's decoy), it zaps what is near, then bursts.
	public const float LureLife = 4f, ZapRadius = 1.6f /* 1 m less, user's ask */, ZapDamage = 20f, ZapEvery = 0.5f, BurstRadius = 4f;
	public const float BrighterPer = 0.12f, LongGlowPer = 0.3f, ShockPer = 4f, ChumPer = 0.2f, BaitHealPer = 4f, BloomRadius = 4.5f;
	public static float BloomDamage( int n ) => 120f + 60f * n;
	// The grapple (mouse 4).
	public const float GrappleRange = 24f, GrappleCost = 35f, GrappleSpeed = 950f /* inches a second */, ZipKick = 40f;
	public const float LongCastPer = 3f, MomentumPer = 0.4f, MomentumTime = 2f, StompPer = 25f, RechargePer = 0.1f;
	public const float SeaDogPer = 5f, SeaDogTime = 3f, LeviathanRadius = 4f;
	public static float LeviathanDamage( int n ) => 100f + 60f * n;

	/// <summary> Tests: how often each thing happened. </summary>
	public static int Harpoons, HarpoonHits, Reels, Reeled, Lodged, Returns, Reloads, Swings, Jabs, SwordHits, Yanks, Yanked, GrabSlams, Bowled, Landings, Whips, WhipTargets, WhipHooks, WhipSlams, WhipGore, WhipBarbs, WhipSwats;
	public static int Lures, Zaps, Bursts, Blooms, Zips, Kicks, Slams, SeaDogHeals, BossPulls;
}

/// <summary> Shared Hook-Bot bits of the weapon: the lure's throw and the numbers its skills change. </summary>
public partial class PlayerWeapon
{
	public bool Lure;
	LanternLure lure;
	public LanternLure ActiveLure => lure is not null && IsInstanceValid( lure ) ? lure : null;
	/// <summary>
	/// What the damage upgrades multiply a skill effect by (zaps, jaws, shatters, turrets): half what they do for the
	/// shot itself, so the big area effects don't wipe whole late waves once the gun is fully upgraded.
	/// </summary>
	public float UpgradeScale => 1f + 0.5f * LevelBonus;
	/// <summary> The shot's own upgrade multiplier. </summary>
	public float ShotScale => 1f + LevelBonus;
	/// <summary> A blow from a reeled enemy (a slam, a bowl) at `speed` m/s: the harpoon's damage at ImpactRef, more with Heavy Hands. </summary>
	public float ImpactDamage( float speed ) => CurrentDamage * MathX.Clamp( speed / HookFx.ImpactRef, 0f, HookFx.ImpactMax ) * (1f + HookFx.HeavyHandsPer * Skill( SkillId.HeavyHands ));

	public static PlayerWeapon LanternLure( int slot = 2 ) => new()
	{
		Name = "LanternLure", DisplayName = "Lantern Lure", Slot = slot, ModelName = "lure", Lure = true,
		Damage = 56f /* the burst (60 before, user's ask) */, FireRate = 1f / 1.5f, Range = 30f, SpreadDegrees = 0f, Recoil = 1f,
		MagazineSize = 2, StartingReserve = 6 /* 16, then 8 before, user's asks */, ReloadTime = 1.5f, Automatic = false,
		MuzzleFlashScale = 0f, ShakePerShot = 0.15f, FovKickPerShot = 1f, ShootSound = "lure_throw",
	};

	/// <summary> Where the line leaves the gun: its muzzle in view, the robot's gun in third person, else by the eyes. </summary>
	public Vector3 LinePoint()
	{
		if ( Active && ViewModel is not null && ViewModel.Visible ) return ViewModel.Muzzle().Origin;
		if ( controller.SeenFromOutside && controller.GetNodeOrNull<PlayerRig>( "PlayerRig" )?.WorldMuzzle() is { } held ) return held.Origin;
		var basis = controller.Camera?.GlobalBasis ?? controller.EyeTransform.Basis;
		return (controller.Camera?.GlobalPosition ?? controller.EyeTransform.Origin) - basis.Z * 0.5f - basis.Y * 0.2f + basis.X * 0.15f;
	}

	void ThrowLure( Vector3 start, Vector3 forward )
	{
		ActiveLure?.Burst();
		var from = controller.SeenFromOutside ? controller.EyeTransform.Origin + forward * 0.6f : start + forward * 0.5f - controller.Camera.GlobalBasis.Y * 0.15f;
		lure = global::LanternLure.Throw( this, controller, from, forward );
	}

	/// <summary> Testing aid: the lure out now bursts (as right click does). </summary>
	public void TestBurstLure() => ActiveLure?.Burst();
}

/// <summary>
/// An enemy on the harpoon's line: while reeled it chases the line's end in toward the player (its brain off,
/// `Creature.Grabbed`), slamming into the world and bowling other enemies over when it moves fast; at the end of the
/// reel it is let go in front of the player and drops, dazed (`StunOnLand`). Crusher hurts it while it is on the line.
/// </summary>
public partial class GrabbedBody : Node3D
{
	public Creature Victim { get; private set; }
	PlayerWeapon weapon;
	PlayerController owner;
	Vector3 centreOffset, spin;
	Basis restBasis;
	public Vector3 Velocity { get; private set; }
	/// <summary> How fast it really moved last frame (held): pressing it into the floor is not a slam, only arriving fast is. </summary>
	Vector3 moved;
	public Vector3 Moved => moved;
	public float Distance;
	public bool IsHeld { get; private set; } = true;
	/// <summary> How long it is dazed when it comes down. </summary>
	public float StunOnLand = HookFx.LandStun;
	float flying, sinceSlam = 9f, crushTick;
	readonly Dictionary<Creature, double> bowled = new();

	public Vector3 Centre => Victim.GlobalPosition + centreOffset;
	int Skill( SkillId id ) => Skills.Rank( owner, id );

	public static GrabbedBody Grab( PlayerWeapon weapon, PlayerController owner, Creature victim, float distance )
	{
		var g = new GrabbedBody { Name = "Grabbed", weapon = weapon, owner = owner, Victim = victim, Distance = distance };
		victim.Grabbed = true;
		g.restBasis = victim.GlobalBasis;
		// The middle of its parts (where the line takes it), as the bubble trap does.
		var sum = Vector3.Zero;
		var n = 0;
		foreach ( var p in CreaturePart.All ) if ( IsInstanceValid( p ) && p.Creature == victim ) { sum += p.GlobalPosition; n++; }
		g.centreOffset = n > 0 ? sum / n - victim.GlobalPosition : Vector3.Up * 0.4f;
		owner.GetTree().CurrentScene.AddChild( g );
		return g;
	}

	public override void _ExitTree()
	{
		if ( Victim is not null && IsInstanceValid( Victim ) && Victim.Grabbed ) { Victim.Grabbed = false; Victim.Pull( Vector3.Zero ); }
	}

	/// <summary> On the line: chases `point` (eased, capped), slams into the world, bowls through other enemies. </summary>
	public void HoldAt( Vector3 point, float dt )
	{
		if ( !Alive() ) return;
		using var counts = NetCreatures.OwnerRuns( owner );
		var from = Centre;
		// Eased toward the point the same at any frame rate (a slow frame never overshoots it), capped.
		var step = ((point - from) * (1f - MathF.Exp( -HookFx.Follow * dt ))).LimitLength( HookFx.CarryCap * dt );
		Velocity = step / MathF.Max( dt, 1e-4f );
		Move( from, step, true );
		if ( !Alive() ) return;
		moved = (Centre - from) / MathF.Max( dt, 1e-4f );
		HookFx.Tenderise( Victim );
		// Crusher: the barbs dig in while it is reeled.
		var crush = Skill( SkillId.Crusher );
		if ( crush > 0 && (crushTick -= dt) <= 0f )
		{
			crushTick = 0.25f;
			PlayerPerks.Hurt( Victim, HookFx.CrusherPer * crush * 0.25f * weapon.UpgradeScale, Centre, Centre, owner );
		}
		// A little wriggle so it reads as alive and caught.
		Victim.GlobalBasis = new Basis( Vector3.Up, MathF.Sin( (float)Clock.Now * 9f ) * 0.15f ) * restBasis;
	}

	/// <summary> Let go: it flies on with `velocity` and comes down. </summary>
	public void Release( Vector3 velocity )
	{
		IsHeld = false;
		HookFx.Tenderise( Victim );
		Velocity = velocity;
		spin = Rng.OnSphere() * MathX.Clamp( velocity.Length() * 0.6f, 2f, 12f );
		flying = 0f;
		bowled.Clear();
		if ( velocity.Length() < 1.5f ) Velocity = Vector3.Down;
	}

	bool Alive()
	{
		if ( Victim is not null && IsInstanceValid( Victim ) && !Victim.IsDead ) return true;
		IsHeld = false;
		QueueFree();
		return false;
	}

	public override void _Process( double delta )
	{
		if ( !Alive() || IsHeld ) return;
		using var counts = NetCreatures.OwnerRuns( owner );
		using var remoteSounds = Sfx.Remote( owner );
		var dt = (float)delta;
		flying += dt;
		Velocity += Vector3.Down * HookFx.Gravity * dt;
		Velocity *= MathF.Exp( -HookFx.Drag * dt );
		Victim.GlobalBasis = (new Basis( spin.SafeNormal() == Vector3.Zero ? Vector3.Up : spin.SafeNormal(), spin.Length() * flying * 0.3f ) * restBasis).Orthonormalized();
		Move( Centre, Velocity * dt, false );
		if ( IsInstanceValid( this ) && !IsQueuedForDeletion() && flying > HookFx.FlightMax ) Land( 0f );
	}

	/// <summary> Moves the enemy along `step`, stopping at the world: a fast hit is a slam. </summary>
	void Move( Vector3 from, Vector3 step, bool holding )
	{
		// Held, a blow is only as hard as it was really moving (shoving it into the floor does nothing); flying, its speed.
		var speed = holding ? MathF.Min( moved.Length(), Velocity.Length() ) : Velocity.Length();
		Bowl( from, speed );
		if ( !Alive() ) return;
		var tr = Trace.Ray( Victim, from, from + step + step.SafeNormal() * 0.35f, Layers.World, new Godot.Collections.Array<Rid> { owner.GetRid() } );
		if ( !tr.Hit ) { Victim.GlobalPosition += step; return; }
		// Up against the world: rest just off it.
		Victim.GlobalPosition = tr.HitPosition + tr.Normal * 0.35f - centreOffset;
		if ( holding )
		{
			if ( speed >= HookFx.ImpactSpeed && sinceSlam >= HookFx.ImpactEvery ) Slam( tr.HitPosition, tr.Normal, speed );
			// It slides along what it met (over a bump in the sand, round a rock) instead of sticking there.
			var slide = step - tr.Normal * step.Dot( tr.Normal );
			if ( Alive() && slide.LengthSquared() > 1e-6f && !Trace.Ray( Victim, Centre, Centre + slide, Layers.World, new Godot.Collections.Array<Rid> { owner.GetRid() } ).Hit ) Victim.GlobalPosition += slide;
			Velocity = Vector3.Zero;
			return;
		}
		if ( speed >= HookFx.ImpactSpeed ) Slam( tr.HitPosition, tr.Normal, speed );
		if ( !Alive() ) return;
		if ( tr.Normal.Y > 0.55f || speed < 3f || tr.Normal.SafeNormal() == Vector3.Zero ) { Land( speed ); return; }   // (no normal: started inside rock)
		Velocity = Velocity.Bounce( tr.Normal.SafeNormal() ) * 0.35f;
	}

	void Slam( Vector3 at, Vector3 normal, float speed )
	{
		sinceSlam = 0f;
		HookFx.GrabSlams++;
		SkillFx.HitPart( Victim, weapon.ImpactDamage( speed ), at, owner );
		Fx.ImpactWorld( at, normal );
		Sfx.Play( "dive_impact", at, MathX.Clamp( speed / 20f, 0.3f, 1f ), Rng.Float( 0.9f, 1.15f ) );
		Jetpack.SlamBubbles( at, normal, MathX.Clamp( speed / 25f, 0.2f, 0.8f ) );
		owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( MathX.Clamp( speed / 40f, 0.1f, 0.45f ) );
		Controls.Rumble( MathX.Clamp( speed / 40f, 0.15f, 0.5f ) );
		weapon.MarkHit();
		if ( Victim.IsDead ) weapon.MarkKill();
	}

	/// <summary> Other enemies in its way are bowled over (once each a flight; every half second while held). </summary>
	void Bowl( Vector3 at, float speed )
	{
		if ( speed < HookFx.ImpactSpeed * 0.7f ) return;
		var now = Clock.Now;
		foreach ( var c in Creature.Everyone )
		{
			if ( c == Victim || !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || c.Grabbed ) continue;
			if ( SkillFx.NearestPart( c, at ).DistanceTo( at ) > HookFx.BowlRadius ) continue;
			if ( bowled.TryGetValue( c, out var last ) && (!IsHeld || now - last < 0.5) ) continue;
			bowled[c] = now;
			HookFx.Bowled++;
			var hurt = weapon.ImpactDamage( speed ) * (HookFx.BowlShare + HookFx.BowlingPer * Skill( SkillId.Bowling ));
			SkillFx.HitPart( c, hurt, at, owner );
			SkillFx.Shove( c, Velocity.SafeNormal() * 1.6f + Vector3.Up * 0.3f );
			if ( !c.IsDead ) c.Stun( HookFx.LandStun );
			PlayerPerks.Hurt( Victim, weapon.ImpactDamage( speed ) * HookFx.BowlSelf, at, at, owner );
			Sfx.Play( "stab_squish_1", at, 0.7f, Rng.Float( 0.8f, 1f ) );
			if ( !Alive() ) return;
		}
	}

	void Land( float speed )
	{
		HookFx.Landings++;
		if ( Alive() ) { SeaStir.SiltRing( Centre with { Y = SeaStir.GroundBelow( Centre ) }, 0.4f + MathF.Min( 0.8f, speed * 0.06f ) ); SeaStir.Push( Centre, 4f, 0.5f ); }
		if ( Alive() )
		{
			// Set down on the floor below, upright again, a moment dazed.
			var centre = Centre;
			var floor = Trace.Ray( Victim, centre, centre + Vector3.Down * 30f, Layers.World, new Godot.Collections.Array<Rid> { owner.GetRid() } );
			Victim.GlobalPosition = floor.Hit ? floor.HitPosition : Victim.GlobalPosition with { Y = SeaTerrain.HeightAt( Victim.GlobalPosition.X, Victim.GlobalPosition.Z ) };
			var flat = (restBasis * Vector3.Forward).Flat().SafeNormal();
			Victim.GlobalBasis = flat == Vector3.Zero ? restBasis : Shapes.LookAt( flat );
			Victim.Grabbed = false;
			Victim.Pull( Vector3.Zero );
			Victim.Stun( StunOnLand );
		}
		QueueFree();
	}

	public override void _PhysicsProcess( double delta ) => sinceSlam += (float)delta;
}

/// <summary>
/// The Lantern Lure: an angler's lantern on a weighted stalk. Thrown in an arc, it settles on the floor; while it
/// glows it is the player's decoy (enemies go for it and their hits on it don't land), it zaps enemies within
/// `ZapRadius`, and when its glow runs out (or on right click, or another is thrown) it bursts. Abyssal Bloom makes the
/// burst a giant angler jaw (`AbyssJaw`).
/// </summary>
public partial class LanternLure : DecoyBase
{
	PlayerController owner;
	PlayerWeapon weapon;
	Vector3 velocity;
	bool planted, burst;
	float age, flight, life, zapTick, burstDamage;
	OmniLight3D light;
	MeshInstance3D bulb;
	Node3D stalk;

	public override bool Gone => !planted || burst;
	public bool Planted => planted;
	int Skill( SkillId id ) => Skills.Rank( owner, id );
	float Brighter => 1f + HookFx.BrighterPer * Skill( SkillId.BrighterBulb );

	static readonly Color Glow = new( 0.55f, 1f, 0.45f );

	public static LanternLure Throw( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 forward )
	{
		HookFx.Lures++;
		var l = new LanternLure { Name = "Lantern Lure", weapon = weapon, owner = owner };
		l.velocity = forward * 15f + Vector3.Up * 3.5f;
		l.life = HookFx.LureLife + HookFx.LongGlowPer * l.Skill( SkillId.LongGlow );
		l.burstDamage = weapon.CurrentDamage * (1f + HookFx.ChumPer * l.Skill( SkillId.ChumBucket ));
		owner.GetTree().CurrentScene.AddChild( l );
		l.GlobalPosition = from;
		l.Build();
		return l;
	}

	void Build()
	{
		stalk = new Node3D { Name = "Stalk", Scale = Vector3.One * 1.7f };
		AddChild( stalk );
		var dark = GunKit.Paint( new Color( 0.08f, 0.1f, 0.16f ), 0.6f );
		var fin = GunKit.Paint( new Color( 0.12f, 0.45f, 0.5f ), 0.5f );
		Sculpt.Cone( stalk, Vector3.Zero, new Vector3( 0f, 0.12f, 0f ), 0.16f, dark, 10, "Weight" );
		Sculpt.Limb( stalk, new Vector3( 0f, 0.08f, 0f ), new Vector3( 0.05f, 0.42f, 0f ), 0.03f, 0.02f, fin, "Stalk" );
		Sculpt.Limb( stalk, new Vector3( 0.05f, 0.42f, 0f ), new Vector3( 0.18f, 0.58f, 0f ), 0.02f, 0.016f, fin, "Stalk Tip" );
		bulb = Sculpt.Blob( stalk, new Vector3( 0.2f, 0.56f, 0f ), Vector3.One * 0.2f, Sculpt.Glow( Glow, 5f ), null, "Bulb" );
		Sculpt.Blob( stalk, new Vector3( 0.2f, 0.56f, 0f ), Vector3.One * 0.34f, SkillFx.Rim( Glow, 1.5f ), null, "Halo" );
		light = new OmniLight3D { LightColor = Glow, LightEnergy = 2.2f, OmniRange = 5f, ShadowEnabled = false, Position = new Vector3( 0.2f, 0.6f, 0f ) };
		stalk.AddChild( light );
	}

	/// <summary> An enemy struck it: its glow drains faster (a crowd chews through it). </summary>
	public override void Struck()
	{
		age += 0.25f;
		LightningArc.Spark( GetTree().CurrentScene, bulb.GlobalPosition );
		light.LightEnergy = 0.5f;
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		if ( burst ) return;
		if ( !IsInstanceValid( owner ) ) { QueueFree(); return; }
		if ( !planted ) { Fly( dt ); return; }
		age += dt;
		var glow = 0.75f + 0.25f * MathF.Sin( age * 7f );
		light.LightEnergy = MathX.Lerp( light.LightEnergy, 2.4f * glow * Brighter, 1f - MathF.Exp( -8f * dt ) );
		stalk.Rotation = new Vector3( 0f, age * 0.6f, MathF.Sin( age * 2.3f ) * 0.12f );
		if ( (zapTick -= dt) <= 0f ) { zapTick = HookFx.ZapEvery; Zap(); }
		if ( age >= life ) Burst();
	}

	void Fly( float dt )
	{
		flight += dt;
		velocity += Vector3.Down * 9f * dt;
		velocity *= MathF.Exp( -0.6f * dt );
		var at = GlobalPosition;
		var step = velocity * dt;
		var tr = Trace.Sphere( owner, 0.12f, at, at + step, Layers.World | Layers.Creature, new Godot.Collections.Array<Rid> { owner.GetRid() } );
		if ( tr.Hit || flight > 3f ) { Plant( tr.Hit ? tr.HitPosition : at ); return; }
		GlobalPosition = at + step;
		stalk.Rotation += new Vector3( 6f * dt, 0f, 4f * dt );
	}

	void Plant( Vector3 at )
	{
		var floor = Trace.Ray( owner, at + Vector3.Up * 0.3f, at + Vector3.Down * 30f, Layers.World, new Godot.Collections.Array<Rid> { owner.GetRid() } );
		GlobalPosition = floor.Hit ? floor.HitPosition : at;
		stalk.Rotation = Vector3.Zero;
		planted = true;
		Sfx.Play( "lure_land", GlobalPosition, 0.8f );
		GpuFx.SandPuff( GlobalPosition + Vector3.Up * 0.1f, Vector3.Up * 0.6f, new Color( 0.8f, 0.75f, 0.6f, 0.7f ), 8f, 0.8f );
		if ( owner.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" ) is { } survivor )
		{
			if ( survivor.Decoy is { } old && old != this && IsInstanceValid( old ) && old is not LanternLure ) old.QueueFree();
			survivor.Decoy = this;
		}
	}

	void Zap()
	{
		var at = GlobalPosition + Vector3.Up * 0.55f;
		var reach = HookFx.ZapRadius * Brighter;
		var damage = (HookFx.ZapDamage + HookFx.ShockPer * Skill( SkillId.ShockLantern )) * weapon.UpgradeScale;
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
			var part = SkillFx.NearestPart( c, at );
			if ( part.DistanceTo( at ) > reach ) continue;
			HookFx.Zaps++;
			SkillFx.Zap( at, part );
			Sfx.Play( "eel_pulse", part, 0.3f, Rng.Float( 1.2f, 1.4f ) );
			PlayerPerks.Hurt( c, damage, part, at, owner );
		}
	}

	/// <summary> Its glow is spent (or right click): it bursts, and stops being the decoy. </summary>
	public void Burst()
	{
		if ( burst ) return;
		burst = true;
		HookFx.Bursts++;
		var at = GlobalPosition + Vector3.Up * 0.5f;
		var parent = GetTree().CurrentScene;
		if ( owner.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" ) is { } survivor && survivor.Decoy == this ) survivor.Decoy = null;
		var bloom = Skill( SkillId.AbyssalBloom );
		if ( bloom > 0 && planted ) AbyssJaw.Spawn( owner, GlobalPosition, HookFx.BloomDamage( bloom ) * weapon.UpgradeScale, this );
		else
		{
			var hits = 0;
			var radius = HookFx.BurstRadius * Brighter;
			foreach ( var c in Creature.Everyone.ToList() )
			{
				if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
				var part = SkillFx.NearestPart( c, at );
				var d = part.DistanceTo( at );
				if ( d > radius ) continue;
				hits++;
				SkillFx.HitPart( c, burstDamage * (1f - 0.4f * d / radius), at, owner );
				SkillFx.Shove( c, (c.GlobalPosition - at).Flat().SafeNormal() * 1.2f );
			}
			Heal( hits );
			Shockwave.Spawn( parent, at, radius, Glow );
			for ( var i = 0; i < 6; i++ ) SkillFx.Zap( at, at + Rng.OnSphere() * radius * Rng.Float( 0.5f, 1f ) );
			Sfx.Play( "glass_break", at, 0.8f, 1.3f );
			Sfx.Play( "bubble_burst", at, 0.8f, 0.8f );
		}
		if ( Skill( SkillId.ChumBucket ) > 0 )
			for ( var i = 0; i < 18; i++ ) GooDroplet.Spawn( at, (Rng.OnSphere() + Vector3.Up).SafeNormal() * Rng.Float( 3f, 7f ), new Color( 0.7f, 0.1f, 0.12f ), Rng.Float( 1.5f, 3f ) );
		QueueFree();
	}

	/// <summary> Bait and Switch: health back for each enemy the burst (or the jaw) hit. </summary>
	public void Heal( int hits )
	{
		var n = Skill( SkillId.BaitAndSwitch );
		if ( n <= 0 || hits <= 0 || owner.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.Health is not { } h ) return;
		h.Heal( HookFx.BaitHealPer * n * hits );
	}
}

/// <summary>
/// Abyssal Bloom: a giant angler's jaw bursts up out of the sand where the lure was, gaping, drags in what is near,
/// snaps shut on it (`HookFx.BloomDamage`), and sinks back down.
/// </summary>
public partial class AbyssJaw : Node3D
{
	const float Rise = 0.35f, Snap = 0.6f, Hold = 0.95f, End = 1.5f;
	PlayerController owner;
	LanternLure from;
	float damage, age;
	bool snapped;
	Node3D left, right, lantern;
	OmniLight3D glow;

	public static void Spawn( PlayerController owner, Vector3 at, float damage, LanternLure from )
	{
		HookFx.Blooms++;
		var j = new AbyssJaw { Name = "Abyss Jaw", owner = owner, damage = damage, from = from };
		owner.GetTree().CurrentScene.AddChild( j );
		j.ground = at.Y;
		j.GlobalPosition = at + Vector3.Down * 4f;
		j.GlobalBasis = new Basis( Vector3.Up, owner.EyeAngles.Yaw * MathF.PI / 180f );
		j.Build();
		Sfx.Play( "kraken_rise", at, 0.9f, 1.3f );
		GpuFx.SandPuff( at + Vector3.Up * 0.3f, Vector3.Up * 2f, new Color( 0.8f, 0.72f, 0.55f, 0.85f ), 30f, 1.2f );
	}

	void Build()
	{
		var r = HookFx.BloomRadius;
		var skin = GunKit.Paint( new Color( 0.1f, 0.28f, 0.38f ), 0.55f );
		var spots = GunKit.Paint( new Color( 0.5f, 0.25f, 0.65f ), 0.5f );
		var gum = GunKit.Paint( new Color( 0.45f, 0.08f, 0.12f ), 0.6f );
		var tooth = GunKit.Paint( new Color( 0.95f, 0.93f, 0.85f ), 0.3f );
		var eye = Sculpt.Glow( new Color( 0.6f, 1f, 0.4f ), 3f );
		foreach ( var side in new[] { -1f, 1f } )
		{
			// Each half hinges at the bottom of the middle line and swings out to open.
			var half = new Node3D { Name = side < 0f ? "Left Jaw" : "Right Jaw" };
			AddChild( half );
			Sculpt.Blob( half, new Vector3( side * r * 0.5f, 0.2f, 0f ), new Vector3( r * 1.0f, 3.2f, r * 1.9f ), skin, null, "Shell" );
			Sculpt.Blob( half, new Vector3( side * r * 0.12f, 0.8f, 0f ), new Vector3( r * 0.3f, 1.2f, r * 1.6f ), gum, null, "Gum" );
			for ( var i = 0; i < 5; i++ )
				Sculpt.Blob( half, new Vector3( side * r * Rng.Float( 0.5f, 0.85f ), Rng.Float( 0.6f, 1.6f ), Rng.Float( -0.7f, 0.7f ) * r ), Vector3.One * Rng.Float( 0.3f, 0.55f ), spots, null, "Spot" );
			for ( var i = 0; i < 9; i++ )
			{
				var z = MathX.Lerp( -0.8f, 0.8f, i / 8f ) * r;
				var len = MathX.Lerp( 0.7f, 1.3f, 1f - MathF.Abs( z / r ) ) * (i % 2 == 0 ? 1f : 0.7f);
				Sculpt.Cone( half, new Vector3( side * 0.25f, 1.45f, z ), new Vector3( -side * 0.35f, 1.45f + len, z ), 0.16f, tooth, 8, "Tooth" );
			}
			Sculpt.Blob( half, new Vector3( side * r * 0.75f, 1.4f, -r * 0.55f ), Vector3.One * 0.55f, eye, null, "Eye" );
			if ( side < 0f ) left = half; else right = half;
		}
		lantern = new Node3D { Name = "Lantern" };
		AddChild( lantern );
		Sculpt.Limb( lantern, new Vector3( 0f, 1.6f, -r * 0.9f ), new Vector3( 0f, 3.4f, -r * 0.4f ), 0.12f, 0.07f, skin, "Stalk" );
		Sculpt.Blob( lantern, new Vector3( 0f, 3.5f, -r * 0.25f ), Vector3.One * 0.6f, Sculpt.Glow( new Color( 0.55f, 1f, 0.45f ), 5f ), null, "Bulb" );
		glow = new OmniLight3D { LightColor = new Color( 0.55f, 1f, 0.45f ), LightEnergy = 4f, OmniRange = 9f, ShadowEnabled = false, Position = new Vector3( 0f, 3.5f, -r * 0.25f ) };
		AddChild( glow );
	}

	float Open( float t )
	{
		if ( t < Rise ) return 1f;
		if ( t < Snap ) return 1f;
		if ( t < Snap + 0.08f ) return 1f - (t - Snap) / 0.08f;
		return 0f;
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		age += dt;
		var r = HookFx.BloomRadius;
		// Up out of the sand, then down again after the bite.
		var up = age < Rise ? 1f - MathF.Pow( 1f - age / Rise, 3f ) : age < Hold ? 1f : 1f - MathX.Clamp( (age - Hold) / (End - Hold), 0f, 1f );
		var floorY = ground;
		GlobalPosition = GlobalPosition with { Y = floorY - 3.5f * (1f - up) - 0.6f };
		var open = Open( age );
		left.Rotation = new Vector3( 0f, 0f, MathX.Rad( 65f * open ) );
		right.Rotation = new Vector3( 0f, 0f, -MathX.Rad( 65f * open ) );
		glow.LightEnergy = 4f * up;
		var centre = GlobalPosition with { Y = floorY } + Vector3.Up * 0.8f;
		// Drag what is near into the mouth while it gapes.
		if ( age > Rise * 0.5f && age < Snap )
			foreach ( var c in Creature.Everyone.ToList() )
			{
				if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || !c.Pullable ) continue;
				var to = (centre - c.GlobalPosition).Flat();
				var d = to.Length();
				if ( d > r * 1.7f || d < 0.4f ) continue;
				c.Pull( to / d * MathF.Min( d - 0.3f, 14f * dt ) );
			}
		if ( !snapped && age >= Snap + 0.06f )
		{
			snapped = true;
			var hits = 0;
			foreach ( var c in Creature.Everyone.ToList() )
			{
				if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
				if ( (SkillFx.NearestPart( c, centre ) - centre).Flat().Length() > r ) continue;
				hits++;
				SkillFx.HitPart( c, damage, centre + Vector3.Up, owner );
				if ( !c.IsDead ) c.Stun( 0.6f );
			}
			if ( IsInstanceValid( from ) ) from.Heal( hits );
			else if ( Skills.Rank( owner, SkillId.BaitAndSwitch ) is var bait && bait > 0 ) owner.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.Health?.Heal( HookFx.BaitHealPer * bait * hits );
			Sfx.Play( "crab_snap", centre, 1f, 0.55f );
			Sfx.Play( "kraken_slam", centre, 0.8f, 1.3f );
			owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.6f );
			Controls.Rumble( 0.6f );
			Shockwave.Spawn( GetTree().CurrentScene, centre, r * 1.2f, new Color( 0.55f, 1f, 0.45f ) );
			for ( var i = 0; i < 20; i++ ) GooDroplet.Spawn( centre + Vector3.Up * 1.5f, (Rng.OnSphere() + Vector3.Up).SafeNormal() * Rng.Float( 3f, 8f ), new Color( 0.75f, 0.08f, 0.1f ), Rng.Float( 1.5f, 3.5f ) );
		}
		if ( age >= End ) QueueFree();
	}
	float ground;
}

/// <summary> The Hook-Bot's gun models, on the Blaster's rig like the trident shooter. </summary>
public static class HookModels
{
	public static readonly Vector3 LureMuzzle = new( 22f, 0f, 5f );
	static readonly Color Navy = new( 0.08f, 0.12f, 0.22f ), Orange = new( 0.95f, 0.5f, 0.16f ), Rope = new( 0.86f, 0.74f, 0.5f ), Brass = new( 0.8f, 0.64f, 0.3f );

	/// <summary>
	/// The Lantern Lure (weapon redesign, user's ask "go bolder"): a gun that is an anglerfish. A fat orange head with
	/// a navy under-jaw jutting out, rows of white teeth round a dark mouth, big eyes, swept fins, and the lure itself
	/// ("Loaded"): a stalk curling up off the brow and over the mouth to a glowing green bulb in a brass cage.
	/// </summary>
	public static void LureLauncher( Node3D gun )
	{
		var navy = GunKit.Paint( Navy, 0.5f );
		var orange = GunKit.Paint( Orange, 0.45f );
		var brass = GunKit.Paint( Brass, 0.3f, 0.7f );
		var fin = GunKit.Paint( new Color( 0.12f, 0.45f, 0.5f ), 0.5f );
		var glow = GunKit.Paint( new Color( 0.55f, 1f, 0.45f ), 0.3f, 0f, 4f );
		var white = GunKit.Paint( new Color( 0.97f, 0.96f, 0.92f ), 0.3f );
		var black = GunKit.Paint( new Color( 0.02f, 0.02f, 0.04f ), 0.1f );
		var mouth = GunKit.Paint( new Color( 0.12f, 0.03f, 0.06f ), 0.7f );
		GunKit.Grip( gun, navy );
		// The head, the jutting under-jaw, and the dark mouth between them.
		GunKit.Hull( gun, new[] { (-2.6f, 1.3f, 1.4f, 3.6f), (0.5f, 2.5f, 2.6f, 3.9f), (6f, 3.0f, 3.0f, 4.1f), (11f, 2.6f, 2.2f, 4.5f), (14.2f, 2.0f, 1.2f, 4.8f) }, orange, 2.2f, 36, "Head" );
		GunKit.Hull( gun, new[] { (3f, 2.0f, 1.0f, 1.8f), (9f, 3.3f, 1.3f, 1.7f), (14.5f, 3.6f, 1.0f, 2.1f), (15.6f, 3.2f, 0.8f, 2.3f) }, navy, 2.2f, 32, "Jaw" );
		GunKit.Block( gun, new Vector3( 12.6f, 0f, 3.2f ), new Vector3( 5f, 4.2f, 2.4f ), mouth, 0f, 0.6f );
		for ( var i = 0; i < 5; i++ )
		{
			var y = -1.6f + i * 0.8f;
			GunKit.Spike( gun, new Vector3( 14f - MathF.Abs( y ) * 0.6f, y, 4.0f ), new Vector3( 14.4f - MathF.Abs( y ) * 0.6f, y, 2.7f ), 0.3f, white, 6 );
		}
		for ( var i = 0; i < 6; i++ )
		{
			var y = -2.8f + i * 1.12f;
			GunKit.Spike( gun, new Vector3( 15.2f - MathF.Abs( y ) * 0.5f, y, 2.5f ), new Vector3( 15.0f - MathF.Abs( y ) * 0.5f, y * 1.05f, 4.4f ), 0.4f, white, 6 );
		}
		// Eyes, gill slits and swept fins.
		foreach ( var y in new[] { -1f, 1f } )
		{
			GunKit.Ball( gun, new Vector3( 6.0f, y * 1.5f, 7.0f ), 1.35f, white );
			GunKit.Ball( gun, new Vector3( 5.0f, y * 1.55f, 7.25f ), 0.62f, black );
			GunKit.Hull( gun, new[] { (5.6f, 1.45f, 0.5f, 6.0f), (6.6f, 1.45f, 0.5f, 6.0f) }, orange, 2.2f, 20, "Lid" ).Position = new Vector3( 0f, y * 1.5f, 0f );
			for ( var k = 0; k < 3; k++ ) GunKit.Block( gun, new Vector3( 3.2f + k * 0.8f, y * 2.95f, 3.6f ), new Vector3( 0.25f, 0.2f, 2.2f ), navy, -12f, 0.08f );
			var pec = GunKit.Block( gun, new Vector3( 4.2f, y * 3.4f, 2.6f ), new Vector3( 3.6f, 0.3f, 1.8f ), fin, 0f, 0.12f );
			pec.Basis = new Basis( Vector3.Up, y * 0.5f ) * new Basis( Vector3.Right, -y * 0.5f );
		}
		GunKit.Block( gun, new Vector3( 1.5f, 0f, 6.7f ), new Vector3( 3.4f, 0.35f, 1.8f ), fin, -24f, 0.12f );
		// The lure: a stalk off the brow, brass rings up it, the glowing bulb in a little brass cage.
		var loaded = new Node3D { Name = "Loaded" };
		gun.AddChild( loaded );
		var stalk = new[] { new Vector3( 9.6f, 0f, 6.4f ), new Vector3( 12f, 0f, 8.4f ), new Vector3( 16f, 0f, 9.2f ), new Vector3( 19.4f, 0f, 8.2f ), new Vector3( 21f, 0f, 7.2f ) };
		GunKit.Pipe( loaded, stalk, 0.42f, fin );
		foreach ( var p in stalk[1..^1] ) GunKit.Ball( loaded, p, 0.56f, brass );
		GunKit.Ball( loaded, new Vector3( 21.5f, 0f, 6.0f ), 1.6f, glow );
		for ( var k = 0; k < 4; k++ )
		{
			var a = k * MathF.Tau / 4f + 0.4f;
			var side = new Vector3( 0f, MathF.Cos( a ), MathF.Sin( a ) * 0.2f ) * 1.75f;
			GunKit.Pipe( loaded, new[] { new Vector3( 21.5f, 0f, 7.6f ), new Vector3( 21.5f, 0f, 6.0f ) + side, new Vector3( 21.5f, 0f, 4.4f ) }, 0.13f, brass );
		}
		GunKit.Lamp( gun, new Vector3( -2.5f, 0f, 4.1f ), new Vector3( -1f, 0f, 0.5f ), 0.38f, new Color( 0.55f, 1f, 0.45f ) );
	}
}
