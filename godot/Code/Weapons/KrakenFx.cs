using Godot;

/// <summary>
/// The Kraken-Bot's numbers (issue #52) and the rules its kit shares: who can be launched (small and mid mobs, never a
/// boss or a heavy one), the boss stagger every move shares (one cooldown per boss, so a full build can't stun-lock
/// one, rule 3) and the cap on stacked damage bonuses (rule 4).
/// </summary>
public static class KrakenFx
{
	// ---- Octopus Gun: Swat (left click) ----
	public const float SwatDamage = 40f, SwatReach = 4f, SwatArc = 70f, SwatCooldown = 0.66f, SwatWindUp = 0.12f, SwatStrike = 0.16f;
	public const float SwatKnock = 8.5f, SwatLift = 3.2f, SpikeScale = 1.5f, SpikeSpeed = 15f, Flinch = 0.3f;
	public const float HeavyArmPer = 0.12f, LongReachPer = 0.4f, LongReachArcPer = 8f;
	// Knocked or spiked mobs bowl over what they hit.
	public const float BowlDamage = 25f, BowlRadius = 1.15f, BowlStun = 0.8f, BowlSelf = 0.4f, BowlingAlleyPer = 0.2f, BowlingKnockPer = 0.15f;
	public const float Gravity = 10f, Drag = 0.3f, FlightMax = 4f, LandStun = 0.5f, SlamSpeed = 8f;
	// ---- Octopus Gun: Eruption (right click tap) ----
	public const float EruptDamage = 45f, EruptRadius = 3f, EruptFuse = 0.4f, LaunchSpeed = 6f, StakeSpeed = 17f, StakeGravity = 9f, StakeRange = 30f;
	public const int Stakes = 3;
	public const float StakeReload = 1.8f, DeepRootsPer = 0.5f;
	public const float AftershockDelay = 0.6f, AftershockShare = 0.3f, AftershockPer = 0.1f, AftershockHop = 3f;
	public const int WrathEvery = 5;
	public static float WrathScale( int n ) => 2f + 0.5f * n;
	public const float WrathRadius = 2f, WrathHold = 1.5f;
	public const int WrathGrabMax = 12;
	// ---- Squeeze (Brawler row 3: hold right click on a mob close by) ----
	public const float HoldTime = 0.2f, SqueezeReach = 5f, SqueezeBreak = 7.5f, SqueezeTick = 0.25f, SqueezeRamp = 3f, SqueezeCooldown = 2f;
	public const float CrushMin = 10f, CrushMax = 40f, CrushPer = 0.15f, PopDamage = 40f, PopRadius = 3f, PopKnock = 7f, EruptBreakLift = 1.3f, SwatBreakKnock = 1.5f;
	public const int SecondArmAt = 3;
	// ---- Anchor Flail (slot 2) ----
	// The swing's hit box (user's ask, #54): the outer half of the chain and a diamond round the anchor head out to its flukes.
	public const float SwingHeadLong = 0.7f, SwingHeadWide = 0.8f, SwingHeadTall = 0.9f, SwingChainRadius = 0.4f, LongChainSwingPer = 0.12f, LongChainReachPer = 0.2f;
	public const float SwingDamage = 70f, SwingReach = 3.4f, SwingArc = 100f, SwingCooldown = 1.1f, SwingWindUp = 0.3f, SwingStrike = 0.22f, SwingKnock = 7f;
	public const float CastDamage = 50f, CastBackDamage = 30f, CastRange = 12f, CastOut = 30f, CastBack = 22f, CastThud = 0.15f, CastCooldown = 1.6f, CastRadius = 1f;
	public const float IronWeightPer = 0.12f, LongChainPer = 2f, BroadsidePer = 15f, BroadsideKnockPer = 0.15f, QuickHaulPer = 0.08f;
	public const float BarnaclePer = 6f, BarnacleTime = 3f, UndertowPer = 1.5f;
	public const float SinkRadius = 4f, SinkCooldown = 15f, SinkFlight = 0.9f, SinkRange = 22f, SinkStagger = 1.2f;
	public static float SinkDamage( int n ) => 150f + 50f * (n - 1);
	// ---- Tentacle Vault (mouse 4) and the Abyss tree ----
	public const float VaultCost = 35f, VaultForward = 11f, VaultUp = 8.5f, LongLeapPer = 0.12f, QuickRecoilPer = 0.1f, AirVaultDiscount = 0.25f;
	public static float CrashDamage( int n ) => 30f + 15f * n;
	public const float CrashRadius = 2.5f, AnchoredPer = 0.06f;
	public static float CallDamage( int n ) => 80f + 40f * n;
	public const float CallRadius = 4.5f, CallCooldown = 25f;
	// ---- Shared rules ----
	public const float BossStagger = 0.4f, BossStaggerGap = 6f, BonusCap = 2.5f;

	public static readonly Color Maroon = new( 0.47f, 0.1f, 0.17f ), Purple = new( 0.3f, 0.13f, 0.42f ), Sucker = new( 0.96f, 0.7f, 0.72f ),
		Brass = new( 0.86f, 0.66f, 0.3f ), Teal = new( 0.2f, 0.95f, 0.85f ), Iron = new( 0.28f, 0.27f, 0.3f ), BarnacleColour = new( 0.82f, 0.8f, 0.72f );

	/// <summary> Tests: how often each thing happened. </summary>
	public static int Swats, SwatHits, Spikes, Knocked, Bowled, Fired, Eruptions, Launched, Aftershocks, Wraths, Squeezes, Pops, Swings, SwingHits, Casts, CastHits, Sinks, Vaults, Crashes, Calls, BossStaggers, BossStaggerRefused;

	/// <summary>
	/// What can be sent flying: the same list as the Hook-Bot's Whiplash (`HookFx.WhipThrowable`), whatever its health,
	/// so late-wave mobs still fly (user's ask). Bosses and the listed heavy mobs only stagger.
	/// </summary>
	public static bool Launchable( Creature c ) => c is not null && HookFx.WhipThrowable( c );
	public static bool IsBoss( Creature c ) => c is not null && !HookFx.WhipThrowable( c );

	/// <summary> Dazed for `seconds`, whatever its health (`Creature.Stun` skips mobs over 1000 health). </summary>
	public static void Daze( Creature c, float seconds )
	{
		if ( c is not null && GodotObject.IsInstanceValid( c ) && !c.IsDead ) c.StunnedUntil = Math.Max( c.StunnedUntil, Clock.Now + seconds );
	}

	static readonly Dictionary<Creature, double> lastStagger = new();

	/// <summary>
	/// A stagger: a mob is stunned for `seconds`; a boss (or anything too heavy to pull) only if its shared cooldown is
	/// up, then it can't be staggered again for `BossStaggerGap` by any of the Kraken's moves (rule 3).
	/// </summary>
	public static bool Stagger( Creature c, float seconds )
	{
		if ( c is null || !GodotObject.IsInstanceValid( c ) || c.IsDead ) return false;
		if ( !IsBoss( c ) ) { Daze( c, seconds ); return true; }
		var now = Clock.Now;
		if ( lastStagger.TryGetValue( c, out var last ) && now - last < BossStaggerGap ) { BossStaggerRefused++; return false; }
		lastStagger[c] = now;
		if ( lastStagger.Count > 32 ) foreach ( var k in lastStagger.Keys.Where( k => !GodotObject.IsInstanceValid( k ) ).ToList() ) lastStagger.Remove( k );
		BossStaggers++;
		c.StunnedUntil = Math.Max( c.StunnedUntil, now + MathF.Min( seconds, BossStagger ) );
		return true;
	}

	/// <summary> Multiplies the bonuses on one hit together, capped (rule 4: nothing one-shots). </summary>
	public static float Bonus( float a, float b = 1f, float c = 1f ) => MathF.Min( BonusCap, a * b * c );

	/// <summary> The enemies within `radius` of a point (their nearest part), alive. </summary>
	public static List<Creature> Near( Vector3 at, float radius )
	{
		var list = new List<Creature>();
		foreach ( var c in Creature.Everyone )
			if ( GodotObject.IsInstanceValid( c ) && c.IsEnemy && !c.IsDead && SkillFx.NearestPart( c, at ).DistanceTo( at ) <= radius ) list.Add( c );
		return list;
	}

	/// <summary> The floor under a point (the sea bed or whatever the world has there). </summary>
	public static Vector3 Ground( Node3D from, Vector3 at )
	{
		var tr = Trace.Ray( from, at + Vector3.Up * 1.5f, at + Vector3.Down * 30f, Layers.World );
		return tr.Hit ? tr.HitPosition : at with { Y = SeaTerrain.HeightAt( at.X, at.Z ) };
	}

	/// <summary> A short hit-stop on a clean hit (the local robot only): a couple of frames of near freeze. </summary>
	public static void HitStop( PlayerController owner, float seconds )
	{
		if ( owner is null || owner.IsRemote || Net.Online ) return;
		owner.GetNodeOrNull<Jetpack>( "Jetpack" )?.HitStop( seconds );
	}
}

/// <summary>
/// A mob a swat, a spike or an eruption sent flying (host side: a joiner's copy follows the host's). Its brain is off while
/// it flies; it tumbles, bowls over the enemies it hits (Bowling Alley makes that hurt more), slams into walls, and lands
/// dazed. `Airborne` is what the swat's spike and the anchor's bat-out-of-the-sky check.
/// </summary>
public partial class KrakenFlight : Node3D
{
	static readonly Dictionary<Creature, KrakenFlight> active = new();
	public Creature Victim { get; private set; }
	PlayerController owner;
	PlayerWeapon weapon;
	Vector3 velocity, spin, centreOffset;
	Basis restBasis;
	float flying, gravity = KrakenFx.Gravity, slamCooldown;
	readonly HashSet<Creature> bowled = new();
	readonly Godot.Collections.Array<Rid> exclude = new();
	static readonly List<Creature> scratch = new();

	public static bool Airborne( Creature c ) => c is not null && active.TryGetValue( c, out var f ) && GodotObject.IsInstanceValid( f );
	public static int Flying => active.Count;

	/// <summary> Sends `c` flying with `v` (or, already flying, changes its course). Null on a joiner's puppet or a heavy one. </summary>
	public static KrakenFlight Launch( PlayerController owner, PlayerWeapon weapon, Creature c, Vector3 v, float gravity = KrakenFx.Gravity )
	{
		if ( c is null || !GodotObject.IsInstanceValid( c ) || c.IsDead || c.Puppet || !KrakenFx.Launchable( c ) ) return null;
		if ( c.Grabbed && !active.ContainsKey( c ) ) return null;   // on someone's harpoon line
		KrakenSqueeze.Release( c );
		if ( active.TryGetValue( c, out var f ) && GodotObject.IsInstanceValid( f ) )
		{
			f.velocity = v;
			f.gravity = gravity;
			f.owner = owner;
			f.weapon = weapon;
			f.bowled.Clear();
			return f;
		}
		f = new KrakenFlight { Name = "Kraken Flight", Victim = c, owner = owner, weapon = weapon, velocity = v, gravity = gravity };
		c.Grabbed = true;
		f.restBasis = c.GlobalBasis;
		var sum = Vector3.Zero;
		var n = 0;
		foreach ( var p in CreaturePart.All ) if ( GodotObject.IsInstanceValid( p ) && p.Creature == c ) { sum += p.GlobalPosition; n++; }
		f.centreOffset = n > 0 ? sum / n - c.GlobalPosition : Vector3.Up * 0.4f;
		f.spin = Rng.OnSphere() * MathX.Clamp( v.Length() * 0.7f, 3f, 12f );
		active[c] = f;
		c.GetTree().CurrentScene.AddChild( f );
		KrakenFx.Launched++;
		return f;
	}

	Vector3 Centre => Victim.GlobalPosition + centreOffset;

	public override void _ExitTree()
	{
		if ( Victim is not null && active.TryGetValue( Victim, out var f ) && f == this ) active.Remove( Victim );
		if ( Victim is not null && GodotObject.IsInstanceValid( Victim ) && Victim.Grabbed ) { Victim.Grabbed = false; Victim.Pull( Vector3.Zero ); }
	}

	bool Alive()
	{
		if ( Victim is not null && GodotObject.IsInstanceValid( Victim ) && !Victim.IsDead ) return true;
		QueueFree();
		return false;
	}

	public override void _Process( double delta )
	{
		if ( !Alive() ) return;
		using var counts = NetCreatures.OwnerRuns( owner );
		using var remoteSounds = Sfx.Remote( owner );
		var dt = (float)delta;
		flying += dt;
		slamCooldown -= dt;
		velocity += Vector3.Down * gravity * dt;
		velocity *= MathF.Exp( -KrakenFx.Drag * dt );
		Victim.GlobalBasis = (new Basis( spin.SafeNormal() == Vector3.Zero ? Vector3.Up : spin.SafeNormal(), spin.Length() * flying * 0.35f ) * restBasis).Orthonormalized() * Basis.FromScale( restBasis.Scale );
		var from = Centre;
		var step = velocity * dt;
		Bowl( from );
		if ( !Alive() ) return;
		if ( exclude.Count == 0 && owner is not null && GodotObject.IsInstanceValid( owner ) ) exclude.Add( owner.GetRid() );
		var tr = Trace.Ray( Victim, from, from + step + step.SafeNormal() * 0.35f, Layers.World, exclude );
		if ( !tr.Hit ) Victim.GlobalPosition += step;
		else
		{
			Victim.GlobalPosition = tr.HitPosition + tr.Normal * 0.35f - centreOffset;
			var speed = velocity.Length();
			if ( speed >= KrakenFx.SlamSpeed && slamCooldown <= 0f ) Slam( tr.HitPosition, tr.Normal, speed );
			if ( !Alive() ) return;
			if ( tr.Normal.Y > 0.55f && velocity.Y <= 0.5f || speed < 2.5f || tr.Normal == Vector3.Zero ) { Land(); return; }
			velocity = velocity.Bounce( tr.Normal.SafeNormal() ) * 0.35f;
		}
		if ( flying > KrakenFx.FlightMax ) Land();
	}

	void Slam( Vector3 at, Vector3 normal, float speed )
	{
		slamCooldown = 0.3f;
		SkillFx.HitPart( Victim, KrakenFx.BowlDamage * DamageScale * MathX.Clamp( speed / 14f, 0.4f, 1.5f ), at, owner );
		Fx.ImpactWorld( at, normal );
		Sfx.Play( "dive_impact", at, MathX.Clamp( speed / 20f, 0.3f, 0.9f ), Rng.Float( 0.9f, 1.15f ) );
		SeaStir.SiltRing( at, 0.5f );
	}

	float DamageScale => weapon is not null && GodotObject.IsInstanceValid( weapon ) ? weapon.UpgradeScale : 1f;

	/// <summary> Enemies in its way are bowled over (once each a flight): hurt (Bowling Alley), knocked, a small one stunned. </summary>
	void Bowl( Vector3 at )
	{
		if ( velocity.Length() < 4f ) return;
		var alley = Skills.Rank( owner, SkillId.BowlingAlley );
		scratch.Clear();
		scratch.AddRange( Creature.Everyone );   // no allocation: bowling can kill (and so change the list)
		foreach ( var c in scratch )
		{
			if ( c == Victim || !GodotObject.IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || bowled.Contains( c ) ) continue;
			if ( SkillFx.NearestPart( c, at ).DistanceTo( at ) > KrakenFx.BowlRadius ) continue;
			bowled.Add( c );
			KrakenFx.Bowled++;
			var hurt = KrakenFx.BowlDamage * DamageScale * KrakenFx.Bonus( 1f + KrakenFx.BowlingAlleyPer * alley, MathX.Clamp( velocity.Length() / 10f, 0.6f, 1.4f ) );
			SkillFx.HitPart( c, hurt, at, owner );
			if ( !c.IsDead )
			{
				SkillFx.Shove( c, velocity.SafeNormal() * 1.4f + Vector3.Up * 0.3f );
				if ( KrakenFx.Launchable( c ) ) KrakenFx.Daze( c, KrakenFx.BowlStun );
			}
			PlayerPerks.Hurt( Victim, hurt * KrakenFx.BowlSelf, at, at, owner );
			Sfx.Play( "stab_squish_1", at, 0.7f, Rng.Float( 0.8f, 1f ) );
			PinballPopup.Show( at + Vector3.Up * 0.6f, "STRIKE!", KrakenFx.Teal, 0.7f );
			if ( !Alive() ) return;
		}
	}

	void Land()
	{
		if ( Alive() )
		{
			var floor = KrakenFx.Ground( Victim, Centre );
			Victim.GlobalPosition = floor;
			var flat = (restBasis * Vector3.Forward).Flat().SafeNormal();
			Victim.GlobalBasis = (flat == Vector3.Zero ? restBasis.Orthonormalized() : Shapes.LookAt( flat )) * Basis.FromScale( restBasis.Scale );
			Victim.Grabbed = false;
			Victim.Pull( Vector3.Zero );
			KrakenFx.Daze( Victim, KrakenFx.LandStun );
			SeaStir.SiltRing( floor, 0.5f );
		}
		QueueFree();
	}
}

/// <summary>
/// Squeeze: a tentacle wrapped round a mob's waist and over its back, like rubber bands round a watermelon (user's ask,
/// #54). The pressure pushes the head down and the feet up toward the wrap; what is pinched at the wrap narrows and the
/// parts away from it bulge out further, more as the crush ramps, so each mob squeezes by its own shape. It is rooted
/// while it lasts (a heavy one only flinches, a boss is crushed on a limb). A mob the crush kills pops (`Pop`), splashing
/// the ones round it and knocking them out of the middle; only a crush kill pops, never the splash (rule 7). Drawn on every
/// machine that runs the robot's weapon. Kraken's Wrath's grabs hold and crush themselves (`GrabFor`), each by a
/// tentacle out of the sea bed.
/// </summary>
public partial class KrakenSqueeze : Node3D
{
	static readonly Dictionary<Creature, KrakenSqueeze> held = new();
	public Creature Victim { get; private set; }
	public PlayerController Squeezer { get; private set; }
	PlayerWeapon weapon;
	public float Age { get; private set; }
	public double LastCrush = -9;
	/// <summary> How swollen the body is now (1 at rest; the watermelon bulge at the wrap). </summary>
	public float Swell { get; private set; } = 1f;
	/// <summary> The pressure now, 0 to 1 (with the quiver). </summary>
	float press;
	// The mob's meshes, deformed after the mob has posed itself (its body is drawn by a rig that copies only its rotation,
	// so scaling the mob itself shows nothing). `Base` is the mesh's own pose, `Wrote` what was last written over it.
	readonly List<(MeshInstance3D Mesh, Transform3D Base, Transform3D Wrote)> skins = new();
	readonly MeshInstance3D[] coils = new MeshInstance3D[4];
	KrakenTentacle arm;
	float waistRadius = 0.5f, low, high, waist;
	// Kraken's Wrath: held by a tentacle out of the sea bed for `holdLeft`, crushing itself.
	bool selfHeld;
	float holdLeft, rampTime = KrakenFx.SqueezeRamp, tickDamage, tick;
	Vector3 root;
	static bool popping;

	public static KrakenSqueeze Of( Creature c ) => c is not null && held.TryGetValue( c, out var s ) && GodotObject.IsInstanceValid( s ) ? s : null;
	public float Ramp => MathX.Clamp( Age / rampTime, 0f, 1f );

	static KrakenSqueeze() => Creature.AnyKilled += Died;

	public static KrakenSqueeze Grab( PlayerWeapon weapon, PlayerController owner, Creature c )
	{
		if ( c is null || !GodotObject.IsInstanceValid( c ) || c.IsDead || Of( c ) is not null || KrakenFlight.Airborne( c ) ) return null;
		var s = new KrakenSqueeze { Name = "Kraken Squeeze", Victim = c, Squeezer = owner, weapon = weapon, ProcessPriority = 100 };   // after the mob poses itself
		held[c] = s;
		owner.GetTree().CurrentScene.AddChild( s );
		s.Measure();
		var mesh = new TorusMesh { InnerRadius = 0.74f, OuterRadius = 1f, Rings = 18, RingSegments = 8 };
		for ( var i = 0; i < s.coils.Length; i++ )
		{
			s.coils[i] = new MeshInstance3D { Mesh = mesh, MaterialOverride = i % 2 == 0 ? KrakenModels.Hide : KrakenModels.Pale, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
			s.AddChild( s.coils[i] );
		}
		s.arm = KrakenTentacle.Make( s, "Squeeze Arm" );
		KrakenFx.Squeezes++;
		Sfx.Play( "kraken_squeeze", c.GlobalPosition, 0.8f, Rng.Float( 0.95f, 1.05f ) );
		return s;
	}

	/// <summary> Kraken's Wrath: a tentacle from `rootAt` on the sea bed holds and crushes `c` for `seconds`, `damage` in all. </summary>
	public static KrakenSqueeze GrabFor( PlayerWeapon weapon, PlayerController owner, Creature c, Vector3 rootAt, float seconds, float damage )
	{
		if ( Grab( weapon, owner, c ) is not { } s ) return null;
		s.selfHeld = true;
		s.root = rootAt;
		s.holdLeft = seconds;
		s.rampTime = seconds * 0.8f;
		var ticks = MathF.Max( 1f, MathF.Floor( seconds / KrakenFx.SqueezeTick ) );
		s.tickDamage = damage / ticks;
		s.tick = KrakenFx.SqueezeTick;
		return s;
	}

	/// <summary> The body's size from its parts: where the waist is (a little under the middle), how wide it is there, how high it runs. </summary>
	void Measure()
	{
		var centre = Victim.GlobalPosition;
		low = 0f; high = 0.8f;
		var first = true;
		foreach ( var p in CreaturePart.All )
		{
			if ( p.Creature != Victim || !GodotObject.IsInstanceValid( p ) ) continue;
			var d = p.GlobalPosition - centre;
			if ( first ) { low = high = d.Y; first = false; }
			low = MathF.Min( low, d.Y );
			high = MathF.Max( high, d.Y );
		}
		if ( high - low < 0.4f ) { low -= 0.2f; high += 0.2f; }
		waist = MathX.Lerp( low, high, 0.45f );
		var band = (high - low) * 0.3f;
		var wide = 0f;
		var all = 0f;
		foreach ( var p in CreaturePart.All )
		{
			if ( p.Creature != Victim || !GodotObject.IsInstanceValid( p ) ) continue;
			var d = p.GlobalPosition - centre;
			all = MathF.Max( all, d.Flat().Length() );
			if ( MathF.Abs( d.Y - waist ) <= band ) wide = MathF.Max( wide, d.Flat().Length() );
		}
		waistRadius = MathX.Clamp( (wide > 0f ? wide : all * 0.8f) + 0.18f, 0.3f, 1.4f );
		var seen = new HashSet<MeshInstance3D>();
		foreach ( var p in CreaturePart.All )
		{
			if ( p.Creature != Victim || !GodotObject.IsInstanceValid( p ) ) continue;
			foreach ( var n in p.FindChildren( "*", "MeshInstance3D", true, false ) )
				if ( n is MeshInstance3D m && seen.Add( m ) && skins.Count < 64 ) skins.Add( (m, m.Transform, default) );
		}
	}

	public override void _Process( double delta )
	{
		if ( selfHeld ) SelfHold( (float)delta );
		if ( IsQueuedForDeletion() || press <= 0f || Victim is null || !GodotObject.IsInstanceValid( Victim ) ) return;
		Deform();
	}

	/// <summary>
	/// After the mob has posed itself this frame: each mesh pushed toward the wrap (head down, feet up), squashed and
	/// widened where the wrap pinches it, and swollen and pushed out where it is away from the wrap (the melon bulging
	/// between the bands).
	/// </summary>
	void Deform()
	{
		var p = press;
		var c = Victim.GlobalPosition;
		var wrapY = c.Y + waist;
		var upSpan = MathF.Max( 0.2f, high - waist );
		var downSpan = MathF.Max( 0.2f, waist - low );
		for ( var i = 0; i < skins.Count; i++ )
		{
			var (m, rest, wrote) = skins[i];
			if ( !GodotObject.IsInstanceValid( m ) ) continue;
			var now = m.Transform;
			var pose = now.IsEqualApprox( wrote ) ? rest : now;   // the mob reposed it this frame, or it kept ours
			var parent = m.GetParentNode3D()?.GlobalTransform ?? Transform3D.Identity;
			var g = parent * pose;
			var d = g.Origin.Y - wrapY;
			var f = MathX.Clamp( MathF.Abs( d ) / (d > 0f ? upSpan : downSpan), 0f, 1f );
			var atWrap = 1f - Mathf.SmoothStep( 0.1f, 0.45f, f );   // 1 for what the wrap goes round
			var away = 1f - atWrap;
			// At the wrap: squashed down and swelling out round it. Away: swollen all round and pushed out.
			var wide = 1f + p * (0.32f * atWrap + 0.4f * away);
			var tall = 1f - p * 0.24f * atWrap + p * 0.12f * away;
			var flat = (g.Origin - c).Flat();
			var origin = c + flat * (1f + p * 0.3f * away - p * 0.12f * atWrap) + Vector3.Up * (wrapY - c.Y + d * (1f - 0.3f * p));
			var shaped = new Transform3D( Basis.FromScale( new Vector3( wide, tall, wide ) ) * g.Basis, origin );
			var local = parent.AffineInverse() * shaped;
			m.Transform = local;
			skins[i] = (m, pose, local);
		}
	}

	/// <summary> Kraken's Wrath: the sea bed tentacle holds and crushes on its own, then lets go. </summary>
	void SelfHold( float dt )
	{
		if ( Victim is null || !GodotObject.IsInstanceValid( Victim ) || Victim.IsDead ) { Let(); return; }
		Hold( root, dt );
		holdLeft -= dt;
		tick -= dt;
		if ( tick <= 0f )
		{
			tick += KrakenFx.SqueezeTick;
			LastCrush = Clock.Now;
			if ( KrakenFx.Launchable( Victim ) ) KrakenFx.Daze( Victim, KrakenFx.SqueezeTick + 0.15f );
			SkillFx.HitPart( Victim, tickDamage, SkillFx.NearestPart( Victim, Victim.GlobalPosition + Vector3.Up * 0.5f ) + Vector3.Up * 0.3f, Squeezer );
			if ( !GodotObject.IsInstanceValid( this ) || IsQueuedForDeletion() ) return;
			if ( Rng.Float() < 0.4f ) Sfx.Play( "kraken_squeeze", Victim.GlobalPosition, 0.3f + 0.3f * Ramp, 0.9f + 0.3f * Ramp );
			if ( Victim.IsDead ) return;
		}
		if ( holdLeft <= 0f )
		{
			KrakenFx.Daze( Victim, 0.4f );
			Let();
		}
	}

	/// <summary> Lets go of `c` if something has it (a swat or an eruption breaks the squeeze, rule 2). </summary>
	public static void Release( Creature c ) { if ( Of( c ) is { } s ) s.Let(); }

	public void Let()
	{
		if ( IsQueuedForDeletion() ) return;
		Restore();
		QueueFree();
	}

	void Restore()
	{
		if ( Victim is not null && held.TryGetValue( Victim, out var s ) && s == this ) held.Remove( Victim );
		foreach ( var (m, rest, wrote) in skins )
			if ( GodotObject.IsInstanceValid( m ) && m.Transform.IsEqualApprox( wrote ) ) m.Transform = rest;
		skins.Clear();
		Swell = 1f;
		press = 0f;
	}

	public override void _ExitTree() => Restore();

	/// <summary> Each frame (from the weapon, or itself for Kraken's Wrath): the pressure, the coils, the arm from `from`. </summary>
	public void Hold( Vector3 from, float dt )
	{
		if ( Victim is null || !GodotObject.IsInstanceValid( Victim ) || Victim.IsDead ) { Let(); return; }
		Age += dt;
		var b = Ramp;
		var now = (float)Clock.Now;
		// Wrapped tight at once, tighter as the crush ramps, quivering harder the tighter it gets.
		var quiver = MathF.Sin( now * 38f ) * 0.05f * (0.3f + b);
		press = MathX.Clamp( 0.35f + 0.65f * b + quiver, 0f, 1.1f );
		Swell = 1f + 0.32f * press;
		// Three coils dug in round the waist (narrower as the pressure builds) and one over the back.
		var centre = Victim.GlobalPosition;
		var facing = (Victim.GlobalBasis * Vector3.Forward).Flat().SafeNormal();
		if ( facing == Vector3.Zero ) facing = Vector3.Forward;
		var wrapY = waist * (1f - 0.05f * press);
		var r = waistRadius * (1.05f - 0.2f * press);
		var gap = MathF.Min( 0.14f, (high - low) * 0.1f );
		for ( var i = 0; i < 3; i++ )
		{
			var tilt = new Basis( facing, 0.1f * (i - 1) ) * new Basis( Vector3.Up, i * 1.3f );
			var ri = r * (i == 1 ? 0.96f : 1f);
			coils[i].GlobalTransform = new Transform3D( tilt * Basis.FromScale( new Vector3( ri, ri * 1.1f, ri ) ), centre + Vector3.Up * (wrapY + (i - 1) * gap) );
		}
		// The strap over the back: a loop standing on its edge along the body (front to back), tipped a little.
		var over = MathF.Max( r, (high - wrapY) * 0.7f + 0.1f );
		var across = Vector3.Up.Cross( facing ).SafeNormal();
		var strap = new Basis( across, 0.35f ) * new Basis( facing, across, Vector3.Up );
		coils[3].GlobalTransform = new Transform3D( strap * Basis.FromScale( new Vector3( r * 0.9f, 1f * r, over ) ), centre + Vector3.Up * (wrapY + over * 0.3f) );
		var top = centre + Vector3.Up * (wrapY + 0.1f) - facing * r;
		arm.Curve( from, (from + top) * 0.5f + Vector3.Up * 0.6f, top, selfHeld ? 0.16f : 0.09f, 0.06f, 0.05f );
	}

	/// <summary> A crush-kill: the pop (rule 7: only a crush kill pops, the splash never sets off another). </summary>
	static void Died( Creature c )
	{
		if ( !held.TryGetValue( c, out var s ) || !GodotObject.IsInstanceValid( s ) ) return;
		held.Remove( c );
		var crushKill = Clock.Now - s.LastCrush < 0.6 && !popping;
		if ( crushKill ) Pop( s, c );
		s.QueueFree();
	}

	static void Pop( KrakenSqueeze s, Creature c )
	{
		KrakenFx.Pops++;
		var at = SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up * 0.5f );
		// Bursts at the bulges: gore blasting out between the coils, a ring of it, the arm snapping shut on nothing.
		if ( c.Gibs is { } recipe ) MobBurst.Explode( at, Vector3.Up, recipe, c.Blood, 1.4f, true );
		for ( var i = 0; i < 30; i++ )
		{
			var a = i / 30f * MathF.Tau;
			var flat = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			GooDroplet.Spawn( at + flat * 0.3f + Vector3.Up * ((i % 5) - 2) * 0.12f, flat * Rng.Float( 4f, 8f ) + Vector3.Up * Rng.Float( 0.5f, 3f ), c.Blood, Rng.Float( 0.8f, 1.6f ) );
		}
		Shockwave.Spawn( (Engine.GetMainLoop() as SceneTree)?.CurrentScene, at, KrakenFx.PopRadius, c.Blood );
		Sfx.Play( "kraken_pop", at, 1f, Rng.Float( 0.92f, 1.06f ) );
		PinballPopup.Show( at + Vector3.Up * 0.8f, "POP!", KrakenFx.Sucker, 1.1f );
		var near = KrakenFx.Near( at, KrakenFx.PopRadius );
		// The blast knocks the mobs round it out of the middle (the host throws them; a joiner's puppets follow).
		foreach ( var o in near )
		{
			if ( o == c || !GodotObject.IsInstanceValid( o ) || o.IsDead ) continue;
			var out_ = (o.GlobalPosition - at).Flat().SafeNormal();
			if ( out_ == Vector3.Zero ) out_ = Rng.OnSphere().Flat().SafeNormal();
			if ( KrakenFx.Launchable( o ) ) KrakenFlight.Launch( s.Squeezer, s.weapon, o, out_ * KrakenFx.PopKnock + Vector3.Up * 3.5f );
			else if ( !o.Puppet ) SkillFx.Shove( o, out_ * 0.8f );
		}
		// The splash: damage only, and only from the robot's own machine (the host's copy of a joiner's robot doesn't deal it).
		if ( s.Squeezer is not { IsRemote: false } owner || !GodotObject.IsInstanceValid( owner ) ) return;
		var scale = s.weapon is not null && GodotObject.IsInstanceValid( s.weapon ) ? s.weapon.UpgradeScale : 1f;
		popping = true;
		try
		{
			foreach ( var o in near )
				if ( o != c && GodotObject.IsInstanceValid( o ) && !o.IsDead ) SkillFx.HitPart( o, KrakenFx.PopDamage * scale, at, owner );
		}
		finally { popping = false; }
	}
}

/// <summary>
/// An eruption: the stake lands, the ground glows and cracks in a ring through the fuse, then tentacles corkscrew up out
/// of the sea bed through the mobs in the circle, launching the small and mid ones (a boss or a heavy one is hurt and
/// staggered). Aftershock bursts again a beat later; Kraken's Wrath makes every fifth one a giant whose tentacles grab and
/// crush every mob in its ring (`Wrath`).
/// </summary>
public partial class KrakenEruption : Node3D
{
	PlayerController owner;
	PlayerWeapon weapon;
	Vector3 velocity;
	bool planted, burst, giant, aftershock;
	float age, fuse, radius, damage;
	Node3D stake;
	MeshInstance3D ring;
	StandardMaterial3D ringPaint;
	readonly List<KrakenTentacle> arms = new();
	readonly List<Vector3> roots = new();
	Vector3 ground;
	readonly HashSet<Creature> hit = new();
	Godot.Collections.Array<Rid> stakeExclude;

	public static KrakenEruption Fire( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 velocity, bool giant, float damage, float radius )
	{
		var e = new KrakenEruption { Name = "Kraken Eruption", owner = owner, weapon = weapon, velocity = velocity, giant = giant, damage = damage, radius = radius };
		owner.GetTree().CurrentScene.AddChild( e );
		e.GlobalPosition = from;
		e.stake = new Node3D { Name = "Stake" };
		e.AddChild( e.stake );
		var body = new Node3D { Basis = Basis.FromScale( Vector3.One * 0.03f ) };
		e.stake.AddChild( body );
		KrakenModels.BuildStake( body, 1f );
		KrakenFx.Fired++;
		return e;
	}

	/// <summary> An eruption straight out of the floor at `at` (Aftershock), no stake. </summary>
	static void Again( PlayerWeapon weapon, PlayerController owner, Vector3 at, float damage, float radius )
	{
		var e = new KrakenEruption { Name = "Kraken Aftershock", owner = owner, weapon = weapon, damage = damage, radius = radius, aftershock = true, planted = true };
		owner.GetTree().CurrentScene.AddChild( e );
		e.GlobalPosition = at;
		e.ground = at;
		e.fuse = KrakenFx.EruptFuse * 0.5f;
		e.MakeRing();
	}

	void MakeRing()
	{
		ringPaint = new StandardMaterial3D { AlbedoColor = new Color( KrakenFx.Teal, 0f ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, EmissionEnabled = true, Emission = KrakenFx.Teal, EmissionEnergyMultiplier = 2f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		ring = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.92f, OuterRadius = 1f, Rings = 36, RingSegments = 4 }, MaterialOverride = ringPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
		AddChild( ring );
		ring.GlobalTransform = new Transform3D( Basis.FromScale( new Vector3( radius, 0.2f, radius ) ), ground + Vector3.Up * 0.06f );
	}

	public override void _Process( double delta )
	{
		using var remoteSounds = Sfx.Remote( owner );
		var dt = (float)delta;
		age += dt;
		if ( !GodotObject.IsInstanceValid( owner ) ) { QueueFree(); return; }
		if ( !planted ) { Fly( dt ); return; }
		if ( !burst )
		{
			fuse -= dt;
			// The fuse: the ring glows up and the sand cracks and puffs.
			var f = 1f - MathX.Clamp( fuse / KrakenFx.EruptFuse, 0f, 1f );
			if ( ringPaint is not null ) ringPaint.AlbedoColor = new Color( KrakenFx.Teal, 0.25f + 0.6f * f * (0.7f + 0.3f * MathF.Sin( age * 40f )) );
			if ( Rng.Float() < dt * 30f ) SeaStir.SiltRing( ground + Rng.InSphere( radius * 0.8f ) with { Y = 0f }, 0.2f );
			if ( fuse <= 0f ) Burst();
			return;
		}
		Rise( dt );
		if ( age > 1.8f ) QueueFree();
	}

	void Fly( float dt )
	{
		var from = GlobalPosition;
		velocity += Vector3.Down * KrakenFx.StakeGravity * dt;
		var step = velocity * dt;
		stakeExclude ??= new Godot.Collections.Array<Rid> { owner.GetRid() };
		var tr = Trace.Ray( owner, from, from + step, Layers.World | Layers.Creature, stakeExclude );
		stake.GlobalBasis = new Basis( velocity.SafeNormal(), Vector3.Up.Cross( velocity.SafeNormal() ).SafeNormal() == Vector3.Zero ? Vector3.Right : Vector3.Up.Cross( velocity.SafeNormal() ).SafeNormal(), Vector3.Up ).Orthonormalized();
		if ( Rng.Float() < dt * 25f ) WaterBubble.Create( from, Rng.Float( 0.5f, 1.1f ), 0f, Rng.Float( 0.4f, 0.8f ) );
		if ( tr.Hit || age > 3f )
		{
			// Planted in the floor (or the floor under whatever it hit).
			var at = tr.Hit ? tr.HitPosition : from;
			ground = KrakenFx.Ground( owner, at );
			if ( tr.Hit && tr.Normal.Y > 0.5f && SkillFx.EnemyOf( tr.Node ) is null ) ground = tr.HitPosition;
			GlobalPosition = ground;
			stake.GlobalBasis = new Basis( Vector3.Down, Vector3.Forward, Vector3.Right ).Orthonormalized();
			stake.GlobalPosition = ground + Vector3.Up * 0.12f;
			planted = true;
			fuse = KrakenFx.EruptFuse;
			MakeRing();
			SeaStir.SiltRing( ground, 0.45f );
			Sfx.Play( "anchor_thud", ground, 0.6f, 1.5f );
			return;
		}
		GlobalPosition = from + step;
	}

	void Burst()
	{
		burst = true;
		age = 0f;
		if ( stake is not null ) stake.Visible = false;
		KrakenFx.Eruptions++;
		if ( aftershock ) KrakenFx.Aftershocks++;
		if ( giant ) KrakenFx.Wraths++;
		// The tentacles: three round the ring (one giant in the middle for Kraken's Wrath, with one more for each mob it grabs), from the sea bed.
		var count = giant ? 1 : aftershock ? 2 : 3;
		var spin = Rng.Float( 0f, MathF.Tau );
		for ( var i = 0; i < count; i++ )
		{
			var a = spin + i / (float)count * MathF.Tau;
			roots.Add( giant ? ground : ground + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * radius * 0.45f );
			arms.Add( KrakenTentacle.Make( this ) );
		}
		Sfx.Play( "kraken_erupt", ground, giant ? 1f : aftershock ? 0.55f : 0.85f, giant ? 0.75f : Rng.Float( 0.95f, 1.08f ) );
		Shockwave.Spawn( GetTree().CurrentScene, ground + Vector3.Up * 0.2f, radius, KrakenFx.Teal );
		SeaStir.Blast( ground, giant ? 1f : 0.5f );
		for ( var i = 0; i < (giant ? 50 : 24); i++ )
		{
			var a = i / (giant ? 50f : 24f) * MathF.Tau;
			var flat = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			GooDroplet.Spawn( ground + flat * radius * 0.4f + Vector3.Up * 0.1f, flat * Rng.Float( 2f, 5f ) + Vector3.Up * Rng.Float( 3f, 7f ), new Color( 0.76f, 0.68f, 0.5f ), Rng.Float( 0.6f, 1.4f ) );
		}
		if ( owner.GetNodeOrNull<CameraJuice>( "CameraJuice" ) is { } juice && !owner.IsRemote )
			juice.Shake( MathX.Clamp( (giant ? 0.8f : 0.45f) - owner.GlobalPosition.DistanceTo( ground ) * 0.02f, 0.08f, 0.8f ) );
		if ( giant ) Wrath(); else Strike();
		if ( !aftershock && Skills.Rank( owner, SkillId.Aftershock ) is var after && after > 0 )
		{
			var at = ground;
			var dmg = damage / (giant ? KrakenFx.WrathScale( Skills.Rank( owner, SkillId.KrakensWrath ) ) : 1f) * (KrakenFx.AftershockShare + KrakenFx.AftershockPer * after);
			var r = giant ? radius / KrakenFx.WrathRadius : radius;   // rule 6: the giant's aftershock is normal sized
			var tree = GetTree();
			var w = weapon;
			var o = owner;
			tree.CreateTimer( KrakenFx.AftershockDelay + (giant ? KrakenFx.WrathHold : 0f) ).Timeout += () => { if ( GodotObject.IsInstanceValid( o ) ) Again( w, o, at, dmg, r ); };
		}
		if ( ring is not null ) ring.Visible = giant;
	}

	/// <summary> The burst lands on everything in the circle: damage, then a launch (or a stagger for the big ones). </summary>
	void Strike()
	{
		// `damage` already carries the gun's upgrades (FireStake's ShotScale).
		foreach ( var c in KrakenFx.Near( ground + Vector3.Up * 0.6f, radius ) )
		{
			if ( !hit.Add( c ) ) continue;
			var wasSqueezed = KrakenSqueeze.Of( c ) is not null;
			var wasFlying = KrakenFlight.Airborne( c );
			SkillFx.HitPart( c, damage, ground, owner );
			if ( c.IsDead ) { weapon?.MarkKill(); continue; }
			weapon?.MarkHit();
			if ( KrakenFx.Launchable( c ) )
			{
				var out_ = (c.GlobalPosition - ground).Flat().SafeNormal();
				var up = aftershock ? KrakenFx.AftershockHop + (wasFlying ? 3f : 0f) : KrakenFx.LaunchSpeed * (wasSqueezed ? KrakenFx.EruptBreakLift : 1f) * (giant ? 1.25f : 1f);
				var v = Vector3.Up * up + out_ * (giant ? 2.5f : 1.2f);
				KrakenFlight.Launch( owner, weapon, c, v );
			}
			else KrakenFx.Stagger( c, 0.6f );
		}
	}

	/// <summary>
	/// Kraken's Wrath (user's ask, #54): a tentacle out of the sea bed beside each mob in the ring grabs it and crushes it
	/// for `WrathHold` (the giant's damage in all; a crush kill pops and knocks the rest out). Bosses and heavy mobs are hit
	/// and staggered instead. Runs on every machine like the rest of the eruption: the robot's own machine deals the damage.
	/// </summary>
	void Wrath()
	{
		var grabbed = 0;
		foreach ( var c in KrakenFx.Near( ground + Vector3.Up * 0.6f, radius ) )
		{
			if ( !hit.Add( c ) ) continue;
			if ( !KrakenFx.Launchable( c ) )
			{
				SkillFx.HitPart( c, damage * 0.5f, ground, owner );
				if ( c.IsDead ) { weapon?.MarkKill(); continue; }
				weapon?.MarkHit();
				KrakenFx.Stagger( c, 0.8f );
				continue;
			}
			if ( grabbed >= KrakenFx.WrathGrabMax || KrakenFlight.Airborne( c ) || c.Grabbed ) continue;
			KrakenSqueeze.Release( c );
			var side = (c.GlobalPosition - ground).Flat().SafeNormal();
			if ( side == Vector3.Zero ) side = Rng.OnSphere().Flat().SafeNormal();
			var rootAt = KrakenFx.Ground( owner, c.GlobalPosition + side * 0.9f );
			if ( KrakenSqueeze.GrabFor( weapon, owner, c, rootAt, KrakenFx.WrathHold, damage ) is not null )
			{
				grabbed++;
				weapon?.MarkHit();
			}
		}
	}

	/// <summary> The tentacles corkscrew up, flail, and sink back. </summary>
	void Rise( float dt )
	{
		var t = age;
		var height = giant ? 7f : aftershock ? 1.6f : 2.6f;
		var up = t < 0.22f ? t / 0.22f : t < 0.9f ? 1f : MathX.Clamp( 1f - (t - 0.9f) / 0.6f, 0f, 1f );
		up = up * up * (3f - 2f * up);
		for ( var i = 0; i < arms.Count; i++ )
		{
			var root = roots[i];
			var tip = root + Vector3.Up * height * up;
			var twist = t * 9f + i * 2.1f;
			var bow = root + Vector3.Up * height * up * 0.55f + new Vector3( MathF.Cos( twist ), 0f, MathF.Sin( twist ) ) * (giant ? 1.4f : 0.5f) * up;
			tip += new Vector3( MathF.Sin( t * 7f + i ), 0f, MathF.Cos( t * 6f + i ) ) * (giant ? 1.2f : 0.4f) * MathF.Sin( MathF.Min( 1f, t / 0.9f ) * MathF.PI );
			if ( up < 0.02f ) arms[i].Hide();
			else arms[i].Curve( root + Vector3.Down * 0.3f, bow, tip, giant ? 0.75f : 0.2f, giant ? 0.18f : 0.05f, giant ? 0.3f : 0.12f );
		}
	}
}

/// <summary>
/// Call of the Deep (the Abyss capstone): a ring glows on the sea bed where you aimed, a giant tentacle rises out of it,
/// rears back and crashes down across the spot: big damage in `CallRadius`, the small mobs thrown, a boss staggered (the
/// shared boss stagger cooldown, rule 5).
/// </summary>
public partial class KrakenCall : Node3D
{
	PlayerController owner;
	PlayerWeapon weapon;
	Vector3 ground, facing;
	float age, damage, waited;
	bool struck, waiting;
	KrakenTentacle arm;
	MeshInstance3D ring;
	StandardMaterial3D paint;
	const float Rise = 0.6f, Rear = 0.35f, Fall = 0.18f, Linger = 0.9f;

	/// <summary> True while a vault's call is reared and waiting for the robot to land (user's ask, #54). </summary>
	public bool Waiting => waiting && !struck;

	/// <summary> `follow`: it rises with a Tentacle Vault, follows the robot (`Track`) and crashes down where it lands (`Land`). </summary>
	public static KrakenCall Summon( PlayerController owner, PlayerWeapon weapon, Vector3 at, Vector3 facing, float damage, bool follow = false )
	{
		var k = new KrakenCall { Name = "Kraken Call", owner = owner, weapon = weapon, ground = at, facing = facing == Vector3.Zero ? Vector3.Forward : facing, damage = damage, waiting = follow };
		owner.GetTree().CurrentScene.AddChild( k );
		k.GlobalPosition = at;
		k.arm = KrakenTentacle.Make( k, "Call Arm" );
		k.paint = new StandardMaterial3D { AlbedoColor = new Color( KrakenFx.Purple, 0.3f ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		k.ring = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.92f, OuterRadius = 1f, Rings = 40, RingSegments = 4 }, MaterialOverride = k.paint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
		k.AddChild( k.ring );
		k.ring.GlobalTransform = new Transform3D( Basis.FromScale( new Vector3( KrakenFx.CallRadius, 0.2f, KrakenFx.CallRadius ) ), at + Vector3.Up * 0.06f );
		KrakenFx.Calls++;
		Sfx.Play( "kraken_erupt", at, 1f, 0.55f );
		SeaStir.Blast( at, 0.6f );
		return k;
	}

	/// <summary> Follows the vaulting robot: the ring and the reared tentacle move with it. </summary>
	public void Track( Vector3 at, Vector3 facing )
	{
		if ( !Waiting ) return;
		ground = at;
		if ( facing != Vector3.Zero ) this.facing = facing;
		PlaceRing();
	}

	/// <summary> The robot landed: the tentacle crashes down here (enhancing Crash Landing). </summary>
	public void Land( Vector3 at )
	{
		if ( !Waiting ) return;
		ground = at;
		waiting = false;
		age = MathF.Max( age, Rise + Rear );
		PlaceRing();
	}

	void PlaceRing()
	{
		GlobalPosition = ground;
		if ( ring is not null ) ring.GlobalTransform = new Transform3D( Basis.FromScale( new Vector3( KrakenFx.CallRadius, 0.2f, KrakenFx.CallRadius ) ), ground + Vector3.Up * 0.06f );
	}

	public override void _Process( double delta )
	{
		// Runs on every machine (like an eruption): the robot's own machine deals the damage, the host throws the mobs.
		using var remoteSounds = Sfx.Remote( owner );
		if ( !GodotObject.IsInstanceValid( owner ) ) { QueueFree(); return; }
		age += (float)delta;
		if ( waiting )
		{
			waited += (float)delta;
			if ( waited > 6f ) waiting = false;   // never landed (fell off somewhere): crash down where it is
			else age = MathF.Min( age, Rise + Rear - 0.001f );
		}
		var root = ground - facing * KrakenFx.CallRadius * 0.9f;   // it rises at the back of the ring and comes down across it
		var height = 9f;
		Vector3 bow, tip;
		if ( age < Rise )
		{
			var u = age / Rise;
			u = u * u * (3f - 2f * u);
			tip = root + Vector3.Up * height * u + facing * MathF.Sin( age * 9f ) * 0.4f;
			bow = root + Vector3.Up * height * u * 0.55f - facing * 0.8f * u;
		}
		else if ( age < Rise + Rear )
		{
			var u = (age - Rise) / Rear;
			tip = root + Vector3.Up * height - facing * 2.5f * u;
			bow = root + Vector3.Up * height * 0.55f - facing * 1.2f;
		}
		else if ( age < Rise + Rear + Fall )
		{
			var u = (age - Rise - Rear) / Fall;
			var a = MathF.PI * 0.5f * u * u;
			var reach = KrakenFx.CallRadius * 1.9f;
			tip = root + Vector3.Up * height * MathF.Cos( a ) * 0.9f + facing * (reach * MathF.Sin( a ) - 2.5f * (1f - u));
			bow = root + Vector3.Up * height * 0.5f * (1f - u * 0.6f) + facing * reach * 0.3f * u;
		}
		else
		{
			if ( !struck ) Strike();
			var u = MathX.Clamp( (age - Rise - Rear - Fall) / Linger, 0f, 1f );
			tip = root + facing * KrakenFx.CallRadius * 1.9f + Vector3.Down * 1.5f * u;
			bow = root + Vector3.Up * (1.5f - 1.8f * u) + facing * KrakenFx.CallRadius * 0.7f;
			if ( u >= 1f ) { QueueFree(); return; }
		}
		paint.AlbedoColor = new Color( KrakenFx.Purple, struck ? 0.4f * (1f - MathX.Clamp( age - Rise - Rear - Fall, 0f, 1f )) : 0.3f + 0.3f * MathF.Sin( age * 20f ) );
		arm.Curve( root + Vector3.Down * 0.6f, bow, tip, 1.1f, 0.28f, 0.25f );
	}

	void Strike()
	{
		struck = true;
		var scale = 1f;
		Creature boss = null;
		foreach ( var c in KrakenFx.Near( ground + Vector3.Up * 0.6f, KrakenFx.CallRadius ) )
		{
			SkillFx.HitPart( c, damage * scale, ground, owner );
			if ( c.IsDead ) { weapon?.MarkKill(); continue; }
			weapon?.MarkHit();
			var out_ = (c.GlobalPosition - ground).Flat().SafeNormal();
			if ( KrakenFx.Launchable( c ) ) KrakenFlight.Launch( owner, weapon, c, Vector3.Up * 6f + (out_ + facing).SafeNormal() * 4f );
			else if ( boss is null ) boss = c;
			else KrakenFx.Stagger( c, 0.6f );
		}
		if ( boss is not null ) KrakenFx.Stagger( boss, 1f );
		Shockwave.Spawn( GetTree().CurrentScene, ground + Vector3.Up * 0.2f, KrakenFx.CallRadius * 1.2f, KrakenFx.Purple );
		SeaStir.Blast( ground, 1f );
		Sfx.Play( "anchor_slam", ground, 1f, 0.6f );
		Sfx.Play( "kraken_erupt", ground, 1f, 0.7f );
		for ( var i = 0; i < 40; i++ )
		{
			var a = i / 40f * MathF.Tau;
			var flat = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			GooDroplet.Spawn( ground + flat * 0.6f + Vector3.Up * 0.1f, flat * Rng.Float( 3f, 7f ) + Vector3.Up * Rng.Float( 2f, 6f ), new Color( 0.76f, 0.68f, 0.5f ), Rng.Float( 0.8f, 1.6f ) );
		}
		if ( owner.GetNodeOrNull<CameraJuice>( "CameraJuice" ) is { } juice && !owner.IsRemote )
			juice.Shake( MathX.Clamp( 0.9f - owner.GlobalPosition.DistanceTo( ground ) * 0.02f, 0.2f, 0.9f ) );
	}
}
