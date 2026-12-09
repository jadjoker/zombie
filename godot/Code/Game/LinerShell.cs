using Godot;

/// <summary>
/// The whole liner from outside (issue #77, user's ask: the ENTIRE ship comes down, not a piece of it, and looks the
/// part), cheap enough to fall and lie there all wave. A hull with a round bilge and a keel, a raked stem and a counter
/// stern, in its bands (red below the waterline, black topsides, a white sheer strake, plate seams and rust); two tiers
/// of white superstructure with rows of windows, some still lit; a bridge; four buff funnels with black tops and steam
/// pipes; ventilator cowls; two masts with the aerial strung between; lifeboats in davits; weed and barnacles grown
/// over its bottom; portholes, some glowing. About 240 m long, a few dozen draw calls.
/// Ship space: X along the ship (bow +X), the near side's face at Z = 0, the far side at -Beam, Y up from the waterline-ish.
/// The breach section (Teleporter) covers |X| &lt; <see cref="BreachHalf"/> on the near face, so the hull leaves it out.
/// </summary>
public static class LinerShell
{
	/// <summary> Half its length: it lies along the shore basin's rim, whose walls rise about 95 m out each way (it was 120, and its ends were in the rock). </summary>
	public const float Half = 88f, Beam = 28f, Deck = 23.6f, Keel = -7f, Waterline = 6f, BreachHalf = 22f;
	public const float HouseX0 = -46f, HouseX1 = 41f, HouseH = 9.6f, UpperX0 = -37f, UpperX1 = 32f, UpperH = 3.4f;
	public static readonly float[] Funnels = { 27f, 8f, -11f, -30f };

	/// <summary> What can come away when it hits: funnels and masts (each on a pivot at its foot), the lifeboats. </summary>
	public sealed class Parts
	{
		public readonly List<Node3D> Funnels = new();
		public readonly List<Node3D> Masts = new();
		public readonly List<MeshInstance3D> Boats = new();
		public Node3D Root;
	}

	/// <summary> How far the near face sits from the centre line at this X (the bow fines to a stem, the stern rounds in). </summary>
	public static float HalfBeam( float x )
	{
		var b = Beam * 0.5f;
		if ( x > 42f ) { var k = (x - 42f) / (Half - 42f); return b * MathF.Max( 0.03f, 1f - k * k * 0.97f ); }
		if ( x < -60f ) { var k = (-60f - x) / (Half - 60f); return b * MathF.Max( 0.3f, 1f - k * k * 0.7f ); }
		return b;
	}

	/// <summary> The deck's sheer: it sweeps up toward the bow and a little to the stern. </summary>
	public static float DeckAt( float x ) => Deck + (x > 0f ? x * x * 0.00022f : x * x * 0.0001f);

	static float Smooth( float a, float b, float x ) { var t = Mathf.Clamp( (x - a) / (b - a), 0f, 1f ); return t * t * (3f - 2f * t); }

	static Node3D template;

	/// <summary>
	/// Puts one under `parent` in ship space; colliders go on `body`. `place` maps ship space to the parent's. The model is
	/// built once (the loading screen does it) and copied after: building it took 160 ms, a hitch as it began to fall.
	/// </summary>
	public static Parts Build( Node3D parent, StaticBody3D body, Transform3D place )
	{
		template ??= Model();
		var root = (Node3D)template.Duplicate();
		root.Transform = place;
		parent.AddChild( root );
		var parts = new Parts { Root = root };
		foreach ( var child in root.GetChildren() )
			switch ( child )
			{
				case Node3D { Name: var n } f when n.ToString().StartsWith( "Funnel" ) && f is not MeshInstance3D: parts.Funnels.Add( f ); break;
				case Node3D { Name: var n } m when n.ToString().StartsWith( "Mast" ) && m is not MeshInstance3D: parts.Masts.Add( m ); break;
				case MeshInstance3D { Name: var n } b when n.ToString().StartsWith( "Lifeboat" ): parts.Boats.Add( b ); break;
			}
		// ---- Solid along its whole side outside the breach section (the breach's own plates are solid there). ----
		foreach ( var s in new[] { -1f, 1f } )
		{
			var x0 = BreachHalf;
			var x1 = Half - 14f;
			var centre = new Vector3( s * (x0 + x1) * 0.5f, (Keel + Deck) * 0.5f, -Beam * 0.5f );
			body.AddChild( new CollisionShape3D { Name = "Liner Side", Shape = new BoxShape3D { Size = new Vector3( x1 - x0, Deck - Keel, Beam - 1f ) }, Transform = place * new Transform3D( Basis.Identity, centre ) } );
		}
		body.AddChild( new CollisionShape3D { Name = "Liner Middle", Shape = new BoxShape3D { Size = new Vector3( BreachHalf * 2f, Deck - Keel, Beam - 6f ) }, Transform = place * new Transform3D( Basis.Identity, new Vector3( 0f, (Keel + Deck) * 0.5f, -Beam * 0.5f - 3f ) ) } );
		return parts;
	}

	/// <summary> Builds the model, in ship space. </summary>
	static Node3D Model()
	{
		var red = ShipTextures.Scanned( ShipTextures.Paint, new Color( 0.78f, 0.16f, 0.1f ), 3f );
		var black = ShipTextures.Scanned( ShipTextures.Plates, new Color( 0.5f, 0.5f, 0.55f ), 4f );
		var white = ShipTextures.Scanned( ShipTextures.Paint, new Color( 0.95f, 0.94f, 0.9f ), 3f );
		var stained = ShipTextures.Scanned( ShipTextures.Paint, new Color( 0.82f, 0.78f, 0.68f ), 2.5f );
		var deck = ShipTextures.Scanned( ShipTextures.Planks, new Color( 0.75f, 0.66f, 0.52f ), 3f );
		var buff = ShipTextures.Scanned( ShipTextures.Paint, new Color( 0.92f, 0.66f, 0.34f ), 3f );
		var soot = ShipTextures.Scanned( ShipTextures.Plates, new Color( 0.14f, 0.13f, 0.13f ), 3f );
		var rust = ShipTextures.Scanned( ShipTextures.Rust, Colors.White, 2f, 0.4f );
		var streak = ShipTextures.Scanned( ShipTextures.Rust, new Color( 0.8f, 0.55f, 0.4f ), 1.5f );
		var seam = ShipTextures.Scanned( ShipTextures.Scratched, new Color( 0.25f, 0.25f, 0.27f ), 2f );
		var weed = ShipTextures.Scanned( ShipTextures.Mud, new Color( 0.42f, 0.55f, 0.3f ), 2f );
		var barnacle = ShipTextures.Scanned( ShipTextures.Rock, new Color( 0.55f, 0.52f, 0.45f ), 1f );
		var dark = new StandardMaterial3D { AlbedoColor = new Color( 0.02f, 0.025f, 0.03f ), Roughness = 0.25f };
		// Some lights still burn inside: a warm glow that reads through the murk.
		var lit = new StandardMaterial3D { AlbedoColor = new Color( 1f, 0.82f, 0.5f ), EmissionEnabled = true, Emission = new Color( 1f, 0.72f, 0.38f ), EmissionEnergyMultiplier = 3f };
		var parts = new Parts();
		var root = new Node3D { Name = "Liner" };
		var random = new Random( 7703 );
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);

		// ---- The hull: slices along X, each a ring round its section; smooth shaded, a separate mesh per paint. ----
		var tools = new Dictionary<Material, SurfaceTool>();
		SurfaceTool Tool( Material m )
		{
			if ( tools.TryGetValue( m, out var st ) ) return st;
			st = new SurfaceTool();
			st.Begin( Mesh.PrimitiveType.Triangles );
			return tools[m] = st;
		}
		void Tri( SurfaceTool st, Vector3 a, Vector3 b, Vector3 c ) { st.AddVertex( a ); st.AddVertex( b ); st.AddVertex( c ); }
		// The section, near side up from the keel then the deck then the far side down: (fraction of the half beam, height).
		// The keel rises toward the bow (the forefoot cut away) and the stem rakes forward; the stern overhangs its rudder.
		Vector3[] Ring( float x )
		{
			var hb = HalfBeam( x );
			var top = DeckAt( x );
			var bow = Smooth( 66f, Half, x );
			var stern = Smooth( -72f, -Half, x );
			var keel = Mathf.Lerp( Keel, Waterline - 1f, MathF.Max( bow, stern * 0.9f ) );
			var section = new (float F, float Y)[]
			{
				(0f, keel), (0.5f, keel + 0.3f), (0.82f, keel + 1.4f), (0.97f, keel + 4f), (1f, Waterline), (1.02f, top - 1.6f), (1.02f, top),
			};
			var ring = new Vector3[section.Length * 2];
			for ( var i = 0; i < section.Length; i++ )
			{
				var (f, y) = section[i];
				// Rake: below the deck the stem draws back aft; the counter stern's bottom draws forward.
				var dx = -bow * (top - y) * 0.32f + stern * (top - y) * 0.22f;
				ring[i] = new Vector3( x + dx, y, -Beam * 0.5f + hb * f );
				ring[section.Length * 2 - 1 - i] = new Vector3( x + dx, y, -Beam * 0.5f - hb * f );
			}
			return ring;
		}
		// Which paint each edge of the ring gets: near bottom red to the waterline, black, white strake, deck, and back down.
		var n = 7;
		Material EdgePaint( int e )
		{
			if ( e == n - 1 ) return deck;                // near deck edge to far deck edge
			var side = e < n - 1 ? e : 2 * n - 2 - e;    // mirror the far side onto the near one
			return side < 4 ? red : side == 4 ? black : white;
		}
		var xs = new List<float>();
		for ( var x = -Half; x < Half - 0.01f; x += x > 40f || x < -60f ? 2.5f : 6f ) xs.Add( x );
		xs.Add( Half );
		foreach ( var cut in new[] { -BreachHalf + 0.4f, BreachHalf - 0.4f } ) if ( !xs.Contains( cut ) ) xs.Add( cut );
		xs.Sort();
		for ( var i = 0; i + 1 < xs.Count; i++ )
		{
			var (x0, x1) = (xs[i], xs[i + 1]);
			var (r0, r1) = (Ring( x0 ), Ring( x1 ));
			var inBreach = x0 >= -BreachHalf && x1 <= BreachHalf;
			for ( var e = 0; e < r0.Length - 1; e++ )
			{
				// The breach section's own plates make the near face there (and leave its mouth open).
				if ( inBreach && e >= 3 && e < n - 1 ) continue;
				var st = Tool( EdgePaint( e ) );
				Tri( st, r0[e], r1[e], r0[e + 1] );
				Tri( st, r0[e + 1], r1[e], r1[e + 1] );
			}
		}
		foreach ( var (m, st) in tools )
		{
			st.GenerateNormals();
			root.AddChild( new MeshInstance3D { Name = "Hull", Mesh = st.Commit(), MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		}
		// The ends: the stem closes to a line already; the stern gets a flat transom.
		{
			var st = new SurfaceTool();
			st.Begin( Mesh.PrimitiveType.Triangles );
			st.SetSmoothGroup( uint.MaxValue );
			var r = Ring( -Half );
			var mid = new Vector3( -Half + 1.5f, (Waterline + DeckAt( -Half )) * 0.5f, -Beam * 0.5f );
			for ( var e = 0; e < r.Length; e++ ) Tri( st, r[e], r[(e + 1) % r.Length], mid );
			var bowRing = Ring( Half );
			var bowMid = new Vector3( Half - 2f, (Waterline + DeckAt( Half )) * 0.5f, -Beam * 0.5f );
			for ( var e = 0; e < bowRing.Length; e++ ) Tri( st, bowRing[(e + 1) % bowRing.Length], bowRing[e], bowMid );
			st.GenerateNormals();
			var ends = (StandardMaterial3D)black.Duplicate();
			ends.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
			root.AddChild( new MeshInstance3D { Name = "Hull Ends", Mesh = st.Commit(), MaterialOverride = ends, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		}
		float FaceZ( float x ) => -Beam * 0.5f + HalfBeam( x ) * 1.02f + 0.06f;

		// ---- On the hull's side: portholes (some lit), plate seams, rust weeping, weed and barnacles grown over the bottom. ----
		var holes = new List<Transform3D>();
		var glows = new List<Transform3D>();
		var streaks = new List<Transform3D>();
		var seams = new List<Transform3D>();
		var growth = new List<Transform3D>();
		var shells = new List<Transform3D>();
		for ( var x = -Half + 10f; x < Half - 12f; x += 3.2f )
		{
			if ( MathF.Abs( x ) < BreachHalf + 1f ) continue;
			var z = FaceZ( x );
			foreach ( var y in new[] { 11.5f, 15f, 18.8f } )
			{
				if ( y == 18.8f && (x < HouseX0 || x > HouseX1) ) continue;
				var t = new Transform3D( Basis.FromScale( new Vector3( 1.1f, 1.1f, 0.1f ) ), new Vector3( x, y, z ) );
				(random.NextDouble() < 0.32 ? glows : holes).Add( t );
			}
			if ( random.NextDouble() < 0.55 )
			{
				var len = R( 2f, 8f );
				streaks.Add( new Transform3D( Basis.FromScale( new Vector3( R( 0.25f, 0.6f ), len, 0.05f ) ), new Vector3( x + R( -0.3f, 0.3f ), 14.4f - len * 0.5f, z ) ) );
			}
		}
		// Seams: long thin strakes along the side, broken where the breach is.
		for ( var x = -Half + 8f; x < Half - 10f; x += 6f )
		{
			if ( MathF.Abs( x + 3f ) < BreachHalf + 1f ) continue;
			var z = FaceZ( x + 3f );
			foreach ( var y in new[] { 9f, 13.2f, 17f, 20.6f } )
				seams.Add( new Transform3D( Basis.FromScale( new Vector3( 6f, 0.16f, 0.06f ) ), new Vector3( x + 3f, y, z ) ) );
		}
		// Weed and barnacle crusts over the red, thick toward the keel.
		for ( var i = 0; i < 260; i++ )
		{
			var x = R( -Half + 6f, Half - 8f );
			if ( MathF.Abs( x ) < BreachHalf + 1f ) continue;
			var y = R( Keel + 2f, Waterline + 2f );
			var z = -Beam * 0.5f + HalfBeam( x ) * (y < Keel + 4f ? 0.95f : 1.01f) + 0.05f;
			var size = R( 1.5f, 5f );
			if ( i % 5 == 0 ) shells.Add( new Transform3D( Basis.FromScale( new Vector3( size * 0.4f, size * 0.3f, 0.35f ) ), new Vector3( x, y, z ) ) );
			else growth.Add( new Transform3D( Basis.FromScale( new Vector3( size, size * R( 0.3f, 0.6f ), 0.3f ) ) * new Basis( Vector3.Back, R( -0.3f, 0.3f ) ), new Vector3( x, y, z ) ) );
		}
		Batch( root, "Portholes", dark, holes );
		Batch( root, "Lit Portholes", lit, glows );
		Batch( root, "Rust Streaks", streak, streaks );
		Batch( root, "Seams", seam, seams );
		Batch( root, "Weed", weed, growth, sphere: true );
		Batch( root, "Barnacles", barnacle, shells, sphere: true );

		// ---- The superstructure: two white tiers, a bridge, rows of windows (a few still lit). ----
		var houseZ = -Beam * 0.5f;
		var houseDepth = Beam - 6f;
		var upperDepth = Beam - 11f;
		MeshInstance3D Box( string name, Material m, Vector3 centre, Vector3 size, Basis? turn = null, Node3D on = null )
		{
			var mi = new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = size }, MaterialOverride = m, Position = centre, Basis = turn ?? Basis.Identity, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			(on ?? root).AddChild( mi );
			return mi;
		}
		var houseMid = (HouseX0 + HouseX1) * 0.5f;
		Box( "Deckhouse", white, new Vector3( houseMid, Deck + HouseH * 0.5f, houseZ ), new Vector3( HouseX1 - HouseX0, HouseH, houseDepth ) );
		Box( "Deckhouse Roof", stained, new Vector3( houseMid, Deck + HouseH + 0.15f, houseZ ), new Vector3( HouseX1 - HouseX0 + 1f, 0.3f, houseDepth + 1.2f ) );
		var upperMid = (UpperX0 + UpperX1) * 0.5f;
		var upperBase = Deck + HouseH + 0.3f;
		Box( "Upper House", white, new Vector3( upperMid, upperBase + UpperH * 0.5f, houseZ ), new Vector3( UpperX1 - UpperX0, UpperH, upperDepth ) );
		Box( "Upper Roof", stained, new Vector3( upperMid, upperBase + UpperH + 0.12f, houseZ ), new Vector3( UpperX1 - UpperX0 + 0.8f, 0.24f, upperDepth + 0.8f ) );
		Box( "Bridge", white, new Vector3( HouseX1 - 6f, upperBase + 2.4f, houseZ ), new Vector3( 8f, 4.8f, houseDepth + 2f ) );
		Box( "Bridge Roof", stained, new Vector3( HouseX1 - 6f, upperBase + 4.9f, houseZ ), new Vector3( 9f, 0.25f, houseDepth + 3f ) );
		// A rail along the deck edge and round the house roofs.
		foreach ( var (x0, x1, y, z) in new[] { (-Half + 6f, Half - 10f, 0f, 0f), (HouseX0, HouseX1, Deck + HouseH + 1.1f, houseZ + houseDepth * 0.5f + 0.5f) } )
			for ( var x = x0; x < x1; x += 8f )
			{
				var xm = x + 4f;
				var yy = y == 0f ? DeckAt( xm ) + 1f : y;
				var zz = z == 0f ? FaceZ( xm ) - 0.3f : z;
				Box( "Rail", white, new Vector3( xm, yy, zz ), new Vector3( 8f, 0.12f, 0.12f ) );
			}
		var windows = new List<Transform3D>();
		var litWindows = new List<Transform3D>();
		void Window( float x, float y, float z, Vector3 scale ) => (random.NextDouble() < 0.18 ? litWindows : windows).Add( new Transform3D( Basis.FromScale( scale ), new Vector3( x, y, z ) ) );
		for ( var s = 0; s < 3; s++ )
			for ( var x = HouseX0 + 2f; x < HouseX1 - 1f; x += 2.4f )
				Window( x, Deck + 1.7f + s * 3.2f, houseZ + houseDepth * 0.5f + 0.05f, new Vector3( 1.5f, s == 0 ? 1.8f : 1.3f, 0.1f ) );
		for ( var x = UpperX0 + 2f; x < UpperX1 - 1f; x += 3f )
			Window( x, upperBase + 1.8f, houseZ + upperDepth * 0.5f + 0.05f, new Vector3( 2f, 1.3f, 0.1f ) );
		for ( var x = HouseX1 - 9.5f; x < HouseX1 - 2f; x += 1.4f )
			Window( x, upperBase + 3.2f, houseZ + (houseDepth + 2f) * 0.5f + 0.05f, new Vector3( 1.1f, 1.3f, 0.1f ) );
		for ( var z = -2f; z <= 2f; z += 1.4f )
			Window( HouseX1 - 1.95f, upperBase + 3.2f, houseZ + z * 5f, new Vector3( 0.1f, 1.3f, 1.1f ) );
		Batch( root, "Windows", dark, windows );
		Batch( root, "Lit Windows", lit, litWindows );

		// ---- Funnels, each on a pivot at its foot so one can topple: buff, a black top, a steam pipe up its back. ----
		var rake = new Basis( Vector3.Back, 0.1f );
		var oval = Basis.FromScale( new Vector3( 1f, 1f, 0.78f ) );
		var funnelFoot = upperBase + UpperH + 0.2f;
		foreach ( var fx in Funnels )
		{
			var pivot = new Node3D { Name = "Funnel", Position = new Vector3( fx, funnelFoot, houseZ ) };
			root.AddChild( pivot );
			parts.Funnels.Add( pivot );
			void Piece( string name, Mesh mesh, Material m, float up, Basis shape, Vector3 offset = default ) =>
				pivot.AddChild( new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = m, Basis = rake * shape, Position = rake * new Vector3( offset.X, up, offset.Z ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
			Piece( "Casing", new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1.2f, RadialSegments = 16 }, soot, 0.4f, Basis.FromScale( new Vector3( 4.8f, 1f, 3.8f ) ) );
			Piece( "Stack", new CylinderMesh { TopRadius = 4f, BottomRadius = 4.2f, Height = 18f, RadialSegments = 20 }, buff, 9f, oval );
			Piece( "Top", new CylinderMesh { TopRadius = 4.02f, BottomRadius = 4.05f, Height = 3.6f, RadialSegments = 20 }, soot, 16.4f, oval );
			Piece( "Lip", new CylinderMesh { TopRadius = 4.25f, BottomRadius = 4.25f, Height = 0.5f, RadialSegments = 20 }, soot, 18.2f, oval );
			Piece( "Mouth", new CylinderMesh { TopRadius = 3.7f, BottomRadius = 3.7f, Height = 0.2f, RadialSegments = 16 }, dark, 18.4f, oval );
			Piece( "Steam Pipe", new CylinderMesh { TopRadius = 0.35f, BottomRadius = 0.35f, Height = 19f, RadialSegments = 8 }, soot, 9.5f, Basis.Identity, new Vector3( -4.6f, 0f, 0f ) );
			Piece( "Rust", new BoxMesh { Size = new Vector3( 0.6f, 6f, 0.1f ) }, streak, 12f, Basis.Identity, new Vector3( 0.5f, 0f, 3.2f ) );
		}
		// Ventilator cowls round the funnels and along the house roof.
		var vents = new List<Transform3D>();
		for ( var x = UpperX0 + 3f; x < UpperX1 - 2f; x += 5.5f )
		{
			if ( Funnels.Any( f => MathF.Abs( f - x ) < 5.5f ) ) continue;
			foreach ( var side in new[] { -1f, 1f } )
				vents.Add( new Transform3D( Basis.FromScale( new Vector3( 0.9f, 2.6f, 0.9f ) ), new Vector3( x, upperBase + UpperH + 1.4f, houseZ + side * upperDepth * 0.3f ) ) );
		}
		BatchCylinder( root, "Vents", white, vents );
		// Lifeboats in their davits along the upper house edge: loose pieces (they tear away when it hits).
		for ( var x = UpperX0 + 4f; x < UpperX1 - 3f; x += 8.5f )
		{
			if ( Funnels.Any( f => MathF.Abs( f - x ) < 5f ) ) continue;
			var boat = new MeshInstance3D { Name = "Lifeboat", Mesh = new CapsuleMesh { Radius = 1f, Height = 6.8f, RadialSegments = 10, Rings = 2 }, MaterialOverride = white,
				Basis = new Basis( Vector3.Back, MathF.PI * 0.5f ) * Basis.FromScale( new Vector3( 0.9f, 1f, 1.1f ) ), Position = new Vector3( x, upperBase + 1.4f, houseZ + upperDepth * 0.5f + 1.6f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			root.AddChild( boat );
			parts.Boats.Add( boat );
			foreach ( var dx in new[] { -2.6f, 2.6f } )
				Box( "Davit", soot, new Vector3( x + dx, upperBase + 2f, houseZ + upperDepth * 0.5f + 0.9f ), new Vector3( 0.25f, 3.2f, 0.25f ), new Basis( Vector3.Right, 0.35f ) );
		}
		// Masts fore and aft on pivots (the foremast snaps when it hits), the aerial strung between their tops.
		var mastTops = new List<Vector3>();
		foreach ( var mx in new[] { 64f, -66f } )
		{
			var foot = new Vector3( mx, DeckAt( mx ), houseZ );
			var pivot = new Node3D { Name = "Mast", Position = foot };
			root.AddChild( pivot );
			parts.Masts.Add( pivot );
			pivot.AddChild( new MeshInstance3D { Name = "Pole", Mesh = new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.7f, Height = 34f, RadialSegments = 8 }, MaterialOverride = buff, Basis = rake, Position = rake * new Vector3( 0f, 17f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
			pivot.AddChild( new MeshInstance3D { Name = "Yard", Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.22f, Height = 12f, RadialSegments = 6 }, MaterialOverride = soot, Basis = rake * new Basis( Vector3.Right, MathF.PI * 0.5f ), Position = rake * new Vector3( 0f, 28f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
			pivot.AddChild( new MeshInstance3D { Name = "Crow's Nest", Mesh = new CylinderMesh { TopRadius = 0.9f, BottomRadius = 0.8f, Height = 1.6f, RadialSegments = 10 }, MaterialOverride = soot, Basis = rake, Position = rake * new Vector3( 0f, 20f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
			mastTops.Add( foot + rake * new Vector3( 0f, 32f, 0f ) );
		}
		{
			var (a, b) = (mastTops[0], mastTops[1]);
			var mid = (a + b) * 0.5f + Vector3.Down * 3f;   // sagging a little
			foreach ( var (p, q) in new[] { (a, mid), (mid, b) } )
			{
				var along = q - p;
				var up = along.Normalized();
				var side = up.Cross( Vector3.Back ).Normalized();
				root.AddChild( new MeshInstance3D { Name = "Aerial", Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.08f, Height = along.Length(), RadialSegments = 4 }, MaterialOverride = soot,
					Basis = new Basis( side, up, side.Cross( up ) ), Position = (p + q) * 0.5f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
			}
		}
		// Anchors hawsed at the bow.
		Box( "Anchor", soot, new Vector3( Half - 12f, DeckAt( Half - 12f ) - 4f, FaceZ( Half - 12f ) + 0.3f ), new Vector3( 1.4f, 3.2f, 0.5f ) );

		return root;
	}

	static void Batch( Node3D root, string name, Material material, List<Transform3D> transforms, bool sphere = false )
	{
		if ( transforms.Count == 0 ) return;
		Mesh mesh = sphere ? new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 4 } : new BoxMesh();
		var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = transforms.Count };
		for ( var i = 0; i < transforms.Count; i++ ) mm.SetInstanceTransform( i, transforms[i] );
		root.AddChild( new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
	}

	static void BatchCylinder( Node3D root, string name, Material material, List<Transform3D> transforms )
	{
		if ( transforms.Count == 0 ) return;
		var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.4f, Height = 1f, RadialSegments = 8 }, InstanceCount = transforms.Count };
		for ( var i = 0; i < transforms.Count; i++ ) mm.SetInstanceTransform( i, transforms[i] );
		root.AddChild( new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
	}
}
