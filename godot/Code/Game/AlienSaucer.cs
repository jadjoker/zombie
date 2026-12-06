using Godot;

/// <summary>
/// The crashed alien saucer on the shore (issue #75, user's pick 12/6 from #71: one big landmark with fights inside and
/// out). A grey-green disc 26 m across that ploughed in: a sand berm piled up one side, a trench behind it, hull plates
/// strewn about. Inside, a hub round a purple reactor and three rooms behind a ring wall: the bridge (consoles, pilot
/// seats, a hologram), the specimen lab (glass tubes with things floating in them) and the engine bay (coils, pipes).
/// Ways in: a torn breach into the lab and a hatch into the engine bay. Ways up: the berm and a fallen hull panel, both
/// onto a flat top deck round a glass dome. Area 1 only; placed by a fixed-seed search for level ground clear of the
/// spawns, stations, the landing and the teleporter (the same on every machine), before the dressing and the navmesh.
/// </summary>
public static class AlienSaucer
{
	public static Node3D Root { get; private set; }
	public static bool Placed => Root is not null && GodotObject.IsInstanceValid( Root );
	public static Vector3 Centre { get; private set; }
	/// <summary> Turn about Y (radians) of the saucer's own frame. </summary>
	public static float Yaw { get; private set; }

	public const float FloorRadius = 10.3f, WallIn = 10f, WallOut = 10.5f, Rim = 13f, RimY = 1.4f, Inside = 3.3f, DeckY = 3.6f;
	public const float HubIn = 3.2f, HubOut = 3.6f, DomeRadius = 3f;
	/// <summary> How far round it other things keep off (the berm and panel reach past the rim). </summary>
	public const float KeepRadius = 21f;
	const int Segments = 24;
	/// <summary> Outer wall segments left out: the breach into the lab (two), the hatch into the engine bay. </summary>
	static readonly int[] Openings = { 13, 14, 22 };
	/// <summary> Rooms by their middle angle (degrees, in the saucer's frame); bulkheads stand between them. </summary>
	public static readonly (string Name, float Degrees)[] Rooms = { ("BRIDGE", 90f), ("SPECIMEN LAB", 210f), ("ENGINE BAY", 330f) };
	static readonly float[] Bulkheads = { 30f, 150f, 270f };

	/// <summary> Spots to stand on (`--saucer` walks to each), filled by the build. </summary>
	public static readonly List<(string Name, Vector3 At)> Places = new();
	/// <summary> Screenshot views (`--saucer --shots`). </summary>
	public static readonly List<(string Name, Vector3 Eye, Vector3 Look)> Views = new();

	static StandardMaterial3D Mat( Color c, float rough = 0.5f, float metal = 0f ) =>
		new() { AlbedoColor = c, Roughness = rough, Metallic = metal, RimEnabled = true, Rim = 0.25f, RimTint = 0.5f };
	static StandardMaterial3D Glow( Color c, float energy )
	{
		var m = new StandardMaterial3D { AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = energy, Roughness = 0.3f };
		m.SetMeta( "no_caustics", true );
		return m;
	}
	static StandardMaterial3D Glass( Color c )
	{
		var m = new StandardMaterial3D
		{
			AlbedoColor = c with { A = 0.35f }, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f, Metallic = 0.3f,
			EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = 0.5f, RimEnabled = true, Rim = 0.8f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		m.SetMeta( "no_caustics", true );
		return m;
	}

	static readonly Color Teal = new( 0.25f, 1f, 0.85f ), Purple = new( 0.7f, 0.3f, 1f ), Pink = new( 1f, 0.45f, 0.75f );
	static readonly Dictionary<string, Material> Materials = new()
	{
		["hull"] = Mat( new Color( 0.56f, 0.64f, 0.6f ), 0.35f, 0.6f ),        // grey with a green cast
		["hull_dark"] = Mat( new Color( 0.24f, 0.29f, 0.28f ), 0.4f, 0.5f ),
		["panel"] = Mat( new Color( 0.36f, 0.42f, 0.42f ), 0.5f, 0.4f ),
		["floor"] = Mat( new Color( 0.18f, 0.21f, 0.22f ), 0.6f, 0.3f ),
		["scorch"] = Mat( new Color( 0.1f, 0.09f, 0.08f ), 0.95f ),
		["sand"] = Mat( new Color( 0.62f, 0.56f, 0.44f ), 0.95f ),
		["rock"] = Mat( new Color( 0.4f, 0.38f, 0.36f ), 0.9f ),
		["cable"] = Mat( new Color( 0.06f, 0.06f, 0.08f ), 0.6f ),
		["flesh"] = Mat( new Color( 0.95f, 0.55f, 0.6f ), 0.6f ),
		["glow_teal"] = Glow( Teal, 2.2f ),
		["glow_purple"] = Glow( Purple, 2.4f ),
		["glow_pink"] = Glow( Pink, 2f ),
		["glass"] = Glass( Teal ),
	};
	static readonly string[] NoShadow = { "glow_teal", "glow_purple", "glow_pink", "glass" };

	/// <summary> Whether a point is on the saucer's footprint (the rim and a little past it). </summary>
	public static bool Covers( Vector3 at ) => Placed && at.Flat().DistanceTo( Centre.Flat() ) < Rim + 2f;

	public static void Clear()
	{
		if ( Placed ) { Root.GetParent()?.RemoveChild( Root ); Root.Free(); }
		Root = null;
		Places.Clear();
		Views.Clear();
	}

	/// <summary> Lays it in area 1 (Level, before the dressing): finds level ground and marks it taken. </summary>
	public static void Build( Node3D level, List<(Vector3 Position, float Radius)> taken )
	{
		Clear();
		if ( !SeaTerrain.Active || SeaTerrain.Area != 1 ) return;
		var keepOff = level.GetTree().GetNodesInGroup( "spawn_point" ).OfType<Node3D>().Select( n => (n.GlobalPosition, 6f + KeepRadius) ).ToList();
		keepOff.AddRange( level.GetTree().GetNodesInGroup( "buy_station" ).OfType<Node3D>().Select( n => (n.GlobalPosition, 6f + KeepRadius) ) );
		keepOff.Add( (Vector3.Zero, 10f + KeepRadius) );   // the dive's landing
		keepOff.Add( (AreaTwo.TeleporterNear, 8f + KeepRadius) );
		// The level's own rocks, kelp and cliffs: a spot clear of them wins over a slightly flatter one.
		var dressing = level.FindChildren( "*", "Node3D", true, false ).OfType<Node3D>()
			.Where( n => n.GetParent() is { } par && Level.Kind( par ) == "Dressing" && Level.Kind( n ) != "Sand" ).ToList();
		static bool Cliff( Node n ) => Level.Kind( n ).StartsWith( "Cliff", StringComparison.OrdinalIgnoreCase ) || n.Name.ToString().Contains( "cliff", StringComparison.OrdinalIgnoreCase );
		var random = new Random( 7500 );
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		Vector3? best = null;
		var bestSpread = float.MaxValue;
		for ( var tries = 0; tries < 300; tries++ )
		{
			var angle = R( 0f, MathF.Tau );
			var radius = R( 26f, 52f );
			var at = new Vector3( MathF.Cos( angle ) * radius, 0f, MathF.Sin( angle ) * radius );
			if ( keepOff.Any( o => o.Item1.Flat().DistanceTo( at ) < o.Item2 ) ) continue;
			// The flattest spot: the spread of the ground under the rim (and a ring past it).
			float low = float.MaxValue, high = float.MinValue;
			foreach ( var r in new[] { 0f, 5f, 10f, Rim, Rim + 3f } )
				for ( var k = 0; k < 16; k++ )
				{
					var h = SeaTerrain.HeightAt( at + new Vector3( MathF.Cos( k * MathF.Tau / 16f ), 0f, MathF.Sin( k * MathF.Tau / 16f ) ) * r );
					low = MathF.Min( low, h ); high = MathF.Max( high, h );
				}
			var score = high - low;
			foreach ( var d in dressing )
				if ( d.GlobalPosition.Flat().DistanceTo( at ) < Rim + 3f ) score += Cliff( d ) ? 4f : 1f;
			if ( score < bestSpread ) { bestSpread = score; best = at; }
		}
		if ( best is not { } spot ) { GD.Print( "[saucer] no room for the saucer" ); return; }
		var floor = float.MinValue;
		for ( var k = 0; k < 24; k++ )
			foreach ( var r in new[] { 0f, 4f, 8f, FloorRadius } )
				floor = MathF.Max( floor, SeaTerrain.HeightAt( spot + new Vector3( MathF.Cos( k * MathF.Tau / 24f ), 0f, MathF.Sin( k * MathF.Tau / 24f ) ) * r ) );
		Centre = spot with { Y = floor + 0.05f };
		// What is left of it under the hull goes (before VegetationColliders gives it a collider).
		var cleared = 0;
		foreach ( var d in dressing )
			if ( d.GlobalPosition.Flat().DistanceTo( spot ) < (Cliff( d ) ? Rim : Rim + 1.5f) ) { d.GetParent().RemoveChild( d ); d.Free(); cleared++; }
		// The breach (the lab, 202.5 degrees in its own frame) looks toward the landing.
		var toLanding = MathF.Atan2( -spot.Z, -spot.X );
		Yaw = MathX.Rad( 202.5f ) - toLanding;   // so that frame angle 202.5 lands on the world angle toward the landing
		Root = new Node3D { Name = "Alien Saucer" };
		level.AddChild( Root );
		Root.GlobalTransform = new Transform3D( new Basis( Vector3.Up, Yaw ), Centre );
		var kit = new MeshKit( Root, Materials, "Saucer Body", NoShadow );
		BuildHull( kit );
		BuildInside( kit );
		BuildWaysUp( kit );
		BuildCrash( kit, random );
		kit.Commit();
		Lights();
		taken.Add( (Centre, KeepRadius) );
		GD.Print( $"[saucer] at {Centre.X:0.0},{Centre.Y:0.0},{Centre.Z:0.0} (score {bestSpread:0.00}, cleared {cleared}), {kit.Pieces} pieces, {kit.Solids} colliders" );
	}

	// ---- The saucer's own frame: angles in degrees round its middle, Y up from its floor ----

	/// <summary> A point in the saucer's frame (radius, angle, height) in the root's space. </summary>
	static Vector3 P( float r, float degrees, float y ) => new( MathF.Cos( MathX.Rad( degrees ) ) * r, y, MathF.Sin( MathX.Rad( degrees ) ) * r );
	/// <summary> A turn whose X runs round the circle (tangent), Y up, Z out from the middle, at an angle. </summary>
	static Basis Round( float degrees )
	{
		var a = MathX.Rad( degrees );
		var outward = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
		var tangent = new Vector3( -MathF.Sin( a ), 0f, MathF.Cos( a ) );
		return new Basis( -tangent, Vector3.Up, outward );   // right-handed: X x Y = Z
	}
	static Vector3 World( Vector3 local ) => Root.GlobalTransform * local;
	/// <summary> The sea floor's height under a point of the saucer's frame, in that frame. </summary>
	static float GroundY( Vector3 local ) => SeaTerrain.HeightAt( World( local ) ) - Centre.Y;

	/// <summary> A sloped band of the shell from (r1, y1) to (r2, y2) over one segment. </summary>
	static void Band( MeshKit kit, string key, float degrees, float r1, float y1, float r2, float y2, bool solid )
	{
		var a = MathX.Rad( degrees );
		var outward = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
		var tangent = new Vector3( -MathF.Sin( a ), 0f, MathF.Cos( a ) );
		var from = outward * r1 + Vector3.Up * y1;
		var to = outward * r2 + Vector3.Up * y2;
		var along = (to - from).Normalized();
		var turn = new Basis( tangent, along, tangent.Cross( along ) );
		var chord = 2f * MathF.Max( r1, r2 ) * MathF.Sin( MathF.PI / Segments ) + 0.08f;
		kit.Box( key, (from + to) * 0.5f, new Vector3( chord, from.DistanceTo( to ), 0.3f ), turn, solid );
	}

	static void BuildHull( MeshKit kit )
	{
		var step = 360f / Segments;
		for ( var k = 0; k < Segments; k++ )
		{
			var a = k * step;
			var open = Openings.Contains( k );
			var turn = Round( a );
			var chordIn = 2f * WallOut * MathF.Sin( MathF.PI / Segments ) + 0.06f;
			if ( !open )
			{
				// The inner wall (what is seen inside), the shell's two bands outside it (what is seen outside).
				kit.Box( "hull_dark", P( (WallIn + WallOut) * 0.5f, a, Inside * 0.5f ), new Vector3( chordIn, Inside, WallOut - WallIn ), turn );
				Band( kit, "hull", a, WallOut + 1f, -0.6f, Rim, RimY, solid: true );
				Band( kit, "hull", a, Rim, RimY, WallOut, DeckY, solid: true );
				// Lights: a band of portholes round the inside, a running light on the rim.
				kit.Box( k % 2 == 0 ? "glow_teal" : "hull_dark", P( WallIn - 0.02f, a, 2.2f ), new Vector3( 0.5f, 0.3f, 0.05f ), turn, solid: false );
				if ( k % 2 == 0 ) kit.Sphere( "glow_teal", P( Rim + 0.12f, a, RimY ), 0.22f, 8 );
			}
			else
			{
				// Torn: jagged plates bent out round the hole, cables hanging in it.
				kit.Box( "panel", P( Rim - 0.3f, a - step * 0.42f, RimY + 0.4f ), new Vector3( 1.2f, 1.6f, 0.12f ), turn * new Basis( Vector3.Forward, 0.5f ) * new Basis( Vector3.Right, 0.4f ), solid: false );
				kit.Box( "panel", P( Rim - 0.6f, a + step * 0.42f, 2.6f ), new Vector3( 1f, 1.2f, 0.12f ), turn * new Basis( Vector3.Forward, -0.6f ), solid: false );
				kit.Cylinder( "cable", P( WallOut + 0.4f, a - step * 0.25f, Inside - 0.7f ), 0.04f, 1.4f, sides: 6 );
				kit.Cylinder( "cable", P( WallOut + 0.6f, a + step * 0.2f, Inside - 0.5f ), 0.04f, 1.0f, sides: 6 );
			}
		}
		// The floor, and the ceiling that is the top deck. Round, with matching round colliders.
		kit.Cylinder( "floor", new Vector3( 0f, -0.1f, 0f ), FloorRadius, 0.2f, sides: 32 );
		kit.Solid( new CylinderShape3D { Radius = FloorRadius, Height = 0.2f }, new Transform3D( Basis.Identity, new Vector3( 0f, -0.1f, 0f ) ) );
		kit.Cylinder( "hull", new Vector3( 0f, (Inside + DeckY) * 0.5f, 0f ), WallOut + 0.05f, DeckY - Inside, sides: 32 );
		kit.Solid( new CylinderShape3D { Radius = WallOut, Height = DeckY - Inside }, new Transform3D( Basis.Identity, new Vector3( 0f, (Inside + DeckY) * 0.5f, 0f ) ) );
		kit.Cylinder( "hull_dark", new Vector3( 0f, Inside - 0.02f, 0f ), WallIn, 0.04f, sides: 32 );   // the ceiling seen from inside
		// The top deck: a ring of light at its edge, the glass dome, three fins.
		for ( var k = 0; k < 32; k++ ) kit.Box( "glow_purple", P( WallOut - 0.35f, k * 360f / 32f, DeckY + 0.03f ), new Vector3( 0.7f, 0.06f, 0.12f ), Round( k * 360f / 32f ), solid: false );
		kit.Add( "glass", new SphereMesh { Radius = DomeRadius, Height = DomeRadius, IsHemisphere = true, RadialSegments = 24, Rings = 8 }, new Transform3D( Basis.Identity, new Vector3( 0f, DeckY, 0f ) ) );
		kit.Cylinder( "hull_dark", new Vector3( 0f, DeckY + 0.12f, 0f ), DomeRadius + 0.25f, 0.24f, sides: 24 );
		kit.Solid( new CylinderShape3D { Radius = DomeRadius - 0.3f, Height = DomeRadius * 0.85f }, new Transform3D( Basis.Identity, new Vector3( 0f, DeckY + DomeRadius * 0.425f, 0f ) ) );
		kit.Solid( new CylinderShape3D { Radius = DomeRadius + 0.25f, Height = 0.24f }, new Transform3D( Basis.Identity, new Vector3( 0f, DeckY + 0.12f, 0f ) ) );
		kit.Sphere( "glow_purple", new Vector3( 0f, DeckY + 0.9f, 0f ), 0.7f, 12 );   // something still alive in there
		foreach ( var a in new[] { 60f, 180f, 300f } )
		{
			kit.Box( "hull_dark", P( WallOut - 1f, a, DeckY + 0.9f ), new Vector3( 0.25f, 1.8f, 2.2f ), Round( a ) * new Basis( Vector3.Right, -0.35f ) );
			kit.Box( "glow_purple", P( WallOut - 0.55f, a, DeckY + 1.6f ), new Vector3( 0.28f, 0.12f, 1f ), Round( a ) * new Basis( Vector3.Right, -0.35f ), solid: false );
		}
	}

	static void BuildInside( MeshKit kit )
	{
		// The ring wall round the hub, open to each room; the reactor in the middle.
		const int ring = 12;
		for ( var k = 0; k < ring; k++ )
		{
			var a = 15f + k * 360f / ring;
			if ( Rooms.Any( r => MathF.Abs( Mathf.AngleDifference( MathX.Rad( a ), MathX.Rad( r.Degrees ) ) ) < MathX.Rad( 16f ) ) ) continue;
			var chord = 2f * HubOut * MathF.Sin( MathF.PI / ring ) + 0.06f;
			kit.Box( "panel", P( (HubIn + HubOut) * 0.5f, a, Inside * 0.5f ), new Vector3( chord, Inside, HubOut - HubIn ), Round( a ) );
			kit.Box( "glow_purple", P( HubIn - 0.02f, a, 2.8f ), new Vector3( chord * 0.7f, 0.1f, 0.04f ), Round( a ), solid: false );
		}
		kit.Cylinder( "hull_dark", new Vector3( 0f, 0.3f, 0f ), 1.3f, 0.6f, sides: 16 );
		kit.Cylinder( "glow_purple", new Vector3( 0f, Inside * 0.5f, 0f ), 0.7f, Inside - 0.6f, sides: 16 );
		kit.Cylinder( "hull_dark", new Vector3( 0f, Inside - 0.3f, 0f ), 1.3f, 0.6f, sides: 16 );
		foreach ( var y in new[] { 1.1f, 1.8f, 2.5f } ) kit.Cylinder( "hull_dark", new Vector3( 0f, y, 0f ), 0.78f, 0.12f, sides: 16 );
		kit.Solid( new CylinderShape3D { Radius = 1.3f, Height = Inside }, new Transform3D( Basis.Identity, new Vector3( 0f, Inside * 0.5f, 0f ) ) );
		// The bulkheads between the rooms, each with a doorway near the hull.
		foreach ( var a in Bulkheads )
		{
			var turn = new Basis( Vector3.Up, -MathX.Rad( a ) );   // X out along the angle
			void Wall( float r0, float r1 ) => kit.Box( "panel", P( (r0 + r1) * 0.5f, a, Inside * 0.5f ), new Vector3( r1 - r0, Inside, 0.4f ), turn );
			Wall( HubOut, 6.2f );
			Wall( 8.4f, WallIn );
			kit.Box( "panel", P( 7.3f, a, Inside - 0.35f ), new Vector3( 2.2f, 0.7f, 0.4f ), turn );   // over the doorway
			kit.Box( "glow_teal", P( 7.3f, a, Inside - 0.75f ), new Vector3( 2.2f, 0.08f, 0.44f ), turn, solid: false );
		}
		// Each room's name over its way in from the hub, facing the hub.
		foreach ( var (name, deg) in Rooms )
		{
			var label = new Label3D
			{
				Text = name, FontSize = 64, PixelSize = 0.006f, Modulate = Teal, OutlineSize = 12, OutlineModulate = new Color( 0f, 0f, 0f, 0.85f ), Shaded = false,
			};
			Root.AddChild( label );
			label.Transform = new Transform3D( Round( deg + 180f ), P( HubIn - 0.1f, deg, 2.75f ) );
		}
		Bridge( kit );
		Lab( kit );
		Engines( kit );
	}

	/// <summary> The bridge: consoles under a wide viewport of light, three pilot seats, a hologram of a blue planet. </summary>
	static void Bridge( MeshKit kit )
	{
		kit.Box( "glow_teal", P( WallIn - 0.03f, 90f, 1.9f ), new Vector3( 9f, 0.9f, 0.05f ), Round( 90f ), solid: false );   // the viewport
		foreach ( var a in new[] { 62f, 76f, 90f, 104f, 118f } )
		{
			kit.Box( "hull_dark", P( 8.7f, a, 0.5f ), new Vector3( 1.4f, 1f, 0.7f ), Round( a ) );
			kit.Box( "glow_teal", P( 8.45f, a, 1.03f ), new Vector3( 1.2f, 0.04f, 0.4f ), Round( a ) * new Basis( Vector3.Right, -0.35f ), solid: false );
		}
		foreach ( var a in new[] { 72f, 90f, 108f } )
		{
			kit.Box( "panel", P( 6.6f, a, 0.3f ), new Vector3( 0.7f, 0.6f, 0.7f ), Round( a ) );
			kit.Box( "panel", P( 6.25f, a, 0.95f ), new Vector3( 0.7f, 0.9f, 0.15f ), Round( a ), solid: false );
		}
		kit.Cylinder( "hull_dark", P( 5.2f, 60f, 0.4f ), 0.5f, 0.8f, sides: 12 );
		kit.Solid( new CylinderShape3D { Radius = 0.5f, Height = 0.8f }, new Transform3D( Basis.Identity, P( 5.2f, 60f, 0.4f ) ) );
		kit.Sphere( "glass", P( 5.2f, 60f, 1.6f ), 0.55f, 14 );
		kit.Sphere( "glow_teal", P( 5.2f, 60f, 1.6f ), 0.35f, 12 );
		kit.Cylinder( "glow_purple", P( 5.2f, 60f, 1.6f ), 0.8f, 0.03f, new Basis( Vector3.Right, 0.4f ), 20 );
	}

	/// <summary> The specimen lab: glass tubes along the wall with sea things floating in them, a table with straps. </summary>
	static void Lab( MeshKit kit )
	{
		var i = 0;
		foreach ( var a in new[] { 160f, 175f, 245f, 260f } )
		{
			var foot = P( 8.9f, a, 0f );
			kit.Cylinder( "hull_dark", foot + Vector3.Up * 0.2f, 0.7f, 0.4f, sides: 14 );
			kit.Cylinder( "glass", foot + Vector3.Up * 1.5f, 0.6f, 2.2f, sides: 14 );
			kit.Cylinder( "hull_dark", foot + Vector3.Up * 2.75f, 0.7f, 0.3f, sides: 14 );
			kit.Solid( new CylinderShape3D { Radius = 0.7f, Height = 2.9f }, new Transform3D( Basis.Identity, foot + Vector3.Up * 1.45f ) );
			// What is in it: a fish, a crab, a little squid, a fish.
			var c = foot + Vector3.Up * 1.5f;
			switch ( i++ % 3 )
			{
				case 0:
					kit.Add( "flesh", new SphereMesh { Radius = 0.22f, Height = 0.3f, RadialSegments = 10, Rings = 6 }, new Transform3D( Basis.Identity.Scaled( new Vector3( 1.8f, 1f, 1f ) ), c ) );
					kit.Cylinder( "flesh", c + Vector3.Right * 0.45f, 0.16f, 0.25f, new Basis( Vector3.Back, MathF.PI * 0.5f ), 6, 0f );
					break;
				case 1:
					kit.Add( "glow_pink", new SphereMesh { Radius = 0.25f, Height = 0.3f, RadialSegments = 10, Rings = 6 }, new Transform3D( Basis.Identity, c ) );
					foreach ( var s in new[] { -1f, 1f } ) kit.Cylinder( "glow_pink", c + new Vector3( s * 0.25f, -0.15f, 0f ), 0.03f, 0.35f, new Basis( Vector3.Back, s * 0.7f ), 5 );
					break;
				default:
					kit.Sphere( "flesh", c + Vector3.Up * 0.25f, 0.2f, 10 );
					for ( var t = 0; t < 5; t++ ) kit.Cylinder( "flesh", c + new Vector3( MathF.Cos( t * 1.26f ) * 0.1f, -0.2f, MathF.Sin( t * 1.26f ) * 0.1f ), 0.03f, 0.5f, sides: 5, topRadius: 0.01f );
					break;
			}
		}
		kit.Box( "panel", P( 6.4f, 235f, 0.45f ), new Vector3( 2.2f, 0.9f, 1f ), Round( 235f ) );
		kit.Box( "glow_teal", P( 6.4f, 235f, 0.92f ), new Vector3( 2f, 0.04f, 0.8f ), Round( 235f ), solid: false );
		kit.Cylinder( "hull_dark", P( 6.4f, 235f, 2.6f ), 0.5f, 0.15f, sides: 12 );
		kit.Sphere( "glow_teal", P( 6.4f, 235f, 2.5f ), 0.2f, 8 );
	}

	/// <summary> The engine bay: two great coils glowing purple, pipes along the wall, cables over the floor, crates. </summary>
	static void Engines( MeshKit kit )
	{
		foreach ( var a in new[] { 295f, 5f } )
		{
			var foot = P( 7.6f, a, 0f );
			kit.Cylinder( "hull_dark", foot + Vector3.Up * 1.6f, 0.9f, 3.2f, sides: 16 );
			kit.Solid( new CylinderShape3D { Radius = 0.9f, Height = Inside }, new Transform3D( Basis.Identity, foot + Vector3.Up * Inside * 0.5f ) );
			for ( var y = 0.5f; y < 3f; y += 0.45f ) kit.Cylinder( "glow_purple", foot + Vector3.Up * y, 0.95f, 0.12f, sides: 16 );
		}
		for ( var a = 280f; a < 382f; a += 6f )
		{
			if ( MathF.Abs( a - 330f ) < 9f ) continue;   // the hatch
			kit.Cylinder( "panel", P( WallIn - 0.25f, a, 2.7f ), 0.12f, 1.2f, Round( a ) * new Basis( Vector3.Back, MathF.PI * 0.5f ), 8 );
		}
		foreach ( var (r, a) in new[] { (5.5f, 300f), (5.2f, 355f) } )
			kit.Box( "panel", P( r, a, 0.45f ), new Vector3( 0.9f, 0.9f, 0.9f ), Round( a + 20f ) );
		kit.Cylinder( "cable", P( 5.5f, 315f, 0.05f ), 0.06f, 4.5f, Round( 315f ) * new Basis( Vector3.Right, MathF.PI * 0.5f ), 6 );
	}

	/// <summary>
	/// Up to the deck: the sand berm it ploughed up on one side, a fallen hull panel on the other. And at the breach and
	/// the hatch, ramps down to the sand where the floor stands above it.
	/// </summary>
	static void BuildWaysUp( MeshKit kit )
	{
		Slope( kit, 120f, "sand", 26f, 3.4f, rocks: true );
		Slope( kit, 0f, "panel", 30f, 2.6f, rocks: false );
		foreach ( var a in new[] { 202.5f, 330f } )
		{
			var outside = P( Rim + 1.5f, a, 0f );
			var drop = -GroundY( outside );
			if ( drop > 0.25f )
			{
				var run = drop / MathF.Tan( MathX.Rad( 22f ) ) + 0.5f;
				Ramp( kit, P( WallOut - 0.3f, a, 0f ), P( WallOut + run, a, GroundY( P( WallOut + run, a, 0f ) ) ), 2.6f, "panel" );
			}
			Places.Add( ($"{(a < 300f ? "breach" : "hatch")} outside", World( P( Rim + 3f, a, 0f ) ) with { Y = SeaTerrain.HeightAt( World( P( Rim + 3f, a, 0f ) ) ) }) );
		}
		Places.Add( ("hub", World( P( 2.4f, 150f, 0f ) )) );
		Places.Add( ("bridge", World( P( 5f, 120f, 0f ) )) );
		Places.Add( ("specimen lab", World( P( 5f, 185f, 0f ) )) );
		Places.Add( ("engine bay", World( P( 5f, 320f, 0f ) )) );
		Places.Add( ("top deck", World( P( 6.5f, 240f, DeckY ) )) );
		Places.Add( ("top deck far side", World( P( 6.5f, 60f, DeckY ) )) );
		Views.Add( ("saucer_outside", World( P( Rim + 16f, 202.5f, 4f ) ), World( new Vector3( 0f, 2f, 0f ) )) );
		Views.Add( ("saucer_berm", World( P( Rim + 12f, 150f, 3f ) ), World( P( 6f, 120f, 2f ) )) );
		Views.Add( ("saucer_hub", World( P( 2.6f, 210f, 1.7f ) ), World( P( 6f, 90f, 1.2f ) )) );
		Views.Add( ("saucer_bridge", World( P( 4.2f, 110f, 1.7f ) ), World( P( 9f, 80f, 1.2f ) )) );
		Views.Add( ("saucer_lab", World( P( 4.4f, 200f, 1.7f ) ), World( P( 9f, 240f, 1.3f ) )) );
		Views.Add( ("saucer_engine", World( P( 4.4f, 340f, 1.7f ) ), World( P( 8f, 300f, 1.5f ) )) );
		Views.Add( ("saucer_deck", World( P( 9f, 240f, DeckY + 1.7f ) ), World( new Vector3( 0f, DeckY + 1f, 0f ) )) );
	}

	/// <summary> A walkway from the sand at an angle (degrees) up over the rim onto the deck. </summary>
	static void Slope( MeshKit kit, float degrees, string key, float steep, float width, bool rocks )
	{
		// Its top at the deck's edge: from there out it stays over the shell (which falls away more steeply).
		var top = P( WallOut + 0.05f, degrees, DeckY );
		var run = DeckY / MathF.Tan( MathX.Rad( steep ) );
		var bottom = P( WallOut + run, degrees, 0f );
		bottom.Y = GroundY( bottom );
		run = (DeckY - bottom.Y) / MathF.Tan( MathX.Rad( steep ) );   // again, with the ground it reaches
		bottom = P( WallOut + 0.05f + run, degrees, 0f );
		bottom.Y = GroundY( bottom ) - 0.05f;
		Ramp( kit, bottom, top, width, key );
		if ( rocks )
		{
			// Sand heaped along its sides and rocks thrown up in it: low, to the sides of the walkway.
			for ( var t = 0.1f; t < 0.95f; t += 0.14f )
				foreach ( var s in new[] { -1f, 1f } )
				{
					var along = bottom.Lerp( top, t );
					var side = Round( degrees ).X * s * (width * 0.5f + 0.3f);
					kit.Add( "sand", new SphereMesh { Radius = 0.7f, Height = 0.8f, RadialSegments = 8, Rings = 4 }, new Transform3D( Basis.Identity, along + side + Vector3.Down * 0.3f ) );
					kit.Add( "rock", new SphereMesh { Radius = 0.25f, Height = 0.4f, RadialSegments = 6, Rings = 3 }, new Transform3D( new Basis( Vector3.Up, t * 9f ), along + side * 1.3f ) );
				}
		}
	}

	/// <summary> A slab whose top runs from one point to another (in the saucer's frame), with a matching collider. </summary>
	static void Ramp( MeshKit kit, Vector3 from, Vector3 to, float width, string key )
	{
		var run = to - from;
		var length = run.Length();
		var x = run / length;
		var z = x.Cross( Vector3.Up ).Normalized();
		var y = z.Cross( x );
		const float thick = 0.4f;
		kit.Box( key, (from + to) * 0.5f - y * thick * 0.5f, new Vector3( length + 0.3f, thick, width ), new Basis( x, y, z ) );
		var steps = (int)(length / 0.6f);
		for ( var i = 1; i < steps; i++ )
			kit.Box( "glow_teal", from + run * (i / (float)steps) + y * 0.02f, new Vector3( 0.05f, 0.03f, width * 0.5f ), new Basis( x, y, z ), solid: false );
	}

	/// <summary> The crash: a trench ploughed behind it, hull plates and bits strewn over the sand, scorched patches. </summary>
	static void BuildCrash( MeshKit kit, Random random )
	{
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		Vector3 OnGround( Vector3 local, float lift = 0f ) => local with { Y = GroundY( local ) + lift };
		// The trench: low ridges of sand either side of a dark furrow, running back from the rim (frame angle 30).
		for ( var d = 0f; d < 16f; d += 1.6f )
		{
			var mid = P( Rim + 1f + d, 30f, 0f );
			var side = Round( 30f ).X;
			kit.Box( "scorch", OnGround( mid, 0.02f ), new Vector3( 2.4f, 0.04f, 1.8f ), Round( 30f ), solid: false );
			foreach ( var s in new[] { -1f, 1f } )
				kit.Add( "sand", new SphereMesh { Radius = 0.9f, Height = 0.6f, RadialSegments = 8, Rings = 4 }, new Transform3D( Basis.Identity.Scaled( new Vector3( 1f, 1f, 1.6f ) ), OnGround( mid + side * s * 1.9f, -0.05f ) ) );
		}
		// Plates and bits thrown off.
		for ( var i = 0; i < 9; i++ )
		{
			var at = OnGround( P( R( Rim + 2f, Rim + 12f ), R( 0f, 360f ), 0f ), 0.06f );
			kit.Box( i % 3 == 0 ? "hull_dark" : "panel", at, new Vector3( R( 0.6f, 1.6f ), 0.08f, R( 0.5f, 1.2f ) ), new Basis( Vector3.Up, R( 0f, 6.3f ) ) * new Basis( Vector3.Right, R( -0.2f, 0.2f ) ), solid: false );
			if ( i % 2 == 0 ) kit.Sphere( "glow_teal", at + Vector3.Up * 0.08f, 0.1f, 6 );
		}
		// Scorch marks round the rim.
		for ( var k = 0; k < 10; k++ )
		{
			var a = k * 36f + R( -8f, 8f );
			kit.Box( "scorch", OnGround( P( Rim + R( 0.5f, 2.5f ), a, 0f ), 0.02f ), new Vector3( R( 1.5f, 3f ), 0.03f, R( 1f, 2f ) ), Round( a ), solid: false );
		}
	}

	static void Lights()
	{
		void Light( Vector3 local, Color c, float energy, float range )
		{
			var l = new OmniLight3D { LightColor = c, LightEnergy = energy, OmniRange = range, ShadowEnabled = false };
			Root.AddChild( l );
			l.Position = local;
		}
		Light( new Vector3( 0f, 2.4f, 0f ), Purple, 2.2f, 6f );
		Light( P( 7f, 90f, 2.6f ), Teal, 2.4f, 8f );
		Light( P( 7f, 210f, 2.6f ), new Color( 0.5f, 1f, 0.8f ), 2.2f, 8f );
		Light( P( 7f, 330f, 2.6f ), Pink, 2.2f, 8f );
		Light( new Vector3( 0f, DeckY + 3f, 0f ), Purple, 2f, 12f );
	}
}
