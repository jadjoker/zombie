using Godot;

/// <summary>
/// Smooth, bevelled shapes for the Deep Diver's model pass (made to read as a finished costume, not stacked primitives):
/// superellipse lofts with exact normals and no seam line, bevelled bands for every ring and strap, baggy canvas sleeves
/// that bunch into folds, ribbed hoses swept along a curve, domed rivets. Meshes are shared by their shape.
/// Every loft runs along +Y; a ring is (height, half width, half depth, its centre's offset along -Z, squareness: 2 is an
/// ellipse, 4 a rounded square).
/// </summary>
public static class DiverKit
{
	public readonly record struct Ring( float Y, float Rx, float Rz, float Z = 0f, float P = 2f );

	static Vector3 RingAt( Ring r, float a )
	{
		float S( float v ) => MathF.Sign( v ) * MathF.Pow( MathF.Abs( v ), 2f / r.P );
		return new Vector3( S( MathF.Sin( a ) ) * r.Rx, r.Y, r.Z - S( MathF.Cos( a ) ) * r.Rz );
	}

	/// <summary> Indices for a triangle, ordered so its front (Godot's clockwise) faces `outward`. </summary>
	static void Tri( List<int> idx, List<Vector3> v, int a, int b, int c, Vector3 outward )
	{
		var n = (v[b] - v[a]).Cross( v[c] - v[a] );
		if ( n.Dot( outward ) > 0f ) { idx.Add( a ); idx.Add( c ); idx.Add( b ); }
		else { idx.Add( a ); idx.Add( b ); idx.Add( c ); }
	}

	static ArrayMesh Commit( List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> idx )
	{
		var arrays = new Godot.Collections.Array();
		arrays.Resize( (int)Mesh.ArrayType.Max );
		arrays[(int)Mesh.ArrayType.Vertex] = v.ToArray();
		arrays[(int)Mesh.ArrayType.Normal] = n.ToArray();
		arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
		arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays( Mesh.PrimitiveType.Triangles, arrays );
		return mesh;
	}

	/// <summary> A closed smooth loft through rings (rising in Y). Ends are capped flat unless they close to a point. </summary>
	public static ArrayMesh Loft( IReadOnlyList<Ring> rings, int sides = 32 )
	{
		var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var idx = new List<int>();
		var grid = new Vector3[rings.Count, sides];
		for ( var r = 0; r < rings.Count; r++ )
			for ( var k = 0; k < sides; k++ ) grid[r, k] = RingAt( rings[r], k / (float)sides * MathF.Tau );
		for ( var r = 0; r < rings.Count; r++ )
			for ( var k = 0; k < sides; k++ )
			{
				var round = grid[r, (k + 1) % sides] - grid[r, (k + sides - 1) % sides];
				var along = grid[Math.Min( r + 1, rings.Count - 1 ), k] - grid[Math.Max( r - 1, 0 ), k];
				var centre = new Vector3( 0f, rings[r].Y, rings[r].Z );
				var nrm = along.Cross( round );
				if ( nrm.LengthSquared() < 1e-12f ) nrm = grid[r, k] - centre;
				if ( nrm.Dot( grid[r, k] - centre ) < 0f && (grid[r, k] - centre).LengthSquared() > 1e-8f ) nrm = -nrm;
				// A ring closed to a point: its normal is the way the loft ends.
				if ( rings[r].Rx < 1e-4f && rings[r].Rz < 1e-4f ) nrm = r == 0 ? Vector3.Down : Vector3.Up;
				v.Add( grid[r, k] ); n.Add( nrm.Normalized() ); uv.Add( new Vector2( k / (float)sides, r / (float)(rings.Count - 1) ) );
			}
		int I( int r, int k ) => r * sides + (k % sides);
		for ( var r = 0; r < rings.Count - 1; r++ )
			for ( var k = 0; k < sides; k++ )
			{
				var outward = (n[I( r, k )] + n[I( r + 1, k + 1 )]);
				Tri( idx, v, I( r, k ), I( r, k + 1 ), I( r + 1, k ), outward );
				Tri( idx, v, I( r, k + 1 ), I( r + 1, k + 1 ), I( r + 1, k ), outward );
			}
		foreach ( var (r, dir) in new[] { (0, Vector3.Down), (rings.Count - 1, Vector3.Up) } )
		{
			if ( rings[r].Rx < 1e-4f && rings[r].Rz < 1e-4f ) continue;
			var c = v.Count;
			v.Add( new Vector3( 0f, rings[r].Y, rings[r].Z ) ); n.Add( dir ); uv.Add( new Vector2( 0.5f, r == 0 ? 0f : 1f ) );
			for ( var k = 0; k < sides; k++ ) { v.Add( grid[r, k] ); n.Add( dir ); uv.Add( new Vector2( k / (float)sides, r == 0 ? 0f : 1f ) ); }
			for ( var k = 0; k < sides; k++ ) Tri( idx, v, c, c + 1 + k, c + 1 + (k + 1) % sides, dir );
		}
		return Commit( v, n, uv, idx );
	}

	/// <summary> Adds a rounded end to a ring list: `steps` rings closing over `depth` (down at the start, up at the end). </summary>
	public static void Dome( List<Ring> rings, Ring edge, float depth, bool atStart, int steps = 5 )
	{
		var made = new List<Ring>();
		for ( var j = steps; j >= 1; j-- )
		{
			var th = j / (float)steps * MathF.PI / 2f;
			var s = MathF.Cos( th );
			made.Add( edge with { Y = edge.Y + (atStart ? -1f : 1f) * depth * MathF.Sin( th ), Rx = edge.Rx * s, Rz = edge.Rz * s } );
		}
		if ( atStart ) rings.InsertRange( 0, made );
		else { made.Reverse(); rings.AddRange( made ); }
	}

	/// <summary> A band (ring, strap, collar) from 0 to `length` along +Y with its edges rounded over by `bevel`. </summary>
	public static ArrayMesh BandMesh( float length, float r0, float r1, float bevel, float p = 2f, int sides = 32 )
	{
		bevel = MathF.Min( bevel, length * 0.45f );
		var rings = new List<Ring>();
		for ( var j = 0; j <= 3; j++ )
		{
			var th = j / 3f * MathF.PI / 2f;
			rings.Add( new Ring( bevel * (1f - MathF.Cos( th )), r0 - bevel * (1f - MathF.Sin( th )), r0 - bevel * (1f - MathF.Sin( th )), 0f, p ) );
		}
		for ( var j = 0; j <= 3; j++ )
		{
			var th = j / 3f * MathF.PI / 2f;
			rings.Add( new Ring( length - bevel + bevel * MathF.Sin( th ), r1 - bevel * (1f - MathF.Cos( th )), r1 - bevel * (1f - MathF.Cos( th )), 0f, p ) );
		}
		return Loft( rings, sides );
	}

	public static ArrayMesh Cached( string key, Func<ArrayMesh> make ) => SmoothKit.Cached( "diverkit " + key, make );

	/// <summary> Puts a +Y mesh from one point to another (scaled by nothing: the mesh is built at its length). </summary>
	public static MeshInstance3D Along( Node3D parent, Mesh mesh, Vector3 from, Vector3 to, Material material, string name, float spin = 0f )
	{
		var axis = to - from;
		var length = axis.Length();
		var turn = length > 1e-5f ? new Basis( new Quaternion( Vector3.Up, axis / length ) ) : Basis.Identity;
		var m = SmoothKit.Put( parent, mesh, material, name );
		m.Transform = new Transform3D( turn * new Basis( Vector3.Up, spin ), from );
		return m;
	}

	/// <summary> A bevelled band from one point to another. </summary>
	public static MeshInstance3D Band( Node3D parent, Vector3 from, Vector3 to, float r0, float r1, Material material, string name = "Band", float bevel = -1f )
	{
		var length = (to - from).Length();
		var b = bevel < 0f ? MathF.Min( length * 0.3f, MathF.Min( r0, r1 ) * 0.25f ) : bevel;
		return Along( parent, Cached( $"band {length:F3} {r0:F3} {r1:F3} {b:F3}", () => BandMesh( length, r0, r1, b ) ), from, to, material, name );
	}

	/// <summary>
	/// A baggy canvas sleeve along +Y: it tapers from r0 to r1, bunches into `folds` soft rolls with pinches between, sags a
	/// little forward, and is domed shut at both ends (they sink into the joint balls). `seed` varies the folds.
	/// </summary>
	public static ArrayMesh SleeveMesh( float length, float r0, float r1, int folds, int seed )
	{
		var rings = new List<Ring>();
		const int Steps = 26;
		float H( int i ) { var x = MathF.Sin( (seed * 12.9898f + i * 78.233f) ) * 43758.5453f; return x - MathF.Floor( x ); }
		for ( var i = 0; i <= Steps; i++ )
		{
			var t = i / (float)Steps;
			var r = MathX.Lerp( r0, r1, t );
			// Rolls: soft bulges, sharper pinches, each a little different; none right at the ends.
			var phase = t * folds + H( 1 ) * 0.4f;
			var roll = 0.5f - 0.5f * MathF.Cos( phase * MathF.Tau );
			var pinch = MathF.Pow( 1f - roll, 6f );
			var vary = 0.75f + 0.5f * H( 2 + (int)phase );
			var ends = MathX.Clamp( MathF.Min( t, 1f - t ) * 6f, 0f, 1f );
			r *= 1f + (roll * 0.035f * vary - pinch * 0.035f) * ends;
			var sag = MathF.Sin( t * MathF.PI ) * length * 0.025f;
			rings.Add( new Ring( t * length, r * (1f + 0.012f * MathF.Sin( phase * 2.1f + seed )), r * 0.95f, sag, 2.1f ) );
		}
		Dome( rings, rings[0], r0 * 0.55f, true );
		Dome( rings, rings[^1], r1 * 0.55f, false );
		return Loft( rings, 30 );
	}

	/// <summary> A smooth round tube swept through points, its radius swelling into a rib every `ribEvery` (0: no ribs). </summary>
	public static ArrayMesh SweepMesh( IReadOnlyList<Vector3> path, float radius, float ribEvery, float ribDepth, int sides = 16 )
	{
		// Resample evenly, finely enough for the ribs.
		var total = 0f;
		for ( var i = 1; i < path.Count; i++ ) total += (path[i] - path[i - 1]).Length();
		var count = Math.Max( 8, (int)(total / (ribEvery > 0f ? ribEvery / 6f : radius * 0.8f)) );
		var pts = new List<Vector3>();
		for ( var j = 0; j <= count; j++ )
		{
			var want = j / (float)count * total;
			var walked = 0f;
			for ( var i = 1; i < path.Count; i++ )
			{
				var seg = (path[i] - path[i - 1]).Length();
				if ( walked + seg >= want || i == path.Count - 1 ) { pts.Add( path[i - 1].Lerp( path[i], seg < 1e-6f ? 0f : MathX.Clamp( (want - walked) / seg, 0f, 1f ) ) ); break; }
				walked += seg;
			}
		}
		var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var idx = new List<int>();
		var t0 = (pts[1] - pts[0]).Normalized();
		var side = t0.Cross( MathF.Abs( t0.Y ) < 0.9f ? Vector3.Up : Vector3.Right ).Normalized();
		for ( var j = 0; j < pts.Count; j++ )
		{
			var tan = (pts[Math.Min( j + 1, pts.Count - 1 )] - pts[Math.Max( j - 1, 0 )]).Normalized();
			side = (side - tan * side.Dot( tan )).Normalized();   // carried along without twisting
			var up = tan.Cross( side );
			var s = j / (float)(pts.Count - 1) * total;
			var r = radius;
			if ( ribEvery > 0f ) { var c = 0.5f + 0.5f * MathF.Cos( s / ribEvery * MathF.Tau ); r *= 1f + ribDepth * MathF.Pow( c, 3f ); }
			for ( var k = 0; k < sides; k++ )
			{
				var a = k / (float)sides * MathF.Tau;
				var dir = side * MathF.Cos( a ) + up * MathF.Sin( a );
				v.Add( pts[j] + dir * r ); n.Add( dir ); uv.Add( new Vector2( k / (float)sides, s / total ) );
			}
		}
		for ( var j = 0; j < pts.Count - 1; j++ )
			for ( var k = 0; k < sides; k++ )
			{
				int A = j * sides + k, B = j * sides + (k + 1) % sides, C = (j + 1) * sides + k, D = (j + 1) * sides + (k + 1) % sides;
				Tri( idx, v, A, B, C, n[A] + n[D] );
				Tri( idx, v, B, D, C, n[A] + n[D] );
			}
		return Commit( v, n, uv, idx );
	}

	/// <summary> A low domed rivet head sitting on a surface (its base at `at`, rising along `normal`). </summary>
	public static MeshInstance3D Rivet( Node3D parent, Vector3 at, Vector3 normal, float r, Material material, string name = "Rivet" )
	{
		var mesh = Cached( "rivet", () =>
		{
			var rings = new List<Ring> { new( -0.3f, 1f, 1f ), new( 0f, 1f, 1f ) };
			for ( var j = 1; j <= 4; j++ ) { var th = j / 4f * MathF.PI / 2f; rings.Add( new Ring( MathF.Sin( th ) * 0.55f, MathF.Cos( th ) + 0.0001f, MathF.Cos( th ) + 0.0001f ) ); }
			return Loft( rings, 14 );
		} );
		var m = SmoothKit.Put( parent, mesh, material, name );
		m.Transform = new Transform3D( new Basis( new Quaternion( Vector3.Up, normal.Normalized() ) ).Scaled( Vector3.One * r ), at );
		return m;
	}
}
