using Godot;

/// <summary>
/// What shooting the Deep Diver does to it (user's asks: fire, destruction, bleeding; then real wounds, 12/3: "remove REAL
/// pieces of the model and it bleeds naturally"). Every hit on the suit carves a real crater out of its own meshes
/// (<see cref="WoundCarve"/>): ragged torn canvas or punched brass round a hole you can see into, raw flesh inside going dark
/// with depth, blood pooling in the bottom and running down the suit below it; shots into one place gouge one crater bigger.
/// Each hole spurts in beats, drips off the ends of its runs and clouds the water. As its health falls the suit darkens with
/// soaked blood and the brass with soot (the shaders' `wear`), and it comes apart in stages (<see cref="Stages"/>): bolts ping
/// off and a pre-cut plate of canvas falls away from a great carved gash; the lamp shorts and keeps arcing, the glass cracks;
/// a side port bursts, the tank splits, roaring air, its torn metal red-hot, dropping hot slag (<see cref="DiverSlag"/>, hurts
/// on the host; all underwater-fitting, <see cref="DiverVent"/>); the belt jars smash, more plates go and it bleeds a trail.
/// The death is DeepDiverDeath.cs. Every machine runs this from its own copy's health and hits (a joiner replays the host's).
/// </summary>
public partial class DeepDiver
{
	sealed class Hole { public Node3D At; public TimeSince Age; public float Life; public bool Gash; public float R = 0.3f; public float Drip; }
	readonly List<Hole> holes = new();
	readonly List<Node3D> dents = new();
	TimeSince sinceBeat, sinceHole, sinceSpark, sinceDrip, sinceFireDrop, sinceDent;
	int stage;
	const int MaxHoles = 22, MaxDents = 16;
	/// <summary> The health fractions where it next comes apart a bit more. </summary>
	public static readonly float[] Stages = { 0.8f, 0.6f, 0.4f, 0.2f };

	/// <summary> Tests: holes bleeding now, stages it has come apart through, fires burning on it, dents, cracks in the glass. </summary>
	public int BleedingHoles => holes.Count( h => IsInstanceValid( h.At ) );
	public int Stage => stage;
	public int Fires => fires.Count( f => IsInstanceValid( f ) );
	public int Dents => dents.Count( d => IsInstanceValid( d ) );
	public int Cracks { get; private set; }
	readonly List<DiverVent> fires = new();
	bool lampOut, tankBurning, bleedingOut;
	Node3D lampNode;
	float wornTo = -1f;
	static readonly StringName WearName = "wear", GroundName = "ground_y";

	// ---- Paint for wounds ----

	static StandardMaterial3D seamMat, crackMat;
	void WoundPaint()
	{
		if ( seamMat is not null ) return;
		seamMat = Sculpt.Paint( new Color( 0.12f, 0.1f, 0.07f ), 0.9f );
		crackMat = Sculpt.Glow( new Color( 0.75f, 1f, 0.9f ), 1.6f );
	}

	/// <summary> A wound node pinned on a limb at a world point, its +Y out of the surface (so it moves with the limb). </summary>
	static Node3D Pin( Node3D on, Vector3 at, Vector3 outward, string name )
	{
		var w = new Node3D { Name = name };
		on.AddChild( w );
		w.GlobalTransform = new Transform3D( UpAlong( outward ), at );
		return w;
	}

	// ---- Real wounds (WoundCarve: holes cut out of the suit's own meshes, see Gore/WoundCarve.cs) ----

	/// <summary> The wounded suit shaders (held for the warm-up). </summary>
	static readonly Shader CanvasWounded = WoundCarve.Variant( CanvasCode ), BrassWounded = WoundCarve.Variant( BrassCode );
	/// <summary> Its blood for the wound styles (BloodRed lives in another file of this class: static fields across files are set in no fixed order). </summary>
	static readonly Color WoundBlood = new( 0.72f, 0.04f, 0.05f );
	static readonly WoundCarve.Style CanvasWound = new() { Flesh = new Color( 0.88f, 0.17f, 0.13f ), Deep = new Color( 0.24f, 0.02f, 0.03f ), Blood = WoundBlood, Lip = new Color( 0.8f, 0.72f, 0.58f ), Run = 1f };
	static readonly WoundCarve.Style BrassWound = new() { Flesh = new Color( 0.6f, 0.1f, 0.08f ), Deep = new Color( 0.06f, 0.01f, 0.01f ), Blood = WoundBlood, Lip = new Color( 1f, 0.86f, 0.55f ), Run = 0.6f, Grow = 0.45f };
	static readonly WoundCarve.Style LeatherWound = new() { Flesh = new Color( 0.82f, 0.15f, 0.12f ), Deep = new Color( 0.2f, 0.02f, 0.03f ), Blood = WoundBlood, Lip = new Color( 0.45f, 0.3f, 0.2f ), Run = 0.9f, Grow = 0.7f };
	WoundCarve.Wounds carve;
	/// <summary> Tests: wounds carved into the suit (fresh ones; hits merged into a crater count apart), shapes wounded, the biggest crater in metres. </summary>
	public int Carved => carve?.Carved ?? 0;
	public int CarveMerged => carve?.Merged ?? 0;
	public int WoundedShapes => carve?.Shapes.Count ?? 0;
	public int CarvedHoles => carve?.Holes ?? 0;
	public float BiggestWound => carve?.Biggest ?? 0f;
	/// <summary> Shots that found no skin to wound (tests). </summary>
	public static int HoleMisses;
	/// <summary> Bullet holes: biggest a crater grows to under sustained fire, and the size of one shot's hole (metres). </summary>
	const float HoleMost = 0.95f, BrassMost = 0.5f;

	/// <summary> Which of the suit's skins can be wounded: canvas, brass, and the plain paints (leather, lead, rubber). </summary>
	void SetupWounds()
	{
		carve = new WoundCarve.Wounds( this );
		carve.Allow( canvasMat, CanvasCode, CanvasWound );
		carve.Allow( canvasDarkMat, CanvasCode, CanvasWound );
		carve.Allow( brassMat, BrassCode, BrassWound );
		carve.Allow( brassCleanMat, BrassCode, BrassWound );
		foreach ( var n in FindChildren( "*", "MeshInstance3D", true, false ) )
			if ( n is MeshInstance3D { MaterialOverride: StandardMaterial3D p } && p.CullMode == BaseMaterial3D.CullModeEnum.Back && !p.ClearcoatEnabled ) carve.Allow( p, LeatherWound );
		carve.Gather();
	}

	/// <summary> A shot landed: a hole torn out of the canvas, or a hole punched through the brass; maybe the next stage of coming apart. </summary>
	void Wound( int index, Vector3 position, Vector3 direction )
	{
		WoundPaint();
		var outward = -direction.SafeNormal();
		var on = PartNode( index, position );
		if ( index is HelmetIndex or TankIndex or BootIndex or GlassIndex )
		{
			// Brass: it rings, sparks fly, and a hole is punched through it with a crumpled bright lip (dented round it).
			Sfx.Play( "shield_block", position, 0.35f, Rng.Float( 0.6f, 0.8f ) );
			if ( sinceSpark > 0.05f ) { sinceSpark = 0f; Sparks( position, outward, 12 ); }
			if ( on is not null && index != GlassIndex && sinceDent > 0.12f ) { sinceDent = 0f; Dent( on, position, outward, direction ); }
			return;
		}
		if ( on is null || sinceHole < 0.06f ) return;
		sinceHole = 0f;
		var hole = BulletHole( on, position, direction, Rng.Float( 0.26f, 0.34f ) );
		if ( hole is not null ) holes.Add( hole );
		gore?.GooBurst( position, outward, BloodRed, 14, 380f, 0.45f );
		var free = 0;
		foreach ( var h in holes ) if ( !h.Gash ) free++;
		for ( var i = 0; free > MaxHoles && i < holes.Count; i++ )
		{
			if ( holes[i].Gash ) continue;
			if ( IsInstanceValid( holes[i].At ) ) holes[i].At.QueueFree();
			holes.RemoveAt( i-- );
			free--;
		}
	}

	/// <summary>
	/// A bullet hole (user's ask: real pieces gone, not flat discs): the canvas and what is under it are cut away in a ragged
	/// crater you can see into (raw flesh, blood pooling in the bottom), blood runs down the suit from it (the shader), and it
	/// spurts in beats, drips from the ends of the runs and clouds the water. Shots into the same place grow the crater.
	/// </summary>
	Hole BulletHole( Node3D on, Vector3 at, Vector3 direction, float r )
	{
		direction = direction.SafeNormal();
		// The exact triangle the shot meets (the fitted shape of the limb if a mesh can't be read).
		var hit = carve?.Hit( at - direction * 6f, direction, 12f );
		if ( hit is null && SurfaceHit( on, at - direction * 4f, direction ) is { } fit ) hit = (fit.Position, fit.Normal, fit.Shape);
		if ( hit is null ) { HoleMisses++; return null; }   // off the suit: no hole hanging in the water
		var h = hit.Value;
		if ( !carve.Carve( h.Position, h.Normal, r, HoleMost ) ) return null;
		var pin = Pin( h.Mesh, h.Position, h.Normal, "Bullet Hole" );
		BloodCloud( h.Position, h.Normal, 3, 1f );
		// It bleeds hard: a pulsing jet out of the hole, angled a little down.
		jets.RemoveAll( j => !IsInstanceValid( j ) );
		if ( jets.Count < MaxJets )
		{
			var jet = new GooJet { Size = 0.4f, Color = BloodRed, Lifetime = Rng.Float( 1.8f, 2.6f ), Strength = 0.8f };
			pin.AddChild( jet );
			var dir = (h.Normal + Vector3.Down * 0.35f).SafeNormal();
			jet.GlobalTransform = new Transform3D( Basis.LookingAt( dir, MathF.Abs( dir.Y ) > 0.95f ? Forward : Vector3.Up ), h.Position + h.Normal * 0.05f );
			jets.Add( jet );
		}
		return new Hole { At = pin, Age = 0f, Life = Rng.Float( 6f, 10f ), R = r };
	}
	readonly List<GooJet> jets = new();
	const int MaxJets = 8;

	/// <summary> Blood clouding in the water: soft dark red puffs drifting off a point. </summary>
	static void BloodCloud( Vector3 at, Vector3 outward, int count, float size )
	{
		for ( var i = 0; i < count; i++ )
			GpuFx.SandPuff( at + outward * 0.2f + Rng.InSphere( 0.25f ), outward * Rng.Float( 0.2f, 0.8f ) + Rng.InSphere( 0.3f ) + Vector3.Up * 0.15f,
				new Color( 0.42f, 0.02f, 0.03f, 0.55f ), Rng.Float( 22f, 40f ) * size, Rng.Float( 2.5f, 4.5f ) );
	}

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

	/// <summary> A hit on the brass: a crater pressed into the metal and a ragged hole punched through its middle, the lip torn bright. </summary>
	void Dent( Node3D on, Vector3 at, Vector3 outward, Vector3 direction )
	{
		var r = Rng.Float( 0.2f, 0.3f );
		direction = direction.SafeNormal();
		var hit = carve?.Hit( at - direction * 6f, direction, 12f );
		if ( hit is null ) return;
		var h = hit.Value;
		DentedMesh.Dent( h.Mesh, h.Position, h.Normal, r * 2f / U.In, r * 0.5f / U.In );
		carve.Carve( h.Position - h.Normal * r * 0.3f, h.Normal, r * 0.55f, BrassMost );
		dents.Add( Pin( h.Mesh, h.Position, h.Normal, "Dent" ) );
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
			// A sewn-on canvas patch: a thin cushion with rounded corners, stitched all round its edge.
			var patch = DiverKit.Cached( "patch", () => DiverKit.Loft( new List<DiverKit.Ring>
			{
				new( -0.12f, 0.8f, 0.58f, 0f, 3.4f ), new( 0.02f, 0.85f, 0.62f, 0f, 3.4f ), new( 0.08f, 0.8f, 0.57f, 0f, 3.4f ), new( 0.11f, 0.66f, 0.45f, 0f, 3.4f ),
			}, 36 ) );
			var plate = SmoothKit.Put( chunk, patch, canvasMat, "Plate" );
			plate.Scale = Vector3.One * size;
			for ( var k = 0; k < 18; k++ )
			{
				var a = k / 18f * MathF.Tau;
				float S( float v ) => MathF.Sign( v ) * MathF.Pow( MathF.Abs( v ), 2f / 3.4f );
				var p = new Vector3( S( MathF.Sin( a ) ) * 0.74f, 0.085f, -S( MathF.Cos( a ) ) * 0.52f ) * size;
				var q = new Vector3( S( MathF.Sin( a + 0.05f ) ) * 0.74f, 0.085f, -S( MathF.Cos( a + 0.05f ) ) * 0.52f ) * size;
				var along = (q - p).Normalized();
				SmoothKit.Ball( chunk, p, new Vector3( 0.06f, 0.22f, 0.06f ) * MathF.Max( size, 0.8f ), seamMat, new Basis( along.Cross( Vector3.Up ).Normalized(), along, Vector3.Up ), "Stitch" );
			}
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
		// The hole: a great chunk cut out of the suit and the body under it (real, you see into it), raw throbbing flesh
		// inside (the wound shader), blood pooling in it and running down from it.
		var rim = Pin( on, at, outward, "Gash" );
		var hitAt = at;
		var normal = outward;
		if ( carve?.Hit( at + outward * 5f, -outward, 10f ) is { } hit ) { hitAt = hit.Position; normal = hit.Normal; }
		carve?.Carve( hitAt, normal, size * 0.75f, size * 1.05f );
		BloodCloud( hitAt, normal, 8, 1.6f );
		holes.Add( new Hole { At = rim, Age = 0f, Life = 999f, Gash = true, R = size * 0.75f } );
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

	/// <summary> The helmet lamp shorts: a shower of sparks, the light dies, and the broken lamp keeps arcing. </summary>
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
		fires.Add( DiverVent.On( helmet, helmet.ToLocal( at ), 1.6f, DiverVent.Kind.Short, Vector3.Up ) );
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

	/// <summary> The tank on its back splits: air roars out of it, the torn metal glows red-hot, and hot slag drips behind as it walks. </summary>
	void RuptureTank()
	{
		if ( tankBurning ) return;
		tankBurning = true;
		var tank = chest?.GetNodeOrNull<Node3D>( "Tank" );
		if ( tank is null ) return;
		var at = tank.GlobalPosition;
		AlienBlast.Spawn( GetTree().CurrentScene, at, 0.7f );
		DiverAirBurst.Spawn( GetTree().CurrentScene, at + Forward * -1f, 3.2f, 0.9f );
		Sfx.Play( "missile_boom", at, 1f, 0.7f );
		var back = (tank.GlobalBasis * Vector3.Back).Normalized();
		fires.Add( DiverVent.On( tank, new Vector3( 0.4f, 1.8f, 0.9f ), 2.2f, DiverVent.Kind.Air, (back + Vector3.Up * 0.6f).Normalized() ) );
		fires.Add( DiverVent.On( tank, new Vector3( -0.6f, -0.4f, 1.25f ), 1.4f, DiverVent.Kind.Hot, back ) );
		fires.Add( DiverVent.On( chest, new Vector3( 2.2f, 2.6f, 1.6f ), 1.2f, DiverVent.Kind.Short ) );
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

	/// <summary> Each frame: holes spurt in beats, drip off the ends of their runs and cloud the water, the gashes' flesh throbs, the split tank drops slag, it bleeds when low, it wears. </summary>
	void UpdateGore( float dt )
	{
		UpdatePanel( dt );
		// Soaked and sooted as it is hurt (the paint's wear).
		var wear = health is null ? 0f : MathF.Round( (1f - health.Fraction) * 40f ) / 40f;
		if ( MathF.Abs( wear - wornTo ) > 0.001f )
		{
			wornTo = wear;
			foreach ( var m in new[] { canvasMat, canvasDarkMat, brassMat, brassCleanMat } )
			{
				m?.SetShaderParameter( WearName, wear );
				if ( m is not null ) carve?.Mirror( m, WearName, wear );
			}
		}
		carve?.Update();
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
				// The blood that runs down from it drips off the end of the run (as far as the shader's run has got) and
				// clouds the water round the hole.
				h.Drip -= 0.12f;
				if ( h.Drip <= 0f )
				{
					h.Drip = Rng.Float( 0.5f, 1.1f ) / (0.4f + 0.6f * fade);
					var down = (Vector3.Down - outward * Vector3.Down.Dot( outward )).SafeNormal();
					var tip = h.At.GlobalPosition + outward * 0.05f + down * MathF.Min( h.R * (h.Gash ? 10f : 7f), age * h.R * 1.1f );
					GooDroplet.Spawn( tip, Vector3.Down * Rng.Float( 0.6f, 1.6f ) + outward * 0.2f + Rng.InSphere( 0.15f ), BloodRed, Rng.Float( 0.35f, 0.6f ), 1.4f );
					if ( Rng.Float() < 0.25f * fade + (h.Gash ? 0.3f : 0f) ) BloodCloud( at, outward, 1, h.Gash ? 1.4f : 0.7f );
				}
			}
		}
		// The split tank drips hot slag that glows and burns on the sand behind it.
		if ( tankBurning && !IsDead && sinceFireDrop > 1.1f && chest?.GetNodeOrNull<Node3D>( "Tank" ) is { } tank )
		{
			sinceFireDrop = 0f;
			var at = tank.GlobalPosition;
			DiverSlag.Drop( GetTree().CurrentScene, at with { Y = ground + 0.5f }, 5f, 1.4f, Puppet ? 0f : 9f, this );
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
