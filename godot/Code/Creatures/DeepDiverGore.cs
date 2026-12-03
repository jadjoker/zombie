using Godot;

/// <summary>
/// What shooting the Deep Diver does to it (user's asks: fire, destruction, bleeding; then a deep pass on how it all looks).
/// Every canvas hit tears a bullet hole sized for a giant: a dark hole ringed with frayed canvas and goo-soaked cloth, alien
/// flesh glimpsed inside, a streak of glowing goo running down the suit from it, and it spurts in beats and bubbles. Brass hits
/// leave a scorched dent with a bright scratched rim and throw sparks. As its health falls the suit darkens with soaked goo and
/// the brass with soot (the shaders' `wear`), and it comes apart in stages (<see cref="Stages"/>): bolts and a brail ping off
/// and its chest tears open on bulging, pulsing alien flesh with writhing tendrils and strings of goo across the rip; the lamp
/// shorts and burns, a shoulder tears, the porthole glass cracks; a side port bursts, the tank ruptures and burns dropping
/// burning oil (<see cref="GreekFire"/>, hurts on the host), a lead weight falls off; the belt jars smash, a thigh and a sleeve
/// tear, the glass cracks more and it bleeds a trail. The death is DeepDiverDeath.cs. Every machine runs this from its own
/// copy's health and hits.
/// </summary>
public partial class DeepDiver
{
	sealed class Hole { public Node3D At; public TimeSince Age; public float Life; public bool Gash; }
	readonly List<Hole> holes = new();
	readonly List<Node3D> dents = new();
	readonly List<(Node3D Streak, TimeSince Age, float Grow)> streaks = new();
	readonly List<(Node3D Pivot, float Phase)> tendrils = new();
	TimeSince sinceBeat, sinceHole, sinceSpark, sinceDrip, sinceFireDrop, sinceDent;
	int stage;
	const int MaxHoles = 22, MaxDents = 16, MaxStreaks = 26;
	/// <summary> The health fractions where it next comes apart a bit more. </summary>
	public static readonly float[] Stages = { 0.8f, 0.6f, 0.4f, 0.2f };

	/// <summary> Tests: holes bleeding now, stages it has come apart through, fires burning on it, dents, cracks in the glass. </summary>
	public int BleedingHoles => holes.Count( h => IsInstanceValid( h.At ) );
	public int Stage => stage;
	public int Fires => fires.Count( f => IsInstanceValid( f ) );
	public int Dents => dents.Count( d => IsInstanceValid( d ) );
	public int Cracks { get; private set; }
	readonly List<DiverFlame> fires = new();
	bool lampOut, tankBurning, bleedingOut;
	Node3D lampNode;
	float wornTo = -1f;

	// ---- Paint for wounds ----

	/// <summary> Alien flesh: wet, dark red-violet, with green veins that pulse brighter on each heartbeat, and it throbs. </summary>
	const string FleshCode = @"
shader_type spatial;
render_mode diffuse_toon;
uniform vec3 flesh : source_color = vec3(0.62, 0.1, 0.1);
uniform vec3 deep : source_color = vec3(0.2, 0.01, 0.02);
uniform vec3 vein : source_color = vec3(0.35, 0.02, 0.04);
varying vec3 lp;
float h3( vec3 p ) { return fract( sin( dot( p, vec3( 127.1, 311.7, 74.7 ) ) ) * 43758.5453 ); }
float vnoise( vec3 p )
{
	vec3 i = floor( p ); vec3 f = fract( p ); f = f * f * (3.0 - 2.0 * f);
	return mix( mix( mix( h3( i ), h3( i + vec3(1,0,0) ), f.x ), mix( h3( i + vec3(0,1,0) ), h3( i + vec3(1,1,0) ), f.x ), f.y ),
	            mix( mix( h3( i + vec3(0,0,1) ), h3( i + vec3(1,0,1) ), f.x ), mix( h3( i + vec3(0,1,1) ), h3( i + vec3(1,1,1) ), f.x ), f.y ), f.z );
}
float beat() { return pow( max( 0.0, sin( TIME * 4.2 ) ), 6.0 ); }
void vertex() { lp = VERTEX; VERTEX += NORMAL * beat() * 0.05 * length( VERTEX ); }
void fragment()
{
	float n = vnoise( lp * 3.0 ) * 0.7 + vnoise( lp * 9.0 ) * 0.3;
	float v = vnoise( lp * 2.2 + 3.0 );
	float line = 1.0 - smoothstep( 0.0, 0.035, abs( v - 0.5 ) );
	ALBEDO = mix( deep, flesh, n );
	ALBEDO = mix( ALBEDO, vein, line * 0.6 );
	EMISSION = vec3( 0.25, 0.0, 0.0 ) * beat() * 0.3;
	ROUGHNESS = 0.2;
	SPECULAR = 0.8;
}";
	static StandardMaterial3D seamMat, wetMat, holeDark, oozeGlow, streakMat, sootMat, dentDark, scratchMat, crackMat, stringMat;
	ShaderMaterial fleshMat;
	void WoundPaint()
	{
		if ( fleshMat is not null ) return;
		fleshMat = new ShaderMaterial { Shader = ShaderPrep.Shared( FleshCode ) };
		if ( holeDark is not null ) return;
		holeDark = Sculpt.Paint( new Color( 0.02f, 0.03f, 0.02f ), 0.15f );
		wetMat = Sculpt.Paint( new Color( 0.22f, 0.03f, 0.03f ), 0.2f );
		seamMat = Sculpt.Paint( new Color( 0.12f, 0.1f, 0.07f ), 0.9f );
		oozeGlow = Sculpt.Paint( BloodRed.Lightened( 0.08f ), 0.08f );
		streakMat = Sculpt.Paint( BloodRed, 0.15f );
		streakMat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		streakMat.AlbedoColor = BloodRed with { A = 0.85f };
		sootMat = Sculpt.Paint( new Color( 0.07f, 0.06f, 0.05f ), 0.9f );
		dentDark = Sculpt.Paint( new Color( 0.3f, 0.2f, 0.08f ), 0.5f, 0.6f );
		scratchMat = Sculpt.Glow( new Color( 1f, 0.85f, 0.5f ), 0.8f );
		crackMat = Sculpt.Glow( new Color( 0.75f, 1f, 0.9f ), 1.6f );
		stringMat = Sculpt.Glow( BloodRed, 1.1f );
		stringMat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		stringMat.AlbedoColor = BloodRed with { A = 0.7f };
	}

	/// <summary> A wound node pinned on a limb at a world point, its +Y out of the surface (so it moves with the limb). </summary>
	static Node3D Pin( Node3D on, Vector3 at, Vector3 outward, string name )
	{
		var w = new Node3D { Name = name };
		on.AddChild( w );
		w.GlobalTransform = new Transform3D( UpAlong( outward ), at );
		return w;
	}

	/// <summary> A shot landed: a hole in the canvas or a dent in the brass, and maybe the next stage of coming apart. </summary>
	void Wound( int index, Vector3 position, Vector3 direction )
	{
		WoundPaint();
		var outward = -direction.SafeNormal();
		var on = PartNode( index, position );
		if ( index is HelmetIndex or TankIndex or BootIndex or GlassIndex )
		{
			// Brass: it rings, sparks fly and a scorched dent is left where it struck.
			Sfx.Play( "shield_block", position, 0.35f, Rng.Float( 0.6f, 0.8f ) );
			if ( sinceSpark > 0.05f ) { sinceSpark = 0f; Sparks( position, outward, 12 ); }
			if ( on is not null && index != GlassIndex && sinceDent > 0.12f ) { sinceDent = 0f; Dent( on, position, outward, direction ); }
			return;
		}
		if ( on is null || sinceHole < 0.08f ) return;
		sinceHole = 0f;
		var hole = BulletHole( on, position, outward, direction );
		if ( hole is not null ) holes.Add( new Hole { At = hole, Age = 0f, Life = Rng.Float( 5f, 8f ) } );
		gore?.GooBurst( position, outward, BloodRed, 14, 380f, 0.45f );
		while ( holes.Count( h => !h.Gash ) > MaxHoles )
		{
			var oldest = holes.First( h => !h.Gash );
			if ( IsInstanceValid( oldest.At ) ) oldest.At.QueueFree();
			holes.Remove( oldest );
		}
	}

	/// <summary>
	/// A bullet hole in the canvas (second pass, user's ask: smaller, cleaner, bleeding a lot): a real crater punched into the
	/// sleeve's mesh (<see cref="DentedMesh"/>), a small dark hole with flesh glistening at the bottom and a bead of goo, a thin
	/// dark wet ring round it, a thin streak running down, and a jet of goo that pulses out of it.
	/// </summary>
	Node3D BulletHole( Node3D on, Vector3 at, Vector3 outward, Vector3 direction )
	{
		var r = Rng.Float( 0.16f, 0.22f );
		if ( SurfaceHit( on, at - direction * 4f, direction ) is not { } hit ) return null;   // off the suit: no hole hanging in the water
		at = hit.Position; outward = hit.Normal;
		var shape = hit.Shape;
		var depth = r * 0.9f;
		var dented = DentedMesh.Dent( shape, at, outward, r * 2.2f / U.In, depth / U.In );
		var ring = Pin( on, at + outward * 0.015f, outward, "Bullet Hole" );
		SmoothKit.Ball( ring, Vector3.Zero, new Vector3( r * 3.6f, r * 0.08f, r * 3.4f ), wetMat, null, "Wet" );
		var w = new Node3D { Name = "Hole" };
		ring.AddChild( w );
		w.Position = Vector3.Down * (dented ? depth * 0.75f : 0.01f);
		SmoothKit.Ball( w, Vector3.Zero, new Vector3( r * 1.5f, r * 0.3f, r * 1.5f ), holeDark, null, "Hole" );
		SmoothKit.Ball( w, Vector3.Up * 0.025f, new Vector3( r * 0.85f, r * 0.25f, r * 0.85f ), fleshMat, null, "Flesh" );
		SmoothKit.Ball( w, Vector3.Up * 0.05f + Rng.InSphere( r * 0.2f ).Flat(), new Vector3( r * 0.45f, r * 0.2f, r * 0.45f ), oozeGlow, null, "Bead" );
		Streak( on, at, outward, r * 0.4f, Rng.Float( 1.2f, 2.4f ) );
		// It bleeds hard: a pulsing jet out of the hole, angled a little down.
		jets.RemoveAll( j => !IsInstanceValid( j ) );
		if ( jets.Count < MaxJets )
		{
			var jet = new GooJet { Size = 0.4f, Color = BloodRed, Lifetime = Rng.Float( 1.8f, 2.6f ), Strength = 0.8f };
			ring.AddChild( jet );
			var dir = (outward + Vector3.Down * 0.35f).SafeNormal();
			jet.GlobalTransform = new Transform3D( Basis.LookingAt( dir, MathF.Abs( dir.Y ) > 0.95f ? Forward : Vector3.Up ), at + outward * 0.05f );
			jets.Add( jet );
		}
		return ring;
	}
	readonly List<GooJet> jets = new();
	const int MaxJets = 8;

	/// <summary> Where a shot along a line meets the skin of one limb's own shapes (not wounds, not the next joint down), and the normal there. </summary>
	(Vector3 Position, Vector3 Normal, MeshInstance3D Shape)? SurfaceHit( Node3D on, Vector3 origin, Vector3 direction )
	{
		(Vector3, Vector3, MeshInstance3D)? best = null;
		var bestDistance = float.MaxValue;
		foreach ( var child in on.GetChildren() )
		{
			if ( child is not MeshInstance3D mesh || mesh.Mesh is null || !mesh.Visible ) continue;
			var aabb = mesh.GetAabb();
			var center = aabb.GetCenter();
			var extent = aabb.Size * 0.5f * 0.95f;
			if ( extent.X < 1e-4f || extent.Y < 1e-4f || extent.Z < 1e-4f ) continue;
			var inv = mesh.GlobalTransform.AffineInverse();
			var o = (inv * origin - center) / extent;
			var d = (inv * (origin + direction) - center - (inv * origin - center)) / extent;
			var a = d.Dot( d );
			if ( a < 1e-9f ) continue;
			var b = 2f * o.Dot( d );
			var c = o.Dot( o ) - 1f;
			var disc = b * b - 4f * a * c;
			if ( disc < 0f ) continue;
			var t = (-b - MathF.Sqrt( disc )) / (2f * a);
			if ( t < 0f ) t = (-b + MathF.Sqrt( disc )) / (2f * a);
			if ( t < 0f ) continue;
			var unit = o + d * t;
			var world = mesh.GlobalTransform * (unit * extent + center);
			var distance = world.DistanceSquaredTo( origin );
			if ( distance >= bestDistance || distance > 64f ) continue;   // within 8 m of where the shot came in
			bestDistance = distance;
			best = (world, (mesh.GlobalBasis.Inverse().Transposed() * (unit / extent)).SafeNormal(), mesh);
		}
		return best;
	}

	/// <summary> A glowing streak of goo running down the suit from a wound; it grows down over a few seconds. </summary>
	void Streak( Node3D on, Vector3 at, Vector3 outward, float width, float length )
	{
		var n = outward.SafeNormal();
		var down = (Vector3.Down - n * Vector3.Down.Dot( n )).SafeNormal();
		if ( down == Vector3.Zero || down.Y > -0.3f ) return;
		var y = -down;
		var x = y.Cross( n ).SafeNormal();
		var s = new Node3D { Name = "Goo Streak" };
		on.AddChild( s );
		s.GlobalTransform = new Transform3D( new Basis( x, y, x.Cross( y ) ), at + n * 0.06f );
		SmoothKit.Ball( s, new Vector3( 0f, -length * 0.5f, 0f ), new Vector3( width, length, width * 0.35f ), streakMat, null, "Streak" );
		SmoothKit.Ball( s, new Vector3( 0f, -length, 0f ), new Vector3( width * 1.4f, width * 1.4f, width * 0.6f ), streakMat, null, "Drop" );
		s.Scale = new Vector3( 1f, 0.05f, 1f );
		streaks.Add( (s, 0f, Rng.Float( 2.5f, 4f )) );
		while ( streaks.Count > MaxStreaks ) { if ( IsInstanceValid( streaks[0].Streak ) ) streaks[0].Streak.QueueFree(); streaks.RemoveAt( 0 ); }
	}

	/// <summary> A dent in the brass: a real crater pressed into the metal, a ring of soot, a bright scratched rim. </summary>
	void Dent( Node3D on, Vector3 at, Vector3 outward, Vector3 direction )
	{
		var r = Rng.Float( 0.2f, 0.3f );
		if ( SurfaceHit( on, at - direction * 4f, direction ) is not { } hit ) return;
		at = hit.Position; outward = hit.Normal;
		DentedMesh.Dent( hit.Shape, at, outward, r * 2f / U.In, r * 0.5f / U.In );
		var w = Pin( on, at + outward * 0.01f, outward, "Dent" );
		SmoothKit.Ball( w, Vector3.Zero, new Vector3( r * 2.4f, r * 0.08f, r * 2.4f ), sootMat, null, "Soot" );
		var ring = new MeshInstance3D { Name = "Scratched Rim", Mesh = new TorusMesh { InnerRadius = r * 0.8f, OuterRadius = r * 0.92f, Rings = 16, RingSegments = 4 }, MaterialOverride = scratchMat };
		w.AddChild( ring );
		ring.Scale = new Vector3( 1f, 0.25f, 1f );
		for ( var k = 0; k < 2; k++ )
		{
			var a = Rng.Float( 0f, MathF.Tau );
			var dir = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			Sculpt.Limb( w, dir * r * 0.9f + Vector3.Up * 0.02f, dir * r * Rng.Float( 1.4f, 1.9f ) + Vector3.Up * 0.02f, 0.025f, 0.01f, scratchMat, "Scrape" );
		}
		dents.Add( w );
		while ( dents.Count > MaxDents ) { if ( IsInstanceValid( dents[0] ) ) dents[0].QueueFree(); dents.RemoveAt( 0 ); }
	}

	/// <summary> The limb a hit sphere hangs on (where a hole is pinned so it moves with it). </summary>
	Node3D PartNode( int index, Vector3 near )
	{
		CreaturePart best = null;
		var bestD = float.MaxValue;
		foreach ( var p in CreaturePart.All )
		{
			if ( p.Creature != this || p.Index != index || !IsInstanceValid( p ) || !IsAncestorOf( p ) ) continue;   // not a piece that came off
			var d = p.GlobalPosition.DistanceSquaredTo( near );
			if ( d < bestD ) { bestD = d; best = p; }
		}
		return best?.GetParent() as Node3D;
	}

	/// <summary> A shower of sparks: hot bright drops spraying off a point. </summary>
	static void Sparks( Vector3 at, Vector3 dir, int count )
	{
		for ( var i = 0; i < count; i++ )
			GooDroplet.Spawn( at, (dir.SafeNormal() + Rng.InSphere( 0.8f )).SafeNormal() * Rng.Float( 4f, 11f ), i % 3 == 0 ? new Color( 1f, 1f, 0.7f ) : new Color( 1f, 0.6f, 0.15f ), Rng.Float( 0.3f, 0.7f ), 0.5f );
	}

	/// <summary> After a hit: has it lost enough to come apart a little more. </summary>
	void ComeApart( Vector3 position, Vector3 direction )
	{
		WoundPaint();
		while ( stage < Stages.Length && health.Fraction <= Stages[stage] )
		{
			switch ( stage )
			{
				case 0:
					PopBolts();
					FlingNamed( chest, "Brail", 1, 6f );
					Gash( 0 );
					break;
				case 1:
					ShortLamp();
					Gash( 1 );
					Crack( 4 );
					break;
				case 2:
					BurstPort();
					RuptureTank();
					DropWeight();
					break;
				case 3:
					SmashJars();
					Gash( 2 );
					Gash( 3 );
					Crack( 5 );
					bleedingOut = true;
					break;
			}
			stage++;
			Sfx.Play( "hull_groan", ChestAt, 1.2f, 0.7f + 0.1f * stage );
			foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive && p.RealPosition.DistanceTo( ChestAt ) < 30f ) p.Juice?.Shake( 0.25f );
		}
	}

	/// <summary> The patches of suit that come away at each stage: where, on what, which way out, how big. </summary>
	sealed class Precut { public Node3D Chunk, On; public Vector3 Local, Normal; public float Size; public MeshInstance3D Shape; }
	readonly List<Precut> precut = new();

	/// <summary>
	/// Built with the suit (user's ask: pre-cut chunks that fall off): patches of canvas plate over the places it will tear,
	/// each rimmed by a faint dark seam, so a sharp eye sees where it will come apart.
	/// </summary>
	void BuildPrecut()
	{
		WoundPaint();
		void Add( Node3D on, Vector3 local, Vector3 normal, float size )
		{
			var outward = (on.GlobalBasis.Orthonormalized() * normal).Normalized();
			var at = on.ToGlobal( local );
			var hit = SurfaceHit( on, at + outward * 5f, -outward );
			if ( hit is { } h ) { at = h.Position; outward = h.Normal; }
			var chunk = Pin( on, at, outward, "Precut Chunk" );
			SmoothKit.Ball( chunk, Vector3.Down * size * 0.06f, new Vector3( size * 1.7f, size * 0.3f, size * 1.25f ), canvasMat, null, "Plate" );
			var seam = new MeshInstance3D { Name = "Seam", Mesh = new TorusMesh { InnerRadius = size * 0.8f, OuterRadius = size * 0.86f, Rings = 24, RingSegments = 4 }, MaterialOverride = seamMat };
			chunk.AddChild( seam );
			seam.Position = Vector3.Down * size * 0.02f;
			seam.Scale = new Vector3( 1f, 0.2f, 0.74f );
			precut.Add( new Precut { Chunk = chunk, On = on, Local = on.ToLocal( at ), Normal = on.GlobalBasis.Orthonormalized().Inverse() * outward, Size = size, Shape = hit?.Shape } );
		}
		Add( chest, new Vector3( -1.3f, -1f, -2.55f ), new Vector3( -0.3f, 0f, -1f ), 1.3f );
		Add( shoulders[0], new Vector3( 0f, -2.2f, -1.2f ), new Vector3( -0.2f, 0f, -1f ), 0.65f );
		Add( thighs[1], new Vector3( 0f, -2f, -1.3f ), new Vector3( 0.2f, 0f, -1f ), 0.7f );
		Add( elbows[0], new Vector3( 0f, -1.8f, -1f ), new Vector3( -0.3f, 0f, -1f ), 0.55f );
	}

	/// <summary> A pre-cut chunk breaks loose and falls, and leaves a simple dented hole behind that bleeds. </summary>
	void Gash( int i )
	{
		if ( i >= precut.Count ) return;
		var p = precut[i];
		if ( p.On is null || !IsInstanceValid( p.On ) || !IsAncestorOf( p.On ) ) return;
		var on = p.On;
		var size = p.Size;
		var at = on.ToGlobal( p.Local );
		var outward = (on.GlobalBasis.Orthonormalized() * p.Normal).Normalized();
		// The chunk comes away.
		if ( p.Chunk is not null && IsInstanceValid( p.Chunk ) ) Detach( p.Chunk, outward * 7f + Vector3.Up * 4f + Rng.InSphere( 1.5f ), size, 25f, GibKind.Shell );
		// The hole: pressed into the shape under it, dark, red flesh at the bottom, a blood-soaked rim.
		var depth = size * 0.45f;
		var dented = p.Shape is not null && IsInstanceValid( p.Shape ) && DentedMesh.Dent( p.Shape, at, outward, size * 1.15f / U.In, depth / U.In );
		var rim = Pin( on, at + outward * 0.02f, outward, "Gash" );
		var ring = new MeshInstance3D { Name = "Rim", Mesh = new TorusMesh { InnerRadius = size * 0.8f, OuterRadius = size * 1.08f, Rings = 24, RingSegments = 6 }, MaterialOverride = wetMat };
		rim.AddChild( ring );
		ring.Scale = new Vector3( 1f, 0.15f, 0.72f );
		var hole = new Node3D { Name = "Hole" };
		rim.AddChild( hole );
		hole.Position = Vector3.Down * (dented ? depth * 0.8f : 0.05f);
		SmoothKit.Ball( hole, Vector3.Zero, new Vector3( size * 1.65f, size * 0.2f, size * 1.15f ), holeDark, null, "Cavity" );
		SmoothKit.Ball( hole, Vector3.Up * size * 0.05f, new Vector3( size * 1.15f, size * 0.25f, size * 0.8f ), fleshMat, null, "Flesh" );
		SmoothKit.Ball( hole, new Vector3( -size * 0.2f, size * 0.12f, size * 0.15f ), new Vector3( size * 0.45f, size * 0.12f, size * 0.35f ), oozeGlow, null, "Pool" );
		Streak( on, at + Vector3.Down * size * 0.6f, outward, size * 0.4f, size * 3f );
		holes.Add( new Hole { At = rim, Age = 0f, Life = 999f, Gash = true } );
		var jet = new GooJet { Size = 0.4f, Color = BloodRed, Lifetime = 3f, Strength = 1.6f };
		rim.AddChild( jet );
		jet.GlobalTransform = new Transform3D( Basis.LookingAt( (outward + Vector3.Down * 0.2f).SafeNormal(), Vector3.Up ), at + outward * 0.1f );
		gore?.GooBurst( at, outward, BloodRed, 30, 450f, 0.45f );
		Sfx.Play( "gib", at, 1f, 0.6f );
		Sfx.Play( "trident_flesh", at, 1f, 0.5f );
	}

	/// <summary> Cracks run across the porthole from a fresh impact (bright, the eye's glow showing through them). </summary>
	void Crack( int lines )
	{
		if ( glass is null || !IsInstanceValid( glass ) || GlassGone ) return;
		WoundPaint();
		var crack = new Node3D { Name = "Cracks" };
		glass.AddChild( crack );
		var centre = new Vector2( Rng.Float( -0.6f, 0.6f ), Rng.Float( -0.6f, 0.6f ) );
		static float Front( Vector2 p ) => -0.275f * MathF.Sqrt( MathF.Max( 0f, 1f - p.LengthSquared() / (1.525f * 1.525f) ) ) - 0.04f;
		SmoothKit.Ball( crack, new Vector3( centre.X, centre.Y, Front( centre ) ), new Vector3( 0.3f, 0.3f, 0.06f ), crackMat, null, "Impact" );
		for ( var k = 0; k < lines; k++ )
		{
			var a = (k + Rng.Float( -0.3f, 0.3f )) / lines * MathF.Tau;
			var p = centre;
			for ( var seg = 0; seg < 4; seg++ )
			{
				a += Rng.Float( -0.5f, 0.5f );
				var next = p + new Vector2( MathF.Cos( a ), MathF.Sin( a ) ) * Rng.Float( 0.3f, 0.55f );
				if ( next.Length() > 1.45f ) next = next.Normalized() * 1.45f;
				Sculpt.Limb( crack, new Vector3( p.X, p.Y, Front( p ) ), new Vector3( next.X, next.Y, Front( next ) ), 0.07f - seg * 0.012f, 0.06f - seg * 0.012f, crackMat, "Crack" );
				p = next;
				if ( p.Length() >= 1.44f ) break;
			}
		}
		Cracks += lines;
		Sfx.Play( "shield_block", PortholeAt, 1f, 0.5f );
	}

	/// <summary> Bolts and wing nuts ping off the corselet. </summary>
	void PopBolts( int count = 7 )
	{
		var nuts = chest.FindChildren( "Wing Nut", "", true, false ).OfType<MeshInstance3D>().Concat( chest.FindChildren( "Bolt", "", true, false ).OfType<MeshInstance3D>() ).Where( m => m.Visible ).OrderBy( _ => Rng.Float() ).Take( count ).ToList();
		foreach ( var n in nuts ) Fling( n, Rng.Float( 4f, 7f ) );
		if ( nuts.Count > 0 ) Sfx.Play( "shell_eject", ChestAt + Vector3.Up * 2f, 1f, 0.7f );
	}

	/// <summary> A few named pieces of the suit fly off. </summary>
	void FlingNamed( Node3D on, string name, int count, float speed )
	{
		if ( on is null ) return;
		foreach ( var m in on.FindChildren( name, "", true, false ).OfType<MeshInstance3D>().Where( m => m.Visible ).Take( count ).ToList() ) Fling( m, speed, heavy: true );
	}

	/// <summary> The front lead weight's hooks give: it drops off, frame and all. </summary>
	void DropWeight()
	{
		if ( chest is null ) return;
		var front = chest.GetChildren().OfType<MeshInstance3D>().Where( m => m.Visible && m.Position.Z < 0f && (m.Name.ToString().StartsWith( "Weight" ) || m.Name.ToString().StartsWith( "Lead Weight" )) ).ToList();
		foreach ( var m in front ) Fling( m, 2f, heavy: true );
		Sfx.Play( "kraken_slam", ChestAt, 0.8f, 1.3f );
	}

	/// <summary> A piece of the suit flies off as a loose gib (brass and lead sink). </summary>
	Gib Fling( MeshInstance3D piece, float speed, bool heavy = false )
	{
		if ( !IsInstanceValid( piece ) ) return null;
		var at = piece.GlobalTransform;
		var copy = new MeshInstance3D { Name = "Diver Piece", Mesh = piece.Mesh, MaterialOverride = piece.MaterialOverride };
		var holder = new Node3D { Name = "Diver Piece" };
		GetTree().CurrentScene.AddChild( holder );
		holder.GlobalPosition = at.Origin;
		holder.AddChild( copy );
		copy.GlobalTransform = at;
		piece.Visible = false;
		var away = (at.Origin - ChestAt).SafeNormal();
		var g = Gib.Attach( holder, gore, 0.25f / U.In, 20f, heavy ? 8f : 2f, (away + Vector3.Up * 0.6f).SafeNormal() * speed, BloodRed );
		if ( heavy ) g.Stuff = GibKind.Armour;
		return g;
	}

	/// <summary> The helmet lamp shorts: a shower of sparks, the light dies, and it catches fire. </summary>
	void ShortLamp()
	{
		if ( lampOut || helmet is null ) return;
		lampOut = true;
		lampNode = helmet.GetNodeOrNull<Node3D>( "Lamp Lens" );
		var at = lampNode?.GlobalPosition ?? PortholeAt + Vector3.Up * 2f;
		foreach ( var l in helmet.GetChildren().OfType<SpotLight3D>() ) l.Visible = false;
		if ( lampNode is MeshInstance3D lens ) lens.MaterialOverride = Sculpt.Paint( new Color( 0.15f, 0.13f, 0.1f ), 0.4f );
		Sparks( at, Vector3.Up, 30 );
		Sfx.Play( "eel_discharge", at, 1f, 0.8f );
		fires.Add( DiverFlame.On( helmet, helmet.ToLocal( at ) + new Vector3( 0f, 0.3f, 0f ), 2.2f ) );
	}

	/// <summary> A side port's glass bursts out. </summary>
	void BurstPort()
	{
		var port = helmet?.FindChildren( "Side Port Glass", "", true, false ).OfType<MeshInstance3D>().FirstOrDefault( m => m.Visible );
		if ( port is null ) return;
		var at = port.GlobalPosition;
		Fling( port, 6f );
		gore?.GooBurst( at, (at - PortholeAt).SafeNormal(), new Color( 0.7f, 0.95f, 0.5f ), 14, 300f, 0.4f );
		var jet = new GooJet { Size = 0.4f, Color = BloodRed, Lifetime = 2.5f, Strength = 1.2f };
		helmet.AddChild( jet );
		jet.GlobalTransform = new Transform3D( Basis.LookingAt( (at - helmet.GlobalPosition).SafeNormal(), Vector3.Up ), at );
		for ( var i = 0; i < 16; i++ ) GpuFx.Bubble( at + Rng.InSphere( 0.6f ), Rng.Float( 0.1f, 0.3f ), Rng.Float( 0f, 0.3f ), Rng.Float( 1f, 2f ) );
		Sfx.Play( "shield_break", at, 1.2f, 0.9f );
	}

	/// <summary> The tank on its back splits and burns: flames on it and burning oil dripping behind as it walks. </summary>
	void RuptureTank()
	{
		if ( tankBurning ) return;
		tankBurning = true;
		var tank = chest?.GetNodeOrNull<Node3D>( "Tank" );
		if ( tank is null ) return;
		var at = tank.GlobalPosition;
		AlienBlast.Spawn( GetTree().CurrentScene, at, 0.7f );
		DiverFireball.Spawn( GetTree().CurrentScene, at + Forward * -1f, 3.2f, 0.9f );
		Sfx.Play( "missile_boom", at, 1f, 0.7f );
		fires.Add( DiverFlame.On( tank, new Vector3( 0.4f, 1.8f, 0.9f ), 3f ) );
		fires.Add( DiverFlame.On( tank, new Vector3( -0.6f, -0.4f, 1.2f ), 2.2f ) );
		fires.Add( DiverFlame.On( chest, new Vector3( 2.2f, 2.6f, 1.6f ), 1.8f ) );
		Dent( tank, tank.ToGlobal( new Vector3( 0.3f, 0.5f, 1.25f ) ), (tank.GlobalBasis * Vector3.Back).Normalized(), -(tank.GlobalBasis * Vector3.Back).Normalized() );
		GibKit.Chips( Gibs, at, Vector3.Back, Vector3.Forward, 0.3f, 3, 1.2f );
	}

	/// <summary> The belt jars smash; their glowing specimens tumble out. </summary>
	void SmashJars()
	{
		foreach ( var jar in body.FindChildren( "Jar", "", false, false ).OfType<MeshInstance3D>().Concat( body.FindChildren( "Jar Lid", "", false, false ).OfType<MeshInstance3D>() ).ToList() ) jar.Visible = false;
		foreach ( var s in body.FindChildren( "Specimen", "", false, false ).OfType<MeshInstance3D>().ToList() ) Fling( s, 3f );
		var at = body.ToGlobal( new Vector3( 0f, HipY + 0.6f, -2f ) );
		gore?.GooBurst( at, Vector3.Forward, new Color( 0.7f, 0.95f, 0.5f ), 20, 300f, 0.5f );
		gore?.GooBurst( at, Vector3.Forward, new Color( 1f, 0.5f, 0.5f ), 12, 300f, 0.7f );
		Sfx.Play( "shield_break", at, 1.3f, 1.2f );
	}

	/// <summary> Each frame: holes spurt in beats and bubble, streaks run, tendrils writhe, the fires drop oil, it bleeds when low, it wears. </summary>
	void UpdateGore( float dt )
	{
		var t = (float)Clock.Now;
		// Soaked and sooted as it is hurt (the paint's wear).
		var wear = health is null ? 0f : MathF.Round( (1f - health.Fraction) * 40f ) / 40f;
		if ( MathF.Abs( wear - wornTo ) > 0.001f )
		{
			wornTo = wear;
			foreach ( var m in new[] { canvasMat, canvasDarkMat, brassMat, brassCleanMat } ) m?.SetShaderParameter( "wear", wear );
		}
		if ( sinceBeat >= 0.12f && holes.Count > 0 )
		{
			sinceBeat = 0f;
			holes.RemoveAll( h => !IsInstanceValid( h.At ) || h.Age > h.Life );
			foreach ( var h in holes )
			{
				var age = (float)h.Age;
				var beat = MathF.Max( 0f, MathF.Sin( age * 7f + h.Life ) );
				var outward = h.At.GlobalBasis.Y.Normalized();
				var at = h.At.GlobalPosition + outward * 0.1f;
				var fade = h.Gash ? 1f : MathX.Clamp( 1f - age / h.Life, 0f, 1f );
				if ( beat > 0.4f ) gore?.GooBurst( at, outward * 2f + Vector3.Up * 0.2f, BloodRed, h.Gash ? 9 : 5, (h.Gash ? 560f : 400f) * (0.3f + beat) * (0.4f + 0.6f * fade), h.Gash ? 1.4f : 0.9f );
				if ( Rng.Float() < (h.Gash ? 0.8f : 0.35f) * fade ) GpuFx.Bubble( at + Rng.InSphere( 0.3f ), Rng.Float( 0.1f, 0.25f ), 0f, Rng.Float( 1f, 2f ) );
				if ( h.Gash && Rng.Float() < 0.3f ) gore?.GooDrip( at + Vector3.Down * 0.5f, BloodRed );
			}
		}
		// Streaks run down; tendrils feel about.
		for ( var i = streaks.Count - 1; i >= 0; i-- )
		{
			var (s, age, grow) = streaks[i];
			if ( !IsInstanceValid( s ) ) { streaks.RemoveAt( i ); continue; }
			s.Scale = new Vector3( 1f, MathX.Clamp( 0.05f + (float)age / grow, 0.05f, 1f ), 1f );
		}
		foreach ( var (pivot, phase) in tendrils )
			if ( IsInstanceValid( pivot ) ) pivot.Rotation = new Vector3( MathF.Sin( t * 2.6f + phase ) * 0.6f, phase, MathF.Cos( t * 1.9f + phase * 1.3f ) * 0.6f );
		// The burning tank drips oil that keeps burning on the sand behind it.
		if ( tankBurning && !IsDead && sinceFireDrop > 1.1f && chest?.GetNodeOrNull<Node3D>( "Tank" ) is { } tank )
		{
			sinceFireDrop = 0f;
			var at = tank.GlobalPosition;
			GreekFire.Light( GetTree().CurrentScene, at with { Y = ground + 0.5f }, 5f, 1.4f, Puppet ? 0f : 9f, this );
		}
		// Low on health it bleeds as it walks, and the corselet spits sparks.
		if ( bleedingOut && !IsDead && sinceDrip > 0.35f )
		{
			sinceDrip = 0f;
			var from = ChestAt + Rng.InSphere( 2f ) with { Y = 0f } + Vector3.Down * 2f;
			gore?.GooDrip( from, BloodRed );
			if ( Rng.Float() < 0.4f && gore?.TraceWorld( from, from + Vector3.Down * 20f ) is { } floor ) gore.GooSplat( floor.Position + Rng.InSphere( 1f ).Flat(), floor.Normal, Rng.Float( 1.2f, 2.4f ), BloodRed );
			if ( Rng.Float() < 0.3f && chest is not null ) Sparks( chest.ToGlobal( new Vector3( Rng.Float( -3f, 3f ), 2.2f, Rng.Float( -2.5f, 2.5f ) ) ), Vector3.Up, 5 );
		}
		// The lamp still crackles after it shorted.
		if ( lampOut && !IsDead && Rng.Float() < dt * 2f && lampNode is not null && IsInstanceValid( lampNode ) ) Sparks( lampNode.GlobalPosition, Vector3.Up, 4 );
	}
}
