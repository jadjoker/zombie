using Godot;

/// <summary>
/// The navmesh (s&box Scene.NavMesh, agent height 64, radius 16, step 18, slope 40): baked at runtime from the
/// level's static colliders.
/// </summary>
public static class Nav
{
	public static NavigationRegion3D Region { get; private set; }

	public static void Bake( Node3D level )
	{
		level.AddToGroup( "navmesh_source" );
		// Baked again when the level changes (the teleporter): the old region goes.
		if ( Region is not null && GodotObject.IsInstanceValid( Region ) ) { Region.GetParent()?.RemoveChild( Region ); Region.Free(); }
		var mesh = new NavigationMesh
		{
			// s&box 64 / 16 / 18 inches, snapped to whole cells the way Godot snaps them anyway (it warned on every bake).
			AgentHeight = 1.7f,    // 64 in = 1.63 m, up to 17 cells of 0.1
			AgentRadius = 0.5f,    // 16 in = 0.41 m, up to 5 cells of 0.1
			AgentMaxClimb = 0.4f,  // 18 in = 0.46 m, down to 4 cells of 0.1
			AgentMaxSlope = 40f,
			CellSize = 0.1f,
			// 0.1 m steps: the baker keeps 8191 steps of height, so 0.05 m capped it at 409 m and squashed the water
			// level's dock (813 m up) onto a phantom floor at 409 m that spawns snapped to.
			CellHeight = 0.1f,
			GeometryParsedGeometryType = NavigationMesh.ParsedGeometryType.StaticColliders,
			GeometryCollisionMask = Layers.World | Layers.Plant,   // enemies walk round the solid plants and rocks too
			GeometrySourceGeometryMode = NavigationMesh.SourceGeometryMode.GroupsWithChildren,
			GeometrySourceGroupName = "navmesh_source",
		};
		// The ship stage is sealed inside the liner: bake only round it. The whole seabed's polygons made every
		// closest point (about 1.4 ms) and path search (about 4 ms) slow, since both look through all of them (12/9).
		var wasShip = shipOnly;
		shipOnly = SeaTerrain.Area == 2 && AreaTwo.ShipLevel && ShipWreck.Placed;
		if ( shipOnly ) mesh.FilterBakingAabb = ShipWreck.StageBounds( 4f );
		Region = new NavigationRegion3D { Name = "NavMesh", NavigationMesh = mesh };
		level.AddChild( Region );
		Region.BakeNavigationMesh( false );
		Mend();
		islands = null;
		if ( wasShip ) Sync();
		GD.Print( $"[nav] baked {mesh.GetPolygonCount()} polygons" );
	}

	/// <summary> Where the last bake had edges shared by three or more polygons (world, edge middles), for tests. </summary>
	public static readonly List<Vector3> BadEdges = new();

	/// <summary>
	/// Godot joins navmesh polygons by edges snapped to a grid (`merge_rasterizer_cell_scale` of the cell size); an edge
	/// claimed by three or more polygons joins none of them ("edge errors"), which split the 2.16x wreck's saloon off.
	/// Drops degenerate and duplicate polygons on such edges, then the smallest one left on each, and logs where.
	/// </summary>
	static void Mend()
	{
		BadEdges.Clear();
		if ( Region?.NavigationMesh is not { } mesh ) return;
		var scale = (float)ProjectSettings.GetSetting( "navigation/3d/merge_rasterizer_cell_scale", 1f ).AsDouble();
		var cell = new Vector3( mesh.CellSize, mesh.CellHeight, mesh.CellSize ) * scale;
		(long, long, long) Key( Vector3 v ) => ((long)MathF.Floor( v.X / cell.X ), (long)MathF.Floor( v.Y / cell.Y ), (long)MathF.Floor( v.Z / cell.Z ));
		var verts = mesh.GetVertices();
		var polys = new List<int[]>();
		for ( var i = 0; i < mesh.GetPolygonCount(); i++ ) polys.Add( mesh.GetPolygon( i ) );
		float Area( int[] p )
		{
			var n = Vector3.Zero;
			for ( var j = 1; j + 1 < p.Length; j++ ) n += (verts[p[j]] - verts[p[0]]).Cross( verts[p[j + 1]] - verts[p[0]] );
			return n.Length() * 0.5f;
		}
		var dropped = 0;
		var first = -1;
		for ( var pass = 0; pass < 4; pass++ )
		{
			var byEdge = new Dictionary<((long, long, long), (long, long, long)), List<int>>();
			for ( var i = 0; i < polys.Count; i++ )
				for ( var j = 0; j < polys[i].Length; j++ )
				{
					var a = Key( verts[polys[i][j]] );
					var b = Key( verts[polys[i][(j + 1) % polys[i].Length]] );
					if ( a == b ) continue;
					var edge = a.CompareTo( b ) < 0 ? (a, b) : (b, a);
					if ( !byEdge.TryGetValue( edge, out var list ) ) byEdge[edge] = list = new List<int>();
					list.Add( i );
				}
			var drop = new HashSet<int>();
			var bad = 0;
			foreach ( var (edge, list) in byEdge )
			{
				if ( list.Count < 3 ) continue;
				bad++;
				if ( pass == 0 && BadEdges.Count < 40 )
				{
					var p = polys[list[0]];
					for ( var j = 0; j < p.Length; j++ )
						if ( Key( verts[p[j]] ) == edge.Item1 || Key( verts[p[j]] ) == edge.Item2 ) { BadEdges.Add( (Region.IsInsideTree() ? Region.GlobalTransform : Region.Transform) * verts[p[j]] ); break; }
				}
				// Degenerate or duplicate polygons first, else the smallest (a sliver) when it is small.
				var seen = new HashSet<string>();
				var any = false;
				foreach ( var i in list )
				{
					var sorted = string.Join( ",", polys[i].Select( k => Key( verts[k] ) ).OrderBy( k => k ) );
					if ( Area( polys[i] ) < 1e-4f || !seen.Add( sorted ) ) { drop.Add( i ); any = true; }
				}
				if ( any ) continue;
				var small = list.OrderBy( i => Area( polys[i] ) ).First();
				if ( Area( polys[small] ) < 0.5f ) drop.Add( small );
			}
			if ( pass == 0 ) first = bad;
			if ( drop.Count == 0 ) { GD.Print( $"[nav] {first} crowded edges at {cell.X:0.###} m, {bad} left, {dropped} polygons dropped" ); break; }
			dropped += drop.Count;
			polys = polys.Where( ( _, i ) => !drop.Contains( i ) ).ToList();
			if ( pass == 3 ) GD.Print( $"[nav] {first} crowded edges at {cell.X:0.###} m, {dropped} polygons dropped" );
		}
		if ( dropped == 0 ) return;
		mesh.ClearPolygons();
		foreach ( var p in polys ) mesh.AddPolygon( p );
		Region.NavigationMesh = null;
		Region.NavigationMesh = mesh;
	}

	/// <summary>
	/// Drops every piece of the navmesh not joined by walkable edges to the piece under `seed` (the Abyss: patches
	/// baked on the tops of the cave walls and in pockets between their boulders, which nothing can walk to, and where
	/// a random or nearest navmesh point could otherwise land in or on the rock). Returns the polygons dropped.
	/// </summary>
	public static int KeepConnected( Vector3 seed )
	{
		if ( Region is null || Region.NavigationMesh is not { } mesh ) return 0;
		var keep = Joined( mesh, seed, out var polys );
		if ( keep is null ) return 0;
		var count = polys.Length;
		var dropped = keep.Count( k => !k );
		if ( dropped == 0 ) return 0;
		mesh.ClearPolygons();
		for ( var i = 0; i < count; i++ ) if ( keep[i] ) mesh.AddPolygon( polys[i] );
		islands = null;
		Region.NavigationMesh = null;
		Region.NavigationMesh = mesh;
		return dropped;
	}

	/// <summary> Bakes the current navmesh again on a thread (the old one serves until it is done), for a change to the
	/// level mid stage: the ship's breach opening for the Deep Diver (12/9). </summary>
	public static void Rebake( Node3D level )
	{
		if ( Region is null || !GodotObject.IsInstanceValid( Region ) || Region.NavigationMesh is null ) { Bake( level ); return; }
		var region = Region;
		region.BakeFinished += () =>
		{
			if ( region != Region ) return;
			Mend();
			islands = null;
			Rebakes++;
			GD.Print( $"[nav] baked again, {region.NavigationMesh.GetPolygonCount()} polygons" );
		};
		region.BakeNavigationMesh( true );
	}
	/// <summary> Rebakes finished (tests). </summary>
	public static int Rebakes;

	/// <summary> Notes the map's sync count at a bake: until the map syncs (at the end of the physics frame) lookups still
	/// read the last area's navmesh. That was the whole seabed before, near enough; now the ship stage's bake keeps to
	/// the wreck, and the Abyss put the player at a ship spot. Closest gives the sea floor under the spot until then (12/9). </summary>
	static void Sync()
	{
		staleAt = Region is not null && Region.IsInsideTree() ? (long)NavigationServer3D.MapGetIterationId( Region.GetWorld3D().NavigationMap ) : -1;
	}
	static long staleAt = -1;
	static bool shipOnly;

	/// <summary> Whether two points' nearest baked polygons are joined by shared edges (centimetre keys), for tests. </summary>
	public static bool SameIsland( Vector3 a, Vector3 b )
	{
		if ( Region?.NavigationMesh is not { } mesh ) return false;
		var keep = Joined( mesh, a, out _ );
		var best = Nearest( islands, b );
		return keep is not null && best >= 0 && keep[best];
	}

	/// <summary>
	/// A random walkable spot joined to the one nearest `seed` (a polygon's middle, picked by its area seen from above, so
	/// rough corners cut into many small polygons and steep slopes don't get more than their share), or null if there is no navmesh.
	/// </summary>
	public static Vector3? RandomIslandSpot( Vector3 seed )
	{
		if ( Region?.NavigationMesh is not { } mesh || Joined( mesh, seed, out _ ) is not { } keep ) return null;
		var g = islands;
		if ( g.KeepCentres is null )
		{
			var spots = new List<Vector3>();
			var running = new List<float>();
			var total = 0f;
			for ( var i = 0; i < keep.Length; i++ )
			{
				if ( !keep[i] || g.Areas[i] <= 0f ) continue;
				total += g.Areas[i];
				spots.Add( g.Centres[i] );
				running.Add( total );
			}
			(g.KeepCentres, g.KeepRunning) = (spots.ToArray(), running.ToArray());
		}
		if ( g.KeepCentres.Length == 0 ) return null;
		var at = System.Array.BinarySearch( g.KeepRunning, Rng.Float( 0f, g.KeepRunning[^1] ) );
		if ( at < 0 ) at = ~at;
		return g.KeepCentres[Math.Min( at, g.KeepCentres.Length - 1 )];
	}

	/// <summary>
	/// The baked navmesh read once (its points, polygons and which share edges) and the last island found on it. The egg
	/// asks "same island?" for up to 160 spots at a time: reading a whole wreck's navmesh out again for each one made
	/// gigabytes of garbage in a frame (a 160 ms hitch and hundreds of collections, in the ship).
	/// </summary>
	sealed class Islands
	{
		public NavigationMesh Mesh;
		public int[][] Polys;
		public Vector3[] Centres;
		public float[] Areas;
		public List<int>[] Near;
		public int KeepStart = -1;
		public bool[] Keep;
		public Vector3[] KeepCentres;
		public float[] KeepRunning;   // running total of the kept polygons' floor areas, to pick by area
	}
	static Islands islands;

	static int Nearest( Islands g, Vector3 at )
	{
		var best = -1;
		var d0 = float.MaxValue;
		for ( var i = 0; i < g.Centres.Length; i++ )
		{
			var d = g.Centres[i].DistanceSquaredTo( at );
			if ( d < d0 ) { d0 = d; best = i; }
		}
		return best;
	}

	static Islands IslandsOf( NavigationMesh mesh )
	{
		if ( islands is { } known && known.Mesh == mesh ) return known;
		var verts = mesh.GetVertices();
		var count = mesh.GetPolygonCount();
		var polys = new int[count][];
		var centres = new Vector3[count];
		var areas = new float[count];
		for ( var i = 0; i < count; i++ )
		{
			polys[i] = mesh.GetPolygon( i );
			var c = Vector3.Zero;
			foreach ( var k in polys[i] ) c += verts[k];
			centres[i] = c / polys[i].Length;
			var n = Vector3.Zero;
			for ( var j = 1; j + 1 < polys[i].Length; j++ ) n += (verts[polys[i][j]] - verts[polys[i][0]]).Cross( verts[polys[i][j + 1]] - verts[polys[i][0]] );
			areas[i] = MathF.Abs( n.Y ) * 0.5f;   // seen from above: steep slopes count for little
		}
		(long, long, long) Key( Vector3 v ) => ((long)MathF.Round( v.X * 100f ), (long)MathF.Round( v.Y * 100f ), (long)MathF.Round( v.Z * 100f ));
		var byEdge = new Dictionary<((long, long, long), (long, long, long)), List<int>>();
		for ( var i = 0; i < count; i++ )
			for ( var j = 0; j < polys[i].Length; j++ )
			{
				var a = Key( verts[polys[i][j]] );
				var b = Key( verts[polys[i][(j + 1) % polys[i].Length]] );
				var edge = a.CompareTo( b ) < 0 ? (a, b) : (b, a);
				if ( !byEdge.TryGetValue( edge, out var list ) ) byEdge[edge] = list = new List<int>();
				list.Add( i );
			}
		var near = new List<int>[count];
		for ( var i = 0; i < count; i++ ) near[i] = new List<int>();
		foreach ( var list in byEdge.Values )
			for ( var x = 0; x < list.Count; x++ )
				for ( var y = x + 1; y < list.Count; y++ ) { near[list[x]].Add( list[y] ); near[list[y]].Add( list[x] ); }
		return islands = new Islands { Mesh = mesh, Polys = polys, Centres = centres, Areas = areas, Near = near };
	}

	/// <summary> The baked polygons joined by shared edges (centimetre keys) to the one nearest `seed`. </summary>
	static bool[] Joined( NavigationMesh mesh, Vector3 seed, out int[][] polys )
	{
		var g = IslandsOf( mesh );
		polys = g.Polys;
		var start = Nearest( g, seed );
		if ( start < 0 ) return null;
		if ( g.KeepStart == start ) return g.Keep;
		var keep = new bool[polys.Length];
		var queue = new Queue<int>();
		keep[start] = true;
		queue.Enqueue( start );
		while ( queue.Count > 0 )
			foreach ( var n in g.Near[queue.Dequeue()] )
				if ( !keep[n] ) { keep[n] = true; queue.Enqueue( n ); }
		(g.KeepStart, g.Keep, g.KeepCentres, g.KeepRunning) = (start, keep, null, null);
		return keep;
	}

	public static Rid Map( Node3D any ) => any.GetWorld3D().NavigationMap;

	static readonly NavigationPathQueryParameters3D query = new() { PathSearchMaxPolygons = SearchPolygons, PathPostprocessing = NavigationPathQueryParameters3D.PathPostProcessing.Corridorfunnel };
	static readonly NavigationPathQueryResult3D answer = new();
	/// <summary>
	/// How many navmesh polygons a path search may look through. Godot's default (4096) gave up partway on long walks
	/// through the Abyss's cave maze (its rough walls make many small polygons): the enemies' paths and the test's
	/// "reachable" checks stopped short of places that were joined up. Tests use this too, never MapGetPath (which kept
	/// the 4096 cap and stopped at x 8 on the way along the wreck's saloon).
	/// </summary>
	public const int SearchPolygons = 60000;

	/// <summary> A path over the navmesh from one point to another (as MapGetPath with optimizing on, with a bigger search). </summary>
	public static Vector3[] Path( Node3D any, Vector3 from, Vector3 to )
	{
		// Into or out of the sunken liner: by way of the breach, in two short searches. One search from the sand to a
		// room (or back) floods the whole seabed's navmesh before it finds the way in, runs past SearchPolygons and
		// gives up ("not find the most reachable polygons"), and the walker heads straight at a wall.
		if ( ShipWreck.Placed && ShipWreck.Inside( from ) != ShipWreck.Inside( to ) )
		{
			var breach = Closest( any, ShipWreck.World( ShipWreck.Breach ) );
			var a = Search( any, from, breach );
			var b = Search( any, breach, to );
			if ( a.Length > 0 && b.Length > 0 && a[^1].DistanceTo( breach ) < 1.5f ) return a.Concat( b.Skip( 1 ) ).ToArray();
		}
		return Search( any, from, to );
	}

	static Vector3[] Search( Node3D any, Vector3 from, Vector3 to )
	{
		using var perf = Perf.Time( "nav path" );
		query.Map = Map( any );
		query.StartPosition = from;
		query.TargetPosition = to;
		NavigationServer3D.QueryPath( query, answer );
		return answer.Path;
	}

	/// <summary> The closest point on the navmesh. </summary>
	public static Vector3 Closest( Node3D any, Vector3 point )
	{
		using var perf = Perf.Time( "nav closest" );
		var map = Map( any );
		if ( staleAt >= 0 )
		{
			if ( (long)NavigationServer3D.MapGetIterationId( map ) == staleAt ) return point with { Y = SeaTerrain.HeightAt( point ) };
			staleAt = -1;
		}
		return NavigationServer3D.MapGetClosestPoint( map, point );
	}

	/// <summary> A random point on the navmesh near a spot (s&box NavMesh.GetRandomPoint). </summary>
	public static Vector3? RandomPoint( Node3D any, Vector3 around, float radius )
	{
		for ( var i = 0; i < 8; i++ )
		{
			var a = Rng.Float( 0f, MathF.Tau );
			var p = around + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * Rng.Float( 0f, radius );
			var c = Closest( any, p );
			if ( c.DistanceTo( p ) < 2f ) return c;
		}
		return null;
	}
}

/// <summary>
/// Port of the s&box NavMeshAgent as the game used it: MoveTo a goal, Stop, a top speed and acceleration, and it
/// walks its owner along a path over the navmesh, sticking to the ground. Velocity is in m/s.
/// </summary>
public sealed class NavAgent
{
	public float MaxSpeed = 200f * U.In;
	public float Acceleration = 600f * U.In;
	public bool Enabled = true;
	public Vector3 Velocity { get; private set; }
	public Vector3 AgentPosition => owner.GlobalPosition;

	readonly Node3D owner;
	Vector3[] path = Array.Empty<Vector3>();
	int index;
	Vector3? goal;

	public NavAgent( Node3D owner ) => this.owner = owner;

	double pathAt = -1;
	Vector3 pathGoal;
	/// <summary> A path is planned again at most this often (seconds) while the goal stays put... </summary>
	public const float RepathEvery = 0.3f;
	/// <summary> ...or as soon as the goal has moved this far (metres). </summary>
	public const float RepathMove = 1.5f;
	/// <summary> ...but only this often (seconds) while the goal is more than 20 m off. </summary>
	public const float RepathFar = 1f;
	/// <summary> Paths planned in one frame, all agents together, at least... </summary>
	public const int PlansPerFrame = 1;
	/// <summary> ...and more while the frame's searches took less than this (microseconds). One a frame starved a crowd
	/// in the ship (playtest 12/10: mobs stuck on walls): most walked straight at the player through the bulkheads. </summary>
	public const ulong PlanBudgetUsec = 2500;
	static ulong budgetFrame;
	static int plansThisFrame;
	static ulong planUsec;
	/// <summary> Tests: paths planned. </summary>
	public static int Planned;

	/// <summary>
	/// Heads for a spot. Called every frame by the creatures that chase: planning a path is costly (it was most of a
	/// crab's frame), so the path is only planned again every `RepathEvery` or when the goal moved `RepathMove`;
	/// meanwhile the last corner just follows the goal.
	/// </summary>
	public void MoveTo( Vector3 target, bool force = false )
	{
		goal = target;
		var now = Clock.Now;
		// Far off, the way there changes little: plan less often (a search costs milliseconds on the ship's navmesh).
		var every = owner.GlobalPosition.DistanceSquaredTo( target ) > 20f * 20f ? RepathFar : RepathEvery;
		if ( !force && pathAt >= 0 && path.Length > 0 && now - pathAt < every && target.DistanceSquaredTo( pathGoal ) < RepathMove * RepathMove )
		{
			Follow( target );
			return;
		}
		// A few plans a frame at most (a search toward somewhere it can't reach floods the whole ship and seabed): the
		// rest keep their old path and plan on a later frame. In the ship one with no path yet waits (straight at the
		// goal walks it into a wall); outside it heads straight for the goal.
		var frame = Engine.GetProcessFrames();
		if ( frame != budgetFrame ) { budgetFrame = frame; plansThisFrame = 0; planUsec = 0; }
		if ( !force && plansThisFrame >= PlansPerFrame && planUsec >= PlanBudgetUsec )
		{
			if ( path.Length > 0 && !stale ) Follow( target );
			else if ( path.Length == 0 && !InShip ) { path = new[] { owner.GlobalPosition, target }; index = 0; pathAt = -1; }
			return;
		}
		plansThisFrame++;
		var began = Time.GetTicksUsec();
		// Spread the planning of a crowd over frames: each agent's next plan comes a little early or late.
		pathAt = now - Rng.Float( 0f, RepathEvery * 0.3f );
		pathGoal = target;
		Planned++;
		path = Nav.Path( owner, owner.GlobalPosition, target );
		index = 0;
		stale = false;
		planUsec += Time.GetTicksUsec() - began;
		if ( path.Length == 0 ) path = InShip ? Array.Empty<Vector3>() : new[] { owner.GlobalPosition, target };
		if ( path.Length == 0 ) pathAt = -1;
	}

	/// <summary> The goal moved a little since the plan: the path's end follows it while the last corner still sees it;
	/// once it doesn't (round a corner, up a stair) the path stays as planned and the next plan comes as soon as there's
	/// time, so it never walks straight through a wall at it. </summary>
	void Follow( Vector3 target )
	{
		if ( path[^1].DistanceSquaredTo( target ) < 0.04f ) return;
		var corner = path.Length > 1 ? path[^2] : owner.GlobalPosition;
		if ( MathF.Abs( target.Y - corner.Y ) < 1.5f && !Trace.Ray( owner, corner + Vector3.Up * 0.5f, target + Vector3.Up * 0.5f, Layers.World ).Hit )
		{
			path[^1] = target;
			if ( index >= path.Length ) index = path.Length - 1;   // it had got to the old end: on to the new one
		}
		else { stale = true; pathAt = -1; }
	}

	bool stale;
	Vector3 headwayFrom;
	double headwayAt;
	/// <summary> Seconds without half a metre of headway before an agent plans again. </summary>
	public const float NoHeadway = 3f;
	/// <summary> Tests: plans forced by no headway. </summary>
	public static int Replans;
	bool InShip => ShipWreck.Placed && ShipWreck.Inside( owner.GlobalPosition );

	public void Stop()
	{
		goal = null;
		path = Array.Empty<Vector3>();
	}

	/// <summary> Puts the owner on the navmesh now (at spawn), so its first step does not hop there. </summary>
	public void Snap()
	{
		var snapped = Nav.Closest( owner, owner.GlobalPosition );
		if ( snapped != Vector3.Zero && snapped.DistanceTo( owner.GlobalPosition ) < 4f ) owner.GlobalPosition = snapped;
	}

	/// <summary> Online: a puppet's legs walk at the host copy's speed. </summary>
	public void SetPuppetVelocity( Vector3 velocity ) => Velocity = velocity;

	/// <summary> How often (seconds) an agent is put back on the navmesh exactly. </summary>
	public const float SnapEvery = 0.6f;
	/// <summary> Snaps onto the navmesh in one frame, all agents together (each costs a couple of ms in the ship). </summary>
	public const int SnapsPerFrame = 1;
	static ulong snapFrame;
	static int snapsThisFrame;
	float snapIn = Rng.Float( 0f, SnapEvery );
	float lift;
	bool liftKnown;

	/// <summary> The navmesh's height over the floor where the agent stands now (it stands on the mesh when it spawns). </summary>
	void LearnLift()
	{
		if ( liftKnown ) return;
		liftKnown = true;
		if ( FloorUnder( owner.GlobalPosition ) is float f ) lift = MathX.Clamp( owner.GlobalPosition.Y - f, -0.2f, 0.6f );
	}

	float? FloorUnder( Vector3 at )
	{
		var floor = Trace.Ray( owner, at + Vector3.Up * 0.6f, at + Vector3.Down * 1.5f, Layers.World );
		return floor.Hit ? floor.HitPosition.Y : null;
	}

	/// <summary>
	/// Moved from outside (shoved, dragged by the Gore Vac): every frame while dragged, so the costly navmesh lookup is
	/// left to the regular snap (Update) and the feet just follow the floor here.
	/// </summary>
	public void SetAgentPosition( Vector3 position )
	{
		LearnLift();   // shoved before its first snap: it would drop by the mesh's height (and shots aimed at it miss)
		if ( FloorUnder( position ) is float floorY ) position.Y = floorY + lift;
		owner.GlobalPosition = position;
		snapIn = MathF.Min( snapIn, 0.1f );   // back onto the mesh soon
		if ( goal is { } g ) MoveTo( g );
	}

	/// <summary> Steps along the path. Call every frame. </summary>
	public void Update( float dt )
	{
		if ( !Enabled ) { Velocity = Vector3.Zero; return; }
		var wanted = Vector3.Zero;
		if ( goal is not null && path.Length > 0 )
		{
			while ( index < path.Length && owner.GlobalPosition.Flat().DistanceTo( path[index].Flat() ) < 8f * U.In ) index++;
			if ( index < path.Length )
			{
				var to = (path[index] - owner.GlobalPosition).Flat();
				var remaining = to.Length();
				for ( var i = index; i + 1 < path.Length; i++ ) remaining += path[i].DistanceTo( path[i + 1] );
				var speed = MathF.Min( MaxSpeed, MathF.Sqrt( 2f * Acceleration * remaining ) );
				wanted = to.SafeNormal() * speed;
			}
			else goal = null;
		}
		// Enemies shuffle off each other (Crowd), moving or standing at the player.
		if ( owner is Creature { IsEnemy: true } c )
		{
			var push = Crowd.Push( c, flat: true );
			if ( push != Vector3.Zero ) wanted += push.LimitLength( 1.5f ) * MathF.Max( MaxSpeed * 0.6f, 1.2f );
		}
		Velocity = Velocity.MoveToward( wanted, Acceleration * dt );
		// No headway for a while though it wants to go (pressed into a wall by a path gone wrong): plan again at once.
		if ( goal is not null && wanted.LengthSquared() > 0.25f )
		{
			if ( owner.GlobalPosition.DistanceSquaredTo( headwayFrom ) > 0.5f * 0.5f ) { headwayFrom = owner.GlobalPosition; headwayAt = Clock.Now; }
			else if ( Clock.Now - headwayAt > NoHeadway ) { headwayAt = Clock.Now; stale = true; pathAt = -1; Replans++; }
		}
		else { headwayFrom = owner.GlobalPosition; headwayAt = Clock.Now; }
		var next = owner.GlobalPosition + Velocity * dt;
		// Stick to the navmesh (and so the ground).
		// Stick to the navmesh (and so the ground). The navmesh's closest point costs about half a millisecond on the
		// big sea floor (it was most of every crab's and spider's frame), so it is only asked a few times a second;
		// between, a short ray down keeps the feet on the floor while the path keeps it on the mesh.
		snapIn -= dt;
		var snapNow = snapIn <= 0f || Velocity.LengthSquared() < 0.0001f && snapIn < SnapEvery * 0.5f;
		if ( snapNow )
		{
			var frame = Engine.GetProcessFrames();
			if ( frame != snapFrame ) { snapFrame = frame; snapsThisFrame = 0; }
			if ( snapsThisFrame >= SnapsPerFrame ) snapNow = false;   // a later frame; the floor ray holds it meanwhile
			else snapsThisFrame++;
		}
		if ( snapNow )
		{
			snapIn = SnapEvery * Rng.Float( 0.8f, 1.2f );
			var snapped = Nav.Closest( owner, next );
			owner.GlobalPosition = snapped == Vector3.Zero && next.Length() > 1f ? next : snapped;
			// The navmesh sits a little over the floor: keep that height between snaps, or the feet bob up and down.
			if ( snapped != Vector3.Zero && FloorUnder( snapped ) is float f ) { lift = MathX.Clamp( snapped.Y - f, -0.2f, 0.6f ); liftKnown = true; }
			return;
		}
		LearnLift();
		if ( FloorUnder( next ) is float floorY ) next.Y = floorY + lift;
		owner.GlobalPosition = next;
	}
}
