using Godot;

/// <summary>
/// The drowned crew (issue #77, user's ask): skeletons of the liner's crew who went down with her, only in the ship
/// stage. One skeleton body in six ranks (<see cref="Rank"/>), each with its own rags, hat, weapon and moves:
/// - Deckhand: a boat hook; lurches in and swipes. The common one.
/// - Cook: a cleaver; throws it spinning at range (<see cref="CrewThrow"/>), chops up close.
/// - Steward: a silver tray; keeps his distance and flings plates three at a time.
/// - Stoker: big, coals glowing in his ribs, a coal shovel; slow, and his overhead slam knocks you back.
/// - Officer: a cutlass and a bosun's pipe; lunges, and his whistle rallies the crew round him (faster, red eyed).
/// - Bandleader: a violin; stays back and plays: fallen crew nearby pull themselves together at once and the rest heal.
/// Skeletons don't die easily: a killing shot that isn't to the skull drops one into a heap of bones that gets back up
/// after <see cref="ReformTime"/> (once). Shoot the heap, or the skull, to finish it. The skull is the weak spot; a
/// shot off weapon arm leaves it only clawing. Built in code (`DrownedCrewLook.cs`).
/// </summary>
public partial class DrownedCrew : Creature
{
	public enum Rank { Deckhand, Cook, Steward, Stoker, Officer, Bandleader }
	public enum Act { Walk, Swipe, Throw, Slam, Lunge, Whistle, Play, Stagger, Collapsed, Reform }

	public static readonly List<DrownedCrew> All = new();
	public override string Voice => "crew_moan";
	public override float VoicePitch => Kind == Rank.Stoker ? 0.75f : Kind == Rank.Bandleader ? 1.2f : 1f;
	public override bool WeakSpot( int index ) => index == Skull;
	public override Color Blood => new( 0.32f, 0.33f, 0.28f );
	public override GibRecipe Gibs => GibRecipes.Bones( BoneColour );

	public const int Skull = 0, Chest = 1, Hips = 2, LeftArm = 3, RightArm = 4, Legs = 5;
	/// <summary> A heap gets back up after this long, with this share of its health; while down it has `HeapShare`. </summary>
	public const float ReformTime = 5f, ReformShare = 0.5f, HeapShare = 0.3f;
	/// <summary> This much of its health shot into the weapon arm takes the arm off. </summary>
	public const float ArmShare = 0.3f;
	public const float SkullMultiplier = 2.2f, LimbMultiplier = 0.75f;
	public const float RallyTime = 5f, RallySpeed = 1.45f, RallyReach = 20f, PlayReach = 18f;

	/// <summary> Tests: what the crew has done. </summary>
	public static int Swipes, SwipeHits, Throws, ThrowHits, Slams, SlamHits, Lunges, Whistles, Rallied, Plays, Collapses, Reforms, ArmsOff, HeapKills;

	public Rank Kind;
	/// <summary> The next one spawned is this rank (the dev menu, the model catalogue, tests); null picks. </summary>
	public static Rank? NextRank;
	/// <summary> Its look: seeds the rags, the build and what's missing. </summary>
	public int Seed;
	public float Size = 1f;
	Act act = Act.Walk;
	TimeSince sinceAct, sinceSpecial = 99f, sinceRally = 99f, sinceStep;
	int fired;
	bool reformed;
	float armDamage;
	Vector3 aim, lungeDir;
	NavAgent agent;

	public Act Doing => act;
	public bool Down => act is Act.Collapsed or Act.Reform;
	public bool ArmGone { get; private set; }
	public bool RallyOn => sinceRally < RallyTime;

	float Speed => Kind switch { Rank.Stoker => 2.3f, Rank.Officer => 3.6f, Rank.Steward => 3.2f, Rank.Bandleader => 2.8f, _ => 3.3f } * (RallyOn ? RallySpeed : 1f);
	float Reach => (Kind == Rank.Stoker ? 2.4f : 1.6f) * Size;
	float MeleeDamage => Kind switch { Rank.Stoker => 22f, Rank.Officer => 15f, Rank.Cook => 13f, Rank.Bandleader => 6f, _ => 11f } * (ArmGone ? 0.6f : 1f);
	/// <summary> Health against a deckhand's. </summary>
	public static float HealthScale( Rank r ) => r switch { Rank.Stoker => 2.1f, Rank.Officer => 1.5f, Rank.Steward => 0.85f, Rank.Bandleader => 0.75f, _ => 1f };

	public static DrownedCrew Spawn( Node parent, Vector3 position, float maxHealth, Rank rank, int seed )
	{
		var c = new DrownedCrew { Name = $"Drowned {rank}", Kind = rank, Seed = seed };
		c.Size = rank == Rank.Stoker ? 1.22f : 0.92f + (seed % 17) / 16f * 0.16f;
		return Place( c, parent, position, maxHealth );
	}

	/// <summary> A rank for a new crewman: mostly deckhands, a few of each of the rest, the rare ones capped. </summary>
	public static Rank PickRank()
	{
		var roll = Rng.Float();
		if ( roll < 0.07f && All.Count( c => c.Kind == Rank.Bandleader && !c.IsDead ) < 1 ) return Rank.Bandleader;
		if ( roll < 0.17f && All.Count( c => c.Kind == Rank.Officer && !c.IsDead ) < 2 ) return Rank.Officer;
		if ( roll < 0.29f && All.Count( c => c.Kind == Rank.Stoker && !c.IsDead ) < 2 ) return Rank.Stoker;
		if ( roll < 0.45f ) return Rank.Steward;
		if ( roll < 0.62f ) return Rank.Cook;
		return Rank.Deckhand;
	}

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Setup()
	{
		BeginSetup( 130f );
		agent = new NavAgent( this ) { Acceleration = 12f, MaxSpeed = Speed };
		var down = Trace.Ray( this, GlobalPosition + Vector3.Up * 1f, GlobalPosition + Vector3.Down * 60f, Layers.World );
		if ( down.Hit ) GlobalPosition = down.HitPosition;
		agent.Snap();
		sinceSpecial = Rng.Float( 0f, 3f );
		Build();
		// Rising out of the floor's silt as it comes: the reform, from a heap.
		Begin( Act.Reform );
	}

	public override void _Process( double delta )
	{
		if ( health is null || body is null ) return;
		using var perfAll = Perf.Time( "DrownedCrew total" );
		var dt = MathF.Min( (float)delta, 0.1f );
		{ using var perfPose = Perf.Time( "DrownedCrew pose" ); Pose( (float)Clock.Now, dt ); }
		if ( IsDead || Puppet ) return;
		// Bones pull themselves together even while the rest of it is held (a stun, a bubble, frozen enemies).
		if ( act == Act.Collapsed && sinceAct >= ReformTime ) Begin( Act.Reform );
		else if ( act == Act.Reform && sinceAct >= ReformDuration ) Begin( Act.Walk );
		if ( Frozen ) return;
		using var perfThink = Perf.Time( "DrownedCrew think" );
		Think( dt );
	}

	// ---- The brain ----

	void Think( float dt )
	{
		var a = (float)sinceAct;
		if ( act == Act.Collapsed )
		{
			agent.Stop(); agent.Update( dt );
			if ( a >= ReformTime ) Begin( Act.Reform );
			return;
		}
		if ( act == Act.Reform )
		{
			agent.Stop(); agent.Update( dt );
			if ( a >= ReformDuration ) Begin( Act.Walk );
			return;
		}
		var prey = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		if ( prey is null ) { agent.Stop(); agent.Update( dt ); return; }
		var chest = prey.RealPosition + Vector3.Up * 1.1f;
		var to = (prey.RealPosition - GlobalPosition).Flat();
		var d = to.Length();
		agent.MaxSpeed = Speed;
		switch ( act )
		{
			case Act.Walk:
			{
				Face( to, 5f, dt );
				if ( !ArmGone && Special( d, chest ) is { } special ) { aim = chest; Begin( special ); break; }
				if ( d < Reach ) { aim = chest; Begin( Kind == Rank.Stoker && !ArmGone ? Act.Slam : Act.Swipe ); break; }
				// The steward and the bandleader keep back; the rest come straight on.
				var keep = Kind is Rank.Steward or Rank.Bandleader && !ArmGone;
				var (near, far) = Kind == Rank.Bandleader ? (10f, 16f) : (6f, 12f);
				if ( !keep || d > far || !Sees( chest ) ) agent.MoveTo( Approach( prey ) );
				else if ( d < near ) agent.MoveTo( GlobalPosition - to.SafeNormal() * 3f );
				else agent.Stop();
				break;
			}
			case Act.Swipe:
				agent.Stop();
				Face( to, 8f, dt );
				if ( fired == 0 && a >= 0.45f ) { fired = 1; Swipe( prey, d ); }
				if ( a >= 0.95f ) Begin( Act.Walk );
				break;
			case Act.Slam:
				agent.Stop();
				Face( to, 3f, dt );
				if ( fired == 0 && a >= 0.8f ) { fired = 1; Slam(); }
				if ( a >= 1.5f ) Begin( Act.Walk );
				break;
			case Act.Throw:
			{
				agent.Stop();
				Face( to, 8f, dt );
				var count = Kind == Rank.Steward ? 3 : 1;
				var windup = Kind == Rank.Steward ? 0.45f : 0.55f;
				aim = chest + (prey.Controller is { } pc ? pc.Velocity.Flat() * 0.25f : Vector3.Zero);
				while ( fired < count && a >= windup + fired * 0.16f ) { Throw( fired, count ); fired++; }
				if ( a >= windup + count * 0.16f + 0.4f ) Begin( Act.Walk );
				break;
			}
			case Act.Lunge:
				// A wind-up, then a dash along the cutlass with a stab at the end.
				if ( a < 0.35f ) { agent.Stop(); Face( to, 10f, dt ); lungeDir = to.SafeNormal(); break; }
				if ( a < 0.65f )
				{
					var step = lungeDir * 16f * dt;
					if ( !Trace.Ray( this, GlobalPosition + Vector3.Up * 0.8f, GlobalPosition + Vector3.Up * 0.8f + step * 3f, Layers.World ).Hit ) GlobalPosition += step;
					if ( fired == 0 && d < Reach + 0.4f ) { fired = 1; Hit( prey, MeleeDamage * 1.4f, lungeDir * 6f ); }
					break;
				}
				if ( a >= 1.1f ) Begin( Act.Walk );
				break;
			case Act.Whistle:
				agent.Stop();
				if ( fired == 0 && a >= 0.3f ) { fired = 1; Rally(); }
				if ( a >= 1.2f ) Begin( Act.Walk );
				break;
			case Act.Play:
				agent.Stop();
				Face( to, 2f, dt );
				PlayTick( dt );
				if ( a >= 3f ) Begin( Act.Walk );
				break;
			case Act.Stagger:
				agent.Stop();
				if ( a >= 0.5f ) Begin( Act.Walk );
				break;
		}
		agent.Update( dt );
		// The bones clatter as it walks.
		if ( agent.Velocity.Flat().Length() > 0.8f && sinceStep > 0.45f && Rng.Float() < 0.3f ) { sinceStep = 0f; Sfx.Play( "bone_rattle", GlobalPosition + Vector3.Up, 0.35f, Rng.Float( 0.85f, 1.15f ) ); }
	}

	/// <summary> The rank's own move, when it's ready and the player is where it wants them. </summary>
	Act? Special( float d, Vector3 chest )
	{
		var ready = sinceSpecial > Kind switch { Rank.Cook => 3.5f, Rank.Steward => 2.6f, Rank.Officer => 4f, Rank.Bandleader => 5f, _ => 99f };
		if ( !ready ) return null;
		switch ( Kind )
		{
			case Rank.Cook: return d > 4f && d < 16f && Sees( chest ) ? Act.Throw : null;
			case Rank.Steward: return d > 3f && d < 17f && Sees( chest ) ? Act.Throw : null;
			case Rank.Officer:
				if ( sinceRally > 9f && All.Any( c => c != this && !c.IsDead && !c.Down && c.GlobalPosition.DistanceTo( GlobalPosition ) < RallyReach ) ) return Act.Whistle;
				return d > 2f && d < 5f ? Act.Lunge : null;
			case Rank.Bandleader:
				return All.Any( c => c != this && !c.IsDead && c.GlobalPosition.DistanceTo( GlobalPosition ) < PlayReach && c.IsSetUp && (c.Down || c.health.Current < c.health.MaxHealth * 0.8f) ) ? Act.Play : null;
		}
		return null;
	}

	const float ReformDuration = 1.1f;

	void Begin( Act next )
	{
		act = next;
		sinceAct = 0f;
		fired = 0;
		switch ( next )
		{
			case Act.Swipe: Swipes++; Sfx.Play( "whip_swing", GlobalPosition + Vector3.Up, 0.5f, Kind == Rank.Stoker ? 0.7f : 1.1f ); break;
			case Act.Slam: Slams++; Sfx.Play( "crew_moan", GlobalPosition + Vector3.Up * 1.5f, 0.8f, 0.6f ); break;
			case Act.Throw: Throws++; sinceSpecial = 0f; break;
			case Act.Lunge: Lunges++; sinceSpecial = 0f; Sfx.Play( "sword_swish", GlobalPosition + Vector3.Up, 0.7f, 0.9f ); break;
			case Act.Whistle: Whistles++; sinceSpecial = 0f; sinceRally = 0f; Sfx.Play( "crew_whistle", GlobalPosition + Vector3.Up * 1.6f, 1f, Rng.Float( 0.95f, 1.05f ) ); break;
			case Act.Play: Plays++; sinceSpecial = 0f; Sfx.Play( "crew_violin", GlobalPosition + Vector3.Up * 1.4f, 0.9f, Rng.Float( 0.95f, 1.05f ) ); break;
			case Act.Collapsed:
				Collapses++;
				Sfx.Play( "bone_collapse", GlobalPosition + Vector3.Up * 0.5f, 1f, Rng.Float( 0.9f, 1.1f ) );
				GibKit.Chips( Gibs, GlobalPosition + Vector3.Up * 0.6f, Vector3.Up, lastShotDirection, 0.08f, 4, 0.6f );
				break;
			case Act.Reform:
				Sfx.Play( "bone_reform", GlobalPosition + Vector3.Up * 0.5f, 0.9f, Rng.Float( 0.9f, 1.1f ) );
				break;
			case Act.Walk:
				if ( reformedNow ) { reformedNow = false; Reforms++; health.Current = MathF.Max( health.Current, health.MaxHealth * ReformShare ); }
				break;
		}
	}
	bool reformedNow;

	/// <summary> Tests and the dev menu: start a move now. </summary>
	public void Force( Act next )
	{
		if ( PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } p ) aim = p.RealPosition + Vector3.Up * 1.1f;
		if ( next == Act.Collapsed ) { Collapse(); return; }
		Begin( next );
	}

	Vector3 Ahead => -GlobalBasis.Z.Flat().SafeNormal();
	Vector3 EyeAt => GlobalPosition + Vector3.Up * 1.65f * Size;
	bool Sees( Vector3 at ) => !Trace.Ray( this, EyeAt, at, Layers.World ).Hit;

	void Hit( PlayerSurvivor prey, float damage, Vector3 push )
	{
		prey.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = this, Position = prey.RealPosition + Vector3.Up * 1.1f, Origin = GlobalPosition } );
		if ( prey.Controller is { } c && push != Vector3.Zero ) NetPlayer.Push( c, push );
		prey.Juice?.Shake( 0.3f );
	}

	void Swipe( PlayerSurvivor prey, float d )
	{
		if ( d > Reach + 0.5f ) return;
		SwipeHits++;
		Hit( prey, MeleeDamage, Ahead * 2f );
		Sfx.Play( Kind == Rank.Cook ? "axe_hit" : "hit_flesh", prey.RealPosition + Vector3.Up, 0.8f, Rng.Float( 0.9f, 1.1f ) );
	}

	/// <summary> The stoker's shovel comes down: a shockwave of coal and silt that throws whoever is near. </summary>
	void Slam()
	{
		var at = GlobalPosition + Ahead * 1.6f * Size;
		Sfx.Play( "anchor_slam", at, 1f, 0.8f );
		Sfx.Play( "bone_rattle", at, 0.6f, 0.7f );
		if ( GetTree().CurrentScene is { } scene ) ShockRing.Send( scene, at, 12f, 4.5f, 0f, 0f, this, sand: true );
		for ( var i = 0; i < 14; i++ ) GpuFx.SandPuff( at + Rng.InSphere( 0.4f ), Rng.InSphere( 1f ) * 4f + Vector3.Up * 2f, i % 3 == 0 ? new Color( 1f, 0.55f, 0.15f ) : new Color( 0.25f, 0.22f, 0.2f ), Rng.Float( 0.8f, 1.6f ), Rng.Float( 0.3f, 0.6f ) );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive ) continue;
			var off = (p.RealPosition - at).Flat();
			if ( off.Length() > 3.5f ) continue;
			SlamHits++;
			Hit( p, MeleeDamage, off.SafeNormal() * 9f + Vector3.Up * 4f );
			p.Juice?.Shake( 0.6f );
		}
	}

	void Throw( int index, int count )
	{
		var from = HandAt;
		var dir = (aim - from).SafeNormal();
		if ( count > 1 ) dir = new Basis( Vector3.Up, (index - (count - 1) * 0.5f) * 0.16f ) * dir;
		CrewThrow.Fire( GetTree().CurrentScene, from, dir, Kind == Rank.Cook ? CrewThrow.Kind.Cleaver : CrewThrow.Kind.Plate, Puppet ? 0f : Kind == Rank.Cook ? 16f : 8f, this );
		Sfx.Play( "card_throw", from, 0.7f, Kind == Rank.Cook ? 0.7f : 1.2f );
	}

	/// <summary> The officer's pipe: every crewman near gets a move on (faster, eyes red) for a while. </summary>
	void Rally()
	{
		foreach ( var c in All )
		{
			if ( c.IsDead || c.Down || c.GlobalPosition.DistanceTo( GlobalPosition ) > RallyReach ) continue;
			c.sinceRally = 0f;
			if ( c != this ) Rallied++;
		}
	}

	/// <summary> The violin: heaps near pull themselves together now, the rest mend a little each second. </summary>
	void PlayTick( float dt )
	{
		foreach ( var c in All )
		{
			if ( c == this || !c.IsSetUp || c.IsDead || c.GlobalPosition.DistanceTo( GlobalPosition ) > PlayReach ) continue;
			if ( c.act == Act.Collapsed ) c.Begin( Act.Reform );
			else if ( !c.Down ) c.health.Heal( c.health.MaxHealth * 0.08f * dt );
		}
	}

	/// <summary> Down into a heap of bones (a killing shot that wasn't to the skull, once): back up in `ReformTime`. </summary>
	void Collapse()
	{
		reformed = true;
		reformedNow = true;
		health.Current = MathF.Max( 1f, health.MaxHealth * HeapShare );
		Begin( Act.Collapsed );
	}

	// ---- Online ----

	protected override void PuppetMoved( Vector3 velocity ) => puppetSpeed = velocity.Flat().Length();
	float puppetSpeed;

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( ArmGone ? 1f : 0f ); s.Add( RallyOn ? 1f : 0f );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 4 ) return;
		var next = (Act)(int)s[0];
		if ( s[2] > 0.5f && !ArmGone ) ShootArmOff();
		if ( s[3] > 0.5f && !RallyOn ) sinceRally = 0f;
		var changed = next != act;
		if ( changed ) { act = next; fired = 0; }
		NetTimer( ref sinceAct, s[1], changed );
	}

	// ---- Hits and death ----

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;
		if ( IsDead ) return;
		NoteShot( direction, position, origin );
		var scale = index switch { Skull => SkullMultiplier, LeftArm or RightArm or Legs => LimbMultiplier, _ => 1f };
		var dealt = damage * scale;
		var wasAlive = !IsDead;
		// A killing shot that isn't to the skull: down into a heap, not dead (once, and not while already down).
		if ( !Puppet && !reformed && !Down && index != Skull && Lethal( dealt ) )
		{
			Collapse();
			if ( shooter is not null ) shooter.RewardHit( false, false, scoreHit );
			return;
		}
		var heap = Down;
		health.OnDamage( new DamageInfo { Damage = dealt, Position = position, Origin = origin, Attacker = shooter } );
		if ( heap && IsDead ) HeapKills++;
		if ( index == RightArm && !ArmGone && !Puppet && !IsDead )
		{
			armDamage += dealt;
			if ( armDamage >= health.MaxHealth * ArmShare ) ShootArmOff();
		}
		// A good hit knocks it back a step mid-move.
		if ( !IsDead && !Puppet && !Down && dealt > health.MaxHealth * 0.2f && act is Act.Walk or Act.Swipe or Act.Throw ) Begin( Act.Stagger );
		if ( gibs++ % 2 == 0 ) GibKit.Chips( Gibs, position, -direction, direction, 0.05f, 1, 0.5f );
		if ( Rng.Float() < 0.4f ) Sfx.Play( "bone_rattle", position, 0.5f, Rng.Float( 1f, 1.3f ) );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, index == Skull, scoreHit );
	}
	int gibs;

	protected override void OnDied()
	{
		RaiseKilled();
		Sfx.Play( "bone_collapse", GlobalPosition + Vector3.Up * 0.6f, 1f, Rng.Float( 0.8f, 1f ) );
		GoreBurst( GlobalPosition + Vector3.Up * (Down ? 0.3f : 1f) * Size, 1.1f * Size );
		ScatterBones();
		QueueFree();
	}
}

/// <summary>
/// What the crew throws (issue #77): the cook's cleaver (heavy, spinning end over end, sticks where it lands) and the
/// steward's plates (light, spinning flat, smash). A slow arc in the water; it hurts the player it reaches.
/// </summary>
public partial class CrewThrow : Node3D
{
	public enum Kind { Cleaver, Plate }
	public const float CleaverSpeed = 17f, PlateSpeed = 21f, Sink = 3f, HitRadius = 0.55f, Range = 30f;
	Vector3 velocity;
	float damage, travelled, spin;
	Kind kind;
	Node3D owner, model;
	bool done;

	public static CrewThrow Fire( Node parent, Vector3 from, Vector3 dir, Kind kind, float damage, Node3D owner )
	{
		var t = new CrewThrow { Name = kind == Kind.Cleaver ? "Thrown Cleaver" : "Thrown Plate", kind = kind, damage = damage, owner = owner };
		t.velocity = dir * (kind == Kind.Cleaver ? CleaverSpeed : PlateSpeed) + Vector3.Up * 1.2f;
		parent.AddChild( t );
		t.GlobalPosition = from;
		t.GlobalBasis = Shapes.LookAt( dir.Flat().SafeNormal() == Vector3.Zero ? Vector3.Forward : dir.Flat().SafeNormal() );
		t.model = new Node3D { Name = "Model" };
		t.AddChild( t.model );
		if ( kind == Kind.Cleaver ) DrownedCrew.CleaverModel( t.model );
		else DrownedCrew.PlateModel( t.model );
		return t;
	}

	public override void _Process( double delta )
	{
		if ( done ) return;
		var dt = MathF.Min( (float)delta, 0.05f );
		velocity += Vector3.Down * Sink * dt;
		var step = velocity * dt;
		var next = GlobalPosition + step;
		spin += dt * (kind == Kind.Cleaver ? 14f : 20f);
		model.Rotation = kind == Kind.Cleaver ? new Vector3( -spin, 0f, 0f ) : new Vector3( 0f, spin, 0f );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive ) continue;
			var chest = p.RealPosition + Vector3.Up * 1.1f;
			var len = step.Length();
			var along = len > 0f ? MathX.Clamp( (chest - GlobalPosition).Dot( step / len ), 0f, len ) : 0f;
			if ( (GlobalPosition + step.SafeNormal() * along).DistanceTo( chest ) > HitRadius ) continue;
			if ( damage > 0f )
			{
				DrownedCrew.ThrowHits++;
				p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = IsInstanceValid( owner ) ? owner : null, Position = chest, Origin = GlobalPosition } );
				p.Juice?.Shake( 0.3f );
			}
			Land( chest, null );
			return;
		}
		var wall = Trace.Ray( this, GlobalPosition, next, Layers.World );
		travelled += step.Length();
		if ( wall.Hit ) { Land( wall.HitPosition, wall.Normal ); return; }
		if ( travelled > Range ) { Land( next, null ); return; }
		GlobalPosition = next;
	}

	void Land( Vector3 at, Vector3? normal )
	{
		done = true;
		if ( kind == Kind.Plate )
		{
			Sfx.Play( "plate_smash", at, 0.8f, Rng.Float( 0.9f, 1.15f ) );
			for ( var i = 0; i < 6; i++ ) GpuFx.SandPuff( at + Rng.InSphere( 0.15f ), Rng.InSphere( 1f ) * 2.5f, new Color( 0.95f, 0.95f, 0.92f ), Rng.Float( 0.5f, 1f ), Rng.Float( 0.15f, 0.3f ) );
			QueueFree();
			return;
		}
		// The cleaver: a clang and it sticks in what it hit, then it's gone after a while.
		Sfx.Play( normal is null ? "axe_hit" : "can_clang", at, 0.8f, Rng.Float( 0.8f, 1f ) );
		GlobalPosition = at - velocity.SafeNormal() * 0.12f;
		model.Rotation = new Vector3( -1.1f, 0f, 0f );
		Fx.Expire( this, 6f );
	}
}
