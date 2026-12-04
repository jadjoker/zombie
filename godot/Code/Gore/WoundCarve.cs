using Godot;

/// <summary>
/// Real wounds carved out of a creature's meshes (user's ask: "remove REAL pieces of the model and it bleeds naturally").
/// No decals: each wound is a sphere sunk into the surface, kept in the shape's own model space so it rides the limb. The
/// wounded variant of a shape's shader (<see cref="Variant"/>, made from its own code) cuts away every bit of skin inside a
/// ragged sphere and draws the inside of the wound where the eye looks into it: a lit cavity at its true depth (written to the
/// depth buffer, so it is a real hole that other things sit in front of and behind), raw flesh going dark with depth, blood
/// pooling in the bottom as it fills, a torn lip round the rim, and holes right through thin parts. Blood runs down the skin
/// below each wound in the same shader: rivulets that creep down at their own pace, meander, bead at the tip and dry darker.
/// Hits close together grow one crater instead of stacking. A shape only gets its own material once it is first wounded,
/// so unhurt creatures draw as before; per wound nothing is allocated per frame (the clock is set ten times a second).
/// Any creature can use it: make a <see cref="Wounds"/>, give it the shapes' styles, call <see cref="Wounds.Carve"/> on a hit.
/// </summary>
public static class WoundCarve
{
	static readonly Dictionary<string, Shader> variants = new();

	/// <summary> Wounds one shape can hold (more hits merge into the nearest crater, which grows). </summary>
	public const int Max = 12;

	/// <summary> A plain lit paint, for StandardMaterial3D shapes (leather, rubber): their wounded copy is this shader's variant. </summary>
	public const string PaintCode = @"
shader_type spatial;
uniform vec4 albedo : source_color = vec4(1.0);
uniform float roughness = 0.5;
uniform float metallic = 0.0;
uniform float rim = 0.3;
uniform float rim_tint = 0.5;
void vertex() { }
void fragment()
{
	ALBEDO = albedo.rgb;
	ROUGHNESS = roughness;
	METALLIC = metallic;
	RIM = rim;
	RIM_TINT = rim_tint;
}";

	/// <summary> The wounded paint (held for the shader warm-up). </summary>
	public static readonly Shader PaintWounded = Variant( PaintCode );

	/// <summary> Declarations put in front of the shader's vertex function. </summary>
	const string Head = @"
uniform vec4 wound_at[12];
uniform vec4 wound_dir[12];
uniform int wound_count = 0;
uniform float wound_now = 0.0;
uniform vec3 wound_flesh : source_color = vec3(0.62, 0.08, 0.07);
uniform vec3 wound_deep : source_color = vec3(0.1, 0.0, 0.01);
uniform vec3 wound_blood : source_color = vec3(0.55, 0.02, 0.03);
uniform vec3 wound_lip : source_color = vec3(0.75, 0.68, 0.55);
uniform float wound_run = 1.0;
varying vec3 wound_lp;
float wnd_h( vec3 p ) { return fract( sin( dot( p, vec3( 127.1, 311.7, 74.7 ) ) ) * 43758.5453 ); }
float wnd_n( vec3 p )
{
	vec3 i = floor( p ); vec3 f = fract( p ); f = f * f * (3.0 - 2.0 * f);
	return mix( mix( mix( wnd_h( i ), wnd_h( i + vec3(1,0,0) ), f.x ), mix( wnd_h( i + vec3(0,1,0) ), wnd_h( i + vec3(1,1,0) ), f.x ), f.y ),
	            mix( mix( wnd_h( i + vec3(0,0,1) ), wnd_h( i + vec3(1,0,1) ), f.x ), mix( wnd_h( i + vec3(0,1,1) ), wnd_h( i + vec3(1,1,1) ), f.x ), f.y ), f.z );
}
";

	/// <summary> The start of the fragment function: cut the skin away inside each wound and find the inside of the wound behind it. </summary>
	const string FragmentStart = @"
	mat4 wnd_mv = VIEW_MATRIX * MODEL_MATRIX;
	float wnd_ms = max( 1e-5, (length( MODEL_MATRIX[0].xyz ) + length( MODEL_MATRIX[1].xyz ) + length( MODEL_MATRIX[2].xyz )) / 3.0 );
	vec3 wnd_rd = normalize( VERTEX );
	float wnd_tf = length( VERTEX );
	bool wnd_cut = false;
	float wnd_edge = 0.0;
	float wnd_far = -1.0;
	int wnd_k = -1;
	for ( int wnd_i = 0; wnd_i < 12; wnd_i++ )
	{
		if ( wnd_i >= wound_count ) break;
		vec4 wnd_a = wound_at[wnd_i];
		if ( wnd_a.w <= 0.0 ) continue;
		vec3 wnd_c = (wnd_mv * vec4( wnd_a.xyz, 1.0 )).xyz;
		float wnd_r = wnd_a.w * wnd_ms;
		vec3 wnd_off = wound_lp - wnd_a.xyz;
		float wnd_rag = wnd_r * (0.8 + 0.32 * wnd_n( normalize( wnd_off + vec3( 1e-5 ) ) * 2.7 + float( wnd_i ) * 7.13 ) + 0.06 * wnd_n( wnd_off / wnd_a.w * 9.0 ));
		float wnd_d = length( VERTEX - wnd_c );
		if ( wnd_d < wnd_rag ) wnd_cut = true;
		else wnd_edge = max( wnd_edge, 1.0 - smoothstep( wnd_rag, wnd_rag + wnd_r * 0.3, wnd_d ) );
		// The view ray through the cavity (a little bigger than the cut, so the rim always has an inside).
		float wnd_rc = wnd_r * 1.2;
		float wnd_b = dot( wnd_rd, wnd_c );
		float wnd_h = wnd_b * wnd_b - (dot( wnd_c, wnd_c ) - wnd_rc * wnd_rc);
		if ( wnd_h > 0.0 )
		{
			float wnd_sh = sqrt( wnd_h );
			if ( wnd_b - wnd_sh < wnd_tf && wnd_b + wnd_sh > wnd_far ) { wnd_far = wnd_b + wnd_sh; wnd_k = wnd_i; }
		}
	}
	bool wnd_cav = false;
	vec3 wnd_q = VERTEX;
	vec3 wnd_qn = NORMAL;
	if ( FRONT_FACING )
	{
		if ( wnd_cut ) discard;
		DEPTH = FRAGCOORD.z;
	}
	else
	{
		// The inside of the shell only shows through a wound.
		if ( wnd_k < 0 ) discard;
		wnd_cav = true;
		vec3 wnd_c = (wnd_mv * vec4( wound_at[wnd_k].xyz, 1.0 )).xyz;
		if ( wnd_far < wnd_tf )
		{
			wnd_q = wnd_rd * wnd_far;
			wnd_qn = normalize( wnd_c - wnd_q );
			vec4 wnd_clip = PROJECTION_MATRIX * vec4( wnd_q, 1.0 );
			DEPTH = wnd_clip.z / wnd_clip.w;
		}
		else
		{
			// The far wall is nearer than the bottom of the wound: shot right through, or its inner face.
			if ( wnd_cut ) discard;
			DEPTH = FRAGCOORD.z;
		}
	}
";

	/// <summary> The end of the fragment function: paint the inside of the wound, the torn lip, and the blood running down. </summary>
	const string FragmentEnd = @"
	{
		vec3 wnd_up = (VIEW_MATRIX * vec4( 0.0, 1.0, 0.0, 0.0 )).xyz;
		if ( wnd_cav )
		{
			vec4 wnd_a = wound_at[wnd_k];
			vec3 wnd_c = (wnd_mv * vec4( wnd_a.xyz, 1.0 )).xyz;
			float wnd_r = wnd_a.w * wnd_ms;
			vec3 wnd_nw = normalize( (wnd_mv * vec4( wound_dir[wnd_k].xyz, 0.0 )).xyz );
			float wnd_age = max( 0.0, wound_now - wound_dir[wnd_k].w );
			float wnd_seed = float( wnd_k ) * 3.7;
			vec3 wnd_rel = (transpose( mat3( wnd_mv ) ) * (wnd_q - wnd_c)) / (wnd_ms * wnd_ms * wnd_a.w);
			// Raw flesh: lumpy, fibrous, darker the deeper it goes.
			vec3 wnd_bump = vec3( wnd_n( wnd_rel * 4.0 + wnd_seed ), wnd_n( wnd_rel * 4.0 + wnd_seed + 13.0 ), wnd_n( wnd_rel * 4.0 + wnd_seed + 29.0 ) ) - 0.5;
			vec3 wnd_nrm = normalize( wnd_qn + wnd_bump * 1.1 );
			vec3 wnd_opening = wnd_c + wnd_nw * wnd_r * 0.45;
			float wnd_deep = clamp( dot( wnd_opening - wnd_q, wnd_nw ) / (wnd_r * 1.7), 0.0, 1.0 );
			float wnd_fib = wnd_n( wnd_rel * vec3( 14.0, 3.0, 14.0 ) + wnd_seed );
			vec3 wnd_col = mix( wound_flesh, wound_deep, smoothstep( 0.05, 0.85, wnd_deep ) );
			wnd_col = mix( wnd_col, wound_flesh * 1.35, smoothstep( 0.62, 0.85, wnd_fib ) * 0.5 * (1.0 - wnd_deep) );
			// Blood fills the bottom of the hole over time, a glossy pool.
			float wnd_lvl = dot( wnd_q - wnd_c, wnd_up ) / (wnd_r * 1.2);
			float wnd_fill = -0.95 + clamp( wnd_age / 20.0, 0.0, 0.32 ) + 0.03 * sin( TIME * 2.0 + wnd_seed );
			float wnd_pool = 1.0 - smoothstep( wnd_fill, wnd_fill + 0.05, wnd_lvl );
			wnd_nrm = normalize( mix( wnd_nrm, wnd_up, wnd_pool * 0.85 ) );
			wnd_col = mix( wnd_col, wound_blood * 0.75, wnd_pool );
			float wnd_beat = pow( max( 0.0, sin( TIME * 4.2 + wnd_seed ) ), 6.0 );
			// Concave: the walls under the lip lie in shadow, the floor catches the light coming in.
			float wnd_ao = mix( 0.3, 1.0, smoothstep( -0.1, 0.8, dot( normalize( wnd_qn ), wnd_nw ) ) );
			wnd_col *= wnd_ao;
			ALBEDO = wnd_col;
			ROUGHNESS = mix( 0.4, 0.1, wnd_pool );
			METALLIC = 0.0;
			EMISSION = (wound_flesh * (0.4 + 0.3 * wnd_beat) * (1.0 - 0.6 * wnd_deep) * (1.0 - wnd_pool * 0.4) + wound_blood * wnd_pool * 0.45) * wnd_ao;
			NORMAL = wnd_nrm;
		}
		else
		{
			// Outside: the torn lip, and blood soaked round the hole and running down from it.
			vec3 wnd_base = ALBEDO;
			vec3 wnd_nn = normalize( NORMAL );
			vec3 wnd_down = -wnd_up;
			vec3 wnd_td = wnd_down - wnd_nn * dot( wnd_down, wnd_nn );
			float wnd_tl = length( wnd_td );
			wnd_td = wnd_tl > 1e-3 ? wnd_td / wnd_tl : vec3( 0.0 );
			vec3 wnd_ts = cross( wnd_nn, wnd_td );
			float wnd_blood = 0.0;
			float wnd_fresh = 0.0;
			float wnd_shine = 0.0;
			for ( int wnd_i = 0; wnd_i < 12; wnd_i++ )
			{
				if ( wnd_i >= wound_count ) break;
				vec4 wnd_a = wound_at[wnd_i];
				if ( wnd_a.w <= 0.0 ) continue;
				vec3 wnd_c = (wnd_mv * vec4( wnd_a.xyz, 1.0 )).xyz;
				float wnd_r = wnd_a.w * wnd_ms;
				vec3 wnd_nw = normalize( (wnd_mv * vec4( wound_dir[wnd_i].xyz, 0.0 )).xyz );
				float wnd_age = max( 0.0, wound_now - wound_dir[wnd_i].w );
				float wnd_seed = float( wnd_i ) * 3.7 + wound_dir[wnd_i].w;
				vec3 wnd_d = VERTEX - (wnd_c + wnd_nw * wnd_r * 0.45);
				float wnd_dl = length( wnd_d );
				if ( wnd_dl > wnd_r * 16.0 ) continue;
				// Soaked round the hole.
				float wnd_soak = 1.0 - smoothstep( wnd_r * 0.95, wnd_r * (1.15 + 0.4 * wnd_n( wnd_d / wnd_r * 1.7 + wnd_seed )), wnd_dl );
				float wnd_b = wnd_soak * 0.55;
				if ( wnd_tl > 0.25 && wound_run > 0.0 )
				{
					vec3 wnd_dt = wnd_d - wnd_nn * dot( wnd_d, wnd_nn );
					float wnd_along = dot( wnd_dt, wnd_td );
					float wnd_side = dot( wnd_dt, wnd_ts );
					for ( int wnd_j = 0; wnd_j < 2; wnd_j++ )
					{
						float wnd_s = wnd_seed + float( wnd_j ) * 11.3;
						float wnd_most = wnd_r * (5.0 + 7.0 * wnd_h( vec3( wnd_s, 1.0, 2.0 ) )) * (wnd_j == 0 ? 1.0 : 0.6) * wound_run;
						float wnd_len = min( wnd_most, wnd_age * wnd_r * (0.9 + 0.6 * wnd_h( vec3( wnd_s, 5.0, 1.0 ) )) * (wnd_j == 0 ? 1.0 : 0.7) );
						float wnd_x0 = (wnd_j == 0 ? -0.2 : 0.4) * wnd_r;
						float wnd_u = clamp( wnd_along / max( wnd_r, 1e-4 ), 0.0, 40.0 );
						float wnd_wig = wnd_r * (0.3 * sin( wnd_u * 1.3 + wnd_s ) + 0.15 * sin( wnd_u * 3.1 + wnd_s * 1.7 )) * clamp( wnd_u, 0.0, 1.0 );
						float wnd_w = wnd_r * (wnd_j == 0 ? 0.55 : 0.36) * (1.0 - 0.35 * clamp( wnd_along / max( wnd_len, 1e-4 ), 0.0, 1.0 )) * (0.85 + 0.3 * wnd_n( vec3( wnd_along / wnd_r * 2.0, wnd_s, 0.0 ) ));
						float wnd_x = wnd_side - wnd_x0 - wnd_wig;
						float wnd_run = (1.0 - smoothstep( wnd_w * 0.65, wnd_w, abs( wnd_x ) )) * step( -wnd_r * 0.2, wnd_along ) * (1.0 - smoothstep( wnd_len - wnd_w * 0.5, wnd_len, wnd_along ));
						float wnd_bead = 1.0 - smoothstep( wnd_w * 1.0, wnd_w * 1.5, length( vec2( wnd_x, wnd_along - wnd_len + wnd_w * 0.7 ) ) );
						float wnd_m = max( wnd_run, wnd_bead * step( wnd_r * 0.4, wnd_len ) );
						wnd_b = max( wnd_b, wnd_m );
						// Fresh blood keeps flowing: bright pulses slide down it.
						float wnd_flow = smoothstep( 0.8, 1.0, fract( wnd_along / (wnd_r * 1.6) - TIME * 0.9 + wnd_s ) ) * wnd_run;
						wnd_shine = max( wnd_shine, wnd_flow * (1.0 - smoothstep( 8.0, 25.0, wnd_age )) );
					}
				}
				wnd_blood = max( wnd_blood, wnd_b );
				wnd_fresh = max( wnd_fresh, wnd_b * (1.0 - smoothstep( 15.0, 45.0, wnd_age )) );
			}
			// The torn lip: frayed bright threads right at the edge, a dark wet band just past it.
			float wnd_threads = smoothstep( 0.45, 0.7, wnd_n( wound_lp * 24.0 ) );
			vec3 wnd_c = mix( wnd_base, wnd_base * 0.35 + wound_blood * 0.3, smoothstep( 0.0, 0.6, wnd_edge ) );
			wnd_c = mix( wnd_c, wound_lip, smoothstep( 0.7, 0.95, wnd_edge ) * (0.35 + 0.65 * wnd_threads) );
			vec3 wnd_bl = mix( wound_blood * 0.6, wound_blood * 1.15, wnd_fresh );
			wnd_c = mix( wnd_c, wnd_bl, wnd_blood * 0.92 );
			ALBEDO = wnd_c;
			ROUGHNESS = mix( ROUGHNESS, 0.15, wnd_blood * wnd_fresh );
			// (Deep water takes the red out of the light and the Flat look bands colours: blood keeps a light of its own, or it reads black.)
			EMISSION = mix( EMISSION, wound_blood * (0.4 + 0.35 * wnd_fresh + 0.8 * wnd_shine), wnd_blood * 0.95 );
		}
	}
";

	/// <summary>
	/// The wounded version of a spatial shader's code: both sides drawn, the cut and cavity at the start of its fragment
	/// function, the paint at its end. The base must have `void fragment()`; a `void vertex()` is added if it has none.
	/// </summary>
	public static Shader Variant( string code )
	{
		if ( variants.TryGetValue( code, out var made ) ) return made;
		var lines = code.Replace( "\r\n", "\n" );
		// Both sides: the inside of the shell is where the wound's inside is drawn.
		var rm = lines.IndexOf( "render_mode", StringComparison.Ordinal );
		if ( rm >= 0 )
		{
			var end = lines.IndexOf( ';', rm );
			var modes = lines[rm..end];
			if ( modes.Contains( "cull_" ) ) modes = System.Text.RegularExpressions.Regex.Replace( modes, @"cull_\w+", "cull_disabled" );
			else modes += ", cull_disabled";
			lines = lines[..rm] + modes + lines[end..];
		}
		else
		{
			var st = lines.IndexOf( ';', lines.IndexOf( "shader_type", StringComparison.Ordinal ) );
			lines = lines[..(st + 1)] + "\nrender_mode cull_disabled;" + lines[(st + 1)..];
		}
		var vertex = lines.IndexOf( "void vertex()", StringComparison.Ordinal );
		if ( vertex < 0 )
		{
			var fragment0 = lines.IndexOf( "void fragment()", StringComparison.Ordinal );
			lines = lines[..fragment0] + "void vertex() { }\n" + lines[fragment0..];
			vertex = fragment0;
		}
		// The declarations go before the vertex function, then the vertex's model-space position is kept.
		lines = lines[..vertex] + Head + lines[vertex..];
		var vOpen = lines.IndexOf( '{', lines.IndexOf( "void vertex()", StringComparison.Ordinal ) );
		lines = lines[..(vOpen + 1)] + " wound_lp = VERTEX; " + lines[(vOpen + 1)..];
		var fOpen = lines.IndexOf( '{', lines.IndexOf( "void fragment()", StringComparison.Ordinal ) );
		var fClose = Closing( lines, fOpen );
		lines = lines[..(fOpen + 1)] + FragmentStart + lines[(fOpen + 1)..fClose] + FragmentEnd + lines[fClose..];
		var shader = ShaderPrep.Shared( lines );
		variants[code] = shader;
		return shader;
	}

	/// <summary> Where the brace opened at `open` is closed. </summary>
	static int Closing( string code, int open )
	{
		var depth = 0;
		for ( var i = open; i < code.Length; i++ )
		{
			if ( code[i] == '{' ) depth++;
			else if ( code[i] == '}' && --depth == 0 ) return i;
		}
		throw new InvalidOperationException( "WoundCarve: unbalanced fragment function" );
	}

	/// <summary> How one kind of skin is wounded: its flesh inside, its blood, its torn lip, how much it runs. </summary>
	public sealed class Style
	{
		public Color Flesh = new( 0.62f, 0.08f, 0.07f ), Deep = new( 0.1f, 0f, 0.01f ), Blood = new( 0.55f, 0.02f, 0.03f ), Lip = new( 0.75f, 0.68f, 0.55f );
		public float Run = 1f;
		/// <summary> How much a wound on this skin can grow to, as a fraction of the biggest. </summary>
		public float Grow = 1f;
	}

	/// <summary> One wounded shape: its own material and its wounds. </summary>
	public sealed class Shape
	{
		public MeshInstance3D Mesh;
		public ShaderMaterial Material, Base;
		public readonly Vector4[] At = new Vector4[Max], Dir = new Vector4[Max];
		public int Count;
		public float Grow;
	}

	static readonly StringName AtName = "wound_at", DirName = "wound_dir", CountName = "wound_count", NowName = "wound_now";

	/// <summary> A creature's wounds: which shapes can be wounded, and the ones that are. </summary>
	public sealed class Wounds
	{
		readonly Node3D owner;
		readonly double epoch = Clock.Now;
		readonly Dictionary<Material, (Shader Shader, Style Style)> carveable = new();
		readonly Dictionary<MeshInstance3D, Shape> byMesh = new();
		public readonly List<Shape> Shapes = new();
		readonly List<MeshInstance3D> candidates = new();
		TimeSince sinceClock;
		/// <summary> Wounds carved (merged ones count once), and shapes wounded (tests). </summary>
		public int Carved { get; private set; }
		public int Merged { get; private set; }

		public Wounds( Node3D owner ) => this.owner = owner;

		public float Now => (float)(Clock.Now - epoch);

		/// <summary> Shapes wearing this material can be wounded (its shader's code made into a variant). </summary>
		public void Allow( ShaderMaterial material, string code, Style style )
		{
			if ( material is not null ) carveable[material] = (Variant( code ), style);
		}

		/// <summary> Shapes wearing this plain paint can be wounded too (as <see cref="PaintCode"/>). </summary>
		public void Allow( StandardMaterial3D material, Style style )
		{
			if ( material is not null && material.Transparency == BaseMaterial3D.TransparencyEnum.Disabled && !material.EmissionEnabled ) carveable[material] = (PaintWounded, style);
		}

		/// <summary> Rivets, stitches, bolts: too small to carve (each would take its own material copy for nothing). </summary>
		static bool Tiny( MeshInstance3D m )
		{
			var size = m.Mesh.GetAabb().Size * m.GlobalBasis.Scale;
			return MathF.Max( size.X, MathF.Max( size.Y, size.Z ) ) < 0.5f;
		}

		/// <summary> Collects the shapes under the creature that can be wounded (once it is built). </summary>
		public void Gather()
		{
			candidates.Clear();
			foreach ( var n in owner.FindChildren( "*", "MeshInstance3D", true, false ) )
				if ( n is MeshInstance3D m && m.MaterialOverride is { } mat && carveable.ContainsKey( mat ) && m.Mesh is not null && !Tiny( m ) ) candidates.Add( m );
		}

		/// <summary>
		/// Carves a wound into every shape the sphere meets: `at` on the skin, `normal` out of it, `radius` in metres;
		/// `most` caps how big a crater grows as hits land on it. False if it touched no shape.
		/// </summary>
		public bool Carve( Vector3 at, Vector3 normal, float radius, float most )
		{
			var centre = at - normal * radius * 0.45f;
			var any = false;
			var merged = false;
			foreach ( var m in candidates )
			{
				if ( !GodotObject.IsInstanceValid( m ) || !m.IsVisibleInTree() || !owner.IsAncestorOf( m ) ) continue;
				var inv = m.GlobalTransform.AffineInverse();
				var scale = MathF.Max( 1e-4f, m.GlobalBasis.Scale.Abs().Dot( Vector3.One ) / 3f );
				var local = inv * centre;
				var r = radius * 1.25f / scale;
				var box = m.GetAabb().Grow( r );
				if ( !box.HasPoint( local ) ) continue;
				var shape = ShapeOf( m );
				if ( shape is null ) continue;
				var n = (m.GlobalBasis.Inverse().Transposed() * normal).Normalized();
				merged |= Add( shape, local, radius / scale, n, most / scale );
				any = true;
			}
			if ( any ) { if ( merged ) Merged++; else Carved++; }
			return any;
		}

		/// <summary>
		/// Where a shot along a line first meets the skin of a shape that can be wounded: the exact triangle (the shape's
		/// own triangle mesh, built once per mesh by Godot), its normal facing the shot, and the shape.
		/// </summary>
		public (Vector3 Position, Vector3 Normal, MeshInstance3D Mesh)? Hit( Vector3 from, Vector3 direction, float reach )
		{
			(Vector3, Vector3, MeshInstance3D)? best = null;
			var bestD = reach * reach;
			foreach ( var m in candidates )
			{
				if ( !GodotObject.IsInstanceValid( m ) || !m.IsVisibleInTree() || !owner.IsAncestorOf( m ) ) continue;
				var inv = m.GlobalTransform.AffineInverse();
				var lo = inv * from;
				var ld = inv.Basis * direction;
				if ( !m.GetAabb().Grow( 0.01f ).IntersectsSegment( lo, lo + ld * reach ) ) continue;
				if ( m.Mesh?.GenerateTriangleMesh() is not { } tm ) continue;
				var res = tm.IntersectRay( lo, ld );
				if ( res is null || res.Count == 0 ) continue;
				var p = m.GlobalTransform * res["position"].AsVector3();
				var d = p.DistanceSquaredTo( from );
				if ( d >= bestD ) continue;
				var n = (m.GlobalBasis.Inverse().Transposed() * res["normal"].AsVector3()).Normalized();
				if ( n.Dot( direction ) > 0f ) n = -n;
				bestD = d;
				best = (p, n, m);
			}
			return best;
		}

		Shape ShapeOf( MeshInstance3D m )
		{
			if ( byMesh.TryGetValue( m, out var s ) ) return s;
			if ( m.MaterialOverride is not { } mat || !carveable.TryGetValue( mat, out var kind ) ) return null;
			var wounded = new ShaderMaterial { Shader = kind.Shader };
			if ( mat is ShaderMaterial sm )
				foreach ( var u in sm.Shader.GetShaderUniformList() )
				{
					var name = u.AsGodotDictionary()["name"].AsStringName();
					wounded.SetShaderParameter( name, sm.GetShaderParameter( name ) );
				}
			else if ( mat is StandardMaterial3D p )
			{
				wounded.SetShaderParameter( "albedo", p.AlbedoColor );
				wounded.SetShaderParameter( "roughness", p.Roughness );
				wounded.SetShaderParameter( "metallic", p.Metallic );
				wounded.SetShaderParameter( "rim", p.RimEnabled ? p.Rim : 0f );
				wounded.SetShaderParameter( "rim_tint", p.RimTint );
			}
			var style = kind.Style;
			wounded.SetShaderParameter( "wound_flesh", style.Flesh );
			wounded.SetShaderParameter( "wound_deep", style.Deep );
			wounded.SetShaderParameter( "wound_blood", style.Blood );
			wounded.SetShaderParameter( "wound_lip", style.Lip );
			wounded.SetShaderParameter( "wound_run", style.Run );
			wounded.SetShaderParameter( NowName, Now );
			m.MaterialOverride = wounded;
			s = new Shape { Mesh = m, Material = wounded, Base = mat as ShaderMaterial, Grow = style.Grow };
			byMesh[m] = s;
			Shapes.Add( s );
			return s;
		}

		/// <summary> Adds a wound to one shape (model space), or grows the crater it lands in. True if it merged. </summary>
		bool Add( Shape s, Vector3 local, float r, Vector3 n, float most )
		{
			dirty.Add( s );
			var best = -1;
			var bestD = float.MaxValue;
			for ( var i = 0; i < s.Count; i++ )
			{
				var o = s.At[i];
				var d = new Vector3( o.X, o.Y, o.Z ).DistanceTo( local );
				if ( d < bestD ) { bestD = d; best = i; }
			}
			if ( best >= 0 && (bestD < (r + s.At[best].W) * 0.75f || s.Count >= Max) )
			{
				// The crater it hit grows (a burst of fire gouges a bigger chunk) and leans toward the new hit.
				var o = s.At[best];
				var c = new Vector3( o.X, o.Y, o.Z );
				var grown = MathF.Min( most * s.Grow, MathF.Sqrt( o.W * o.W + r * r * 0.45f ) );
				c = c.Lerp( local, s.Count >= Max && bestD > o.W ? 0.15f : 0.3f );
				s.At[best] = new Vector4( c.X, c.Y, c.Z, MathF.Max( o.W, grown ) );
				return true;
			}
			s.At[s.Count] = new Vector4( local.X, local.Y, local.Z, r );
			s.Dir[s.Count] = new Vector4( n.X, n.Y, n.Z, Now );
			s.Count++;
			return false;
		}

		/// <summary> Sends the wounds of shapes changed this frame, and the clock now and then. Call each frame. </summary>
		public void Update()
		{
			if ( Shapes.Count == 0 ) return;
			var tick = sinceClock > 0.1f;
			if ( tick ) sinceClock = 0f;
			var now = Now;
			foreach ( var s in Shapes )
			{
				if ( dirty.Contains( s ) ) continue;
				if ( tick ) s.Material.SetShaderParameter( NowName, now );
			}
			foreach ( var s in dirty )
			{
				s.Material.SetShaderParameter( AtName, s.At );
				s.Material.SetShaderParameter( DirName, s.Dir );
				s.Material.SetShaderParameter( CountName, s.Count );
				s.Material.SetShaderParameter( NowName, now );
			}
			dirty.Clear();
		}
		readonly HashSet<Shape> dirty = new();

		/// <summary> Copies a value set on a base material to its wounded copies (wear, the ground line). </summary>
		public void Mirror( ShaderMaterial from, StringName name, Variant value )
		{
			foreach ( var s in Shapes ) if ( s.Base == from ) s.Material.SetShaderParameter( name, value );
		}

		/// <summary> Wounds held now across all shapes, merged into craters (tests). </summary>
		public int Holes { get { var n = 0; foreach ( var s in Shapes ) n += s.Count; return n; } }
		/// <summary> The biggest crater, in metres (tests). </summary>
		public float Biggest
		{
			get
			{
				var b = 0f;
				foreach ( var s in Shapes )
				{
					if ( !GodotObject.IsInstanceValid( s.Mesh ) ) continue;
					var scale = s.Mesh.GlobalBasis.Scale.Abs().Dot( Vector3.One ) / 3f;
					for ( var i = 0; i < s.Count; i++ ) b = MathF.Max( b, s.At[i].W * scale );
				}
				return b;
			}
		}
	}
}
