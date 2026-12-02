using Godot;

/// <summary>
/// The Champ (user's pick): a mantis shrimp prize fighter, a wave mob from <see cref="WaveDirector.MantisFromWave"/> (11),
/// one or two at a time. It bounces on its tail like it's in the ring, eyes swivelling on their own, and fights close:
/// - One-Two: it dashes in and throws a jab and a cross; each punch boils the water (a cavitation flash and pop).
/// - Haymaker: a long wind-up, then a punch that launches the player. Shoot a glove during the wind-up
///   (`HaymakerBreakShare` of its health) to knock it off balance and cancel it.
/// - Rope-a-Dope: shot at, it sometimes covers up behind its gloves (shots from in front take `GuardScale`) and
///   counter-punches when it drops them. Get round its back.
/// - Taunt: after landing a punch it flexes while a crowd cheers, shrugging off 40% of each hit (`TauntMultiplier`, user's ask).
/// The eyes take double. A glove shot off (`GloveShare`) leaves that arm a weak slap. Built in code (`MantisShrimpLook.cs`).
/// </summary>
public partial class MantisShrimp : Creature
{
	public static readonly List<MantisShrimp> All = new();
	public override string Voice => "mantis_bell";
	public override bool WeakSpot( int index ) => index is 2 or 3;

	public float WalkSpeed = 4.4f, DashSpeed = 9f;
	public float ComboRange = 3.2f, PunchReach = 2.1f;
	public float JabDamage = 10f, CrossDamage = 14f, SlapDamage = 4f;
	public float ComboCooldown = 1.05f;
	// The one-two's beats (playtest 12/2: quicker): the jab, the cross, the end.
	public float JabAt = 0.22f, CrossAt = 0.4f, ComboEnd = 0.7f;
	public float HaymakerRange = 4.5f, HaymakerWindup = 0.85f, HaymakerDamage = 26f, HaymakerLaunch = 13f, HaymakerCooldown = 4.2f;
	public float HaymakerBreakShare = 0.06f;  // this much of its health shot into a glove during the wind-up cancels it
	public float GuardTime = 1.6f, GuardScale = 0.15f, GuardChance = 0.35f, GuardCooldown = 4f;
	public float TauntTime = 1.1f, TauntMultiplier = 0.6f, TauntChance = 0.5f, TauntCooldown = 6f;
	public float GloveShare = 0.2f;           // this much of its health shot into a glove knocks it off
	public float EyeMultiplier = 2f, GloveMultiplier = 0.8f;

	/// <summary> Tests: what it has done. </summary>
	public static int Combos, Punches, PunchHits, Haymakers, HaymakerHits, Guards, Blocked, Taunts, Staggers, GlovesOff, Slaps;

	public enum Act { Walk, Combo, Haymaker, Guard, Taunt, Stagger }
	Act act = Act.Walk;
	TimeSince sinceAct, sinceCombo = 99f, sinceHaymaker = 99f, sinceGuard = 99f, sinceTaunt = 99f;
	Vector3 aim;
	int thrown;          // punches thrown this act
	bool landed;         // a punch of this act hit
	float windupDamage;
	readonly float[] gloveDamage = new float[2];
	NavAgent agent;

	public Act Doing => act;
	public bool GloveGone( int side ) => gloveGone[side];
	readonly bool[] gloveGone = new bool[2];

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

	public override void _Process( double delta )
	{
		if ( health is null || body is null ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		Pose( (float)Clock.Now, dt );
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
				agent.MoveTo( d > 4f ? Approach( prey ) : prey.RealPosition );
				break;
			case Act.Combo:
				// A dash in, the jab, then the cross.
				Face( to, 10f, dt );
				aim = chest;
				if ( a < JabAt && d > 1.2f ) { agent.MaxSpeed = DashSpeed; agent.MoveTo( prey.RealPosition ); }
				else agent.Stop();
				if ( thrown == 0 && a >= JabAt ) Punch( 0, JabDamage, 2.5f );
				if ( thrown == 1 && a >= CrossAt ) Punch( 1, CrossDamage, 4f );
				if ( a >= ComboEnd ) AfterPunches();
				break;
			case Act.Haymaker:
				// Wind up (the aim locks just before), lunge, swing.
				if ( a < HaymakerWindup - 0.15f ) { aim = chest; Face( to, 6f, dt ); agent.Stop(); }
				else if ( a < HaymakerWindup + 0.2f && d > 1.2f ) { agent.MaxSpeed = DashSpeed; agent.MoveTo( GlobalPosition + (aim - GlobalPosition).Flat().SafeNormal() * 3f ); }
				else agent.Stop();
				if ( thrown == 0 && a >= HaymakerWindup + 0.12f ) Punch( StrongSide, HaymakerDamage, HaymakerLaunch, haymaker: true );
				if ( a >= HaymakerWindup + 0.75f ) AfterPunches();
				break;
			case Act.Guard:
				Face( to, 8f, dt );
				agent.Stop();
				if ( a >= GuardTime )
				{
					// Rope-a-dope: it drops the guard swinging if you're close.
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
		}
		agent.Update( dt );
	}

	bool BothGone => gloveGone[0] && gloveGone[1];
	int StrongSide => gloveGone[1] ? 0 : 1;

	void AfterPunches()
	{
		if ( landed && sinceTaunt > TauntCooldown && Rng.Float() < TauntChance ) Begin( Act.Taunt );
		else Begin( Act.Walk );
	}

	void Begin( Act next )
	{
		act = next;
		sinceAct = 0f;
		thrown = 0;
		landed = false;
		windupDamage = 0f;
		switch ( next )
		{
			case Act.Combo: Combos++; sinceCombo = 0f; break;
			case Act.Haymaker:
				Haymakers++;
				sinceHaymaker = 0f;
				Sfx.Play( "mantis_windup", GlobalPosition + Vector3.Up, 0.9f );
				break;
			case Act.Guard: Guards++; sinceGuard = 0f; Sfx.Play( "mantis_block", GlobalPosition + Vector3.Up, 0.6f, 0.8f ); break;
			case Act.Taunt:
				Taunts++;
				sinceTaunt = 0f;
				Sfx.Play( "mantis_cheer", GlobalPosition + Vector3.Up, 0.8f, Rng.Float( 0.95f, 1.08f ) );
				ShowTaunt();
				break;
		}
	}

	/// <summary> Tests and the dev menu: start a move now. </summary>
	public void Force( Act next )
	{
		if ( PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } p ) aim = p.RealPosition + Vector3.Up * 1.1f;
		Begin( next );
	}

	Vector3 Ahead => -GlobalBasis.Z.Flat().SafeNormal();

	/// <summary> A punch from one arm (0 left, 1 right): the cavitation flash at the glove, and the hit if the player is in reach. </summary>
	void Punch( int side, float damage, float push, bool haymaker = false )
	{
		thrown++;
		Punches++;
		punchKick[side] = 1f;
		var slap = gloveGone[side];
		if ( slap ) { Slaps++; damage = SlapDamage; push = 0.5f; }
		var at = GloveAt( side ) + Ahead * 0.35f;
		if ( !slap ) MantisFlash.Spawn( GetTree().CurrentScene, at, haymaker ? 1.6f : 1f );
		Sfx.Play( slap ? "mantis_block" : "mantis_punch", at, haymaker ? 1.2f : 0.9f, slap ? 1.4f : Rng.Float( haymaker ? 0.8f : 0.95f, haymaker ? 0.88f : 1.1f ) );
		SeaStir.Push( at, haymaker ? 3f : 1.5f, 0.4f );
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
			p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = this, Position = p.RealPosition + Vector3.Up * 1.1f, Origin = at } );
			NetPlayer.Push( c, off.SafeNormal() * push + Vector3.Up * (haymaker ? 5f : 1f) );
			p.Juice?.Shake( haymaker ? 0.9f : 0.4f );
		}
	}

	// ---- Online ----

	void PuppetMoves()
	{
		var a = (float)sinceAct;
		if ( act == Act.Combo )
		{
			if ( thrown == 0 && a >= JabAt ) Punch( 0, 0f, 0f );
			if ( thrown == 1 && a >= CrossAt ) Punch( 1, 0f, 0f );
		}
		if ( act == Act.Haymaker && thrown == 0 && a >= HaymakerWindup + 0.12f ) Punch( StrongSide, 0f, 0f, haymaker: true );
	}

	protected override void PuppetMoved( Vector3 velocity ) => puppetSpeed = velocity.Flat().Length();
	float puppetSpeed;

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( aim.X ); s.Add( aim.Y ); s.Add( aim.Z );
		s.Add( gloveGone[0] ? 1f : 0f ); s.Add( gloveGone[1] ? 1f : 0f );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 7 ) return;
		var next = (Act)(int)s[0];
		aim = new Vector3( s[2], s[3], s[4] );
		for ( var side = 0; side < 2; side++ ) if ( s[5 + side] > 0.5f && !gloveGone[side] ) KnockGloveOff( side );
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
		var scale = index switch { 2 or 3 => EyeMultiplier, 5 or 6 => GloveMultiplier, _ => 1f };
		// Covered up: shots from in front (the gloves, the head, the body) are mostly stopped; the back is open.
		var fromFront = direction.Flat().SafeNormal().Dot( Ahead ) < -0.2f;
		if ( act == Act.Guard && fromFront ) { scale *= GuardScale; Blocked++; if ( blockSound > 0.12f ) { blockSound = 0f; Sfx.Play( "mantis_block", position, 0.5f, Rng.Float( 0.9f, 1.2f ) ); } }
		if ( act == Act.Taunt ) scale *= TauntMultiplier;
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = damage * scale, Position = position, Origin = origin, Attacker = shooter } );
		if ( index is 5 or 6 && !Puppet )
		{
			var side = index - 5;
			if ( !gloveGone[side] )
			{
				gloveDamage[side] += damage * scale;
				if ( gloveDamage[side] >= health.MaxHealth * GloveShare && !IsDead ) KnockGloveOff( side );
			}
			// A glove shot during the wind-up knocks the haymaker off.
			if ( !IsDead && act == Act.Haymaker && thrown == 0 )
			{
				windupDamage += damage * scale;
				if ( windupDamage >= health.MaxHealth * HaymakerBreakShare || gloveGone[StrongSide] ) { Staggers++; Begin( Act.Stagger ); }
			}
		}
		// Rope-a-dope: under fire it sometimes covers up.
		if ( !IsDead && !Puppet && act == Act.Walk && sinceGuard > GuardCooldown && Rng.Float() < GuardChance ) Begin( Act.Guard );
		if ( gibs++ % 2 == 0 ) GibKit.Chips( Gibs, position, -direction, direction, 0.07f, 1, 0.5f );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, index is 2 or 3, scoreHit );
	}
	int gibs;
	TimeSince blockSound;

	protected override void OnDied()
	{
		RaiseKilled();
		for ( var side = 0; side < 2; side++ ) if ( !gloveGone[side] ) KnockGloveOff( side, quiet: true );
		GibKit.Burst( Gibs, body.GlobalPosition, lastShotDirection, 0.25f, 10, 0.5f );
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
