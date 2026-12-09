using Godot;

/// <summary>
/// The Lantern Mother (user's pick, the Abyss's wave 25 boss in place of the Blind Warden): a giant angler queen whose lure
/// is her weak spot all fight. She circles the players in the hub and rests <see cref="BossPace"/> between five moves:
/// - Lights Out: the lure flares, the moss lamps die one after another (<see cref="LampLevel"/>) and she slips behind
///   a player in the dark and lunges; shooting the lure <see cref="RelightShare"/> of her health relights them early.
/// - Hypnotic Lure: the lure swells and pulses; anyone looking at it is drawn toward her mouth and their view pulled onto
///   it (<see cref="LocalCharmed"/>); look away or shoot the lure <see cref="LureBreakShare"/> to break it; reaching her is a bite.
/// - Gaping Lunge: the jaw gapes and a line on the floor marks her path (it locks <see cref="LockBefore"/> before she
///   goes); she lunges across the hub, her mouth a triple damage weak spot, biting and throwing whoever she runs down.
///   (Playtest 12/2: it used to swallow a player into her throat to shoot their way out, a repeat of the Leviathan's stomach.)
/// - Snuffing Breath (playtest 12/2): she swells, drawing the water in, then blows a cold black current in a cone
///   (<see cref="BreathRange"/>, <see cref="BreathCone"/>): it shoves players back and blows out their hip lanterns for
///   <see cref="LanternOutTime"/>, and the skylight's beam over the statue goes out for <see cref="SkylightOutTime"/>.
/// - Too close (<see cref="SnapRange"/> of her mouth), she snaps at you between moves (<see cref="SnapCooldown"/>).
/// - Brood Call: her belly shakes and young anglers spill out (at most <see cref="MaxBrood"/> alive); her lure hangs low and
///   still, taking more.
/// - Hook Volley: a fan of barbed bone hooks on lines (<see cref="MotherHook"/>); a hook reels a player to her mouth for a
///   bite unless they shoot the line or <see cref="HookBreakShare"/> of her health comes off.
/// At half health she is Unveiled: her veils tear off, a second lure grows, her rests are shorter and the dark lasts longer.
/// Dead, her lure goes out, every moss lamp comes back on at once and she bursts (<see cref="BossBurst"/>).
/// </summary>
public partial class LanternMother : Creature
{
	public override bool OwnGore => true;   // its own full death burst (MobBurst)
	public static readonly List<LanternMother> All = new();
	public override bool CanScare => false;
	public override float AreaDamageScale => 0.6f;
	public override bool Pullable => false;
	/// <summary> The lure(s), the eyes and the mouth while she lunges. </summary>
	public override bool WeakSpot( int index ) => index is 2 or 3 or 4 or 10 || (index == 6 && MouthOpen);

	/// <summary> Tests: she only attacks when a move is forced (she still unveils at half). </summary>
	public bool OnlyWhenTold;
	public float SwimSpeed = 5.4f;   // 8% up in playtest 12/2
	public float Orbit = 13f;
	public float HoverHeight = 4.4f;
	// Lights Out.
	public float DarkTime = 10f, UnveiledDarkTime = 14f;
	public float RelightShare = 0.05f;
	// Hypnotic Lure.
	public float LureWindUp = 1f, LureTime = 6f, LureRange = 34f, LureCone = 45f, LurePull = 3.2f;
	public float LureBreakShare = 0.04f;
	public float BiteRange = 3.6f, BiteDamage = 36f;
	// Swallow Lunge.
	public const float LungeWindUp = 1.3f;
	public const float LockBefore = 0.35f;
	public float LungeSpeed = 24f, LungeDamage = 30f;
	// Snuffing Breath.
	public const float BreathWindUp = 1.4f, BreathTime = 1.2f;
	public float BreathRange = 26f, BreathCone = 32f, BreathPush = 14f, BreathDamage = 10f, LanternOutTime = 8f, SkylightOutTime = 6f;
	// The snap at a player too close.
	public float SnapRange = 7f, SnapReach = 4.6f, SnapWindUp = 0.45f, SnapDamage = 26f, SnapCooldown = 2.5f;
	// Brood Call.
	public int BroodCount = 3, MaxBrood = 4;
	// Hook Volley.
	public int HookCount = 5;
	public float HookSpread = 50f, HookBreakShare = 0.04f, HookBiteDamage = 32f;
	// Damage taken by part.
	public float LureMultiplier = 2f, BroodLureMultiplier = 3.5f, EyeMultiplier = 1.8f, MouthMultiplier = 3f, ShutMouthMultiplier = 0.6f;

	/// <summary> Tests: what she has done. </summary>
	public static int Snuffs, Relights, LureBites, LureBreaks, Lunges, LungeHits, Breaths, LanternsOut, Snaps, SnapHits, Broods, HookShots, HookCatches, HookSnaps, HookBites, Unveils;

	public enum Act { Arrive, Swim, LightsOut, Lure, Lunge, Breath, Brood, Hooks, Unveil, Snap, Sunrise, Wisps, Gulp, Spores, Hunt, LastLight, Stunned }
	Act act = Act.Arrive;
	Act last = Act.Swim;
	TimeSince sinceAct, sinceHit = 99f, sinceSnap = 99f;
	double nextAttack, bitAt = -9, lureFlickerUntil = -9;
	bool struck, locked;
	public bool Unveiled { get; private set; }
	Vector3 target, lungeDir, lungeFrom, velocity, breathDir;
	float orbitAngle, actStartHealth, lureDamage;
	readonly List<PlayerSurvivor> lungeHit = new();
	/// <summary> How far her body reaches under her middle (m), from the model: she hovers at least this high (playtest 12/2:
	/// her belly went through the floor, worst mid lunge). </summary>
	float belly = 3.5f;
	public float Belly => belly;
	readonly List<MotherHook> hooks = new();
	MeshInstance3D pathMark;
	TimeSince sinceAcid;

	/// <summary> The move name the HUD shows. </summary>
	public string Line { get; private set; } = "";
	public TimeSince TimeSinceLine { get; private set; } = 999f;
	void Say( string line ) { Line = line; TimeSinceLine = 0f; }

	public Act Doing => act;
	public bool MouthOpen => act == Act.Lunge || (act == Act.Gulp && (float)sinceAct >= GulpWindUp * 0.5f) || act == Act.Stunned;
	public int HooksOut => hooks.Count;
	public IReadOnlyList<MotherHook> Hooks => hooks;

	public static LanternMother Spawn( Node parent, Vector3 position, float maxHealth ) =>
		Place( new LanternMother { Name = "Lantern Mother" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Setup()
	{
		BeginSetup( 21000f );
		Build();
		BuildPathMark();
		belly = BellyDepth();
		GlobalPosition = GlobalPosition with { Y = Floor( GlobalPosition ) + HoverHeight };
		orbitAngle = Rng.Float( 0f, MathF.Tau );
		Say( "THE LANTERN MOTHER" );
		Sfx.Play( "mother_roar", GlobalPosition, 1.4f, 0.8f );
	}

	protected override void Cleanup()
	{
		foreach ( var h in hooks ) if ( IsInstanceValid( h ) ) h.QueueFree();
		hooks.Clear();
		if ( All.Count <= 1 ) { skylightOutUntil = -9; StepSkylight(); }
		if ( pathMark is not null && IsInstanceValid( pathMark ) ) pathMark.QueueFree();
		SunCleanup();
		if ( !IsDead ) { darkUntil = -9; snuff = 0f; }
	}

	/// <summary> Where the wave brings her in: over the edge of the hub across from the player, clear of the walls. </summary>
	public static Vector3 HubEntry( Vector3 player )
	{
		var away = -player.Flat();
		var deg = away.IsNearlyZero() ? Rng.Float( 0f, 360f ) : MathX.Deg( MathF.Atan2( away.Z, away.X ) );
		for ( var i = 0; i < 12; i++ )
		{
			var p = Abyss.Polar( 20f * Abyss.Scale, deg + (i % 2 == 0 ? 1 : -1) * (i / 2) * 20f );
			if ( Abyss.InWall( p, 5f ) ) continue;
			return p with { Y = SeaTerrain.HeightAt( p.X, p.Z ) };
		}
		return Abyss.Polar( 20f * Abyss.Scale, deg ) with { Y = 0f };
	}

	float Floor( Vector3 at ) => SeaTerrain.HeightAt( at.X, at.Z );

	// ---- The moss lamps (Lights Out) ----

	static double darkUntil = -9, relitFlashUntil = -9;
	static float snuff;
	/// <summary> True while her darkness holds. </summary>
	public static bool Dark => Clock.Now < darkUntil;
	/// <summary> How far the lamps have gone out (0 lit, 1 all out). </summary>
	public static float Snuffed => snuff;

	/// <summary> A moss lamp's brightness under her darkness: they go out one after another and come back on together. </summary>
	public static float LampLevel( int i, int count )
	{
		if ( Clock.Now < relitFlashUntil ) return 1f + 0.8f * (float)(relitFlashUntil - Clock.Now) / 1.5f;
		if ( snuff <= 0f || count <= 0 ) return 1f;
		var rank = (i * 37 % count + 0.5f) / count;
		return MathX.Clamp( (rank - snuff) * 6f + 1f, 0.04f, 1f );
	}

	static void StepDark( float dt )
	{
		snuff = MathX.Approach( snuff, Dark ? 1f : 0f, dt * (Dark ? 0.4f : 0.6f) );
	}

	// ---- Every frame ----

	public override void _Process( double delta )
	{
		if ( health is null || body is null ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		var t = (float)Clock.Now;
		if ( All.Count > 0 && All[0] == this ) { StepDark( dt ); StepSkylight(); }
		Pose( t, dt, velocity.Length() );
		Effects( dt );
		Flair( dt );
		if ( IsDead ) return;
		SunEffects( dt );
		if ( Puppet ) { PuppetMoves(); return; }
		if ( Frozen ) return;
		Think( dt );
	}

	void Think( float dt )
	{
		var a = (float)sinceAct;
		var prey = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		var wish = Vector3.Zero;
		var hover = HoverHeight;
		switch ( act )
		{
			case Act.Arrive:
				if ( prey is not null ) Face( (prey.RealPosition - GlobalPosition).Flat(), 2f, dt );
				if ( a > 2.5f ) Done( 1f );
				break;
			case Act.Swim:
			{
				wish = Circle( prey, dt );
				if ( !Unveiled && health.Fraction <= 0.5f ) { Begin( Act.Unveil ); break; }
				if ( SunChecks() ) break;
				// Too close between moves: she snaps at them.
				if ( prey is not null && !OnlyWhenTold && sinceSnap > SnapCooldown && (prey.RealPosition + Vector3.Up - MouthAt).Length() < SnapRange ) { Begin( Act.Snap ); break; }
				if ( prey is not null && !OnlyWhenTold && Clock.Now >= nextAttack ) Begin( Pick() );
				break;
			}
			case Act.LightsOut:
			{
				if ( !struck && a >= 1.4f )
				{
					struck = true;
					Snuffs++;
					darkUntil = Clock.Now + (Unveiled ? UnveiledDarkTime : DarkTime);
					lureDamage = 0f;
					Say( "LIGHTS OUT" );
					Sfx.Play( "mother_snuff", GlobalPosition, 1.4f, 1f );
				}
				// In the dark she slips round behind the nearest player, then lunges at them.
				if ( a >= 1.4f && prey is not null && prey.Controller is { } pc )
				{
					var behind = prey.RealPosition - pc.EyeAngles.Forward.Flat().SafeNormal() * 14f;
					wish = Toward( Keep( behind ), SwimSpeed * 1.4f );
					Face( (prey.RealPosition - GlobalPosition).Flat(), 2f, dt );
				}
				if ( a >= 5f ) Begin( Act.Lunge );
				break;
			}
			case Act.Lure:
			{
				if ( prey is not null ) Face( (prey.RealPosition - GlobalPosition).Flat(), 1.5f, dt );
				if ( a < LureWindUp ) break;
				if ( !struck ) { struck = true; Sfx.Play( "mother_lure", LureAt, 1.4f, 1f ); }
				foreach ( var p in PlayerSurvivor.All )
				{
					if ( !p.IsAlive || p.Controller is not { } c || c.Scripted || !Entranced( p ) ) continue;
					var to = (MouthAt - (p.RealPosition + Vector3.Up)).Flat();
					var d = to.Length();
					if ( d < BiteRange ) { Bite( p ); Done(); return; }
					NetPlayer.Push( c, to / MathF.Max( d, 0.01f ) * LurePull * (Unveiled ? 1.3f : 1f) * (0.6f + 0.6f * (1f - d / LureRange)) * dt * 6f );
				}
				if ( a >= LureWindUp + LureTime + (Unveiled ? 2f : 0f) ) Done();
				break;
			}
			case Act.Lunge:
			{
				if ( a < LungeWindUp )
				{
					// The tell: the jaw gapes, she sinks to their height and the path is marked; it follows them, then locks.
					hover = HoverHeight - 1.1f * MathX.Clamp( a / LungeWindUp, 0f, 1f );
					if ( !locked && prey is not null ) target = prey.RealPosition;
					if ( !locked && a >= LungeWindUp - LockBefore ) locked = true;
					var to = (target - GlobalPosition).Flat();
					Face( to, 5f, dt );
					lungeDir = to.SafeNormal();
					if ( lungeDir.IsNearlyZero() ) lungeDir = Forward.Flat().SafeNormal();
					lungeFrom = GlobalPosition;
					break;
				}
				if ( !struck ) { struck = true; Lunges++; Sfx.Play( "mother_lunge", MouthAt, 1.4f, 1f ); }
				hover = HoverHeight - 1.1f;
				Face( lungeDir, 6f, dt );
				wish = lungeDir * LungeSpeed;
				LungeContact();
				var run = (target - lungeFrom).Flat().Length() + 7f;
				var from = GlobalPosition;
				var wall = Trace.Ray( this, from, from + lungeDir * 5f, Layers.World );
				if ( wall.Hit || (GlobalPosition - lungeFrom).Flat().Length() > run || a > LungeWindUp + 1.8f )
				{
					velocity *= 0.3f;
					Done();
				}
				break;
			}
			case Act.Breath:
			{
				// She swells drawing the water in, turning to them; then blows along where they were.
				if ( a < BreathWindUp )
				{
					if ( prey is not null ) { target = prey.RealPosition + Vector3.Up; Face( (prey.RealPosition - GlobalPosition).Flat(), 3f, dt ); }
					breathDir = (target - MouthAt).Normalized();
					break;
				}
				if ( !struck ) { struck = true; Breathe( true ); }
				BreathPuffs( dt );
				if ( a >= BreathWindUp + BreathTime ) Done();
				break;
			}
			case Act.Snap:
			{
				if ( prey is not null ) Face( (prey.RealPosition - GlobalPosition).Flat(), 6f, dt );
				if ( a < SnapWindUp ) wish = prey is not null ? (prey.RealPosition - GlobalPosition).Flat().SafeNormal() * 4f : Vector3.Zero;
				if ( !struck && a >= SnapWindUp ) { struck = true; Snap( true ); }
				if ( a >= SnapWindUp + 0.5f ) { act = Act.Swim; sinceAct = 0f; struck = false; nextAttack = Math.Max( nextAttack, Clock.Now + 1.5 ); }
				break;
			}
			case Act.Brood:
			{
				if ( !struck && a >= 1f ) { struck = true; Brood( prey ); }
				if ( a >= 3.2f ) Done();
				break;
			}
			case Act.Hooks:
			{
				if ( prey is not null ) Face( (prey.RealPosition - GlobalPosition).Flat(), 3f, dt );
				if ( !struck && a >= 0.9f ) { struck = true; Volley( prey ); }
				hooks.RemoveAll( h => !IsInstanceValid( h ) || h.Finished );
				if ( struck && (hooks.Count == 0 || a > 10f) ) { foreach ( var h in hooks ) h.Snap(); Done(); }
				break;
			}
			case Act.Unveil:
				if ( !struck && a >= 1.2f ) { struck = true; Unveiled = true; Unveils++; ShedVeils(); Sfx.Play( "mother_unveil", GlobalPosition, 1.5f, 1f ); AlienBlast.Spawn( GetTree().CurrentScene, body.GlobalPosition, 1f ); }
				if ( a >= 2.6f ) Done( 1.5f );
				break;
			default:
				SunThink( prey, a, dt, ref wish, ref hover );
				break;
		}
		Move( wish, hover, dt );
	}

	/// <summary> Ends a move: she swims and rests BossPace (shorter Unveiled) before the next. </summary>
	void Done( float rest = -1f )
	{
		last = act;
		act = Act.Swim;
		sinceAct = 0f;
		struck = false;
		nextAttack = Clock.Now + (rest >= 0f ? rest : BossPace.Next() * (Sun ? 0.65f : Unveiled ? 0.75f : 1f));
	}

	Act Pick()
	{
		if ( Sun ) return SunPick();
		var pool = new List<Act> { Act.Lure, Act.Lunge, Act.Hooks, Act.Breath };
		if ( !Dark ) pool.Add( Act.LightsOut );
		if ( Broodlings() < MaxBrood ) pool.Add( Act.Brood );
		pool.Remove( last );
		return pool[Rng.Int( 0, pool.Count - 1 )];
	}

	void Begin( Act next )
	{
		act = next;
		sinceAct = 0f;
		struck = false;
		locked = false;
		actStartHealth = health?.Current ?? 0f;
		lureDamage = 0f;
		lungeHit.Clear();
		switch ( next )
		{
			case Act.LightsOut: Say( "SHE DRINKS THE LIGHT" ); Sfx.Play( "mother_lure", GlobalPosition, 1f, 0.7f ); break;
			case Act.Lure: Say( "HYPNOTIC LURE" ); break;
			case Act.Lunge: Say( "GAPING LUNGE" ); Sfx.Play( "mother_roar", GlobalPosition, 1.3f, 1f ); break;
			case Act.Breath: Say( "SNUFFING BREATH" ); Sfx.Play( "mother_lure", GlobalPosition, 1.2f, 0.5f ); break;
			case Act.Snap: sinceSnap = 0f; break;
			case Act.Brood: Say( "BROOD CALL" ); Sfx.Play( "mother_brood", GlobalPosition, 1.3f, 1f ); break;
			case Act.Hooks: Say( "HOOK VOLLEY" ); break;
			case Act.Unveil: Say( "UNVEILED" ); Sfx.Play( "mother_roar", GlobalPosition, 1.6f, 0.7f ); break;
			default: BeginSun( next ); break;
		}
	}

	/// <summary> Tests and the dev menu: start a move now. </summary>
	public void Force( Act next )
	{
		if ( next == Act.Unveil && Unveiled ) return;
		if ( next == Act.Sunrise && Sun ) return;
		Begin( next );
	}

	// ---- Moving ----

	/// <summary> Swims round the nearest player at `Orbit`, inside the hub, facing them. </summary>
	Vector3 Circle( PlayerSurvivor prey, float dt )
	{
		if ( prey is null ) return Vector3.Zero;
		orbitAngle += dt * 0.25f;
		var goal = prey.RealPosition + new Vector3( MathF.Cos( orbitAngle ), 0f, MathF.Sin( orbitAngle ) ) * Orbit;
		Face( (prey.RealPosition - GlobalPosition).Flat(), 1.5f, dt );
		return Toward( Keep( goal ), SwimSpeed * (Unveiled ? 1.2f : 1f) );
	}

	Vector3 Toward( Vector3 goal, float speed )
	{
		var to = (goal - GlobalPosition).Flat();
		var d = to.Length();
		return d < 0.5f ? Vector3.Zero : to / d * speed * MathX.Clamp( d / 4f, 0.2f, 1f );
	}

	/// <summary> In the Abyss she keeps to the hub, clear of the statue; elsewhere inside the map. </summary>
	static Vector3 Keep( Vector3 p )
	{
		if ( SeaTerrain.Area == SeaTerrain.Caves )
		{
			var flat = p.Flat();
			var r = MathX.Clamp( flat.Length(), 11f, Abyss.HubRadius - 6f );
			p = flat.IsNearlyZero() ? new Vector3( r, 0f, 0f ) : flat.Normalized() * r;
		}
		return Sculpt.InBounds( p );
	}

	void Move( Vector3 wish, float hover, float dt )
	{
		velocity = velocity.Lerp( wish, 1f - MathF.Exp( -(act == Act.Lunge ? 6f : 2f) * dt ) );
		var next = GlobalPosition + velocity * dt;
		if ( act != Act.Lunge ) next = Keep( next ) with { Y = next.Y };
		var floor = Floor( next );
		hover = MathF.Max( hover, belly + 0.5f );
		next.Y = MathX.Lerp( GlobalPosition.Y, floor + hover, 1f - MathF.Exp( -3f * dt ) );
		next.Y = MathF.Max( next.Y, floor + belly + 0.2f );   // never let the belly into the sand, however fast she drops
		if ( SeaTerrain.Area == SeaTerrain.Caves ) next.Y = MathF.Min( next.Y, Abyss.SwimCeiling - 3f );
		GlobalPosition = next;
		// Players are shoved out of her body.
		var centre = GlobalPosition;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
			var away = (p.RealPosition - centre).Flat();
			var d = away.Length();
			if ( d < 3.2f && d > 0.01f && p.RealPosition.Y < centre.Y + 3f ) NetPlayer.Push( c, away / d * (3.2f - d) * 10f * dt );
		}
	}

	// ---- Hypnotic Lure ----

	static double charmedUntil;
	/// <summary> The local player is under her lure (the HUD's prompt). </summary>
	public static bool LocalCharmed => Clock.Now < charmedUntil;

	/// <summary> Looking at the lure (within `LureCone`), near enough and nothing solid between. </summary>
	bool Entranced( PlayerSurvivor p )
	{
		if ( p.Controller is not { } c ) return false;
		var eye = p.RealPosition + Vector3.Up * 1.6f;
		var to = LureAt - eye;
		if ( to.Length() > LureRange ) return false;
		if ( c.EyeAngles.Forward.Dot( to.Normalized() ) < MathF.Cos( MathX.Rad( LureCone ) ) ) return false;
		return !Trace.Ray( this, eye, LureAt, Layers.World ).Hit;
	}

	void Bite( PlayerSurvivor p )
	{
		LureBites++;
		bitAt = Clock.Now;
		if ( p.Controller is not { } c ) return;
		p.Health?.OnDamage( new DamageInfo { Damage = BiteDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = MouthAt } );
		c.Velocity = (p.RealPosition - GlobalPosition).Flat().SafeNormal() * 11f + Vector3.Up * 5f;
		p.Juice?.Shake( 1f );
		Sfx.Play( "crab_snap", MouthAt, 1.4f, 0.4f );
	}

	/// <summary> Every copy: the lure turns the local player's view onto it while it hypnotises. </summary>
	void Effects( float dt )
	{
		if ( IsDead ) return;
		var a = (float)sinceAct;
		if ( act == Act.Lure && a >= LureWindUp && PlayerSurvivor.Local is { IsAlive: true } me && me.Controller is { } mc && !mc.IsRemote && !mc.Scripted && Entranced( me ) )
		{
			charmedUntil = Clock.Now + 0.25;
			var d = LureAt - (mc.GlobalPosition + Vector3.Up * 1.6f);
			var yaw = MathX.Deg( MathF.Atan2( -d.X, -d.Z ) );
			var pitch = -MathX.Deg( MathF.Atan2( d.Y, d.Flat().Length() ) );
			var e = mc.EyeAngles;
			var turn = (Unveiled ? 40f : 28f) * dt;
			e.Yaw += MathX.Clamp( Mathf.Wrap( yaw - e.Yaw, -180f, 180f ), -turn, turn );
			e.Pitch += MathX.Clamp( pitch - e.Pitch, -turn * 0.6f, turn * 0.6f );
			mc.EyeAngles = e;
		}
		DrawPath();
	}

	// ---- Swallow Lunge ----

	void BuildPathMark()
	{
		var paint = new StandardMaterial3D
		{
			AlbedoColor = LureColour with { A = 0.5f }, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			EmissionEnabled = true, Emission = LureColour, EmissionEnergyMultiplier = 2f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		paint.SetMeta( "no_caustics", true );
		pathMark = new MeshInstance3D { Name = "Lunge Path", Mesh = new BoxMesh { Size = new Vector3( 1f, 0.05f, 1f ) }, MaterialOverride = paint, TopLevel = true, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild( pathMark );
	}

	/// <summary> The glowing strip on the floor along her lunge's path, while she winds up. </summary>
	void DrawPath()
	{
		var show = act == Act.Lunge && (float)sinceAct < LungeWindUp;
		pathMark.Visible = show;
		if ( !show ) return;
		var from = GlobalPosition.Flat();
		var to = target.Flat() + (target - GlobalPosition).Flat().SafeNormal() * 7f;
		var along = to - from;
		if ( along.Length() < 0.5f ) { pathMark.Visible = false; return; }
		var mid = (from + to) * 0.5f;
		mid.Y = Floor( mid ) + 0.08f;
		var width = locked ? 3.2f : 2.4f + 0.4f * MathF.Sin( (float)Clock.Now * 12f );
		pathMark.GlobalTransform = new Transform3D( Shapes.LookAt( along ) * Basis.FromScale( new Vector3( width, 1f, along.Length() ) ), mid );
	}

	/// <summary> Whoever is at her mouth mid lunge is bitten and thrown, once a lunge. </summary>
	void LungeContact()
	{
		var mouth = MouthAt;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted || lungeHit.Contains( p ) ) continue;
			var chest = p.RealPosition + Vector3.Up;
			if ( chest.DistanceTo( mouth ) > 3.4f ) continue;
			lungeHit.Add( p );
			LungeHits++;
			bitAt = Clock.Now;
			p.Health?.OnDamage( new DamageInfo { Damage = LungeDamage, Attacker = this, Position = chest, Origin = mouth } );
			NetPlayer.Push( c, lungeDir * 11f + Vector3.Up * 5f );
			p.Juice?.Shake( 0.9f );
			Sfx.Play( "crab_snap", mouth, 1.4f, 0.45f );
		}
	}

	// ---- Snuffing Breath ----

	static double skylightOutUntil = -9;
	/// <summary> True while her breath has put the skylight's beam out. </summary>
	public static bool SkylightOut => Clock.Now < skylightOutUntil;

	/// <summary> The blow (every copy: only the host's hurts; each machine puts out the lanterns it sees in the cone). </summary>
	void Breathe( bool hurt )
	{
		Breaths++;
		var mouth = MouthAt;
		skylightOutUntil = Clock.Now + SkylightOutTime;
		Sfx.Play( "mother_snuff", mouth, 1.5f, 0.55f );
		Sfx.Play( "bubble_blow", mouth, 1.4f, 0.35f );
		SeaStir.Push( mouth + breathDir * 8f, 8f, 0.8f );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var chest = p.RealPosition + Vector3.Up;
			var to = chest - mouth;
			if ( to.Length() > BreathRange || breathDir.Dot( to.Normalized() ) < MathF.Cos( MathX.Rad( BreathCone ) ) ) continue;
			if ( Trace.Ray( this, mouth, chest, Layers.World ).Hit ) continue;
			HipLantern.BlowOut( c, LanternOutTime );
			LanternsOut++;
			if ( !hurt || Puppet ) continue;
			p.Health?.OnDamage( new DamageInfo { Damage = BreathDamage, Attacker = this, Position = chest, Origin = mouth } );
			NetPlayer.Push( c, to.Flat().SafeNormal() * BreathPush + Vector3.Up * 2f );
			p.Juice?.Shake( 0.6f );
		}
	}

	/// <summary> The current itself: a cone of black silt streaming out of her mouth while she blows. </summary>
	void BreathPuffs( float dt )
	{
		var mouth = MouthAt;
		var side = breathDir.Cross( Vector3.Up ).SafeNormal();
		var up = side.Cross( breathDir ).SafeNormal();
		var n = (int)MathF.Ceiling( dt * 60f );
		for ( var i = 0; i < n; i++ )
		{
			var spread = MathF.Tan( MathX.Rad( BreathCone ) ) * Rng.Float( 0f, 1f );
			var a = Rng.Float( 0f, MathF.Tau );
			var dir = (breathDir + (side * MathF.Cos( a ) + up * MathF.Sin( a )) * spread).Normalized();
			GpuFx.SandPuff( mouth + dir * Rng.Float( 0.5f, 2f ), dir * Rng.Float( 14f, 22f ), new Color( 0.03f, 0.02f, 0.06f ), Rng.Float( 3f, 6f ), Rng.Float( 0.9f, 1.6f ) );
		}
	}

	/// <summary> The skylight's beam and the statue's light, out while her breath holds (the first Mother runs it). </summary>
	static void StepSkylight()
	{
		var on = !SkylightOut;
		if ( AbyssStatue.Light is { } light && IsInstanceValid( light ) && light.Visible != on ) light.Visible = on;
		if ( AbyssStatue.Beam is { } beam && IsInstanceValid( beam ) && beam.Visible != on ) beam.Visible = on;
	}

	// ---- The snap ----

	void Snap( bool hurt )
	{
		Snaps++;
		bitAt = Clock.Now;
		var mouth = MouthAt;
		Sfx.Play( "crab_snap", mouth, 1.5f, 0.35f );
		if ( !hurt || Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
			var chest = p.RealPosition + Vector3.Up;
			if ( chest.DistanceTo( mouth ) > SnapReach ) continue;
			SnapHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = SnapDamage, Attacker = this, Position = chest, Origin = mouth } );
			NetPlayer.Push( c, (p.RealPosition - GlobalPosition).Flat().SafeNormal() * 9f + Vector3.Up * 3f );
			p.Juice?.Shake( 0.8f );
		}
	}

	/// <summary> How far below her middle her model goes (in her own space, as built). </summary>
	float BellyDepth()
	{
		var low = 0f;
		var inv = GlobalTransform.AffineInverse();
		foreach ( var m in body.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
		{
			if ( m.TopLevel || !m.IsVisibleInTree() ) continue;
			var box = (inv * m.GlobalTransform) * m.GetAabb();
			low = MathF.Min( low, box.Position.Y );
		}
		return MathX.Clamp( -low, 1f, 6f );
	}

	// ---- Brood Call ----

	int Broodlings()
	{
		var n = 0;
		foreach ( var a in Angler.All ) if ( IsInstanceValid( a ) && !a.IsDead ) n++;
		return n;
	}

	void Brood( PlayerSurvivor prey )
	{
		Broods++;
		var d = WaveDirector.Current;
		var count = Math.Min( BroodCount + (Unveiled ? 1 : 0), MaxBrood - Broodlings() );
		var face = prey?.RealPosition ?? GlobalPosition + Forward;
		for ( var i = 0; i < count && d is not null; i++ )
		{
			var at = Keep( GlobalPosition + new Vector3( MathF.Cos( i * 2.1f ), 0f, MathF.Sin( i * 2.1f ) ) * 4f );
			at.Y = Floor( at );
			d.SpawnAt( WaveDirector.EnemyKind.Angler, at, face );
			GibKit.Chips( Gibs, at + Vector3.Up * 2f, Vector3.Up, Rng.OnSphere(), 0.3f, 2, 0.6f );
		}
		Sfx.Play( "goo_pop", GlobalPosition, 1.3f, 0.6f );
	}

	// ---- Hook Volley ----

	void Volley( PlayerSurvivor prey )
	{
		HookShots++;
		var mouth = MouthAt;
		var aim = prey is not null ? (prey.RealPosition + Vector3.Up - mouth).Normalized() : Forward;
		var count = HookCount + (Unveiled ? 2 : 0);
		Sfx.Play( "mother_hooks", mouth, 1.4f, 1f );
		for ( var i = 0; i < count; i++ )
		{
			var turn = count == 1 ? 0f : MathX.Rad( (i / (count - 1f) - 0.5f) * HookSpread );
			var dir = new Basis( Vector3.Up, turn ) * aim;
			hooks.Add( MotherHook.Fire( this, mouth, dir, Puppet ) );
		}
	}

	/// <summary> A hook got a player to her mouth: the bite. </summary>
	public void HookBite( PlayerSurvivor p )
	{
		HookBites++;
		bitAt = Clock.Now;
		if ( p.Controller is not { } c ) return;
		p.Health?.OnDamage( new DamageInfo { Damage = HookBiteDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = MouthAt } );
		c.Velocity += (p.RealPosition - GlobalPosition).Flat().SafeNormal() * 6f + Vector3.Up * 3f;
		p.Juice?.Shake( 1f );
		Sfx.Play( "crab_snap", MouthAt, 1.4f, 0.4f );
	}

	/// <summary> A hook's line snaps when this much of her health comes off after it caught someone. </summary>
	public float HookBreakAt( float caughtHealth ) => caughtHealth - (health?.MaxHealth ?? 0f) * HookBreakShare;
	public float HealthNow => health?.Current ?? 0f;

	// ---- Online ----

	void PuppetMoves()
	{
		var a = (float)sinceAct;
		if ( act == Act.Hooks && !struck && a >= 0.9f ) { struck = true; Volley( PlayerSurvivor.FindNearestAlive( GlobalPosition ) ); }
		if ( act == Act.Lunge && !struck && a >= LungeWindUp ) { struck = true; Sfx.Play( "mother_lunge", MouthAt, 1.4f, 1f ); }
		if ( act == Act.Breath && a < BreathWindUp ) breathDir = (target - MouthAt).Normalized();
		if ( act == Act.Breath && !struck && a >= BreathWindUp ) { struck = true; Breathe( false ); }
		if ( act == Act.Breath && a >= BreathWindUp && a < BreathWindUp + BreathTime ) BreathPuffs( (float)GetProcessDeltaTime() );
		if ( act == Act.Snap && !struck && a >= SnapWindUp ) { struck = true; Snap( false ); }
		if ( act == Act.LightsOut && !struck && a >= 1.4f ) { struck = true; Say( "LIGHTS OUT" ); Sfx.Play( "mother_snuff", GlobalPosition, 1.4f, 1f ); }
		if ( act == Act.Unveil && !struck && a >= 1.2f ) { struck = true; Unveiled = true; ShedVeils(); }
		hooks.RemoveAll( h => !IsInstanceValid( h ) || h.Finished );
		SunPuppet( a );
	}

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( target.X ); s.Add( target.Y ); s.Add( target.Z );
		s.Add( (float)MathF.Max( 0f, (float)(darkUntil - Clock.Now) ) ); s.Add( Unveiled ? 1f : 0f ); s.Add( locked ? 1f : 0f );
		SunWrite( s );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 8 ) return;
		var next = (Act)(int)s[0];
		target = new Vector3( s[2], s[3], s[4] );
		darkUntil = s[5] > 0f ? Clock.Now + s[5] : Math.Min( darkUntil, Clock.Now );
		if ( s[6] > 0.5f && !Unveiled ) { Unveiled = true; ShedVeils(); }
		locked = s[7] > 0.5f;
		if ( s.Length > 8 ) SunRead( s[8..] );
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
		sinceHit = 0f;
		if ( SunShot( index, damage ) ) { shooter?.RewardHit( false, false, scoreHit ); return; }
		if ( index == 9 )
		{
			// A hook's line: shot through, it snaps (she takes a little).
			MotherHook nearest = null;
			foreach ( var h in hooks ) if ( IsInstanceValid( h ) && (nearest is null || h.GlobalPosition.DistanceTo( position ) < nearest.GlobalPosition.DistanceTo( position )) ) nearest = h;
			nearest?.Shot( damage );
		}
		var scale = index switch
		{
			4 or 10 => act == Act.Brood ? BroodLureMultiplier : LureMultiplier,
			2 or 3 => EyeMultiplier,
			6 => MouthOpen ? MouthMultiplier : ShutMouthMultiplier,
			9 => 0.3f,
			_ => 1f,
		};
		var weak = WeakSpot( index );
		var wasAlive = !IsDead;
		var dealt = damage * scale * SunScale( index );
		health.OnDamage( new DamageInfo { Damage = dealt, Position = position, Origin = origin, Attacker = shooter } );
		if ( index is 4 or 10 ) LureHit( dealt );
		if ( gibs++ % 3 == 0 ) GibKit.Chips( Gibs, position, -direction, direction, weak ? 0.25f : 0.15f, 1, 0.6f );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, weak, scoreHit );
	}
	int gibs;

	/// <summary> Shots on the lure: in the dark they relight the lamps; under the lure they break its hold. </summary>
	void LureHit( float dealt )
	{
		if ( Puppet || health is null ) return;
		lureDamage += dealt;
		LastLightLure( dealt );
		if ( Dark && !Sun && lureDamage >= health.MaxHealth * RelightShare )
		{
			darkUntil = Clock.Now;
			lureDamage = 0f;
			Relights++;
			lureFlickerUntil = Clock.Now + 1f;
			Say( "THE LAMPS RELIGHT" );
			Sfx.Play( "mother_snuff", LureAt, 1f, 1.6f );
			if ( act == Act.LightsOut ) Done();   // dazzled, she breaks off her stalk
		}
		if ( act == Act.Lure && (float)sinceAct >= LureWindUp && lureDamage >= health.MaxHealth * LureBreakShare )
		{
			LureBreaks++;
			lureFlickerUntil = Clock.Now + 1.5f;
			Say( "THE LURE FLICKERS" );
			Sfx.Play( "mother_snuff", LureAt, 0.9f, 1.8f );
			Done();
		}
	}

	protected override void OnDied()
	{
		RaiseKilled();
		foreach ( var h in hooks ) if ( IsInstanceValid( h ) ) h.Snap();
		SunCleanup();
		// Her lure goes out and every moss lamp comes back on at once.
		darkUntil = -9;
		snuff = 0f;
		relitFlashUntil = Clock.Now + 1.5;
		skylightOutUntil = -9;
		StepSkylight();
		pathMark.Visible = false;
		Sfx.Play( "mother_roar", GlobalPosition, 1.6f, 0.6f );
		var look = new BossBurst.Look { Goo = Blood, Flesh = new[] { Violet, new Color( 0.5f, 0.1f, 0.3f ), new Color( 0.55f, 0.6f, 0.75f ) }, Gibs = Gibs, Size = 2f };
		BossBurst.Swell( this, body, () => body.GlobalPosition, look, () =>
		{
			var centre = body.GlobalPosition;
			GibKit.Burst( Gibs, MouthAt, lastShotDirection, 0.5f, 10, 1f );
			AlienBlast.Spawn( GetTree().CurrentScene, centre, 1.6f );
			BossBurst.Explode( this, centre, centre with { Y = Floor( centre ) }, lastShotDirection, look, "Lantern Mother" );
			QueueFree();
		} );
	}
}
