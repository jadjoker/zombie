using Godot;

/// <summary>
/// One enemy alone on open sand, held still, pictured from the front, front three-quarter, side, back and above
/// (model comparisons: `--onemodel Crab --shots dir [--aiparts v3] [--dist 2.6]`). Pictures are named
/// &lt;kind&gt;_&lt;angle&gt;.png.
/// </summary>
public partial class AutoTest
{
	async Task OneModelTest( string kindName )
	{
		DevFlags.FreezeEnemies = true;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		await Wait( 0.5f );
		if ( !Enum.TryParse<WaveDirector.EnemyKind>( kindName, true, out var kind ) ) { Check( false, $"no enemy kind {kindName}" ); Done(); return; }
		var args = OS.GetCmdlineUserArgs();
		var di = Array.IndexOf( args, "--dist" );
		var dist = di >= 0 && di + 1 < args.Length && float.TryParse( args[di + 1], System.Globalization.CultureInfo.InvariantCulture, out var d ) ? d : 1.9f;
		JunkCrab.TestHue = Squilien.TestHue = Bloober.TestHue = 0.42f;   // same colour every run
		Bloober.StillPose = Array.IndexOf( args, "--still" ) >= 0;

		var (spot, yaw) = OpenLane( 18f );
		var ahead = new Vector3( -MathF.Sin( MathX.Rad( yaw ) ), 0f, -MathF.Cos( MathX.Rad( yaw ) ) );
		var right = ahead.Cross( Vector3.Up );
		var at = Nav.Closest( player, spot + ahead * 13f );
		// A Bloober comes as a six-pack of eels: one eel alone, at swimming height.
		Node3D enemy = kind == WaveDirector.EnemyKind.Bloober ? Bloober.Spawn( GetTree().CurrentScene, at + Vector3.Up * 1.2f, 400f, spot - at )
			: WaveDirector.Current.SpawnAt( kind, at + Vector3.Up * 0.3f, spot ) as Node3D;
		if ( enemy is null ) { Check( false, $"{kind} did not spawn" ); Done(); return; }
		await Wait( 1.2f );
		// The Kraken burrows up first: let it come up, then hold it still; frame its big head from further back.
		if ( enemy is Kraken kr )
		{
			DevFlags.FreezeEnemies = false;
			for ( var waited = 0f; waited < 12f && kr.State != Kraken.Mode.Idle; waited += 0.25f ) await Wait( 0.25f );
			await Wait( 1.5f );
			DevFlags.FreezeEnemies = true;
			if ( di < 0 ) dist = 11f;
		}

		// The spawner turns it a random way: take its front from its own basis (Godot forward, -Z).
		var front = (-enemy.GlobalBasis.Z).Flat().Normalized();
		right = front.Cross( Vector3.Up );
		// The squilien floats with its tentacles hanging under the bell: frame both, from further back.
		var tall = kind == WaveDirector.EnemyKind.Squilien;
		if ( tall && di < 0 ) dist = 2.5f;
		var c = enemy is Kraken kk ? kk.BrainPosition + Vector3.Down * 2.2f : enemy.GlobalPosition + Vector3.Up * (tall ? -0.25f : 0.35f);
		var views = new (string Name, Vector3 Dir, float Up)[]
		{
			("front", front, 0.25f),
			("front34", (front + right).Normalized(), 0.35f),
			("side", right, 0.2f),
			("back34", (-front - right).Normalized(), 0.4f),
			("top", (front * 0.3f).Normalized() * 0.3f, 1.4f),
		};
		var name = kind.ToString().ToLowerInvariant();
		var dumpAt = Array.IndexOf( args, "--dumpparts" );
		if ( dumpAt >= 0 && dumpAt + 1 < args.Length && enemy is Squilien sq ) DumpParts( sq, args[dumpAt + 1] );
		if ( dumpAt >= 0 && dumpAt + 1 < args.Length && enemy is Bloober eel ) DumpBloober( eel, args[dumpAt + 1] );
		if ( dumpAt >= 0 && dumpAt + 1 < args.Length && enemy is JunkCrab crab && enemy.GetType() == typeof( JunkCrab ) ) DumpCrab( crab, args[dumpAt + 1] );
		if ( dumpAt >= 0 && dumpAt + 1 < args.Length && enemy is not (Squilien or Bloober) && enemy.GetType() != typeof( JunkCrab ) ) DumpLook( enemy, front, args[dumpAt + 1] );
		if ( enemy is PartCreature pc )
		{
			var (share, pair) = pc.ClipReport();
			GD.Print( $"[autotest] clip {name} {JunkCrab.AiParts}: worst {share:P0} ({pair})" );
		}
		foreach ( var (view, dir, up) in views )
		{
			FreeView( c + dir * dist + Vector3.Up * up * dist, c );
			await Wait( 0.35f );
			await Shot( $"{name}_{view}" );
		}
		Done();
	}

	/// <summary> The eel for whole-body slicing: every mesh a model replaces ("o" slice name, "m" that mesh's world
	/// transform, its triangles in world space), then the eye balls ("o eye_0", "m", "p" the head mesh's transform). </summary>
	static void DumpBloober( Bloober eel, string path )
	{
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		string F( float x ) => x.ToString( "0.######", inv );
		string V( Vector3 v ) => $"{F( v.X )} {F( v.Y )} {F( v.Z )}";
		var sb = new System.Text.StringBuilder();
		void Mesh( string name, MeshInstance3D mi, Node3D parent )
		{
			var g = mi.GlobalTransform;
			sb.Append( $"o {name}\nm {V( g.Basis.X )} {V( g.Basis.Y )} {V( g.Basis.Z )} {V( g.Origin )}\n" );
			if ( parent is not null )
			{
				var p = parent.GlobalTransform;
				sb.Append( $"p {V( p.Basis.X )} {V( p.Basis.Y )} {V( p.Basis.Z )} {V( p.Origin )}\n" );
			}
			var baseIndex = 0;
			for ( var surface = 0; surface < mi.Mesh.GetSurfaceCount(); surface++ )
			{
				var arrays = mi.Mesh.SurfaceGetArrays( surface );
				var verts = arrays[(int)global::Godot.Mesh.ArrayType.Vertex].AsVector3Array();
				var index = arrays[(int)global::Godot.Mesh.ArrayType.Index].AsInt32Array();
				foreach ( var v in verts ) sb.Append( $"v {V( g * v )}\n" );
				if ( index.Length == 0 ) index = Enumerable.Range( 0, verts.Length ).ToArray();
				for ( var i = 0; i + 2 < index.Length; i += 3 )
					sb.Append( $"f {baseIndex + index[i]} {baseIndex + index[i + 2]} {baseIndex + index[i + 1]}\n" );
				baseIndex += verts.Length;
			}
		}
		MeshInstance3D head = null;
		foreach ( var (key, mi) in eel.SliceMeshes() )
		{
			if ( mi.Mesh is null ) continue;
			Mesh( key, mi, null );
			if ( head is null && key.StartsWith( "s0_" ) && mi.Name.ToString() == "Head" ) head = mi;
		}
		for ( var e = 0; e < eel.EyeBalls.Count; e++ ) Mesh( $"eye_{e}", eel.EyeBalls[e], head );
		System.IO.File.WriteAllText( path, sb.ToString() );
		GD.Print( $"[autotest] dumped bloober parts to {path}" );
	}

	/// <summary> The crab for whole-body slicing: each sculpted mesh ("o" slice name, "m" its world transform, triangles
	/// in world space), then every mesh built in code as "x_N" (eyes, stalks, barrel: the slicer drops faces there). </summary>
	static void DumpCrab( JunkCrab crab, string path )
	{
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		string F( float x ) => x.ToString( "0.######", inv );
		string V( Vector3 v ) => $"{F( v.X )} {F( v.Y )} {F( v.Z )}";
		var sb = new System.Text.StringBuilder();
		void Mesh( string name, MeshInstance3D mi )
		{
			var g = mi.GlobalTransform;
			sb.Append( $"o {name}\nm {V( g.Basis.X )} {V( g.Basis.Y )} {V( g.Basis.Z )} {V( g.Origin )}\n" );
			var baseIndex = 0;
			for ( var surface = 0; surface < mi.Mesh.GetSurfaceCount(); surface++ )
			{
				var arrays = mi.Mesh.SurfaceGetArrays( surface );
				var verts = arrays[(int)global::Godot.Mesh.ArrayType.Vertex].AsVector3Array();
				var index = arrays[(int)global::Godot.Mesh.ArrayType.Index].AsInt32Array();
				foreach ( var v in verts ) sb.Append( $"v {V( g * v )}\n" );
				if ( index.Length == 0 ) index = Enumerable.Range( 0, verts.Length ).ToArray();
				for ( var i = 0; i + 2 < index.Length; i += 3 )
					sb.Append( $"f {baseIndex + index[i]} {baseIndex + index[i + 2]} {baseIndex + index[i + 1]}\n" );
				baseIndex += verts.Length;
			}
		}
		foreach ( var (key, mi) in crab.SliceMeshes() ) if ( mi.Mesh is not null ) Mesh( key, mi );
		var n = 0;
		foreach ( var mi in crab.CodeMeshes() ) if ( mi.IsVisibleInTree() ) Mesh( $"x_{n++}", mi );
		System.IO.File.WriteAllText( path, sb.ToString() );
		GD.Print( $"[autotest] dumped crab parts to {path}" );
	}

	/// <summary> Whole-body slicing (`--dumpparts file`): each model holder's world transform and its meshes' triangles in
	/// world space (counter-clockwise front faces), as plain text: "o name", "m" basis x, y, z columns then origin, "v x y z", "f a b c" (0-based, per object). </summary>
	static void DumpParts( Squilien sq, string path )
	{
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		string F( float x ) => x.ToString( "0.######", inv );
		string V( Vector3 v ) => $"{F( v.X )} {F( v.Y )} {F( v.Z )}";
		var sb = new System.Text.StringBuilder();
		foreach ( var (partName, node) in sq.SliceHolders() )
		{
			var g = node.GlobalTransform;
			sb.Append( $"o {partName}\nm {V( g.Basis.X )} {V( g.Basis.Y )} {V( g.Basis.Z )} {V( g.Origin )}\n" );
			// Holders placed by the code (eyes): their parent too, so a new placement can be written relative to it.
			if ( partName.StartsWith( "eye" ) && node.GetParent() is Node3D parent )
			{
				var p = parent.GlobalTransform;
				sb.Append( $"p {V( p.Basis.X )} {V( p.Basis.Y )} {V( p.Basis.Z )} {V( p.Origin )}\n" );
			}
			var baseIndex = 0;
			foreach ( var mi in node.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
			{
				if ( mi.Mesh is null ) continue;
				var xf = mi.GlobalTransform;
				for ( var surface = 0; surface < mi.Mesh.GetSurfaceCount(); surface++ )
				{
					var arrays = mi.Mesh.SurfaceGetArrays( surface );
					var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
					var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
					foreach ( var v in verts ) sb.Append( $"v {V( xf * v )}\n" );
					if ( index.Length == 0 ) index = Enumerable.Range( 0, verts.Length ).ToArray();
					for ( var i = 0; i + 2 < index.Length; i += 3 )
						// Godot winds front faces clockwise; flipped here for Blender (and glTF) counter-clockwise.
						sb.Append( $"f {baseIndex + index[i]} {baseIndex + index[i + 2]} {baseIndex + index[i + 1]}\n" );
					baseIndex += verts.Length;
				}
			}
		}
		System.IO.File.WriteAllText( path, sb.ToString() );
		GD.Print( $"[autotest] dumped squilien parts to {path}" );
	}
	/// <summary> Any other enemy as it looks (`--dumpparts file`), for whole-model concept renders: "front x y z", then each
	/// visible mesh as "o name", "c r g b" (its albedo), "v x y z" (world space) and "f a b c" (counter-clockwise). </summary>
	static void DumpLook( Node3D enemy, Vector3 front, string path )
	{
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		string F( float x ) => x.ToString( "0.######", inv );
		string V( Vector3 v ) => $"{F( v.X )} {F( v.Y )} {F( v.Z )}";
		var sb = new System.Text.StringBuilder( $"front {V( front )}\n" );
		var n = 0;
		// Rigs some mobs hang off the scene root (spider, shark): any Node3D field outside the enemy's own tree.
		var roots = new List<Node3D> { enemy };
		foreach ( var fi in enemy.GetType().GetFields( System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.FlattenHierarchy ) )
			if ( fi.GetValue( enemy ) is Node3D nd && GodotObject.IsInstanceValid( nd ) && nd.IsInsideTree() && !enemy.IsAncestorOf( nd ) && nd != enemy && !roots.Any( r => r.IsAncestorOf( nd ) ) && nd.GlobalPosition.DistanceTo( enemy.GlobalPosition ) < 8f )
				roots.Add( nd );
		foreach ( var mi in roots.SelectMany( r => r.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().Prepend( r as MeshInstance3D ) ).Where( m => m is not null ).Distinct() )
		{
			if ( mi.Mesh is null || !mi.IsVisibleInTree() ) continue;
			var xf = mi.GlobalTransform;
			for ( var surface = 0; surface < mi.Mesh.GetSurfaceCount(); surface++ )
			{
				if ( mi.Mesh is ArrayMesh am && am.SurfaceGetPrimitiveType( surface ) != Mesh.PrimitiveType.Triangles ) continue;
				var col = (mi.GetActiveMaterial( surface ) as BaseMaterial3D)?.AlbedoColor ?? new Color( 0.6f, 0.6f, 0.6f );
				var arrays = mi.Mesh.SurfaceGetArrays( surface );
				var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
				var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
				if ( index.Length == 0 ) index = Enumerable.Range( 0, verts.Length ).ToArray();
				sb.Append( $"o m{n++}_{mi.Name}\nc {F( col.R )} {F( col.G )} {F( col.B )}\n" );
				foreach ( var v in verts ) sb.Append( $"v {V( xf * v )}\n" );
				for ( var i = 0; i + 2 < index.Length; i += 3 ) sb.Append( $"f {index[i]} {index[i + 2]} {index[i + 1]}\n" );
			}
		}
		System.IO.File.WriteAllText( path, sb.ToString() );
		GD.Print( $"[autotest] dumped {n} meshes to {path}" );
	}
}
