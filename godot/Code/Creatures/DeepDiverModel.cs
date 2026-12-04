using Godot;

/// <summary>
/// The Deep Diver's finer modelled pieces (the model pass, user's ask: polished and professional, same design): lofted lead
/// boots with a brass toe cap, straps and buckles; stitching; the corselet's bevelled rim, collar gasket and rivets. Built with <see cref="DiverKit"/>.
/// </summary>
public partial class DeepDiver
{
	StandardMaterial3D stitchMat;

	/// <summary> Boot space: the loft's +Y runs forward (toward the toe), its ring depth is height. </summary>
	static readonly Basis Forwards = new( new Vector3( 1f, 0f, 0f ), new Vector3( 0f, 0f, -1f ), new Vector3( 0f, 1f, 0f ) );

	void BuildBoot( Node3D boot, float x, Material lead, Material leather, Material brass, Material brassClean )
	{
		// The leather upper: a heel, an instep, a toe box, closed round at both ends.
		var upper = DiverKit.Cached( "boot upper", () =>
		{
			var rings = new List<DiverKit.Ring>
			{
				new( -1.3f, 0.93f, 0.74f, 0.56f, 2.7f ), new( -0.9f, 1.0f, 0.84f, 0.6f, 2.7f ), new( -0.3f, 1.03f, 0.84f, 0.56f, 2.7f ),
				new( 0.35f, 1.06f, 0.68f, 0.42f, 2.6f ), new( 0.95f, 1.04f, 0.53f, 0.32f, 2.5f ), new( 1.45f, 0.92f, 0.43f, 0.26f, 2.4f ),
			};
			DiverKit.Dome( rings, rings[0], 0.3f, true );
			DiverKit.Dome( rings, rings[^1], 0.42f, false );
			return DiverKit.Loft( rings, 32 );
		} );
		Put( boot, upper, leather, "Upper", Forwards );
		// The ankle, up into the gaiter.
		DiverKit.Band( boot, new Vector3( 0f, 0.7f, 0.1f ), new Vector3( 0f, 1.45f, 0.1f ), 1.0f, 0.97f, leather, "Ankle", 0.15f );
		// A brass toe cap over the toe box, its back edge a rolled lip with rivets.
		var cap = DiverKit.Cached( "boot toe cap", () =>
		{
			var rings = new List<DiverKit.Ring> { new( 0.45f, 1.0f, 0.62f, 0.38f, 2.6f ), new( 0.52f, 1.12f, 0.73f, 0.4f, 2.6f ), new( 0.95f, 1.11f, 0.6f, 0.32f, 2.5f ), new( 1.45f, 0.99f, 0.5f, 0.26f, 2.4f ) };
			DiverKit.Dome( rings, rings[^1], 0.48f, false );
			return DiverKit.Loft( rings, 32 );
		} );
		Put( boot, cap, brass, "Toe Cap", Forwards );
		for ( var k = 0; k < 7; k++ )
		{
			var a = MathX.Lerp( -1.15f, 1.15f, k / 6f );
			var o = new Vector3( MathF.Sin( a ) * 1.12f, 0.4f + MathF.Cos( a ) * 0.72f, -0.6f );
			DiverKit.Rivet( boot, o, new Vector3( MathF.Sin( a ), MathF.Cos( a ), -0.4f ), 0.075f, brassClean );
		}
		// The lead sole: a thick slab with rounded edges, wider than the boot so it reads heavy, and a heel weight.
		var sole = DiverKit.Cached( "boot sole", () => DiverKit.Loft( new List<DiverKit.Ring>
		{
			new( -0.62f, 1.12f, 1.88f, -0.22f, 4f ), new( -0.56f, 1.24f, 2.0f, -0.22f, 4f ), new( -0.18f, 1.27f, 2.03f, -0.22f, 4f ),
			new( -0.08f, 1.18f, 1.94f, -0.22f, 4f ), new( -0.04f, 1.05f, 1.8f, -0.22f, 4f ),
		}, 40 ) );
		SmoothKit.Put( boot, sole, lead, "Sole" );
		var heel = DiverKit.Cached( "boot heel", () => DiverKit.BandMesh( 1.1f, 0.62f, 0.62f, 0.18f, 3.4f, 24 ) );
		var hw = SmoothKit.Put( boot, heel, lead, "Heel Weight" );
		hw.Transform = new Transform3D( Basis.FromScale( new Vector3( 1.4f, 1f, 0.95f ) ), new Vector3( 0f, -0.1f, 1.25f ) );
		// Sole bolts round the rim.
		for ( var k = 0; k < 10; k++ )
		{
			var a = k / 10f * MathF.Tau + 0.31f;
			float S( float v ) => MathF.Sign( v ) * MathF.Pow( MathF.Abs( v ), 0.5f );
			var o = new Vector3( S( MathF.Sin( a ) ) * 1.27f, -0.36f, -0.22f - S( MathF.Cos( a ) ) * 2.03f );
			DiverKit.Rivet( boot, o, new Vector3( MathF.Sin( a ), 0f, -MathF.Cos( a ) ), 0.09f, brassClean, "Sole Bolt" );
		}
		// A strap over the instep with a brass buckle on the outside.
		var strap = DiverKit.Cached( "boot strap", () =>
		{
			var rings = new List<DiverKit.Ring>();
			foreach ( var (y, g) in new[] { (-0.2f, 0f), (-0.17f, 1f), (0.17f, 1f), (0.2f, 0f) } )
				rings.Add( new DiverKit.Ring( y, 1.0f + 0.08f * g + 0.02f, 0.72f + 0.08f * g + 0.02f, 0.47f, 2.7f ) );
			return DiverKit.Loft( rings, 32 );
		} );
		Put( boot, strap, leather, "Strap", Forwards, new Vector3( 0f, 0f, 0.05f ) );
		var buckle = SmoothKit.Put( boot, DiverKit.Cached( "buckle", () => DiverKit.BandMesh( 0.14f, 0.3f, 0.3f, 0.05f, 4f, 16 ) ), brassClean, "Buckle" );
		buckle.Transform = new Transform3D( new Basis( Vector3.Forward, x * MathF.PI / 2f ).Scaled( new Vector3( 1f, 1f, 1.25f ) ), new Vector3( x * 1.08f, 0.55f, -0.05f ) );
	}

	static MeshInstance3D Put( Node3D on, Mesh mesh, Material material, string name, Basis turn, Vector3? at = null )
	{
		var m = SmoothKit.Put( on, mesh, material, name );
		m.Transform = new Transform3D( turn, at ?? Vector3.Zero );
		return m;
	}

	/// <summary> A ring of short dark stitches round the edge of a patch on an ellipsoid (centre, half sizes, which way it faces). </summary>
	static void Stitches( Node3D on, Vector3 centre, Vector3 half, Vector3 facing, float edge, int count, Material thread )
	{
		var f = facing.Normalized();
		var u = f.Cross( Vector3.Up ).LengthSquared() > 0.01f ? f.Cross( Vector3.Up ).Normalized() : f.Cross( Vector3.Right ).Normalized();
		var v = f.Cross( u );
		var sinT = MathF.Sqrt( MathF.Max( 0f, 1f - edge * edge ) );
		Vector3 At( float a ) { var d = (f * edge + (u * MathF.Cos( a ) + v * MathF.Sin( a )) * sinT).Normalized(); return centre + d * half * 1.01f; }
		for ( var k = 0; k < count; k++ )
		{
			var a = k / (float)count * MathF.Tau;
			var p = At( a );
			var along = (At( a + 0.12f ) - At( a - 0.12f )).Normalized();
			var outward = ((p - centre) / (half * half)).Normalized();
			var side = along.Cross( outward ).Normalized();
			SmoothKit.Ball( on, p, new Vector3( 0.07f, 0.24f, 0.07f ), thread, new Basis( side, along, outward ), "Stitch" );
		}
	}

	/// <summary> A ring band with rounded edges and an elliptical plan (rim, gasket), from y0 up to y1. </summary>
	static ArrayMesh RimMesh( float y0, float y1, float rx, float rz, float bevel, float bulge = 0f, float p = 2.2f )
	{
		var rings = new List<DiverKit.Ring>();
		for ( var j = 0; j <= 3; j++ ) { var th = j / 3f * MathF.PI / 2f; var d = bevel * (1f - MathF.Sin( th )); rings.Add( new( y0 + bevel * (1f - MathF.Cos( th )), rx - d, rz - d, 0f, p ) ); }
		rings.Add( new( (y0 + y1) * 0.5f, rx + bulge, rz + bulge, 0f, p ) );
		for ( var j = 0; j <= 3; j++ ) { var th = j / 3f * MathF.PI / 2f; var d = bevel * (1f - MathF.Cos( th )); rings.Add( new( y1 - bevel + bevel * MathF.Sin( th ), rx - d, rz - d, 0f, p ) ); }
		return DiverKit.Loft( rings, 48 );
	}

	/// <summary>
	/// The corselet: a brass shoulder yoke sloping from the neck ring out over the shoulders, a thick bevelled rim, the rubber
	/// gasket of the suit's collar squeezed out under it, rivets round the rim and the slope, a threaded neck ring.
	/// </summary>
	void BuildCorselet( Material brass, Material brassClean, Material rubber )
	{
		var yoke = DiverKit.Cached( "corselet", () => DiverKit.Loft( new List<DiverKit.Ring>
		{
			new( 1.95f, 3.5f, 2.92f, 0f, 2.25f ), new( 2.2f, 3.72f, 3.12f, 0f, 2.25f ), new( 2.5f, 3.68f, 3.08f, 0f, 2.25f ),
			new( 2.8f, 3.42f, 2.86f, 0f, 2.2f ), new( 3.08f, 3.0f, 2.52f, 0f, 2.15f ), new( 3.3f, 2.58f, 2.22f, 0f, 2.1f ), new( 3.45f, 2.3f, 2.02f, 0f, 2.05f ),
		}, 48 ) );
		SmoothKit.Put( chest, yoke, brass, "Corselet" );
		SmoothKit.Put( chest, DiverKit.Cached( "corselet rim", () => RimMesh( 1.92f, 2.42f, 3.86f, 3.26f, 0.13f, 0.02f ) ), brassClean, "Corselet Rim" );
		SmoothKit.Put( chest, DiverKit.Cached( "corselet gasket", () => RimMesh( 1.72f, 2.0f, 3.66f, 3.06f, 0.12f, 0.06f ) ), canvasDarkMat, "Gasket" );
		// (No wing nuts: cut earlier on the user's ask, less clutter. Low rivets keep the brass from reading plain.)
		for ( var k = 0; k < 16; k++ )
		{
			var a = (k + 0.5f) / 16f * MathF.Tau;
			var o = new Vector3( MathF.Sin( a ), 0f, -MathF.Cos( a ) );
			DiverKit.Rivet( chest, new Vector3( o.X * 3.86f, 2.17f, o.Z * 3.26f ), o, 0.11f, brassClean );
		}
		for ( var k = 0; k < 24; k++ )
		{
			var a = k / 24f * MathF.Tau;
			var o = new Vector3( MathF.Sin( a ), 0f, -MathF.Cos( a ) );
			DiverKit.Rivet( chest, new Vector3( o.X * 3.03f, 3.08f, o.Z * 2.55f ), (o + Vector3.Up * 1.1f).Normalized(), 0.1f, brassClean );
		}
		// The neck ring the helmet screws onto: a collar with two thread ridges.
		DiverKit.Band( chest, new Vector3( 0f, 3.3f, 0f ), new Vector3( 0f, 3.92f, 0f ), 2.32f, 2.26f, brassClean, "Neck Ring", 0.1f );
		foreach ( var y in new[] { 3.5f, 3.7f } ) DiverKit.Band( chest, new Vector3( 0f, y, 0f ), new Vector3( 0f, y + 0.08f, 0f ), 2.36f, 2.36f, brassClean, "Thread", 0.035f );
	}
}
