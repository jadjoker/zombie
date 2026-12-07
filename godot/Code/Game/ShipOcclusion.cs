using Godot;

/// <summary>
/// The ship stage's draw cost (user's ask 12/7, fps in the ship). Inside the sealed liner the whole shore still drew
/// behind the hull (junk piles, signs, dressing: up to 7000 draw calls a frame), and the sun's shadow pass drew it all
/// again. While the ship is the stage this turns the ship's big opaque faces into an occluder (Godot's occlusion
/// culling), so what is behind its walls is skipped, and turns the sun's shadows off (nothing outside is seen to cast
/// them). Leaving the ship stage puts both back. Test: --shipperf (needs a window).
/// </summary>
public partial class ShipOcclusion : Node
{
	/// <summary> Faces smaller than this (m², world) are left out of the occluder: furniture and trim hide little. </summary>
	public static float MinFace = 0.3f;
	public static ShipOcclusion Current { get; private set; }
	public int Triangles { get; private set; }
	readonly List<DirectionalLight3D> suns = new();
	/// <summary> Past the murk's end (plus this) outside things are not drawn at all; the fog hides them anyway. </summary>
	public const float PastFog = 12f;
	public float FarOut { get; private set; }
	public int Ranged => ranged.Count;
	readonly List<GeometryInstance3D> ranged = new();
	OccluderInstance3D occluder;
	Viewport viewport;
	bool wasCulling;

	public static void Add( Node3D level )
	{
		if ( GodotObject.IsInstanceValid( Current ) ) Current.Free();   // now: it puts the sun shadows back first
		if ( ShipWreck.Root is not { } ship ) return;
		var node = new ShipOcclusion { Name = "Ship Occlusion" };
		level.AddChild( node );
		node.Build( level, ship );
	}

	void Build( Node3D level, Node3D ship )
	{
		Current = this;
		var verts = new List<Vector3>();
		var index = new List<int>();
		foreach ( var m in ship.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
		{
			if ( m.Mesh is not ArrayMesh mesh || !m.IsVisibleInTree() ) continue;
			var xf = m.GlobalTransform;
			for ( var s = 0; s < mesh.GetSurfaceCount(); s++ )
			{
				var mat = m.MaterialOverride ?? m.GetSurfaceOverrideMaterial( s ) ?? mesh.SurfaceGetMaterial( s );
				if ( mat is not BaseMaterial3D bm || bm.Transparency != BaseMaterial3D.TransparencyEnum.Disabled || bm.EmissionEnabled ) continue;
				if ( mesh.SurfaceGetPrimitiveType( s ) != Mesh.PrimitiveType.Triangles ) continue;
				var arrays = mesh.SurfaceGetArrays( s );
				var v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
				var ix = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
				var count = ix.Length > 0 ? ix.Length : v.Length;
				for ( var t = 0; t + 2 < count; t += 3 )
				{
					var a = xf * v[ix.Length > 0 ? ix[t] : t];
					var b = xf * v[ix.Length > 0 ? ix[t + 1] : t + 1];
					var c = xf * v[ix.Length > 0 ? ix[t + 2] : t + 2];
					if ( (b - a).Cross( c - a ).Length() * 0.5f < MinFace ) continue;
					var at = verts.Count;
					verts.Add( a ); verts.Add( b ); verts.Add( c );
					index.Add( at ); index.Add( at + 1 ); index.Add( at + 2 );
				}
			}
		}
		Triangles = index.Count / 3;
		var shape = new ArrayOccluder3D();
		shape.SetArrays( verts.ToArray(), index.ToArray() );
		occluder = new OccluderInstance3D { Name = "Ship Occluder", Occluder = shape };
		AddChild( occluder );   // under a plain Node its transform is the world one; it goes with this node
		viewport = GetViewport();
		wasCulling = viewport.UseOcclusionCulling;
		viewport.UseOcclusionCulling = true;
		foreach ( var d in level.FindChildren( "*", "DirectionalLight3D", true, false ).OfType<DirectionalLight3D>() )
			if ( d.ShadowEnabled ) { d.ShadowEnabled = false; suns.Add( d ); }
		// Outside the hull: nothing past the fog's end is drawn (seen through the windows it was only murk).
		var env = level.FindChildren( "*", "WorldEnvironment", true, false ).OfType<WorldEnvironment>().FirstOrDefault()?.Environment;
		if ( env is { FogEnabled: true } )
		{
			FarOut = env.FogDepthEnd + PastFog;
			foreach ( var g in level.FindChildren( "*", "GeometryInstance3D", true, false ).OfType<GeometryInstance3D>() )
			{
				if ( g.VisibilityRangeEnd > 0f || ship.IsAncestorOf( g ) || g.GetParent() is SeaTerrain || IsMob( g ) ) continue;
				g.VisibilityRangeEnd = FarOut;
				ranged.Add( g );
			}
		}
		GD.Print( $"[ship] occluder {Triangles} faces, {suns.Count} sun shadows off, {ranged.Count} outside things drawn to {FarOut:0} m" );
	}

	static bool IsMob( Node n )
	{
		for ( ; n is not null; n = n.GetParent() ) if ( n is Creature || n is PlayerController ) return true;
		return false;
	}

	public override void _Process( double delta )
	{
		if ( !(AreaTwo.Active && AreaTwo.ShipLevel) || !GodotObject.IsInstanceValid( ShipWreck.Root ) ) QueueFree();
	}

	public override void _ExitTree()
	{
		if ( Current == this ) Current = null;
		foreach ( var d in suns ) if ( GodotObject.IsInstanceValid( d ) ) d.ShadowEnabled = true;
		suns.Clear();
		foreach ( var g in ranged ) if ( GodotObject.IsInstanceValid( g ) ) g.VisibilityRangeEnd = 0f;
		ranged.Clear();
		if ( GodotObject.IsInstanceValid( viewport ) ) viewport.UseOcclusionCulling = wasCulling;
	}
}
