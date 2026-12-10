using Godot;

/// <summary>
/// A six-pack of spotted eels (issue #63, "No Dumping"; replaces the wave's Bloobers): six small Bloobers stuck through a
/// plastic six-pack ring, swimming and biting as one bundle. Shoot the ring and it snaps: the six pop out and hunt on
/// their own. The six share one Bloober's health (each a sixth).
///
/// The pack is the wave's one enemy (it dies when its last eel does, so the wave counts one kill) but not a target
/// itself (`IsEnemy` false: skills, bars and aim assist go to the eels, so nothing hits twice); only bullets on the ring
/// hurt it, and those only break the ring. The host runs it and its eels; a joiner's copy just shows the ring.
/// </summary>
public partial class SixPack : Creature
{
	public static readonly List<SixPack> All = new();
	public const int Count = 6;
	/// <summary> Eels in a pack, rolled each spawn (user's ask: 3 to 6; the ring keeps all six loops, some empty). </summary>
	public const int FewestEels = 3;
	/// <summary> Tests: every pack gets this many eels instead of a roll. </summary>
	public static int? TestEels;
	public static int RollEels() => TestEels ?? Rng.Int( FewestEels, Count );
	/// <summary> The ring's own health: this share of the pack's, at least `RingMin`. </summary>
	public const float RingShare = 0.12f, RingMin = 14f;
	/// <summary> Loop spacing and how far each head pokes out ahead of the ring (m). </summary>
	public const float Gap = 0.3f * Size, HeadOut = 0.15f * Size;
	/// <summary> Playtest: the eels and the plastic bigger (1.2, 1.5, now 1.65), each eel x3 health. </summary>
	public const float Size = 1.65f, HealthScale = 3f;
	/// <summary> A hit this big still lands while wrapped (a kill all, a test's kill). </summary>
	const float KillHit = 100_000f;

	public float MoveSpeed = 140f;        // in/s
	public float TurnRate = 2.2f;
	public float AimHeight = 50f;
	public float MinAltitude = 30f;
	public float BiteRange = 85f;
	public float BiteDamage = 2f;         // per eel still in the ring
	public float BiteCooldown = 0.8f;   // (user's ask: bite more often, was 1.6)
	public float LungeSpeed = 470f;
	public float LungeTime = 0.3f;
	public float RetreatTime = 0.45f;   // (was 0.8)

	/// <summary> Tests: packs made, rings broken, eels let go, pack bites. </summary>
	public static int Made, Broke, Freed, Bites;

	public override bool IsEnemy => false;
	public override bool OwnGore => true;
	public bool Broken { get; private set; }
	/// <summary> The pack (ring or any of its eels) has dropped its one ammo box (`PerkPickup.MaybeDrop`). </summary>
	public bool AmmoDropped;
	/// <summary>
	/// For this long after the plastic snaps the rest of that blow is soaked up too (user's ask: one anchor swing snapped
	/// it on the first eel, then the same swing killed all six; it should only break the plastic).
	/// </summary>
	public const float SnapGrace = 0.35f;
	double snappedAt = -99;
	/// <summary> Just snapped: hits on the pack or its eels still do nothing. </summary>
	public bool Guarding => Broken && Clock.Now - snappedAt < SnapGrace;
	public float RingHealth { get; private set; }
	public float RingMax { get; private set; }
	public IReadOnlyList<Bloober> Eels => eels;
	public int Held { get { var n = 0; foreach ( var e in eels ) if ( IsInstanceValid( e ) && !e.IsDead && e.Packed ) n++; return n; } }

	readonly List<Bloober> eels = new();
	bool makeEels = true;
	Node3D ring;
	CreaturePart ringPart;
	readonly List<MeshInstance3D> loops = new();
	enum Mode { Chase, Lunge, Retreat }
	Mode mode;
	TimeSince modeTime, sinceBite = 99f, flash = 99f;
	Vector3 heading, lungeDirection;
	bool bit;
	float wigglePhase;
	static StandardMaterial3D plastic, soda;

	public static SixPack Spawn( Node parent, Vector3 position, float maxHealth, bool withEels = true )
	{
		var p = new SixPack { Name = "Six Pack", makeEels = withEels };
		Place( p, parent, position, maxHealth * HealthScale );
		return p;
	}

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	/// <summary> The ring's loops: an AI remake (sixpack_ai/&lt;version&gt;/loop_N.glb, one model cut into the six) when
	/// <see cref="DefaultRing"/> names one, `--ring &lt;version&gt;` to try another, `--ring none` for the plain loops. </summary>
	public static readonly string RingVersion = RingArg();
	const string DefaultRing = "p1";
	static readonly Dictionary<int, Mesh> aiLoops = new();

	static string RingArg()
	{
		var args = OS.GetCmdlineUserArgs();
		var i = Array.IndexOf( args, "--ring" );
		return i >= 0 && i + 1 < args.Length ? args[i + 1] : DefaultRing;
	}

	static Mesh AiLoop( int i )
	{
		if ( RingVersion is "" or "none" ) return null;
		if ( aiLoops.TryGetValue( i, out var m ) ) return m;
		var path = $"res://assets/models/creatures/sixpack_ai/{RingVersion}/loop_{i}.glb";
		if ( ResourceLoader.Exists( path ) )
		{
			var scene = GD.Load<PackedScene>( path ).Instantiate<Node>();
			m = scene.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().FirstOrDefault()?.Mesh;
			scene.Free();
		}
		return aiLoops[i] = m;
	}

	/// <summary> Where loop `i` sits on the ring (local: across X, up Y; the eels face -Z). </summary>
	static Vector3 SlotLocal( int i ) => new( (i % 3 - 1) * Gap, (i / 3 - 0.5f) * Gap, 0f );

	protected override void Setup()
	{
		BeginSetup( 160f );
		Made++;
		heading = -GlobalBasis.Z;
		wigglePhase = Rng.Float( 0f, 20f );
		RingMax = RingHealth = MathF.Max( RingMin, health.MaxHealth * RingShare );
		plastic ??= new StandardMaterial3D
		{
			AlbedoColor = new Color( 0.9f, 0.93f, 0.9f ), Roughness = 0.25f, RimEnabled = true, Rim = 0.5f,
			EmissionEnabled = true, Emission = new Color( 0.25f, 1f, 0.35f ), EmissionEnergyMultiplier = 0.25f,
		};
		// The soda ring (p versions, built from a real ring's shape): clear glossy plastic you half see through.
		if ( RingVersion.StartsWith( "p" ) && AiLoop( 0 ) is not null )
			soda ??= new StandardMaterial3D
			{
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color( 0.9f, 0.96f, 0.93f, 0.85f ),
				Roughness = 0.12f, MetallicSpecular = 0.9f, RimEnabled = true, Rim = 0.6f, RimTint = 0.2f,
				EmissionEnabled = true, Emission = new Color( 0.7f, 0.9f, 0.8f ), EmissionEnergyMultiplier = 0.08f,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
		ring = new Node3D { Name = "Ring" };
		AddChild( ring );
		for ( var i = 0; i < Count; i++ )
		{
			// A loop: a flat band (a torus stretched along its axis), its axis along the way the eels face.
			var ai = AiLoop( i );
			var loop = new MeshInstance3D
			{
				Name = "Loop", Mesh = ai ?? new TorusMesh { InnerRadius = 0.125f * Size, OuterRadius = 0.15f * Size, Rings = 20, RingSegments = 6 },
				MaterialOverride = ai is not null && soda is not null && RingVersion.StartsWith( "p" ) ? soda : plastic, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			ring.AddChild( loop );
			loop.Transform = ai is not null ? new Transform3D( Basis.Identity, SlotLocal( i ) )   // the AI loops are cut about their slots
				: new Transform3D( new Basis( Vector3.Right, MathF.PI / 2f ) * Basis.FromScale( new Vector3( 1f, 2.2f, 1f ) ), SlotLocal( i ) );
			loops.Add( loop );
		}
		ringPart = CreaturePart.Create( this, 0, "Six Pack Ring", 0.1f );
		ringPart.Collider.Shape = new BoxShape3D { Size = new Vector3( Gap * 3f + 0.02f, Gap * 2f + 0.02f, 0.08f ) };
		AddChild( ringPart );
		// The plastic takes the first blow (playtest): whatever lands on the pack or a packed eel does no harm and snaps it.
		health.Absorb = d => Shield( d, lastShotDirection );
		if ( !makeEels || Puppet || Net.IsClient ) return;
		var scene = GetTree().CurrentScene;
		var hue = Rng.Float();
		// 3 to 6 eels in random loops; the pack's health is theirs, a sixth of the full pack's each.
		var n = Math.Clamp( RollEels(), 1, Count );
		var slots = new List<int> { 0, 1, 2, 3, 4, 5 };
		while ( slots.Count > n ) slots.RemoveAt( Rng.Int( 0, slots.Count - 1 ) );
		var each = health.MaxHealth / Count;
		health.ResetTo( each * n );
		foreach ( var i in slots )
		{
			var at = GlobalTransform * (SlotLocal( i ) + Vector3.Forward * HeadOut);
			var e = Bloober.Spawn( scene, at, each, -GlobalBasis.Z );
			e.Small = true;
			e.Pack = this;
			e.Slot = i;
			e.Hue = (hue + i * 0.07f) % 1f;
			if ( e.Health is { } eh ) eh.Absorb = d => e.Packed || Guarding ? Shield( d, (d.Position - d.Origin).SafeNormal() ) : d.Damage;
			eels.Add( e );
		}
	}

	/// <summary> A packed eel's place this frame: its loop, head out ahead, wriggling a little (called from its own think). </summary>
	public void Hold( Bloober eel, float dt )
	{
		var now = (float)Clock.Now;
		var t = GlobalTransform.Orthonormalized();
		var wiggle = new Basis( Vector3.Up, MathF.Sin( now * 3.1f + eel.Slot * 1.3f ) * 0.3f ) * new Basis( Vector3.Right, MathF.Cos( now * 2.3f + eel.Slot ) * 0.15f );
		eel.GlobalTransform = new Transform3D( t.Basis * wiggle, t * (SlotLocal( eel.Slot ) + Vector3.Forward * HeadOut) );
		eel.Biting = mode == Mode.Lunge;
	}

	public override void _Process( double delta )
	{
		if ( health is null ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		if ( IsDead )
		{
			if ( timeSinceDeath > 1.5f ) QueueFree();
			return;
		}
		if ( ring is not null && !Broken )
		{
			var k = MathX.Clamp( 1f - (float)flash / 0.12f, 0f, 1f );
			foreach ( var l in loops ) l.Scale = Vector3.One * (1f + 0.12f * k);
		}
		if ( Puppet || Net.IsClient ) return;
		SyncHealth();
		if ( IsDead ) return;
		if ( !Frozen && !Broken ) Think( dt );
		if ( Broken && eels.Count > 0 ) GlobalPosition = Centre();   // the empty pack tags along (one wave enemy until the last eel dies)
	}

	/// <summary> Host: the pack's health is its eels' total. A hit on the pack itself (a test, a kill all) goes to them. </summary>
	void SyncHealth()
	{
		var sum = 0f;
		var living = 0;
		foreach ( var e in eels )
			if ( IsInstanceValid( e ) && !e.IsDead && e.Health is { } h ) { sum += h.Current; living++; }
		var current = health.Current;
		if ( current < sum - 0.5f && living > 0 )
		{
			var each = current <= 0f ? 1_000_000f : (sum - current) / living;
			foreach ( var e in eels.ToArray() )
				if ( IsInstanceValid( e ) && !e.IsDead ) e.Health?.OnDamage( new DamageInfo { Damage = each, Position = e.GlobalPosition, Origin = GlobalPosition } );
			return;
		}
		if ( current > sum + 0.01f ) health.OnDamage( new DamageInfo { Damage = current - sum, Position = GlobalPosition, Origin = GlobalPosition } );
	}

	Vector3 Centre()
	{
		var c = Vector3.Zero;
		var n = 0;
		foreach ( var e in eels ) if ( IsInstanceValid( e ) && !e.IsDead ) { c += e.GlobalPosition; n++; }
		return n > 0 ? c / n : GlobalPosition;
	}

	void Think( float dt )
	{
		var target = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		var aim = target is null ? GlobalPosition + heading * 200f * U.In : Seen( target ) + Vector3.Up * AimHeight * U.In;
		var toAim = aim - GlobalPosition;
		var speed = MoveSpeed * U.In * HuntBoost( target );
		var now = (float)Clock.Now;
		switch ( mode )
		{
			case Mode.Chase:
			{
				var desired = target is null ? toAim.SafeNormal() : (Approach( target ) + Vector3.Up * AimHeight * U.In - GlobalPosition).SafeNormal();
				var wiggle = MathF.Sin( now * 2f + wigglePhase );
				desired = desired.Rotated( Vector3.Up, MathX.Rad( wiggle * 30f ) );
				desired = (desired + Vector3.Up * MathF.Sin( now + wigglePhase ) * 0.2f).SafeNormal();
				heading = heading.Lerp( desired, MathX.Clamp( TurnRate * dt, 0f, 1f ) ).SafeNormal();
				Move( heading * speed, dt );
				if ( target is not null && toAim.Length() < BiteRange * U.In && sinceBite > BiteCooldown )
				{
					mode = Mode.Lunge;
					modeTime = 0f;
					lungeDirection = toAim.SafeNormal();
					bit = false;
				}
				break;
			}
			case Mode.Lunge:
			{
				heading = lungeDirection;
				Move( lungeDirection * LungeSpeed * U.In, dt );
				if ( !bit && target is not null && (aim - GlobalPosition).Length() < (BiteRange * 0.45f) * U.In )
				{
					bit = true;
					Bites++;
					Sfx.Play( "creature_attack", GlobalPosition, 0.8f, Rng.Float( 1.2f, 1.4f ) );
					target.Health?.OnDamage( new DamageInfo { Damage = BiteDamage * Held, Attacker = this, Position = target.WorldPosition + Vector3.Up * AimHeight * U.In, Origin = GlobalPosition } );
					target.Afflictions?.Bitten();
				}
				if ( modeTime > LungeTime )
				{
					mode = Mode.Retreat;
					modeTime = 0f;
					sinceBite = 0f;
					var side = Rng.Float() < 0.5f ? -1f : 1f;
					heading = (lungeDirection.Flat().SafeNormal().Rotated( Vector3.Up, MathX.Rad( side * Rng.Float( 100f, 150f ) ) ) + Vector3.Up * 0.35f).SafeNormal();
				}
				break;
			}
			case Mode.Retreat:
				Move( heading * speed * 1.15f, dt );
				if ( modeTime > RetreatTime ) { mode = Mode.Chase; modeTime = 0f; }
				break;
		}
		if ( heading != Vector3.Zero )
		{
			var from = GlobalBasis.Orthonormalized().GetRotationQuaternion();
			GlobalBasis = new Basis( from.SafeSlerp( Shapes.LookAt( heading ).GetRotationQuaternion(), MathX.Clamp( dt * 8f, 0f, 1f ) ) );
		}
	}

	public override float LandLift => MinAltitude * 0.6f * U.In + Gap * 2f;

	void Move( Vector3 velocity, float dt )
	{
		var position = GlobalPosition;
		var direction = velocity.SafeNormal();
		var look = Trace.Sphere( this, 0.45f, position, position + direction * 1.8f, Layers.World );
		if ( look.Hit && !look.StartedSolid )
		{
			var slide = (direction - look.Normal * direction.Dot( look.Normal ) + look.Normal * 0.6f + Vector3.Up * 0.4f).SafeNormal();
			heading = heading.Lerp( slide, MathX.Clamp( dt * 8f, 0f, 1f ) ).SafeNormal();
			velocity = slide * velocity.Length();
		}
		var ground = Trace.Ray( this, position, position + Vector3.Down * 10f, Layers.World );
		if ( !ground.Hit || ground.StartedSolid ) position = OutOfFloor( position, LandLift );
		if ( ground.Hit && position.Y - ground.HitPosition.Y < MinAltitude * U.In + Gap )
			velocity = velocity.WithY( MathF.Max( velocity.Y, 120f * U.In ) );
		foreach ( var other in All )
		{
			if ( other == this || other.IsDead || other.Broken ) continue;
			var away = position - other.GlobalPosition;
			var d = away.Length();
			if ( d < 1.6f && d > 0.01f ) velocity += away / d * (1.6f - d) * 3f;
		}
		GlobalPosition = position + velocity * dt;
	}

	// ---- The ring ----

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;
		if ( IsDead || Broken ) return;
		NoteShot( direction, position, origin );
		FirstHit( direction, position, shooter, scoreHit );
	}

	/// <summary> Tests: first hits the plastic took (no damage). </summary>
	public static int Shielded;

	/// <summary> Host: the first hit on the wrapped pack (its ring or a packed eel): no damage, the plastic snaps, the six scatter. </summary>
	public void FirstHit( Vector3 direction, Vector3 position, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( IsDead || Broken || Puppet || Net.IsClient ) return;
		Shielded++;
		RingHealth = 0f;
		Sfx.Play( "hit_world", position, 0.5f, Rng.Float( 1.6f, 1.9f ) );
		shooter?.RewardHit( false, false, scoreHit );
		Snap( direction );
	}

	/// <summary> Health's Absorb while wrapped: the blow snaps the plastic instead (a kill-all still lands). </summary>
	float Shield( DamageInfo d, Vector3 direction )
	{
		if ( d.Damage >= KillHit ) return d.Damage;
		if ( Broken ) { if ( !Guarding ) return d.Damage; Shielded++; return 0f; }
		FirstHit( direction.IsNearlyZero() ? -GlobalBasis.Z : direction, d.Position, null, false );
		return 0f;
	}

	/// <summary> Host: the ring snaps and the eels pop out every way, each on its own from now on. </summary>
	void Snap( Vector3 direction )
	{
		Broke++;
		var spots = MathF.Max( 1, Held );   // spots round the player, one per eel still in the plastic
		BreakLocal( direction );
		var centre = GlobalPosition;
		// Each freed eel takes its own spot round the nearest player, spread evenly from the side the pack came in on
		// (user's ask: surround the player quicker once broken apart).
		var target = PlayerSurvivor.FindNearestAlive( centre );
		var from = target is null ? 0f : MathF.Atan2( centre.X - target.WorldPosition.X, centre.Z - target.WorldPosition.Z );
		var slot = 0;
		foreach ( var e in eels )
		{
			if ( !IsInstanceValid( e ) || e.IsDead ) continue;
			Freed++;
			var out_ = (e.GlobalPosition - centre).SafeNormal();
			if ( out_.IsNearlyZero() ) out_ = Rng.InSphere( 1f ).SafeNormal();
			e.Release( (out_ + Vector3.Up * 0.3f - GlobalBasis.Z * 0.3f).SafeNormal(), from + slot * MathF.Tau / spots );
			slot++;
		}
	}

	/// <summary> Every copy: the loops fly apart and drift off, the hit box goes. </summary>
	void BreakLocal( Vector3 direction )
	{
		if ( Broken ) return;
		Broken = true;
		snappedAt = Clock.Now;
		Sfx.Play( "sixpack_snap", GlobalPosition, 1f, Rng.Float( 0.9f, 1.1f ) );
		if ( IsInstanceValid( ringPart ) ) ringPart.QueueFree();
		var scene = GetTree()?.CurrentScene as Node3D;
		foreach ( var l in loops )
		{
			if ( !IsInstanceValid( l ) ) continue;
			var at = l.GlobalTransform;
			l.GetParent()?.RemoveChild( l );
			if ( scene is null ) { l.QueueFree(); continue; }
			var bit = new RingBit { Name = "Ring Bit", velocity = (at.Origin - GlobalPosition).SafeNormal() * Rng.Float( 1.5f, 3f ) + direction * 1.5f + Vector3.Up * Rng.Float( 0.5f, 1.5f ), spin = Rng.InSphere( 6f ) };
			scene.AddChild( bit );
			bit.GlobalPosition = at.Origin;
			bit.AddChild( l );
			l.Transform = new Transform3D( at.Basis, Vector3.Zero );
		}
		loops.Clear();
		GpuFx.SandPuff( GlobalPosition, direction * 0.5f, new Color( 0.92f, 0.95f, 0.92f, 0.6f ), 0.8f, 0.5f );
	}

	public override void NetWrite( List<float> s ) => s.Add( Broken ? 1f : 0f );
	public override void NetRead( ReadOnlySpan<float> s ) { if ( s.Length > 0 && s[0] > 0.5f && !Broken ) BreakLocal( Vector3.Zero ); }

	protected override void OnDied()
	{
		timeSinceDeath = 0f;
		RaiseKilled();
		if ( !Broken ) BreakLocal( lastShotDirection );
		// Killed outright (not by losing its last eel): its eels go with it.
		if ( Puppet || Net.IsClient ) return;
		foreach ( var e in eels.ToArray() )
			if ( IsInstanceValid( e ) && !e.IsDead ) e.Health?.OnDamage( new DamageInfo { Damage = 1_000_000f, Position = e.GlobalPosition, Origin = GlobalPosition } );
	}

	/// <summary> Tests and the dev menu: snap the ring now. </summary>
	public void ForceSnap() { if ( !Broken && !IsDead && !Puppet ) Snap( -GlobalBasis.Z ); }
}

/// <summary> A loop off a snapped six-pack: tumbles, slows, drifts up a little and shrinks away. </summary>
public partial class RingBit : Node3D
{
	public Vector3 velocity, spin;
	float age;

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		velocity = velocity * MathF.Exp( -1.8f * dt ) + Vector3.Up * 0.4f * dt;
		GlobalPosition += velocity * dt;
		if ( spin.LengthSquared() > 1e-4f ) GlobalBasis = new Basis( spin.Normalized(), spin.Length() * dt ) * GlobalBasis;
		spin *= MathF.Exp( -dt );
		if ( age > 2.5f ) Scale = Vector3.One * MathF.Max( 0.01f, 1f - (age - 2.5f) / 0.5f );
		if ( age > 3f ) QueueFree();
	}
}

public partial class Bloober
{
	/// <summary> A six-pack eel: smaller, a lighter bite (issue #63). </summary>
	void MakeSmall()
	{
		SegmentCount = 7;
		HeadRadius = 5.5f * SixPack.Size;
		TailRadius = 2.2f * SixPack.Size;
		MoveSpeed = 185f;
		BiteRange = 60f;
		BiteReach = 22f;
		BiteDamage = 4f;
		BiteCooldown = 0.8f;   // (user's ask: bite more often, was 1.6)
		RetreatTime = 0.4f;
		LungeSpeed = 520f;
		SegmentHealth = 9f * SixPack.HealthScale;
		MinAltitude = 18f;
		AimHeight = 46f;
	}

	/// <summary> Freed eels race to their spot round the player this long at most, this much faster, this far out (m). </summary>
	public const float SurroundTime = 3f, SurroundBoost = 1.7f, SurroundRing = 3.2f;
	/// <summary> Tests: freed eels that reached their spot round the player. </summary>
	public static int Surrounded;

	/// <summary> Out of the ring: a short burst off this way, then straight to its spot round the player (angle round Y). </summary>
	public void Release( Vector3 push, float angle )
	{
		heading = push.SafeNormal();
		mode = Mode.Retreat;
		modeTime = RetreatTime - Rng.Float( 0.1f, 0.2f );
		timeSinceBite = 0f;
		surroundAngle = angle;
		surroundLeft = SurroundTime;
	}

	/// <summary> While surrounding: where to swim to round this player, or null once there or out of time. </summary>
	Vector3? SurroundSpot( PlayerSurvivor target, float dt )
	{
		if ( surroundLeft <= 0f || target is null ) return null;
		surroundLeft -= dt;
		var spot = target.WorldPosition + new Vector3( MathF.Sin( surroundAngle ), 0f, MathF.Cos( surroundAngle ) ) * SurroundRing + Vector3.Up * AimHeight * U.In;
		if ( (spot - GlobalPosition).Length() < 1.8f ) { surroundLeft = 0f; Surrounded++; return null; }
		return spot;
	}
}
