using Godot;

/// <summary>
/// The Deep Diver (user's design, after a giant diving suit; our own look): a boss from the pool on the shore and the wreck site
/// (<see cref="WaveDirector.DrawBosses"/>), about 17 m tall, bigger than the Lighthouse Hermit. A barnacled brass diving suit
/// on lead boots with one great round porthole in its helmet (smoked glass, no face ever shown: a human is in there), air hoses from the helmet to the
/// tank on its back, a long specimen net in one hand and a belt of glowing specimen jars. It wades toward the nearest player
/// and rests <see cref="BossPace"/> between four moves:
/// - Boot Stomp: a lead boot up high, then down: it hurts under the boot and rings of sand roll out (jump them);
/// - Net Sweep: the net swung back over its shoulder, then across in front; a player in the hoop is scooped up and slammed;
/// - Specimen Jar: a jar off the belt lobbed at a player (a ring marks where it lands); caught, they are stuck in the glass
///   until they mash jump (<see cref="JarMashes"/>), a teammate shoots it open, or the air runs out (<see cref="JarTime"/>);
/// - Porthole Flash: the porthole glows and flares; a player looking at it is blinded and burned (look away).
/// Its air hoses are the way in: <see cref="HoseShare"/> of its health shot into one cuts it (it gasps, staggered), and with
/// both cut the porthole glass shatters and the open porthole takes <see cref="EyeMultiplier"/> for the rest of the fight. At half
/// health it is enraged: quicker, two jars, a third ring. Metres, facing -Z, the root on the ground between its boots.
/// The build and motion are in DeepDiverLook.cs, the jar in DeepDiverFx.cs. The phases, the air and how it chooses are in
/// DeepDiverBrain.cs, the later moves in DeepDiverMoves.cs, the air line and geysers in DeepDiverAirLine.cs.
/// </summary>
public partial class DeepDiver : Creature
{
	public static readonly List<DeepDiver> All = new();
	public override bool CanScare => false;
	public override float AreaDamageScale => 0.6f;
	public override Color Blood => BloodRed;
	public override GibRecipe Gibs => GibRecipes.Crab( Canvas, Brass, BloodRed );
	public override bool WeakSpot( int index ) => index is HoseLIndex or HoseRIndex or CouplingIndex or PanelIndex || (index == EyeIndex && GlassGone);
	public override string Voice => "hull_groan";
	public override float VoicePitch => 0.7f;

	public float WalkSpeed = 3.4f, EnragedSpeed = 4.2f;
	public float KeepNear = 6f, KeepFar = 10f;
	/// <summary> Further off than this, it breaks into a fast stride after its target (playtest: you could just walk away). </summary>
	public float ChaseAt = 18f, StrideSpeed = 8f;
	// Boot Stomp.
	public float StompLift = 1.1f, StompDamage = 40f, StompReach = 4.5f;
	public int StompRings = 2;
	public float RingDamage = 18f, RingSpeed = 12f, RingReach = 30f, RingGap = 0.45f;
	// Net Sweep.
	public float NetWindup = 1.1f, NetSwing = 0.8f, NetDamage = 34f, NetCatch = 3.2f;
	// Specimen Jar.
	public float JarAim = 0.9f, JarFlight = 1.3f, JarRadius = 2.6f, JarTime = 6f, JarDps = 5f, JarBreakDamage = 15f, JarHealth = 160f;
	public int JarMashes = 8;
	// Porthole Flash.
	public float FlashCharge = 1.7f, FlashDamage = 22f, FlashCone = 45f, BlindTime = 2.4f;
	// Hits.
	public float HoseShare = 0.06f, StaggerTime = 2.4f;
	public float EyeMultiplier = 2.2f, GlassMultiplier = 0.5f, HelmetMultiplier = 0.4f, BootMultiplier = 0.5f, GloveMultiplier = 0.6f, TankMultiplier = 1.25f;
	public float EnrageAt = 0.5f;
	// Arrival: unseen high above while a mark shows where it will land, then it drops fast and slams into the sand.
	public float DropHeight = 110f, DropWarn = 0.8f, DropFall = 0.85f, DropRise = 2.3f, LandDamage = 30f, LandReach = 9f;
	public float LandAt => DropWarn + DropFall;
	public static int Landings;

	public const int EyeIndex = 0, GlassIndex = 1, HelmetIndex = 2, HoseLIndex = 3, HoseRIndex = 4, TorsoIndex = 5, ArmIndex = 6, LegIndex = 7, BootIndex = 8, TankIndex = 9, JarIndex = 10;
	public static readonly string[] Attacks = { "stomp", "net", "jar", "flash", "trawl", "short", "release", "leap", "grab", "barge", "pound", "swipe", "anchor" };

	/// <summary> Tests: it only attacks when told (Force), and what it has done. </summary>
	public bool OnlyWhenTold;
	public static int Stomps, StompHits, Sweeps, Scoops, Jars, Jarred, JarsBroken, Flashes, Blinded, HosesCut, Shattered, Enrages;

	public enum Act { Arrive, Walk, Stomp, Net, Jar, Flash, Stagger, Dead, Break, Suffocate, Trawl, Short, Release, Leap, Grab, Barge, Pound, Swipe, Anchor }
	Act act = Act.Arrive;
	TimeSince sinceAct;
	public Act Doing => act;
	public bool Enraged { get; private set; }
	public float HealthFraction => health?.Fraction ?? 0f;
	public bool GlassGone { get; private set; }
	public bool HoseCut( int side ) => hoseCut[side];
	readonly bool[] hoseCut = new bool[2];
	readonly float[] hoseTaken = new float[2];
	public bool FlashCharging => act == Act.Flash && (float)sinceAct < FlashCharge;

	public string Line { get; private set; } = "";
	public TimeSince TimeSinceLine { get; private set; } = 999f;
	void Say( string line ) { Line = line; TimeSinceLine = 0f; }

	/// <summary> When this machine's player was blinded by the porthole (the HUD whites the view out). </summary>
	public static double BlindedAt = -99;
	public static float BlindLeft => MathX.Clamp( 1f - (float)(Clock.Now - BlindedAt) / 2.4f, 0f, 1f );

	float ground;
	TimeSince sinceGround = 99f;
	TimeUntil nextAttack = 3f;
	bool struck;
	int ringsOut, jarsThrown;
	Vector3 aim;
	readonly Dictionary<PlayerSurvivor, Vector3> scooped = new();

	public static DeepDiver Spawn( Node parent, Vector3 position, float maxHealth ) =>
		Place( new DeepDiver { Name = "Deep Diver" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Setup()
	{
		BeginSetup( 15000f );
		if ( OnShipStage ) ShipWreck.OpenBreach();   // host and joiners alike: everyone's breach opens with it
		ground = GroundAt( GlobalPosition );
		GlobalPosition = GlobalPosition with { Y = ground + DropHeight };
		Build();
		BuildPanelPart();
		BuildPrecut();
		SetupWounds();
		Begin( Act.Arrive );
		if ( Nearest is { } first ) { var to = (first.RealPosition - GlobalPosition).Flat(); if ( to.LengthSquared() > 1f ) LookAt( GlobalPosition + to, Vector3.Up ); }
		Sfx.Play2D( "boss_spawn", 0.9f, 0.85f );
		Sfx.Play( "hull_groan", GlobalPosition, 1.6f, 0.6f );
	}

	protected override void Cleanup()
	{
		ReleaseScooped();
		ReleaseGrab( false );
		CleanupLine();
		foreach ( var j in SpecimenJar.All.ToList() ) if ( j.Diver == this ) j.Smash( false );
		if ( cue is not null && IsInstanceValid( cue ) ) cue.QueueFree();
		if ( dropMark is not null && IsInstanceValid( dropMark ) ) dropMark.QueueFree();
		HideAnchor();
	}

	float GroundAt( Vector3 p )
	{
		var g = Sculpt.GroundAt( p );
		return g != float.MinValue ? g : Sculpt.FloorBelow( this, p with { Y = p.Y + 12f }, 40f );
	}

	PlayerSurvivor Nearest => PlayerSurvivor.FindNearestAlive( GlobalPosition );
	public Vector3 Forward => (-GlobalBasis.Z).Flat().SafeNormal();

	public override void _Process( double delta )
	{
		if ( health is null || body is null ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		UpdateGore( dt );
		UpdateLine( dt );
		if ( act == Act.Dead ) { Animate( dt ); Die( dt ); return; }
		if ( Puppet ) { PuppetActs(); PuppetMoving( dt ); }
		else if ( !Frozen || act == Act.Arrive ) Think( dt );
		if ( !Puppet ) KeepOffShip();
		Animate( dt );
		HoldScooped();
	}

	/// <summary> How far off the hull it keeps on the ship stage (metres): it is fought on the sand outside (12/9). </summary>
	public const float ShipMargin = 7f;
	static bool OnShipStage => SeaTerrain.Area == SeaTerrain.Wreck && AreaTwo.ShipLevel && ShipWreck.Placed;

	/// <summary> The ship stage: never into the hull (it is too big for the rooms; players come out through the breach). </summary>
	void KeepOffShip()
	{
		if ( !OnShipStage ) return;
		var p = GlobalPosition;
		var kept = ShipWreck.KeepOut( p, ShipMargin );
		if ( kept.X != p.X || kept.Z != p.Z ) GlobalPosition = kept;
	}

	// ---- Thinking ----

	void Think( float dt )
	{
		if ( sinceGround > 0.2f && (act != Act.Arrive || (float)sinceAct > LandAt) ) { sinceGround = 0f; ground = GroundAt( GlobalPosition ); }
		var prey = Target;
		if ( act != Act.Walk ) Striding = MathF.Max( 0f, Striding - dt * 2f );
		Mind( dt );
		Geyser();
		var a = (float)sinceAct;
		if ( !Enraged && health.Fraction <= EnrageAt )
		{
			Enraged = true;
			Enrages++;
			Say( "THE DEEP DIVER IS FURIOUS" );
			Sfx.Play( "hull_groan", GlobalPosition, 1.8f, 0.5f );
		}
		switch ( act )
		{
			case Act.Arrive:
				Drop( a );
				if ( a >= LandAt + DropRise ) { Begin( Act.Walk ); nextAttack = Rng.Float( 1.5f, 2.5f ); }
				break;
			case Act.Walk:
				Walk( prey, dt, 1f );
				if ( prey is null || OnlyWhenTold ) break;
				if ( nextAttack <= 0f )
				{
					lastTarget = target;
					target = ChooseTarget() ?? prey;
					aim = target.RealPosition;
					Begin( ActOf( Pick( target ) ) );
				}
				break;
			case Act.Stomp:
				Face( prey, dt, 2f );
				if ( !struck && a >= StompLift ) { struck = true; Stomp(); }
				if ( struck && ringsOut < (Enraged ? StompRings + 1 : StompRings) && a >= StompLift + ringsOut * RingGap ) SendRing();
				if ( a >= StompLift + 1.4f ) Done();
				break;
			case Act.Net:
				if ( a < NetWindup ) { Face( prey, dt, 3f ); Close( prey, dt, 8f, 6f ); }
				if ( a >= NetWindup && a < NetWindup + NetSwing ) Scoop();
				if ( !struck && a >= NetWindup + NetSwing + 0.35f ) { struck = true; Slam(); }
				if ( a >= NetWindup + NetSwing + 1.2f ) Done();
				break;
			case Act.Jar:
				Face( prey, dt, 2f );
				// Aimed where they are running to, not where they were (playtest: the jars never landed on anyone).
				if ( a < JarAim && prey is not null ) aim = prey.RealPosition + prey.Controller.Velocity.Flat() * JarFlight * 0.85f;
				var throws = Enraged ? 2 : 1;
				if ( jarsThrown < throws && a >= JarAim + jarsThrown * 0.9f ) Throw();
				if ( a >= JarAim + throws * 0.9f + 0.6f ) Done();
				break;
			case Act.Flash:
				Face( prey, dt, 1.2f );
				if ( !struck && a >= FlashCharge ) { struck = true; Flash( true ); }
				if ( a >= FlashCharge + 1f ) Done();
				break;
			case Act.Stagger:
				if ( a < 1.4f )
				{
					// Reeling, it steps back.
					var back = Sculpt.InBounds( GlobalPosition - Forward * 1.3f * dt );
					GlobalPosition = back with { Y = GroundAt( back ) };
				}
				if ( a >= StaggerTime ) Done();
				break;
			default:
				ThinkMore( prey, dt, a );
				break;
		}
	}

	void Walk( PlayerSurvivor prey, float dt, float pace )
	{
		if ( prey is null ) { moving = 0f; return; }
		var to = (prey.WorldPosition - GlobalPosition).Flat();
		var d = to.Length();
		// Far off: it breaks into a fast stride (and slows out of it only once it is well in).
		var goal = d > ChaseAt ? 1f : d < ChaseAt - 6f ? 0f : Striding;
		var was = Striding;
		Striding = MathX.Lerp( Striding, goal, 1f - MathF.Exp( -(goal > Striding ? 1.6f : 3f) * dt ) );
		if ( was < 0.5f && Striding >= 0.5f && sinceStrideCall > 14f )
		{
			sinceStrideCall = 0f;
			Say( "HE'S COMING FOR YOU" );
			Sfx.Play( "hull_groan", ChestAt, 1.3f, 0.7f );
		}
		Face( prey, dt, MathX.Lerp( 1.2f, 2.4f, Striding ) );
		var want = d > KeepFar ? 1f : d < KeepNear ? -0.5f : 0.15f;
		moving = MathX.Lerp( moving, want, 1f - MathF.Exp( -2.5f * dt ) );
		var speed = MathX.Lerp( Enraged ? EnragedSpeed : WalkSpeed, StrideSpeed + 0.7f * (Phase - 1), Striding ) * pace * moving * Limp;
		var next = Sculpt.InBounds( GlobalPosition + Forward * speed * dt );
		GlobalPosition = next with { Y = MathX.Lerp( GlobalPosition.Y, GroundAt( next ), 1f - MathF.Exp( -8f * dt ) ) };
	}
	float moving;
	/// <summary> 0 walking, 1 in its fast stride (the legs and lean follow it). </summary>
	public float Striding { get; private set; }
	TimeSince sinceStrideCall = 99f;

	void Face( PlayerSurvivor prey, float dt, float rate )
	{
		if ( prey is null ) return;
		var to = (prey.WorldPosition - GlobalPosition).Flat();
		if ( to.LengthSquared() > 0.5f ) Face( to, rate, dt );
	}

	static Act ActOf( string attack ) => attack switch
	{
		"stomp" => Act.Stomp, "net" => Act.Net, "jar" => Act.Jar, "trawl" => Act.Trawl, "short" => Act.Short, "release" => Act.Release,
		"leap" => Act.Leap, "grab" => Act.Grab, "barge" => Act.Barge, "pound" => Act.Pound, "swipe" => Act.Swipe, "anchor" => Act.Anchor, _ => Act.Flash,
	};

	Act Begin( Act next )
	{
		act = next;
		sinceAct = 0f;
		struck = false;
		ringsOut = 0;
		jarsThrown = 0;
		switch ( next )
		{
			case Act.Stomp: Stomps++; stompPlant = FootAt( StompFoot ) with { Y = ground + AnkleY }; Sfx.Play( "hull_groan", GlobalPosition + Vector3.Up * 8f, 0.9f, 1.2f ); break;
			case Act.Net: Sweeps++; Say( "HOLD STILL, SPECIMEN" ); Sfx.Play( "sword_swish", HoopAt, 1.2f, 0.45f ); break;
			case Act.Jar: Jars++; Say( "INTO THE JAR WITH YOU" ); break;
			case Act.Flash: Flashes++; Say( "LOOK AWAY!" ); Sfx.Play( "lamp_focus", PortholeAt, 1.4f, 0.8f ); Sfx.Play( "queen_charge", PortholeAt, 0.8f, 0.7f ); break;
			case Act.Stagger: Sfx.Play( "stomach_gurgle", PortholeAt, 1.4f, 0.7f ); break;
		}
		StartMore( next );
		return next;
	}

	void Done()
	{
		if ( act == Act.Net ) ReleaseScooped();
		if ( act is Act.Grab or Act.Anchor ) ReleaseGrab( false );
		HideAnchor();
		var wasAttack = act is not (Act.Break or Act.Suffocate or Act.Stagger);
		Begin( Act.Walk );
		nextAttack = wasAttack ? Rest() : Rng.Float( 1.2f, 2f );
	}

	/// <summary> Tests and the dev menu: an attack now ("stomp", "net", "jar", "flash"). </summary>
	public void Force( string attack )
	{
		if ( IsDead ) return;
		if ( attack is "net" or "trawl" && !HasNet ) attack = "barge";
		if ( attack is "jar" or "grab" && !HasJarHand ) attack = AnyArm ? "pound" : "stomp";
		if ( attack == "stomp" && !CanStomp ) attack = AnyArm ? "pound" : "leap";
		if ( attack == "anchor" && !AnyHand ) attack = "leap";
		if ( attack == "swipe" && !AnyArm ) attack = CanStomp ? "stomp" : "leap";
		ReleaseScooped();
		ReleaseGrab( false );
		if ( Nearest is { } who ) target = who;
		if ( Nearest is { } p ) aim = p.RealPosition;
		Begin( ActOf( attack ) );
	}

	// ---- The moves ----

	void Stomp()
	{
		var at = stompPlant with { Y = ground };
		crouchV += 8f;
		Sfx.Play( "kraken_slam", at, 1.6f, 0.75f );
		Sfx.Play( "hermit_slam", at, 1.2f, 0.7f );
		SeaStir.Blast( at, 1.6f );
		SeaStir.SiltRing( at, 2.2f );
		AlienBlast.Spawn( GetTree().CurrentScene, at + Vector3.Up * 0.3f, 0.6f );
		foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive && p.Juice is { } j && p.RealPosition.DistanceTo( at ) < 30f ) j.Shake( 0.7f * (1f - p.RealPosition.DistanceTo( at ) / 30f) );
		if ( Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var off = (p.RealPosition - at).Flat();
			if ( off.Length() > StompReach || p.RealPosition.Y - at.Y > 3f ) continue;
			StompHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = StompDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = at } );
			NetPlayer.Push( c, off.SafeNormal() * 9f + Vector3.Up * 6f );
		}
	}

	void SendRing()
	{
		var at = stompPlant with { Y = ground };
		ShockRing.Send( GetTree().CurrentScene, at, RingSpeed, RingReach, Puppet ? 0f : RingDamage, 0f, this, sand: true );
		ringsOut++;
	}

	/// <summary> The swing: anyone the hoop passes through is caught in the net. </summary>
	void Scoop()
	{
		if ( Puppet ) return;
		var hoop = HoopAt;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || scooped.ContainsKey( p ) || c.Scripted ) continue;
			if ( (p.RealPosition + Vector3.Up * 1f).DistanceTo( hoop ) > NetCatch ) continue;
			Scoops++;
			scooped[p] = Vector3.Zero;
			c.Scripted = true;
			c.Velocity = Vector3.Zero;
			Sfx.Play( "octo_grab", hoop, 1f, 0.6f );
		}
	}

	void HoldScooped()
	{
		if ( scooped.Count == 0 ) return;
		foreach ( var p in scooped.Keys.ToList() )
		{
			if ( !IsInstanceValid( p ) || p.Controller is not { } c || !IsInstanceValid( c ) || !p.IsAlive ) { scooped.Remove( p ); continue; }
			c.GlobalPosition = HoopAt + Vector3.Down * 1.4f;
			c.Velocity = Vector3.Zero;
		}
	}

	/// <summary> The net comes down: everyone in it is slammed into the sand. </summary>
	void Slam()
	{
		var hoop = HoopAt;
		Sfx.Play( "kraken_slam", hoop, 1.2f, 0.9f );
		SeaStir.Blast( hoop with { Y = ground }, 1.2f );
		foreach ( var (p, _) in scooped.ToList() )
		{
			if ( !IsInstanceValid( p ) || p.Controller is not { } c ) continue;
			c.Scripted = false;
			var drop = c.GlobalPosition with { Y = GroundAt( c.GlobalPosition ) + 0.1f };
			c.GlobalPosition = drop;
			p.Health?.OnDamage( new DamageInfo { Damage = NetDamage, Attacker = this, Position = drop + Vector3.Up, Origin = hoop } );
			NetPlayer.Push( c, (drop - GlobalPosition).Flat().SafeNormal() * 6f + Vector3.Up * 3f );
			p.Juice?.Shake( 0.8f );
		}
		scooped.Clear();
	}

	void ReleaseScooped()
	{
		foreach ( var p in scooped.Keys ) if ( IsInstanceValid( p ) && p.Controller is { } c && IsInstanceValid( c ) ) c.Scripted = false;
		scooped.Clear();
	}

	void Throw()
	{
		jarsThrown++;
		var target = aim;
		if ( jarsThrown > 1 && Nearest is { } p ) target = p.RealPosition + p.Controller.Velocity.Flat() * 0.8f;
		target = target with { Y = GroundAt( target ) };
		Sfx.Play( "lure_throw", HandAt( 0 ), 1.2f, 0.6f );
		SpecimenJar.Throw( this, HandAt( 0 ), target, JarFlight, !Puppet );
		Cue( target );
	}

	/// <summary> A player hit by a landing jar (the host or offline). </summary>
	public void Catch( PlayerSurvivor p, SpecimenJar jar )
	{
		Jarred++;
		jar.Trap( p );
	}

	/// <summary> The porthole flares: a player looking at it is blinded and burned. Each machine whites out its own view; damage is the host's. </summary>
	void Flash( bool real )
	{
		var at = PortholeAt;
		leanV -= 2.5f;
		headPitchV -= 5f;
		Sfx.Play( "diver_flash", at, 1.2f, 0.7f );
		Sfx.Play( "shield_break", at, 0.9f, 0.6f );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			if ( !Looking( c, at ) ) continue;
			if ( p == PlayerSurvivor.Local ) { BlindedAt = Clock.Now; Blinded++; }
			if ( real && !Puppet ) p.Health?.OnDamage( new DamageInfo { Damage = FlashDamage, Attacker = this, Position = c.GlobalPosition + Vector3.Up, Origin = at } );
		}
	}

	/// <summary> Whether a player is facing the porthole (within the cone, nothing in the way). </summary>
	bool Looking( PlayerController c, Vector3 at )
	{
		var eye = c.Camera is { } cam && !c.IsRemote ? cam.GlobalPosition : c.EyeTransform.Origin;
		var look = c.Camera is { } cam2 && !c.IsRemote ? -cam2.GlobalBasis.Z : c.EyeAngles.Forward;
		var to = at - eye;
		if ( look.Dot( to.Normalized() ) < MathF.Cos( MathX.Rad( FlashCone ) ) ) return false;
		var tr = Trace.Ray( this, eye, at - to.Normalized() * 2.5f, Layers.World );
		return !tr.Hit;
	}

	MeshInstance3D cue;
	/// <summary> A ring on the sand where a jar will land. </summary>
	void Cue( Vector3 at )
	{
		if ( cue is null || !IsInstanceValid( cue ) )
		{
			var m = Sculpt.Glow( new Color( 0.4f, 1f, 0.6f ), 3f );
			m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
			m.AlbedoColor = m.AlbedoColor with { A = 0.7f };
			m.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
			cue = new MeshInstance3D { Name = "Jar Cue", Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1f, Rings = 40, RingSegments = 4 }, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			GetTree().CurrentScene.AddChild( cue );
		}
		cue.Visible = true;
		cue.GlobalPosition = at + Vector3.Up * 0.08f;
		cue.Scale = new Vector3( JarRadius, 0.4f, JarRadius );
		var t = cue.CreateTween();
		t.TweenInterval( JarFlight + 0.1f );
		t.TweenCallback( Callable.From( () => { if ( IsInstanceValid( cue ) ) cue.Visible = false; } ) );
	}

	// ---- Online: joiners draw the moves from the host's act and timer ----

	void PuppetActs()
	{
		var a = (float)sinceAct;
		if ( act == Act.Arrive ) Drop( a );
		if ( act == Act.Stomp )
		{
			if ( !struck && a >= StompLift ) { struck = true; Stomp(); }
			if ( struck && ringsOut < (Enraged ? StompRings + 1 : StompRings) && a >= StompLift + ringsOut * RingGap ) SendRing();
		}
		if ( act == Act.Jar && jarsThrown < (Enraged ? 2 : 1) && a >= JarAim + jarsThrown * 0.9f ) Throw();
		if ( act == Act.Flash && !struck && a >= FlashCharge ) { struck = true; Flash( false ); }
		PuppetMore( a );
	}

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( aim.X ); s.Add( aim.Y ); s.Add( aim.Z );
		s.Add( (hoseCut[0] ? 1 : 0) + (hoseCut[1] ? 2 : 0) + (GlassGone ? 4 : 0) + (Enraged ? 8 : 0) + LimbBits );
		// Who is stuck in a jar (two at most), for their copies of the glass.
		var trapped = SpecimenJar.All.Where( j => j.Diver == this && j.Held is not null ).Take( 2 ).ToList();
		s.Add( trapped.Count );
		foreach ( var j in trapped ) NetCreatures.WritePeer( s, j.Held.Controller.IsRemote ? j.Held.Controller.PeerId : Net.Me );
		WriteMore( s );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 7 ) return;
		var next = (Act)(int)s[0];
		aim = new Vector3( s[2], s[3], s[4] );
		var flags = (int)s[5];
		for ( var side = 0; side < 2; side++ ) if ( (flags & (1 << side)) != 0 && !hoseCut[side] ) CutHose( side );
		if ( (flags & 4) != 0 && !GlassGone ) Shatter();
		Enraged = (flags & 8) != 0;
		ReadLimbs( flags );
		var count = (int)s[6];
		var held = new List<long>();
		for ( var i = 0; i < count && 7 + i * 2 + 1 < s.Length; i++ ) held.Add( NetCreatures.ReadPeer( s, 7 + i * 2 ) );
		SpecimenJar.ShowHeld( this, held );
		var changed = next != act;
		ReadMore( s, 7 + count * 2 );
		if ( changed ) Begin( next );
		NetTimer( ref sinceAct, s[1], changed );
	}

	// ---- Hits and death ----

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		// A specimen jar: the glass takes it, not the diver.
		if ( index == JarIndex )
		{
			var jar = SpecimenJar.All.Where( j => j.Diver == this && j.Held is not null ).OrderBy( j => j.GlobalPosition.DistanceTo( position ) ).FirstOrDefault();
			if ( jar is not null && !Puppet ) jar.Hurt( damage );
			Sfx.Play( "trident_flesh", position, 0.3f, 2.2f );
			return;
		}
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;
		if ( IsDead ) return;
		NoteShot( direction, position, origin );
		var scale = index switch
		{
			EyeIndex => GlassGone ? EyeMultiplier : GlassMultiplier,
			GlassIndex => GlassMultiplier,
			HelmetIndex => HelmetMultiplier,
			HoseLIndex or HoseRIndex => 1.5f,
			BootIndex => BootMultiplier,
			ArmIndex => GloveMultiplier,
			TankIndex => TankMultiplier,
			CouplingIndex => CouplingMultiplier,
			PanelIndex => PanelMultiplier,
			_ => 1f,
		};
		if ( act == Act.Stagger ) scale *= 1.25f;
		if ( act == Act.Break ) scale *= BreakMultiplier;
		if ( act == Act.Suffocate ) scale *= SuffocateMultiplier;
		if ( index == GuardIndex )
		{
			// A hand over it: most of the shot is turned.
			scale *= GuardBlock;
			Sfx.Play( "shield_block", position, 0.5f, Rng.Float( 0.7f, 0.9f ) );
			if ( Rng.Float() < 0.3f ) DiverVent.Sparkle( position, -direction, 3 );
		}
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = damage * scale, Position = position, Origin = origin, Attacker = shooter } );
		HurtLimb( index, position, damage * scale );
		if ( !Puppet )
		{
			NoteThreat( shooter, damage * scale );
			HeatSpot( index, damage * scale );
			if ( index == ArmIndex && grabbed is not null ) grabHurt += damage * scale;
			if ( index == PanelIndex && !PanelCracked && (panelTaken += damage * scale) >= health.MaxHealth * PanelShare ) CrackPanel();
			if ( index == CouplingIndex && LineOn && (couplingTaken += damage * scale) >= health.MaxHealth * CouplingShare ) CutLine( false );
		}
		if ( index is HoseLIndex or HoseRIndex && !Puppet && !IsDead )
		{
			var side = index - HoseLIndex;
			if ( !hoseCut[side] )
			{
				hoseTaken[side] += damage * scale;
				if ( hoseTaken[side] >= health.MaxHealth * HoseShare ) CutHose( side );
			}
		}
		if ( index is GlassIndex or EyeIndex && !GlassGone ) Sfx.Play( "shield_block", position, 0.4f, Rng.Float( 0.8f, 1f ) );
		Wound( index, position, direction );
		if ( !IsDead ) ComeApart( position, direction );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, WeakSpot( index ), scoreHit );
	}
	int gibs;

	/// <summary> An air hose shot through: it whips loose venting bubbles, the diver gasps (staggered); both gone, the porthole floods and shatters. </summary>
	public void CutHose( int side )
	{
		if ( hoseCut[side] ) return;
		hoseCut[side] = true;
		HosesCut++;
		LoseHose( side );
		Say( hoseCut[0] && hoseCut[1] ? "ITS HELMET IS FLOODING" : "AN AIR HOSE IS CUT" );
		Sfx.Play( "stomach_gurgle", PortholeAt, 1.4f, 0.6f ); Sfx.Play( "diver_hiss", PortholeAt, 1.2f, 0.9f );
		if ( !Puppet && act != Act.Dead ) { ReleaseScooped(); Begin( Act.Stagger ); }
		if ( hoseCut[0] && hoseCut[1] && !GlassGone ) Shatter();
	}

	/// <summary> Testing aid and the dev menu: both hoses at once. </summary>
	public void CutBoth() { CutHose( 0 ); CutHose( 1 ); }

	void Shatter()
	{
		if ( GlassGone ) return;
		GlassGone = true;
		Shattered++;
		BreakGlass();
		Sfx.Play( "shield_break", PortholeAt, 1.6f, 0.7f );
	}

	protected override void OnDied()
	{
		act = Act.Dead;
		sinceAct = 0f;
		RaiseKilled();
		Say( "" );
		ReleaseScooped();
		ReleaseGrab( false );
		HideAnchor();
		if ( shortMesh is not null ) ShowShort( -1f, false );
		foreach ( var j in SpecimenJar.All.ToList() ) if ( j.Diver == this ) j.Smash( false );
		Sfx.Play( "hull_groan", GlobalPosition, 1.8f, 0.45f );
		foreach ( var part in FindChildren( "*", "StaticBody3D", true, false ).OfType<CreaturePart>().ToList() ) part.QueueFree();
	}

}
