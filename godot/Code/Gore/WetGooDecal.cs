using Godot;

/// <summary>
/// The goo puddles left on the ground and walls, drawn to match the goo on the visor (<see cref="LensGoo"/>, user's ask
/// 12/3): the same lobed, ragged splat with a thick heart off to one side, specks thrown round it and runs streaking out
/// of it (outwards: on the ground there is no down to drip to). Made in code at load from the same height field the visor
/// shader uses: the albedo is see-through where the goo is thin and thicker in the heart with a dark meniscus at the edge,
/// the normal map gives it its wet bumps and the ORM map makes it glossy (low roughness), so it catches the light.
/// </summary>
public static class WetGooDecal
{
	public const int Variants = 6;
	const int N = 160;

	public static (Texture2D Albedo, Texture2D Normal, Texture2D Orm)[] Make()
	{
		var all = new (Texture2D, Texture2D, Texture2D)[Variants];
		for ( var v = 0; v < Variants; v++ ) all[v] = MakeOne( 1.37f + v * 2.91f );
		return all;
	}

	static float H1( float n ) { var x = MathF.Sin( n ) * 43758.5453f; return x - MathF.Floor( x ); }
	static float Dome( Vector2 d, float r ) => MathF.Max( 0f, 1f - d.Dot( d ) / (r * r) );
	static float Lobes( float a, float s ) =>
		1f + 0.17f * MathF.Sin( 3f * a + s * 6.1f ) + 0.11f * MathF.Sin( 5f * a + s * 11.7f ) + 0.07f * MathF.Sin( 8f * a + s * 3.3f ) + 0.05f * MathF.Sin( 13f * a + s * 17f );

	/// <summary> How thick the goo is at <paramref name="d"/> (pixels from the middle), as the visor shader works it out. </summary>
	static float Height( Vector2 d, float r, float s )
	{
		var m = Dome( d, r * Lobes( MathF.Atan2( d.Y, d.X + 0.0001f ), s ) );
		m += 0.6f * Dome( d - new Vector2( H1( s + 1f ) - 0.5f, H1( s + 2f ) - 0.5f ) * r * 0.5f, r * 0.55f );
		for ( var k = 0; k < 5; k++ )
		{
			var an = H1( s * 3f + k ) * MathF.Tau;
			var c = new Vector2( MathF.Cos( an ), MathF.Sin( an ) ) * r * (1.1f + 0.7f * H1( s * 5f + k ));
			m += Dome( d - c, r * (0.06f + 0.1f * H1( s * 9f + k )) );
		}
		// Runs: a thinning streak out of the splat ending in a fat bead.
		for ( var k = 0; k < 3; k++ )
		{
			var an = H1( s * 13f + k ) * MathF.Tau;
			var dir = new Vector2( MathF.Cos( an ), MathF.Sin( an ) );
			var across = new Vector2( -dir.Y, dir.X );
			var len = r * (0.5f + 0.5f * H1( s * 17f + k ));
			var w = r * (0.08f + 0.06f * H1( s * 19f + k ));
			var along = d.Dot( dir ) - r * 0.6f;
			var t = Math.Clamp( along / len, 0f, 1f );
			var wob = MathF.Sin( t * 3f + s ) * w * 0.6f;
			var at = dir * (r * 0.6f + t * len) + across * wob;
			m += Dome( d - at, w * (1f - 0.4f * t) );
			m += 0.9f * Dome( d - dir * (r * 0.6f + len) - across * MathF.Sin( 3f + s ) * w * 0.6f, w * 1.5f );
		}
		return m;
	}

	static (Texture2D, Texture2D, Texture2D) MakeOne( float s )
	{
		var r = N * 0.25f;
		var h = new float[N * N];
		var mid = new Vector2( N * 0.5f, N * 0.5f );
		for ( var y = 0; y < N; y++ )
			for ( var x = 0; x < N; x++ )
				h[y * N + x] = Height( new Vector2( x + 0.5f, y + 0.5f ) - mid, r, s );
		var albedo = Image.CreateEmpty( N, N, false, Image.Format.Rgba8 );
		var normal = Image.CreateEmpty( N, N, false, Image.Format.Rgba8 );
		var orm = Image.CreateEmpty( N, N, false, Image.Format.Rgba8 );
		for ( var y = 0; y < N; y++ )
			for ( var x = 0; x < N; x++ )
			{
				var v = h[y * N + x];
				var cover = SmoothStep( 0.02f, 0.1f, v );
				var thick = MathF.Min( v, 1.6f );
				// See-through where thin, thicker in the heart; a dark meniscus at the edge.
				var alpha = cover * Math.Clamp( 0.35f + 0.4f * thick, 0f, 0.85f );
				var shade = (1f - 0.45f * (1f - SmoothStep( 0.03f, 0.3f, v ))) * (0.85f + 0.15f * MathF.Min( 1f, thick ));
				albedo.SetPixel( x, y, new Color( shade, shade, shade, alpha ) );
				var gx = (h[y * N + Math.Min( x + 1, N - 1 )] - h[y * N + Math.Max( x - 1, 0 )]) * 0.5f;
				var gy = (h[Math.Min( y + 1, N - 1 ) * N + x] - h[Math.Max( y - 1, 0 ) * N + x]) * 0.5f;
				var n = new Vector3( -gx * 14f, -gy * 14f, 1f ).Normalized();
				normal.SetPixel( x, y, new Color( n.X * 0.5f + 0.5f, n.Y * 0.5f + 0.5f, n.Z * 0.5f + 0.5f, cover ) );
				// Occlusion, roughness (wet: low), metal.
				orm.SetPixel( x, y, new Color( 1f, 0.12f, 0f, cover ) );
			}
		albedo.GenerateMipmaps();
		normal.GenerateMipmaps();
		orm.GenerateMipmaps();
		return (ImageTexture.CreateFromImage( albedo ), ImageTexture.CreateFromImage( normal ), ImageTexture.CreateFromImage( orm ));
	}

	static float SmoothStep( float a, float b, float x ) { var t = Math.Clamp( (x - a) / (b - a), 0f, 1f ); return t * t * (3f - 2f * t); }
}
