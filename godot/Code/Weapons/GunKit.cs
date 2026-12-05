using Godot;

/// <summary>
/// Shared bits for the guns built in code on the Blaster's rig (the Hook-Bot's and the others built in code): simple shapes in
/// gun space (inches, +X along the barrel, +Y to the side, +Z up, the grip at the origin), flat paints, and putting a
/// gun on the rig's gun bone with a Muzzle node at its mouth.
/// </summary>
public static class GunKit
{
	/// <summary> Gun space (X forward, Z up) to the gun bone's space (Y forward, Z up). </summary>
	public static readonly Basis GunToBone = new( new Vector3( 0f, 1f, 0f ), new Vector3( -1f, 0f, 0f ), new Vector3( 0f, 0f, 1f ) );

	static readonly Dictionary<(Color, float, float, float), StandardMaterial3D> paints = new();

	public static StandardMaterial3D Paint( Color c, float roughness = 0.45f, float metallic = 0f, float glow = 0f )
	{
		if ( paints.TryGetValue( (c, roughness, metallic, glow), out var m ) ) return m;
		m = new StandardMaterial3D { AlbedoColor = c, Roughness = roughness, Metallic = metallic, RimEnabled = true, Rim = 0.3f, RimTint = 0.6f };
		if ( glow > 0f ) { m.EmissionEnabled = true; m.Emission = c; m.EmissionEnergyMultiplier = glow; }
		paints[(c, roughness, metallic, glow)] = m;
		return m;
	}

	public static MeshInstance3D Part( Node3D parent, Mesh mesh, Material material, Vector3 at, Basis? turn = null, string name = "Part" )
	{
		var mi = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		parent.AddChild( mi );
		mi.Transform = new Transform3D( turn ?? Basis.Identity, at );
		return mi;
	}

	public static MeshInstance3D Box( Node3D parent, Vector3 centre, Vector3 size, Material material, float tipDegrees = 0f ) =>
		Part( parent, new BoxMesh { Size = size }, material, centre, tipDegrees == 0f ? null : new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( tipDegrees ) ) );

	/// <summary> A cylinder along the barrel (+X), radius at the back and (optionally) another at the front. </summary>
	public static MeshInstance3D AlongX( Node3D parent, Vector3 centre, float radius, float length, Material material, float frontRadius = -1f, int sides = 20 ) =>
		Part( parent, new CylinderMesh { BottomRadius = radius, TopRadius = frontRadius < 0f ? radius : frontRadius, Height = length, RadialSegments = sides, Rings = 1 }, material, centre, new Basis( Vector3.Back, -MathF.PI * 0.5f ) );

	public static MeshInstance3D Ball( Node3D parent, Vector3 centre, float radius, Material material ) =>
		Part( parent, new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 20, Rings = 10 }, material, centre );

	/// <summary> A cone from its base to its tip (any direction). </summary>
	public static MeshInstance3D Spike( Node3D parent, Vector3 baseAt, Vector3 tip, float radius, Material material, int sides = 8 )
	{
		var axis = tip - baseAt;
		var length = axis.Length();
		var turn = length > 1e-5f ? Along( axis / length ) : Basis.Identity;
		return Part( parent, new CylinderMesh { BottomRadius = radius, TopRadius = 0f, Height = length, RadialSegments = sides, Rings = 1 }, material, (baseAt + tip) * 0.5f, turn, "Spike" );
	}

	/// <summary> A rod between two points. </summary>
	public static MeshInstance3D Rod( Node3D parent, Vector3 from, Vector3 to, float radius, Material material, int sides = 10 )
	{
		var axis = to - from;
		var length = axis.Length();
		var turn = length > 1e-5f ? Along( axis / length ) : Basis.Identity;
		return Part( parent, new CylinderMesh { BottomRadius = radius, TopRadius = radius, Height = length, RadialSegments = sides, Rings = 1 }, material, (from + to) * 0.5f, turn, "Rod" );
	}

	/// <summary> Puts a gun built by `build` on the rig's gun bone, with a Muzzle node at `muzzleAt` (gun space). </summary>
	public static void Attach( Skeleton3D skeleton, string name, Action<Node3D> build, Vector3 muzzleAt )
	{
		if ( skeleton.FindBone( "gun" ) < 0 ) return;
		var onGun = new BoneAttachment3D { Name = $"{name} Gun Bone", BoneName = "gun" };
		skeleton.AddChild( onGun );
		var body = new Node3D { Name = name, Transform = new Transform3D( GunToBone.Scaled( Vector3.One * 0.01f ), Vector3.Zero ) };
		onGun.AddChild( body );
		build( body );
		onGun.AddChild( new Node3D { Name = "Muzzle", Position = GunToBone * muzzleAt * 0.01f } );
	}

	// ---- The weapon pass: bevelled shapes (cached meshes) and small details, so code-built guns read as machined parts.

	static readonly Dictionary<(Vector3, float), ArrayMesh> roundBoxes = new();
	static readonly Dictionary<(float, float, float, int), ArrayMesh> rimmed = new();

	/// <summary> A box with its edges rounded off (bevel in inches; by default a sixth of its thinnest side). </summary>
	public static MeshInstance3D Block( Node3D parent, Vector3 centre, Vector3 size, Material material, float tipDegrees = 0f, float bevel = -1f ) =>
		Part( parent, RoundBox( size, bevel < 0f ? MathF.Min( MathF.Min( size.X, size.Y ), size.Z ) * 0.17f : bevel ), material, centre,
			tipDegrees == 0f ? null : new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( tipDegrees ) ), "Block" );

	/// <summary> A cylinder along the barrel (+X) whose rims are rounded over, like a turned part. </summary>
	public static MeshInstance3D Barrel( Node3D parent, Vector3 centre, float radius, float length, Material material, float frontRadius = -1f, int sides = 24 ) =>
		Part( parent, Rimmed( radius, frontRadius < 0f ? radius : frontRadius, length, Math.Max( sides, 16 ) ), material, centre, new Basis( Vector3.Back, -MathF.PI * 0.5f ), "Barrel" );

	/// <summary> A rod between two points with rounded rims. </summary>
	public static MeshInstance3D Strut( Node3D parent, Vector3 from, Vector3 to, float radius, Material material, int sides = 14 ) => StrutOn( parent, from, to, radius, material, sides );

	static MeshInstance3D StrutOn( Node3D parent, Vector3 from, Vector3 to, float radius, Material material, int sides )
	{
		var axis = to - from;
		var length = axis.Length();
		var turn = length > 1e-5f ? Along( axis / length ) : Basis.Identity;
		return Part( parent, Rimmed( radius, radius, length, Math.Max( sides, 12 ) ), material, (from + to) * 0.5f, turn, "Strut" );
	}

	/// <summary> A thin raised ring round the barrel axis (panel lines, clamps, bands). </summary>
	public static MeshInstance3D Band( Node3D parent, Vector3 centre, float radius, float width, Material material ) =>
		Barrel( parent, centre, radius, width, material, -1f, 28 );

	/// <summary> A row of round bolt heads from `from` to `to`, facing `normal`. </summary>
	public static void Bolts( Node3D parent, Vector3 from, Vector3 to, int count, float radius, Vector3 normal, Material material )
	{
		var turn = Along( normal.Normalized() );
		for ( var i = 0; i < count; i++ )
		{
			var at = count == 1 ? from : from.Lerp( to, i / (float)(count - 1) );
			Part( parent, Rimmed( radius, radius * 0.8f, radius * 0.7f, 12 ), material, at, turn, "Bolt" );
		}
	}

	/// <summary> Slots cut in a side: dark bars in a row along X. </summary>
	public static void Vents( Node3D parent, Vector3 centre, int count, float pitch, Vector3 slot, Material dark )
	{
		for ( var i = 0; i < count; i++ )
			Block( parent, centre + new Vector3( (i - (count - 1) * 0.5f) * pitch, 0f, 0f ), slot, dark, 0f, MathF.Min( slot.X, slot.Z ) * 0.45f );
	}

	/// <summary> A round cap or disc facing `normal` (hinge caps, drum ends, lens rims), its back at `at`. </summary>
	public static MeshInstance3D Cap( Node3D parent, Vector3 at, Vector3 normal, float radius, float depth, Material material, int sides = 20 )
	{
		var n = normal.Normalized();
		return Part( parent, Rimmed( radius, radius, depth, Math.Max( sides, 12 ) ), material, at + n * depth * 0.5f, Along( n ), "Cap" );
	}

	/// <summary> A gauge facing `normal`: a rim, a pale face and a red needle. </summary>
	public static void Dial( Node3D parent, Vector3 at, Vector3 normal, float radius, Material rim, float needleDegrees = 35f )
	{
		var n = normal.Normalized();
		Cap( parent, at, n, radius, radius * 0.45f, rim );
		Cap( parent, at + n * radius * 0.3f, n, radius * 0.78f, radius * 0.2f, Paint( new Color( 0.95f, 0.93f, 0.85f ), 0.6f ) );
		var side = MathF.Abs( n.Dot( Vector3.Back ) ) > 0.9f ? Vector3.Right : Vector3.Back;
		var dir = side.Rotated( n, MathX.Rad( needleDegrees ) );
		var face = at + n * radius * 0.52f;
		StrutOn( parent, face - dir * radius * 0.15f, face + dir * radius * 0.65f, radius * 0.07f, Paint( new Color( 0.9f, 0.15f, 0.2f ), 0.4f ), 6 );
	}

	/// <summary> A small status lamp facing `normal`: a dark bezel and a glowing lens. </summary>
	public static void Lamp( Node3D parent, Vector3 at, Vector3 normal, float radius, Color glow )
	{
		var n = normal.Normalized();
		Cap( parent, at, n, radius * 1.3f, radius * 0.4f, Paint( new Color( 0.08f, 0.085f, 0.09f ), 0.55f ) );
		Part( parent, new SphereMesh { Radius = radius, Height = radius * 1.2f, RadialSegments = 14, Rings = 6 }, Paint( glow, 0.3f, 0f, 2.5f ), at + n * radius * 0.4f, Along( n ), "Lamp" );
	}

	/// <summary> A pipe through a run of points, with a rounded elbow at each bend. </summary>
	public static void Pipe( Node3D parent, Vector3[] points, float radius, Material material )
	{
		for ( var i = 0; i + 1 < points.Length; i++ )
		{
			StrutOn( parent, points[i], points[i + 1], radius, material, 12 );
			if ( i + 2 < points.Length ) Part( parent, new SphereMesh { Radius = radius * 1.02f, Height = radius * 2.04f, RadialSegments = 12, Rings = 6 }, material, points[i + 1], null, "Elbow" );
		}
	}

	/// <summary>
	/// The pistol grip every code-built gun shares (where the rig's right hand closes): a raked, rounded grip with finger
	/// ridges and a flared base, a trigger in a guard, all at the old grip's place and size.
	/// </summary>
	public static void Grip( Node3D gun, Material body, Material trim = null )
	{
		trim ??= Paint( new Color( 0.08f, 0.085f, 0.09f ), 0.55f );
		var rake = new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( 18f ) );
		var grip = new Node3D { Name = "Grip", Position = new Vector3( -0.6f, 0f, -4.0f ), Basis = rake };
		gun.AddChild( grip );
		Block( grip, Vector3.Zero, new Vector3( 3.0f, 2.7f, 7.8f ), body, 0f, 0.9f );
		for ( var i = 0; i < 3; i++ ) Block( grip, new Vector3( 1.45f, 0f, 1.2f - i * 1.75f ), new Vector3( 0.5f, 2.3f, 0.8f ), trim, 0f, 0.22f );
		Block( grip, new Vector3( -0.25f, 0f, -3.9f ), new Vector3( 3.6f, 3.0f, 0.9f ), trim, 0f, 0.35f );   // flared base
		Block( grip, new Vector3( -1.55f, 0f, 0.4f ), new Vector3( 0.35f, 2.0f, 5.2f ), trim, 0f, 0.15f );   // back strap
		// The trigger and its guard, in front of the grip.
		Block( gun, new Vector3( 2.0f, 0f, -1.4f ), new Vector3( 0.45f, 0.7f, 1.6f ), trim, -14f, 0.2f );
		StrutOn( gun, new Vector3( 1.0f, 0f, -2.7f ), new Vector3( 3.6f, 0f, -2.7f ), 0.28f, trim, 10 );
		StrutOn( gun, new Vector3( 3.6f, 0f, -2.7f ), new Vector3( 3.9f, 0f, -0.3f ), 0.28f, trim, 10 );
	}

	/// <summary> A rounded box mesh (inches), edges rounded by `r`. </summary>
	public static ArrayMesh RoundBox( Vector3 size, float r )
	{
		var h = size * 0.5f;
		r = MathF.Max( 0f, MathF.Min( r, MathF.Min( MathF.Min( h.X, h.Y ), h.Z ) * 0.98f ) );
		var key = (size, MathF.Round( r, 3 ));
		if ( roundBoxes.TryGetValue( key, out var cached ) ) return cached;
		float[] Axis( float half )
		{
			const int n = 3;
			var list = new List<float>();
			for ( var k = 0; k <= n; k++ ) list.Add( -(half - r) - r * MathF.Cos( k * MathF.PI * 0.5f / n ) );
			for ( var k = 0; k <= n; k++ ) list.Add( (half - r) + r * MathF.Sin( k * MathF.PI * 0.5f / n ) );
			return list.ToArray();
		}
		var ax = new[] { Axis( h.X ), Axis( h.Y ), Axis( h.Z ) };
		var inner = new Vector3( h.X - r, h.Y - r, h.Z - r );
		var st = new SurfaceTool();
		st.Begin( Mesh.PrimitiveType.Triangles );
		(Vector3 P, Vector3 N) Place( Vector3 v )
		{
			var c = new Vector3( Math.Clamp( v.X, -inner.X, inner.X ), Math.Clamp( v.Y, -inner.Y, inner.Y ), Math.Clamp( v.Z, -inner.Z, inner.Z ) );
			var d = v - c;
			var n = d.Length() > 1e-6f ? d / d.Length() : Vector3.Up;
			return (r > 1e-5f ? c + n * r : v, n);
		}
		for ( var axis = 0; axis < 3; axis++ )
			for ( var sign = -1; sign <= 1; sign += 2 )
			{
				int ua = (axis + 1) % 3, va = (axis + 2) % 3;
				var face = Vector3.Zero;
				face[axis] = sign;
				var us = ax[ua];
				var vs = ax[va];
				for ( var i = 0; i < us.Length - 1; i++ )
					for ( var j = 0; j < vs.Length - 1; j++ )
					{
						Vector3 At( int a, int b ) { var v = Vector3.Zero; v[axis] = sign * h[axis]; v[ua] = us[a]; v[va] = vs[b]; return v; }
						var q = new[] { Place( At( i, j ) ), Place( At( i + 1, j ) ), Place( At( i + 1, j + 1 ) ), Place( At( i, j + 1 ) ) };
						Tri( st, q[0], q[1], q[2], face );
						Tri( st, q[0], q[2], q[3], face );
					}
			}
		var mesh = st.Commit();
		roundBoxes[key] = mesh;
		return mesh;
	}

	/// <summary> A cylinder along +Y (like CylinderMesh), radius r0 at the bottom and r1 at the top, rims rounded. </summary>
	public static ArrayMesh Rimmed( float r0, float r1, float length, int sides )
	{
		var key = (MathF.Round( r0, 3 ), MathF.Round( r1, 3 ), MathF.Round( length, 3 ), sides);
		if ( rimmed.TryGetValue( key, out var cached ) ) return cached;
		var half = length * 0.5f;
		var e = MathF.Min( MathF.Min( MathF.Min( r0, r1 ) * 0.22f, length * 0.2f ), 0.35f );
		var slope = new Vector2( half * 2f, -(r1 - r0) ).Normalized();   // side normal in (radius, y)
		var profile = new List<(float R, float Y, Vector2 N)> { (0f, -half, new Vector2( 0f, -1f )), (r0 - e, -half, new Vector2( 0f, -1f )) };
		for ( var k = 1; k <= 3; k++ )
		{
			var a = k / 3f * MathF.PI * 0.5f;
			var n = new Vector2( MathF.Sin( a ), -MathF.Cos( a ) ).Lerp( slope, k / 3f * 0.0f ).Normalized();
			profile.Add( (r0 - e + e * MathF.Sin( a ), -half + e - e * MathF.Cos( a ), n) );
		}
		profile.Add( (r0, -half + e, slope) );
		profile.Add( (r1, half - e, slope) );
		for ( var k = 0; k <= 3; k++ )
		{
			var a = k / 3f * MathF.PI * 0.5f;
			profile.Add( (r1 - e + e * MathF.Cos( a ), half - e + e * MathF.Sin( a ), new Vector2( MathF.Cos( a ), MathF.Sin( a ) )) );
		}
		profile.Add( (r1 - e, half, new Vector2( 0f, 1f )) );
		profile.Add( (0f, half, new Vector2( 0f, 1f )) );
		var st = new SurfaceTool();
		st.Begin( Mesh.PrimitiveType.Triangles );
		(Vector3 P, Vector3 N) Ring( int p, int s )
		{
			var a = s * MathF.Tau / sides;
			var (c, sn) = (MathF.Cos( a ), MathF.Sin( a ));
			var (rr, y, n) = profile[p];
			return (new Vector3( rr * c, y, rr * sn ), new Vector3( n.X * c, n.Y, n.X * sn ).Normalized());
		}
		for ( var p = 0; p < profile.Count - 1; p++ )
			for ( var s = 0; s < sides; s++ )
			{
				var a = Ring( p, s ); var b = Ring( p, s + 1 ); var c = Ring( p + 1, s + 1 ); var d = Ring( p + 1, s );
				var mid = (a.P + b.P + c.P + d.P) * 0.25f;
				var outward = (a.N + b.N + c.N + d.N).Normalized();
				if ( (a.P - b.P).LengthSquared() > 1e-10f ) Tri( st, a, b, c, outward );
				if ( (c.P - d.P).LengthSquared() > 1e-10f ) Tri( st, a, c, d, outward );
			}
		var mesh = st.Commit();
		rimmed[key] = mesh;
		return mesh;
	}

	/// <summary>
	/// A sculpted body along the barrel (+X): rounded-square sections (superellipse, `p` 2 round, higher boxier) at
	/// each station (X, half width, half height, centre height), eased between them, the ends closed. The bold shapes
	/// of the weapon redesign (bulging bodies, tapering snouts, flared mouths) are built from these.
	/// </summary>
	public static MeshInstance3D Hull( Node3D parent, (float X, float W, float H, float Z)[] stations, Material material, float p = 3f, int segs = 32, string name = "Hull" )
	{
		// Ease between stations: four rings per span on a smoothstep, so the profile flows instead of kinking.
		var rings = new List<(float X, float W, float H, float Z)>();
		for ( var s = 0; s + 1 < stations.Length; s++ )
			for ( var k = 0; k < 4; k++ )
			{
				var t = k / 4f;
				var e = t * t * (3f - 2f * t);
				var (a, b) = (stations[s], stations[s + 1]);
				rings.Add( (a.X + (b.X - a.X) * t, a.W + (b.W - a.W) * e, a.H + (b.H - a.H) * e, a.Z + (b.Z - a.Z) * e) );
			}
		rings.Add( stations[^1] );
		var n = rings.Count;
		var pts = new Vector3[n, segs];
		for ( var i = 0; i < n; i++ )
			for ( var k = 0; k < segs; k++ )
			{
				var a = k * MathF.Tau / segs;
				float c = MathF.Cos( a ), s = MathF.Sin( a );
				var y = MathF.CopySign( MathF.Pow( MathF.Abs( c ), 2f / p ), c ) * rings[i].W;
				var z = MathF.CopySign( MathF.Pow( MathF.Abs( s ), 2f / p ), s ) * rings[i].H;
				pts[i, k] = new Vector3( rings[i].X, y, rings[i].Z + z );
			}
		var st = new SurfaceTool();
		st.Begin( Mesh.PrimitiveType.Triangles );
		(Vector3 P, Vector3 N) V( int i, int k )
		{
			k = (k + segs) % segs;
			var around = pts[i, (k + 1) % segs] - pts[i, (k - 1 + segs) % segs];
			var along = pts[Math.Min( i + 1, n - 1 ), k] - pts[Math.Max( i - 1, 0 ), k];
			var nrm = around.Cross( along ).Normalized();
			var mid = new Vector3( pts[i, k].X, 0f, rings[i].Z );
			if ( nrm.Dot( pts[i, k] - mid ) < 0f ) nrm = -nrm;
			return (pts[i, k], nrm);
		}
		for ( var i = 0; i + 1 < n; i++ )
			for ( var k = 0; k < segs; k++ )
			{
				var q = new[] { V( i, k ), V( i, k + 1 ), V( i + 1, k + 1 ), V( i + 1, k ) };
				var outward = q[0].N + q[2].N;
				Tri( st, q[0], q[1], q[2], outward );
				Tri( st, q[0], q[2], q[3], outward );
			}
		foreach ( var (i, dir) in new[] { (0, -1f), (n - 1, 1f) } )
		{
			var nrm = new Vector3( dir, 0f, 0f );
			var centre = (new Vector3( rings[i].X, 0f, rings[i].Z ), nrm);
			for ( var k = 0; k < segs; k++ ) Tri( st, centre, (pts[i, k], nrm), (pts[i, (k + 1) % segs], nrm), nrm );
		}
		return Part( parent, st.Commit(), material, Vector3.Zero, null, name );
	}

	/// <summary> One triangle, wound clockwise seen from outside (Godot's front faces). </summary>
	static void Tri( SurfaceTool st, (Vector3 P, Vector3 N) a, (Vector3 P, Vector3 N) b, (Vector3 P, Vector3 N) c, Vector3 outward )
	{
		if ( (b.P - a.P).Cross( c.P - a.P ).Dot( outward ) > 0f ) (b, c) = (c, b);
		st.SetNormal( a.N ); st.AddVertex( a.P );
		st.SetNormal( b.N ); st.AddVertex( b.P );
		st.SetNormal( c.N ); st.AddVertex( c.P );
	}

	/// <summary> A turn taking +Y onto a direction (safe for straight down too). </summary>
	public static Basis Along( Vector3 dir ) => dir.Dot( Vector3.Up ) < -0.999f ? new Basis( Vector3.Right, MathF.PI ) : new Basis( new Quaternion( Vector3.Up, dir ) );

	/// <summary> A rope (or vein, or line) drawn as a thin cylinder, laid between two points each frame. </summary>
	public static MeshInstance3D Line( Node parent, Material material, float radius )
	{
		var mi = new MeshInstance3D
		{
			Name = "Line", Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = 1f, RadialSegments = 6, Rings = 1 },
			MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true,
		};
		parent.AddChild( mi );
		return mi;
	}

	public static void Lay( MeshInstance3D line, Vector3 from, Vector3 to )
	{
		var axis = to - from;
		var length = axis.Length();
		if ( length < 1e-4f ) { line.Visible = false; return; }
		line.Visible = true;
		var turn = Along( axis / length ) * Basis.FromScale( new Vector3( 1f, length, 1f ) );
		line.GlobalTransform = new Transform3D( turn, (from + to) * 0.5f );
	}
}
