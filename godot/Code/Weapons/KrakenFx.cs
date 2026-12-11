using Godot;

/// <summary>
/// The Kraken-Bot's numbers (issue #52) and the rules its kit shares: who can be launched (small and mid mobs, never a
/// boss or a heavy one), the boss stagger every move shares (one cooldown per boss, so a full build can't stun-lock
/// one, rule 3) and the cap on stacked damage bonuses (rule 4).
/// </summary>
public static class KrakenFx
{
	// ---- Octopus Gun: Swat (left click) ----
	// ---- Grip (left hold, user's ask 12/5; replaced the Swat): auto aimed at the mob nearest the crosshair within
	// `GripCone` and `GripRange`, held `GripLift` up while the power bar runs 0 to 1 and back (`GripCycle` s each way),
	// slammed down on letting go for `GripMin` (green) to `GripMax` (red). ----
	public const float GripRange = 12f, GripCone = 22f, GripReachSpeed = 45f, GripLift = 1.3f, GripRaise = 3.4f /* more lift as the bar fills to red (user's ask; 12/6 was 2.4) */, GripCycle = 0.9f, GripMaxHold = 5f;
	public const float GripMin = 30f, GripMax = 130f, GripRed = 0.85f, GripSlamSpeed = 18f, GripCooldown = 0.35f, GripRetry = 0.15f, GripBack = 0.2f, SlamSkid = 1.5f;
	public const float SpikeScale = 1.5f;
	public const float HeavyArmPer = 0.09f, LongReachPer = 1.5f;
	// Knocked or spiked mobs bowl over what they hit.
	public const float BowlDamage = 25f, BowlRadius = 1.15f, BowlStun = 0.8f, BowlSelf = 0.4f, BowlingAlleyPer = 0.2f, BowlingKnockPer = 0.15f;
	public const float Gravity = 10f, Drag = 0.3f, FlightMax = 4f, LandStun = 0.5f, SlamSpeed = 8f;
	// ---- Octopus Gun: Eruption (right click tap) ----
	public const float EruptDamage = 45f, EruptRadius = 3f, EruptFuse = 0.4f, LaunchSpeed = 6f, StakeSpeed = 17f, StakeGravity = 9f, StakeRange = 30f;
	public const int Stakes = 3;
	public const float StakeReload = 1.8f, DeepRootsPer = 0.5f;
	public const float AftershockDelay = 0.6f, AftershockShare = 0.1f, AftershockPer = 0.1f, AftershockHop = 3f;
	public const float HeavyStakesPer = 0.08f;
	// ---- Squeezin' (Brawler capstone, user's ask: replaces Kraken's Wrath; nothing is squeezed before it; 12/4: no
	// more holding right click): an eruption's tentacles wrap every mob in its circle that can be thrown (the Whiplash's
	// list), hold it still and crush it for `SqueezeHold` (longer a rank), then erupt and throw whatever lives (12/4) ----
	public const float SqueezinFling = 2f, SqueezeOut = 0.7f;
	public const float SqueezeHold = 1.5f, SqueezeHoldPer = 0.5f, SqueezeTick = 0.25f;
	public const float CrushMin = 15f, CrushMax = 45f, /* +5 each (12/5, was 10 to 40) */ CrushPer = 0.15f, PopDamage = 40f, PopRadius = 3f, PopKnock = 7f, EruptBreakLift = 1.3f;
	// ---- Anchor Flail (slot 2) ----
	// The swing's hit box (user's ask, #54): the outer half of the chain and a diamond round the anchor head out to its flukes.
	public const float SwingHeadLong = 1.05f, SwingHeadWide = 1.15f, SwingHeadTall = 1.2f, SwingBelow = 1.8f, SwingChainRadius = 0.9f, SwingFollow = 0.2f, SwingBoxBase = 1.15f, LongChainSwingPer = 0.03f, LongChainReachPer = 0.2f;
	public const float SwingDamage = 90f /* user's ask 12/10 (87, 83, 75, 73, 70 before) */, SwingReach = 3.4f, SwingArc = 100f, SwingCooldown = 1.44f, SwingWindUp = 0.288f, SwingStrike = 0.211f, /* 4% faster (12/10; 1.5, 0.3, 0.22 before) */ SwingKnock = 4.5f /* 12/6: was 7, mobs back in the fight sooner */, SwingKnockUp = 2.5f /* was 3.5 */, SwingMoveScale = 0.85f /* 12/6: a touch slower while swinging */;
	public const float CastDamage = 50f, CastBackDamage = 30f, CastRange = 12f, CastOut = 30f, CastBack = 22f, CastThud = 0.15f, CastCooldown = 1.6f, CastRadius = 1f;
	public const float IronWeightPer = 0.11f /* +1% a rank (12/8, was 10%) */, LongChainPer = 1f, BroadsidePer = 4f, BroadsideKnockPer = 0.02f, QuickHaulPer = 0.05f;   // 12/4: smaller ranks
	public const float BarnaclePer = 7f /* a rank (12/10, was 6) */, BarnacleTime = 3f, BarnacleTimePer = 0.5f /* 12/8: the bleed lasts 0.5 s longer a rank */;
	public static float BarnacleTimeAt( int rank ) => BarnacleTime + BarnacleTimePer * Math.Max( 0, rank - 1 );
	/// <summary> Undertow: the share of the cast's pull a hit enemy is dragged back with, full at 5 points (it used to cap at 3, so points 4 and 5 did nothing). </summary>
	public static float UndertowPull( int n ) => MathF.Min( 1f, 0.35f + 0.13f * n );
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
		Brass = new( 0.86f, 0.66f, 0.3f ), Teal = new( 0.2f, 0.95f, 0.85f ), Iron = new( 0.28f, 0.27f, 0.3f ), BarnacleColour = new( 0.82f, 0.8f, 0.72f ),
		Rust = new( 0.6f, 0.3f, 0.12f ), RustDark = new( 0.4f, 0.18f, 0.08f );

	/// <summary> Tests: how often each thing happened. </summary>
	public static int Grips, Grabs, Slams, Bowled, Fired, Eruptions, Launched, Aftershocks, Flung, Squeezes, Pops, Swings, SwingHits, Casts, CastHits, Sinks, Vaults, Crashes, Calls, BossStaggers, BossStaggerRefused;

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
		// The body's size for the sweep (most of its parts inside it), no deeper than the centre is off its own feet.
		var reach = 0f;
		foreach ( var p in CreaturePart.All ) if ( GodotObject.IsInstanceValid( p ) && p.Creature == c ) reach = MathF.Max( reach, p.GlobalPosition.DistanceTo( c.GlobalPosition + f.centreOffset ) );
		f.body = MathX.Clamp( reach * 0.6f, 0.25f, MathF.Max( 0.25f, MathF.Min( 1f, f.centreOffset.Y - 0.05f ) ) );
		f.sphere = new SphereShape3D { Radius = f.body };
		f.spin = Rng.OnSphere() * MathX.Clamp( v.Length() * 0.7f, 3f, 12f );
		active[c] = f;
		c.GetTree().CurrentScene.AddChild( f );
		KrakenFx.Launched++;
		return f;
	}

	Vector3 Centre => Victim.GlobalPosition + centreOffset;
	/// <summary> Flights hit the world and the rocks and plants (rocks are on the plant layer; playtest: the anchor batted mobs into walls). </summary>
	const uint Solid = Layers.World | Layers.Plant;
	float body = 0.35f;
	SphereShape3D sphere;
	/// <summary> Tests: the body radius of the last flight's sweep. </summary>
	public float Body => body;

	float smash;
	Action<bool> smashed;
	/// <summary> Tests: slams that killed on the floor, and how high above it the last one burst (m). </summary>
	public static int SmashKills;
	/// <summary> Tests: landings lifted out of a rock. </summary>
	public static int Unrocked;
	public static float LastSmashHeight;

	/// <summary> A killing grip slam: the blow lands when it hits the floor (then `then` hears whether it died). </summary>
	public void Smash( float damage, Action<bool> then ) { smash = damage; smashed = then; }

	void LandSmash()
	{
		if ( smash <= 0f || !GodotObject.IsInstanceValid( Victim ) || Victim.IsDead ) return;
		var hurt = smash;
		smash = 0f;
		var at = Centre;
		LastSmashHeight = at.Y - KrakenFx.Ground( Victim, at ).Y;
		SkillFx.HitPart( Victim, hurt, at, owner );
		Fx.ImpactFlesh( at, Vector3.Up, new Color( 0.9f, 0.3f, 0.2f ) );
		Fx.ImpactWorld( at, Vector3.Up );
		SeaStir.SiltRing( at, 0.8f );
		Sfx.Play( "dive_impact", at, 0.9f, Rng.Float( 0.85f, 1f ) );
		smashed?.Invoke( Victim.IsDead );
	}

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
		// The body swept as a ball (a ray let the far side of a big mob into a wall); one already touching something
		// (launched off the floor) falls back to the ray.
		var tr = Trace.Shape( Victim, sphere, from, from + step, Solid, exclude );
		var swept = tr.Hit && !tr.StartedSolid;
		if ( !swept ) tr = Trace.Ray( Victim, from, from + step + step.SafeNormal() * 0.35f, Solid, exclude );
		if ( !tr.Hit ) Victim.GlobalPosition += step;
		else
		{
			Victim.GlobalPosition = (swept ? tr.EndPosition + tr.Normal * 0.05f : tr.HitPosition + tr.Normal * MathF.Max( 0.35f, body )) - centreOffset;
			LandSmash();
			if ( !Alive() ) return;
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
		if ( Alive() ) LandSmash();
		if ( Alive() )
		{
			// A swimmer (an eel, a six-pack) comes to rest a little up off the floor, not in the sand (playtest: they sank
			// into it, one under the map).
			var floor = KrakenFx.Ground( Victim, Centre );
			Victim.GlobalPosition = floor + Vector3.Up * Victim.LandLift;
			// Never left inside a rock (they are on the plant layer, under the World floor ray): out over its top.
			var outside = Sculpt.OutOfRock( Centre ) - centreOffset;
			if ( outside.DistanceSquaredTo( Victim.GlobalPosition ) > 0.0001f ) { Victim.GlobalPosition = outside; Unrocked++; }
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
/// Squeezin' (the Brawler capstone; user's ask 12/4: no more holding right click): an eruption's tentacles come up out
/// of the sea bed and each one coils round a mob in its circle that can be thrown, turn against turn with no gaps, round
/// the middle of the body (over the back and under the belly of a long, lying one like a shark; round the waist of a
/// standing one), leaving the head and tail free. Those swell up like balloons with the pressure and the middle is
/// pinched thin, more as the crush ramps. The mob is held still for `SqueezeHold`, crushed, then the arm erupts and throws it; a
/// mob the crush kills pops (`Pop`), splashing the ones round it and knocking them out of the middle; only a crush kill
/// pops, never the splash (rule 7). Drawn on every machine that runs the eruption.
/// </summary>
public partial class KrakenSqueeze : Node3D
{
	static readonly Dictionary<Creature, KrakenSqueeze> held = new();
	public Creature Victim { get; private set; }
	public PlayerController Squeezer { get; private set; }
	PlayerWeapon weapon;
	public float Age { get; private set; }
	public double LastCrush = -9;
	/// <summary> How swollen the free ends are now (1 at rest; the balloon). </summary>
	public float Swell { get; private set; } = 1f;
	/// <summary> The pressure now, 0 to 1 (with the quiver). </summary>
	float press;
	int rank = 1;
	float crushTick, hold, outAge = -1f;
	Vector3 middle, root;
	Transform3D pin;   // where the mob is held (it can't swim off while wrapped, user's ask 12/4)
	// The mob's meshes, deformed after the mob has posed itself (its body is drawn by a rig that copies only its rotation,
	// so scaling the mob itself shows nothing). `Base` is the mesh's own pose, `Wrote` what was last written over it,
	// `Mid` the middle of its mesh in its own space.
	readonly List<(MeshInstance3D Mesh, Transform3D Base, Transform3D Wrote, Vector3 Mid)> skins = new();
	KrakenTentacle arm;
	Vector3[] path, inward;
	// The wrap, measured once in the mob's own frame: the axis it goes round (along a lying body, up a standing one),
	// the middle of the band, the body's radius there, the band's half length and the coil's thickness.
	Vector3 axisLocal = Vector3.Up, centreLocal;
	bool lying;
	float radius = 0.4f, halfBand = 0.3f, thick = 0.1f, turns = 3f;
	const int Rise = 8;
	int rise = Rise;
	/// <summary> The Grip (the Octopus Gun's left hold): wrapped from the gun's mouth (`From`), held where the gun says, never crushed. </summary>
	public bool Gripping { get; private set; }
	public Vector3 From;
	static bool popping;

	public static KrakenSqueeze Of( Creature c ) => c is not null && held.TryGetValue( c, out var s ) && GodotObject.IsInstanceValid( s ) ? s : null;
	public float Ramp => MathX.Clamp( Age / MathF.Max( 0.1f, hold ), 0f, 1f );   // full by the end of the hold
	/// <summary> The wrap goes round a lying body's length (over the back and under the belly), else round the waist. </summary>
	public bool Lying => lying;
	/// <summary> Tests: how many mobs this robot's tentacles hold now. </summary>
	public static int HeldBy( PlayerController owner ) => held.Values.Count( s => GodotObject.IsInstanceValid( s ) && !s.IsQueuedForDeletion() && s.Squeezer == owner );

	static KrakenSqueeze() => Creature.AnyKilled += Died;

	/// <summary>
	/// Squeezin' (user's ask 12/4: no more holding right click): an eruption's tentacle comes up out of the sea bed by
	/// the mob at `middle`'s circle and coils round its middle. `rank` is the skill's.
	/// </summary>
	public static KrakenSqueeze Grab( PlayerWeapon weapon, PlayerController owner, Creature c, Vector3 middle, int rank = 1 )
	{
		if ( c is null || !GodotObject.IsInstanceValid( c ) || c.IsDead || Of( c ) is not null || KrakenFlight.Airborne( c ) || !KrakenFx.Launchable( c ) ) return null;
		if ( c.Grabbed ) return null;   // on someone's harpoon line
		if ( c is FishSwarm ) return null;   // a school can't be wrapped (12/4): the eruption still throws it
		var s = new KrakenSqueeze { Name = "Kraken Squeeze", Victim = c, Squeezer = owner, weapon = weapon, ProcessPriority = 100, middle = middle, rank = Math.Max( 1, rank ) };   // after the mob poses itself
		s.hold = KrakenFx.SqueezeHold + KrakenFx.SqueezeHoldPer * (s.rank - 1);
		held[c] = s;
		s.pin = c.GlobalTransform;
		owner.GetTree().CurrentScene.AddChild( s );
		s.Measure();
		// Out of the sand on the side facing the eruption's middle (where the stake went in).
		var side = (middle - c.GlobalPosition).Flat().SafeNormal();
		if ( side == Vector3.Zero ) side = Rng.OnSphere().Flat().SafeNormal();
		s.root = KrakenFx.Ground( owner, c.GlobalPosition + side * (s.radius + s.thick * 2f) );
		var coil = Math.Clamp( (int)MathF.Ceiling( s.turns * 14f ), 24, 84 );
		s.arm = KrakenTentacle.Make( s, "Squeeze Arm", Rise + coil );
		s.path = new Vector3[s.arm.Pieces + 1];
		s.inward = new Vector3[s.arm.Pieces];
		KrakenFx.Squeezes++;
		Sfx.Play( "kraken_squeeze", c.GlobalPosition, 0.8f, Rng.Float( 0.95f, 1.05f ) );
		SeaStir.SiltRing( s.root, 0.25f );
		return s;
	}

	/// <summary>
	/// The Grip (user's ask 12/5): the gun's tentacle has reached `c` and coils round it like the squeeze, but from the
	/// gun's mouth and with no crush or swelling; the gun moves it (`HoldAt`) and lets go (`Let`). Null if it can't be held.
	/// </summary>
	public static KrakenSqueeze Hold( PlayerWeapon weapon, PlayerController owner, Creature c )
	{
		if ( c is null || !GodotObject.IsInstanceValid( c ) || c.IsDead || Of( c ) is not null || KrakenFlight.Airborne( c ) || !KrakenFx.Launchable( c ) ) return null;
		if ( c.Grabbed || c is FishSwarm ) return null;
		var s = new KrakenSqueeze { Name = "Kraken Grip", Victim = c, Squeezer = owner, weapon = weapon, ProcessPriority = 100, Gripping = true, rise = 16 };
		s.hold = float.MaxValue;
		s.middle = c.GlobalPosition;
		held[c] = s;
		s.pin = c.GlobalTransform;
		if ( !c.Puppet ) { c.Grabbed = true; c.Pull( Vector3.Zero ); }
		owner.GetTree().CurrentScene.AddChild( s );
		s.Measure();
		s.From = s.root = owner.GlobalPosition + Vector3.Up;
		var coil = Math.Clamp( (int)MathF.Ceiling( s.turns * 14f ), 24, 84 );
		s.arm = KrakenTentacle.Make( s, "Grip Arm", s.rise + coil );
		s.path = new Vector3[s.arm.Pieces + 1];
		s.inward = new Vector3[s.arm.Pieces];
		return s;
	}

	/// <summary> The Grip: where the held mob's feet go now (its turn is kept). </summary>
	public void HoldAt( Vector3 feet ) => pin = new Transform3D( pin.Basis, feet );

	/// <summary>
	/// The body's shape from its meshes, in its own frame: which way it lies, where its middle is, how thick it is there.
	/// A long, low body (a shark, a fish, a ray) is wrapped round its length over the back and under the belly; a tall
	/// one (a mermaid, a shrimp standing up) round the waist. The head and the tail stay out of the wrap.
	/// </summary>
	void Measure()
	{
		var frame = Victim.GlobalTransform.Orthonormalized().AffineInverse();
		var points = new List<Vector3>();
		var seen = new HashSet<MeshInstance3D>();
		foreach ( var p in CreaturePart.All )
		{
			if ( p.Creature != Victim || !GodotObject.IsInstanceValid( p ) ) continue;
			points.Add( frame * p.GlobalPosition );
			foreach ( var n in p.FindChildren( "*", "MeshInstance3D", true, false ) )
			{
				if ( n is not MeshInstance3D m || !seen.Add( m ) || skins.Count >= 64 || m.Mesh is null ) continue;
				var box = m.GetAabb();
				skins.Add( (m, m.Transform, default, box.GetCenter()) );
				var g = m.GlobalTransform;
				for ( var k = 0; k < 8; k++ ) points.Add( frame * (g * box.GetEndpoint( k )) );
			}
		}
		if ( points.Count == 0 ) points.Add( Vector3.Up * 0.4f );
		var lo = points[0];
		var hi = points[0];
		foreach ( var q in points ) { lo = lo.Min( q ); hi = hi.Max( q ); }
		var size = hi - lo;
		// Standing up when it is clearly taller than it is long; else round its longer flat side.
		lying = size.Y < MathF.Max( size.X, size.Z ) * 1.15f;
		axisLocal = !lying ? Vector3.Up : size.Z >= size.X ? Vector3.Back : Vector3.Right;
		var length = size.Dot( axisLocal.Abs() );
		var mid = (lo + hi) * 0.5f;
		// The middle of the band: the waist of a standing body (a bit under halfway), the middle of a lying one.
		var along = lying ? mid.Dot( axisLocal ) : MathX.Lerp( lo.Y, hi.Y, 0.45f );
		halfBand = MathX.Clamp( length * 0.2f, 0.18f, 0.9f );
		// Round the band: the body's middle across the axis and its radius, from the points inside the band.
		var across = Vector3.Zero;
		var count = 0;
		foreach ( var q in points )
			if ( MathF.Abs( q.Dot( axisLocal ) - along ) <= halfBand * 1.2f ) { across += q - axisLocal * q.Dot( axisLocal ); count++; }
		across = count > 0 ? across / count : mid - axisLocal * mid.Dot( axisLocal );
		centreLocal = across + axisLocal * along;
		var reach = 0f;
		foreach ( var q in points )
		{
			if ( MathF.Abs( q.Dot( axisLocal ) - along ) > halfBand * 1.2f ) continue;
			var off = q - centreLocal;
			reach = MathF.Max( reach, (off - axisLocal * off.Dot( axisLocal )).Length() );
		}
		if ( reach <= 0f ) reach = MathF.Max( size.X, MathF.Max( size.Y, size.Z ) ) * 0.3f;
		// Box corners stand out past a round body: about three quarters of the way to the farthest one.
		radius = MathX.Clamp( reach * 0.78f, 0.18f, 1.3f );
		// The coils touch with a little overlap so there are no gaps (user's ask): thickness from the band and turns.
		thick = MathX.Clamp( halfBand * 2f / 6.5f, 0.06f, 0.2f );
		turns = halfBand * 2f / (thick * 2f * 0.82f);
	}

	public override void _Process( double delta )
	{
		if ( IsQueuedForDeletion() ) return;
		var dt = (float)delta;
		if ( outAge >= 0f ) { Erupting( dt ); return; }
		if ( Victim is null || !GodotObject.IsInstanceValid( Victim ) || Victim.IsDead ) { Let(); return; }
		Age += dt;
		if ( Gripping )
		{
			if ( !Victim.Puppet ) Victim.GlobalTransform = pin;
			root = From;
			press = 0f;
			Coil( Mathf.SmoothStep( 0f, 1f, Age / 0.2f ) );
			return;
		}
		// Held where it was grabbed: its brain is dazed, and this stops anything else walking it off.
		if ( !Victim.Puppet ) Victim.GlobalTransform = pin;
		var b = Ramp;
		// Wrapped tight at once, tighter as the crush ramps, quivering harder the tighter it gets.
		var quiver = MathF.Sin( (float)Clock.Now * 38f ) * 0.05f * (0.3f + b);
		var wrapped = Mathf.SmoothStep( 0f, 1f, Age / 0.35f );
		press = MathX.Clamp( (0.35f + 0.65f * b + quiver) * wrapped, 0f, 1.1f );
		Swell = 1f + 0.5f * press;
		Coil( wrapped );
		Deform();
		Crush( dt );
		if ( Age >= hold && !IsQueuedForDeletion() ) Erupt();
	}

	/// <summary> The wrap's frame now: the axis, two directions round it (the first over the back), the band's middle. </summary>
	(Vector3 Axis, Vector3 Over, Vector3 Side, Vector3 Centre) Frame()
	{
		var t = Victim.GlobalTransform.Orthonormalized();
		var axis = (t.Basis * axisLocal).SafeNormal();
		var over = (Vector3.Up - axis * axis.Dot( Vector3.Up )).SafeNormal();
		if ( over == Vector3.Zero ) over = (t.Basis * Vector3.Forward).SafeNormal();
		return (axis, over, axis.Cross( over ).SafeNormal(), t * centreLocal);
	}

	/// <summary>
	/// The tentacle: up out of the sand, under the belly to the band's near end, then coiled round and round along the
	/// band to the far end, each turn against the last. `wrapped` (0 to 1) is how far round it has got.
	/// </summary>
	void Coil( float wrapped )
	{
		var (axis, over, side, centre) = Frame();
		var r = radius * (1f - 0.16f * press) + thick * 0.7f;
		var coilPieces = arm.Pieces - rise;
		// Where the coil starts: the near end of the band, under the body (the far side from over the back).
		Vector3 At( float s )
		{
			var a = -MathF.PI * 0.5f + s * turns * MathF.Tau * wrapped;
			var x = -halfBand + thick + s * (halfBand * 2f - thick * 2f) * wrapped;
			return centre + axis * x + (over * MathF.Cos( a ) + side * MathF.Sin( a )) * r;
		}
		var start = At( 0f );
		var from = Gripping ? root : root + Vector3.Down * 0.2f;
		var bend = Gripping
			? root.Lerp( start, 0.5f ) + Vector3.Down * 0.08f * root.DistanceTo( start ) + (start - centre).SafeNormal() * r * 0.4f
			: root.Lerp( start, 0.5f ) + (start - centre).SafeNormal() * r * 0.6f + Vector3.Down * 0.1f;
		for ( var i = 0; i <= rise; i++ )
		{
			var s = i / (float)rise;
			var u = 1f - s;
			path[i] = u * u * from + 2f * u * s * bend + s * s * start;
		}
		for ( var i = 1; i <= coilPieces; i++ ) path[rise + i] = At( i / (float)coilPieces );
		for ( var i = 0; i < arm.Pieces; i++ )
		{
			var m = (path[i] + path[i + 1]) * 0.5f;
			var off = m - centre;
			inward[i] = -(off - axis * off.Dot( axis ));
		}
		var squeeze = 1f + 0.12f * press;
		arm.Lay( path, thick * 1.35f * squeeze, thick * 0.6f, 0.9f, inward );
	}

	/// <summary>
	/// After the mob has posed itself this frame: what the wrap goes round is squeezed thin across the axis and stretched
	/// a little along it; what sticks out of it (the head, the tail, the arms) swells up like a balloon with the pressure
	/// and is pushed out of the ends of the wrap (user's ask: you can see it taking the pressure).
	/// </summary>
	void Deform()
	{
		if ( press <= 0f ) return;
		var p = press;
		var (axis, over, side, centre) = Frame();
		var wobble = 1f + MathF.Sin( (float)Clock.Now * 21f ) * 0.04f * p;
		for ( var i = 0; i < skins.Count; i++ )
		{
			var (m, rest, wrote, meshMid) = skins[i];
			if ( !GodotObject.IsInstanceValid( m ) ) continue;
			var now = m.Transform;
			var pose = now.IsEqualApprox( wrote ) ? rest : Reposed( now, wrote, rest );   // the mob reposed it this frame, or it kept ours
			var parent = m.GetParentNode3D()?.GlobalTransform ?? Transform3D.Identity;
			var g = parent * pose;
			var mid = g * meshMid;
			var x = (mid - centre).Dot( axis );
			var atWrap = 1f - Mathf.SmoothStep( halfBand * 0.7f, halfBand * 1.25f, MathF.Abs( x ) );
			var away = 1f - atWrap;
			// Along the axis and across it: thin where the coils bite, a balloon past them.
			var along = 1f + p * (0.1f * atWrap + 0.5f * away) * (away > 0.5f ? wobble : 1f);
			var round = 1f - p * 0.24f * atWrap + p * 0.5f * away * (away > 0.5f ? wobble : 1f);
			var stretch = new Basis( axis, over, side );
			var scale = stretch * Basis.FromScale( new Vector3( along, round, round ) ) * stretch.Transposed();
			// The balloons are pushed out of the ends of the wrap (they'd swell into the coils otherwise).
			var flat = mid - centre - axis * x;
			var moved = centre + axis * (x + MathF.Sign( x ) * away * p * (0.35f * halfBand + 0.15f * MathF.Abs( x ))) + flat * (1f - 0.2f * p * atWrap);
			var shaped = new Transform3D( scale, moved - scale * mid ) * g;
			var local = parent.AffineInverse() * shaped;
			m.Transform = local;
			skins[i] = (m, pose, local, meshMid);
		}
	}

	/// <summary> The crush: ramps from `CrushMin` to `CrushMax` a second over the hold; the mob is held still while it lasts. </summary>
	void Crush( float dt )
	{
		crushTick -= dt;
		if ( crushTick > 0f ) return;
		crushTick += KrakenFx.SqueezeTick;
		if ( crushTick < 0f ) crushTick = 0f;
		var c = Victim;
		if ( Squeezer is null || !GodotObject.IsInstanceValid( Squeezer ) ) { Let(); return; }
		var scale = weapon is not null && GodotObject.IsInstanceValid( weapon ) ? weapon.UpgradeScale : 1f;
		var dps = MathX.Lerp( KrakenFx.CrushMin, KrakenFx.CrushMax, Ramp ) * (1f + KrakenFx.CrushPer * (rank - 1));
		LastCrush = Clock.Now;
		KrakenFx.Daze( c, KrakenFx.SqueezeTick + 0.15f );
		var (_, _, _, centre) = Frame();
		SkillFx.HitPart( c, dps * KrakenFx.SqueezeTick * scale, centre + Vector3.Up * 0.3f, Squeezer );
		if ( Rng.Float() < 0.5f ) Sfx.Play( "kraken_squeeze", centre, 0.35f + 0.35f * Ramp, 0.9f + 0.3f * Ramp );
		if ( weapon is not null && GodotObject.IsInstanceValid( weapon ) ) { if ( c.IsDead ) weapon.MarkKill(); else weapon.MarkHit(); }
	}

	/// <summary>
	/// The end of the hold (user's ask 12/4): the arm lets go and erupts straight up like the eruption's own tentacles,
	/// throwing the mob (if it lived) up and a little out of the circle as the eruption does, then sinks back.
	/// </summary>
	public void Erupt()
	{
		var c = Victim;
		Restore();
		outAge = 0f;
		Sfx.Play( "kraken_erupt", root, 0.7f, Rng.Float( 1f, 1.15f ) );
		SeaStir.SiltRing( root, 0.35f );
		if ( c is null || !GodotObject.IsInstanceValid( c ) || c.IsDead || !KrakenFx.Launchable( c ) ) return;
		var out_ = (c.GlobalPosition - middle).Flat().SafeNormal();
		if ( out_ == Vector3.Zero ) out_ = Rng.OnSphere().Flat().SafeNormal();
		KrakenFx.Flung++;
		KrakenFlight.Launch( Squeezer, weapon, c, Vector3.Up * KrakenFx.LaunchSpeed * KrakenFx.EruptBreakLift + out_ * KrakenFx.SqueezinFling );
	}

	/// <summary> After the throw: the arm shoots up out of the sand like an eruption tentacle and sinks back. </summary>
	void Erupting( float dt )
	{
		outAge += dt;
		var t = outAge;
		if ( t >= KrakenFx.SqueezeOut || arm is null || !GodotObject.IsInstanceValid( arm ) ) { QueueFree(); return; }
		var up = t < 0.12f ? t / 0.12f : t < 0.3f ? 1f : MathX.Clamp( 1f - (t - 0.3f) / (KrakenFx.SqueezeOut - 0.3f), 0f, 1f );
		up = up * up * (3f - 2f * up);
		var height = 1.2f + radius * 2f;
		var twist = t * 9f;
		var bow = root + Vector3.Up * height * up * 0.55f + new Vector3( MathF.Cos( twist ), 0f, MathF.Sin( twist ) ) * 0.35f * up;
		var tip = root + Vector3.Up * height * up + new Vector3( MathF.Sin( t * 7f ), 0f, MathF.Cos( t * 6f ) ) * 0.25f * up;
		if ( up < 0.02f ) arm.Hide();
		else arm.Curve( root + Vector3.Down * 0.3f, bow, tip, thick * 1.35f, thick * 0.5f, 0.1f );
	}

	/// <summary> Lets go of `c` if something has it (a swat or another eruption breaks the squeeze, rule 2). </summary>
	public static void Release( Creature c ) { if ( Of( c ) is { } s ) s.Let(); }

	public void Let()
	{
		if ( IsQueuedForDeletion() ) return;
		Restore();
		QueueFree();
	}

	/// <summary>
	/// The mob moved a squeezed part itself (setting only its rotation or position keeps our stretch in the rest): take
	/// what it set, but never our stretch. Taking it as it was grew the part again every frame, and a pop then threw
	/// gore 50 times the size (12/4).
	/// </summary>
	static Transform3D Reposed( Transform3D now, Transform3D wrote, Transform3D rest )
	{
		var origin = now.Origin.IsEqualApprox( wrote.Origin ) ? rest.Origin : now.Origin;
		var basis = now.Basis.IsEqualApprox( wrote.Basis ) ? rest.Basis : now.Basis.Orthonormalized() * Basis.FromScale( rest.Basis.Scale );
		return new Transform3D( basis, origin );
	}

	void Restore()
	{
		if ( Victim is not null && held.TryGetValue( Victim, out var s ) && s == this ) held.Remove( Victim );
		if ( Gripping && Victim is not null && GodotObject.IsInstanceValid( Victim ) && !Victim.Puppet && Victim.Grabbed && !KrakenFlight.Airborne( Victim ) )
		{
			Victim.Grabbed = false;
			Victim.Pull( Vector3.Zero );
		}
		foreach ( var (m, rest, wrote, _) in skins )
			if ( GodotObject.IsInstanceValid( m ) ) m.Transform = m.Transform.IsEqualApprox( wrote ) ? rest : Reposed( m.Transform, wrote, rest );
		skins.Clear();
		Swell = 1f;
		press = 0f;
	}

	public override void _ExitTree() => Restore();

	/// <summary> A crush-kill: the pop (rule 7: only a crush kill pops, the splash never sets off another). </summary>
	static void Died( Creature c )
	{
		if ( !held.TryGetValue( c, out var s ) || !GodotObject.IsInstanceValid( s ) ) return;
		held.Remove( c );
		s.Restore();   // its own death gore is cut from its parts as they are now: unsqueezed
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
/// staggered). Aftershock bursts again a beat later.
/// </summary>
public partial class KrakenEruption : Node3D
{
	PlayerController owner;
	PlayerWeapon weapon;
	Vector3 velocity;
	bool planted, burst, aftershock;
	float age, fuse, radius, damage;
	Node3D stake;
	MeshInstance3D ring;
	StandardMaterial3D ringPaint;
	readonly List<KrakenTentacle> arms = new();
	readonly List<Vector3> roots = new();
	Vector3 ground;
	readonly HashSet<Creature> hit = new();
	Godot.Collections.Array<Rid> stakeExclude;

	public static KrakenEruption Fire( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 velocity, float damage, float radius )
	{
		var e = new KrakenEruption { Name = "Kraken Eruption", owner = owner, weapon = weapon, velocity = velocity, damage = damage, radius = radius };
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
		// The tentacles: three round the ring (two for an aftershock), from the sea bed.
		var count = aftershock ? 2 : 3;
		var spin = Rng.Float( 0f, MathF.Tau );
		for ( var i = 0; i < count; i++ )
		{
			var a = spin + i / (float)count * MathF.Tau;
			roots.Add( ground + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * radius * 0.45f );
			arms.Add( KrakenTentacle.Make( this ) );
		}
		Sfx.Play( "kraken_erupt", ground, aftershock ? 0.55f : 0.85f, Rng.Float( 0.95f, 1.08f ) );
		Shockwave.Spawn( GetTree().CurrentScene, ground + Vector3.Up * 0.2f, radius, KrakenFx.Teal );
		SeaStir.Blast( ground, 0.5f );
		for ( var i = 0; i < 24; i++ )
		{
			var a = i / 24f * MathF.Tau;
			var flat = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			GooDroplet.Spawn( ground + flat * radius * 0.4f + Vector3.Up * 0.1f, flat * Rng.Float( 2f, 5f ) + Vector3.Up * Rng.Float( 3f, 7f ), new Color( 0.76f, 0.68f, 0.5f ), Rng.Float( 0.6f, 1.4f ) );
		}
		if ( owner.GetNodeOrNull<CameraJuice>( "CameraJuice" ) is { } juice && !owner.IsRemote )
			juice.Shake( MathX.Clamp( 0.45f - owner.GlobalPosition.DistanceTo( ground ) * 0.02f, 0.08f, 0.8f ) );
		Strike();
		if ( !aftershock && Skills.Rank( owner, SkillId.Aftershock ) is var after && after > 0 )
		{
			var at = ground;
			var dmg = damage * (KrakenFx.AftershockShare + KrakenFx.AftershockPer * after);
			var r = radius;
			var tree = GetTree();
			var w = weapon;
			var o = owner;
			tree.CreateTimer( KrakenFx.AftershockDelay ).Timeout += () => { if ( GodotObject.IsInstanceValid( o ) ) Again( w, o, at, dmg, r ); };
		}
		if ( ring is not null ) ring.Visible = false;
	}

	/// <summary> The burst lands on everything in the circle: damage, then a launch (or a stagger for the big ones). </summary>
	void Strike()
	{
		// `damage` already carries the gun's upgrades (FireStake's ShotScale). With Squeezin' the tentacles wrap what they
		// would throw instead (user's ask 12/4); an aftershock leaves the wrapped ones wrapped.
		var squeezin = aftershock ? 0 : Skills.Rank( owner, SkillId.Squeezin );
		// A teammate standing in it goes up with the mobs (#97).
		TeamPlay.Burst( owner, ground + Vector3.Up * 0.6f, radius + 0.5f, aftershock ? 5f : 9f, 1.5f );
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
				if ( aftershock && wasSqueezed ) continue;
				if ( squeezin > 0 && !wasSqueezed && !wasFlying && KrakenSqueeze.Grab( weapon, owner, c, ground, squeezin ) is not null ) continue;
				var out_ = (c.GlobalPosition - ground).Flat().SafeNormal();
				var up = aftershock ? KrakenFx.AftershockHop + (wasFlying ? 3f : 0f) : KrakenFx.LaunchSpeed * (wasSqueezed ? KrakenFx.EruptBreakLift : 1f) * 1f;
				var v = Vector3.Up * up + out_ * 1.2f;
				KrakenFlight.Launch( owner, weapon, c, v );
			}
			else KrakenFx.Stagger( c, 0.6f );
		}
	}

	/// <summary> The tentacles corkscrew up, flail, and sink back. </summary>
	void Rise( float dt )
	{
		var t = age;
		var height = aftershock ? 1.6f : 2.6f;
		var up = t < 0.22f ? t / 0.22f : t < 0.9f ? 1f : MathX.Clamp( 1f - (t - 0.9f) / 0.6f, 0f, 1f );
		up = up * up * (3f - 2f * up);
		for ( var i = 0; i < arms.Count; i++ )
		{
			var root = roots[i];
			var tip = root + Vector3.Up * height * up;
			var twist = t * 9f + i * 2.1f;
			var bow = root + Vector3.Up * height * up * 0.55f + new Vector3( MathF.Cos( twist ), 0f, MathF.Sin( twist ) ) * 0.5f * up;
			tip += new Vector3( MathF.Sin( t * 7f + i ), 0f, MathF.Cos( t * 6f + i ) ) * 0.4f * MathF.Sin( MathF.Min( 1f, t / 0.9f ) * MathF.PI );
			if ( up < 0.02f ) arms[i].Hide();
			else arms[i].Curve( root + Vector3.Down * 0.3f, bow, tip, 0.2f, 0.05f, 0.12f );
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
		TeamPlay.Burst( owner, ground + Vector3.Up * 0.6f, KrakenFx.CallRadius + 0.5f, 9f, 4f );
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
