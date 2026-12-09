using Godot;
using System.Reflection;

/// <summary>
/// Compiles every look in the game behind a loading screen, once each launch. Godot builds a material's shader on the
/// frame it is first drawn, on the main thread (a worker does not help: the work is queued back to it), so the first
/// time each enemy appeared the game froze: 0.4 to 1.5 s on a fast PC, 3 to 7 s on a busy or slow one ("massive lag
/// spikes when new waves start"). Godot keeps the result in user://shader_cache, so only the first launch of a build is slow.
///
/// What it draws: every shader written in code, found by reflection (static Shader fields, and strings that are shader
/// code), every .gdshader, and the enemies' looks: each material on each vertex layout it is drawn with (a pipeline is built for
/// each pair). Those can't be found by reflection: `--spawnlag --record` walks the enemies and saves them to assets/warmup/materials.tscn. Run it again when
/// enemies get new looks.
/// </summary>
public partial class ShaderPrep : CanvasLayer
{
	public const string RecordPath = "res://assets/warmup/materials.tscn";
	static readonly int Batch = OS.GetCmdlineUserArgs().Contains( "--batch1" ) ? 1 : 8;
	/// <summary> Held for good: a plain material's shader is shared by every one like it, and thrown away with the last of them. </summary>
	static readonly List<Material> kept = new();
	static readonly Dictionary<string, Shader> shared = new();
	/// <summary> The one shader object for this code. Shaders made from a `const string` go through here, so the one compiled at the start is the one the game draws with. </summary>
	public static Shader Shared( string code ) => shared.TryGetValue( code, out var s ) ? s : shared[code] = new Shader { Code = code };
	static bool done;
	/// <summary> Seconds it took this launch, and how many looks (telemetry, tests). </summary>
	public static double Seconds { get; private set; }
	public static int Looks { get; private set; }
	public static bool Active { get; private set; }

	readonly List<(string Name, Material Material, Mesh Mesh)> todo = new();
	readonly List<(Node3D Node, int Born)> shown = new();
	readonly SphereMesh ball = new() { Radius = 0.02f, Height = 0.04f, RadialSegments = 6, Rings = 3 };
	PlayerController player;
	ProgressBar bar;
	int next, frame;
	double began;

	public static void Run( PlayerController player )
	{
		if ( done || DisplayServer.GetName() == "headless" ) return;
		if ( AutoTest.Requested && !OS.GetCmdlineUserArgs().Contains( "--warmup" ) ) return;
		done = true;
		player.GetTree().CurrentScene.AddChild( new ShaderPrep { Name = "Shader Prep", Layer = 120, player = player } );
	}

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		Active = true;
		began = Clock.Real;
		var back = new ColorRect { Color = new Color( 0.01f, 0.04f, 0.08f ) };   // Stop: menus under it can't be clicked
		back.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		AddChild( back );
		var box = new VBoxContainer();
		box.SetAnchorsPreset( Control.LayoutPreset.Center );
		box.GrowHorizontal = Control.GrowDirection.Both;
		box.GrowVertical = Control.GrowDirection.Both;
		box.AddThemeConstantOverride( "separation", 18 );
		back.AddChild( box );
		UiStyle.Big( box, 52, UiStyle.Gold ).Text = "GETTING READY";
		bar = new ProgressBar { CustomMinimumSize = new Vector2( 620, 16 ), ShowPercentage = false, MaxValue = 1 };
		box.AddChild( bar );
		box.AddChild( new Label { Text = "The first launch after an update takes a little longer.", HorizontalAlignment = HorizontalAlignment.Center } );
		Collect();
		Looks = todo.Count;
	}

	public override void _Input( InputEvent e ) => GetViewport().SetInputAsHandled();

	/// <summary> Every 3D shader the code or assets/shaders holds, with a name that finds it again. </summary>
	static IEnumerable<(string Name, string Code, Shader Real)> CodeShaders()
	{
		foreach ( var type in Assembly.GetExecutingAssembly().GetTypes() )
		{
			if ( type.ContainsGenericParameters ) continue;
			foreach ( var f in type.GetFields( BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly ) )
			{
				if ( f.FieldType != typeof( Shader ) && !(f.IsLiteral && f.FieldType == typeof( string )) ) continue;
				string code = null;
				Shader real = null;
				try
				{
					// Constants are read without running the type's static setup; a static Shader runs it.
					if ( !f.IsLiteral ) real = f.GetValue( null ) as Shader;
					code = f.IsLiteral ? (string)f.GetRawConstantValue() : real?.Code;
				}
				catch ( Exception e ) { GD.Print( $"[shaders] {type.Name}.{f.Name}: {e.InnerException?.Message ?? e.Message}" ); }
				if ( code is not null && code.Contains( "shader_type spatial" ) ) yield return ($"{type.Name}.{f.Name}", code, real);
			}
		}
		foreach ( var file in DirAccess.GetFilesAt( "res://assets/shaders" ) )
		{
			var name = file.TrimSuffix( ".remap" );
			if ( name.EndsWith( ".gdshader" ) && GD.Load<Shader>( $"res://assets/shaders/{name}" ) is { } s && s.Code.Contains( "shader_type spatial" ) ) yield return (name, s.Code, s);
		}
	}

	void Collect()
	{
		var byName = new Dictionary<string, ShaderMaterial>();
		var byCode = new Dictionary<string, ShaderMaterial>();
		// The shader objects the game itself draws with, not copies: what is compiled belongs to the object.
		foreach ( var (name, code, real) in CodeShaders().OrderBy( x => x.Real is null ) )
		{
			if ( !byCode.TryGetValue( code, out var m ) ) byCode[code] = m = new ShaderMaterial { Shader = real ?? Shared( code ) };
			byName[name] = m;
		}
		var drawn = new HashSet<Material>();
		if ( ResourceLoader.Exists( RecordPath ) && GD.Load<PackedScene>( RecordPath )?.Instantiate() is { } scene )
		{
			foreach ( var m in scene.GetChildren().OfType<MeshInstance3D>() )
			{
				Material material = m.HasMeta( "shader" ) ? byName.GetValueOrDefault( (string)m.GetMeta( "shader" ) ) : m.MaterialOverride;
				if ( material is null ) continue;
				drawn.Add( material );
				todo.Add( (m.Name, material, m.Mesh ?? ball) );
			}
			scene.Free();
		}
		kept.AddRange( drawn );
		// The shaders no recorded enemy wears (weapons, effects, other areas).
		foreach ( var (name, m) in byName ) if ( drawn.Add( m ) ) { todo.Add( (name, m, ball) ); kept.Add( m ); }
	}

	public override void _Process( double delta )
	{
		frame++;
		foreach ( var (node, born) in shown.ToArray() )
			if ( frame - born > 2 ) { if ( IsInstanceValid( node ) ) node.QueueFree(); shown.RemoveAll( x => x.Node == node ); }
		if ( frame < 3 ) return;   // the screen is up first
		if ( player?.Camera is not { } camera || !IsInstanceValid( camera ) ) { End(); return; }
		if ( next < todo.Count )
		{
			// A handful a frame: their pipelines build side by side on the worker threads.
			for ( var i = 0; i < Batch && next < todo.Count; i++ )
			{
				var (_, material, mesh) = todo[next++];
				var node = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CustomAabb = new Aabb( -Vector3.One, Vector3.One * 2f ), Scale = Vector3.One * (mesh == ball ? 1f : 0.02f) };
				GetTree().CurrentScene.AddChild( node );
				node.GlobalPosition = camera.GlobalPosition - camera.GlobalBasis.Z * 1.5f;
				shown.Add( (node, frame) );
			}
			bar.Value = next / (float)todo.Count;
		}
		else if ( !extrasShown )
		{
			// Whole built things whose meshes are made in code (their own vertex layouts, multimeshes): drawn tiny for a
			// moment too. The liner that falls on the shore (it hitched as it came down, playtest 12/6).
			extrasShown = true;
			var liner = new Node3D { Name = "Prep Liner", Scale = Vector3.One * 0.0005f };
			var body = new StaticBody3D { CollisionLayer = 0, CollisionMask = 0 };
			liner.AddChild( body );
			LinerShell.Build( liner, body, Transform3D.Identity );
			GetTree().CurrentScene.AddChild( liner );
			liner.GlobalPosition = camera.GlobalPosition - camera.GlobalBasis.Z * 1.5f;
			shown.Add( (liner, frame) );
		}
		else if ( shown.Count == 0 ) End();
	}
	bool extrasShown;

	void End()
	{
		Seconds = Clock.Real - began;
		GD.Print( $"[shaders] {todo.Count} looks made ready in {Seconds:0.0} s" );
		Active = false;
		QueueFree();
	}

	public override void _ExitTree() => Active = false;

	// ---- recording the plain materials (--spawnlag --record) ----

	/// <summary> What a plain material's shader depends on: its settings, and which textures it has. </summary>
	static string Key( BaseMaterial3D m )
	{
		if ( keyed is null )
		{
			var list = m.GetPropertyList().Select( p => (Name: (string)p["name"], Type: (Variant.Type)(int)p["type"]) )
				.Where( p => !p.Name.StartsWith( "resource_" ) && p.Name is not ("render_priority" or "next_pass" or "script") ).ToList();
			keyed = list.Where( p => p.Type is Variant.Type.Bool or Variant.Type.Int ).Select( p => p.Name ).ToArray();
			textured = list.Where( p => p.Type == Variant.Type.Object ).Select( p => p.Name ).ToArray();
		}
		var parts = keyed.Select( n => $"{n}={m.Get( n )}" ).Concat( textured.Select( n => $"{n}={m.Get( n ).AsGodotObject() is not null}" ) );
		return string.Join( ",", parts );
	}

	static readonly Dictionary<string, (Material Material, Mesh Mesh, int Surface)> recorded = new();
	static readonly HashSet<(ulong, ulong, int)> looked = new();
	static readonly Dictionary<ulong, string> keys = new();
	static string[] keyed, textured;

	static string KeyOf( Material m )
	{
		if ( keys.TryGetValue( m.GetInstanceId(), out var k ) ) return k;
		return keys[m.GetInstanceId()] = m is BaseMaterial3D b ? Key( b ) : m is ShaderMaterial { Shader: { } sh } ? sh.Code : null;
	}

	/// <summary> The mesh's vertex layout (which channels, and how its triangles are put together): a pipeline is built for each. </summary>
	static string Layout( Mesh mesh, int surface )
	{
		if ( mesh is ArrayMesh am ) return $"{(long)am.SurfaceGetFormat( surface )}/{am.SurfaceGetPrimitiveType( surface )}";
		return $"{mesh.GetClass()}";
	}

	public static void RecordFrom( Node root )
	{
		void Take( Material m, Mesh mesh, int surface )
		{
			for ( ; m is not null; m = m.NextPass )
				if ( looked.Add( (m.GetInstanceId(), mesh.GetInstanceId(), surface) ) && KeyOf( m ) is { } k ) recorded.TryAdd( k + "|" + Layout( mesh, surface ), (m, mesh, surface) );
		}
		foreach ( var n in root.FindChildren( "*", "GeometryInstance3D", true, false ) )
		{
			if ( n is not GeometryInstance3D g ) continue;
			var mesh = g is MeshInstance3D mi ? mi.Mesh : g is MultiMeshInstance3D mm ? mm.Multimesh?.Mesh : null;
			for ( var i = 0; mesh is not null && i < mesh.GetSurfaceCount(); i++ )
			{
				Take( g.MaterialOverlay, mesh, i );
				if ( g.MaterialOverride is { } over ) { Take( over, mesh, i ); continue; }
				Take( (g is MeshInstance3D own && i < own.GetSurfaceOverrideMaterialCount() ? own.GetSurfaceOverrideMaterial( i ) : null) ?? mesh.SurfaceGetMaterial( i ), mesh, i );
			}
		}
	}

	/// <summary> A mesh with one triangle (or line, or point) and the same vertex layout. </summary>
	static Mesh Stub( Mesh mesh, int surface )
	{
		if ( mesh is not ArrayMesh am ) return Cut( mesh.SurfaceGetArrays( surface ), Mesh.PrimitiveType.Triangles, 0 );
		return Cut( am.SurfaceGetArrays( surface ), am.SurfaceGetPrimitiveType( surface ), am.SurfaceGetFormat( surface ) );
	}

	static ArrayMesh Cut( Godot.Collections.Array arrays, Mesh.PrimitiveType kind, Mesh.ArrayFormat format )
	{
		var count = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
		const int keep = 3;
		if ( count < keep ) return null;
		var small = new Godot.Collections.Array();
		small.Resize( (int)Mesh.ArrayType.Max );
		for ( var i = 0; i < arrays.Count; i++ )
		{
			var a = arrays[i];
			if ( a.VariantType == Variant.Type.Nil ) continue;
			if ( i == (int)Mesh.ArrayType.Index ) { small[i] = new[] { 0, 1, 2 }; continue; }
			small[i] = a.VariantType switch
			{
				Variant.Type.PackedVector3Array => a.AsVector3Array()[..keep],
				Variant.Type.PackedVector2Array => a.AsVector2Array()[..keep],
				Variant.Type.PackedColorArray => a.AsColorArray()[..keep],
				Variant.Type.PackedFloat32Array => a.AsFloat32Array()[..(a.AsFloat32Array().Length / count * keep)],
				Variant.Type.PackedFloat64Array => a.AsFloat64Array()[..(a.AsFloat64Array().Length / count * keep)],
				Variant.Type.PackedInt32Array => a.AsInt32Array()[..(a.AsInt32Array().Length / count * keep)],
				Variant.Type.PackedByteArray => a.AsByteArray()[..(a.AsByteArray().Length / count * keep)],
				_ => a,
			};
		}
		// Only the flags (custom channel kinds, compression); the channels themselves come from the arrays.
		var flags = (Mesh.ArrayFormat)((long)format & ~((1L << (int)Mesh.ArrayType.Max) - 1));
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays( kind, small, null, null, flags );
		return mesh.GetSurfaceCount() > 0 ? mesh : null;
	}

	public static void SaveRecord()
	{
		var root = new Node3D { Name = "Materials" };
		var blank = new GradientTexture2D { Width = 4, Height = 4, Gradient = new Gradient() };   // stands in for real textures
		var names = CodeShaders().GroupBy( x => x.Code ).ToDictionary( g => g.Key, g => g.First().Name );
		var plain = new Dictionary<string, Material>();
		var meshes = new Dictionary<string, Mesh>();
		int i = 0, unnamed = 0;
		foreach ( var (key, (m, mesh, surface)) in recorded.OrderBy( x => x.Key, StringComparer.Ordinal ) )
		{
			var layout = Layout( mesh, surface );
			if ( !meshes.TryGetValue( layout, out var stub ) ) meshes[layout] = stub = Stub( mesh, surface );
			if ( stub is null ) continue;
			var node = new MeshInstance3D { Name = $"M{i++}", Mesh = stub };
			if ( m is BaseMaterial3D b )
			{
				if ( !plain.TryGetValue( KeyOf( m ), out var copy ) )
				{
					copy = (BaseMaterial3D)b.Duplicate();
					copy.NextPass = null;
					copy.ResourceName = "";
					foreach ( var name in textured ) if ( copy.Get( name ).AsGodotObject() is Texture2D ) copy.Set( name, blank );
					plain[KeyOf( m )] = copy;
				}
				node.MaterialOverride = copy;
			}
			else if ( names.TryGetValue( KeyOf( m ), out var shader ) ) node.SetMeta( "shader", shader );   // looked up by name, so it is never out of date
			else { unnamed++; i--; node.Free(); continue; }
			root.AddChild( node );
			node.Owner = root;
		}
		var scene = new PackedScene();
		scene.Pack( root );
		var error = ResourceSaver.Save( scene, RecordPath );
		GD.Print( $"[autotest] shaders: recorded {i} looks ({plain.Count} plain materials, {meshes.Count} mesh layouts, {unnamed} with a shader found by no name) ({error})" );
		root.Free();
	}
}
