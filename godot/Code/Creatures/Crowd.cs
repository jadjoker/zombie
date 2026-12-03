using Godot;

/// <summary>
/// Enemies keep their space (user's ask 12/3: enemies should spread out, not pile into one heap; test `--crowd`).
/// Once a physics frame the living enemies (not bosses: anything wider than <see cref="MaxMember"/>) are put in a
/// <see cref="Cell"/> m grid; <see cref="Push"/> is the shove away from the neighbours a creature is closer to than
/// <see cref="Gap"/> of their summed body radii (<see cref="RadiusOf"/>, from its meshes, worked out once).
/// Used twice: <see cref="Creature.Approach"/> moves every chaser's goal point away from its neighbours, so they
/// steer round each other and fan out round the player; <see cref="NavAgent"/> adds it to a walker's velocity, so
/// crabs and spiders standing at the player shuffle apart instead of standing in each other. Host only (puppets
/// follow the host).
/// </summary>
public static class Crowd
{
	/// <summary> Off with `--nocrowd` (tests compare with and without). </summary>
	public static bool Enabled = !OS.GetCmdlineUserArgs().Contains( "--nocrowd" );
	public const float Cell = 3f;
	public const float Gap = 1.25f;
	public const float MaxMember = 2.2f;
	/// <summary> How far (m) a chaser's goal is moved off its neighbours at most. </summary>
	public const float MaxOffset = 2.5f;

	static ulong builtFrame = ulong.MaxValue;
	static readonly Dictionary<long, List<Creature>> grid = new();
	static readonly Stack<List<Creature>> spare = new();
	static readonly Dictionary<ulong, float> radii = new();
	static int pruneIn;
	/// <summary> This frame's pushes, flat and not (several callers ask for the same creature in one frame). </summary>
	static readonly Dictionary<ulong, (Vector3 Flat, Vector3 Full)> done = new();

	static long Key( int x, int z ) => ((long)x << 32) ^ (uint)z;

	/// <summary> A creature's body radius across the ground (m): from its meshes' bounds, once it has some. </summary>
	public static float RadiusOf( Creature c )
	{
		var id = c.GetInstanceId();
		if ( radii.TryGetValue( id, out var r ) ) return r;
		if ( !c.IsInsideTree() ) return 0.5f;
		// From its hit parts (the bodies are built in rigs of their own, not under the creature): their spread, plus their size.
		var box = new Aabb();
		var any = false;
		foreach ( var part in CreaturePart.All )
		{
			if ( part.Creature != c || !GodotObject.IsInstanceValid( part ) ) continue;
			var size = part.Collider?.Shape switch { SphereShape3D s => s.Radius, CapsuleShape3D k => k.Radius, BoxShape3D x => x.Size.X * 0.5f, _ => 0.1f };
			var b = new Aabb( part.GlobalPosition - Vector3.One * size, Vector3.One * size * 2f );
			box = any ? box.Merge( b ) : b;
			any = true;
		}
		if ( !any ) return 0.5f;   // not built yet: asked again next time
		// The spread takes in legs and fins at full stretch: the body is a good deal less.
		r = MathX.Clamp( MathF.Max( box.Size.X, box.Size.Z ) * 0.5f * 0.7f, 0.25f, 6f );
		radii[id] = r;
		return r;
	}

	static bool Member( Creature c ) => GodotObject.IsInstanceValid( c ) && c.IsInsideTree() && !c.IsDead && c.IsEnemy && RadiusOf( c ) <= MaxMember;

	static void Build()
	{
		var frame = Engine.GetPhysicsFrames();
		if ( frame == builtFrame ) return;
		builtFrame = frame;
		done.Clear();
		foreach ( var list in grid.Values ) { list.Clear(); spare.Push( list ); }
		grid.Clear();
		foreach ( var c in Creature.Everyone )
		{
			if ( !Member( c ) ) continue;
			var p = c.GlobalPosition;
			var key = Key( (int)MathF.Floor( p.X / Cell ), (int)MathF.Floor( p.Z / Cell ) );
			if ( !grid.TryGetValue( key, out var list ) ) grid[key] = list = spare.Count > 0 ? spare.Pop() : new List<Creature>();
			list.Add( c );
		}
		// Forget the sizes of creatures long gone now and then.
		if ( --pruneIn <= 0 )
		{
			pruneIn = 600;
			if ( radii.Count > 256 ) radii.Clear();
		}
	}

	/// <summary>
	/// The shove away from close neighbours: about 1 per neighbour it is right on top of, less as they part, 0 with room.
	/// Flat for walkers. A heavier neighbour shoves harder.
	/// </summary>
	public static Vector3 Push( Creature self, bool flat )
	{
		if ( !Enabled ) return Vector3.Zero;
		using var perf = Perf.Time( "Crowd" );
		Build();
		var id = self.GetInstanceId();
		if ( done.TryGetValue( id, out var known ) ) return flat ? known.Flat : known.Full;
		var r = RadiusOf( self );
		if ( r > MaxMember ) return Vector3.Zero;
		var full = Vector3.Zero;
		var p = self.GlobalPosition;
		var cx = (int)MathF.Floor( p.X / Cell );
		var cz = (int)MathF.Floor( p.Z / Cell );
		var reach = (int)MathF.Ceiling( (r + MaxMember) * Gap / Cell );
		var sum = Vector3.Zero;
		for ( var x = cx - reach; x <= cx + reach; x++ )
			for ( var z = cz - reach; z <= cz + reach; z++ )
			{
				if ( !grid.TryGetValue( Key( x, z ), out var list ) ) continue;
				foreach ( var o in list )
				{
					if ( o == self ) continue;
					var ro = RadiusOf( o );
					var range = (r + ro) * Gap;
					var shove = 2f * ro / (r + ro);
					var d = p - o.GlobalPosition;
					var len = d.Length();
					if ( len < range ) full += (len > 1e-3f ? d / len : Apart( id )) * (1f - len / range) * shove;
					d.Y = 0f;
					len = d.Length();
					if ( len < range ) sum += (len > 1e-3f ? d / len : Apart( id )) * (1f - len / range) * shove;
				}
			}
		done[id] = (sum, full);
		return flat ? sum : full;
	}

	/// <summary> Right on top of each other: part them on a side picked from the id. </summary>
	static Vector3 Apart( ulong id ) => new Angles( 0f, id % 360, 0f ).Forward;

	/// <summary> Where a chaser's goal moves to keep off its neighbours (m). </summary>
	public static Vector3 Offset( Creature self ) => (Push( self, flat: false ) * RadiusOf( self ) * 2.5f).LimitLength( MaxOffset );
}
