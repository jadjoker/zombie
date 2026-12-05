using Godot;

/// <summary>
/// The Glass Knuckle (issue #57, user's rework of the Champ: the alien trash made it evolve; no more boxing kit): a
/// peacock mantis shrimp, a wave mob from <see cref="WaveDirector.MantisFromWave"/> (11), one or two at a time. Its two
/// stalked eyes look different ways, one on you and one wandering, until both snap onto you and flash: the tell that a
/// punch is coming (`LockLead`). It fights close, and every punch hits twice like the real thing: the club, then the
/// cavitation bubble popping a beat later where the club was (`PopDelay`, `PopRadius`): back off to dodge the second.
/// Both go through shields and armour (`DamageInfo.Pierce`, the shell cracker).
/// - One-Two: the eye lock, a dash in, a jab and a cross.
/// - Haymaker: it rolls its clubs round each other, the eyes lock as the strong arm cocks back, then a punch that
///   launches. Shoot a club during the wind-up (`HaymakerBreakShare` of its health) to knock it off balance.
/// - Tail Coil (`Act.Guard`): shot at, it sometimes curls up behind its armoured tail fan (shots from in front take
///   `GuardScale`) and comes out swinging. Get round its back.
/// - Meral Spread (`Act.Taunt`): after landing a punch it rears up and spreads its arms, flashing its spots, shrugging
///   off 40% of each hit (`TauntMultiplier`, user's ask).
/// - Burrow ambush: it often arrives dug into the sand with only its eye stalks out (`Act.Burrowed`) and lunges out at a
///   player who comes within `AmbushRange` (`Act.Lunge`); far from everyone it may dig in again.
/// The eyes take double. A club shot apart (`ClubShare`) sheds its glass and that arm only slaps. Its gore spills
/// trash (<see cref="TrashBits"/>). Built in code (`MantisShrimpLook.cs`).
/// </summary>
public partial class MantisShrimp : Creature
{
	public static readonly List<MantisShrimp> All = new();
	public override string Voice => "mantis_lock";
	public override float VoicePitch => 0.8f;
	public override bool WeakSpot( int index ) => index is 2 or 3;

	public float WalkSpeed = 4.4f, DashSpeed = 9f;
	public float ComboRange = 3.2f, PunchReach = 2.1f;
	/// <summary> The club's hit, and the bubble's pop after it (the double tap). </summary>
	public float JabDamage = 7f, CrossDamage = 10f, SlapDamage = 4f, PopDamage = 4.5f, HaymakerPop = 10f;
	public float PopDelay = 0.15f, PopRadius = 1.5f;
	public float ComboCooldown = 1.05f;
	/// <summary> The eye lock before the one-two, then its beats: the jab, the cross, the end. </summary>
	public float LockLead = 0.25f, JabAt = 0.47f, CrossAt = 0.65f, ComboEnd = 0.95f;
	public float HaymakerRange = 4.5f, HaymakerWindup = 0.85f, HaymakerDamage = 18f, HaymakerLaunch = 13f, HaymakerCooldown = 4.2f;
	public float HaymakerBreakShare = 0.06f;  // this much of its health shot into a club during the wind-up cancels it
	public float GuardTime = 1.6f, GuardScale = 0.15f, GuardChance = 0.35f, GuardCooldown = 4f;
	public float TauntTime = 1.1f, TauntMultiplier = 0.6f, TauntChance = 0.5f, TauntCooldown = 6f;
	public float BurrowChance = 0.6f, AmbushRange = 5f, BurrowWait = 9f, BurrowAgain = 14f, DigTime = 0.9f, LungeTime = 0.35f, AmbushDamage = 14f, AmbushPop = 8f;
	public float ClubShare = 0.2f;            // this much of its health shot into a club shatters it
	public float EyeMultiplier = 2f, ClubMultiplier = 0.8f;

	/// <summary> Tests: what it has done. </summary>
	public static int Combos, Punches, PunchHits, Pops, PopHits, Haymakers, HaymakerHits, Guards, Blocked, Taunts, Staggers, ClubsOff, Slaps, Locks, Burrows, Ambushes;

	public enum Act { Walk, Combo, Haymaker, Guard, Taunt, Stagger, Burrowed, Lunge }
	Act act = Act.Walk;
	TimeSince sinceAct, sinceCombo = 99f, sinceHaymaker = 99f, sinceGuard = 99f, sinceTaunt = 99f, sinceBurrow;
	Vector3 aim;
	int thrown;          // punches thrown this act
	bool landed;         // a punch of this act hit
	bool lockedOn;       // the eye lock of this act has fired
	float windupDamage;
	readonly float[] clubDamage = new float[2];
	NavAgent agent;
	readonly List<(Vector3 At, float When, float Damage, float Size)> pops = new();

	public Act Doing => act;
	public bool ClubGone( int side ) => clubGone[side];
	readonly bool[] clubGone = new bool[2];
	/// <summary> Both eyes on the target (the tell): from the lock to the punch. </summary>
	public bool EyesLocked => act switch
	{
		Act.Combo => (float)sinceAct < CrossAt,
		Act.Haymaker => thrown == 0 && (float)sinceAct >= HaymakerWindup * RollShare,
		Act.Lunge => true,
		_ => false,
	};

	public static MantisShrimp Spawn( Node parent, Vector3 position, float maxHealth ) =>
		Place( new MantisShrimp { Name = "Mantis Shrimp" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Setup()
	{
		BeginSetup( 400f );
		agent = new NavAgent( this ) { Acceleration = 18f, MaxSpeed = WalkSpeed };
		var down = Trace.Ray( this, GlobalPosition + Vector3.Up * 1f, GlobalPosition + Vector3.Down * 60f, Layers.World );
		if ( down.Hit ) GlobalPosition = down.HitPosition;
		agent.Snap();
		sinceHaymaker = Rng.Float( 0f, HaymakerCooldown * 0.5f );
		Build();
	}

	/// <summary>
	/// A wave's mantis often turns up already dug in (`BurrowChance`; the wave director asks, not the dev menu or the
	/// viewers; the host decides, a joiner's copy follows its act).
	/// </summary>
	public void MaybeArriveDug()
	{
		if ( Puppet || Rng.Float() >= BurrowChance ) return;
		act = Act.Burrowed;
		Burrows++;
		sinceAct = sinceBurrow = 0f;
		sink = sinkWant = 1f;
	}

	public override void _Process( double delta )
	{
		if ( health is null || body is null ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		Pose( (float)Clock.Now, dt );
		UpdatePops();
		if ( IsDead ) return;
		if ( Puppet ) { PuppetMoves(); return; }
		if ( Frozen ) return;
		Think( dt );
	}

	// ---- The brain ----

	void Think( float dt )
	{
		var a = (float)sinceAct;
		var prey = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		if ( prey is null ) { agent.Stop(); agent.Update( dt ); return; }
		var chest = prey.RealPosition + Vector3.Up * 1.1f;
		var to = (prey.RealPosition - GlobalPosition).Flat();
		var d = to.Length();
		switch ( act )
		{
			case Act.Walk:
				Face( to, 6f, dt );
				agent.MaxSpeed = WalkSpeed;
				if ( d < HaymakerRange && d > 1.6f && sinceHaymaker > HaymakerCooldown && !BothGone ) { aim = chest; Begin( Act.Haymaker ); break; }
				if ( d < ComboRange && sinceCombo > ComboCooldown ) { aim = chest; Begin( Act.Combo ); break; }
				// Far from everyone, it may dig in and wait.
				if ( d > 14f && sinceBurrow > BurrowAgain && a > 2f ) { Begin( Act.Burrowed ); break; }
				agent.MoveTo( d > 4f ? Approach( prey ) : prey.RealPosition );
				break;
			case Act.Combo:
				// The eye lock, a dash in, the jab, then the cross.
				Face( to, 10f, dt );
				aim = chest;
				if ( a >= LockLead && a < JabAt && d > 1.2f ) { agent.MaxSpeed = DashSpeed; agent.MoveTo( prey.RealPosition ); }
				else agent.Stop();
				if ( thrown == 0 && a >= JabAt ) Punch( 0, JabDamage, PopDamage, 2.5f );
				if ( thrown == 1 && a >= CrossAt ) Punch( 1, CrossDamage, PopDamage, 4f );
				if ( a >= ComboEnd ) AfterPunches();
				break;
			case Act.Haymaker:
				// Roll the clubs, lock on (the aim locks just before), lunge, swing.
				if ( !lockedOn && a >= HaymakerWindup * RollShare ) LockOn();
				if ( a < HaymakerWindup - 0.15f ) { aim = chest; Face( to, 6f, dt ); agent.Stop(); }
				else if ( a < HaymakerWindup + 0.2f && d > 1.2f ) { agent.MaxSpeed = DashSpeed; agent.MoveTo( GlobalPosition + (aim - GlobalPosition).Flat().SafeNormal() * 3f ); }
				else agent.Stop();
				if ( thrown == 0 && a >= HaymakerWindup + 0.12f ) Punch( StrongSide, HaymakerDamage, HaymakerPop, HaymakerLaunch, haymaker: true );
				if ( a >= HaymakerWindup + 0.75f ) AfterPunches();
				break;
			case Act.Guard:
				Face( to, 8f, dt );
				agent.Stop();
				if ( a >= GuardTime )
				{
					// Uncoils swinging if you're close.
					if ( d < ComboRange + 0.8f ) { aim = chest; Begin( Act.Combo ); }
					else Begin( Act.Walk );
				}
				break;
			case Act.Taunt:
				agent.Stop();
				if ( a >= TauntTime ) Begin( Act.Walk );
				break;
			case Act.Stagger:
				agent.Stop();
				if ( a >= 0.65f ) Begin( Act.Walk );
				break;
			case Act.Burrowed:
				// Dug in, eyes up: waits for someone to come close, then bursts out at them.
				agent.Stop();
				Face( to, 3f, dt );
				if ( a > DigTime && d < AmbushRange && Sees( chest ) ) { aim = chest; Begin( Act.Lunge ); break; }
				if ( a > BurrowWait && d < 25f ) { aim = chest; Begin( d < AmbushRange * 1.6f ? Act.Lunge : Act.Walk ); }
				break;
			case Act.Lunge:
				Face( to, 12f, dt );
				aim = chest;
				if ( a < LungeTime && d > 1.2f ) { agent.MaxSpeed = DashSpeed * 1.3f; agent.MoveTo( prey.RealPosition ); }
				else agent.Stop();
				if ( thrown == 0 && a >= LungeTime ) Punch( StrongSide, AmbushDamage, AmbushPop, 6f, haymaker: true );
				if ( a >= LungeTime + 0.6f ) AfterPunches();
				break;
		}
		agent.Update( dt );
	}

	bool BothGone => clubGone[0] && clubGone[1];
	int StrongSide => clubGone[1] ? 0 : 1;

	bool Sees( Vector3 at ) => !Trace.Ray( this, GlobalPosition + Vector3.Up * 0.6f, at, Layers.World ).Hit;

	void AfterPunches()
	{
		if ( landed && sinceTaunt > TauntCooldown && Rng.Float() < TauntChance ) Begin( Act.Taunt );
		else Begin( Act.Walk );
	}

	void Begin( Act next )
	{
		var was = act;
		act = next;
		sinceAct = 0f;
		thrown = 0;
		landed = false;
		lockedOn = false;
		windupDamage = 0f;
		sinkWant = next == Act.Burrowed ? 1f : 0f;
		switch ( next )
		{
			case Act.Combo: Combos++; sinceCombo = 0f; LockOn(); break;
			case Act.Haymaker:
				Haymakers++;
				sinceHaymaker = 0f;
				Sfx.Play( "mantis_windup", GlobalPosition + Vector3.Up, 0.9f );
				break;
			case Act.Guard: Guards++; sinceGuard = 0f; Sfx.Play( "mantis_block", GlobalPosition + Vector3.Up, 0.6f, 0.8f ); break;
			case Act.Taunt:
				Taunts++;
				sinceTaunt = 0f;
				Sfx.Play( "mantis_lock", GlobalPosition + Vector3.Up, 0.9f, 0.55f );
				break;
			case Act.Burrowed:
				Burrows++;
				sinceBurrow = 0f;
				if ( was != Act.Burrowed ) { SandBurst( 0.6f ); Sfx.Play( "mantis_burst", GlobalPosition, 0.6f, 1.3f ); }
				break;
			case Act.Lunge:
				Ambushes++;
				LockOn();
				SandBurst( 1.2f );
				Sfx.Play( "mantis_burst", GlobalPosition, 1f, Rng.Float( 0.95f, 1.05f ) );
				break;
		}
		// Out of the sand any other way: it shakes the sand off.
		if ( was == Act.Burrowed && next is not Act.Burrowed and not Act.Lunge ) SandBurst( 0.7f );
	}

	/// <summary> Both eyes snap onto the target and flash: the tell. </summary>
	void LockOn()
	{
		if ( lockedOn ) return;
		lockedOn = true;
		Locks++;
		lockFlash = 1f;
		Sfx.Play( "mantis_lock", GlobalPosition + Vector3.Up * 1.6f, 0.8f, Rng.Float( 0.95f, 1.1f ) );
	}

	void SandBurst( float size )
	{
		var at = GlobalPosition + Vector3.Up * 0.1f;
		var silt = SeaStir.SiltColour( at );
		for ( var i = 0; i < (int)(10 * size); i++ )
			GpuFx.SandPuff( at + Rng.InSphere( 0.5f ) with { Y = 0f }, (Rng.InSphere( 1f ) with { Y = 0f }) * 2f + Vector3.Up * Rng.Float( 2f, 4f ) * size, silt, Rng.Float( 4f, 8f ) * size, Rng.Float( 0.6f, 1.1f ) );
		SeaStir.Push( at, 2f * size, 0.5f );
	}

	/// <summary> Tests and the dev menu: start a move now. </summary>
	public void Force( Act next )
	{
		if ( PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } p ) aim = p.RealPosition + Vector3.Up * 1.1f;
		Begin( next );
	}

	/// <summary> Tests: out of the sand at once, walking. </summary>
	public void Surface()
	{
		Begin( Act.Walk );
		sink = sinkWant = sinkVel = 0f;
	}

	Vector3 Ahead => -GlobalBasis.Z.Flat().SafeNormal();

	/// <summary>
	/// A punch from one arm (0 left, 1 right): the club's hit if the player is in reach, then the bubble's pop at the
	/// club a beat later (whoever is still there takes it).
	/// </summary>
	void Punch( int side, float damage, float pop, float push, bool haymaker = false )
	{
		thrown++;
		Punches++;
		punchKick[side] = 1f;
		var slap = clubGone[side];
		if ( slap ) { Slaps++; damage = SlapDamage; push = 0.5f; pop = 0f; }
		var at = ClubAt( side ) + Ahead * 0.35f;
		Sfx.Play( slap ? "mantis_block" : "mantis_punch", at, haymaker ? 1.2f : 0.9f, slap ? 1.4f : Rng.Float( haymaker ? 0.8f : 0.95f, haymaker ? 0.88f : 1.1f ) );
		SeaStir.Push( at, haymaker ? 2f : 1f, 0.3f );
		if ( !slap ) pops.Add( (at, (float)Clock.Now + PopDelay, Puppet ? 0f : pop, haymaker ? 1.6f : 1f) );
		if ( Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var off = (p.RealPosition - GlobalPosition).Flat();
			if ( off.Length() > PunchReach + (haymaker ? 0.6f : 0f) ) continue;
			if ( off.Length() > 0.5f && off.SafeNormal().Dot( Ahead ) < 0.3f ) continue;
			PunchHits++;
			landed = true;
			if ( haymaker ) HaymakerHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = this, Position = p.RealPosition + Vector3.Up * 1.1f, Origin = at, Pierce = true } );
			NetPlayer.Push( c, off.SafeNormal() * push + Vector3.Up * (haymaker ? 5f : 1f) );
			p.Juice?.Shake( haymaker ? 0.9f : 0.4f );
		}
	}

	/// <summary> The second hit: each punch's bubble pops where the club was, a beat later. </summary>
	void UpdatePops()
	{
		var now = (float)Clock.Now;
		for ( var i = pops.Count - 1; i >= 0; i-- )
		{
			var (at, when, damage, size) = pops[i];
			if ( now < when ) continue;
			pops.RemoveAt( i );
			Pops++;
			if ( !IsInsideTree() ) continue;
			MantisFlash.Spawn( GetTree().CurrentScene, at, size );
			Sfx.Play( "mantis_pop", at, 0.9f * size, Rng.Float( 0.95f, 1.1f ) );
			if ( damage <= 0f ) continue;
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( !p.IsAlive ) continue;
				var chest = p.RealPosition + Vector3.Up * 1.1f;
				if ( chest.DistanceTo( at ) > PopRadius * MathF.Sqrt( size ) ) continue;
				PopHits++;
				landed = true;
				p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = this, Position = chest, Origin = at, Pierce = true } );
				p.Juice?.Shake( 0.3f );
			}
		}
	}

	// ---- Online ----

	void PuppetMoves()
	{
		var a = (float)sinceAct;
		if ( act == Act.Combo )
		{
			if ( thrown == 0 && a >= JabAt ) Punch( 0, 0f, 0f, 0f );
			if ( thrown == 1 && a >= CrossAt ) Punch( 1, 0f, 0f, 0f );
		}
		if ( act == Act.Haymaker && !lockedOn && a >= HaymakerWindup * RollShare ) LockOn();
		if ( act == Act.Haymaker && thrown == 0 && a >= HaymakerWindup + 0.12f ) Punch( StrongSide, 0f, 0f, 0f, haymaker: true );
		if ( act == Act.Lunge && thrown == 0 && a >= LungeTime ) Punch( StrongSide, 0f, 0f, 0f, haymaker: true );
	}

	protected override void PuppetMoved( Vector3 velocity ) => puppetSpeed = velocity.Flat().Length();
	float puppetSpeed;

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( aim.X ); s.Add( aim.Y ); s.Add( aim.Z );
		s.Add( clubGone[0] ? 1f : 0f ); s.Add( clubGone[1] ? 1f : 0f );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 7 ) return;
		var next = (Act)(int)s[0];
		aim = new Vector3( s[2], s[3], s[4] );
		for ( var side = 0; side < 2; side++ ) if ( s[5 + side] > 0.5f && !clubGone[side] ) ShatterClub( side );
		var changed = next != act;
		if ( changed ) Begin( next );
		NetTimer( ref sinceAct, s[1], changed );
	}

	// ---- Hits and death ----

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;
		if ( IsDead ) return;
		NoteShot( direction, position, origin );
		var scale = index switch { 2 or 3 => EyeMultiplier, 5 or 6 => ClubMultiplier, _ => 1f };
		// Coiled up: shots from in front (the tail fan, the clubs, the head) are mostly stopped; the back is open.
		var fromFront = direction.Flat().SafeNormal().Dot( Ahead ) < -0.2f;
		if ( act == Act.Guard && fromFront ) { scale *= GuardScale; Blocked++; if ( blockSound > 0.12f ) { blockSound = 0f; Sfx.Play( "mantis_block", position, 0.5f, Rng.Float( 0.9f, 1.2f ) ); } }
		if ( act == Act.Taunt ) scale *= TauntMultiplier;
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = damage * scale, Position = position, Origin = origin, Attacker = shooter } );
		if ( index is 5 or 6 && !Puppet )
		{
			var side = index - 5;
			if ( !clubGone[side] )
			{
				clubDamage[side] += damage * scale;
				if ( clubDamage[side] >= health.MaxHealth * ClubShare && !IsDead ) ShatterClub( side );
			}
			// A club shot during the wind-up knocks the haymaker off.
			if ( !IsDead && act == Act.Haymaker && thrown == 0 )
			{
				windupDamage += damage * scale;
				if ( windupDamage >= health.MaxHealth * HaymakerBreakShare || clubGone[StrongSide] ) { Staggers++; Begin( Act.Stagger ); }
			}
		}
		// Shot while dug in: it bursts out (at you if you're close).
		if ( !IsDead && !Puppet && act == Act.Burrowed && sinceAct > 0.2f )
		{
			if ( PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } p && (p.RealPosition - GlobalPosition).Flat().Length() < AmbushRange * 1.6f ) { aim = p.RealPosition + Vector3.Up * 1.1f; Begin( Act.Lunge ); }
			else Begin( Act.Walk );
		}
		// Under fire it sometimes coils up.
		else if ( !IsDead && !Puppet && act == Act.Walk && sinceGuard > GuardCooldown && Rng.Float() < GuardChance ) Begin( Act.Guard );
		if ( gibs++ % 2 == 0 ) GibKit.Chips( Gibs, position, -direction, direction, 0.07f, 1, 0.5f );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, index is 2 or 3, scoreHit );
	}
	int gibs;
	TimeSince blockSound;

	protected override void OnDied()
	{
		RaiseKilled();
		for ( var side = 0; side < 2; side++ ) if ( !clubGone[side] ) ShatterClub( side, quiet: true );
		GoreBurst( body.GlobalPosition, 1.2f );
		TrashBits.Spill( GetTree().CurrentScene, body.GlobalPosition, lastShotDirection, TrashBits.Kind.Glass, TrashBits.Kind.BottleCap );
		QueueFree();
	}
}

/// <summary> A punch's cavitation flash: the water boils into a bright bubble that pops with a ring and a light. </summary>
public partial class MantisFlash : Node3D
{
	float age, size;
	MeshInstance3D ball, ring;
	OmniLight3D light;
	StandardMaterial3D glow;
	const float Life = 0.3f;

	public static void Spawn( Node parent, Vector3 at, float size )
	{
		var f = new MantisFlash { Name = "Mantis Flash", size = size };
		parent.AddChild( f );
		f.GlobalPosition = at;
		f.glow = Sculpt.Glow( new Color( 0.85f, 0.97f, 1f ), 6f );
		f.glow.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		f.ball = SmoothKit.Ball( f, Vector3.Zero, Vector3.One * 0.22f * size, f.glow, null, "Bubble" );
		f.ring = SmoothKit.Ball( f, Vector3.Zero, new Vector3( 0.5f, 0.04f, 0.5f ) * size, f.glow, null, "Ring" );
		f.ring.Rotation = new Vector3( MathF.PI / 2f, 0f, 0f );
		f.light = new OmniLight3D { LightColor = new Color( 0.8f, 0.95f, 1f ), LightEnergy = 5f * size, OmniRange = 4f * size, ShadowEnabled = false };
		f.AddChild( f.light );
		for ( var i = 0; i < 5; i++ ) GpuFx.SandPuff( at + Rng.InSphere( 0.15f ), Rng.InSphere( 2f ), new Color( 0.85f, 0.97f, 1f ), Rng.Float( 2f, 4f ), Rng.Float( 0.25f, 0.5f ) );
	}

	public override void _Process( double delta )
	{
		age += (float)delta;
		var k = MathF.Min( 1f, age / Life );
		ball.Scale = Vector3.One * (1f - k * 0.8f);
		ring.Scale = new Vector3( 1f + k * 2.5f, 1f, 1f + k * 2.5f );
		glow.AlbedoColor = glow.AlbedoColor with { A = 1f - k };
		light.LightEnergy = 5f * size * (1f - k);
		if ( age >= Life ) QueueFree();
	}
}
