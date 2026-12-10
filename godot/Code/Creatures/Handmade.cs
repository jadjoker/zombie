using Godot;

/// <summary>
/// The hand-built Blender models (assets/models/creatures/handmade/&lt;name&gt;.glb) the Puffer, Seahorse, Angler and
/// Hermit Crab wear (`--nohandmade`, or the dev menu's "Handmade models" chip, for the old code-built looks on new
/// spawns). The code-built look stays underneath, hidden: its parts still take the hits, move, come off and fly as
/// gore. The model is cut (game_export.py) into pieces, one per old mesh it sits on (named "hm_x_y_z": that mesh's
/// middle, in thousandths of the old look's longest side from its box's middle); each piece hangs on its old mesh, so
/// a jaw that opens, a leg that walks or an eye that is shot out takes its piece of the new model with it.
/// </summary>
public static class Handmade
{
	public static bool On = System.Array.IndexOf( OS.GetCmdlineUserArgs(), "--nohandmade" ) < 0;

	/// <summary> Tools: `--hmdump dir` writes each swapped look's old meshes to dir/&lt;name&gt;.txt (game_export.py cuts by it). </summary>
	static readonly string dumpDir = DumpDir();
	static string DumpDir()
	{
		var args = OS.GetCmdlineUserArgs();
		var i = System.Array.IndexOf( args, "--hmdump" );
		return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
	}

	/// <summary> Tests: pieces hung on an old mesh, and pieces left on the body (no old mesh near). </summary>
	public static int PiecesHung, PiecesLoose;

	/// <summary> A model's own gib pieces (gib_bake.py, cut out of it): handmade/&lt;name&gt;_gibs/. </summary>
	public static string GibsDir( string name ) => $"res://assets/models/creatures/handmade/{name}_gibs/";

	/// <summary> Every piece of each model put on (they hang all over the old look, not under the model's own node). </summary>
	static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Node3D, List<MeshInstance3D>> pieces = new();

	/// <summary> The hit flash on a whole model (0 none, 1 full): a white glow drawn over it. </summary>
	public static void Flash( Node3D model, float amount )
	{
		if ( model is null || !pieces.TryGetValue( model, out var list ) ) return;
		var overlay = Overlay( amount );
		foreach ( var m in list )
			if ( GodotObject.IsInstanceValid( m ) && m.MaterialOverlay != overlay ) m.MaterialOverlay = overlay;
	}

	/// <summary> The hit flash on the pieces hanging on one old mesh (a crab's part). </summary>
	public static void FlashPieces( Node3D old, float amount )
	{
		var overlay = Overlay( amount );
		foreach ( var c in old.GetChildren() )
			if ( c is MeshInstance3D m && m.Name.ToString().StartsWith( "hm_" ) ) m.MaterialOverlay = overlay;
	}

	static readonly StandardMaterial3D[] overlays = new StandardMaterial3D[4];

	static Material Overlay( float amount )
	{
		var level = (int)MathF.Round( MathX.Clamp( amount, 0f, 1f ) * overlays.Length );
		if ( level == 0 ) return null;
		return overlays[level - 1] ??= new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add,
			AlbedoColor = (Colors.White * (0.7f * level / overlays.Length)) with { A = 1f },
		};
	}

	static readonly Dictionary<string, PackedScene> scenes = new();

	/// <summary>
	/// Puts the model on: hides every mesh under `frame` (but not top-level effects, like a thrown hook, or meshes
	/// already hidden, like a warning ring), then sizes the model to the old look's box in `frame`'s space (longest side,
	/// centred; `floor` lines the bottoms up instead) and hangs it on `attach` so it follows the body.
	/// </summary>
	public static Node3D Swap( Node3D frame, Node3D attach, string name, bool floor = false )
	{
		if ( !On || frame is null || attach is null ) return null;
		var path = $"res://assets/models/creatures/handmade/{name}.glb";
		if ( !scenes.TryGetValue( path, out var scene ) )
			scenes[path] = scene = ResourceLoader.Exists( path ) ? GD.Load<PackedScene>( path ) : null;
		if ( scene is null ) return null;

		var toFrame = frame.GlobalTransform.AffineInverse();
		Aabb? old = null;
		var hidden = new List<MeshInstance3D>();
		foreach ( var mesh in frame.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
		{
			if ( mesh.Mesh is null || !mesh.Visible || UnderTopLevel( mesh, frame ) ) continue;
			old = Grow( old, toFrame * mesh.GlobalTransform, mesh.Mesh.GetAabb() );
			Hide( mesh );
			hidden.Add( mesh );
		}
		if ( old is not { } was ) return null;
		if ( dumpDir is not null ) Dump( name, frame, hidden, was, floor );

		var node = scene.Instantiate<Node3D>();
		node.Name = "Handmade";
		attach.AddChild( node );
		// Blender's front (-Y) comes out of glTF as +Z: turn it round to face -Z like the game's creatures.
		var turn = new Basis( Vector3.Up, MathF.PI );
		var toModel = node.GlobalTransform.AffineInverse();
		Aabb? made = null;
		var meshes = node.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().ToList();
		foreach ( var mesh in meshes )
			if ( mesh.Mesh is not null ) made = Grow( made, new Transform3D( turn, Vector3.Zero ) * toModel * mesh.GlobalTransform, mesh.Mesh.GetAabb() );
		if ( made is not { } now ) { node.QueueFree(); return null; }

		var scale = Longest( was.Size ) / MathF.Max( 1e-4f, Longest( now.Size ) );
		var at = was.GetCenter() - now.GetCenter() * scale;
		if ( floor ) at.Y = was.Position.Y - now.Position.Y * scale;
		node.GlobalTransform = frame.GlobalTransform * new Transform3D( turn.Scaled( Vector3.One * scale ), at );
		Restyle( meshes, node.GlobalBasis.Scale.X );
		Hang( meshes, frame, hidden, was );
		pieces.AddOrUpdate( node, meshes );
		return node;
	}

	/// <summary> Each "hm_x_y_z" piece onto the old mesh whose middle is nearest the one in its name (kept where it is). </summary>
	static void Hang( List<MeshInstance3D> pieces, Node3D frame, List<MeshInstance3D> hidden, Aabb was )
	{
		var toFrame = frame.GlobalTransform.AffineInverse();
		var middles = hidden.Select( m => (toFrame * m.GlobalTransform) * m.Mesh.GetAabb().GetCenter() ).ToList();
		var size = Longest( was.Size );
		foreach ( var piece in pieces )
		{
			if ( Middle( piece.Name ) is not { } n ) continue;
			var want = was.GetCenter() + n * size;
			var best = -1;
			var bestD = float.MaxValue;
			for ( var i = 0; i < middles.Count; i++ )
			{
				var d = middles[i].DistanceSquaredTo( want );
				if ( d < bestD ) { bestD = d; best = i; }
			}
			if ( best < 0 || MathF.Sqrt( bestD ) > size * 0.02f ) { PiecesLoose++; continue; }
			piece.Reparent( hidden[best], true );
			PiecesHung++;
		}
	}

	/// <summary> The middle a piece's name gives ("hm_x_y_z", thousandths), or none. </summary>
	static Vector3? Middle( string name )
	{
		var bits = name.Split( '_' );
		if ( bits.Length < 4 || bits[0] != "hm" ) return null;
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		if ( !int.TryParse( bits[1], System.Globalization.NumberStyles.Integer, inv, out var x )
			|| !int.TryParse( bits[2], System.Globalization.NumberStyles.Integer, inv, out var y )
			|| !int.TryParse( bits[3], System.Globalization.NumberStyles.Integer, inv, out var z ) ) return null;
		return new Vector3( x, y, z ) / 1000f;
	}

	/// <summary> Tools: the old meshes in the frame's space: "box px py pz sx sy sz", "floor 0|1", then per mesh
	/// "o index middle(x y z, thousandths as in a piece name) name" and its points "v x y z". </summary>
	static void Dump( string name, Node3D frame, List<MeshInstance3D> hidden, Aabb was, bool floor )
	{
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		string F( float x ) => x.ToString( "0.######", inv );
		string V( Vector3 v ) => $"{F( v.X )} {F( v.Y )} {F( v.Z )}";
		var toFrame = frame.GlobalTransform.AffineInverse();
		var size = Longest( was.Size );
		var sb = new System.Text.StringBuilder( $"box {V( was.Position )} {V( was.Size )}\nfloor {(floor ? 1 : 0)}\n" );
		for ( var k = 0; k < hidden.Count; k++ )
		{
			var m = hidden[k];
			var xf = toFrame * m.GlobalTransform;
			var mid = ((xf * m.Mesh.GetAabb().GetCenter() - was.GetCenter()) / size * 1000f).Round();
			sb.Append( $"o {k} {(int)mid.X} {(int)mid.Y} {(int)mid.Z} {frame.GetPathTo( m ).ToString().Replace( " ", "-" )}\n" );
			for ( var s = 0; s < m.Mesh.GetSurfaceCount(); s++ )
				foreach ( var v in m.Mesh.SurfaceGetArrays( s )[(int)Mesh.ArrayType.Vertex].AsVector3Array() )
					sb.Append( $"v {V( xf * v )}\n" );
		}
		System.IO.Directory.CreateDirectory( dumpDir );
		System.IO.File.WriteAllText( System.IO.Path.Combine( dumpDir, name + ".txt" ), sb.ToString() );
		GD.Print( $"[handmade] dumped {hidden.Count} old meshes of {name}" );
	}

	/// <summary>
	/// An old mesh out of sight without touching Visible (that would hide the pieces hung on it, and code toggles it):
	/// culled at any distance and casting no shadow. (Layers = 0 did it too, but trips a Godot renderer bug about
	/// light pairing when such meshes are freed.)
	/// </summary>
	static void Hide( MeshInstance3D mesh )
	{
		mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		mesh.VisibilityRangeBegin = 1e6f;
		mesh.VisibilityRangeEnd = 0f;
	}

	static bool UnderTopLevel( Node3D n, Node3D frame )
	{
		for ( var p = n; p is not null && p != frame; p = p.GetParent() as Node3D )
			if ( p.TopLevel ) return true;
		return false;
	}

	static Aabb Grow( Aabb? box, Transform3D t, Aabb local )
	{
		var b = box;
		for ( var i = 0; i < 8; i++ )
		{
			var p = t * local.GetEndpoint( i );
			b = b is { } x ? x.Expand( p ) : new Aabb( p, Vector3.Zero );
		}
		return b.Value;
	}

	static float Longest( Vector3 v ) => MathF.Max( v.X, MathF.Max( v.Y, v.Z ) );

	/// <summary> Painted parts (vertex colours, which Godot's glTF import leaves off) show their paint; the crab's shell
	/// materials (magenta*) also get the game's chitin skin, box-projected, under the wet coat the other crab has. </summary>
	static void Restyle( List<MeshInstance3D> meshes, float worldScale )
	{
		StandardMaterial3D chitin = null;
		var done = new Dictionary<(Material, bool), Material>();
		foreach ( var mesh in meshes )
		{
			if ( mesh.Mesh is not ArrayMesh am ) continue;
			for ( var s = 0; s < am.GetSurfaceCount(); s++ )
			{
				if ( am.SurfaceGetMaterial( s ) is not StandardMaterial3D src ) continue;
				var painted = (am.SurfaceGetFormat( s ) & Mesh.ArrayFormat.FormatColor) != 0;
				var shell = src.ResourceName.StartsWith( "magenta" );
				if ( !painted && !shell ) continue;
				if ( !done.TryGetValue( (src, painted), out var m ) )
				{
					var c = (StandardMaterial3D)src.Duplicate();
					c.VertexColorUseAsAlbedo = painted;
					if ( shell )
					{
						chitin ??= Shapes.Material( Colors.White, "chitin" );
						c.AlbedoTexture = chitin.AlbedoTexture;
						c.NormalEnabled = chitin.NormalTexture is not null;
						c.NormalTexture = chitin.NormalTexture;
						c.RoughnessTexture = chitin.RoughnessTexture;
						c.Roughness = 1f;
						c.Uv1Triplanar = true;
						c.Uv1Scale = Vector3.One * 0.8f * worldScale;
						Shapes.Sheen( c, 0.45f, 0.25f );
					}
					done[(src, painted)] = m = c;
				}
				mesh.SetSurfaceOverrideMaterial( s, m );
			}
		}
	}
}
