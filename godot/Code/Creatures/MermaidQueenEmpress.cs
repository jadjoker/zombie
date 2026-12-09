using Godot;

/// <summary>
/// The Mermaid Queen's third phase (user's ask 12/8: make her go hard): at a quarter of her health she is crowned
/// Empress of the Deep (<see cref="Act.Coronation"/>) and gains three moves, all safe among Atlantis's halls and arches:
/// - Mirror Court: she splits into three; two are copies with no glowing heart, and all three fling pearls. A shot copy
///   shatters like glass;
/// - Coral Cage: coral spires burst up from the floor in a ring round a player (only on open floor, a wall closes the
///   ring itself) and crush whoever is still inside when they snap shut; shoot a spire to break out;
/// - Eclipse Gaze: all four eyes fire at once, a cross of beams down to the floor and out along it, turning round her;
///   jump them or get behind a wall.
/// At <see cref="SwanSongAt"/> she sings her Swan Song: every player who can see her is drawn in hard; shoot her throat
/// or heart enough to choke it off and stun her, or be bitten, and at its end she shrieks.
/// </summary>
public partial class MermaidQueen
{
	public const float EmpressAt = 0.25f, SwanSongAt = 0.1f;   // user's ask 12/8: 10% (was 6%)
	public bool Empress { get; private set; }
	/// <summary> 1, 2 once ascended, 3 as Empress (the boss song plays faster in each). </summary>
	public int Phase => Empress ? 3 : Ascended ? 2 : 1;
	public static readonly string[] EmpressAttacks = { "song", "pearls", "riptide", "guard", "mirror", "cage", "eclipse" };
	public static int Coronations, Courts, MirrorsBroken, MirrorPearls, Cages, CageCrushes, SpiresBroken, Eclipses, EclipseHits, SwanSongs, SwanBites, SwanChokes, SwanShrieks;

	// Coronation.
	public const float CoronationTime = 3f, CrownAt = 1.4f;
	// Mirror Court.
	public float MirrorTime = 8f;
	public float MirrorThrowEvery = 0.75f;
	public const int MirrorCopies = 2, MirrorIndex = 20;
	// Coral Cage.
	public float CageRadius = 3.4f;
	public const int CageSpires = 14, SpireIndex = 30;
	public float CageTime = 4.5f;
	public float CageDamage = 55f;
	public float SpireHeight = 3.6f;
	public float SpireHealth = 240f;
	public const float CageCast = 1.3f, CageAt = 0.6f;
	// Eclipse Gaze.
	public float EclipseCharge = 1.5f;
	public float EclipseTime = 5.5f;
	public float EclipseSpin = 0.8f;
	public float EclipseReach = 26f;
	public float EclipseHit = 22f;
	/// <summary> How high the beams run over the floor; a player whose feet are over <see cref="EclipseClear"/> clears them. </summary>
	public const float EclipseHeight = 0.55f, EclipseClear = 0.8f;
	// Swan Song.
	public float SwanWindUp = 1.2f;
	public float SwanTime = 9f;
	public float SwanPull = 5f;
	public float SwanBiteDamage = 90f;
	public float SwanChokeShare = 0.02f;
	public float SwanStun = 4f;
	public float SwanAgain = 25f;
	public float SwanBodyMultiplier = 0.4f;
	public float SwanShriekDamage = 40f;

	TimeUntil swanReady;
	float swanTaken;
	readonly Dictionary<PlayerSurvivor, double> swanBitten = new();
	public bool InSwanSong => act == Act.SwanSong;

	/// <summary> The phase changes and the Swan Song, checked before anything else she does. </summary>
	bool PhaseChecks()
	{
		if ( Ascended && !Empress && health.Fraction <= EmpressAt && act is not (Act.Arrive or Act.Bite or Act.Ascend or Act.Coronation or Act.Dead) )
		{
			Begin( Act.Coronation );
			return true;
		}
		if ( Empress && health.Fraction <= SwanSongAt && swanReady <= 0f && act is Act.Swim )
		{
			Begin( Act.SwanSong );
			return true;
		}
		return false;
	}

	/// <summary> Her third phase's acts, from Think. False when it is not one of them. </summary>
	bool EmpressThink( PlayerSurvivor prey, float a, float dt )
	{
		switch ( act )
		{
			case Act.Coronation:
				Hold( prey, dt, 1f );
				Coronation( a );
				return true;
			case Act.Mirror:
				Court( prey, a, dt );
				return true;
			case Act.Cage:
				Hold( prey, dt, 3f );
				if ( !struck && a >= CageAt ) { struck = true; if ( cageTarget is { } t && IsInstanceValid( t ) && t.IsAlive ) CastCage( t.RealPosition ); }
				if ( a >= CageCast ) Done();
				return true;
			case Act.Eclipse:
				Hold( null, dt, 0f );
				EclipseMove( a, dt );
				return true;
			case Act.SwanSong:
				Hold( prey, dt, 2f );
				SwanSong( a, dt );
				return true;
			case Act.Stunned:
				Hold( null, dt, 0f );
				if ( a >= SwanStun ) Done( 1f );
				return true;
		}
		return false;
	}

	void BeginEmpress( Act next )
	{
		switch ( next )
		{
			case Act.Coronation:
				Say( "EMPRESS OF THE DEEP" );
				Coronations++;
				Sfx.Play( "queen_scream", GlobalPosition, 1.8f, 0.75f );
				Sfx.Play2D( "boss_spawn", 0.8f, 0.8f );
				break;
			case Act.Mirror:
				Say( "MIRROR COURT" );
				Courts++;
				courtAngle = Nearest is { } p ? MathF.Atan2( GlobalPosition.Z - p.RealPosition.Z, GlobalPosition.X - p.RealPosition.X ) : 0f;
				realSlot = Puppet ? 0 : Rng.Int( 0, MirrorCopies );
				sinceCourtThrow = 0f;
				MakeCourt();
				Sfx.Play( "glass_hit", GlobalPosition, 1.4f, 0.6f );
				Sfx.Play( "queen_song", GlobalPosition, 1.2f, 1.3f );
				break;
			case Act.Cage:
				Say( "CORAL CAGE" );
				cageTarget = Nearest;
				Sfx.Play( "queen_charge", GlobalPosition, 1.2f, 0.8f );
				break;
			case Act.Eclipse:
				Say( "ECLIPSE GAZE" );
				Eclipses++;
				eclipseHit.Clear();
				var aim = Nearest is { } q ? (q.RealPosition - GlobalPosition).Flat() : Forward;
				// The cross starts with the player between two beams, and turns either way.
				eclipseAngle = MathF.Atan2( aim.Z, aim.X ) + MathF.PI * 0.25f;
				eclipseSign = Puppet ? 1f : Rng.Float() < 0.5f ? -1f : 1f;
				Sfx.Play( "beam_charge", GlobalPosition, 1.5f, 0.55f );
				break;
			case Act.SwanSong:
				Say( "SWAN SONG. SHOOT HER THROAT" );
				SwanSongs++;
				swanTaken = 0f;
				swanBitten.Clear();
				Sfx.Play( "queen_charge", GlobalPosition, 1.6f, 0.7f );
				break;
			case Act.Stunned:
				Say( "HER SONG IS BROKEN. HIT HER" );
				SwanChokes++;
				swanReady = SwanAgain;
				Sfx.Play( "queen_scream", GlobalPosition, 1.6f, 1.5f );
				break;
		}
	}

	/// <summary> Leaving one of her third phase's acts: the court and the beams go. </summary>
	void EndEmpressAct( Act was, Act next )
	{
		if ( was == Act.Mirror && next != Act.Mirror ) EndCourt( false );
		if ( was == Act.Eclipse && next != Act.Eclipse ) StopEclipse();
	}

	void EmpressCleanup()
	{
		EndCourt( false );
		StopEclipse();
		foreach ( var c in CoralCage.All.ToList() ) if ( c.Queen == this ) c.QueueFree();
	}

	// ---- Coronation ----

	void Coronation( float a )
	{
		if ( a < 0.05f ) ClearHeld();
		var lift = MathF.Sin( MathX.Clamp( a / CoronationTime, 0f, 1f ) * MathF.PI ) * 3.5f;
		GlobalPosition = GlobalPosition with { Y = MathX.Lerp( GlobalPosition.Y, floorY + HoverHeight + lift, 0.08f ) };
		if ( !struck && a >= CrownAt )
		{
			struck = true;
			Crowned();
		}
		if ( a >= CoronationTime ) Done( -1f );
	}

	/// <summary> The moment she is crowned (every copy): the ring of water, the blast; the host's ring hurts. </summary>
	void Crowned()
	{
		Empress = true;
		Ascended = true;
		SwimSpeed = 6.6f;
		KeepAway = 12f;
		var at = GlobalPosition with { Y = floorY };
		QueenWave.Send( GetTree().CurrentScene, at, 0f, MathF.PI, WaveSpeed * 1.2f, WaveReach, Puppet ? 0f : WaveDamage * 0.8f, this, 0f );
		QueenWave.Send( GetTree().CurrentScene, at, 0f, MathF.PI, WaveSpeed * 0.8f, WaveReach * 0.7f, Puppet ? 0f : WaveDamage * 0.6f, this, 0.35f );
		AlienBlast.Spawn( GetTree().CurrentScene, HeadAt, 2.4f );
		foreach ( var p in PlayerSurvivor.All ) if ( p.Controller is { } c && c.GlobalPosition.DistanceTo( at ) < 50f ) p.Juice?.Shake( 1.2f );
		Sfx.Play( "glass_break", HeadAt, 1.6f, 0.7f );
	}

	// ---- Mirror Court ----

	/// <summary> A copy of her: its own body (copied from hers), the pairs of nodes whose pose it follows, where it swims. </summary>
	sealed class MirrorCopy
	{
		public Node3D Root, Body, Orb;
		public readonly List<(Node3D From, Node3D To)> Pairs = new();
		public readonly List<(Skeleton3D From, Skeleton3D To)> Bones = new();
		public Vector3 At;
		public bool Up;
	}

	readonly MirrorCopy[] mirrors = new MirrorCopy[MirrorCopies];
	float courtAngle;
	int realSlot;
	TimeSince sinceCourtThrow;
	/// <summary> Tests: the copies standing now, and where. </summary>
	public int MirrorsUp => mirrors.Count( m => m is { Up: true } );
	public Vector3? MirrorAt( int i ) => mirrors[i] is { Up: true } m ? m.Root.GlobalPosition : null;

	void MakeCourt()
	{
		EndCourt( false );
		for ( var i = 0; i < MirrorCopies; i++ )
		{
			var m = new MirrorCopy { Root = new Node3D { Name = $"Queen Mirror {i}" }, At = GlobalPosition, Up = true };
			GetTree().CurrentScene.AddChild( m.Root );
			m.Root.GlobalTransform = GlobalTransform;
			m.Body = (Node3D)body.Duplicate();
			var drop = new List<Node>();
			Pair( body, m.Body, m, drop );
			foreach ( var n in drop ) n.Free();
			m.Root.AddChild( m.Body );
			// No heart glows in a copy: the tell.
			if ( m.Body.FindChild( "Heart Pearl", true, false ) is Node3D heart ) heart.Visible = false;
			foreach ( var (from, to) in m.Pairs )
			{
				if ( from == orb ) m.Orb = to;
				if ( from == chest ) to.AddChild( MirrorPart( i, new Vector3( 0f, 0.7f, 0f ), 0.62f ) );
				if ( from == head ) to.AddChild( MirrorPart( i, new Vector3( 0f, 0.3f, 0f ), 0.38f ) );
			}
			mirrors[i] = m;
			for ( var k = 0; k < 18; k++ ) WaterBubble.Create( GlobalPosition + Rng.InSphere( 2.5f ), Rng.Float( 0.3f, 0.8f ), 0f, Rng.Float( 0.5f, 1.1f ) );
		}
		AlienBlast.Spawn( GetTree().CurrentScene, chest?.GlobalPosition ?? GlobalPosition, 1.4f );
	}

	CreaturePart MirrorPart( int i, Vector3 at, float radius )
	{
		var part = CreaturePart.Create( this, MirrorIndex + i, $"Queen Mirror {i}", radius );
		part.Position = at;
		return part;
	}

	/// <summary> Walks her body and its copy side by side: every node to follow, every skeleton, the hit spheres to drop from the copy. </summary>
	static void Pair( Node from, Node to, MirrorCopy m, List<Node> drop )
	{
		if ( to is CollisionObject3D ) { drop.Add( to ); return; }
		if ( from is Node3D f && to is Node3D t ) m.Pairs.Add( (f, t) );
		if ( from is Skeleton3D fs && to is Skeleton3D ts ) m.Bones.Add( (fs, ts) );
		var n = Math.Min( from.GetChildCount(), to.GetChildCount() );
		for ( var i = 0; i < n; i++ ) Pair( from.GetChild( i ), to.GetChild( i ), m, drop );
	}

	/// <summary> Each copy takes her pose this frame (every copy of the game, each frame). </summary>
	void PoseMirrors( float dt )
	{
		var prey = Nearest;
		for ( var i = 0; i < MirrorCopies; i++ )
		{
			var m = mirrors[i];
			if ( m is null || !m.Up || !IsInstanceValid( m.Root ) ) continue;
			foreach ( var (from, to) in m.Pairs ) if ( IsInstanceValid( from ) && IsInstanceValid( to ) ) to.Transform = from.Transform;
			foreach ( var (from, to) in m.Bones )
			{
				if ( !IsInstanceValid( from ) || !IsInstanceValid( to ) ) continue;
				var count = Math.Min( from.GetBoneCount(), to.GetBoneCount() );
				for ( var b = 0; b < count; b++ )
				{
					to.SetBonePosePosition( b, from.GetBonePosePosition( b ) );
					to.SetBonePoseRotation( b, from.GetBonePoseRotation( b ) );
					to.SetBonePoseScale( b, from.GetBonePoseScale( b ) );
				}
			}
			var root = m.Root;
			var next = root.GlobalPosition.Lerp( m.At, 1f - MathF.Exp( -3f * dt ) );
			root.GlobalPosition = next;
			var look = (prey?.RealPosition ?? GlobalPosition) - next;
			if ( look.Flat().LengthSquared() > 0.01f )
			{
				var want = Shapes.LookAt( look.Flat().Normalized() );
				root.GlobalBasis = new Basis( root.GlobalBasis.GetRotationQuaternion().Slerp( want.GetRotationQuaternion(), 1f - MathF.Exp( -4f * dt ) ) );
			}
			// A shimmer about a copy: glints and a bubble now and then.
			if ( Rng.Float() < 0.25f ) GpuFx.SandPuff( next + Rng.InSphere( 2.2f ) + Vector3.Down * Rng.Float( 0f, 4f ), Vector3.Up * 0.6f, new Color( 0.75f, 0.85f, 1f, 0.7f ), Rng.Float( 3f, 6f ), 0.5f );
		}
	}

	/// <summary> The court (host): all three circle the player, a third of the way round from each other, and fling pearls in turn. </summary>
	void Court( PlayerSurvivor prey, float a, float dt )
	{
		if ( prey is null ) { if ( a >= MirrorTime ) Done(); return; }
		courtAngle += dt * 0.28f;
		Vector3 Slot( int k )
		{
			var ang = courtAngle + k * MathF.Tau / (MirrorCopies + 1);
			var spot = Sculpt.InBounds( prey.RealPosition + new Vector3( MathF.Cos( ang ), 0f, MathF.Sin( ang ) ) * KeepAway );
			var floor = Sculpt.FloorBelow( this, spot + Vector3.Up * 30f, 80f );
			return spot with { Y = floor + HoverHeight };
		}
		// She swims to her own slot.
		var to = (Slot( realSlot ) - GlobalPosition).Flat();
		var wish = to.Length() > 0.6f ? to.Normalized() * MathF.Min( SwimSpeed * 1.4f, to.Length() * 1.4f ) : Vector3.Zero;
		velocity = velocity.Lerp( wish, 1f - MathF.Exp( -2f * dt ) );
		Move( dt );
		Face( prey.RealPosition - GlobalPosition, 3f, dt );
		// The copies glide to theirs (straight, stopped by a wall rather than through it).
		var slot = 0;
		for ( var i = 0; i < MirrorCopies; i++ )
		{
			if ( slot == realSlot ) slot++;
			var m = mirrors[i];
			var want = Slot( slot++ );
			if ( m is null || !m.Up ) continue;
			var from = m.Root.GlobalPosition;
			m.At = Trace.Ray( this, from, want, Layers.World ).Hit ? m.At with { Y = want.Y } : want;
		}
		// One of the three flings a pearl, the real one no more often than a copy.
		if ( a > 1f && sinceCourtThrow >= MirrorThrowEvery )
		{
			sinceCourtThrow = 0f;
			var up = new List<int> { -1 };
			for ( var i = 0; i < MirrorCopies; i++ ) if ( mirrors[i] is { Up: true } ) up.Add( i );
			var who = up[Rng.Int( 0, up.Count - 1 )];
			var orbAt = who < 0 ? OrbAt : mirrors[who].Orb is { } o && IsInstanceValid( o ) ? o.GlobalPosition : mirrors[who].Root.GlobalPosition;
			var aim = prey.RealPosition + Vector3.Up * 1.1f;
			var dir = (aim - orbAt).SafeNormal();
			var side = Vector3.Up.Cross( dir ).SafeNormal();
			var v = (dir + side * Rng.Float( -0.5f, 0.5f ) + Vector3.Up * 0.2f).SafeNormal() * PearlSpeed * 1.1f;
			var pearl = QueenPearl.Grow( this, orbAt, 0, 1 );
			if ( pearl is not null )
			{
				pearl.Launch( v, PearlDamage, PearlRadius );
				PearlsThrown++;
				if ( who >= 0 ) MirrorPearls++;
				pearls++; pearlFrom = orbAt; pearlVelocity = v;
				Sfx.Play( "queen_pearl", orbAt, 0.9f, Rng.Float( 0.9f, 1.2f ) );
			}
		}
		if ( a >= MirrorTime || (a > 1f && MirrorsUp == 0) ) Done();
	}

	/// <summary> A copy shot (host): it shatters. </summary>
	void ShootMirror( int i )
	{
		if ( i < 0 || i >= MirrorCopies || mirrors[i] is not { Up: true } ) return;
		MirrorsBroken++;
		Shatter( i, true );
	}

	/// <summary> A copy breaks into glass (or, the court over, melts into bubbles), every copy of the game. </summary>
	void Shatter( int i, bool shot )
	{
		var m = mirrors[i];
		if ( m is null || !m.Up ) return;
		m.Up = false;
		if ( !IsInstanceValid( m.Root ) ) return;
		var centre = m.Root.GlobalPosition;
		if ( shot )
		{
			var glass = new StandardMaterial3D
			{
				AlbedoColor = new Color( 0.8f, 0.85f, 1f, 0.55f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f,
				EmissionEnabled = true, Emission = new Color( 0.7f, 0.6f, 1f ), EmissionEnergyMultiplier = 0.8f,
			};
			for ( var k = 0; k < 14; k++ )
			{
				var shard = new MeshInstance3D { Name = "Mirror Shard", Mesh = new PrismMesh { Size = new Vector3( Rng.Float( 0.25f, 0.6f ), Rng.Float( 0.4f, 0.9f ), 0.04f ) }, MaterialOverride = glass };
				var holder = new Node3D { Name = "Mirror Shard" };
				GetTree().CurrentScene.AddChild( holder );
				holder.AddChild( shard );
				holder.GlobalPosition = centre + Rng.InSphere( 2f ) + Vector3.Down * Rng.Float( 0f, 4f );
				var gib = Gib.Attach( holder, gore, 0.2f / U.In, 20f, 0.3f, (Rng.OnSphere() + Vector3.Up * 0.4f).SafeNormal() * Rng.Float( 5f, 11f ), GooColor );
				gib.AngularVelocity = Rng.InSphere( 8f );
			}
			AlienBlast.Spawn( GetTree().CurrentScene, centre, 1.3f );
			Sfx.Play( "glass_break", centre, 1.5f, Rng.Float( 0.8f, 1f ) );
		}
		for ( var k = 0; k < (shot ? 30 : 20); k++ ) WaterBubble.Create( centre + Rng.InSphere( 2.4f ) + Vector3.Down * Rng.Float( 0f, 5f ), Rng.Float( 0.3f, 0.9f ), 0f, Rng.Float( 0.5f, 1.2f ) );
		m.Root.QueueFree();
	}

	void EndCourt( bool shot )
	{
		for ( var i = 0; i < MirrorCopies; i++ ) { Shatter( i, shot ); mirrors[i] = null; }
	}

	// ---- Coral Cage ----

	PlayerSurvivor cageTarget;
	int cages;
	Vector3 cageCentre;
	CoralCage cage;
	/// <summary> Tests: the cage now standing. </summary>
	public CoralCage Cage => cage is not null && IsInstanceValid( cage ) ? cage : null;

	/// <summary> The spires burst up round where the player stands (every copy; the host's crush). </summary>
	void CastCage( Vector3 at )
	{
		cages++;
		cageCentre = at;
		Cages++;
		if ( cage is not null && IsInstanceValid( cage ) ) cage.QueueFree();
		cage = CoralCage.Make( this, at, !Puppet );
	}

	// ---- Eclipse Gaze ----

	float eclipseAngle, eclipseSign = 1f;
	readonly Dictionary<PlayerSurvivor, double> eclipseHit = new();
	Node3D eclipseBeams;
	readonly List<(MeshInstance3D Core, MeshInstance3D Glow, MeshInstance3D Line)> eclipseParts = new();
	ShaderMaterial eclipsePaint;
	OmniLight3D eclipseLight;
	public bool EclipseBurning => act == Act.Eclipse && (float)sinceAct >= EclipseCharge;

	/// <summary> The four beams now: each from her eyes down to the floor beside her, and out along it to a wall or its reach. </summary>
	(Vector3 Eye, Vector3 Down, Vector3 End) EclipseBeam( int i )
	{
		var ang = eclipseAngle + i * MathF.PI * 0.5f;
		var dir = new Vector3( MathF.Cos( ang ), 0f, MathF.Sin( ang ) );
		var y = floorY + EclipseHeight;
		var down = (GlobalPosition + dir * 3f) with { Y = y };
		var far = down + dir * EclipseReach;
		var hit = Trace.Ray( this, down, far, Layers.World );
		return (EyesAt, down, hit.Hit ? hit.HitPosition : far);
	}

	void EclipseMove( float a, float dt )
	{
		// The cross turns, faster as it goes, and she turns with it.
		if ( a >= EclipseCharge )
		{
			var k = (a - EclipseCharge) / EclipseTime;
			eclipseAngle += eclipseSign * EclipseSpin * (0.8f + 0.7f * k) * dt;
		}
		Face( new Vector3( MathF.Cos( eclipseAngle ), 0f, MathF.Sin( eclipseAngle ) ), 6f, dt );
		if ( a >= EclipseCharge && !struck ) { struck = true; Sfx.Play( "beam_fire", EyesAt, 1.6f, 0.5f ); }
		if ( a >= EclipseCharge )
			for ( var i = 0; i < 4; i++ )
			{
				var (_, down, end) = EclipseBeam( i );
				foreach ( var p in PlayerSurvivor.All )
				{
					if ( !p.IsAlive || p.Controller is not { } c ) continue;
					if ( eclipseHit.TryGetValue( p, out var last ) && Clock.Now - last < 0.6 ) continue;
					var feet = p.RealPosition;
					var flat = Geometry3D.GetClosestPointToSegment( feet with { Y = down.Y }, down, end );
					if ( flat.Flat().DistanceTo( feet.Flat() ) > 0.35f + c.BodyRadius ) continue;
					if ( feet.Y > floorY + EclipseClear || feet.Y < floorY - 1.5f ) continue;   // jumped it (or on another floor)
					eclipseHit[p] = Clock.Now;
					EclipseHits++;
					p.Health?.OnDamage( new DamageInfo { Damage = EclipseHit, Attacker = this, Position = feet + Vector3.Up * 0.4f, Origin = EyesAt } );
					p.Juice?.Shake( 0.5f );
					if ( !c.Scripted ) c.Velocity += Vector3.Up * 4f;
				}
			}
		if ( a >= EclipseCharge + EclipseTime ) Done();
	}

	/// <summary> The beams drawn (every copy): thin aiming lines while her eyes charge, then four burning beams. </summary>
	void DrawEclipse( float dt )
	{
		if ( act != Act.Eclipse ) { StopEclipse(); return; }
		if ( eclipseBeams is null )
		{
			eclipseBeams = new Node3D { Name = "Queen Eclipse", TopLevel = true };
			AddChild( eclipseBeams );
			eclipsePaint = new ShaderMaterial { Shader = BeamShader };
			eclipsePaint.SetMeta( "no_caustics", true );
			eclipsePaint.SetShaderParameter( "colour", new Color( 0.45f, 1f, 0.55f ) );
			var mesh = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 1, CapTop = false, CapBottom = false };
			var lineMaterial = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color( 0.45f, 1f, 0.5f, 0.55f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
			lineMaterial.SetMeta( "no_caustics", true );
			for ( var i = 0; i < 4; i++ )
			{
				MeshInstance3D Make( string name, Material m ) { var mi = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; eclipseBeams.AddChild( mi ); return mi; }
				eclipseParts.Add( (Make( "Core", eclipsePaint ), Make( "Glow", eclipsePaint ), Make( "Line", lineMaterial )) );
				// The leg down from her eyes: the same three over again, after the four along the floor.
			}
			for ( var i = 0; i < 4; i++ )
			{
				MeshInstance3D Make( string name, Material m ) { var mi = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; eclipseBeams.AddChild( mi ); return mi; }
				eclipseParts.Add( (Make( "Drop Core", eclipsePaint ), Make( "Drop Glow", eclipsePaint ), Make( "Drop Line", lineMaterial )) );
			}
			eclipseLight = new OmniLight3D { LightColor = new Color( 0.45f, 1f, 0.5f ), LightEnergy = 0f, OmniRange = 12f, ShadowEnabled = false };
			eclipseBeams.AddChild( eclipseLight );
		}
		eclipseBeams.Visible = true;
		var a = (float)sinceAct;
		var burning = a >= EclipseCharge;
		var pulse = 1f + MathF.Sin( (float)Clock.Now * 35f ) * 0.12f;
		for ( var i = 0; i < 4; i++ )
		{
			var (eye, down, end) = EclipseBeam( i );
			var floorPart = eclipseParts[i];
			var drop = eclipseParts[4 + i];
			// Charging: each eye's line lights in turn.
			var lit = MathX.Clamp( (a - i * EclipseCharge * 0.2f) / (EclipseCharge * 0.3f), 0f, 1f );
			floorPart.Line.Visible = drop.Line.Visible = !burning && lit > 0f;
			floorPart.Core.Visible = floorPart.Glow.Visible = drop.Core.Visible = drop.Glow.Visible = burning;
			if ( !burning )
			{
				var thin = 0.02f + 0.03f * lit + 0.01f * MathF.Sin( (float)Clock.Now * 50f + i );
				if ( lit > 0f ) { Span( drop.Line, eye, down, thin ); Span( floorPart.Line, down, end, thin ); }
				continue;
			}
			Span( drop.Core, eye, down, 0.13f * pulse );
			Span( drop.Glow, eye, down, 0.4f * pulse );
			Span( floorPart.Core, down, end, 0.16f * pulse );
			Span( floorPart.Glow, down, end, 0.48f * pulse );
			// Where each burns along the floor: sparks, bubbles, a scorch now and then.
			var along = down.Lerp( end, Rng.Float( 0.1f, 1f ) );
			if ( Rng.Float() < 0.5f ) GpuFx.SandPuff( along, (Rng.OnSphere().Flat() + Vector3.Up).SafeNormal() * Rng.Float( 1.5f, 3.5f ), new Color( 0.5f, 1f, 0.55f, 0.8f ), Rng.Float( 4f, 8f ), Rng.Float( 0.3f, 0.6f ) );
			if ( Rng.Float() < 0.06f ) ScorchMark.Leave( GetTree().CurrentScene, along with { Y = floorY } );
			if ( Rng.Float() < 0.3f ) WaterBubble.Create( end + Rng.InSphere( 0.4f ), Rng.Float( 0.2f, 0.5f ), 0f, Rng.Float( 0.4f, 0.8f ) );
		}
		eclipsePaint.SetShaderParameter( "power", burning ? 1f : 0.6f );
		eclipseLight.GlobalPosition = (GlobalPosition with { Y = floorY + 1f });
		eclipseLight.LightEnergy = burning ? 5f * pulse : 2f * SmoothKit.Ease( a / EclipseCharge );
	}

	void StopEclipse()
	{
		if ( eclipseBeams is not null && IsInstanceValid( eclipseBeams ) ) eclipseBeams.Visible = false;
	}

	// ---- Swan Song ----

	void SwanSong( float a, float dt )
	{
		var lift = MathX.Clamp( a / 1f, 0f, 1f ) * 2f;
		GlobalPosition = GlobalPosition with { Y = MathX.Lerp( GlobalPosition.Y, floorY + HoverHeight + lift, 0.06f ) };
		if ( a < SwanWindUp ) return;
		if ( !struck ) { struck = true; Sfx.Play( "queen_song", HeadAt, 2f, 0.8f ); }
		var lap = Lap;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted || !Sees( p ) ) continue;
			var to = (lap - p.RealPosition).Flat();
			var d = to.Length();
			if ( d < BiteRange + 0.5f )
			{
				if ( swanBitten.TryGetValue( p, out var last ) && Clock.Now - last < 1.6 ) continue;
				swanBitten[p] = Clock.Now;
				SwanBites++;
				p.Health?.OnDamage( new DamageInfo { Damage = SwanBiteDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = HeadAt } );
				c.Velocity = (p.RealPosition - GlobalPosition).Flat().SafeNormal() * 14f + Vector3.Up * 6f;
				p.Juice?.Shake( 1.2f );
				Sfx.Play( "creature_attack", p.RealPosition, 1.4f, 0.5f );
				gore?.GooBurst( p.RealPosition + Vector3.Up, Vector3.Up, new Color( 0.08f, 0.08f, 0.1f ), 14, 240f, 0.9f );
				continue;
			}
			NetPlayer.Push( c, to / MathF.Max( d, 0.01f ) * SwanPull * (0.8f + 0.5f * (1f - d / SongRange)) * dt * 6f );
		}
		if ( a >= SwanWindUp + SwanTime ) Shriek();
	}

	/// <summary> The song ran out unbroken: she shrieks, hurting and throwing back every player who can see her. </summary>
	void Shriek()
	{
		SwanShrieks++;
		Sfx.Play( "queen_scream", HeadAt, 2f, 1.1f );
		AlienBlast.Spawn( GetTree().CurrentScene, HeadAt, 2f );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || !Sees( p ) ) continue;
			p.Health?.OnDamage( new DamageInfo { Damage = SwanShriekDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = HeadAt } );
			if ( !c.Scripted ) c.Velocity = (p.RealPosition - GlobalPosition).Flat().SafeNormal() * 16f + Vector3.Up * 6f;
			p.Juice?.Shake( 1.3f );
		}
		swanReady = SwanAgain;
		Done( 1f );
	}

	/// <summary> A hit in her third phase's acts (host): a copy or a spire, or what the song takes. True when it was a copy or spire. </summary>
	bool EmpressShot( int index, float damage, Vector3 position )
	{
		if ( index >= MirrorIndex && index < MirrorIndex + MirrorCopies ) { ShootMirror( index - MirrorIndex ); return true; }
		if ( index >= SpireIndex && index < SpireIndex + CageSpires ) { Cage?.Hit( index - SpireIndex, damage, position ); return true; }
		return false;
	}

	float EmpressScale( int index ) => act switch
	{
		Act.SwanSong => index is 1 or ThroatIndex ? 1f : SwanBodyMultiplier,
		Act.Stunned => ChokeMultiplier,
		_ => 1f,
	};

	/// <summary> Shot into the throat or heart while she sings her Swan Song: enough and it breaks. </summary>
	void SwanChoke( int index, float dealt )
	{
		if ( Puppet || act != Act.SwanSong || (float)sinceAct < SwanWindUp * 0.5f || index is not (1 or ThroatIndex) ) return;
		swanTaken += dealt;
		if ( swanTaken >= SwanChokeShare * health.MaxHealth && !IsDead ) Begin( Act.Stunned );
	}

	// ---- Online ----

	void EmpressWrite( List<float> s )
	{
		s.Add( Empress ? 1f : 0f );
		for ( var i = 0; i < MirrorCopies; i++ )
		{
			var m = mirrors[i];
			s.Add( m is { Up: true } ? 1f : 0f );
			var at = m?.At ?? Vector3.Zero;
			s.Add( at.X ); s.Add( at.Y ); s.Add( at.Z );
		}
		s.Add( cages ); s.Add( cageCentre.X ); s.Add( cageCentre.Y ); s.Add( cageCentre.Z );
		s.Add( Cage?.Broken ?? 0 );
		s.Add( eclipseAngle );
	}

	int seenCages = -1;

	void EmpressRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 15 ) return;
		if ( s[0] > 0.5f && !Empress ) { Empress = true; Ascended = true; }
		for ( var i = 0; i < MirrorCopies; i++ )
		{
			var up = s[1 + i * 4] > 0.5f;
			var m = mirrors[i];
			if ( m is null ) continue;
			m.At = new Vector3( s[2 + i * 4], s[3 + i * 4], s[4 + i * 4] );
			if ( m.Up && !up && act == Act.Mirror ) Shatter( i, true );
		}
		var c = (int)s[9];
		if ( seenCages >= 0 && c > seenCages ) CastCage( new Vector3( s[10], s[11], s[12] ) );
		seenCages = c;
		Cage?.Show( (int)s[13] );
		eclipseAngle = s[14];
	}
}

/// <summary>
/// The Mermaid Queen's Coral Cage: a ring of coral spires burst up round a player, solid (the plant layer: it stops
/// players, not shots), each one shootable (a part of hers, so joiners' shots reach the host). Only on open floor: a spire
/// goes where the floor is there, nothing hangs low over it and no wall stands between it and the middle (the wall closes
/// the ring there itself); under a roof it grows only to the roof. After <see cref="MermaidQueen.CageTime"/> the spires
/// snap shut, crushing whoever is still inside.
/// </summary>
public partial class CoralCage : Node3D
{
	public static readonly List<CoralCage> All = new();
	public MermaidQueen Queen;
	public Vector3 Centre;
	bool harm;
	float age, radius, time, damage, spireHealth;
	public int Broken { get; private set; }
	public bool Crushed { get; private set; }
	readonly List<(int Index, Node3D Spire, StaticBody3D Solid, CreaturePart Part, float Height)> spires = new();
	readonly Dictionary<int, float> health = new();
	StandardMaterial3D coral, tips;
	/// <summary> Tests: the spires standing and the spots they went (base, height). </summary>
	public int Standing => spires.Count( s => (Broken & (1 << s.Index)) == 0 );
	public IEnumerable<(Vector3 Base, float Height)> Spots => spires.Select( s => (s.Spire.GlobalPosition, s.Height) );
	public float Radius => radius;
	public IEnumerable<int> Indices => spires.Select( s => s.Index );

	public static CoralCage Make( MermaidQueen owner, Vector3 centre, bool harm )
	{
		var c = new CoralCage { Name = "Coral Cage", Queen = owner, Centre = centre, harm = harm, radius = owner.CageRadius, time = owner.CageTime, damage = owner.CageDamage, spireHealth = owner.SpireHealth };
		c.Position = centre; // before AddChild: _Ready places the spires in the world
		owner.GetTree().CurrentScene.AddChild( c );
		return c;
	}

	public override void _EnterTree() => All.Add( this );
	public override void _ExitTree() => All.Remove( this );

	public override void _Ready()
	{
		coral = new StandardMaterial3D { AlbedoColor = new Color( 0.62f, 0.28f, 0.72f ), Roughness = 0.6f, EmissionEnabled = true, Emission = new Color( 0.9f, 0.3f, 0.8f ), EmissionEnergyMultiplier = 0.15f };
		tips = Sculpt.Glow( new Color( 0.4f, 1f, 0.45f ), 1.5f );
		var middle = Centre + Vector3.Up * 1f;
		for ( var k = 0; k < MermaidQueen.CageSpires; k++ )
		{
			var ang = k / (float)MermaidQueen.CageSpires * MathF.Tau;
			var dir = new Vector3( MathF.Cos( ang ), 0f, MathF.Sin( ang ) );
			var spot = Centre + dir * radius;
			// A wall between the middle and the spot closes the ring there.
			if ( Trace.Ray( Queen, middle, spot + Vector3.Up * 1f, Layers.World ).Hit ) continue;
			// Floor under it (not a canal or a drop).
			var down = Trace.Ray( Queen, spot + Vector3.Up * 1f, spot + Vector3.Down * 2f, Layers.World );
			if ( !down.Hit ) continue;
			var foot = down.HitPosition;
			// Nothing low over it: under a roof it grows only to the roof.
			var tall = Queen.SpireHeight;
			var over = Trace.Ray( Queen, foot + Vector3.Up * 0.2f, foot + Vector3.Up * (tall + 0.3f), Layers.World );
			if ( over.Hit ) tall = over.HitPosition.Y - foot.Y - 0.25f;
			if ( tall < 1.6f ) continue;
			Spire( k, foot, dir, tall );
		}
		Sfx.Play( "coral_grow", Centre, 1.6f, 0.8f );
		for ( var i = 0; i < 24; i++ )
		{
			var d = (Rng.OnSphere().Flat() + Vector3.Up * 0.4f).SafeNormal();
			GpuFx.SandPuff( Centre + d.Flat() * radius + Vector3.Up * 0.2f, d * Rng.Float( 2f, 4f ), new Color( 0.75f, 0.45f, 0.85f, 0.8f ), Rng.Float( 8f, 14f ), Rng.Float( 0.6f, 1.1f ) );
		}
	}

	void Spire( int k, Vector3 foot, Vector3 dir, float tall )
	{
		var spire = new Node3D { Name = $"Spire {k}" };
		AddChild( spire );
		spire.GlobalPosition = foot;
		// Leaning in a little, a tall middle spike and two shorter ones off it, glowing tips.
		spire.GlobalBasis = new Basis( Vector3.Up.Cross( dir ).SafeNormal(), -0.12f );
		var lean = spire;
		var w = Rng.Float( 0.9f, 1.1f );
		Sculpt.Cone( lean, Vector3.Zero, Vector3.Up * tall, 0.42f * w, coral, 7, "Coral" );
		Sculpt.Cone( lean, Vector3.Up * (tall - 0.5f), Vector3.Up * tall, 0.12f, tips, 6, "Tip" );
		foreach ( var s in new[] { -1f, 1f } )
		{
			var at = new Vector3( s * 0.18f, tall * Rng.Float( 0.3f, 0.5f ), 0f );
			var to = at + new Vector3( s * 0.45f, tall * 0.3f, Rng.Float( -0.15f, 0.15f ) );
			Sculpt.Cone( lean, at, to, 0.15f, coral, 6, "Branch" );
			Sculpt.Cone( lean, to - (to - at).Normalized() * 0.2f, to, 0.06f, tips, 5, "Branch Tip" );
		}
		spire.Scale = new Vector3( 1f, 0.02f, 1f );
		var solid = new StaticBody3D { Name = "Coral Solid", CollisionLayer = Layers.Plant, CollisionMask = 0 };
		solid.AddChild( new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.5f, Height = tall }, Position = Vector3.Up * tall * 0.5f } );
		AddChild( solid );
		solid.GlobalPosition = foot;
		var part = CreaturePart.Create( Queen, MermaidQueen.SpireIndex + k, $"Coral Spire {k}", 0.75f );
		AddChild( part );
		part.GlobalPosition = foot + Vector3.Up * MathF.Min( 1.3f, tall * 0.5f );
		spires.Add( (k, spire, solid, part, tall) );
		health[k] = spireHealth;
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		var warn = MathX.Clamp( age / time, 0f, 1f );
		coral.EmissionEnergyMultiplier = 0.15f + warn * warn * 1.6f + (warn > 0.75f ? MathF.Sin( age * 30f ) * 0.4f : 0f);
		tips.EmissionEnergyMultiplier = 1.5f + warn * 3f;
		for ( var i = 0; i < spires.Count; i++ )
		{
			var s = spires[i];
			if ( (Broken & (1 << s.Index)) != 0 || !IsInstanceValid( s.Spire ) ) continue;
			// Bursting up, each a moment after the last, overshooting a little; trembling before the snap.
			var grow = MathX.Clamp( (age - i * 0.03f) / 0.3f, 0f, 1f );
			var y = grow < 1f ? SmoothKit.Ease( grow ) * 1.12f : 1f + MathF.Exp( -(age - 0.3f) * 8f ) * 0.12f;
			var shake = warn > 0.7f ? (Rng.Float() - 0.5f) * 0.06f * warn : 0f;
			s.Spire.Scale = new Vector3( 1f + shake, MathF.Max( 0.02f, y ), 1f + shake );
			if ( grow > 0f && grow < 0.4f && Rng.Float() < 0.5f ) WaterBubble.Create( s.Spire.GlobalPosition + Rng.InSphere( 0.5f ), Rng.Float( 0.2f, 0.5f ), 0f, Rng.Float( 0.4f, 0.8f ) );
		}
		if ( !Crushed && age >= time ) Crush();
		if ( Crushed && age >= time + 0.7f ) QueueFree();
	}

	/// <summary> A spire shot (host): it cracks, and enough breaks it, opening the ring. </summary>
	public void Hit( int index, float damage, Vector3 at )
	{
		if ( Crushed || !health.ContainsKey( index ) || (Broken & (1 << index)) != 0 ) return;
		health[index] -= damage;
		GpuFx.SandPuff( at, Rng.OnSphere() * 2f, new Color( 0.8f, 0.5f, 0.9f, 0.9f ), 6f, 0.4f );
		if ( health[index] <= 0f ) { MermaidQueen.SpiresBroken++; Break( index ); }
	}

	/// <summary> The host's broken spires (a joiner's copy). </summary>
	public void Show( int broken )
	{
		for ( var k = 0; k < MermaidQueen.CageSpires; k++ ) if ( (broken & (1 << k)) != 0 && (Broken & (1 << k)) == 0 ) Break( k );
	}

	void Break( int index )
	{
		Broken |= 1 << index;
		foreach ( var s in spires )
		{
			if ( s.Index != index ) continue;
			var at = s.Spire.GlobalPosition + Vector3.Up * s.Height * 0.5f;
			Bits( s.Spire.GlobalPosition, s.Height, 6 );
			if ( IsInstanceValid( s.Solid ) ) s.Solid.QueueFree();
			if ( IsInstanceValid( s.Part ) ) s.Part.QueueFree();
			s.Spire.Visible = false;
			Sfx.Play( "coral_shatter", at, 1.3f, Rng.Float( 0.9f, 1.1f ) );
		}
	}

	/// <summary> Coral chunks flying off a spire. </summary>
	void Bits( Vector3 foot, float height, int count )
	{
		for ( var i = 0; i < count; i++ )
		{
			var holder = new Node3D { Name = "Coral Chunk" };
			GetTree().CurrentScene.AddChild( holder );
			holder.GlobalPosition = foot + Vector3.Up * Rng.Float( 0.2f, height ) + Rng.InSphere( 0.3f );
			holder.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.14f, Height = 0.24f, RadialSegments = 6, Rings = 3 }, MaterialOverride = i % 3 == 0 ? tips : coral } );
			var gib = Gib.Attach( holder, null, 0.12f / U.In, 20f, 0.4f, (Rng.OnSphere() + Vector3.Up * 0.5f).SafeNormal() * Rng.Float( 3f, 8f ), new Color( 0.6f, 0.3f, 0.7f ) );
			gib.AngularVelocity = Rng.InSphere( 6f );
		}
		for ( var i = 0; i < 6; i++ ) WaterBubble.Create( foot + Vector3.Up * Rng.Float( 0.2f, height ), Rng.Float( 0.2f, 0.5f ), 0f, Rng.Float( 0.4f, 0.8f ) );
	}

	/// <summary> The spires snap shut: whoever is still inside the ring is crushed (the host's), and the cage shatters. </summary>
	void Crush()
	{
		Crushed = true;
		if ( harm )
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( !p.IsAlive || p.Controller is not { } c ) continue;
				var off = p.RealPosition - Centre;
				if ( off.Flat().Length() > radius - 0.3f || MathF.Abs( off.Y ) > 2.5f ) continue;
				MermaidQueen.CageCrushes++;
				p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = IsInstanceValid( Queen ) ? Owner : null, Position = p.RealPosition + Vector3.Up, Origin = Centre } );
				p.Juice?.Shake( 1.1f );
				if ( !c.Scripted ) c.Velocity += Vector3.Up * 7f;
			}
		foreach ( var s in spires )
		{
			if ( (Broken & (1 << s.Index)) != 0 ) continue;
			if ( IsInstanceValid( s.Solid ) ) s.Solid.QueueFree();
			if ( IsInstanceValid( s.Part ) ) s.Part.QueueFree();
			// Snapped in toward the middle, then gone in a burst of coral.
			s.Spire.GlobalBasis = new Basis( (Centre - s.Spire.GlobalPosition).Flat().SafeNormal().Cross( Vector3.Up ).SafeNormal(), 0.7f );
			Bits( s.Spire.GlobalPosition, s.Height, 3 );
		}
		AlienBlast.Spawn( GetTree().CurrentScene, Centre + Vector3.Up * 1f, 1.5f );
		Sfx.Play( "coral_shatter", Centre, 1.8f, 0.7f );
		Sfx.Play( "anchor_slam", Centre, 1.2f, 1.2f );
	}
}
