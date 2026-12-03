using Godot;

/// <summary>
/// The Abyss's route map (user's ask: enemies should chase the player through the maze, not push into the walls).
/// The cave floor as a grid of <see cref="Cell"/> m squares, open or rock (read from the colliders once, after the
/// maze is built). For each place being hunted a distance map is filled out from it through the open cells (Dijkstra,
/// cells beside rock cost more, so routes keep off the walls) and kept for <see cref="Fresh"/> s; a few are kept at
/// once (each player, and where a player is heading for the cut-off chasers).
/// <see cref="Waypoint"/> gives a chaser the furthest point down its route it can see straight to, so it turns corners
/// smoothly; with a clear line to the target it gets null and goes straight. Swimmers and walkers both use it
/// (through <see cref="Flank.Point"/>, the Puffer and the Squilien).
/// </summary>
public static class ChaseMap
{
	public const float Cell = 1.5f;
	/// <summary> How long (s) a distance map is used before it is filled out again. </summary>
	public const float Fresh = 0.6f;
	const int MaxFields = 8;
	const float NearWallCost = 2.5f;

	static int size;
	static float half;
	static byte[] grid;   // 0 rock, 1 open beside rock, 2 open
	static bool built;
	static readonly Dictionary<int, (float[] Dist, double At)> fields = new();
	static readonly PriorityQueue<int, float> queue = new();
	/// <summary> Tests: distance maps filled out, and waypoints given. </summary>
	public static int Fills, Routed;

	public static bool Active => SeaTerrain.Area == SeaTerrain.Caves && Abyss.Root is not null && GodotObject.IsInstanceValid( Abyss.Root );

	/// <summary> The statue moved, or the area changed: read the rock again on next use. </summary>
	public static void Invalidate() { built = false; fields.Clear(); }

	static void Build()
	{
		var watch = System.Diagnostics.Stopwatch.StartNew();
		half = Abyss.PocketBack + 3f;
		size = (int)MathF.Ceiling( half * 2f / Cell );
		grid = new byte[size * size];
		fields.Clear();
		var space = Abyss.Root.GetWorld3D().DirectSpaceState;
		var query = new PhysicsPointQueryParameters3D { CollisionMask = Layers.World, CollideWithBodies = true, CollideWithAreas = false };
		var open = 0;
		for ( var z = 0; z < size; z++ )
			for ( var x = 0; x < size; x++ )
			{
				var p = Centre( x, z );
				var r = p.Flat().Length();
				if ( r > Abyss.PocketBack ) continue;
				var floor = SeaTerrain.HeightAt( p );
				var solid = false;
				foreach ( var lift in new[] { 0.7f, 1.7f } )
				{
					query.Position = p with { Y = floor + lift };
					if ( space.IntersectPoint( query, 1 ).Count > 0 ) { solid = true; break; }
				}
				if ( solid || Abyss.InWall( p, -0.6f ) ) continue;
				grid[z * size + x] = 2;
				open++;
			}
		// Open cells touching rock: still open, but a route through them costs more (keeps chasers off the walls).
		var copy = (byte[])grid.Clone();
		for ( var z = 1; z < size - 1; z++ )
			for ( var x = 1; x < size - 1; x++ )
			{
				if ( copy[z * size + x] == 0 ) continue;
				for ( var dz = -1; dz <= 1 && grid[z * size + x] == 2; dz++ )
					for ( var dx = -1; dx <= 1; dx++ )
						if ( copy[(z + dz) * size + x + dx] == 0 ) { grid[z * size + x] = 1; break; }
			}
		built = true;
		GD.Print( $"[chase] route map {size}x{size} ({Cell} m), {open} open cells, in {watch.ElapsedMilliseconds} ms" );
	}

	static Vector3 Centre( int x, int z ) => new( -half + (x + 0.5f) * Cell, 0f, -half + (z + 0.5f) * Cell );
	static int Index( Vector3 p )
	{
		var x = (int)MathF.Floor( (p.X + half) / Cell );
		var z = (int)MathF.Floor( (p.Z + half) / Cell );
		return x < 0 || z < 0 || x >= size || z >= size ? -1 : z * size + x;
	}

	/// <summary> The open cell at a point, or the nearest open one within a few cells. </summary>
	static int OpenAt( Vector3 p )
	{
		var i = Index( p );
		if ( i < 0 ) return -1;
		if ( grid[i] != 0 ) return i;
		int cx = i % size, cz = i / size, best = -1;
		var bestD = int.MaxValue;
		for ( var dz = -3; dz <= 3; dz++ )
			for ( var dx = -3; dx <= 3; dx++ )
			{
				int x = cx + dx, z = cz + dz;
				if ( x < 0 || z < 0 || x >= size || z >= size || grid[z * size + x] == 0 ) continue;
				var d = dx * dx + dz * dz;
				if ( d < bestD ) { bestD = d; best = z * size + x; }
			}
		return best;
	}

	static float[] Field( int target )
	{
		var now = Clock.Now;
		if ( fields.TryGetValue( target, out var f ) && now - f.At < Fresh ) return f.Dist;
		if ( fields.Count >= MaxFields && !fields.ContainsKey( target ) )
		{
			var oldest = fields.OrderBy( kv => kv.Value.At ).First().Key;
			fields.Remove( oldest );
		}
		var dist = f.Dist ?? new float[size * size];
		Array.Fill( dist, float.MaxValue );
		dist[target] = 0f;
		queue.Clear();
		queue.Enqueue( target, 0f );
		while ( queue.TryDequeue( out var i, out var d ) )
		{
			if ( d > dist[i] ) continue;
			int x = i % size, z = i / size;
			for ( var dz = -1; dz <= 1; dz++ )
				for ( var dx = -1; dx <= 1; dx++ )
				{
					if ( dx == 0 && dz == 0 ) continue;
					int nx = x + dx, nz = z + dz;
					if ( nx < 0 || nz < 0 || nx >= size || nz >= size ) continue;
					var n = nz * size + nx;
					if ( grid[n] == 0 ) continue;
					// No cutting a corner of rock.
					if ( dx != 0 && dz != 0 && (grid[z * size + nx] == 0 || grid[nz * size + x] == 0) ) continue;
					var step = (dx != 0 && dz != 0 ? 1.414f : 1f) * (grid[n] == 1 ? NearWallCost : 1f);
					var nd = d + step;
					if ( nd < dist[n] ) { dist[n] = nd; queue.Enqueue( n, nd ); }
				}
		}
		fields[target] = (dist, now);
		Fills++;
		return dist;
	}

	/// <summary> A straight line over open cells only (and none beside rock, but for the ends). </summary>
	static bool Clear( int a, int b )
	{
		var pa = Centre( a % size, a / size );
		var pb = Centre( b % size, b / size );
		var steps = (int)MathF.Ceiling( pa.DistanceTo( pb ) / (Cell * 0.4f) );
		for ( var s = 1; s < steps; s++ )
		{
			var i = Index( pa.Lerp( pb, s / (float)steps ) );
			if ( i < 0 || grid[i] == 0 ) return false;
			if ( grid[i] == 1 && i != a && i != b ) return false;
		}
		return true;
	}

	/// <summary>
	/// Where a chaser at `from` should head for to reach `to` round the maze: the furthest point down its route it can see,
	/// at the target's height. Null when it has a clear line (go straight), outside the Abyss, or with no way through.
	/// </summary>
	public static Vector3? Waypoint( Vector3 from, Vector3 to )
	{
		if ( !Active ) return null;
		if ( !built ) Build();
		var a = OpenAt( from );
		var b = OpenAt( to );
		if ( a < 0 || b < 0 || a == b ) return null;
		if ( Clear( a, b ) ) return null;
		var dist = Field( b );
		if ( dist[a] == float.MaxValue ) return null;
		// Down the slope, a few cells at a time, keeping the furthest one in sight.
		var at = a;
		var seen = -1;
		var steps = 0;
		for ( var k = 0; k < 14 && at != b; k++ )
		{
			int x = at % size, z = at / size, next = at;
			var best = dist[at];
			for ( var dz = -1; dz <= 1; dz++ )
				for ( var dx = -1; dx <= 1; dx++ )
				{
					int nx = x + dx, nz = z + dz;
					if ( nx < 0 || nz < 0 || nx >= size || nz >= size ) continue;
					var n = nz * size + nx;
					// The same rule as the fill: no cutting a corner of rock.
					if ( dx != 0 && dz != 0 && (grid[z * size + nx] == 0 || grid[nz * size + x] == 0) ) continue;
					if ( dist[n] < best ) { best = dist[n]; next = n; }
				}
			if ( next == at ) break;
			at = next;
			steps++;
			// At least two cells on, so a chaser on the edge of its cell is never left creeping at a point under it.
			if ( Clear( a, at ) || steps <= 2 ) seen = at;
			else if ( seen >= 0 ) break;
		}
		if ( seen < 0 ) seen = at;
		Routed++;
		var c = Centre( seen % size, seen / size );
		return new Vector3( c.X, to.Y, c.Z );
	}

	/// <summary> Tests: the cells round a point and the route's first steps from it. </summary>
	public static string Explain( Vector3 from, Vector3 to )
	{
		if ( !built ) Build();
		var a = OpenAt( from );
		var b = OpenAt( to );
		var dist = Field( b );
		var s = $"at {Index( from )} open {a} kind {(Index( from ) >= 0 ? grid[Index( from )] : -1)} dist {(a >= 0 ? dist[a] : -1):0.0}; round:";
		int x = a % size, z = a / size;
		for ( var dz = -1; dz <= 1; dz++ )
		{
			s += " |";
			for ( var dx = -1; dx <= 1; dx++ ) { var n = (z + dz) * size + x + dx; s += $" {grid[n]}:{(dist[n] == float.MaxValue ? -1 : dist[n]):0.0}"; }
		}
		return s;
	}

	/// <summary> How far (m) round the maze it is from `from` to `to` (straight-line distance outside the Abyss). </summary>
	public static float RouteLength( Vector3 from, Vector3 to )
	{
		if ( !Active ) return from.DistanceTo( to );
		if ( !built ) Build();
		var a = OpenAt( from );
		var b = OpenAt( to );
		if ( a < 0 || b < 0 ) return from.DistanceTo( to );
		var d = Field( b )[a];
		return d == float.MaxValue ? float.MaxValue : d * Cell;
	}
}
