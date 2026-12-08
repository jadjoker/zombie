using Godot;

/// <summary>
/// The Lantern Mother's third phase (user's ask 12/8: she goes hard like the Queen and Poseidon). At <see cref="SunAt"/> of
/// her health she rises as the Drowned Sun: her lure swells into a small sun and the Abyss goes dark for the rest of the
/// fight (shooting the lure no longer relights it; her light is the only real one). Four new moves join her bag:
/// - Will-o'-Wisps: false lures drift out of hers and home in on players, bursting on contact; shoot them (parts 40+).
/// - Abyssal Gulp: she gapes and inhales, dragging players in front of her to her mouth (triple damage while open), then
///   spits a spray of bone shards in a cone (cover stops it).
/// - Spore Fall: flares rise off her lure and glowing spores fall where rings mark the floor (only under open water).
/// - Dark Hunt: she goes dark and strikes from behind three times; a robot's lantern flickers when she is near, and her
///   lure flashes just before each strike.
/// At <see cref="LastLightAt"/> the Last Light: she curls round her lure as it charges; <see cref="LastLightShare"/> of her
/// health shot into it breaks the charge and stuns her (<see cref="StunTime"/>, everything takes more), else it blasts
/// everyone who can see it (hide behind rock). She can try again after <see cref="LastLightAgain"/>.
/// Everything stays in the cavern: wisps keep under the roof and out of the rock, spores fall only where nothing is above.
/// </summary>
public partial class LanternMother
{
	public const float SunAt = 0.25f, LastLightAt = 0.1f;   // user's ask 12/8: 10% (was 6%)
	public bool Sun { get; private set; }
	/// <summary> 1 to 3 (the boss song plays faster in each). </summary>
	public int Phase => Sun ? 3 : Unveiled ? 2 : 1;

	// The Drowned Sun.
	public const float SunriseTime = 3f, RiseAt = 1.4f;
	// Will-o'-Wisps.
	public const int WispCount = 8, WispIndex = 40;
	public float WispSpeed = 6.5f, WispLife = 10f, WispDamage = 22f, WispHealth = 120f, WispReach = 1.5f;
	// Abyssal Gulp.
	public const float GulpWindUp = 0.9f, GulpTime = 3.2f;
	public float GulpRange = 24f, GulpCone = 55f, GulpPull = 4.5f, GulpBiteDamage = 45f, SpitRange = 20f, SpitCone = 35f, SpitDamage = 26f;
	// Spore Fall.
	public const float SporeCast = 1f, SporeWarn = 1.6f, SporeHeight = 9f;
	public const int SporesPerPlayer = 4, SporesLoose = 4, MaxSpores = 16;
	public float SporeRadius = 2.6f, SporeDamage = 32f;
	// Dark Hunt.
	public const int HuntStrikes = 3;
	public const float StrikeEvery = 2.1f, StrikeTell = 0.55f;
	public float HuntDamage = 34f;
	// The Last Light.
	public const float LastLightTime = 7f, StunTime = 4.5f, LastLightAgain = 25f;
	public float LastLightShare = 0.03f, LastLightDamage = 75f, LastLightReach = 60f, StunMultiplier = 1.5f;

	/// <summary> Tests: what she has done in her third phase. </summary>
	public static int Sunrises, WispCasts, WispsPopped, WispHits, Gulps, GulpBites, SpitHits, SporeFalls, SporeHits, Hunts, HuntHits, LastLights, LastLightBlasts, LastLightHits, Stuns;

	/// <summary> The local robot's lantern flickers this much (0 to 1) while she hunts near it. </summary>
	public static float LanternFlicker { get; private set; }

	readonly MotherWisp[] wisps = new MotherWisp[WispCount];
	readonly List<Vector3> sporeSpots = new();
	readonly List<SporeDrop> spores = new();
	int sporeCast, sporeMade;
	int strikes;
	bool striking;
	double lastLightReady;
	readonly List<PlayerSurvivor> strikeHit = new();

	static readonly Act[] SunMoves = { Act.Wisps, Act.Gulp, Act.Spores, Act.Hunt };

	/// <summary> Tests: wisps out, where one is. </summary>
	public int WispsUp { get { var n = 0; foreach ( var w in wisps ) if ( w is not null && IsInstanceValid( w ) && !w.Popped ) n++; return n; } }
	public MotherWisp Wisp( int i ) => wisps[i] is { } w && IsInstanceValid( w ) && !w.Popped ? w : null;
	public IReadOnlyList<Vector3> SporeSpots => sporeSpots;
	public bool InLastLight => act == Act.LastLight;

	/// <summary> Swim checks: the Drowned Sun at a quarter, the Last Light near the end. True if a move began. </summary>
	bool SunChecks()
	{
		if ( Unveiled && !Sun && health.Fraction <= SunAt ) { Begin( Act.Sunrise ); return true; }
		if ( Sun && health.Fraction <= LastLightAt && Clock.Now >= lastLightReady ) { Begin( Act.LastLight ); return true; }
		return false;
	}

	Act SunPick()
	{
		var pool = new List<Act> { Act.Lure, Act.Lunge, Act.Hooks, Act.Breath };
		foreach ( var m in SunMoves ) { pool.Add( m ); pool.Add( m ); }
		if ( Broodlings() < MaxBrood ) pool.Add( Act.Brood );
		pool.RemoveAll( x => x == last );
		return pool[Rng.Int( 0, pool.Count - 1 )];
	}

	void BeginSun( Act next )
	{
		switch ( next )
		{
			case Act.Sunrise: Say( "THE DROWNED SUN" ); Sfx.Play( "mother_roar", GlobalPosition, 1.7f, 0.55f ); break;
			case Act.Wisps: Say( "WILL-O'-WISPS" ); Sfx.Play( "mother_lure", GlobalPosition, 1.3f, 1.4f ); break;
			case Act.Gulp: Say( "ABYSSAL GULP" ); Sfx.Play( "mother_roar", GlobalPosition, 1.4f, 0.75f ); break;
			case Act.Spores: Say( "SPORE FALL" ); Sfx.Play( "mother_brood", GlobalPosition, 1.2f, 1.4f ); break;
			case Act.Hunt: Say( "DARK HUNT" ); Sfx.Play( "mother_snuff", GlobalPosition, 1.4f, 0.6f ); strikes = 0; striking = false; break;
			case Act.LastLight: LastLights++; Say( "THE LAST LIGHT. SHOOT HER LURE" ); Sfx.Play( "mother_roar", GlobalPosition, 1.8f, 0.5f ); break;
			case Act.Stunned: Stuns++; Say( "HER LIGHT IS BROKEN. HIT HER" ); Sfx.Play( "mother_snuff", LureAt, 1.5f, 1.6f ); break;
		}
	}

	/// <summary> The host's brain for the new moves (from Think's switch). </summary>
	void SunThink( PlayerSurvivor prey, float a, float dt, ref Vector3 wish, ref float hover )
	{
		switch ( act )
		{
			case Act.Sunrise:
				hover = HoverHeight + 1.5f;
				if ( !struck && a >= RiseAt ) { struck = true; Risen(); }
				if ( a >= SunriseTime ) Done( 1.5f );
				break;
			case Act.Wisps:
				if ( prey is not null ) { wish = Circle( prey, dt ) * 0.5f; }
				if ( !struck && a >= 0.9f ) { struck = true; WispCasts++; Wisps( true ); }
				if ( struck && (WispsUp == 0 || a > WispLife + 1f) ) { PopWisps( false ); Done(); }
				break;
			case Act.Gulp:
				Gulp( prey, a, dt );
				break;
			case Act.Spores:
				if ( prey is not null ) wish = Circle( prey, dt ) * 0.4f;
				if ( !struck && a >= SporeCast ) { struck = true; SporeFalls++; CastSpores(); }
				if ( a >= SporeCast + SporeWarn + 1.2f ) Done();
				break;
			case Act.Hunt:
				wish = Hunt( prey, a, dt, ref hover );
				break;
			case Act.LastLight:
			{
				// Up over the hub, curled round her lure.
				hover = HoverHeight + 3f;
				var flat = GlobalPosition.Flat();
				wish = Toward( Keep( flat.IsNearlyZero() ? Vector3.Right : flat.Normalized() * 11f ), SwimSpeed );
				if ( prey is not null ) Face( (prey.RealPosition - GlobalPosition).Flat(), 1f, dt );
				if ( a >= LastLightTime ) { Blast( true ); lastLightReady = Clock.Now + LastLightAgain; Done(); }
				break;
			}
			case Act.Stunned:
				hover = HoverHeight - 1f;
				if ( a >= StunTime ) { lastLightReady = Clock.Now + LastLightAgain; Done( 1f ); }
				break;
		}
	}

	// ---- The Drowned Sun ----

	void Risen()
	{
		if ( !Sun ) Sunrises++;
		Sun = true;
		darkUntil = Clock.Now + 3600;   // dark for the rest of the fight
		skylightOutUntil = Clock.Now + 3600;
		SwimSpeed *= 1.12f;
		lureFlickerUntil = -9;
		Sfx.Play( "mother_unveil", LureAt, 1.7f, 0.7f );
		AlienBlast.Spawn( GetTree().CurrentScene, LureAt, 2.2f );
		SeaStir.Push( GlobalPosition, 14f, 1f );
		foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive && p.RealPosition.DistanceTo( GlobalPosition ) < 40f ) p.Juice?.Shake( 0.8f );
	}

	// ---- Will-o'-Wisps ----

	void Wisps( bool harm )
	{
		PopWisps( false );
		Sfx.Play( "mother_hooks", LureAt, 1.2f, 1.6f );
		for ( var i = 0; i < WispCount; i++ )
		{
			var ang = i * MathF.Tau / WispCount + Rng.Float( -0.2f, 0.2f );
			var dir = new Vector3( MathF.Cos( ang ), Rng.Float( 0.2f, 0.6f ), MathF.Sin( ang ) ).Normalized();
			wisps[i] = MotherWisp.Make( this, i, LureAt, dir * Rng.Float( 5f, 8f ), harm && !Puppet );
		}
	}

	void PopWisps( bool loud )
	{
		for ( var i = 0; i < WispCount; i++ )
		{
			if ( wisps[i] is { } w && IsInstanceValid( w ) ) { if ( loud ) w.Pop( false ); else w.QueueFree(); }
			wisps[i] = null;
		}
	}

	/// <summary> A wisp touched a player (host). </summary>
	public void WispHit( PlayerSurvivor p, Vector3 at )
	{
		WispHits++;
		if ( p.Controller is not { } c ) return;
		p.Health?.OnDamage( new DamageInfo { Damage = WispDamage, Attacker = this, Position = at, Origin = at } );
		NetPlayer.Push( c, (p.RealPosition - at).Flat().SafeNormal() * 6f + Vector3.Up * 3f );
		p.Juice?.Shake( 0.5f );
	}

	// ---- Abyssal Gulp ----

	void Gulp( PlayerSurvivor prey, float a, float dt )
	{
		if ( a < GulpWindUp )
		{
			if ( prey is not null ) { target = prey.RealPosition; Face( (prey.RealPosition - GlobalPosition).Flat(), 3f, dt ); }
			return;
		}
		if ( !struck ) { struck = true; Gulps++; Sfx.Play( "whirlpool", MouthAt, 1.5f, 0.6f ); }
		if ( a < GulpWindUp + GulpTime )
		{
			if ( prey is not null ) Face( (prey.RealPosition - GlobalPosition).Flat(), 0.8f, dt );
			var mouth = MouthAt;
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( !p.IsAlive || p.Controller is not { } c || c.Scripted || !InGulp( p ) ) continue;
				var to = mouth - (p.RealPosition + Vector3.Up);
				var d = to.Flat().Length();
				if ( d < BiteRange + 0.6f )
				{
					GulpBites++;
					bitAt = Clock.Now;
					p.Health?.OnDamage( new DamageInfo { Damage = GulpBiteDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = mouth } );
					c.Velocity = (p.RealPosition - GlobalPosition).Flat().SafeNormal() * 12f + Vector3.Up * 5f;
					p.Juice?.Shake( 1f );
					Sfx.Play( "crab_snap", mouth, 1.5f, 0.35f );
					sinceAct = GulpWindUp + GulpTime;   // straight to the spit
					return;
				}
				NetPlayer.Push( c, to.Flat() / MathF.Max( d, 0.01f ) * GulpPull * (0.7f + 0.6f * (1f - d / GulpRange)) * dt * 6f );
			}
			return;
		}
		if ( a < GulpWindUp + GulpTime + 0.5f ) return;   // the jaw snaps shut, she swells
		Spit( true );
		Done();
	}

	/// <summary> In front of her mouth, near enough, nothing solid between. </summary>
	bool InGulp( PlayerSurvivor p )
	{
		var chest = p.RealPosition + Vector3.Up;
		var to = chest - MouthAt;
		if ( to.Length() > GulpRange ) return false;
		if ( Forward.Flat().SafeNormal().Dot( to.Flat().SafeNormal() ) < MathF.Cos( MathX.Rad( GulpCone ) ) ) return false;
		return !Trace.Ray( this, MouthAt, chest, Layers.World ).Hit;
	}

	/// <summary> The spit: bone shards in a cone (every copy shows it; the host's hurts). </summary>
	void Spit( bool hurt )
	{
		var mouth = MouthAt;
		var dir = Forward;
		Sfx.Play( "anchor_slam", mouth, 1.2f, 1.4f );
		Sfx.Play( "bubble_blow", mouth, 1.4f, 0.5f );
		for ( var i = 0; i < 30; i++ )
		{
			var d = (dir + Rng.InSphere( MathF.Tan( MathX.Rad( SpitCone ) ) )).Normalized();
			GpuFx.SandPuff( mouth, d * Rng.Float( 16f, 26f ), new Color( 0.95f, 0.92f, 0.8f, 0.9f ), Rng.Float( 3f, 5f ), Rng.Float( 0.4f, 0.8f ) );
		}
		GibKit.Chips( Gibs, mouth, dir, dir, 0.3f, 4, 0.6f );
		if ( !hurt || Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var chest = p.RealPosition + Vector3.Up;
			var to = chest - mouth;
			if ( to.Length() > SpitRange || dir.Dot( to.Normalized() ) < MathF.Cos( MathX.Rad( SpitCone ) ) ) continue;
			if ( Trace.Ray( this, mouth, chest, Layers.World ).Hit ) continue;
			SpitHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = SpitDamage, Attacker = this, Position = chest, Origin = mouth } );
			NetPlayer.Push( c, to.Flat().SafeNormal() * 9f + Vector3.Up * 2f );
			p.Juice?.Shake( 0.6f );
		}
	}

	// ---- Spore Fall ----

	/// <summary> Picks the spots (host): round each player and a few loose ones, only on floor with open water above. </summary>
	void CastSpores()
	{
		sporeSpots.Clear();
		sporeCast++;
		var players = PlayerSurvivor.All.Where( p => p.IsAlive ).ToList();
		var want = players.Count * SporesPerPlayer + SporesLoose;
		for ( var tries = 0; tries < want * 6 && sporeSpots.Count < Math.Min( want, MaxSpores ); tries++ )
		{
			var k = sporeSpots.Count;
			Vector3 c;
			if ( k < players.Count * SporesPerPlayer && players.Count > 0 )
			{
				var p = players[k % players.Count];
				var ahead = p.Controller is { } pc ? pc.Velocity.Flat() * 0.6f : Vector3.Zero;
				c = p.RealPosition + ahead + (k / players.Count == 0 ? Vector3.Zero : Rng.OnSphere().Flat().SafeNormal() * Rng.Float( 2f, 5f ));
			}
			else c = Keep( GlobalPosition + Rng.OnSphere().Flat().SafeNormal() * Rng.Float( 4f, 16f ) );
			if ( SporeSpot( c ) is not { } spot ) continue;
			var near = false;
			foreach ( var s in sporeSpots ) if ( s.DistanceTo( spot ) < SporeRadius * 1.1f ) near = true;
			if ( !near ) sporeSpots.Add( spot );
		}
		MakeSpores( true );
	}

	/// <summary> The floor at `c` if a spore can fall there (floor under it, nothing over it, not in the rock). </summary>
	Vector3? SporeSpot( Vector3 c )
	{
		if ( SeaTerrain.Area == SeaTerrain.Caves && Abyss.InWall( c, 1f ) ) return null;
		var down = Trace.Ray( this, c with { Y = c.Y + 2f }, c with { Y = c.Y - 6f }, Layers.World );
		if ( !down.Hit ) return null;
		var floor = down.HitPosition;
		if ( Trace.Ray( this, floor + Vector3.Up * 0.3f, floor + Vector3.Up * SporeHeight, Layers.World ).Hit ) return null;
		return floor;
	}

	void MakeSpores( bool harm )
	{
		foreach ( var s in spores ) if ( IsInstanceValid( s ) ) s.QueueFree();
		spores.Clear();
		sporeMade = sporeCast;
		var lure = LureAt;
		for ( var i = 0; i < sporeSpots.Count; i++ ) spores.Add( SporeDrop.Make( this, sporeSpots[i], SporeWarn + i * 0.04f, harm && !Puppet ) );
		for ( var i = 0; i < 16; i++ ) GpuFx.SandPuff( lure, (Vector3.Up + Rng.InSphere( 0.5f )).Normalized() * Rng.Float( 8f, 14f ), new Color( LureColour, 0.9f ), Rng.Float( 4f, 7f ), Rng.Float( 0.6f, 1f ) );
		Sfx.Play( "goo_pop", lure, 1.3f, 1.5f );
	}

	/// <summary> A spore burst on a player (host). </summary>
	public void SporeHit( PlayerSurvivor p, Vector3 at )
	{
		SporeHits++;
		if ( p.Controller is not { } c ) return;
		p.Health?.OnDamage( new DamageInfo { Damage = SporeDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = at } );
		NetPlayer.Push( c, (p.RealPosition - at).Flat().SafeNormal() * 7f + Vector3.Up * 4f );
		p.Juice?.Shake( 0.5f );
	}

	// ---- Dark Hunt ----

	/// <summary> Strike after strike: she slips round behind the nearest player, her lure flashes, she darts in and snaps. </summary>
	Vector3 Hunt( PlayerSurvivor prey, float a, float dt, ref float hover )
	{
		if ( a < 0.8f ) return Vector3.Zero;   // she goes dark
		var k = (a - 0.8f) / StrikeEvery;
		var n = (int)k;
		if ( n >= HuntStrikes ) { Hunts++; Done(); return Vector3.Zero; }
		var t = (k - n) * StrikeEvery;
		if ( prey is null ) return Vector3.Zero;
		hover = HoverHeight - 1.4f;
		if ( n != strikes ) { strikes = n; striking = false; strikeHit.Clear(); }
		var dart = StrikeEvery - StrikeTell;
		if ( t < dart - 0.3f )
		{
			// Round behind them, out of their view, fast.
			var back = prey.Controller is { } pc ? -pc.EyeAngles.Forward.Flat().SafeNormal() : -Forward;
			Face( (prey.RealPosition - GlobalPosition).Flat(), 3f, dt );
			return Toward( Keep( prey.RealPosition + back * 9f ), SwimSpeed * 2.2f );
		}
		if ( t < dart ) { Face( (prey.RealPosition - GlobalPosition).Flat(), 6f, dt ); return Vector3.Zero; }
		// The strike: the lure flashes as she darts in.
		if ( !striking ) { striking = true; Sfx.Play( "mother_lunge", MouthAt, 1.3f, 1.3f ); }
		var to = (prey.RealPosition - GlobalPosition).Flat();
		Face( to, 8f, dt );
		var mouth = MouthAt;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted || strikeHit.Contains( p ) ) continue;
			var chest = p.RealPosition + Vector3.Up;
			if ( chest.DistanceTo( mouth ) > SnapReach ) continue;
			strikeHit.Add( p );
			HuntHits++;
			bitAt = Clock.Now;
			p.Health?.OnDamage( new DamageInfo { Damage = HuntDamage, Attacker = this, Position = chest, Origin = mouth } );
			NetPlayer.Push( c, to.SafeNormal() * 10f + Vector3.Up * 4f );
			p.Juice?.Shake( 0.9f );
			Sfx.Play( "crab_snap", mouth, 1.5f, 0.35f );
		}
		return to.Length() > 2.5f ? to.SafeNormal() * 20f : Vector3.Zero;
	}

	/// <summary> True while her lure flashes before a strike. </summary>
	bool HuntTell
	{
		get
		{
			if ( act != Act.Hunt ) return false;
			var a = (float)sinceAct - 0.8f;
			if ( a < 0f ) return false;
			var t = a % StrikeEvery;
			return t >= StrikeEvery - StrikeTell - 0.3f && a < HuntStrikes * StrikeEvery;
		}
	}

	// ---- The Last Light ----

	/// <summary> How far the Last Light has charged (0 to 1). </summary>
	public float LastLightCharge => act == Act.LastLight ? MathX.Clamp( (float)sinceAct / LastLightTime, 0f, 1f ) : 0f;

	/// <summary> The blast (every copy shows it; the host's hurts): everyone who can see the lure. </summary>
	void Blast( bool hurt )
	{
		LastLightBlasts++;
		var at = LureAt;
		Sfx.Play( "mother_roar", at, 1.8f, 0.45f );
		Sfx.Play( "glass_break", at, 1.6f, 0.6f );
		AlienBlast.Spawn( GetTree().CurrentScene, at, 3.5f );
		SeaStir.Push( at, 30f, 1.4f );
		relitFlashUntil = Clock.Now + 0.6;
		for ( var i = 0; i < 60; i++ ) GpuFx.SandPuff( at, Rng.OnSphere() * Rng.Float( 14f, 28f ), new Color( LureColour, 0.9f ), Rng.Float( 6f, 12f ), Rng.Float( 0.6f, 1.1f ) );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			p.Juice?.Shake( 1f );
			if ( !hurt || Puppet ) continue;
			var eye = p.RealPosition + Vector3.Up * 1.2f;
			if ( eye.DistanceTo( at ) > LastLightReach || Trace.Ray( this, at, eye, Layers.World ).Hit ) continue;
			LastLightHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = LastLightDamage, Attacker = this, Position = eye, Origin = at } );
			NetPlayer.Push( c, (p.RealPosition - at).Flat().SafeNormal() * 14f + Vector3.Up * 5f );
		}
	}

	// ---- Hits ----

	/// <summary> A shot on a wisp: it pops (no harm to her). True if handled. </summary>
	bool SunShot( int index, float damage )
	{
		if ( index < WispIndex || index >= WispIndex + WispCount ) return false;
		if ( !Puppet && wisps[index - WispIndex] is { } w && IsInstanceValid( w ) && !w.Popped && w.Shot( damage ) ) WispsPopped++;
		return true;
	}

	float SunScale( int index ) => act == Act.Stunned ? StunMultiplier : 1f;

	/// <summary> Shots on the lure during the Last Light (host). </summary>
	void LastLightLure( float dealt )
	{
		if ( act != Act.LastLight || health is null ) return;
		if ( lureDamage < health.MaxHealth * LastLightShare ) return;
		lureFlickerUntil = Clock.Now + 1.5f;
		Begin( Act.Stunned );
	}

	void SunCleanup()
	{
		PopWisps( false );
		foreach ( var s in spores ) if ( IsInstanceValid( s ) ) s.QueueFree();
		spores.Clear();
		LanternFlicker = 0f;
	}

	/// <summary> Every copy, every frame: the lantern flicker and the joiner's copies of the moves. </summary>
	void SunEffects( float dt )
	{
		// The local robot's lantern gutters while she hunts close by.
		var flicker = 0f;
		if ( act == Act.Hunt && PlayerSurvivor.Local is { } me ) flicker = MathX.Clamp( 1f - (me.RealPosition.DistanceTo( GlobalPosition ) - 6f) / 14f, 0f, 1f );
		if ( this == All.FirstOrDefault() || flicker > LanternFlicker ) LanternFlicker = flicker;
		spores.RemoveAll( s => !IsInstanceValid( s ) );
	}

	void SunPuppet( float a )
	{
		if ( act == Act.Sunrise && !struck && a >= RiseAt ) { struck = true; Risen(); }
		if ( act == Act.Gulp && !struck && a >= GulpWindUp + GulpTime + 0.5f ) { struck = true; Spit( false ); }
		if ( act == Act.LastLight && !struck && a >= LastLightTime - 0.05f ) { struck = true; Blast( false ); }
		if ( sporeCast != sporeMade && sporeSpots.Count > 0 ) MakeSpores( false );
	}

	// ---- Online ----

	void SunWrite( List<float> s )
	{
		s.Add( Sun ? 1f : 0f );
		for ( var i = 0; i < WispCount; i++ )
		{
			var w = Wisp( i );
			s.Add( w is null ? 0f : 1f );
			var p = w?.GlobalPosition ?? Vector3.Zero;
			s.Add( p.X ); s.Add( p.Y ); s.Add( p.Z );
		}
		s.Add( sporeCast ); s.Add( sporeSpots.Count );
		foreach ( var p in sporeSpots ) { s.Add( p.X ); s.Add( p.Y ); s.Add( p.Z ); }
	}

	void SunRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 1 + WispCount * 4 + 2 ) return;
		if ( s[0] > 0.5f && !Sun ) { Sun = true; Sunrises++; skylightOutUntil = Clock.Now + 3600; }
		for ( var i = 0; i < WispCount; i++ )
		{
			var up = s[1 + i * 4] > 0.5f;
			var at = new Vector3( s[2 + i * 4], s[3 + i * 4], s[4 + i * 4] );
			var w = wisps[i] is { } x && IsInstanceValid( x ) ? x : null;
			if ( up && (w is null || w.Popped) ) wisps[i] = MotherWisp.Make( this, i, at, Vector3.Zero, false );
			else if ( !up && w is not null && !w.Popped ) { w.Pop( true ); wisps[i] = null; }
			if ( up && wisps[i] is { } y ) y.Follow( at );
		}
		var o = 1 + WispCount * 4;
		var cast = (int)s[o];
		var count = Math.Min( (int)s[o + 1], (s.Length - o - 2) / 3 );
		if ( cast != sporeCast )
		{
			sporeCast = cast;
			sporeSpots.Clear();
			for ( var i = 0; i < count; i++ ) sporeSpots.Add( new Vector3( s[o + 2 + i * 3], s[o + 3 + i * 3], s[o + 4 + i * 3] ) );
		}
	}
}

/// <summary>
/// One of the Lantern Mother's Will-o'-Wisps: a false lure (a glowing bulb with trailing filaments and its own light) that
/// drifts out of hers, then homes in on the nearest player, bursting on contact. It is her part <see cref="LanternMother.WispIndex"/>
/// + i; shot, it pops. It keeps under the cavern's roof and slides along rock rather than through it. A joiner's copy follows
/// the host's.
/// </summary>
public partial class MotherWisp : Node3D
{
	LanternMother mother;
	int index;
	Vector3 velocity, follow;
	bool harm, following;
	float age, health;
	OmniLight3D light;
	public bool Popped { get; private set; }

	static StandardMaterial3D glow, glass;

	public static MotherWisp Make( LanternMother mother, int index, Vector3 at, Vector3 velocity, bool harm )
	{
		var w = new MotherWisp { Name = $"Mother Wisp {index}", mother = mother, index = index, velocity = velocity, harm = harm, health = mother.WispHealth, Position = at, follow = at };
		mother.GetTree().CurrentScene.AddChild( w );
		return w;
	}

	public override void _Ready()
	{
		glow ??= Sculpt.Glow( LanternMother.LureColour, 4f );
		if ( glass is null )
		{
			glass = new StandardMaterial3D
			{
				AlbedoColor = new Color( 0.8f, 1f, 0.7f, 0.35f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				EmissionEnabled = true, Emission = LanternMother.LureColour, EmissionEnergyMultiplier = 1.2f, RimEnabled = true, Rim = 0.8f,
			};
			glass.SetMeta( "no_caustics", true );
		}
		SmoothKit.Ball( this, Vector3.Zero, Vector3.One * 0.55f, glass, null, "Bulb" );
		SmoothKit.Ball( this, Vector3.Zero, Vector3.One * 0.3f, glow, null, "Glow" );
		for ( var k = 0; k < 4; k++ )
		{
			var a = k * MathF.Tau / 4f;
			var from = new Vector3( MathF.Cos( a ) * 0.12f, -0.15f, MathF.Sin( a ) * 0.12f );
			SmoothKit.Tube( this, from, from * 2f + Vector3.Down * 0.55f, 0.03f, 0.01f, glow, "Filament" );
		}
		light = new OmniLight3D { Name = "Wisp Light", LightColor = LanternMother.LureColour, LightEnergy = 1.6f, OmniRange = 7f, ShadowEnabled = false };
		AddChild( light );
		var part = CreaturePart.Create( mother, LanternMother.WispIndex + index, $"Mother Wisp {index}", 0.6f );
		AddChild( part );
		Scale = Vector3.One * 0.2f;
	}

	/// <summary> A joiner's copy: where the host's is. </summary>
	public void Follow( Vector3 at ) { follow = at; following = true; }

	public override void _Process( double delta )
	{
		if ( Popped ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		if ( mother is null || !IsInstanceValid( mother ) || mother.IsDead ) { Pop( true ); return; }
		var t = (float)Clock.Now + index;
		Scale = Vector3.One * MathF.Min( 1f, 0.2f + age * 1.6f ) * (1f + 0.1f * MathF.Sin( t * 8f ));
		light.LightEnergy = 1.6f + 0.6f * MathF.Sin( t * 11f );
		if ( Rng.Float() < 0.3f ) GpuFx.SandPuff( GlobalPosition + Rng.InSphere( 0.3f ), Vector3.Up * 0.5f, new Color( LanternMother.LureColour, 0.7f ), Rng.Float( 2f, 4f ), 0.5f );
		if ( following ) { GlobalPosition = GlobalPosition.Lerp( follow, 1f - MathF.Exp( -10f * dt ) ); return; }
		if ( !harm ) { GlobalPosition += velocity * dt; velocity *= MathF.Exp( -dt ); return; }
		// Out of her lure, slowing; then after the nearest player.
		var prey = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		if ( age > 1.2f && prey is not null )
		{
			var to = prey.RealPosition + Vector3.Up * 1.1f - GlobalPosition;
			var wob = new Vector3( MathF.Sin( t * 2.3f ), MathF.Sin( t * 3.1f ) * 0.5f, MathF.Cos( t * 1.9f ) ) * 1.5f;
			velocity = velocity.Lerp( to.SafeNormal() * mother.WispSpeed + wob, 1f - MathF.Exp( -1.5f * dt ) );
			if ( to.Length() < mother.WispReach ) { mother.WispHit( prey, GlobalPosition ); Pop( true ); return; }
		}
		else velocity *= MathF.Exp( -1.6f * dt );
		var from = GlobalPosition;
		var next = from + velocity * dt;
		var hit = Trace.Ray( this, from, next + velocity.SafeNormal() * 0.4f, Layers.World );
		if ( hit.Hit ) { velocity = velocity.Slide( hit.Normal ) * 0.8f; next = from + velocity * dt; }
		if ( SeaTerrain.Area == SeaTerrain.Caves ) next = Abyss.KeepIn( next );
		next.Y = MathF.Max( next.Y, SeaTerrain.HeightAt( next.X, next.Z ) + 0.6f );
		GlobalPosition = next;
		if ( age > mother.WispLife ) Pop( true );
	}

	/// <summary> Hurts it (host); true if that popped it. </summary>
	public bool Shot( float damage )
	{
		health -= damage;
		if ( health > 0f ) return false;
		Pop( true );
		return true;
	}

	public void Pop( bool loud )
	{
		if ( Popped ) return;
		Popped = true;
		if ( loud )
		{
			var at = GlobalPosition;
			for ( var i = 0; i < 12; i++ ) GpuFx.SandPuff( at, Rng.OnSphere() * Rng.Float( 2f, 5f ), new Color( LanternMother.LureColour, 0.85f ), Rng.Float( 3f, 6f ), Rng.Float( 0.3f, 0.6f ) );
			Sfx.Play( "goo_pop", at, 1f, 1.6f );
		}
		QueueFree();
	}
}

/// <summary>
/// One spore of the Lantern Mother's Spore Fall: a glowing ring on the floor for <see cref="LanternMother.SporeWarn"/>, then a
/// glowing spore drops out of the dark onto it and bursts (the host's hurts anyone inside the ring).
/// </summary>
public partial class SporeDrop : Node3D
{
	LanternMother mother;
	float warn, age;
	bool harm, burst;
	MeshInstance3D ring, spore;
	StandardMaterial3D ringPaint, discPaint;
	static StandardMaterial3D sporeGlow;

	public static SporeDrop Make( LanternMother mother, Vector3 floor, float warn, bool harm )
	{
		var s = new SporeDrop { Name = "Spore Drop", mother = mother, warn = warn, harm = harm, Position = floor };
		mother.GetTree().CurrentScene.AddChild( s );
		return s;
	}

	public override void _Ready()
	{
		var r = mother.SporeRadius;
		ringPaint = new StandardMaterial3D
		{
			AlbedoColor = new Color( LanternMother.LureColour, 0.3f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			EmissionEnabled = true, Emission = LanternMother.LureColour, EmissionEnergyMultiplier = 1.5f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		ringPaint.SetMeta( "no_caustics", true );
		ring = new MeshInstance3D { Name = "Spore Ring", Mesh = new TorusMesh { InnerRadius = r - 0.15f, OuterRadius = r, Rings = 24, RingSegments = 4 }, MaterialOverride = ringPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = Vector3.Up * 0.08f, Scale = new Vector3( 1f, 0.1f, 1f ) };
		AddChild( ring );
		discPaint = (StandardMaterial3D)ringPaint.Duplicate();
		discPaint.EmissionEnergyMultiplier = 0.4f;
		var disc = new MeshInstance3D { Name = "Spore Disc", Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = 0.02f, RadialSegments = 24 }, MaterialOverride = discPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = Vector3.Up * 0.06f };
		AddChild( disc );
		sporeGlow ??= Sculpt.Glow( LanternMother.LureColour, 4f );
		spore = new MeshInstance3D { Name = "Spore", Mesh = new SphereMesh { Radius = 0.45f, Height = 0.9f, RadialSegments = 10, Rings = 6 }, MaterialOverride = sporeGlow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = Vector3.Up * LanternMother.SporeHeight, Visible = false };
		AddChild( spore );
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		if ( burst ) { if ( age > warn + 0.6f ) QueueFree(); return; }
		var k = MathX.Clamp( age / warn, 0f, 1f );
		ringPaint.AlbedoColor = new Color( LanternMother.LureColour, 0.35f + 0.35f * k + 0.2f * MathF.Sin( age * (6f + 14f * k) ) );
		discPaint.AlbedoColor = new Color( LanternMother.LureColour, 0.05f + 0.1f * k );
		// The spore drops in the last half second.
		var fall = warn - 0.45f;
		if ( age >= fall )
		{
			spore.Visible = true;
			var f = MathX.Clamp( (age - fall) / 0.45f, 0f, 1f );
			spore.Position = Vector3.Up * MathX.Lerp( LanternMother.SporeHeight, 0.4f, f * f );
		}
		if ( age < warn ) return;
		burst = true;
		spore.Visible = false;
		ring.Visible = false;
		var at = GlobalPosition + Vector3.Up * 0.4f;
		for ( var i = 0; i < 18; i++ )
		{
			var d = (Rng.OnSphere().Flat() + Vector3.Up * Rng.Float( 0.2f, 0.8f )).Normalized();
			GpuFx.SandPuff( at, d * Rng.Float( 3f, 7f ), new Color( LanternMother.LureColour, 0.85f ), Rng.Float( 4f, 8f ), Rng.Float( 0.4f, 0.8f ) );
		}
		Sfx.Play( "goo_pop", at, 1.2f, 0.8f );
		if ( !harm || mother is null || !IsInstanceValid( mother ) || mother.IsDead ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is null ) continue;
			var flat = (p.RealPosition - GlobalPosition).Flat().Length();
			if ( flat < mother.SporeRadius && MathF.Abs( p.RealPosition.Y - GlobalPosition.Y ) < 2.5f ) mother.SporeHit( p, GlobalPosition );
		}
	}
}
