using Godot;

/// <summary>
/// Flanking (user's ask: enemies were all bunching up in one spot). Enemies chasing the same player share out bearings
/// round them: twice a second the chasers of each player are sorted by where they are round it and given bearings
/// spread evenly round the circle (turned to need the least swing, none more than <see cref="MaxTurn"/> from where it is).
/// A chaser further off than <see cref="Near"/> heads for a point on its bearing on a ring that shrinks as it closes (barely while
/// it is still far round from its bearing), so
/// they spiral in from all sides; inside <see cref="Near"/> they go straight for the player, so attack ranges are as before.
/// Only creatures asking for a point (<see cref="Creature.Approach"/>) take part.
/// </summary>
public static class Flank
{
	/// <summary> Inside this (m) a chaser goes straight in. </summary>
	public const float Near = 4f;
	/// <summary> The widest ring (m) a chaser heads round on. </summary>
	public const float Radius = 9f;
	/// <summary> How much of its distance the ring is: it closes in over a few steps rather than at once. </summary>
	public const float RingShare = 0.6f;
	/// <summary> The most (radians) a chaser is sent round from where it is (about 115 degrees; 100 left a bunch on one side). </summary>
	public const float MaxTurn = 2f;
	const float Every = 0.5f, Forget = 1f;

	sealed class Seat { public float Bearing, Asked; public PlayerSurvivor Prey; public bool Set, CutOff; }
	/// <summary> In the Abyss, every third chaser heads for where the player is going, this far (s) ahead, to come at them from the front. </summary>
	public const float CutOffLead = 2.5f;
	static readonly Dictionary<Creature, Seat> seats = new();
	static readonly List<(Creature c, float b)> work = new();
	static readonly List<Creature> gone = new();
	static double next;
	/// <summary> Tests: times a chaser was sent round to a flank. </summary>
	public static int Spread;

	/// <summary> Where this creature should head for to reach the player from its side. </summary>
	public static Vector3 Point( Creature c, PlayerSurvivor p )
	{
		var now = (float)Clock.Now;
		if ( !seats.TryGetValue( c, out var seat ) ) seats[c] = seat = new Seat();
		seat.Asked = now;
		seat.Prey = p;
		if ( Clock.Now >= next ) Share();
		var at = p.WorldPosition;
		var flat = (c.GlobalPosition - at).Flat();
		var d = flat.Length();
		// The Abyss's maze: round the walls by the route map until it has a clear line (a flank point there was behind rock).
		if ( ChaseMap.Active && d > Near && !c.PathsOnNav )
		{
			var goal = at;
			if ( seat.CutOff && d > 12f && p.Controller is { } pc ) goal = at + (pc.Velocity.Flat() * CutOffLead).LimitLength( 12f );
			if ( ChaseMap.Waypoint( c.GlobalPosition, goal ) is { } via ) return via;
		}
		if ( !seat.Set || d < Near ) return at;
		// Far from its bearing it keeps its distance and goes round; on its bearing it closes in.
		var off = MathF.Abs( Mathf.Wrap( seat.Bearing - MathF.Atan2( flat.Z, flat.X ), -MathF.PI, MathF.PI ) );
		var share = Mathf.Lerp( RingShare, 0.95f, Math.Clamp( off / 1.2f, 0f, 1f ) );
		var r = MathF.Min( Radius, MathF.Max( Near * 0.75f, d * share ) );
		return at + new Vector3( MathF.Cos( seat.Bearing ), 0f, MathF.Sin( seat.Bearing ) ) * r;
	}

	static void Share()
	{
		next = Clock.Now + Every;
		var now = (float)Clock.Now;
		gone.Clear();
		foreach ( var (c, s) in seats )
			if ( !GodotObject.IsInstanceValid( c ) || c.IsDead || now - s.Asked > Forget || s.Prey is null || !GodotObject.IsInstanceValid( s.Prey ) ) gone.Add( c );
		foreach ( var c in gone ) seats.Remove( c );
		foreach ( var p in PlayerSurvivor.All )
		{
			work.Clear();
			var at = p.WorldPosition;
			foreach ( var (c, s) in seats )
			{
				if ( s.Prey != p ) continue;
				var f = (c.GlobalPosition - at).Flat();
				work.Add( (c, MathF.Atan2( f.Z, f.X )) );
			}
			if ( work.Count < 2 ) { foreach ( var (c, _) in work ) { seats[c].Set = false; seats[c].CutOff = false; } continue; }
			work.Sort( ( a, b ) => a.b.CompareTo( b.b ) );
			var step = MathF.Tau / work.Count;
			// The turn of the whole even ring that moves them least: the mean of each one's offset from its seat.
			float sx = 0f, sy = 0f;
			for ( var i = 0; i < work.Count; i++ ) { var o = work[i].b - i * step; sx += MathF.Cos( o ); sy += MathF.Sin( o ); }
			var turn = MathF.Atan2( sy, sx );
			for ( var i = 0; i < work.Count; i++ )
			{
				var (c, b) = work[i];
				var want = turn + i * step;
				var delta = Mathf.Wrap( want - b, -MathF.PI, MathF.PI );
				var s = seats[c];
				s.Bearing = b + Math.Clamp( delta, -MaxTurn, MaxTurn );
				s.CutOff = i % 3 == 1;
				if ( !s.Set || MathF.Abs( delta ) > 0.3f ) Spread++;
				s.Set = true;
			}
		}
	}
}
