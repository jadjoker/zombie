using Godot;

/// <summary>
/// The Deep Diver's mind (user's ask: the best boss so far, intelligent, interactive, adaptive, never "on rails").
/// Three phases split by breaks it can't skip:
/// - 1, The Collector (100% to <see cref="Phase2At"/>): stomp, net, jar, flash. The air panel on its chest can be shot and
///   cracked (it leaks air), the hoses cut (they leak too and stagger it).
/// - Break: down on a knee, the tank splits (it leaks for good), bubble geysers start bursting from the sand under players
///   (they launch you; ride them), and an air line comes down from a buoy at the surface and plugs into its back.
/// - 2, Leaking (to <see cref="Phase3At"/>): the line keeps it breathing. Shoot the green coupling and the line whips away: the
///   suit vents, it panics (rests shorter) and then suffocates (<see cref="SuffocateMultiplier"/> damage while it chokes),
///   before the line comes back. Adds Trawl (the net dragged along the sand: jump it), Short Circuit (arcs run out along the
///   sand: jump them) and Specimen Release (a jar of crabs smashed; only when the players are doing well).
/// - Break: it rips off its lead weights and tears the line away, the porthole shatters (open, dark inside).
/// - 3, Drowning Man (to 0): drowning for good (it suffocates every so often), leap slams in chains, grabs a player up to
///   its eye to squeeze (mash jump, or teammates shoot the hand), quicker combos; at <see cref="LastBreathAt"/> one last grab.
/// Nothing is scripted in order: each attack is scored (range to its target, the phase, what limbs it still has, what the
/// players are doing, what it did lately) and drawn by weight. It picks its target by who hurts it most, who is near and
/// who is alone, and goes easy on a player nearly dead. A pressure gauge (<see cref="Pressure"/>, how the fight is going for
/// the players) shortens or lengthens its rests, its combos, its adds and its windows. Shot hard in one weak spot while it
/// rests, it covers it with a hand (<see cref="GuardBlock"/>). Lose the net arm: no net or trawl, it barges instead; the left
/// hand: no jars or grabs; a boot: it stomps with the other or pounds the sand with its fists; legs hurt: shorter leaps.
/// </summary>
public partial class DeepDiver
{
	// ---- Phases ----
	public const float Phase2At = 0.7f, Phase3At = 0.4f, LastBreathAt = 0.1f;
	public float BreakTime = 4.6f, BreakHit = 1.3f, BreakMultiplier = 1.5f;
	public int Phase { get; private set; } = 1;
	/// <summary> When the latest phase began (the HUD's banner). </summary>
	public double PhaseAt { get; private set; } = -99;
	public static readonly string[] PhaseNames = { "THE COLLECTOR", "LEAKING", "DROWNING MAN" };
	public string PhaseName => PhaseNames[Math.Clamp( Phase - 1, 0, 2 )];

	/// <summary> What the players should be doing right now, for the HUD under its bar (playtest: hard to follow the phases). </summary>
	public string Objective => act switch
	{
		Act.Arrive => "Get clear of the ring!",
		Act.Break => "He's breaking: free damage, shoot him!",
		Act.Suffocate => "He's choking: unload on him, every hit counts more!",
		Act.Dead => "",
		_ => Phase switch
		{
			1 when GlassGone => "His porthole is open: shoot inside!",
			1 when PanelCracked => "Shoot his air hoses to flood his helmet",
			1 => "Shoot his air hoses and the gauge on his chest",
			2 when LineOn => "Shoot the green coupling on his back to cut his air",
			2 when lineState == 1 => "His air line is coming back down: get ready",
			2 => "His air is cut: keep shooting, he will choke soon",
			_ => "He's drowning: shoot into the porthole. Grabbed? Mash jump",
		},
	};

	/// <summary> Its last attack drawn (tests). </summary>
	public string LastPick;
	bool lastBreath;
	public static int Breaks, Suffocations, LinesCut, LinesBack, PanelsCracked, Guards, Combos;

	// ---- Air ----
	/// <summary> The air in its suit, 0 to 1 (the chest panel shows it). At 0 it suffocates. </summary>
	public float Air { get; private set; } = 1f;
	public float HoseLeak = 0.008f, PanelLeak = 0.006f, TankLeak = 0.02f, CouplingLeak = 0.07f, DrownLeak = 0.025f, LineFill = 0.08f;
	public float SuffocateTime = 5.5f, SuffocateMultiplier = 1.6f, AirAfterGasp = 0.8f;
	public float PanelShare = 0.022f, CouplingShare = 0.02f, PanelMultiplier = 1.2f, CouplingMultiplier = 1.5f;
	public bool PanelCracked { get; private set; }
	public bool TankSplit { get; private set; }
	/// <summary> The air line plugged in (phase 2). </summary>
	public bool LineOn { get; private set; }
	/// <summary> Phase 3: the line torn away for good. </summary>
	public bool LineGone { get; private set; }
	/// <summary> The line is cut and the suit venting: it panics. </summary>
	public bool Frantic => Phase == 2 && TankSplit && !LineOn && !LineGone && lineState != 1;
	float panelTaken, couplingTaken;

	// ---- The director ----
	/// <summary> How the fight is going for the players: 0 struggling, 0.5 even, 1 cruising. </summary>
	public float Pressure { get; private set; } = 0.5f;
	/// <summary> Forces <see cref="Pressure"/> (tests). </summary>
	public float? PressureOverride;
	/// <summary> The fight length the director aims for (s), from the damage it takes. </summary>
	public float TargetFight = 200f;
	float takenTick, takenRate;
	int combo;

	// ---- Targeting ----
	PlayerSurvivor target, lastTarget;
	readonly Dictionary<PlayerSurvivor, (float Value, double At)> threat = new();
	readonly List<string> recent = new();
	readonly float[] scores = new float[16];
	public static readonly Dictionary<string, int> Picks = new();

	// ---- Guard ----
	readonly float[] spotHeat = new float[13];
	public int GuardIndex { get; private set; } = -1;
	int guardArm;
	TimeSince sinceGuard = 99f;
	TimeSince guardFor;
	public float GuardTime = 2.4f, GuardCooldown = 9f, GuardHeat = 0.006f, GuardBlock = 0.25f;

	/// <summary> The player it is after. </summary>
	public PlayerSurvivor Target => target is not null && IsInstanceValid( target ) && target.IsAlive ? target : Nearest;

	/// <summary> Seconds since a damage value was added, decayed (who hurts it most, lately). </summary>
	float Threat( PlayerSurvivor p ) => threat.TryGetValue( p, out var t ) ? t.Value * MathF.Exp( -(float)(Clock.Now - t.At) / 8f ) : 0f;

	void NoteThreat( PlayerSurvivor shooter, float damage )
	{
		takenTick += damage;
		if ( shooter is null ) return;
		threat[shooter] = (Threat( shooter ) + damage, Clock.Now);
	}

	/// <summary> Host, each frame: the phase, the air, the director, the guard. Returns true when a break or a choke took over. </summary>
	bool Mind( float dt )
	{
		if ( act is Act.Arrive or Act.Dead ) return false;
		Direct( dt );
		for ( var i = 0; i < spotHeat.Length; i++ ) spotHeat[i] *= MathF.Exp( -dt / 1.5f );
		if ( GuardIndex >= 0 && ((float)guardFor > GuardTime || act != Act.Walk || armGone[guardArm] > 0) ) EndGuard();
		// The breaks: wait for a leap or a grab to finish.
		var f = health.Fraction;
		var canBreak = act is not (Act.Break or Act.Leap or Act.Grab or Act.Suffocate or Act.Anchor);
		if ( canBreak && Phase == 1 && f <= Phase2At ) { StartBreak( 2 ); return true; }
		if ( canBreak && Phase == 2 && f <= Phase3At ) { StartBreak( 3 ); return true; }
		if ( !lastBreath && Phase == 3 && f <= LastBreathAt && act is Act.Walk or Act.Stagger )
		{
			lastBreath = true;
			Say( "ONE LAST BREATH" );
			Sfx.Play( "queen_scream", PortholeAt, 1.4f, 0.4f );
			var who = MostThreat();
			if ( who is not null ) target = who;
			// Far off, it hooks them in instead of grabbing at air.
			var far = target is not null && (target.RealPosition - GlobalPosition).Flat().Length() > 14f;
			Begin( far && AnyHand ? Act.Anchor : HasJarHand ? Act.Grab : Act.Leap );
			return true;
		}
		Breathe( dt );
		return act is Act.Suffocate or Act.Break;
	}

	void Breathe( float dt )
	{
		var leak = 0f;
		for ( var s = 0; s < 2; s++ ) if ( hoseCut[s] ) leak += HoseLeak;
		if ( PanelCracked ) leak += PanelLeak;
		if ( TankSplit ) leak += TankLeak;
		if ( Frantic ) leak += CouplingLeak;
		// Drowning (phase 3): one steady leak, the rest no longer matter.
		if ( LineGone ) leak = DrownLeak;
		if ( LineOn ) leak -= LineFill;
		if ( act == Act.Suffocate ) leak = 0f;
		Air = MathX.Clamp( Air - leak * dt, 0f, 1f );
		if ( Air <= 0f && act is not (Act.Suffocate or Act.Break or Act.Leap or Act.Grab or Act.Anchor) ) Suffocate();
	}

	/// <summary> The pressure gauge: damage taken against what a fight of <see cref="TargetFight"/> needs, and the players' state. </summary>
	void Direct( float dt )
	{
		var k = 1f - MathF.Exp( -dt / 20f );
		takenRate += (takenTick / MathF.Max( dt, 0.001f ) - takenRate) * k;
		takenTick = 0f;
		if ( PressureOverride is float forced ) { Pressure = forced; return; }
		var expected = health.MaxHealth / TargetFight;
		int count = 0, down = 0;
		var hurt = 0f;
		foreach ( var p in PlayerSurvivor.All )
		{
			count++;
			if ( !p.IsAlive ) { down++; continue; }
			hurt += 1f - (p.Health?.Fraction ?? 1f);
		}
		if ( count == 0 ) return;
		var alive = count - down;
		var good = MathX.Clamp( 0.5f + 0.35f * (takenRate / MathF.Max( 1f, expected ) - 1f), 0f, 1f );
		var want = MathX.Clamp( good + 0.1f - 0.6f * down / (float)count - 0.4f * (alive > 0 ? hurt / alive : 1f), 0f, 1f );
		Pressure = MathX.Lerp( Pressure, want, 1f - MathF.Exp( -dt / 6f ) );
	}

	public float[] PhaseRest = { 0.4f, 0.33f, 0.27f };

	/// <summary> The rest before its next attack: <see cref="BossPace"/>, shorter as the players do well, in later phases and when panicking. </summary>
	float Rest()
	{
		// (Playtest: one attack every eight seconds was no threat. About half the usual boss rest, less each phase.)
		var rest = BossPace.Next() * PhaseRest[Phase - 1] * (Enraged ? 0.9f : 1f) * MathX.Lerp( 1.2f, 0.8f, Pressure ) * (Frantic ? 0.6f : 1f);
		// It chains a quick follow-up now and then, more in later phases.
		var chance = 0.1f + (Phase - 1) * 0.2f + Pressure * 0.2f - 0.1f;
		if ( combo < 2 && Rng.Float() < chance ) { combo++; Combos++; return Rng.Float( 0.4f, 0.8f ); }
		combo = 0;
		return rest;
	}

	// ---- Choosing ----

	PlayerSurvivor MostThreat()
	{
		PlayerSurvivor best = null;
		var top = -1f;
		foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive && Threat( p ) > top ) { top = Threat( p ); best = p; }
		return best;
	}

	/// <summary> Who to go after: whoever hurts it most, the near and the lone; not the same one every time; easy on the nearly dead. </summary>
	PlayerSurvivor ChooseTarget()
	{
		PlayerSurvivor best = null;
		var bestScore = float.MinValue;
		var alive = 0;
		var top = 1f;
		foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive ) { alive++; top = MathF.Max( top, Threat( p ) ); }
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive ) continue;
			var d = (p.RealPosition - GlobalPosition).Flat().Length();
			var mate = 60f;
			foreach ( var q in PlayerSurvivor.All ) if ( q != p && q.IsAlive ) mate = MathF.Min( mate, q.RealPosition.DistanceTo( p.RealPosition ) );
			var s = 1.1f * Threat( p ) / top + 0.8f * (1f - MathF.Min( d, 45f ) / 45f) + 0.3f * MathF.Min( mate, 30f ) / 30f + Rng.Float( 0f, 0.35f );
			if ( p == lastTarget && alive > 1 ) s -= 0.3f;
			if ( alive > 1 && (p.Health?.Fraction ?? 1f) < 0.3f ) s -= 0.7f * (1f - Pressure);
			if ( p.Controller is { Scripted: true } ) s -= 1f;
			if ( s > bestScore ) { bestScore = s; best = p; }
		}
		return best;
	}

	bool AnyHand => armGone[0] == 0 || armGone[1] == 0;
	bool AnyArm => armGone[0] < 2 || armGone[1] < 2;
	bool CanStomp => legGone[StompFoot] == 0 && legGone[1 - StompFoot] < 2;

	/// <summary> 1 inside [lo, hi], falling off closer than lo and out to 0.15 at far. </summary>
	static float Range( float d, float lo, float hi, float far ) =>
		d < lo ? MathX.Lerp( 0.3f, 1f, d / MathF.Max( lo, 0.01f ) ) : d <= hi ? 1f : d >= far ? 0.15f : MathX.Lerp( 1f, 0.15f, (d - hi) / (far - hi) );

	/// <summary> How much it wants a move right now against this target (0: it can't). </summary>
	float Want( string move, PlayerSurvivor prey, float d )
	{
		switch ( move )
		{
			case "stomp": return CanStomp ? (Phase == 3 ? 0.6f : 1f) * Range( d, 0f, 9f, 16f ) : 0f;
			case "net": return HasNet ? 1.1f * Range( d, 5f, 13f, 18f ) : 0f;
			case "jar":
			{
				if ( !HasJarHand ) return 0f;
				var held = 0;
				foreach ( var j in SpecimenJar.All ) if ( j.Diver == this && j.Held is not null ) held++;
				return (Range( d, 12f, 40f, 60f ) + (d > 16f ? 0.4f : 0f)) * (held > 0 ? 0.4f : 1f) * (Phase == 3 ? 0.6f : 1f);
			}
			case "flash":
			{
				if ( GlassGone ) return 0f;
				var looking = 0;
				foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive && p.Controller is { } c && Looking( c, PortholeAt ) ) looking++;
				return 0.7f * (1f + 0.5f * looking) * (Phase == 3 ? 0.7f : 1f);
			}
			case "trawl":
			{
				if ( Phase < 2 || !HasNet ) return 0f;
				var near = 0;
				foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive && (p.RealPosition - GlobalPosition).Flat().Length() < 22f ) near++;
				return 1.2f * Range( d, 6f, 20f, 28f ) * (1f + 0.3f * MathF.Max( 0, near - 1 ));
			}
			case "short":
			{
				if ( Phase < 2 || !AnyHand ) return 0f;
				var still = prey.Controller is { } c ? MathX.Clamp( 1f - c.Velocity.Flat().Length() / 4f, 0f, 1f ) : 0f;
				return 0.9f + 0.6f * still;
			}
			case "release":
				if ( Phase < 2 || !AnyHand || (float)sinceRelease < 25f || Pressure < 0.5f || AddsAlive() >= AddCap ) return 0f;
				return 0.6f + Pressure;
			// Leaps and charges close the gap on a player who runs (from phase 1 now: playtest, you could just walk away).
			case "leap": return Phase == 1 ? (d > 16f ? 0.9f * Range( d, 18f, 35f, 50f ) : 0f) : (Phase == 2 ? 1.1f : 1.4f) * Range( d, 10f, 35f, 50f );
			case "grab": return Phase < 3 || !HasJarHand ? 0f : 1.5f * Range( d, 0f, 12f, 20f );
			case "barge": return HasNet ? (d > 12f ? 0.8f * Range( d, 14f, 28f, 36f ) : 0f) : 1.2f * Range( d, 7f, 22f, 30f );
			case "swipe": return AnyArm ? 1.3f * Range( d, 0f, 7.5f, 12f ) : 0f;
			case "anchor": return AnyHand && d > 12f ? (Phase == 1 ? 1.1f : 1.25f) * Range( d, 16f, 40f, 55f ) : 0f;
			case "pound": return !AnyArm || (Phase == 1 && CanStomp) ? 0f : (CanStomp ? 0.5f : 1.4f) * Range( d, 0f, 9f, 14f );
		}
		return 0f;
	}

	/// <summary> Scores every move, then draws one by weight (squared, so the best usually wins, not always). </summary>
	string Pick( PlayerSurvivor prey )
	{
		var d = (prey.RealPosition - GlobalPosition).Flat().Length();
		var total = 0f;
		for ( var i = 0; i < Attacks.Length; i++ )
		{
			var s = Want( Attacks[i], prey, d );
			if ( s > 0f )
			{
				if ( recent.Count > 0 && recent[0] == Attacks[i] ) s *= 0.12f;
				else if ( recent.Count > 1 && recent[1] == Attacks[i] ) s *= 0.45f;
				else if ( recent.Count > 2 && recent[2] == Attacks[i] ) s *= 0.75f;
				if ( Frantic && Attacks[i] is "stomp" or "trawl" or "barge" or "pound" or "short" ) s *= 1.4f;
				s *= Rng.Float( 0.75f, 1.25f );
			}
			scores[i] = s * s;
			total += scores[i];
		}
		var pick = GlassGone ? (AnyArm ? "pound" : CanStomp ? "stomp" : "leap") : "flash";
		if ( total > 0f )
		{
			var r = Rng.Float() * total;
			for ( var i = 0; i < Attacks.Length; i++ ) { r -= scores[i]; if ( r <= 0f && scores[i] > 0f ) { pick = Attacks[i]; break; } }
		}
		recent.Insert( 0, pick );
		if ( recent.Count > 3 ) recent.RemoveAt( 3 );
		Picks[pick] = Picks.GetValueOrDefault( pick ) + 1;
		LastPick = pick;
		return pick;
	}

	/// <summary> Tests: what it would pick against a player now. </summary>
	public string PickFor( PlayerSurvivor p ) => Pick( p );

	// ---- Guarding a weak spot ----

	void HeatSpot( int index, float damage )
	{
		if ( index < 0 || index >= spotHeat.Length ) return;
		spotHeat[index] += damage;
		if ( Puppet || act != Act.Walk || GuardIndex >= 0 || (float)sinceGuard < GuardCooldown * MathX.Lerp( 1.3f, 0.7f, Pressure ) ) return;
		if ( !(index is HoseLIndex or HoseRIndex or CouplingIndex or PanelIndex || (index == EyeIndex && GlassGone)) ) return;
		if ( spotHeat[index] < health.MaxHealth * GuardHeat ) return;
		var prefer = index is HoseRIndex or CouplingIndex ? 1 : 0;
		var arm = armGone[prefer] == 0 ? prefer : armGone[1 - prefer] == 0 ? 1 - prefer : -1;
		if ( arm < 0 ) return;
		GuardIndex = index;
		guardArm = arm;
		guardFor = 0f;
		Guards++;
		Sfx.Play( "hull_groan", ChestAt, 0.8f, 1.3f );
	}

	void EndGuard() { GuardIndex = -1; sinceGuard = 0f; }

	/// <summary> Where a guarding hand goes (diver space) to cover the spot. </summary>
	Vector3 GuardGoal( int index, int arm )
	{
		var x = arm == 0 ? -1f : 1f;
		return index switch
		{
			HoseLIndex or HoseRIndex => new Vector3( (index == HoseLIndex ? -1.6f : 1.6f), 16.2f, -1.2f ),
			CouplingIndex => new Vector3( x * 1.2f, 14.2f, -2.6f ),
			PanelIndex => new Vector3( x * 0.3f, 13.2f, 3.1f ),
			_ => new Vector3( x * 0.4f, 15.2f, 3.4f ),
		};
	}

	// ---- Breaks and choking ----

	void StartBreak( int phase )
	{
		Phase = phase;
		PhaseAt = Clock.Now;
		Breaks++;
		ReleaseScooped();
		ReleaseGrab( false );
		EndGuard();
		combo = 0;
		Begin( Act.Break );
	}

	void Suffocate()
	{
		Suffocations++;
		ReleaseScooped();
		ReleaseGrab( false );
		EndGuard();
		Begin( Act.Suffocate );
	}

	/// <summary> Tests: choke now. </summary>
	public void Choke() { if ( !Puppet && !IsDead ) Suffocate(); }

	float SuffocateFor => SuffocateTime * MathX.Lerp( 1.15f, 0.85f, Pressure );

	/// <summary> Host and joiners: the break's beats by time. </summary>
	void BreakBeats( float a )
	{
		if ( !struck && a >= BreakHit )
		{
			struck = true;
			if ( Phase == 2 ) SplitTank();
			else { RipWeights(); TearLine(); if ( !GlassGone ) Shatter(); }
		}
		if ( !roaredBreak && a >= BreakTime - 1.1f )
		{
			roaredBreak = true;
			Sfx.Play( "queen_scream", PortholeAt, 1.3f, Phase == 3 ? 0.38f : 0.5f );
			Sfx.Play( "hull_groan", PortholeAt, 1.8f, 0.5f );
			ShakeNear( ChestAt, 0.5f, 70f );
			for ( var i = 0; i < 16; i++ ) GpuFx.Bubble( PortholeAt + Rng.InSphere( 1.5f ), Rng.Float( 0.15f, 0.35f ), 0f, Rng.Float( 1.2f, 2.2f ) );
		}
	}
	bool roaredBreak;

	void SplitTank()
	{
		if ( TankSplit ) return;
		TankSplit = true;
		var tank = chest?.GetNodeOrNull<Node3D>( "Tank" );
		Say( "HIS TANK SPLIT: THE SAND IS VENTING" );
		Sfx.Play( "missile_boom", ChestAt, 1.2f, 0.6f );
		Sfx.Play( "diver_hiss", ChestAt, 1.6f, 0.7f );
		if ( tank is null ) return;
		DiverAirBurst.Spawn( GetTree().CurrentScene, tank.GlobalPosition - Forward * 1.5f, 3.6f, 1f );
		var back = (tank.GlobalBasis * Vector3.Back).Normalized();
		fires.Add( DiverVent.On( tank, new Vector3( -0.7f, 0.9f, 1.2f ), 1.5f, DiverVent.Kind.Air, (back + Vector3.Left * 0.4f).Normalized() ) );
	}

	/// <summary> Phase 3: the lead weights torn off the boots, thudding into the sand. It is lighter now: it leaps. </summary>
	void RipWeights()
	{
		Say( "HE TORE OFF HIS WEIGHTS: THE DROWNING MAN" );
		var scene = GetTree().CurrentScene;
		for ( var s = 0; s < 2; s++ )
		{
			if ( legGone[s] > 0 ) continue;
			var at = FootAt( s );
			DiverVent.Sparkle( at + Vector3.Up * 1.5f, Vector3.Up, 14 );
			SeaStir.Blast( at with { Y = ground }, 1f );
			Sfx.Play( "shield_break", at, 1f, 0.55f );
			var block = new MeshInstance3D { Name = "Lead Weight", Mesh = new BoxMesh { Size = new Vector3( 1.6f, 1f, 2.4f ) }, MaterialOverride = Sculpt.Paint( new Color( 0.22f, 0.23f, 0.25f ), 0.7f, 0.3f ) };
			scene.AddChild( block );
			block.GlobalPosition = at + Vector3.Up * 1.2f + GlobalBasis.X * (s == 0 ? -1.4f : 1.4f);
			block.Rotation = new Vector3( Rng.Float( -0.3f, 0.3f ), Rng.Float( 0f, 3f ), Rng.Float( -0.3f, 0.3f ) );
			var land = block.GlobalPosition with { Y = GroundAt( block.GlobalPosition ) + 0.4f };
			var t = block.CreateTween();
			t.TweenProperty( block, "global_position", land, 0.45f ).SetEase( Tween.EaseType.In ).SetTrans( Tween.TransitionType.Quad );
			t.TweenCallback( Callable.From( () => { if ( IsInstanceValid( block ) ) { Sfx.Play( "kraken_slam", block.GlobalPosition, 0.8f, 1.5f ); SeaStir.SiltRing( block.GlobalPosition, 1f ); } } ) );
			t.TweenInterval( 12f );
			t.TweenCallback( Callable.From( () => { if ( IsInstanceValid( block ) ) block.QueueFree(); } ) );
		}
	}

	/// <summary> Dev menu and tests: jump to a phase (its health set just under the line). </summary>
	public void SkipToPhase( int phase )
	{
		if ( IsDead || Puppet || phase <= Phase ) return;
		var to = phase == 2 ? Phase2At : Phase3At;
		health.Current = MathF.Min( health.Current, health.MaxHealth * (to - 0.005f) );
		if ( act == Act.Arrive ) Begin( Act.Walk );
	}

	/// <summary> Dev menu and tests: crack the chest panel. </summary>
	public void CrackPanel()
	{
		if ( PanelCracked ) return;
		PanelCracked = true;
		PanelsCracked++;
		Say( "HIS AIR GAUGE IS CRACKED" );
		var at = chest is not null ? chest.ToGlobal( new Vector3( 0f, 0.75f, -2.6f ) ) : ChestAt;
		DiverVent.Sparkle( at, ChestFront, 16 );
		Sfx.Play( "shield_break", at, 1f, 1.2f );
		Sfx.Play( "diver_hiss", at, 0.9f, 1.3f );
		if ( chest is not null ) fires.Add( DiverVent.On( chest, new Vector3( 0.9f, 0.7f, -2.7f ), 0.7f, DiverVent.Kind.Air, ChestFront ) );
		if ( panelPart is not null && IsInstanceValid( panelPart ) ) panelPart.QueueFree();
		panelPart = null;
	}
	CreaturePart panelPart;

	/// <summary> The chest panel's hit sphere (made with the build). </summary>
	void BuildPanelPart()
	{
		panelPart = CreaturePart.Create( this, PanelIndex, "Diver Air Panel", 1.1f );
		chest.AddChild( panelPart );
		panelPart.Position = new Vector3( 0f, 0.6f, -2.7f );
	}
}

public partial class DeepDiver
{
	// ---- Online: the phase, the air, the line, the guard, the hop, the grab, the geysers ----

	void WriteMore( List<float> s )
	{
		s.Add( Phase ); s.Add( Air ); s.Add( lineState ); s.Add( lineT );
		s.Add( (PanelCracked ? 1 : 0) + (TankSplit ? 2 : 0) + (LineGone ? 4 : 0) + (LineOn ? 8 : 0) );
		s.Add( GuardIndex ); s.Add( guardArm ); s.Add( shortLines ); s.Add( hopStart );
		s.Add( leapTo.X ); s.Add( leapTo.Y ); s.Add( leapTo.Z );
		s.Add( grabbed?.Controller is not null ? 1 : 0 );
		NetCreatures.WritePeer( s, grabbed?.Controller is { } c ? (c.IsRemote ? c.PeerId : Net.Me) : 0 );
		s.Add( Striding ); s.Add( hookSpot.X ); s.Add( hookSpot.Y ); s.Add( hookSpot.Z ); s.Add( reelStart );
		var n = 0;
		foreach ( var g in DiverGeyser.All ) if ( g.Owner_ == this && n < 3 ) n++;
		s.Add( n );
		foreach ( var g in DiverGeyser.All )
		{
			if ( g.Owner_ != this || n-- <= 0 ) continue;
			s.Add( g.GlobalPosition.X ); s.Add( g.GlobalPosition.Y ); s.Add( g.GlobalPosition.Z ); s.Add( g.Age );
		}
	}

	void ReadMore( ReadOnlySpan<float> s, int at )
	{
		if ( s.Length < at + 21 ) return;
		var phase = (int)s[at];
		if ( phase > Phase ) { Phase = phase; PhaseAt = Clock.Now; }
		Air = s[at + 1];
		var state = (int)s[at + 2];
		var flags = (int)s[at + 4];
		if ( (flags & 1) != 0 && !PanelCracked ) CrackPanel();
		if ( (flags & 2) != 0 ) TankSplit = true;
		if ( state != lineState )
		{
			if ( state is 1 or 2 && lineState is 0 or 3 ) { BuildLine(); lineState = state; lineT = state == 1 ? s[at + 3] : 0f; if ( state == 2 ) PlugIn(); }
			else if ( state == 2 ) PlugIn();
			else if ( state is 0 or 3 && lineState is 1 or 2 ) CutLine( (flags & 4) != 0 );
		}
		LineOn = (flags & 8) != 0;
		if ( (flags & 4) != 0 ) LineGone = true;
		GuardIndex = (int)s[at + 5];
		guardArm = Math.Clamp( (int)s[at + 6], 0, 1 );
		shortLines = (int)s[at + 7];
		hopStart = s[at + 8];
		leapTo = new Vector3( s[at + 9], s[at + 10], s[at + 11] );
		var peer = NetCreatures.ReadPeer( s, at + 13 );
		var who = s[at + 12] < 0.5f ? null : PlayerSurvivor.All.FirstOrDefault( p => p.Controller is { } c && (c.IsRemote ? c.PeerId : Net.Me) == peer );
		if ( who != grabbed )
		{
			if ( grabbed is not null && grabbed == PlayerSurvivor.Local && grabbed.Controller is { } lc ) lc.Scripted = false;
			grabbed = who;
		}
		Striding = s[at + 15];
		hookSpot = new Vector3( s[at + 16], s[at + 17], s[at + 18] );
		reelStart = s[at + 19];
		var k = at + 20;
		var n = (int)s[k++];
		for ( var i = 0; i < n && k + 3 < s.Length; i++, k += 4 )
		{
			var pos = new Vector3( s[k], s[k + 1], s[k + 2] );
			var have = false;
			foreach ( var g in DiverGeyser.All ) if ( g.Owner_ == this && g.GlobalPosition.DistanceSquaredTo( pos ) < 2f ) have = true;
			if ( !have ) DiverGeyser.Spawn( GetTree().CurrentScene, pos, this, false, s[k + 3] );
		}
	}
}
