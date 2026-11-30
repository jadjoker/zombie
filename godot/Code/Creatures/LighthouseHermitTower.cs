using Godot;

/// <summary>
/// The lighthouse is his shell and the first half of the fight (playtest 11/30, like the Kraken's dome): it has its own
/// health (<see cref="TowerShare"/> of his), shots on it go to that and knock its brick panes off as it falls (the ones
/// nearest the shot first), and while it stands the crab himself only takes <see cref="ShelteredScale"/> of a hit (his
/// belly bared for the beam and the horn's jam still count in full). At nothing it blows apart: the panes fly, the gallery
/// and lamp room crash down onto his back, and his belly is out for good, a weak spot from then on.
/// </summary>
public partial class LighthouseHermit
{
	/// <summary> The tower's health, as a share of his (0.5625 of 6400 keeps it at 3600, user's ask). </summary>
	public float TowerShare = 0.5625f;
	/// <summary> What the crab takes of a hit while the tower stands. </summary>
	public float ShelteredScale = 0.3f;
	/// <summary> Panes to a section, and the share of them knocked off before the last hit blows the rest. </summary>
	const int PanesPerSection = 8;
	const float KnockedBeforeBlast = 0.8f;
	/// <summary> Where the gallery comes to rest on his back once the tower is gone (tower space). </summary>
	const float FallenTop = 1.75f;

	sealed class Pane { public Node3D Node; public Vector3 Centre; public bool Gone; }
	readonly List<Pane> panes = new();
	Node3D gallery;
	float towerHealth = -1f, towerMax = 1f, collapse;
	bool landed;
	public static int PanesKnocked, TowerBlasts;

	public bool TowerStanding => towerHealth != 0f;
	/// <summary> 0 to 1: the tower's health left (0 once it blew). </summary>
	public float TowerFraction => towerHealth < 0f ? 1f : MathX.Clamp( towerHealth / towerMax, 0f, 1f );
	public int PanesLeft => panes.Count( p => !p.Gone );
	/// <summary> His belly is a weak spot: bared for the beam, or for good with the tower gone. </summary>
	public bool BellyExposed => BellyOpen || !TowerStanding;
	/// <summary> How deep he goes under the sand: with the tower gone the lamp room sits low on his back. </summary>
	float Bury => TowerStanding ? BuryDepth : 3.4f;

	void SetupTower()
	{
		towerMax = MathF.Max( 1f, TowerShare * health.MaxHealth );
		towerHealth = towerMax;
	}

	static float Hash( int a, int b, int salt )
	{
		var h = (uint)(a * 73856093 ^ b * 19349663 ^ salt * 83492791);
		h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
		return (h & 0xffff) / 65535f * 2f - 1f;
	}

	/// <summary>
	/// One curved brick pane of a section: angles s/8 to (s+1)/8 of the way round, the section's height, a hand's
	/// thickness. Seam points are jittered by their place on the whole tower, so neighbours meet along the same ragged line.
	/// </summary>
	static ArrayMesh PaneMesh( int k, int s, out Vector3 centre )
	{
		const int cols = 5, rows = 4;
		const float thick = 0.24f;
		var step = MathF.Tau / PanesPerSection;
		var y0 = k * SectionHeight;
		Vector3 Point( int c, int r, bool inner )
		{
			var ga = s * cols + c;
			var gh = k * rows + r;
			var a = (ga % (PanesPerSection * cols)) / (float)(PanesPerSection * cols) * MathF.Tau;
			var y = r / (float)rows * SectionHeight;
			if ( c == 0 || c == cols ) a += Hash( ga % (PanesPerSection * cols), gh, 1 ) * step * 0.12f;
			var outerEdge = gh == 0 || gh == SectionCount * rows;
			if ( (r == 0 || r == rows) && !outerEdge ) y += Hash( ga % (PanesPerSection * cols), gh, 2 ) * 0.16f;
			var radius = TowerRadius( y0 + y ) - (inner ? thick : 0f);
			if ( !inner && c > 0 && c < cols && r > 0 && r < rows ) radius += Hash( ga, gh, 3 ) * 0.025f;
			return new Vector3( MathF.Sin( a ) * radius, y, MathF.Cos( a ) * radius );
		}
		var mid = Point( cols / 2, rows / 2, false );
		centre = mid;
		var st = new SurfaceTool();
		st.Begin( Mesh.PrimitiveType.Triangles );
		void Tri( Vector3 a, Vector3 b, Vector3 c, Vector3 outward )
		{
			var n = (b - a).Cross( c - a );
			// Godot's front faces wind clockwise: the cross product points into the surface.
			if ( n.Dot( outward ) > 0f ) (b, c) = (c, b);
			var normal = outward.Normalized();
			st.SetNormal( normal ); st.AddVertex( a );
			st.SetNormal( normal ); st.AddVertex( b );
			st.SetNormal( normal ); st.AddVertex( c );
		}
		void Quad( Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward ) { Tri( a, b, c, outward ); Tri( a, c, d, outward ); }
		Vector3 Radial( Vector3 p ) => new Vector3( p.X, 0f, p.Z ).Normalized();
		for ( var r = 0; r < rows; r++ )
			for ( var c = 0; c < cols; c++ )
			{
				var o = new[] { Point( c, r, false ), Point( c + 1, r, false ), Point( c + 1, r + 1, false ), Point( c, r + 1, false ) };
				var i = new[] { Point( c, r, true ), Point( c + 1, r, true ), Point( c + 1, r + 1, true ), Point( c, r + 1, true ) };
				var outward = Radial( (o[0] + o[2]) * 0.5f );
				Quad( o[0], o[1], o[2], o[3], outward );
				Quad( i[0], i[1], i[2], i[3], -outward );
			}
		// The broken edges round it.
		for ( var c = 0; c < cols; c++ )
		{
			foreach ( var r in new[] { 0, rows } )
			{
				var a = Point( c, r, false ); var b = Point( c + 1, r, false );
				Quad( a, b, Point( c + 1, r, true ), Point( c, r, true ), r == 0 ? Vector3.Down : Vector3.Up );
			}
		}
		for ( var r = 0; r < rows; r++ )
		{
			foreach ( var c in new[] { 0, cols } )
			{
				var a = Point( c, r, false ); var b = Point( c, r + 1, false );
				var side = Radial( a ).Cross( Vector3.Up ) * (c == 0 ? 1f : -1f);
				Quad( a, b, Point( c, r + 1, true ), Point( c, r, true ), side );
			}
		}
		return st.Commit();
	}

	/// <summary> A section's brick as panes that can be knocked off (the look's build calls this in place of one loft). </summary>
	void BuildPanes( Node3D section, int k, Material paint )
	{
		for ( var s = 0; s < PanesPerSection; s++ )
		{
			var node = new Node3D { Name = $"Brick Pane {s}" };
			section.AddChild( node );
			var mesh = SmoothKit.Cached( $"hermit pane {k} {s}", () => PaneMesh( k, s, out _ ) );
			var mid = (s + 0.5f) / PanesPerSection * MathF.Tau;
			var r = TowerRadius( k * SectionHeight + SectionHeight * 0.5f ) - 0.12f;
			var centre = new Vector3( MathF.Sin( mid ) * r, SectionHeight * 0.5f, MathF.Cos( mid ) * r );
			node.AddChild( new MeshInstance3D { Name = "Brick", Mesh = mesh, MaterialOverride = paint } );
			panes.Add( new Pane { Node = node, Centre = centre } );
		}
	}

	/// <summary> The pane of a section a point at this angle round the tower sits on (barnacles and windows go with it). </summary>
	Node3D PaneAt( Node3D section, float angle )
	{
		var a = angle % MathF.Tau;
		if ( a < 0f ) a += MathF.Tau;
		var s = Math.Min( PanesPerSection - 1, (int)(a / (MathF.Tau / PanesPerSection)) );
		return section.GetNodeOrNull<Node3D>( $"Brick Pane {s}" ) ?? section;
	}

	/// <summary> A shot on the tower: it takes the hit, knocks panes off as it falls, and blows at nothing. </summary>
	void HitTower( float damage, Vector3 position, Vector3 direction )
	{
		if ( !TowerStanding ) return;
		towerHealth = MathF.Max( 0f, towerHealth - damage );
		var want = (int)MathF.Floor( (1f - TowerFraction) * panes.Count * KnockedBeforeBlast );
		var knocked = panes.Count - PanesLeft;
		while ( knocked < want )
		{
			Pane nearest = null;
			var best = float.MaxValue;
			foreach ( var p in panes )
			{
				if ( p.Gone || !IsInstanceValid( p.Node ) ) continue;
				var d = (p.Node.GlobalTransform * p.Centre).DistanceSquaredTo( position );
				if ( d < best ) { best = d; nearest = p; }
			}
			if ( nearest is null ) break;
			Knock( nearest, direction, 3.5f );
			knocked++;
		}
		if ( towerHealth <= 0f ) BlowTower( direction );
	}

	/// <summary> One pane off the tower, tumbling away with a puff of brick dust. </summary>
	void Knock( Pane p, Vector3 direction, float speed )
	{
		p.Gone = true;
		PanesKnocked++;
		if ( !IsInstanceValid( p.Node ) ) return;
		var at = p.Node.GlobalTransform * p.Centre;
		var outward = (at - tower.GlobalPosition).Flat().SafeNormal();
		var v = (outward + direction.Flat() * 0.4f + Vector3.Up * 0.35f + Rng.InSphere( 0.25f )).SafeNormal() * speed * Rng.Float( 0.7f, 1.3f );
		var gib = Gib.Attach( p.Node, gore, 0.9f / U.In, 80f, 40f, v, new Color( 0.6f, 0.55f, 0.5f ) );
		gib.Stuff = GibKind.Rock;
		gib.AngularVelocity = Rng.InSphere( 2.5f );
		GibKit.Chips( GibRecipes.CaveRock(), at, outward, direction, 0.6f, 3 );
		for ( var i = 0; i < 4; i++ ) GpuFx.SandPuff( at + Rng.InSphere( 0.5f ), outward * Rng.Float( 1f, 3f ) + Rng.InSphere( 1f ), new Color( 0.7f, 0.58f, 0.5f ), Rng.Float( 3f, 6f ), Rng.Float( 0.6f, 1.2f ) );
		Sfx.Play( "rock_crumble", at, 0.7f, Rng.Float( 0.8f, 1.1f ) );
	}

	/// <summary> The tower's health gone: the rest of it blows apart, the lamp room drops onto his back, his belly is out. </summary>
	void BlowTower( Vector3 direction )
	{
		towerHealth = 0f;
		TowerBlasts++;
		Say( "THE LIGHTHOUSE CRUMBLES" );
		foreach ( var p in panes ) if ( !p.Gone ) Knock( p, direction, 8f );
		foreach ( var part in tower.GetChildren().OfType<CreaturePart>().ToList() ) part.QueueFree();
		var centre = tower.GlobalTransform * new Vector3( 0f, TowerTop * 0.5f, 0f );
		for ( var i = 0; i < 4; i++ ) GibKit.Burst( GibRecipes.CaveRock(), centre + Rng.InSphere( 2f ), Rng.InSphere( 1f ) + Vector3.Up * 0.5f, 0.5f, 8 );
		for ( var i = 0; i < 30; i++ ) GpuFx.SandPuff( centre + Rng.InSphere( 3f ), Rng.OnSphere() * Rng.Float( 2f, 7f ), new Color( 0.7f, 0.58f, 0.5f ), Rng.Float( 8f, 16f ), Rng.Float( 1f, 2f ) );
		AlienBlast.Spawn( GetTree().CurrentScene, centre, 1.4f );
		SeaStir.Blast( centre, 12f );
		Sfx.Play( "rock_crumble", centre, 1.6f, 0.6f );
		Sfx.Play( "hermit_roar", GlobalPosition, 1.6f, 1.1f );
		foreach ( var player in PlayerSurvivor.All )
			if ( player.Controller is { } pc && pc.GlobalPosition.DistanceTo( centre ) < 40f ) player.Juice?.Shake( 0.9f );
		if ( AutoTest.Requested ) GD.Print( $"[autotest] lighthouse: the tower blew ({PanesKnocked} panes off)" );
	}

	/// <summary> Each frame once the tower is gone: the gallery and lamp room fall onto his back and bounce once. </summary>
	void Collapse( float dt )
	{
		if ( TowerStanding || gallery is null || !IsInstanceValid( gallery ) ) return;
		collapse = MathF.Min( 1f, collapse + dt / 0.55f );
		var fall = collapse * collapse;
		var y = MathX.Lerp( TowerTop, FallenTop, fall );
		if ( collapse >= 1f )
		{
			if ( !landed )
			{
				landed = true;
				Sfx.Play( "magnet_clang", gallery.GlobalPosition, 1.2f, 0.6f );
				Sfx.Play( "rock_crumble", gallery.GlobalPosition, 1f, 0.8f );
				for ( var i = 0; i < 12; i++ ) GpuFx.SandPuff( gallery.GlobalPosition + Rng.InSphere( 1.6f ), Rng.OnSphere() * 3f, new Color( 0.7f, 0.58f, 0.5f ), Rng.Float( 4f, 8f ), Rng.Float( 0.6f, 1.2f ) );
			}
		}
		gallery.Position = new Vector3( 0f, y, 0f );
	}

	/// <summary> Online: the host's tower health; a joiner's copy knocks and blows to match. </summary>
	void TowerFromHost( float hostHealth )
	{
		if ( towerHealth < 0f || !TowerStanding ) return;
		if ( hostHealth <= 0f ) { BlowTower( lastShotDirection == Vector3.Zero ? Vector3.Forward : lastShotDirection ); return; }
		if ( hostHealth < towerHealth ) HitTower( towerHealth - hostHealth, tower.GlobalTransform * new Vector3( 0f, TowerTop * 0.5f, 0f ), lastShotDirection );
	}

	/// <summary> Dev menu and tests: the tower goes at once. </summary>
	public void BreakTower() { if ( TowerStanding && !IsDead ) BlowTower( -GlobalBasis.Z ); }
}
