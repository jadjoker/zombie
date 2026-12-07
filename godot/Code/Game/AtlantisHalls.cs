using Godot;

/// <summary>
/// Atlantis's walk-in halls and quarters (issue #76, user's pick 12/6, from #71: the Abyss was fun because it felt like
/// a real place). Twelve hollow halls stand in the district rows in place of plots (`Districts` skips their ground):
/// a door to the street, a hall inside with its own furnishings and light, and a ramp up through a hatch to a walled
/// roof. The deep halls on the outer row have a balcony floor between (a ramp up to it, another on to the roof).
/// The city is cut into four quarters by the avenues at 0, 90, 180 and 270 degrees, each with its own colour (roofs,
/// lamps, street light, the halls' windows and light) and a signpost on its middle avenue naming its halls.
/// </summary>
public static partial class Atlantis
{
	/// <summary> A quarter: its name, its light colour, and the material keys for its glow and roofs. </summary>
	public static readonly (string Name, Color Light, string Glow, string Roof, string Banner)[] Quarters =
	{
		("TIDE QUARTER", new Color( 0.25f, 1f, 0.85f ), "glow_teal", "teal", "banner_green"),
		("CORAL QUARTER", new Color( 1f, 0.5f, 0.38f ), "glow_coral", "roof_coral", "banner_coral"),
		("CROWN QUARTER", new Color( 0.7f, 0.3f, 1f ), "glow_purple", "purple", "banner_purple"),
		("SUN QUARTER", new Color( 1f, 0.78f, 0.35f ), "glow_gold", "gold", "banner_gold"),
	};

	/// <summary> Which quarter an angle (degrees) is in. </summary>
	public static int QuarterOf( float degrees ) => (int)(((degrees % 360f) + 360f) % 360f / 90f) % 4;

	/// <summary> The district rows a hall can stand in: the row's radius, its ground (inner and outer radius), which way it faces. </summary>
	const float OuterRow = 84.5f, Row71 = 71.5f, Row59 = 59f, Row41 = 41.5f;
	static (float Inner, float Outer, int Facing) RowGround( float row ) => row switch
	{
		OuterRow => (80.5f, 89.6f, -1),   // deep: back to the globe's base
		Row71 => (68f, 75f, -1),
		Row59 => (54.8f, 62.5f, +1),
		_ => (38.5f, 45.4f, -1),          // ring 1, inner row facing the ring street
	};

	public record struct Hall( string Name, string Kind, float Row, float Degrees, float Width );

	/// <summary> The halls: three to a quarter, a deep one on the outer row in each. </summary>
	public static readonly Hall[] Halls =
	{
		new( "BATHHOUSE", "bath", OuterRow, 22.5f, 16f ),
		new( "LIBRARY OF SCROLLS", "library", Row71, 67.5f, 14f ),
		new( "OBSERVATORY", "observatory", Row41, 22.5f, 12f ),
		new( "MARKET HALL", "market", OuterRow, 112.5f, 16f ),
		new( "TREASURY", "treasury", Row59, 150f, 13f ),
		new( "FORGE", "forge", Row41, 112.5f, 12f ),
		new( "THRONE ROOM", "throne", OuterRow, 202.5f, 18f ),
		new( "ARMOURY", "armoury", Row71, 237f, 14f ),
		new( "BARRACKS", "barracks", Row41, 202.5f, 12f ),
		new( "HALL OF STATUES", "statues", OuterRow, 337.5f, 16f ),
		new( "TEMPLE OF THE TIDES", "tides", Row71, 300f, 14f ),
		new( "MAP ROOM", "maps", Row59, 337.5f, 13f ),
	};

	/// <summary> Spots in the halls to stand on (floor, balcony, roof), filled by the build; `--atlantis` walks to each. </summary>
	public static readonly List<(string Name, Vector3 At)> HallPlaces = new();
	static readonly List<(Vector3 At, Color Colour, float Range)> hallLights = new();
	/// <summary> Screenshot views of some halls (`--atlantis --shots`): outside the door, inside it, on the roof. </summary>
	public static readonly List<(string Name, Vector3 Eye, Vector3 Look)> HallViews = new();

	public const float WallThick = 0.4f, DoorWide = 2.8f, DoorTall = 3.6f, RampWide = 2.2f;
	/// <summary> Deep halls: the balcony floor's height and the roof's; the rest: the roof's. </summary>
	public const float BalconyAt = 4.2f, DeepRoof = 8.5f, ShallowRoof = 5.8f;

	/// <summary> A district plot (row radius, middle angle in radians, width) that a hall stands on instead. </summary>
	static bool UnderHall( float row, float mid, float w )
	{
		foreach ( var h in Halls )
		{
			if ( MathF.Abs( h.Row - row ) > 0.1f ) continue;
			var diff = MathF.Abs( Mathf.AngleDifference( mid, MathX.Rad( h.Degrees ) ) ) * row;
			if ( diff < w * 0.5f + h.Width * 0.5f + 1.5f ) return true;
		}
		return false;
	}

	static void BuildHalls( MeshKit kit, Random random, Func<float, float, float> R )
	{
		HallPlaces.Clear();
		hallLights.Clear();
		HallViews.Clear();
		foreach ( var h in Halls ) BuildHall( kit, random, R, h );
		GD.Print( $"[atlantis] {Halls.Length} walk-in halls" );
	}

	static void BuildHall( MeshKit kit, Random random, Func<float, float, float> R, Hall h )
	{
		var (inner, outer, facing) = RowGround( h.Row );
		var a = MathX.Rad( h.Degrees );
		var radial = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
		var tangent = new Vector3( -MathF.Sin( a ), 0f, MathF.Cos( a ) );
		var b = new Basis( tangent * -facing, Vector3.Up, radial * facing );   // X across, Z out of the front
		var at = radial * ((inner + outer) * 0.5f) + Vector3.Up * Land;
		Vector3 L( float x, float y, float z ) => at + b * new Vector3( x, y, z );
		var q = Quarters[QuarterOf( h.Degrees )];
		var w = h.Width;
		var d = outer - inner;
		var hw = w * 0.5f;
		var hd = d * 0.5f;
		var deep = d >= 9f;
		var top = deep ? DeepRoof : ShallowRoof;
		const float T = WallThick;

		// The floor, the walls and the door.
		kit.Box( "marble_dark", L( 0f, 0.04f, 0f ), new Vector3( w - 0.1f, 0.08f, d - 0.1f ), b, solid: false );
		kit.Box( "marble", L( 0f, top * 0.5f, -hd + T * 0.5f ), new Vector3( w, top, T ), b );
		foreach ( var s in new[] { -1f, 1f } )
			kit.Box( "marble", L( s * (hw - T * 0.5f), top * 0.5f, 0f ), new Vector3( T, top, d ), b );
		var half = DoorWide * 0.5f;
		foreach ( var s in new[] { -1f, 1f } )
			kit.Box( "marble", L( s * (hw + half) * 0.5f, top * 0.5f, hd - T * 0.5f ), new Vector3( hw - half, top, T ), b );
		kit.Box( "marble", L( 0f, (DoorTall + top) * 0.5f, hd - T * 0.5f ), new Vector3( DoorWide, top - DoorTall, T ), b );
		// A gold frame round the door, a gold band under the roof, steps of light either side.
		kit.Box( "gold", L( 0f, DoorTall + 0.15f, hd + 0.02f ), new Vector3( DoorWide + 0.5f, 0.3f, 0.12f ), b, solid: false );
		foreach ( var s in new[] { -1f, 1f } )
			kit.Box( "gold", L( s * (half + 0.12f), DoorTall * 0.5f, hd + 0.02f ), new Vector3( 0.2f, DoorTall, 0.12f ), b, solid: false );
		kit.Box( "gold", L( 0f, top - 0.6f, 0f ), new Vector3( w + 0.1f, 0.25f, d + 0.1f ), b, solid: false );
		// Windows in the quarter's light: tall strips on the front and sides, a row on the balcony floor.
		foreach ( var s in new[] { -1f, 1f } )
		{
			kit.Box( q.Glow, L( s * hw * 0.62f, 2.2f, hd + 0.03f ), new Vector3( 0.7f, 2.2f, 0.06f ), b, solid: false );
			if ( deep ) kit.Box( q.Glow, L( s * hw * 0.62f, BalconyAt + 2f, hd + 0.03f ), new Vector3( 0.7f, 1.8f, 0.06f ), b, solid: false );
			for ( var z = -hd + 1.5f; z < hd - 1f; z += 2.6f )
				kit.Box( q.Glow, L( s * (hw + 0.03f), top * 0.5f, z ), new Vector3( 0.06f, top * 0.35f, 0.6f ), b, solid: false );
		}
		// Banners over the door's sides, ending above the name sign (a one-floor hall has no room for them).
		var bannerLength = top - 0.9f - (DoorTall + 1.6f);
		if ( bannerLength > 1f )
			foreach ( var s in new[] { -1f, 1f } )
				Banner( kit, L( s * hw * 0.3f, top - 0.9f, hd + 0.06f ), b, bannerLength, q.Banner );

		// Inside: up to the roof by ramps, a hatch over the last one.
		float holeX0 = -hw + T, holeX1;
		var holeZ0 = -hd + T;
		var holeZ1 = holeZ0 + RampWide;
		var backLane = holeZ0 + RampWide * 0.5f;
		if ( deep )
		{
			// The balcony floor over the back half; a ramp up to it in front of its edge, rising toward the right wall
			// (its foot out on the open floor), to a landing by the wall that steps onto the balcony.
			kit.Box( "marble_dark", L( 0f, BalconyAt - 0.15f, (-hd + T) * 0.5f ), new Vector3( w - 2f * T, 0.3f, hd - T ), b );
			var lane = 0.25f + RampWide * 0.5f;
			var up1 = BalconyAt / MathF.Tan( MathX.Rad( 28f ) );
			var landing = hw - T - 2.4f;
			Ramp( kit, L( landing - up1, 0f, lane ), L( landing, BalconyAt, lane ), RampWide, "marble" );
			kit.Box( "marble_dark", L( landing + 1.2f, BalconyAt - 0.15f, (lane + RampWide * 0.5f - 0.2f) * 0.5f ), new Vector3( 2.4f, 0.3f, lane + RampWide * 0.5f + 0.2f ), b );
			// A rail along the balcony's edge, open at the landing.
			var railL = landing - (-hw + T);
			kit.Box( "gold", L( (-hw + T + landing) * 0.5f, BalconyAt + 0.5f, 0.08f ), new Vector3( railL, 1f, 0.16f ), b );
			// On up from the balcony along the back wall. No rails: it is stepped onto and off from its side too (with
			// rails the way round its foot by the wall was too tight to walk).
			var up2 = (top - BalconyAt) / MathF.Tan( MathX.Rad( 28f ) );
			var u0 = -hw + T + 0.8f;
			Ramp( kit, L( u0, BalconyAt, backLane ), L( u0 + up2, top, backLane ), RampWide, "marble", walls: false );
			holeX1 = u0 + up2 + 0.15f;
			HallPlaces.Add( ($"{h.Name} balcony", L( hw - T - 2f, BalconyAt, -1.1f )) );
		}
		else
		{
			var up = top / MathF.Tan( MathX.Rad( 32f ) );
			var u0 = -hw + T + 0.8f;
			Ramp( kit, L( u0, 0f, backLane ), L( u0 + up, top, backLane ), RampWide, "marble", walls: false );
			holeX1 = u0 + up + 0.15f;
		}

		// The roof round the hatch, walled with a parapet to fight behind.
		void RoofPiece( float xa, float xb, float za, float zb )
		{
			if ( xb - xa < 0.05f || zb - za < 0.05f ) return;
			kit.Box( "marble_dark", L( (xa + xb) * 0.5f, top - 0.175f, (za + zb) * 0.5f ), new Vector3( xb - xa, 0.35f, zb - za ), b );
		}
		RoofPiece( -hw, hw, holeZ1, hd );
		RoofPiece( -hw, hw, -hd, holeZ0 );
		RoofPiece( -hw, holeX0, holeZ0, holeZ1 );
		RoofPiece( holeX1, hw, holeZ0, holeZ1 );
		kit.Box( "gold", L( 0f, top + 0.5f, hd - 0.15f ), new Vector3( w, 1f, 0.3f ), b );
		kit.Box( "gold", L( 0f, top + 0.5f, -hd + 0.15f ), new Vector3( w, 1f, 0.3f ), b );
		foreach ( var s in new[] { -1f, 1f } )
			kit.Box( "gold", L( s * (hw - 0.15f), top + 0.5f, 0f ), new Vector3( 0.3f, 1f, d ), b );
		kit.Sphere( q.Glow, L( -hw + 0.3f, top + 1.2f, hd - 0.3f ), 0.3f, 10 );
		kit.Sphere( q.Glow, L( hw - 0.3f, top + 1.2f, hd - 0.3f ), 0.3f, 10 );

		Furnish( kit, random, R, h.Kind, L, b, w, d, deep, q );

		// Its name over the door, in the quarter's colour.
		var sign = new Label3D
		{
			Text = h.Name, FontSize = 96, PixelSize = 0.008f, Modulate = q.Light, OutlineSize = 16, OutlineModulate = new Color( 0f, 0f, 0f, 0.85f ),
			Shaded = false,
		};
		Root.AddChild( sign );
		sign.Transform = new Transform3D( b, L( 0f, DoorTall + 0.85f, hd + 0.1f ) );

		// Lit inside in the quarter's colour, with a warm light over the main piece so its things read.
		hallLights.Add( (L( -hw * 0.3f, (deep ? BalconyAt : top) * 0.75f, deep ? hd * 0.45f : 0.6f ), q.Light, MathF.Max( w, d ) * 1.1f) );
		hallLights.Add( (L( hw * 0.25f, (deep ? BalconyAt : top) - 0.8f, deep ? -hd * 0.5f : -0.6f ), new Color( 1f, 0.82f, 0.6f ), MathF.Max( w, d ) * 0.9f) );
		if ( deep ) hallLights.Add( (L( 0f, BalconyAt + 2.6f, -hd * 0.5f ), q.Light, w * 0.8f) );
		HallPlaces.Add( ($"{h.Name} floor", L( 0f, 0f, hd - T - 1f )) );
		if ( h.Kind is "throne" or "library" or "bath" or "armoury" )
		{
			var n = $"atlantis_hall_{h.Kind}";
			HallViews.Add( (n + "_outside", L( 0f, 2.2f, hd + 5.5f ), L( 0f, 3.8f, hd )) );
			HallViews.Add( (n + "_inside", L( -hw + T + 0.6f, 1.8f, hd - T - 0.5f ), L( hw * 0.3f, 1.8f, -hd )) );
			if ( h.Kind == "throne" ) HallViews.Add( (n + "_roof", L( hw - 1.5f, top + 1.7f, hd - 1.5f ), L( -hw, top + 0.5f, -hd - 6f )) );
		}
		HallPlaces.Add( ($"{h.Name} roof", L( hw - 2f, top, hd - 2f )) );
	}

	/// <summary>
	/// What is in each hall, kept to the walls and the back so the way from the door to the ramps stays open. Deep halls
	/// put their main piece under the balcony at the back; the rest by the side walls and the middle of the floor.
	/// </summary>
	static void Furnish( MeshKit kit, Random random, Func<float, float, float> R, string kind, Func<float, float, float, Vector3> L, Basis b, float w, float d,
		bool deep, (string Name, Color Light, string Glow, string Roof, string Banner) q )
	{
		var hw = w * 0.5f;
		var hd = d * 0.5f;
		const float T = WallThick;
		// The main spot (the middle of the free floor) and the run along the side walls that is free.
		var mainZ = deep ? -hd * 0.45f : 0.9f;
		var sideZ0 = deep ? -hd + T + 0.6f : -hd + T + RampWide + 1.3f;   // shallow halls: clear of the roof ramp's side
		var sideZ1 = deep ? -0.6f : hd - T - 1.6f;
		var sideX = hw - T - 0.45f;
		// Deep halls have the ramp up on the right at the front: keep the right side's run under the balcony only.
		IEnumerable<float> Along( float step ) { for ( var z = sideZ0; z <= sideZ1 + 0.01f; z += step ) yield return z; }
		Basis Facing( float s ) => b * new Basis( Vector3.Up, -s * MathF.PI * 0.5f );   // turned to face the middle from side s

		switch ( kind )
		{
			case "bath":
				// A glowing pool with a marble kerb, a fountain at its head, towels of amphorae along the walls.
				kit.Box( "water", L( 0f, 0.07f, mainZ ), new Vector3( w * 0.5f, 0.06f, hd * 0.75f ), b, solid: false );
				kit.Box( "marble", L( 0f, 0.15f, mainZ - hd * 0.375f - 0.15f ), new Vector3( w * 0.5f + 0.6f, 0.3f, 0.3f ), b, solid: false );
				kit.Box( "marble", L( 0f, 0.15f, mainZ + hd * 0.375f + 0.15f ), new Vector3( w * 0.5f + 0.6f, 0.3f, 0.3f ), b, solid: false );
				foreach ( var s in new[] { -1f, 1f } )
					kit.Box( "marble", L( s * (w * 0.25f + 0.15f), 0.15f, mainZ ), new Vector3( 0.3f, 0.3f, hd * 0.75f ), b, solid: false );
				kit.Cylinder( "marble", L( 0f, 0.6f, -hd + T + 0.6f ), 0.5f, 1.2f, b, 12 );
				kit.Sphere( "water", L( 0f, 1.35f, -hd + T + 0.6f ), 0.35f, 10 );
				kit.Solid( new CylinderShape3D { Radius = 0.5f, Height = 1.2f }, new Transform3D( b, L( 0f, 0.6f, -hd + T + 0.6f ) ) );
				foreach ( var s in new[] { -1f, 1f } )
					Amphorae( kit, random, R, L( s * sideX, 0f, sideZ0 + 0.3f ) );
				break;
			case "library":
				// Shelves of scrolls along both side walls, a reading table in the middle.
				foreach ( var s in new[] { -1f, 1f } )
				{
					var len = sideZ1 - sideZ0 + 0.8f;
					var mid = (sideZ0 + sideZ1) * 0.5f;
					kit.Box( "wood_dark", L( s * sideX, 1.5f, mid ), new Vector3( 0.6f, 3f, len ), b );
					for ( var y = 0.6f; y < 3f; y += 0.8f )
						for ( var z = sideZ0; z < sideZ1 + 0.3f; z += 0.32f )
							kit.Cylinder( random.NextDouble() < 0.8 ? "sack" : "cheese", L( s * (sideX - 0.32f), y, z ), 0.11f, 0.55f, b * new Basis( Vector3.Back, MathF.PI * 0.5f ), 6 );
				}
				kit.Box( "wood", L( 0f, 0.85f, mainZ ), new Vector3( 2.6f, 0.12f, 1.2f ), b );
				kit.Box( "wood_dark", L( 0f, 0.4f, mainZ ), new Vector3( 2.2f, 0.8f, 0.8f ), b );
				kit.Cylinder( "sack", L( -0.5f, 0.95f, mainZ ), 0.09f, 0.7f, b * new Basis( Vector3.Back, MathF.PI * 0.5f ), 6 );
				kit.Box( "sack", L( 0.4f, 0.93f, mainZ ), new Vector3( 0.7f, 0.02f, 0.5f ), b, solid: false );
				kit.Sphere( q.Glow, L( 0.9f, 1.05f, mainZ ), 0.12f, 8 );
				break;
			case "observatory":
				// A great crystal orb on a pedestal, a brass telescope at the sky, stars on the ceiling.
				kit.Cylinder( "obsidian", L( 0f, 0.6f, mainZ ), 0.7f, 1.2f, b, 12, 0.5f );
				kit.Solid( new CylinderShape3D { Radius = 0.7f, Height = 1.2f }, new Transform3D( b, L( 0f, 0.6f, mainZ ) ) );
				kit.Solid( new SphereShape3D { Radius = 0.85f }, new Transform3D( b, L( 0f, 1.95f, mainZ ) ) );
				kit.Sphere( "crystal", L( 0f, 1.95f, mainZ ), 0.85f, 16 );
				kit.Cylinder( "gold", L( sideX - 1f, 1.6f, sideZ1 - 0.5f ), 0.18f, 2.6f, b * new Basis( Vector3.Right, -0.7f ), 10, 0.25f );
				kit.Cylinder( "wood_dark", L( sideX - 1f, 0.5f, sideZ1 - 0.5f ), 0.08f, 1f, b, 6 );
				for ( var i = 0; i < 18; i++ )
					kit.Sphere( i % 3 == 0 ? "glow_gold" : q.Glow, L( R( -hw + 1f, hw - 1f ), ShallowRoof - 0.5f, R( -hd + 1f, hd - 1f ) ), R( 0.05f, 0.12f ), 6 );
				break;
			case "market":
				// Stalls along both walls under the balcony: counters with cheese, sacks and jars; barrels between.
				foreach ( var s in new[] { -1f, 1f } )
					foreach ( var z in Along( 3.2f ) )
					{
						kit.Box( "wood", L( s * (sideX - 0.2f), 0.5f, z ), new Vector3( 1.1f, 1f, 2.2f ), b );
						kit.Box( q.Roof, L( s * (sideX - 0.4f), 2.6f, z ), new Vector3( 1.6f, 0.1f, 2.6f ), b * new Basis( Vector3.Back, s * 0.25f ), solid: false );
						kit.Cylinder( "cheese", L( s * (sideX - 0.2f), 1.12f, z - 0.5f ), 0.32f, 0.24f, b, 12 );
						kit.Add( "sack", new SphereMesh { Radius = 0.28f, Height = 0.5f, RadialSegments = 8, Rings = 4 }, new Transform3D( b, L( s * (sideX - 0.2f), 1.2f, z + 0.5f ) ) );
					}
				Barrel( kit, random, R, L( -1.4f, 0f, mainZ ) );
				Barrel( kit, random, R, L( 1.4f, 0f, mainZ - 0.6f ) );
				Amphorae( kit, random, R, L( 0f, 0f, mainZ + 0.8f ) );
				break;
			case "treasury":
				// Heaps of gold along the walls, stacks of bars, a chest in the middle.
				foreach ( var s in new[] { -1f, 1f } )
					foreach ( var z in Along( 1.6f ) )
						GoldBag( kit, random, R, L( s * sideX, 0f, z ) );
				for ( var i = 0; i < 3; i++ )
					for ( var j = 0; j < 3 - i; j++ )
						kit.Box( "gold_bright", L( -0.45f + j * 0.45f + i * 0.22f, 0.12f + i * 0.2f, mainZ + 1.1f ), new Vector3( 0.4f, 0.18f, 0.22f ), b, solid: false );
				kit.Box( "wood", L( 0f, 0.4f, mainZ - 0.4f ), new Vector3( 1.4f, 0.8f, 0.9f ), b );
				kit.Box( "gold", L( 0f, 0.82f, mainZ - 0.4f ), new Vector3( 1.45f, 0.08f, 0.95f ), b, solid: false );
				kit.Sphere( "glow_gold", L( 0f, 0.95f, mainZ - 0.4f ), 0.25f, 10 );
				break;
			case "forge":
				// A furnace against one wall with a glowing mouth, an anvil, quenching barrels.
				// On the right wall: the roof ramp is stepped onto from the left one's side.
				kit.Box( "rock_dark", L( sideX - 0.6f, 1.3f, (sideZ0 + sideZ1) * 0.5f ), new Vector3( 1.6f, 2.6f, 2.2f ), b );
				kit.Box( "glow_coral", L( sideX - 1.42f, 0.9f, (sideZ0 + sideZ1) * 0.5f ), new Vector3( 0.05f, 0.9f, 1.2f ), b, solid: false );
				kit.Cylinder( "rock_dark", L( sideX - 0.6f, 3.3f, (sideZ0 + sideZ1) * 0.5f ), 0.35f, 1.6f, b, 8 );
				kit.Box( "obsidian", L( 0.5f, 0.4f, mainZ ), new Vector3( 0.5f, 0.8f, 0.4f ), b );
				kit.Box( "obsidian", L( 0.5f, 0.88f, mainZ ), new Vector3( 1.1f, 0.18f, 0.45f ), b, solid: false );
				kit.Box( "glow_gold", L( 0.4f, 1.01f, mainZ ), new Vector3( 0.5f, 0.06f, 0.08f ), b, solid: false );   // a blade, hot
				Barrel( kit, random, R, L( -sideX + 0.5f, 0f, sideZ1 ) );
				break;
			case "throne":
				// A dais at the back under the balcony, a gold throne, a carpet to it from the door, banners down the walls.
				var daisZ = -hd + T + 1.4f;
				kit.Box( "marble", L( 0f, 0.175f, daisZ ), new Vector3( 5f, 0.35f, 2.6f ), b );
				kit.Box( "gold", L( 0f, 0.36f, daisZ ), new Vector3( 5.1f, 0.04f, 2.7f ), b, solid: false );
				kit.Box( "gold_bright", L( 0f, 0.75f, daisZ - 0.3f ), new Vector3( 1.3f, 0.5f, 1f ), b );
				kit.Box( "gold_bright", L( 0f, 1.9f, daisZ - 0.75f ), new Vector3( 1.3f, 2.4f, 0.2f ), b );
				foreach ( var s in new[] { -1f, 1f } ) kit.Box( "gold_bright", L( s * 0.6f, 1.15f, daisZ - 0.3f ), new Vector3( 0.15f, 0.35f, 0.9f ), b, solid: false );
				kit.Sphere( "crystal_purple", L( 0f, 3.3f, daisZ - 0.75f ), 0.3f, 10 );
				kit.Box( "purple", L( 0f, 0.09f, (daisZ + hd) * 0.5f ), new Vector3( 1.6f, 0.02f, hd - daisZ - 1.2f ), b, solid: false );
				foreach ( var s in new[] { -1f, 1f } )
					foreach ( var z in Along( 2.4f ) )
						Banner( kit, L( s * (hw - T - 0.05f), 3.3f, z ), Facing( s ), 2.2f, "banner_purple" );
				break;
			case "armoury":
				// Racks of tridents along both walls, round shields hung above them, a table of spears in the middle.
				foreach ( var s in new[] { -1f, 1f } )
				{
					var mid = (sideZ0 + sideZ1) * 0.5f;
					kit.Box( "wood_dark", L( s * sideX, 0.9f, mid ), new Vector3( 0.3f, 0.12f, sideZ1 - sideZ0 + 0.6f ), b, solid: false );
					foreach ( var z in Along( 0.7f ) )
					{
						kit.Cylinder( "gold", L( s * (sideX - 0.05f), 1.2f, z ), 0.04f, 2.4f, b, 6 );
						foreach ( var o in new[] { -0.12f, 0f, 0.12f } )
							kit.Cylinder( "gold", L( s * (sideX - 0.05f), 2.55f, z + o ), 0.03f, 0.35f, b, 4, 0f );
					}
					// Solid only where seen: the rail and each shaft (no wall across the gaps between them).
					kit.Solid( new Transform3D( b, L( s * sideX, 0.9f, mid ) ), new Vector3( 0.3f, 0.12f, sideZ1 - sideZ0 + 0.6f ) );
					foreach ( var z in Along( 0.7f ) )
						kit.Solid( new CylinderShape3D { Radius = 0.05f, Height = 2.4f }, new Transform3D( b, L( s * (sideX - 0.05f), 1.2f, z ) ) );
					foreach ( var z in Along( 1.6f ) )
						kit.Cylinder( "gold", L( s * (hw - T - 0.04f), 3.4f, z ), 0.45f, 0.06f, Facing( s ) * new Basis( Vector3.Right, MathF.PI * 0.5f ), 14 );
				}
				kit.Box( "wood", L( 0f, 0.8f, mainZ ), new Vector3( 2.4f, 0.1f, 1f ), b );
				kit.Box( "wood_dark", L( 0f, 0.38f, mainZ ), new Vector3( 2f, 0.76f, 0.7f ), b );
				for ( var i = 0; i < 4; i++ )
					kit.Cylinder( "gold", L( -0.9f + i * 0.6f, 0.9f, mainZ ), 0.03f, 2f, b * new Basis( Vector3.Back, MathF.PI * 0.5f ), 4 );
				break;
			case "barracks":
				// Bunks along the walls (in a one-floor hall not by the left one, where the roof ramp is stepped onto).
				foreach ( var s in new[] { -1f, 1f } )
					foreach ( var z in Along( 1.5f ) )
					{
						if ( !deep && s < 0f ) continue;
						kit.Box( "wood_dark", L( s * (sideX - 0.4f), 0.35f, z ), new Vector3( 1.9f, 0.7f, 0.95f ), b );
						kit.Box( "sack", L( s * (sideX - 0.4f), 0.74f, z ), new Vector3( 1.8f, 0.08f, 0.85f ), b, solid: false );
						kit.Box( "wood_dark", L( s * (sideX - 0.4f), 1.75f, z ), new Vector3( 1.9f, 0.12f, 0.95f ), b, solid: false );
						kit.Box( "sack", L( s * (sideX - 0.4f), 1.85f, z ), new Vector3( 1.8f, 0.08f, 0.85f ), b, solid: false );
					}
				kit.Box( "wood", L( 0f, 0.4f, mainZ ), new Vector3( 1.2f, 0.8f, 0.7f ), b );
				break;
			case "statues":
				// Figures of old kings on plinths along the walls, each with a gold trident, a glow at its feet.
				foreach ( var s in new[] { -1f, 1f } )
					foreach ( var z in Along( 2.4f ) )
					{
						var foot = L( s * (sideX - 0.2f), 0f, z );
						kit.Box( "marble_dark", foot + Vector3.Up * 0.45f, new Vector3( 1f, 0.9f, 1f ), b );
						kit.Cylinder( "marble", foot + Vector3.Up * 1.75f, 0.32f, 1.7f, b, 10, 0.22f );
						kit.Sphere( "marble", foot + Vector3.Up * 2.85f, 0.24f, 10 );
						kit.Cylinder( "gold", foot + Vector3.Up * 3.1f, 0.2f, 0.18f, b, 8 );
						kit.Cylinder( "gold", foot + b * new Vector3( -s * 0.45f, 2.1f, 0f ), 0.035f, 2.2f, b, 6 );
						kit.Sphere( q.Glow, foot + b * new Vector3( -s * 0.55f, 0.95f, 0f ), 0.1f, 6 );
					}
				break;
			case "tides":
				// An altar with a purple crystal, a channel of glowing water from the door to it, shell bowls.
				kit.Box( "marble", L( 0f, 0.5f, mainZ - 0.6f ), new Vector3( 2f, 1f, 1f ), b );
				kit.Box( "gold", L( 0f, 1.02f, mainZ - 0.6f ), new Vector3( 2.1f, 0.06f, 1.1f ), b, solid: false );
				kit.Cylinder( "crystal_purple", L( 0f, 1.6f, mainZ - 0.6f ), 0.3f, 1.1f, b, 6, 0f );
				kit.Box( "water", L( 0f, 0.06f, (mainZ + hd) * 0.5f ), new Vector3( 0.7f, 0.04f, hd - mainZ - 0.6f ), b, solid: false );
				foreach ( var s in new[] { -1f, 1f } )
					foreach ( var z in Along( 2.2f ) )
					{
						kit.Cylinder( "marble", L( s * sideX, 0.45f, z ), 0.2f, 0.9f, b, 8 );
						Scallop( kit, L( s * sideX, 0.95f, z ), b, 0.45f );
					}
				break;
			case "maps":
				// A big table with the city's plan glowing on it, rolled charts along the walls.
				kit.Box( "wood_dark", L( 0f, 0.45f, mainZ ), new Vector3( 3.4f, 0.9f, 1.8f ), b );
				kit.Box( q.Glow, L( 0f, 0.92f, mainZ ), new Vector3( 3.2f, 0.03f, 1.6f ), b, solid: false );
				kit.Cylinder( "gold", L( 0f, 0.98f, mainZ ), 0.3f, 0.08f, b, 12 );
				kit.Cylinder( "obsidian", L( 0f, 0.98f, mainZ ), 0.75f, 0.05f, b, 16 );
				foreach ( var s in new[] { -1f, 1f } )
				{
					var mid = (sideZ0 + sideZ1) * 0.5f;
					kit.Box( "wood", L( s * sideX, 1f, mid ), new Vector3( 0.6f, 2f, sideZ1 - sideZ0 + 0.6f ), b );
					foreach ( var z in Along( 0.4f ) )
						kit.Cylinder( "sack", L( s * (sideX - 0.1f), 2.12f, z ), 0.08f, 0.6f, b * new Basis( Vector3.Back, MathF.PI * 0.5f ), 6 );
				}
				break;
		}
	}

	/// <summary>
	/// Signposts: one on each quarter's middle avenue, past the outer bridge and on the ring 1 street, naming the quarter
	/// and its halls; and at the arrival, which way each of the two quarters either side is. They turn to face you.
	/// </summary>
	static void QuarterSigns( MeshKit kit )
	{
		void Post( Vector3 foot, string text, Color colour, float height )
		{
			kit.Cylinder( "obsidian", foot + Vector3.Up * height * 0.5f, 0.12f, height, sides: 8 );
			kit.Solid( new CylinderShape3D { Radius = 0.12f, Height = height }, new Transform3D( Basis.Identity, foot + Vector3.Up * height * 0.5f ) );
			var label = new Label3D
			{
				Text = text, FontSize = 72, PixelSize = 0.007f, Modulate = colour, OutlineSize = 14, OutlineModulate = new Color( 0f, 0f, 0f, 0.85f ),
				Shaded = false, Billboard = BaseMaterial3D.BillboardModeEnum.FixedY,
			};
			Root.AddChild( label );
			label.Position = foot + Vector3.Up * (height + 0.6f);
		}
		for ( var k = 0; k < 4; k++ )
		{
			var (name, light, glow, _, _) = Quarters[k];
			var a = 45f + 90f * k;
			var halls = string.Join( "\n", Halls.Where( h => QuarterOf( h.Degrees ) == k ).Select( h => h.Name ) );
			var side = Vector3.Up.Cross( Polar( 1f, a, 0f ) );
			foreach ( var r in new[] { 56.5f, 34f } )
			{
				var foot = Polar( r, a, Land ) + side * 2.2f;
				Post( foot, $"{name}\n{halls}", light, 3.2f );
				kit.Sphere( glow, foot + Vector3.Up * 3.3f, 0.25f, 10 );
			}
		}
		// The arrival faces the island: the Sun Quarter is on its left, the Crown Quarter on its right.
		var ahead = Arrival + new Vector3( 0f, 0f, 4.5f );
		Post( ahead + new Vector3( 3f, 0f, 0f ), "< SUN QUARTER", Quarters[3].Light, 2.6f );
		Post( ahead + new Vector3( -3f, 0f, 0f ), "CROWN QUARTER >", Quarters[2].Light, 2.6f );
	}

	/// <summary> The halls' own lights (each in its quarter's colour). </summary>
	static void HallLights( Action<Vector3, Color, float, float> light )
	{
		foreach ( var (at, colour, range) in hallLights ) light( at, colour, 2.6f, range );
	}
}
