using Godot;

/// <summary>
/// Community toon and cel shaders to try out (dev menu, Look, Community shader; assets/shaders/community, each with its
/// source and licence in its header). Not part of the game's look: a dev tool to compare. A "material" one replaces every
/// plain material in the scene (StandardMaterial3D, opaque and lit) with a copy of the shader fed the material's colour
/// and texture, and keeps doing so for things made after (every half second); an "outline" one adds a pass behind each;
/// a "screen" one is a full-screen quad on the camera. The game's own shaders (goo, skins, water) are left alone.
/// Off puts every material back.
/// </summary>
public partial class ShaderTrial : Node
{
	public enum Kind { Material, Outline, Screen }

	public sealed class Entry
	{
		public string Name, Path, Source, Licence, Note;
		public Kind Kind;
		/// <summary> Feeds one material's colour and texture (texture is never null: a plain colour is a 1x1 texture). </summary>
		public Action<ShaderMaterial, Color, Texture2D> Feed;
		/// <summary> Settings applied once to a fresh material of it. </summary>
		public Action<ShaderMaterial> Setup;
		/// <summary> Also draw the cel shader's outline behind it. </summary>
		public bool WithOutline;
	}

	const string Dir = "res://assets/shaders/community/";

	static Color Shade( Color c, float f ) => new( c.R * f, c.G * f, c.B * f, c.A );

	static GradientTexture1D ramp;
	/// <summary> Three hard bands, dark to light: the ramp the ramp-driven shaders read. </summary>
	static GradientTexture1D Ramp => ramp ??= new GradientTexture1D
	{
		Gradient = new Gradient { Offsets = new[] { 0f, 0.33f, 0.66f }, Colors = new[] { new Color( 0.32f, 0.3f, 0.42f ), new Color( 0.68f, 0.66f, 0.74f ), Colors.White }, InterpolationMode = Gradient.InterpolationModeEnum.Constant },
		Width = 128,
	};

	static readonly Dictionary<Color, ImageTexture> plain = new();
	static ImageTexture Plain( Color c )
	{
		if ( plain.TryGetValue( c, out var t ) ) return t;
		var img = Image.CreateEmpty( 1, 1, false, Image.Format.Rgba8 );
		img.SetPixel( 0, 0, c );
		return plain[c] = ImageTexture.CreateFromImage( img );
	}

	static readonly Texture2D[] hatches = new Texture2D[3];
	/// <summary> Pen hatching at three densities, for the Moebius pass (it ships without its textures). </summary>
	static Texture2D Hatch( int level )
	{
		if ( hatches[level] is { } have ) return have;
		const int n = 64;
		var img = Image.CreateEmpty( n, n, false, Image.Format.Rgba8 );
		img.Fill( Colors.White );
		for ( var y = 0; y < n; y++ )
			for ( var x = 0; x < n; x++ )
			{
				var a = (x + y) % 8 == 0;
				var b = level >= 1 && (x - y + n) % 8 == 0;
				var c = level >= 2 && x % 6 == 0;
				if ( a || b || c ) img.SetPixel( x, y, Colors.Black );
			}
		return hatches[level] = ImageTexture.CreateFromImage( img );
	}

	public static readonly Entry[] All =
	{
		new() { Name = "Complete Cel (eldskald)", Path = "celshader/cel_base.gdshader", Licence = "MIT", Source = "https://github.com/eldskald/godot4-cel-shader", Kind = Kind.Material, WithOutline = true,
			Feed = ( m, c, t ) => { m.SetShaderParameter( "color", c ); m.SetShaderParameter( "base_texture", t ); } },
		new() { Name = "Flexible Toon", Path = "flexible_toon.gdshader", Licence = "MIT", Source = "https://godotshaders.com/shader/flexible-toon-shader-godot-4/", Kind = Kind.Material,
			Feed = ( m, c, t ) => { m.SetShaderParameter( "albedo", c ); m.SetShaderParameter( "albedo_texture", t ); },
			Setup = m => { m.SetShaderParameter( "specular_map", Plain( Colors.White ) ); m.SetShaderParameter( "rim_width", 4f ); m.SetShaderParameter( "rim_color", new Color( 1f, 1f, 1f, 0.6f ) ); } },
		new() { Name = "Ultimate Toon", Path = "ultimate_toon.gdshader", Licence = "CC0", Source = "https://godotshaders.com/shader/ultimate-toon-shader/", Kind = Kind.Material,
			Feed = ( m, c, t ) => { m.SetShaderParameter( "albedo_color", c ); m.SetShaderParameter( "albedo_texture", t ); },
			Setup = m => { m.SetShaderParameter( "use_pattern", false ); m.SetShaderParameter( "shadow_tint", new Color( 0.25f, 0.2f, 0.45f ) ); } },
		new() { Name = "Ramp Toon", Path = "ramp_toon.gdshader", Licence = "MIT", Source = "https://godotshaders.com/shader/toon-shader/", Kind = Kind.Material,
			Feed = ( m, c, t ) => { m.SetShaderParameter( "albedo_color", c ); m.SetShaderParameter( "diffuse_map", t ); },
			Setup = m => { m.SetShaderParameter( "ramp", Ramp ); m.SetShaderParameter( "specular_map", Plain( Colors.White ) ); m.SetShaderParameter( "roughness_map", Plain( Colors.White ) ); m.SetShaderParameter( "normal_map", Plain( new Color( 0.5f, 0.5f, 1f ) ) ); } },
		new() { Name = "Toon for Godot 4", Path = "toon_godot4.gdshader", Licence = "CC0", Source = "https://godotshaders.com/shader/toon-shader-for-godot-4/", Kind = Kind.Material,
			Feed = ( m, c, t ) => m.SetShaderParameter( "Texture", ColourTexture( c, t ) ),
			Setup = m => { m.SetShaderParameter( "ToonRampTinting", new Color( 0.45f, 0.42f, 0.6f ) ); m.SetShaderParameter( "RimLightBrightness", 2f ); m.SetShaderParameter( "SubSurfBrightness", 0f ); } },
		new() { Name = "Manga Screentone", Path = "manga.gdshader", Licence = "MIT", Source = "https://godotshaders.com/shader/manga-screentone-toon-shader-dots-lines-crosshatch/", Kind = Kind.Material,
			Feed = ( m, c, t ) => { m.SetShaderParameter( "albedo", c ); m.SetShaderParameter( "albedo_texture", t ); } },
		new() { Name = "Manga Crosshatch", Path = "manga.gdshader", Licence = "MIT", Source = "https://godotshaders.com/shader/manga-screentone-toon-shader-dots-lines-crosshatch/", Kind = Kind.Material, Note = "the same shader, crosshatch pattern",
			Feed = ( m, c, t ) => { m.SetShaderParameter( "albedo", c ); m.SetShaderParameter( "albedo_texture", t ); },
			Setup = m => m.SetShaderParameter( "pattern", 3 ) },
		new() { Name = "Hatching (sketchy)", Path = "hatching.gdshader", Licence = "MIT", Source = "https://godotshaders.com/shader/hatching-shader/", Kind = Kind.Material,
			Feed = ( m, c, t ) => m.SetShaderParameter( "albedo_texture", ColourTexture( c, t ) ),
			Setup = m => { m.SetShaderParameter( "roughness_texture", Plain( Colors.White ) ); m.SetShaderParameter( "overall_noise_texture", new NoiseTexture2D { Noise = new FastNoiseLite(), Seamless = true } ); m.SetShaderParameter( "background_color", Colors.White ); m.SetShaderParameter( "line_color", new Color( 0.15f, 0.12f, 0.2f ) ); } },
		new() { Name = "Comic (3 bands)", Path = "comic_simple.tres", Licence = "CC0", Source = "https://godotshaders.com/shader/comic-cell-with-support-for-upto-3-inputs-soft-or-hard-banding-rimlight/", Kind = Kind.Material,
			Feed = ( m, c, t ) =>
			{
				m.SetShaderParameter( "Source_Lit", c ); m.SetShaderParameter( "Source_Between", Shade( c, 0.7f ) ); m.SetShaderParameter( "Source_Shaded", Shade( c, 0.42f ) );
				m.SetShaderParameter( "Texture_Lit", t ); m.SetShaderParameter( "Texture_Between", t ); m.SetShaderParameter( "Texture_Shaded", t );
			},
			Setup = m => { m.SetShaderParameter( "Light_Direction_X", 0.4f ); m.SetShaderParameter( "Light_Direction_Y", 1f ); m.SetShaderParameter( "Light_Direction_Z", 0.3f ); } },
		new() { Name = "Lighting Independent Cel", Path = "independent_cel.gdshader", Licence = "CC0", Source = "https://godotshaders.com/shader/lighting-independent-cel-shader/", Kind = Kind.Material,
			Feed = ( m, c, t ) => m.SetShaderParameter( "colour", ColourTexture( c, t ) ),
			Setup = m => m.SetShaderParameter( "light_direction", new Vector3( 0.4f, -1f, 0.3f ) ) },
		new() { Name = "TF2 style", Path = "tf2.gdshader", Licence = "CC0", Source = "https://godotshaders.com/shader/enchanced-team-fortress-2-shader/", Kind = Kind.Material,
			Feed = ( m, c, t ) => { m.SetShaderParameter( "diffuse_texture", t ); m.SetShaderParameter( "overlay_color", new Vector3( c.R, c.G, c.B ) ); },
			Setup = m => { m.SetShaderParameter( "lightwarp", Ramp ); m.SetShaderParameter( "normal_texture", Plain( new Color( 0.5f, 0.5f, 1f ) ) ); m.SetShaderParameter( "phong_texture", Plain( Colors.White ) ); m.SetShaderParameter( "phong_exponent_texture", Plain( Colors.White ) ); } },
		new() { Name = "Stylized Light Mask (UCBC)", Path = "ucbc.gdshader", Licence = "MIT", Source = "https://godotshaders.com/shader/ucbcs-stylized-light-using-a-mask/", Kind = Kind.Material,
			Feed = ( m, c, t ) => { m.SetShaderParameter( "light_texture", t ); m.SetShaderParameter( "shadow_texture", t ); m.SetShaderParameter( "light_tone", new Vector3( c.R, c.G, c.B ) ); m.SetShaderParameter( "shadow_tone", new Vector3( c.R, c.G, c.B ) * 0.4f ); },
			Setup = m => { m.SetShaderParameter( "light_ramp", Ramp ); m.SetShaderParameter( "specular_texture", Plain( Colors.Black ) ); } },
		new() { Name = "Anime (skin/cloth)", Path = "anime.gdshader", Licence = "CC0", Source = "https://godotshaders.com/shader/anime-stylized-skin-hairs-clothes/", Kind = Kind.Material,
			Feed = ( m, c, t ) => { m.SetShaderParameter( "anime_texture_1", ColourTexture( c, t ) ); m.SetShaderParameter( "anime_texture_2", ColourTexture( c, t ) ); },
			Setup = m => { m.SetShaderParameter( "disable_gradient_color", true ); m.SetShaderParameter( "transparency_texture", Plain( Colors.White ) ); m.SetShaderParameter( "ATTENUATION_STYLIZED", Ramp ); } },
		new() { Name = "Triplanar Toon", Path = "triplanar_toon.gdshader", Licence = "CC0", Source = "https://godotshaders.com/shader/toggleable-triplanar-toon-shader-weird-light-issue-please-help/", Kind = Kind.Material, Note = "its author reports a lighting bug",
			Feed = ( m, c, t ) => { m.SetShaderParameter( "tint", c ); m.SetShaderParameter( "texture_albedo", t ); m.SetShaderParameter( "texture_albedo1", t ); m.SetShaderParameter( "texture_albedo2", t ); },
			Setup = m => { m.SetShaderParameter( "shadow_color", new Color( 0.25f, 0.2f, 0.4f ) ); m.SetShaderParameter( "rimlight_color", new Color( 1f, 1f, 1f, 0.5f ) ); m.SetShaderParameter( "use_shadow_normalmap", false ); } },
		new() { Name = "Toon Contact Shadows", Path = "contact_toon.gdshader", Licence = "CC0", Source = "https://godotshaders.com/shader/toon-shader-contact-shadows/", Kind = Kind.Material,
			Feed = ( m, c, t ) => m.SetShaderParameter( "albedo_texture", ColourTexture( c, t ) ),
			Setup = m => { m.SetShaderParameter( "lightmap_texture", Ramp ); m.SetShaderParameter( "gradientMetallic", Ramp ); m.SetShaderParameter( "shadow_color", new Color( 0.2f, 0.18f, 0.32f ) ); } },
		new() { Name = "Inverted Hull Outline", Path = "hull_outline.gdshader", Licence = "MIT", Source = "https://godotshaders.com/shader/simple-inverted-hull-outline/", Kind = Kind.Outline },
		new() { Name = "Outline (depth and normal)", Path = "pp_outline.gdshader", Licence = "CC0", Source = "https://godotshaders.com/shader/post-process-outline-depth-normal/", Kind = Kind.Screen, Note = "its screen UV and far-depth test fixed for Godot 4.7",
			Setup = m => m.SetShaderParameter( "edge_color", new Color( 0.03f, 0.02f, 0.06f, 1f ) ) },
		new() { Name = "High Quality Outline", Path = "hq_outline.gdshader", Licence = "MIT", Source = "https://godotshaders.com/shader/high-quality-post-process-outline/", Kind = Kind.Screen, Note = "made for 4.0; reported broken from 4.3" },
		new() { Name = "Moebius Outline + Hatching", Path = "mobius.gdshader", Licence = "CC0", Source = "https://godotshaders.com/shader/mobius-outline-hatching/", Kind = Kind.Screen, Note = "hatch bands moved down for the dark sea; hatch textures made in code",
			Setup = m => { m.SetShaderParameter( "edge_threshold", 0.2f ); m.SetShaderParameter( "hatch1", Hatch( 0 ) ); m.SetShaderParameter( "hatch2", Hatch( 1 ) ); m.SetShaderParameter( "hatch3", Hatch( 2 ) ); } },
	};

	/// <summary> For shaders that only take a texture: the material's texture, or its colour as a texture (a textured material's tint is lost). </summary>
	static Texture2D ColourTexture( Color c, Texture2D t ) => t == plainWhite ? Plain( c ) : t;
	static ImageTexture plainWhite;

	public static int Current { get; private set; } = -1;
	public static ShaderTrial Instance { get; private set; }
	/// <summary> Shaders that failed to compile (tests, the dev menu). </summary>
	public static readonly HashSet<string> Broken = new();

	readonly Dictionary<Material, Material> made = new();
	readonly Dictionary<MeshInstance3D, (Material Override, Material[] Surfaces)> originals = new();
	MeshInstance3D screen;
	float rescan;

	public static int Swapped => Instance?.originals.Count ?? 0;

	static ShaderTrial Ensure( SceneTree tree )
	{
		if ( Instance is not null && IsInstanceValid( Instance ) && Instance.IsInsideTree() ) return Instance;
		Instance = new ShaderTrial { Name = "Shader Trial", ProcessMode = ProcessModeEnum.Always };
		tree.CurrentScene.AddChild( Instance );
		return Instance;
	}

	/// <summary> Switches to entry `index` of All (-1: off, everything as it was). </summary>
	public static void Use( SceneTree tree, int index )
	{
		var t = Ensure( tree );
		t.Restore();
		Current = index;
		if ( index < 0 || index >= All.Length ) return;
		GD.Print( $"[shadertrial] {All[index].Name}" );
		t.rescan = 0f;
		t.Apply();
	}

	public override void _ExitTree() { if ( Instance == this ) { Instance = null; Current = -1; } }

	public override void _Process( double delta )
	{
		if ( Current < 0 ) return;
		if ( (rescan -= (float)delta) > 0f ) return;
		rescan = 0.5f;
		Apply();
	}

	Shader shader;
	Material outline;

	void Apply()
	{
		var e = All[Current];
		plainWhite ??= Plain( Colors.White );
		shader ??= GD.Load<Shader>( Dir + e.Path );
		if ( shader is null ) { Broken.Add( e.Name ); return; }
		if ( e.Kind == Kind.Screen ) { Screen( e ); return; }
		if ( e.WithOutline ) outline ??= new ShaderMaterial { Shader = GD.Load<Shader>( Dir + "celshader/cel_outline.gdshader" ) };
		foreach ( var mi in Meshes( GetTree().Root ) )
		{
			if ( originals.ContainsKey( mi ) || mi.Mesh is null ) continue;
			if ( e.Kind == Kind.Outline && mi.GetViewport().GetCamera3D() is { } cam && cam.IsAncestorOf( mi ) ) continue;   // the gun in hand is in its own tiny units: the hull swallowed the view
			var any = false;
			var surfaces = new Material[mi.Mesh.GetSurfaceCount()];
			for ( var s = 0; s < surfaces.Length; s++ ) surfaces[s] = mi.GetSurfaceOverrideMaterial( s );
			var over = mi.MaterialOverride;
			if ( over is not null )
			{
				if ( Swap( over, e ) is { } to ) { originals[mi] = (over, surfaces); mi.MaterialOverride = to; }
				continue;
			}
			for ( var s = 0; s < surfaces.Length; s++ )
			{
				var was = surfaces[s] ?? mi.Mesh.SurfaceGetMaterial( s );
				if ( was is null || Swap( was, e ) is not { } to ) continue;
				if ( !any ) { originals[mi] = (null, surfaces); any = true; }
				mi.SetSurfaceOverrideMaterial( s, to );
			}
		}
	}

	/// <summary> The trial version of a material (made once and shared), or null to leave it alone. </summary>
	Material Swap( Material was, Entry e )
	{
		if ( made.TryGetValue( was, out var have ) ) return have;
		if ( was is not StandardMaterial3D std || std.Transparency != BaseMaterial3D.TransparencyEnum.Disabled || std.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded ) return made[was] = null;
		Material to;
		if ( e.Kind == Kind.Outline )
		{
			var copy = (StandardMaterial3D)std.Duplicate();
			copy.NextPass = outline ??= new ShaderMaterial { Shader = shader };
			to = copy;
		}
		else
		{
			var m = new ShaderMaterial { Shader = shader };
			e.Setup?.Invoke( m );
			e.Feed?.Invoke( m, std.AlbedoColor, std.AlbedoTexture ?? plainWhite );
			if ( e.WithOutline ) m.NextPass = outline;
			to = m;
		}
		return made[was] = to;
	}

	static IEnumerable<MeshInstance3D> Meshes( Node root )
	{
		var stack = new Stack<Node>();
		stack.Push( root );
		while ( stack.Count > 0 )
		{
			var n = stack.Pop();
			if ( n is MeshInstance3D mi ) yield return mi;
			foreach ( var c in n.GetChildren() ) stack.Push( c );
		}
	}

	void Screen( Entry e )
	{
		var camera = GetViewport().GetCamera3D();
		if ( camera is null ) return;
		if ( screen is not null && IsInstanceValid( screen ) && screen.GetParent() == camera ) return;
		var m = new ShaderMaterial { Shader = shader };
		e.Setup?.Invoke( m );
		screen = new MeshInstance3D { Name = "Shader Trial Screen", Mesh = new QuadMesh { Size = new Vector2( 2f, 2f ), FlipFaces = true }, MaterialOverride = m, ExtraCullMargin = 16384f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		camera.AddChild( screen );
		screen.Position = Vector3.Forward * 0.5f;
	}

	void Restore()
	{
		foreach ( var (mi, was) in originals )
		{
			if ( !IsInstanceValid( mi ) ) continue;
			mi.MaterialOverride = was.Override;
			for ( var s = 0; s < was.Surfaces.Length && s < (mi.Mesh?.GetSurfaceCount() ?? 0); s++ ) mi.SetSurfaceOverrideMaterial( s, was.Surfaces[s] );
		}
		originals.Clear();
		made.Clear();
		shader = null;
		outline = null;
		if ( screen is not null && IsInstanceValid( screen ) ) screen.QueueFree();
		screen = null;
	}
}
