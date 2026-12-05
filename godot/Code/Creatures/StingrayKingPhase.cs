using Godot;

/// <summary>
/// King R. Rockefeller IV's oil moves and his second phase (issue #64).
///
/// Spill and Spark (both phases): he sweeps low through the player laying a wide slick, rises, scrapes his flint and
/// flicks it alight; get onto clear ground or out first.
///
/// Phase 2, "Crude Awakening", at <see cref="Phase2At"/> of his health (a notch on the boss bar; built like the Deep
/// Diver's phases: the phase number is synced). The break: he crashes into the sand, the crown is knocked loose and
/// cracks (shot during the break it takes <see cref="CrownBonus"/> times the damage), his belly splits spilling oil across
/// the floor, and the crown falls off, black. Then: the arena's edge becomes a ring of burning oil (<see cref="OilFireRing"/>)
/// creeping slowly inward, squeezing the fight but never closing it; he is faster with shorter rests; Oil Rain (he flies
/// up and shakes oil down in a wide spray, fuel for his next flick); Call the Slicks (two regular oil rays glide out of the
/// burning edge to help, never more than <see cref="CallMax"/> at once); the carpet bomb drops 4 rows, the shock rings
/// come in pairs; a bare oil-soaked head, burning eyes and a flame off his tail.
/// </summary>
public partial class Stingray
{
	public const float Phase2At = 0.5f;
	/// <summary> The cracked crown, shot during the break, takes this many times the damage. </summary>
	public const float CrownBonus = 3f;
	public const float BreakTime = 4.5f, BreakCrash = 0.6f;
	// Spill and Spark.
	public float SpillSpeed = 11f, SpillGap = 2.2f, SpillRadius = 2.4f, SpillCooldown = 15f, SpillLength = 24f;
	public const float SparkTime = 1.5f;
	// Oil Rain.
	public float RainHeight = 7f, RainRadius = 10f, RainCooldown = 16f;
	public const int RainDrops = 10;
	public const float RainTime = 2.4f;
	// Call the Slicks.
	public const int CallMax = 2;
	public float CallCooldown = 22f;
	public const float CallTime = 1.6f;
	/// <summary> Phase 2: a paired shock ring comes this long after its partner. </summary>
	public const float PairGap = 0.18f;
	public const float FireStart = 26f, FireMin = 13f, FireCreep = 0.22f, FireMargin = 4f;

	/// <summary> Tests: breaks, Spill and Spark runs (slicks laid, sparks flicked), rain drops, rays called. </summary>
	public static int KingBreaks, SpillRuns, SpillSlicks, SparkFlicks, RainDropsOut, RaysCalled;

	/// <summary> 1, or 2 once he has broken at half health (Crude Awakening). </summary>
	public int KingPhase { get; private set; } = 1;
	/// <summary> The crown is cracked and loose (the break): shots on it take <see cref="CrownBonus"/>. </summary>
	public bool CrownLoose { get; private set; }
	public OilFireRing FireRing => fireRing is not null && IsInstanceValid( fireRing ) ? fireRing : null;
	public int CalledAlive { get { called.RemoveAll( r => !IsInstanceValid( r ) || r.IsDead ); return called.Count; } }

	TimeSince sinceSpill = 99f, sinceRain = 99f, sinceCall = 99f;
	int spillOut, rainOut, seed;
	bool sparked, crashShown, crownDropped, flameOn;
	Vector3 rainCentre, fireCentre;
	float fireRadius;
	OilFireRing fireRing;
	readonly List<Stingray> called = new();
	StandardMaterial3D eyeBurn;

	static StandardMaterial3D oilPaint;
	/// <summary> Glossy black fuel (drips, the crown once it comes off). </summary>
	public static StandardMaterial3D OilPaint() => oilPaint ??= new StandardMaterial3D { AlbedoColor = new Color( 0.02f, 0.02f, 0.025f ), Roughness = 0.06f, Metallic = 0.3f, ClearcoatEnabled = true, Clearcoat = 1f };

	/// <summary> Everything of a piece drawn in oil black (the crown when it comes off). </summary>
	static void Blacken( Node node )
	{
		foreach ( var n in node.FindChildren( "*", "MeshInstance3D", true, false ) )
			if ( n is MeshInstance3D m ) m.MaterialOverride = OilPaint();
	}

	/// <summary> The rest after an attack: shorter in phase 2. </summary>
	float Rest() => BossPace.Next() * (KingPhase >= 2 ? 0.7f : 1f);

	// ---- The host: starting the acts ----

	void PhaseBegin( Act next )
	{
		var prey = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		var feet = prey?.WorldPosition ?? GlobalPosition;
		switch ( next )
		{
			case Act.SpillRun:
				sinceSpill = 0f;
				// Straight through the player and on, from where he is.
				var d = (feet - GlobalPosition).Flat();
				lineDir = d.LengthSquared() > 0.25f ? d.Normalized() : GlobalBasis.Z.Flat().SafeNormal() * -1f;
				lineFrom = GlobalPosition with { Y = feet.Y };
				break;
			case Act.RainRise: sinceRain = 0f; rainCentre = feet; seed = Rng.Int( 1, 1 << 20 ); break;
			case Act.Rain: rainCentre = feet; break;
			case Act.Call: sinceCall = 0f; break;
			case Act.Break: seed = Rng.Int( 1, 1 << 20 ); break;
		}
	}

	/// <summary> The host: health down to half starts the break (not mid dive, run or burrow). </summary>
	void CheckBreak()
	{
		if ( Puppet || KingPhase != 1 || IsDead || health is null || health.Fraction > Phase2At ) return;
		if ( act is not (Act.Prowl or Act.Recover or Act.Flick or Act.Climb or Act.ShockRise or Act.BombClimb or Act.BombMark) ) return;
		KingPhase = 2;
		KingBreaks++;
		Begin( Act.Break );
	}

	// ---- The host: each act ----

	bool PhaseThink( PlayerSurvivor prey, Vector3 feet, Vector3 chest, float dist, Vector3 dir, float a, float dt, ref Vector3 wish, ref float wantY )
	{
		var pos = GlobalPosition;
		switch ( act )
		{
			case Act.SpillRun:
			{
				// Low and fast along the line, laying oil (the slicks are laid in PhaseFrame on every copy).
				Face( lineDir, 6f, dt );
				var from = pos + Vector3.Up * 0.1f * Size;
				var wall = Trace.Sphere( this, 0.3f * Size, from, from + lineDir * 1.2f * Size, Layers.World );
				var along = (pos - lineFrom).Flat().Dot( lineDir );
				if ( wall.Hit || along > SpillLength || a > 3.5f ) { velocity = lineDir * SpillSpeed * 0.4f; Begin( Act.SparkRise ); return false; }
				velocity = lineDir * SpillSpeed;
				var next = pos + velocity * (float)dt;
				next.Y = MathX.Lerp( pos.Y, groundMax + Clear + 0.35f * Size, 1f - MathF.Exp( -6f * dt ) );
				next.Y = MathF.Max( next.Y, groundMax + Clear );
				GlobalPosition = Sculpt.InBounds( next );
				return true;
			}
			case Act.SparkRise:
			{
				// Up off the slick, turning back to it; the flick comes in PhaseFrame.
				Face( -lineDir, 3f, dt );
				wantY = groundMax + CruiseHeight + 4f;
				wish = Vector3.Zero;
				if ( a > SparkTime + 0.8f ) Begin( Act.Recover );
				return false;
			}
			case Act.Break:
			{
				// He crashes onto the sand and lies there writhing.
				velocity = velocity.Lerp( Vector3.Zero, 1f - MathF.Exp( -4f * dt ) );
				var low = groundMax + Clear;
				var y = a < BreakCrash ? MathF.Max( low, pos.Y - 14f * dt ) : low;
				GlobalPosition = Sculpt.InBounds( new Vector3( pos.X, y, pos.Z ) + velocity * dt );
				ySpeed = 0f;
				if ( a > BreakTime ) Begin( Act.Recover );
				return true;
			}
			case Act.RainRise:
			{
				Face( dir, 2f, dt );
				wantY = MathF.Max( Ground( feet, false ), groundMax ) + RainHeight;
				wish = dist > 6f ? dir * 3f : Vector3.Zero;
				var roof = Trace.Ray( this, pos, pos + Vector3.Up * 1.2f * Size, Layers.World ).Hit;
				if ( (pos.Y > wantY - 0.6f && a > 0.8f) || a > 2.4f || roof ) Begin( Act.Rain );
				return false;
			}
			case Act.Rain:
			{
				// Hanging up there shaking oil down (the drops fall in PhaseFrame).
				Face( dir, 2f, dt );
				wantY = pos.Y;
				wish = Vector3.Zero;
				if ( a > RainTime ) Begin( Act.Recover );
				return false;
			}
			case Act.Call:
			{
				Face( dir, 3f, dt );
				wish = Vector3.Zero;
				wantY = groundMax + CruiseHeight + 1f * Size;
				if ( !struck && a > CallTime * 0.5f ) { struck = true; CallSlicks( prey ); }
				if ( a > CallTime ) Begin( Act.Recover );
				return false;
			}
		}
		return false;
	}

	/// <summary> Two oil rays glide out of the burning edge (never more than <see cref="CallMax"/> of his alive). </summary>
	void CallSlicks( PlayerSurvivor prey )
	{
		if ( GetTree()?.CurrentScene is not Node3D scene ) return;
		var d = WaveDirector.Current;
		var health = d is null ? 400f : d.StingrayBaseHealth + d.StingrayHealthPerWave * (d.Wave - 1);
		var centre = FireRing?.Centre ?? GlobalPosition;
		var reach = FireRing is { } ring ? ring.Radius - 2f : 14f;
		var toward = prey is null ? Vector3.Forward : (prey.RealPosition - centre).Flat().SafeNormal();
		for ( var i = CalledAlive; i < CallMax; i++ )
		{
			var angle = MathF.Atan2( toward.Z, toward.X ) + (i == 0 ? -0.7f : 0.7f);
			var at = centre + new Vector3( MathF.Cos( angle ), 0f, MathF.Sin( angle ) ) * reach;
			at = Sculpt.InBounds( at );
			var ground = Sculpt.GroundAt( at );
			if ( ground != float.MinValue ) at.Y = ground + 0.6f;
			var ray = Spawn( scene, at, health );
			if ( ray is null ) continue;
			called.Add( ray );
			RaysCalled++;
		}
	}

	// ---- Every copy: what each act shows and drops ----

	/// <summary> True when it drew a cue on the sand this frame. </summary>
	bool PhaseFrame( float a )
	{
		var scene = GetTree()?.CurrentScene as Node3D;
		switch ( act )
		{
			case Act.SpillRun:
			{
				var along = (GlobalPosition - lineFrom).Flat().Dot( lineDir );
				while ( spillOut < 14 && spillOut * SpillGap <= along )
				{
					OilSlick.Spill( this, lineFrom + lineDir * spillOut * SpillGap, SpillRadius, 14f, 0.35f );
					spillOut++;
					SpillSlicks++;
				}
				return false;
			}
			case Act.SparkRise:
			{
				// The laid line glows red: the spark is coming.
				if ( spillOut > 0 )
				{
					CueMesh();
					cue.Visible = true;
					cueMesh.ClearSurfaces();
					cueMesh.SurfaceBegin( Mesh.PrimitiveType.Triangles );
					GroundRing.Strip( cueMesh, this, lineFrom, lineFrom + lineDir * (spillOut - 1) * SpillGap, SpillRadius, Warn( a > SparkTime * 0.5f, a, 0.6f ) );
					cueMesh.SurfaceEnd();
				}
				if ( a < SparkTime && sinceKingFx > 0.07f && scene is not null ) { sinceKingFx = 0f; FlintSparks.Burst( scene, FlintAt, Vector3.Up, 6, Size ); }
				if ( a >= SparkTime && !sparked )
				{
					sparked = true;
					SparkFlicks++;
					var mid = lineFrom + lineDir * MathF.Max( 0, spillOut - 1 ) * SpillGap * 0.5f;
					var target = mid with { Y = CueGround( mid ) };
					var from = FlintAt + Vector3.Up * 0.3f * Size;
					var flight = MathF.Max( 0.3f, from.DistanceTo( target ) / FlickSpeed );
					var v = (target - from) / flight;
					v.Y += 2.5f * flight * 0.5f;
					FlintFireball.Flick( this, from, v, Puppet ? 0f : FlickDamage, FlickSize );
				}
				return spillOut > 0;
			}
			case Act.Break:
			{
				if ( a >= BreakCrash && !crashShown ) { crashShown = true; Crash(); }
				// The cracked crown jitters loose.
				if ( crown is not null && IsInstanceValid( crown ) && crown.GetParent() == body )
					crown.Rotation = new Vector3( MathX.Rad( -8f + 14f * MathF.Sin( a * 23f ) * (a > BreakCrash ? 1f : 0f) ), 0f, MathX.Rad( 18f ) );
				if ( a >= BreakTime - 0.4f && !crownDropped ) { crownDropped = true; CrownOff( Vector3.Up * 4f + GlobalBasis.Z * 2f ); }
				return false;
			}
			case Act.Rain:
			{
				// Drops shaken off him, falling on the spots worked out from the shared seed.
				var rng = new Random( seed );
				while ( rainOut < RainDrops && a >= rainOut * (RainTime * 0.8f / RainDrops) )
				{
					Vector3 spot = default;
					for ( var k = 0; k <= rainOut; k++ )
					{
						var angle = (float)rng.NextDouble() * MathF.Tau;
						var r = RainRadius * MathF.Sqrt( (float)rng.NextDouble() );
						spot = rainCentre + new Vector3( MathF.Cos( angle ) * r, 0f, MathF.Sin( angle ) * r );
					}
					spot.Y = CueGround( spot with { Y = spot.Y + 2f } );
					var from = body.GlobalTransform * new Vector3( Rng.Float( -HalfSpan, HalfSpan ) * 0.7f, -0.05f, Rng.Float( -0.3f, 0.3f ) );
					OilDrop.Fall( this, from, spot );
					rainOut++;
					RainDropsOut++;
				}
				if ( sinceKingFx > 0.05f ) { sinceKingFx = 0f; GpuFx.SandPuff( body.GlobalTransform * new Vector3( Rng.Float( -HalfSpan, HalfSpan ), -0.05f, 0f ), Vector3.Down * 2f, new Color( 0.02f, 0.02f, 0.03f, 0.85f ), 3f * Size, 0.8f ); }
				return false;
			}
		}
		return false;
	}

	/// <summary> The break's crash: sand flies, his belly splits and oil spills across the floor round him. </summary>
	void Crash()
	{
		var at = GlobalPosition with { Y = CueGround( GlobalPosition ) };
		for ( var i = 0; i < 36; i++ )
		{
			var dir = (Rng.OnSphere().Flat() + Vector3.Up * 0.4f).SafeNormal();
			GpuFx.SandPuff( at + Rng.InSphere( 3f ).Flat() + Vector3.Up * 0.1f, dir * Rng.Float( 2f, 6f ), new Color( 0.62f, 0.58f, 0.5f, 0.8f ), Rng.Float( 10f, 20f ), Rng.Float( 0.9f, 1.6f ) );
		}
		Sfx.Play( "kraken_slam", at, 1.2f, 0.8f );
		Sfx.Play( "barrel_burst", at, 1f, 0.6f );
		ShakeNear( at, 1f, 26f );
		var rng = new Random( seed );
		OilSlick.Spill( this, at, 3.4f, 40f, 1f );
		for ( var i = 0; i < 9; i++ )
		{
			var angle = (float)rng.NextDouble() * MathF.Tau;
			var r = 3.5f + 6f * (float)rng.NextDouble();
			OilSlick.Spill( this, at + new Vector3( MathF.Cos( angle ) * r, 0f, MathF.Sin( angle ) * r ), 1.6f + (float)rng.NextDouble(), 30f, 1.2f );
		}
		// A few cracks across the crown.
		if ( crown is not null && IsInstanceValid( crown ) )
			for ( var k = 0; k < 3; k++ )
				Sculpt.Blob( crown, new Vector3( MathF.Cos( k * 2.1f ) * 0.13f, 0.04f, MathF.Sin( k * 2.1f ) * 0.13f ), new Vector3( 0.006f, 0.06f, 0.012f ), OilPaint(), new Basis( Vector3.Forward, 0.4f * (k - 1) ), "Crown Crack" );
	}

	/// <summary> An act starts (every copy): its line on the HUD, its sounds, its counters. </summary>
	void PhaseEnter( Act from, Act to )
	{
		if ( from == Act.Break ) StartFire();
		switch ( to )
		{
			case Act.SpillRun:
				Say( "SPILL AND SPARK!" );
				SpillRuns++;
				spillOut = 0;
				Sfx.Play( "dive_whoosh", GlobalPosition, 1f, 0.6f );
				break;
			case Act.SparkRise:
				sparked = false;
				Sfx.Play( "flint_scrape", GlobalPosition, 1.1f, 0.7f );
				break;
			case Act.Break:
				KingPhase = 2;
				CrownLoose = true;
				crashShown = false;
				crownDropped = false;
				Say( "CRUDE AWAKENING!" );
				Sfx.Play( "queen_scream", GlobalPosition, 1.3f, 0.5f );
				break;
			case Act.RainRise:
				Say( "OIL RAIN!" );
				Sfx.Play( "swim", GlobalPosition, 0.9f, 0.6f );
				break;
			case Act.Rain:
				rainOut = 0;
				Sfx.Play( "goo_spray", GlobalPosition, 1.2f, 0.6f );
				break;
			case Act.Call:
				Say( "CALL THE SLICKS!" );
				Sfx.Play( "kraken_rise", GlobalPosition, 1f, 0.8f );
				break;
		}
		if ( from == Act.Break ) CrownLoose = false;
	}

	/// <summary> The break is over: the edge of the fight catches fire (the host picks where; joiners get it in the snapshot). </summary>
	void StartFire()
	{
		if ( !Puppet )
		{
			// Centred on the fight (the king and every player) and big enough to take every player in: nobody is caught outside.
			var (lo, hi) = (GlobalPosition, GlobalPosition);
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( !p.IsAlive ) continue;
				var at = p.RealPosition;
				lo = new Vector3( MathF.Min( lo.X, at.X ), lo.Y, MathF.Min( lo.Z, at.Z ) );
				hi = new Vector3( MathF.Max( hi.X, at.X ), hi.Y, MathF.Max( hi.Z, at.Z ) );
			}
			fireCentre = new Vector3( (lo.X + hi.X) * 0.5f, GlobalPosition.Y, (lo.Z + hi.Z) * 0.5f );
			var far = (GlobalPosition - fireCentre).Flat().Length() + FireMargin;
			foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive ) far = MathF.Max( far, (p.RealPosition - fireCentre).Flat().Length() + FireMargin );
			// The usual size; players further apart than that still all get taken in.
			fireRadius = MathF.Max( far, FireStart );
			Speed *= 1.2f;
			BombRunSpeed *= 1.15f;
		}
		MakeFireRing();
	}

	void MakeFireRing()
	{
		if ( FireRing is not null || fireRadius <= 0f || GetTree()?.CurrentScene is not Node3D scene ) return;
		fireRing = OilFireRing.Light( scene, this, fireCentre, fireRadius, Puppet );
		spawned.Add( fireRing );
	}

	/// <summary> Every frame, every copy: the break check (host), phase 2's look, the fire ring kept in step. </summary>
	void KingLookFrame( float dt )
	{
		CheckBreak();
		if ( KingPhase < 2 || act == Act.Break ) return;
		if ( FireRing is null ) MakeFireRing();
		if ( FireRing is { } ring )
		{
			if ( Puppet ) ring.Radius = fireRadius;   // the host's creeps; a joiner's follows it
			else fireRadius = ring.Radius;
		}
		if ( !crownDropped && crown is not null && IsInstanceValid( crown ) && crown.GetParent() == body ) { crownDropped = true; CrownOff( Vector3.Up * 4f ); }
		if ( !flameOn && barb is not null && IsInstanceValid( barb ) && !tailGone )
		{
			// The tail catches: a flame off the flint, and the eyes burn.
			flameOn = true;
			DiverFlame.On( barb, Vector3.Zero, 0.4f, 3, quiet: true );
			eyeBurn ??= Sculpt.Glow( new Color( 1f, 0.45f, 0.12f ), 4.5f );
			foreach ( var eye in eyes )
				if ( IsInstanceValid( eye ) && eye.GetNodeOrNull<MeshInstance3D>( "Eye Rim" ) is { } rim ) rim.MaterialOverride = eyeBurn;
		}
	}

	// ---- Online ----

	void PhaseWrite( List<float> s )
	{
		s.Add( KingPhase ); s.Add( seed );
		s.Add( fireCentre.X ); s.Add( fireCentre.Y ); s.Add( fireCentre.Z ); s.Add( fireRadius );
		s.Add( rainCentre.X ); s.Add( rainCentre.Y ); s.Add( rainCentre.Z );
	}

	void PhaseRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 9 ) return;
		KingPhase = (int)s[0];
		seed = (int)s[1];
		fireCentre = new Vector3( s[2], s[3], s[4] );
		fireRadius = s[5];
		rainCentre = new Vector3( s[6], s[7], s[8] );
	}

	void PhaseCleanup()
	{
		if ( fireRing is not null && IsInstanceValid( fireRing ) ) fireRing.QueueFree();
		fireRing = null;
		// His rays crumble with him (the host's; joiners' copies follow).
		if ( !Puppet )
			foreach ( var r in called ) if ( IsInstanceValid( r ) && !r.IsDead ) r.Health?.OnDamage( new DamageInfo { Damage = 1_000_000f } );
		called.Clear();
		OilSlick.ClearFrom( this );
	}

	/// <summary> Tests: into phase 2 now (as if shot to half health). </summary>
	public void ForceBreak() { if ( Puppet || KingPhase != 1 ) return; KingPhase = 2; KingBreaks++; Begin( Act.Break ); }
}

/// <summary>
/// Phase 2's arena edge (issue #64): a ring of burning oil round where King R. Rockefeller IV broke, creeping slowly
/// inward to <see cref="Stingray.FireMin"/> (squeezing the fight, never closing it). A player out past it burns (the host
/// does the damage); it lights any slick it reaches. Flames stand along it every couple of metres over a black band.
/// </summary>
public partial class OilFireRing : Node3D
{
	public static readonly List<OilFireRing> All = new();
	public const float BurnDps = 12f;
	/// <summary> Tests: burns it dealt. </summary>
	public static int Burns;
	public Vector3 Centre { get; private set; }
	public float Radius;
	Node3D owner;
	bool harmless;
	float check, rebuild;
	readonly List<DiverFlame> flames = new();
	ImmediateMesh band;
	StandardMaterial3D bandPaint;
	readonly Dictionary<ulong, double> lastCurse = new();
	/// <summary> Players that have been inside since they last came back: one turning up outside (respawned, joined) widens it. </summary>
	readonly HashSet<ulong> been = new();
	/// <summary> Tests: times it widened for a player who turned up outside it. </summary>
	public static int Widened;

	/// <summary> A player came back (respawned somewhere): the next time it sees them outside, it takes them in. </summary>
	public static void Forget( Node player )
	{
		foreach ( var r in All ) r.been.Remove( player.GetInstanceId() );
	}
	const int Flames = 36;

	public static OilFireRing Light( Node3D scene, Node3D owner, Vector3 centre, float radius, bool harmless )
	{
		var r = new OilFireRing { Name = "Oil Fire Ring", Centre = centre, Radius = radius, owner = owner, harmless = harmless, TopLevel = true };
		scene.AddChild( r );
		r.GlobalTransform = Transform3D.Identity;
		return r;
	}

	public override void _Ready()
	{
		All.Add( this );
		band = new ImmediateMesh();
		bandPaint = new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled, VertexColorUseAsAlbedo = true };
		bandPaint.SetMeta( "no_caustics", true );
		AddChild( new MeshInstance3D { Name = "Burning Band", Mesh = band, MaterialOverride = bandPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		for ( var i = 0; i < Flames; i++ )
		{
			var holder = new Node3D { Name = "Flame Spot" };
			AddChild( holder );
			flames.Add( DiverFlame.On( holder, Vector3.Zero, 0.5f, 3, quiet: true ) );
		}
		Sfx.Play( "torch_roar", Centre, 1.4f, 0.6f );
		Place();
	}

	public override void _ExitTree() => All.Remove( this );

	float Ground( Vector3 p )
	{
		var g = Sculpt.GroundAt( p );
		return g != float.MinValue ? g : Centre.Y;
	}

	/// <summary> The flames and the black band where the ring is now. </summary>
	void Place()
	{
		for ( var i = 0; i < flames.Count; i++ )
		{
			if ( !IsInstanceValid( flames[i] ) || flames[i].GetParent() is not Node3D holder ) continue;
			var angle = i * MathF.Tau / flames.Count;
			var p = Centre + new Vector3( MathF.Cos( angle ), 0f, MathF.Sin( angle ) ) * Radius;
			holder.GlobalPosition = p with { Y = Ground( p ) + 0.05f };
		}
		band.ClearSurfaces();
		band.SurfaceBegin( Mesh.PrimitiveType.Triangles );
		GroundRing.Flat( band, this, Centre, Radius - 0.8f, Radius + 2.5f, new Color( 0.03f, 0.02f, 0.02f, 0.85f ), 72 );
		GroundRing.Flat( band, this, Centre, Radius - 0.3f, Radius + 0.6f, new Color( 1f, 0.45f, 0.1f, 0.55f ), 72 );
		band.SurfaceEnd();
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		var was = Radius;
		if ( !harmless ) Radius = MathF.Max( Stingray.FireMin, Radius - Stingray.FireCreep * dt );
		rebuild -= dt;
		if ( rebuild <= 0f || MathF.Abs( was - Radius ) > 0.5f ) { rebuild = 0.3f; Place(); }
		check -= dt;
		if ( check > 0f ) return;
		check = 0.25f;
		OilSlick.IgniteRing( Centre, Radius - 0.5f, Radius + 1f );
		if ( harmless || Net.IsClient ) return;
		var now = Clock.Now;
		foreach ( var p in PlayerSurvivor.All )
		{
			var id = p.GetInstanceId();
			if ( !p.IsAlive ) { been.Remove( id ); continue; }
			var feet = p.RealPosition;
			var off = (feet - Centre).Flat().Length();
			if ( off < Radius - 0.4f ) { been.Add( id ); continue; }
			// Never been inside (lit round them, respawned or joined outside): it takes them in rather than burning them.
			if ( been.Add( id ) ) { Radius = off + Stingray.FireMargin; Widened++; Place(); continue; }
			Burns++;
			p.Health?.OnDamage( new DamageInfo { Damage = BurnDps * 0.25f, Attacker = IsInstanceValid( owner ) ? owner : null, Position = feet + Vector3.Up * 0.3f, Origin = Centre } );
			if ( !lastCurse.TryGetValue( id, out var t ) || now - t > 1.5f ) { lastCurse[id] = now; p.Afflictions?.Cursed( PlayerAfflictions.Curse.Burn ); }
		}
	}
}

/// <summary> A drop of Oil Rain: a glossy black blob falling from the king onto its spot, where it splashes into a slick. </summary>
public partial class OilDrop : Node3D
{
	public static readonly List<OilDrop> All = new();
	Vector3 from, to;
	float age, fall;
	Node3D owner;

	public static void Fall( Node3D owner, Vector3 from, Vector3 to )
	{
		if ( owner?.GetTree()?.CurrentScene is not Node3D scene ) return;
		var d = new OilDrop { Name = "Oil Drop", from = from, to = to, owner = owner, fall = MathX.Clamp( MathF.Sqrt( 2f * MathF.Max( 0.5f, from.Y - to.Y ) / 9f ), 0.4f, 1.6f ), TopLevel = true };
		scene.AddChild( d );
		d.GlobalPosition = from;
	}

	public override void _Ready()
	{
		All.Add( this );
		Sculpt.Blob( this, Vector3.Zero, new Vector3( 0.35f, 0.5f, 0.35f ), Stingray.OilPaint(), name: "Drop" );
	}

	public override void _ExitTree() => All.Remove( this );

	public override void _Process( double delta )
	{
		age += (float)delta;
		var u = MathX.Clamp( age / fall, 0f, 1f );
		GlobalPosition = new Vector3( MathX.Lerp( from.X, to.X, u ), MathX.Lerp( from.Y, to.Y, u * u ), MathX.Lerp( from.Z, to.Z, u ) );
		if ( u < 1f ) return;
		if ( IsInstanceValid( owner ) ) OilSlick.Spill( owner, to, 1.7f, 16f, 0.3f );
		GpuFx.SandPuff( to + Vector3.Up * 0.1f, Vector3.Up * 0.8f, new Color( 0.02f, 0.02f, 0.03f, 0.8f ), 5f, 0.6f );
		QueueFree();
	}
}
