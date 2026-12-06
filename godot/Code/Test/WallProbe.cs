using Godot;

/// <summary>
/// --wallprobe (issue #66: invisible walls on the shore's hills): every solid the player can bump (World layer) other
/// than the sea floor, its collision box against the box of what is drawn for it. Lists solids with nothing drawn, or
/// whose collision reaches well past what is drawn, by name; then walks the hills and checks nothing stops the player
/// more than half a metre from anything drawn.
/// </summary>
public partial class AutoTest
{
	async Task WallProbeTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 1f );
		var found = new List<(string Name, Vector3 At, string Why, float Over)>();
		foreach ( var n in GetTree().CurrentScene.FindChildren( "*", "CollisionObject3D", true, false ) )
		{
			if ( n is not CollisionObject3D body || (body.CollisionLayer & (Layers.World | Layers.Plant)) == 0 ) continue;
			if ( body.Name == "Sea Floor" || body is CharacterBody3D || body is RigidBody3D || body is Area3D ) continue;
			var shapes = body.FindChildren( "*", "CollisionShape3D", true, false ).OfType<CollisionShape3D>().Where( s => !s.Disabled && s.Shape is not null ).ToList();
			if ( shapes.Count == 0 ) continue;
			Aabb? hit = null;
			foreach ( var s in shapes )
			{
				var box = s.GlobalTransform * s.Shape.GetDebugMesh().GetAabb();
				hit = hit is { } h ? h.Merge( box ) : box;
			}
			// What is drawn: meshes under the body, or under its parent (props often hang the body beside the mesh).
			var own = body.FindChildren( "*", "VisualInstance3D", true, false ).Count > 0;
			var owner = own ? body : body.GetParent() as Node3D ?? body;
			Aabb? seen = null;
			foreach ( var v in owner.FindChildren( "*", "VisualInstance3D", true, false ).OfType<VisualInstance3D>() )
			{
				if ( !v.IsVisibleInTree() || v is Light3D || v is GpuParticles3D || v is CpuParticles3D ) continue;
				var box = v.GlobalTransform * v.GetAabb();
				if ( box.Size.LengthSquared() < 1e-6f ) continue;
				seen = seen is { } s2 ? s2.Merge( box ) : box;
			}
			var at = hit.Value.GetCenter();
			var kinds = string.Join( "+", shapes.Select( s => s.Shape.GetType().Name.Replace( "Shape3D", "" ) ).Distinct() );
			var layer = (body.CollisionLayer & Layers.World) != 0 ? "world" : "plant";
			var path = $"{owner.Name}/{body.Name} [{kinds}, {layer}]";
			if ( seen is null ) { found.Add( (path, at, $"nothing drawn, collision {hit.Value.Size.X:0.0}x{hit.Value.Size.Y:0.0}x{hit.Value.Size.Z:0.0} m", hit.Value.Size.Length()) ); continue; }
			var g = seen.Value.Grow( 0.4f );
			var over = MathF.Max( 0f, MathF.Max( g.Position.X - hit.Value.Position.X, hit.Value.End.X - g.End.X ) );
			over = MathF.Max( over, MathF.Max( g.Position.Z - hit.Value.Position.Z, hit.Value.End.Z - g.End.Z ) );
			over = MathF.Max( over, hit.Value.End.Y - g.End.Y );
			if ( over > 0.5f ) found.Add( (path, at, $"collision reaches {over:0.0} m past what is drawn", over) );
			if ( over > 0.5f || body.Name == "Edge" ) GD.Print( $"[autotest] wallprobe: detail {body.GetPath()}: collision {hit.Value.Position.X:0.0},{hit.Value.Position.Y:0.0},{hit.Value.Position.Z:0.0} size {hit.Value.Size.X:0.0}x{hit.Value.Size.Y:0.0}x{hit.Value.Size.Z:0.0}; drawn {g.Position.X:0.0},{g.Position.Y:0.0},{g.Position.Z:0.0} size {g.Size.X:0.0}x{g.Size.Y:0.0}x{g.Size.Z:0.0}" );
		}
		GD.Print( $"[autotest] wallprobe: {found.Count} suspect solids" );
		foreach ( var g in found.GroupBy( f => System.Text.RegularExpressions.Regex.Replace( f.Name, @"\d+", "#" ) ).OrderByDescending( g => g.Count() ) )
		{
			var worst = g.OrderByDescending( f => f.Over ).First();
			var hills = g.Count( f => new Vector2( f.At.X, f.At.Z ).Length() > SeaTerrain.FlatRadius );
			GD.Print( $"[autotest] wallprobe:   {g.Key} x{g.Count()} ({hills} on the hills): {worst.Why}, e.g. at {worst.At.X:0},{worst.At.Y:0},{worst.At.Z:0}" );
		}
		// Plant and rock solids that no longer match their prop (moved, hidden or freed after the colliders were made).
		var owned = new HashSet<Node>();
		var propOf = new Dictionary<Node, Node3D>();
		int moved = 0, hidden = 0;
		foreach ( var prop in GetTree().CurrentScene.FindChildren( "*", "Node3D", true, false ).OfType<Node3D>() )
		{
			if ( !prop.HasMeta( VegetationColliders.SolidMeta ) || prop.GetMeta( VegetationColliders.SolidMeta ).AsGodotObject() is not Node3D solid || !IsInstanceValid( solid ) ) continue;
			owned.Add( solid );
			propOf[solid] = prop;
			var gap = solid.GlobalPosition.DistanceTo( prop.GlobalPosition );
			if ( gap > 0.2f ) { moved++; if ( moved <= 5 ) GD.Print( $"[autotest] wallprobe: moved {prop.Name} ({Level.Kind( prop )}) {gap:0.0} m from its solid, at {prop.GlobalPosition.X:0},{prop.GlobalPosition.Z:0}" ); }
			if ( !prop.IsVisibleInTree() ) { hidden++; if ( hidden <= 5 ) GD.Print( $"[autotest] wallprobe: hidden {prop.Name} ({Level.Kind( prop )}) still solid at {prop.GlobalPosition.X:0},{prop.GlobalPosition.Z:0}" ); }
		}
		var orphans = GetTree().CurrentScene.FindChildren( "* Solid", "StaticBody3D", true, false ).Where( b => !owned.Contains( b ) ).ToList();
		GD.Print( $"[autotest] wallprobe: plant solids: {owned.Count} with a prop, {moved} moved off it, {hidden} on a hidden prop, {orphans.Count} with no prop" );
		foreach ( var o in orphans.Take( 8 ) ) GD.Print( $"[autotest] wallprobe:   no prop: {o.GetPath()} at {((Node3D)o).GlobalPosition.X:0},{((Node3D)o).GlobalPosition.Z:0}" );

		// Walk the hills: a player-sized capsule, feet a step up off the ground, slides 0.3 m at a time along lines out
		// from the basin. Anything it hits there is a wall the player meets (a 45 degree slope rises less than the step).
		var shapeNode = player.FindChildren( "*", "CollisionShape3D", false, false ).OfType<CollisionShape3D>().FirstOrDefault( c => !c.Disabled );
		var capsule = shapeNode?.Shape as CapsuleShape3D ?? new CapsuleShape3D { Radius = 0.4f, Height = 1.8f };
		var space = player.GetWorld3D().DirectSpaceState;
		var query = new PhysicsShapeQueryParameters3D { Shape = capsule, CollisionMask = Layers.World | Layers.Plant, Margin = 0.01f };
		var blocks = new Dictionary<string, (int Count, Vector3 At, float Slope)>();
		var steep = 0; var steps = 0;
		var half = SeaTerrain.HalfSize - 6f;
		for ( var a = 0; a < 72; a++ )
		{
			var dir = new Vector3( MathF.Cos( a * MathF.Tau / 72f ), 0f, MathF.Sin( a * MathF.Tau / 72f ) );
			for ( var r = SeaTerrain.FlatRadius - 2f; r < half; r += 0.3f )
			{
				var p = dir * r;
				var ground = SeaTerrain.HeightAt( p.X, p.Z );
				var ahead = p + dir * 0.3f;
				var rise = SeaTerrain.HeightAt( ahead.X, ahead.Z ) - ground;
				var slope = MathX.Deg( MathF.Atan2( rise, 0.3f ) );
				steps++;
				if ( slope > player.GroundAngle - 5f ) { steep++; continue; }
				query.Transform = new Transform3D( Basis.Identity, new Vector3( p.X, ground + player.StepHeight + capsule.Height / 2f, p.Z ) );
				query.Motion = dir * 0.3f;
				var frac = space.CastMotion( query );
				if ( frac[0] >= 1f ) continue;
				// What did it meet?
				query.Transform = new Transform3D( Basis.Identity, query.Transform.Origin + query.Motion * frac[1] );
				query.Motion = Vector3.Zero;
				var rest = space.GetRestInfo( query );
				if ( rest.Count == 0 ) continue;
				var col = GodotObject.InstanceFromId( rest["collider_id"].AsUInt64() ) as Node;
				var contact = rest["point"].AsVector3();
				// The prop it belongs to, and how far the contact is from anything drawn of it.
				var prop = col is null ? null : propOf.TryGetValue( col, out var pp ) ? pp : col.GetParent() as Node3D;
				var kind = prop is null ? col?.Name.ToString() ?? "?" : prop.Name == "Sea Terrain" ? "Sea Floor" : $"{Level.Kind( prop )} {(prop.HasMeta( "model" ) ? ((string)prop.GetMeta( "model" )).GetFile().GetBaseName() : prop.Name.ToString())}";
				var gap = prop is null || col.Name == "Sea Floor" ? 0f : DrawnGap( prop, contact );
				kind = System.Text.RegularExpressions.Regex.Replace( kind, @"\d+", "#" );
				var bad = gap > 0.3f;
				blocks[kind] = blocks.TryGetValue( kind, out var b ) ? (b.Count + 1, bad && b.Slope < 0.3f ? contact : b.At, MathF.Max( b.Slope, gap )) : (1, contact, gap);
			}
		}
		GD.Print( $"[autotest] wallprobe: walk the hills: {steps} steps, {steep} too steep to climb ({100f * steep / steps:0.0}%), blocked by:" );
		foreach ( var (k, v) in blocks.OrderByDescending( b => b.Value.Count ).Take( 20 ) )
			GD.Print( $"[autotest] wallprobe:   {k} x{v.Count}, worst {v.Slope:0.00} m from anything drawn, e.g. at {v.At.X:0},{v.At.Y:0},{v.At.Z:0}" );
		var walls = blocks.Where( b => b.Value.Slope > 0.5f ).ToList();
		Check( walls.Count == 0, $"invisible walls on the hills: {string.Join( ", ", walls.Select( w => $"{w.Key} ({w.Value.Slope:0.0} m out)" ) )}" );
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	
	}

	/// <summary> How far a point is from the nearest triangle drawn for a prop (its meshes, in the world). </summary>
	static float DrawnGap( Node3D prop, Vector3 point )
	{
		var best = float.MaxValue;
		foreach ( var mi in prop.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().Append( prop as MeshInstance3D ) )
		{
			if ( mi?.Mesh is null || !mi.IsVisibleInTree() ) continue;
			var t = mi.GlobalTransform;
			var faces = mi.Mesh.GetFaces();
			for ( var i = 0; i + 2 < faces.Length; i += 3 )
			{
				var d = TriangleDistance( point, t * faces[i], t * faces[i + 1], t * faces[i + 2] );
				if ( d < best ) best = d;
			}
		}
		return best == float.MaxValue ? 99f : best;
	}

	static float TriangleDistance( Vector3 p, Vector3 a, Vector3 b, Vector3 c )
	{
		var n = (b - a).Cross( c - a );
		if ( n.LengthSquared() < 1e-12f ) return p.DistanceTo( a );
		n = n.Normalized();
		var onPlane = p - n * (p - a).Dot( n );
		bool Inside( Vector3 x, Vector3 y ) => (y - x).Cross( onPlane - x ).Dot( n ) >= 0f;
		if ( Inside( a, b ) && Inside( b, c ) && Inside( c, a ) ) return p.DistanceTo( onPlane );
		static Vector3 Closest( Vector3 p, Vector3 x, Vector3 y ) { var t = Mathf.Clamp( (p - x).Dot( y - x ) / MathF.Max( 1e-12f, (y - x).LengthSquared() ), 0f, 1f ); return x + (y - x) * t; }
		return MathF.Min( p.DistanceTo( Closest( p, a, b ) ), MathF.Min( p.DistanceTo( Closest( p, b, c ) ), p.DistanceTo( Closest( p, c, a ) ) ) );
	}
}
