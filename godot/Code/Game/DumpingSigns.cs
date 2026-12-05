using Godot;

/// <summary>
/// The sunken NO DUMPING signs (issue #60, the No Dumping theme of #58): 1 or 2 rusted, half-sunk copies of the main menu's
/// <see cref="NoDumpingSign"/> in every area, tagged with alien graffiti and with trash piled round them anyway. Rebuilt in
/// each area (the shore when the level loads, then on arriving at the wreck site, the Abyss and Atlantis), standing near
/// the arrival so they are seen. Only for show (no collision). Metres.
/// </summary>
public static class DumpingSigns
{
	public const string RootName = "Dumping Signs";
	public static readonly List<NoDumpingSign> All = new();

	/// <summary> Puts this area's signs in (clearing the last area's), before the navmesh is baked. </summary>
	public static void Place( Node3D level, List<(Vector3 Position, float Radius)> taken = null )
	{
		if ( level is null ) return;
		if ( level.GetNodeOrNull<Node3D>( RootName ) is { } old ) { level.RemoveChild( old ); old.Free(); }
		All.Clear();
		var root = new Node3D { Name = RootName };
		level.AddChild( root );
		Func<Vector3, float> ground = SeaTerrain.Area == SeaTerrain.Globe ? Atlantis.SurfaceAt : p => SeaTerrain.Active ? SeaTerrain.HeightAt( p ) : 0f;
		var spots = Spots( level, taken );
		AreaTwo.ClearAround( level, spots.Select( s => s.At ).ToList() );
		for ( var i = 0; i < spots.Count; i++ )
		{
			var (at, look) = spots[i];
			All.Add( NoDumpingSign.MakeSunken( root, at with { Y = ground( at ) }, look, 60 + i + SeaTerrain.Area * 10, ground ) );
		}
		GD.Print( $"[signs] {All.Count} sunken NO DUMPING signs in area {SeaTerrain.Area}" );
	}

	/// <summary> Where they stand and what they face (the arrival, or the shore's basin). </summary>
	static List<(Vector3 At, Vector3 Look)> Spots( Node3D level, List<(Vector3 Position, float Radius)> taken )
	{
		switch ( SeaTerrain.Area )
		{
			case SeaTerrain.Wreck:
			{
				var arrive = AreaTwo.ArrivalFlat;
				return new() { (arrive + new Vector3( 6f, 0f, 4.5f ), arrive), (arrive + new Vector3( -7.5f, 0f, 9f ), arrive) };
			}
			case SeaTerrain.Caves:
			{
				// Along the arrival's ring (the ring corridors are open), a little in from the pad.
				var arrive = Abyss.Arrival;
				return new() { (Abyss.Polar( 15.2f * Abyss.Scale, Abyss.ArrivalAngle + 13f ), arrive) };
			}
			case SeaTerrain.Globe:
			{
				var arrive = Atlantis.Arrival;
				return new() { (arrive + new Vector3( 5f, 0f, 6f ), arrive), (arrive + new Vector3( -6.5f, 0f, 3f ), arrive) };
			}
			default:
				return ShoreSpots( level, taken );
		}
	}

	/// <summary> The shore: the two clearest spots round the basin, apart, facing its middle. </summary>
	static List<(Vector3 At, Vector3 Look)> ShoreSpots( Node3D level, List<(Vector3 Position, float Radius)> taken )
	{
		var busy = new List<(Vector3 Position, float Radius)>( taken ?? new() );
		foreach ( var n in level.GetTree().GetNodesInGroup( "spawn_point" ).OfType<Node3D>() ) busy.Add( (n.GlobalPosition, 3f) );
		foreach ( var n in level.GetTree().GetNodesInGroup( "buy_station" ).OfType<Node3D>() ) busy.Add( (n.GlobalPosition, 3f) );
		float Clear( Vector3 at ) => busy.Count == 0 ? 99f : busy.Min( b => at.Flat().DistanceTo( b.Position.Flat() ) - b.Radius );
		var candidates = new List<(Vector3 At, float Room)>();
		foreach ( var r in new[] { 10f, 13f, 16f } )
			for ( var a = 0f; a < 360f; a += 15f )
			{
				var at = new Vector3( MathF.Cos( Mathf.DegToRad( a ) ) * r, 0f, MathF.Sin( Mathf.DegToRad( a ) ) * r );
				candidates.Add( (at, Clear( at )) );
			}
		var picked = new List<(Vector3, Vector3)>();
		foreach ( var c in candidates.OrderByDescending( c => c.Room ) )
		{
			if ( picked.Count == 2 ) break;
			if ( picked.Any( p => p.Item1.DistanceTo( c.At ) < 14f ) ) continue;
			picked.Add( (c.At, Vector3.Zero) );
		}
		return picked;
	}
}

public partial class NoDumpingSign
{
	public const float SunkScale = 1.3f;
	static readonly Color Grime = new( 0.66f, 0.64f, 0.52f ), Algae = new( 0.22f, 0.38f, 0.14f ), Spray = new( 0.75f, 0.25f, 1f );

	/// <summary> A rusted, half-sunk copy on the sea floor at `at` (its ground), its face turned to `look`, trash piled round it. </summary>
	public static NoDumpingSign MakeSunken( Node parent, Vector3 at, Vector3 look, int seed, Func<Vector3, float> ground )
	{
		var s = new NoDumpingSign { Name = "Sunken No Dumping Sign", sunk = true };
		parent.AddChild( s );
		var face = (at - look).Flat();
		s.GlobalTransform = new Transform3D( Shapes.LookAt( face.LengthSquared() > 0.01f ? face : Vector3.Back ), at );
		s.Build();
		s.Weather( seed, ground );
		return s;
	}

	/// <summary> The board half sunk and leaning, rust, algae and barnacles, alien graffiti and goo, and the trash round its foot. </summary>
	void Weather( int seed, Func<Vector3, float> ground )
	{
		var rng = new RandomNumberGenerator { Seed = (ulong)seed };
		var lean = rng.Randf() < 0.5f ? -1f : 1f;
		board.Scale = Vector3.One * SunkScale;
		// Sunk to the lower corner and leaning back and to one side on its post.
		board.Rotation = new Vector3( -rng.RandfRange( 0.12f, 0.22f ), rng.RandfRange( -0.15f, 0.15f ), lean * rng.RandfRange( 0.14f, 0.24f ) );
		board.Position = new Vector3( 0f, Height * 0.5f * SunkScale - 0.32f, 0f );

		var rust = Mat( Rust, 0.95f );
		var algae = Mat( Algae, 0.95f );
		var barnacle = Mat( new Color( 0.78f, 0.76f, 0.68f ), 0.9f );
		var dark = Mat( new Color( 0.08f, 0.07f, 0.06f ), 0.9f );
		var spray = Mat( Spray, 0.6f, 0f, 1.1f );
		var goo = Mat( Goo, 0.3f, 0f, 0.8f );

		// Rust blooms all over now (some over the words), a couple bleeding through as holes.
		for ( var i = 0; i < 14; i++ )
		{
			var m = Mat( Rust with { A = rng.RandfRange( 0.45f, 0.85f ) }, 0.95f );
			m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
			var size = rng.RandfRange( 0.05f, 0.16f );
			Box( board, new Vector3( size, size * rng.RandfRange( 0.6f, 1.4f ), 0.003f ), new Vector3( rng.RandfRange( -Width * 0.45f, Width * 0.45f ), rng.RandfRange( -Height * 0.48f, Height * 0.46f ), 0.024f + i * 0.0003f ), m, new Vector3( 0f, 0f, rng.RandfRange( 0f, 1.5f ) ) );
		}
		for ( var i = 0; i < 3; i++ )
		{
			var hole = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.018f, BottomRadius = 0.018f, Height = 0.05f, RadialSegments = 8 }, MaterialOverride = dark, Position = new Vector3( rng.RandfRange( -0.4f, 0.4f ), rng.RandfRange( -0.6f, 0.1f ), 0.005f ), Rotation = new Vector3( MathF.PI / 2f, 0f, 0f ) };
			board.AddChild( hole );
			Box( board, new Vector3( 0.05f, 0.05f, 0.002f ), hole.Position + new Vector3( 0f, 0f, 0.022f ), rust, new Vector3( 0f, 0f, 0.7f ) );
		}

		// Algae creeping up from the sand: a fuzzy band along the bottom, patches up the face and the post, a few strands.
		for ( var i = 0; i < 12; i++ )
		{
			var r = rng.RandfRange( 0.05f, 0.11f );
			var x = rng.RandfRange( -Width * 0.5f, Width * 0.5f );
			var y = -Height * 0.5f + rng.RandfRange( 0f, 0.35f ) * (1f - MathF.Abs( x ) / Width);
			board.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 8, Rings = 4 }, MaterialOverride = algae, Position = new Vector3( x, y, 0.02f ), Scale = new Vector3( 1.4f, 0.9f, 0.35f ) } );
		}
		for ( var i = 0; i < 5; i++ )
		{
			var x = rng.RandfRange( -Width * 0.45f, Width * 0.45f );
			var tall = rng.RandfRange( 0.12f, 0.3f );
			Box( board, new Vector3( 0.025f, tall, 0.01f ), new Vector3( x, -Height * 0.5f + tall * 0.5f + 0.1f, 0.03f ), algae, new Vector3( 0f, 0f, rng.RandfRange( -0.3f, 0.3f ) ) );
		}
		for ( var i = 0; i < 6; i++ )
			board.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.14f, Height = 0.2f, RadialSegments = 8, Rings = 4 }, MaterialOverride = algae, Position = new Vector3( 0.05f + rng.RandfRange( -0.06f, 0.06f ), -Height * 0.5f - 0.15f - i * 0.12f, -0.15f ), Scale = new Vector3( 1f, 0.6f, 1f ) } );
		// Barnacles round the edges and the bolts.
		for ( var i = 0; i < 16; i++ )
		{
			var side = rng.RandiRange( 0, 3 );
			var u = rng.RandfRange( -0.5f, 0.5f );
			var p = side switch { 0 => new Vector3( u * Width, -Height * 0.5f + 0.04f, 0.03f ), 1 => new Vector3( -Width * 0.5f + 0.04f, u * Height * 0.6f - 0.2f, 0.03f ), 2 => new Vector3( Width * 0.5f - 0.04f, u * Height * 0.6f - 0.2f, 0.03f ), _ => new Vector3( u * Width, Height * 0.5f - 0.04f, 0.03f ) };
			var r = rng.RandfRange( 0.012f, 0.028f );
			board.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = r * 0.45f, BottomRadius = r, Height = r * 1.3f, RadialSegments = 6 }, MaterialOverride = barnacle, Position = p, Rotation = new Vector3( MathF.PI / 2f, 0f, 0f ) } );
		}

		// Alien graffiti sprayed on the blank face: a big-eyed alien head, zigzags, a spiral of dots, and on some signs
		// the NO struck out (so it reads DUMPING).
		var cx = rng.RandfRange( -0.15f, 0.15f );
		var cy = -0.25f;
		for ( var i = 0; i < 18; i++ )
		{
			var a = i * MathF.Tau / 18f;
			var p = new Vector3( cx + MathF.Cos( a ) * 0.22f, cy + MathF.Sin( a ) * 0.3f * (MathF.Sin( a ) < 0f ? 1.1f : 0.85f), 0.027f );
			Box( board, new Vector3( 0.08f, 0.022f, 0.002f ), p, spray, new Vector3( 0f, 0f, a + MathF.PI / 2f ) );
		}
		foreach ( var s in new[] { -1f, 1f } )
			board.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.06f, Height = 0.12f, RadialSegments = 8, Rings = 4 }, MaterialOverride = goo, Position = new Vector3( cx + s * 0.09f, cy + 0.03f, 0.028f ), Rotation = new Vector3( 0f, 0f, s * 0.6f ), Scale = new Vector3( 1.5f, 0.75f, 0.15f ) } );
		for ( var i = 0; i < 7; i++ )
			Box( board, new Vector3( 0.09f, 0.02f, 0.002f ), new Vector3( -0.42f + i * 0.07f, -0.68f + (i % 2 == 0 ? 0f : 0.05f), 0.027f ), goo, new Vector3( 0f, 0f, i % 2 == 0 ? 0.6f : -0.6f ) );
		for ( var i = 0; i < 9; i++ )
		{
			var a = i * 0.9f;
			var r = 0.02f + i * 0.012f;
			Box( board, new Vector3( 0.025f, 0.025f, 0.002f ), new Vector3( 0.36f + MathF.Cos( a ) * r, 0.05f + MathF.Sin( a ) * r, 0.027f ), spray );
		}
		if ( seed % 2 == 0 )
		{
			var top = Height * 0.5f - 0.05f - Header * 0.42f;
			Box( board, new Vector3( 0.34f, 0.035f, 0.002f ), new Vector3( -0.3f, top, 0.036f ), goo, new Vector3( 0f, 0f, 0.35f ) );
			Box( board, new Vector3( 0.34f, 0.035f, 0.002f ), new Vector3( -0.3f, top, 0.036f ), goo, new Vector3( 0f, 0f, -0.35f ) );
		}

		// A pool of goo where the drips land.
		var pool = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.4f, Height = 0.8f, RadialSegments = 12, Rings = 5 }, MaterialOverride = goo, Scale = new Vector3( 1.2f, 0.06f, 0.8f ) };
		AddChild( pool );
		pool.Position = new Vector3( -0.3f * lean, 0f, 0.4f );

		// The trash piled round its foot anyway, half in the sand.
		var steel = Mat( new Color( 0.55f, 0.56f, 0.58f ), 0.5f, 0.6f );
		var tyre = Mat( new Color( 0.07f, 0.07f, 0.08f ), 0.9f );
		var bag = Mat( new Color( 0.12f, 0.13f, 0.12f ), 0.4f );
		var glass = Mat( new Color( 0.2f, 0.6f, 0.3f, 0.75f ), 0.15f );
		glass.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		var crate = Mat( new Color( 0.4f, 0.3f, 0.18f ), 0.95f );
		var canister = Mat( new Color( 0.42f, 0.2f, 0.55f ), 0.4f, 0.4f );
		var label = new[] { Mat( new Color( 0.8f, 0.15f, 0.1f ), 0.6f ), Mat( new Color( 0.15f, 0.35f, 0.8f ), 0.6f ), Mat( new Color( 0.9f, 0.75f, 0.2f ), 0.6f ) };
		var pieces = rng.RandiRange( 9, 13 );
		for ( var i = 0; i < pieces; i++ )
		{
			var a = rng.RandfRange( 0f, MathF.Tau );
			var dist = rng.RandfRange( 0.5f, 1.7f );
			var local = new Vector3( MathF.Cos( a ) * dist, 0f, MathF.Sin( a ) * dist * 0.8f + 0.25f );
			var world = ToGlobal( local );
			var y = ground( world ) - GlobalPosition.Y;
			var spin = new Vector3( rng.RandfRange( -0.6f, 0.6f ), rng.RandfRange( 0f, MathF.Tau ), rng.RandfRange( -0.6f, 0.6f ) );
			var piece = new Node3D { Name = $"Trash {i}", Position = local with { Y = y }, Rotation = spin };
			AddChild( piece );
			switch ( i % 6 )
			{
				case 0:   // a can, on its side and crushed
					piece.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.045f, Height = 0.14f, RadialSegments = 10 }, MaterialOverride = label[rng.RandiRange( 0, 2 )], Position = new Vector3( 0f, 0.03f, 0f ), Rotation = new Vector3( 0f, 0f, MathF.PI / 2f ), Scale = new Vector3( 1f, 1f, 0.6f ) } );
					break;
				case 1:   // a tyre, half buried
					piece.AddChild( new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.16f, OuterRadius = 0.3f, Rings = 16, RingSegments = 8 }, MaterialOverride = tyre, Position = new Vector3( 0f, 0.02f, 0f ), Rotation = new Vector3( rng.RandfRange( 0.3f, 1.2f ), 0f, 0f ) } );
					break;
				case 2:   // a bin bag
					piece.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.22f, Height = 0.36f, RadialSegments = 10, Rings = 6 }, MaterialOverride = bag, Position = new Vector3( 0f, 0.1f, 0f ), Scale = new Vector3( 1.1f, 0.8f, 0.9f ) } );
					piece.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.01f, BottomRadius = 0.05f, Height = 0.1f, RadialSegments = 6 }, MaterialOverride = bag, Position = new Vector3( 0f, 0.28f, 0f ) } );
					break;
				case 3:   // a bottle
					piece.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.04f, Height = 0.2f, RadialSegments = 8 }, MaterialOverride = glass, Position = new Vector3( 0f, 0.03f, 0f ), Rotation = new Vector3( 0f, 0f, MathF.PI / 2f ) } );
					piece.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.013f, BottomRadius = 0.03f, Height = 0.09f, RadialSegments = 8 }, MaterialOverride = glass, Position = new Vector3( -0.14f, 0.03f, 0f ), Rotation = new Vector3( 0f, 0f, MathF.PI / 2f ) } );
					break;
				case 4:   // a broken crate: a few slats
					for ( var k = 0; k < 3; k++ )
						Box( piece, new Vector3( 0.42f, 0.03f, 0.09f ), new Vector3( 0f, 0.02f + k * 0.03f, k * 0.11f - 0.11f ), crate, new Vector3( 0f, rng.RandfRange( -0.4f, 0.4f ), rng.RandfRange( -0.15f, 0.15f ) ) );
					Box( piece, new Vector3( 0.06f, 0.25f, 0.06f ), new Vector3( 0.18f, 0.1f, 0f ), crate, new Vector3( 0.3f, 0f, 0.4f ) );
					break;
				default:   // an alien canister, still leaking
					piece.AddChild( new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.1f, Height = 0.45f, RadialSegments = 10, Rings = 3 }, MaterialOverride = canister, Position = new Vector3( 0f, 0.07f, 0f ), Rotation = new Vector3( 0f, 0f, MathF.PI / 2f ) } );
					piece.AddChild( new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.095f, OuterRadius = 0.115f, Rings = 12, RingSegments = 6 }, MaterialOverride = goo, Position = new Vector3( 0.08f, 0.07f, 0f ), Rotation = new Vector3( 0f, 0f, MathF.PI / 2f ) } );
					piece.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.15f, Height = 0.3f, RadialSegments = 8, Rings = 4 }, MaterialOverride = goo, Position = new Vector3( 0.28f, 0f, 0f ), Scale = new Vector3( 1.3f, 0.1f, 1f ) } );
					break;
			}
		}
		// A steel drum lid and a pipe off to the side, leaning on the post.
		Box( this, new Vector3( 0.05f, 0.9f, 0.05f ), new Vector3( 0.45f * lean, 0.35f, -0.12f ), steel, new Vector3( 0.2f, 0f, -0.55f * lean ) );
	}

	/// <summary> Tests: the sign's board, and how far it leans off upright (radians). </summary>
	public Node3D Board => board;
	public float Lean => board.GlobalBasis.Y.Normalized().AngleTo( Vector3.Up );
	public bool Sunk => sunk;
}
