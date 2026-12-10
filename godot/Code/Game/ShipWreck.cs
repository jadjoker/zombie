using Godot;

/// <summary>
/// The sunken liner on the wreck site (area 2, from wave 11; issue #35), after the Titanic: a black hull with a red
/// bottom, a white band and a white deckhouse with four buff funnels, lying on the flat sand plain heeled over 23
/// degrees and buried along its low side. Every floor is still walkable at that tilt. Inside, three decks joined by
/// ramps (a grand staircase): a hallway of cabins, a dining saloon with chandeliers, tables, plates and silverware
/// (much of it slid down to the low side), and a kitchen. Broken windows along the low side sit at sand level and
/// there is a hull breach, so you can walk in from outside. Built from boxes, cylinders and spheres merged into a
/// few meshes, with box colliders, so the navmesh runs through it too. Ship space: X along the ship (bow +X), Y up,
/// Z across; metres.
/// </summary>
public static class ShipWreck
{
	public const float Roll = 23f;   // 12/8, user's ask: 4 degrees more upright (was 27)
	public const float Pitch = -2.5f;
	public const float HalfLength = 48f;
	/// <summary>
	/// How much bigger than its design the ship is built (playtest: 20%, so it is easier to move about in; then 1.8x that, user's ask: room for loot rooms; then 2.5). Ship space
	/// stays in design units: the scale is in <see cref="Frame"/>, so the hull, rooms, furniture, colliders and lights
	/// all grow together.
	/// </summary>
	public const float Scale = 2.5f;   // 1.2 x 1.8 = 2.16, then 2.5 (12/6, user's ask: even more massive)
	/// <summary> How much bigger than the first 1.2x build: the sand heaped against it grows the same. </summary>
	const float Grown = Scale / 1.2f;
	public const float FloorB = 4f, FloorA = 8.5f, DeckMain = 13f, Wall = 0.35f, Slab = 0.35f;
	/// <summary> The orlop under deck B (issue #72): the engine room and the cargo hold, from the stern to `HoldEnd`. </summary>
	public const float FloorHold = 0.75f, HoldEnd = -8f, EngineEnd = -27f;
	/// <summary>
	/// The deckhouse on the main deck: three storeys (12/6, user's ask: more floors, filled): the lounge, the gym and
	/// library, the officers' cabins and smoking room, lifeboats and funnels on its roof.
	/// </summary>
	public const float HouseX0 = -24f, HouseX1 = 22f, HouseZ = 5.5f, StoreyWall = 3.4f, Storey = 3.7f;
	public const int Storeys = 3;
	/// <summary> The top of storey `k`'s floor (0: the main deck). </summary>
	public static float StoreyFloor( int k ) => DeckMain + Slab * 0.5f + k * Storey;
	/// <summary> The deckhouse's walls, from the main deck to its roof. </summary>
	public const float HouseWalls = (Storeys - 1) * Storey + StoreyWall;
	/// <summary> The forward orlop (12/6): a drained swimming pool and the baggage room, from `ForeHoldStart` to `ForeHoldEnd`, down a stair at the bow. </summary>
	public const float ForeHoldStart = 7f, ForeHoldEnd = 37f;
	public const float BowStairTop = 37f, BowStairBottom = 24.5f, BowStairZ = 4.45f, BowStairWidth = 3.2f;
	/// <summary> The stair down from deck B's stern room to the engine room: its top edge, bottom end and line across. </summary>
	public const float SternStairTop = -45.5f, SternStairBottom = -33f, SternStairZ = -3.4f, SternStairWidth = 3.6f;

	/// <summary> True on the wreck site once the ship has been placed (the ground then shapes itself round it). </summary>
	public static bool Placed { get; private set; }
	/// <summary> Ship space to world (turned, scaled by <see cref="Scale"/>, placed). </summary>
	public static Transform3D Frame { get; private set; }
	/// <summary> The ship's turn alone (Frame without the scale). </summary>
	static Basis turn = Basis.Identity;
	/// <summary> The ship's heel and trim (no scale): things standing on its floors lean with it. </summary>
	public static Basis Turn => turn;
	public static Node3D Root { get; private set; }

	/// <summary> Half the beam at a point along the ship: a long straight middle, a fine bow, a rounded stern. </summary>
	public static float HalfBeam( float x )
	{
		if ( x > 30f ) return MathF.Max( 0.5f, 8f * (1f - MathF.Pow( MathF.Min( 1f, (x - 30f) / 18.5f ), 1.6f )) );
		if ( x < -40f ) return MathF.Max( 0.5f, 8f * MathF.Sqrt( MathF.Max( 0f, 1f - MathF.Pow( (x + 40f) / 8.6f, 2f ) ) ) );
		return 8f;
	}

	/// <summary> Places the ship's frame on the plain (before the ground is built, which shapes itself to the hull). </summary>
	public static void Place()
	{
		var basis = new Basis( Vector3.Right, MathX.Rad( Roll ) ) * new Basis( Vector3.Back, MathX.Rad( Pitch ) );
		// The low side's lower window row sits just at the sand, so its broken windows are doorways in.
		var low = basis * new Vector3( 0f, 5.2f, 8f ) * Scale;
		var origin = new Vector3( SeaTerrain.PlainCentre.X, 0.3f - low.Y, SeaTerrain.PlainCentre.Y );
		turn = basis;
		Frame = new Transform3D( basis * Basis.FromScale( Vector3.One * Scale ), origin );
		Placed = true;
	}

	public static void Clear()
	{
		Placed = false;
		BreachPlug = null;
		BreachOpen = false;
		if ( Root is not null && GodotObject.IsInstanceValid( Root ) ) { Root.GetParent()?.RemoveChild( Root ); Root.Free(); }
		Root = null;
	}

	/// <summary>
	/// The ground round the ship (area 2): scooped out under the hull so nothing pokes into it, and heaped up against
	/// the high side and the raised stern so it reads as buried.
	/// </summary>
	public static float ShapeGround( float x, float z, float h )
	{
		// Worked in metres along the ship's own (unscaled) axes; ship-space sizes are multiplied by Scale.
		var b = turn;
		var o = Frame.Origin;
		var up = b * Vector3.Up;
		var dx0 = x - o.X; var dz0 = z - o.Z;
		// Where a vertical line here meets the plane of the hull's bottom.
		var t = o.Y - (up.X * dx0 + up.Z * dz0) / up.Y;
		var p = new Vector3( x, t, z ) - o;
		var lx = p.Dot( b * Vector3.Right ) / Scale;   // ship space (design units)
		var lz = p.Dot( b * Vector3.Back ) / Scale;
		var ox = MathF.Max( 0f, MathF.Abs( lx ) - (HalfLength - 0.5f) );
		var oz = MathF.Max( 0f, MathF.Abs( lz ) - HalfBeam( MathX.Clamp( lx, -HalfLength, HalfLength ) ) );
		var outside = MathF.Sqrt( ox * ox + oz * oz ) * Scale;   // metres
		if ( outside < 0.6f )
		{
			// In the breach the sand runs in to the deck B floor, so you can walk in off the sea bed.
			if ( MathF.Abs( lx ) < 5.5f && lz > 2f )
			{
				var floorB = o.Y - (up.X * dx0 + up.Z * dz0 - (FloorB + Slab * 0.5f) * Scale) / up.Y;
				return MathF.Min( h, floorB - 0.05f );
			}
			return MathF.Min( h, t - 0.8f );
		}
		if ( outside < 9f * Grown && t > h ) h = MathF.Max( h, MathF.Min( t, 5f * Grown ) * (1f - outside / (9f * Grown)) - 0.3f );
		// Off the breach the sand slopes down to the deck's low edge over `BreachRamp` metres: the heeled deck ends about
		// a metre under the sand, a step nobody could walk (or path) up (12/9, the Deep Diver is fought out here).
		// Off the breach the sand slopes down to deck B's low edge over `BreachRamp` metres: the heeled deck ends about a
		// metre under the sand, a step nobody could walk (or path) up (12/9, the Deep Diver is fought out here).
		if ( MathF.Abs( lx ) < 5.5f && lz > 0f )
		{
			var edge = Frame * new Vector3( lx, FloorB + Slab * 0.5f, HalfBeam( lx ) );
			var outward = (b * Vector3.Back).Flat().Normalized();
			var past = (new Vector3( x, 0f, z ) - edge).Flat().Dot( outward );
			if ( past > 0f && past < BreachRamp ) h = MathF.Min( h, MathX.Lerp( edge.Y - 0.05f, h, past / BreachRamp ) );
		}
		return MathF.Min( h, SandCap( x, z ) );
	}

	/// <summary>
	/// The highest the sand may come at (x, z) without showing inside the ship (12/8, user's ask: sand in stage 2 came up
	/// into the hold): the height where a vertical line here first meets the hull, less a little. The low side leans out over the sand, so this reaches past the hull's bottom. In the breach the sand
	/// may come up to deck B's floor, so you can walk in. The dive craters keep under it too.
	/// </summary>
	public static float SandCap( float x, float z ) => Placed ? BelowInside( x, z ) : float.MaxValue;

	static float BelowInside( float x, float z )
	{
		var inv = turn.Inverse();
		var o = Frame.Origin;
		var a = inv * new Vector3( x - o.X, -o.Y, z - o.Z ) / Scale;   // ship space at world height 0
		var d = inv * Vector3.Up / Scale;                                  // per metre up
		// Where the line crosses the ship's length and beam (inside the hull walls).
		float lo = float.MinValue, hi = float.MaxValue;
		void Within( float at, float per, float min, float max )
		{
			if ( MathF.Abs( per ) < 1e-6f ) { if ( at < min || at > max ) { lo = 1f; hi = 0f; } return; }
			var s0 = (min - at) / per; var s1 = (max - at) / per;
			lo = MathF.Max( lo, MathF.Min( s0, s1 ) ); hi = MathF.Min( hi, MathF.Max( s0, s1 ) );
		}
		Within( a.X, d.X, -HalfLength, HalfLength );
		if ( lo > hi ) return float.MaxValue;
		var lx = MathX.Clamp( a.X + d.X * MathF.Max( lo, (FloorB - a.Y) / d.Y ), -HalfLength, HalfLength );
		// Under the hull's outside, not just its floors: the hold's low wall has openings the sand showed through.
		var breach = MathF.Abs( lx ) < 5.5f;
		var beam = HalfBeam( lx ) - (breach ? Wall : 0f);
		if ( beam <= 0f ) return float.MaxValue;
		Within( a.Z, d.Z, -beam, beam );
		var floor = breach ? FloorB + Slab * 0.5f : 0f;
		Within( a.Y, d.Y, floor, float.MaxValue / 4f );
		if ( lo > hi ) return float.MaxValue;
		return lo - (breach ? 0.05f : 0.3f);
	}

	// ---- Building ----

	/// <summary> The ship's builder: the shared MeshKit with the ship's materials. </summary>
	sealed class Kit : MeshKit
	{
		public Kit( Node3D node ) : base( node, Materials, "Ship Body",
			new[] { "glass", "glow_warm", "glow_green", "glow_purple", "glow_orange", "glow_blue", "glow_teal", "vine", "kudzu_green", "kudzu_dark", "kudzu_purple" } ) { }
	}

	static StandardMaterial3D Mat( Color c, float rough = 0.75f, float metal = 0f ) => new() { AlbedoColor = c, Roughness = rough, Metallic = metal };
	static StandardMaterial3D Glow( Color c, float energy ) => new() { AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = energy, Roughness = 0.3f };

	static readonly Dictionary<string, Material> Materials = new()
	{
		["hull_black"] = ShipTextures.Scanned( ShipTextures.Plates, new Color( 0.62f, 0.62f, 0.66f ), 1.6f ),   // scanned riveted plates (12/6)
		["hull_red"] = ShipTextures.Scanned( ShipTextures.Plates, new Color( 1f, 0.38f, 0.3f ), 1.6f ),
		["rust"] = ShipTextures.Scanned( ShipTextures.Rust, Colors.White, 1.2f ),
		["white"] = ShipTextures.Scanned( ShipTextures.Paint, Colors.White, 1.2f ),   // white paint flaking to rust
		["deck_wood"] = ShipTextures.Scanned( ShipTextures.Planks, Colors.White, 0.8f ),
		["panel"] = ShipTextures.Scanned( ShipTextures.Wallpaper, new Color( 0.88f, 0.8f, 0.64f ), 1f ),   // cream wallpaper, damaged
		["dark_wood"] = ShipTextures.Scanned( ShipTextures.DarkWood, new Color( 0.72f, 0.56f, 0.46f ), 0.6f ),
		["helm_wood"] = ShipTextures.Scanned( ShipTextures.DarkWood, new Color( 1f, 0.82f, 0.66f ), 0.35f ),   // the wheel: fine grain, varnished (the plain dark wood repeat is wider than a spoke)
		["carpet"] = ShipTextures.Scanned( ShipTextures.Carpet, Colors.White, 0.6f ),
		["cloth"] = ShipTextures.Scanned( ShipTextures.Linen, new Color( 0.95f, 0.93f, 0.87f ), 0.3f ),   // woven tablecloths
		["china"] = Mat( new Color( 0.96f, 0.95f, 0.92f ), 0.25f ),
		["silver"] = ShipTextures.Scanned( ShipTextures.Scratched, new Color( 0.95f, 0.96f, 1f ), 0.15f, metal: 0.9f ),
		["brass"] = ShipTextures.Scanned( ShipTextures.Scratched, new Color( 1f, 0.74f, 0.36f ), 0.15f, metal: 0.85f ),   // scratched, tarnished
		["steel"] = ShipTextures.Scanned( ShipTextures.Plates, new Color( 1f, 1f, 1f ), 0.6f, metal: 0.3f ),
		["iron"] = ShipTextures.Scanned( ShipTextures.Plates, new Color( 0.6f, 0.58f, 0.56f ), 0.6f, metal: 0.2f ),
		["buff"] = ShipTextures.Scanned( ShipTextures.Paint, new Color( 0.92f, 0.66f, 0.34f ), 1.2f ),   // buff paint (funnels), flaking
		["bedding"] = ShipTextures.Scanned( ShipTextures.Linen, new Color( 0.78f, 0.75f, 0.68f ), 0.3f ),
		["glass"] = new StandardMaterial3D { AlbedoColor = new Color( 0.2f, 0.45f, 0.55f, 0.35f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f, Metallic = 0.3f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
		["glow_warm"] = Glow( new Color( 1f, 0.82f, 0.5f ), 2.4f ),
		["glow_green"] = Glow( new Color( 0.3f, 1f, 0.28f ), 2.6f ),
		["glow_purple"] = Glow( new Color( 0.66f, 0.22f, 1f ), 2.2f ),
		// Each section its own colour (issue #72, finding your way): the crew's blue, the engines' orange, the hold's teal.
		["glow_orange"] = Glow( new Color( 1f, 0.45f, 0.12f ), 3f ),
		["glow_blue"] = Glow( new Color( 0.35f, 0.6f, 1f ), 2.4f ),
		["glow_teal"] = Glow( new Color( 0.2f, 1f, 0.85f ), 2.4f ),
		["crate"] = ShipTextures.Scanned( ShipTextures.Planks, new Color( 1f, 0.92f, 0.78f ), 0.5f ),
		["tile"] = ShipTextures.Scanned( ShipTextures.Tiles, new Color( 0.86f, 0.93f, 0.92f ), 0.6f ),
		["tile_dark"] = ShipTextures.Scanned( ShipTextures.Tiles, new Color( 0.36f, 0.56f, 0.6f ), 0.6f ),
		// The drained pool's floor (12/6: the dark teal read as water): pale tiles gone grey-green with silt.
		["tile_silt"] = ShipTextures.Scanned( ShipTextures.Tiles, new Color( 0.62f, 0.62f, 0.52f ), 0.6f ),
		["silt"] = ShipTextures.Scanned( ShipTextures.Mud, new Color( 0.85f, 0.8f, 0.66f ), 1.2f ),
		["leather"] = ShipTextures.Scanned( ShipTextures.Leather, Colors.White, 0.4f ),
		["book_green"] = ShipTextures.Scanned( ShipTextures.Leather, new Color( 0.4f, 0.85f, 0.5f ), 0.25f ),   // leather bindings, dyed
		["book_blue"] = ShipTextures.Scanned( ShipTextures.Leather, new Color( 0.4f, 0.55f, 1f ), 0.25f ),
		// Alien kudzu: near-black vines, leaves in neon green, deep green and purple (the reef's alien colours).
		["vine"] = Mat( new Color( 0.05f, 0.09f, 0.04f ), 0.7f ),
		["kudzu_green"] = new StandardMaterial3D { AlbedoColor = new Color( 0.3f, 0.85f, 0.22f ), Roughness = 0.55f, EmissionEnabled = true, Emission = new Color( 0.3f, 0.9f, 0.2f ), EmissionEnergyMultiplier = 0.25f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
		["kudzu_dark"] = new StandardMaterial3D { AlbedoColor = new Color( 0.07f, 0.2f, 0.06f ), Roughness = 0.6f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
		["kudzu_purple"] = new StandardMaterial3D { AlbedoColor = new Color( 0.36f, 0.09f, 0.52f ), Roughness = 0.5f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
	};

	public static Node3D Build( Node3D level )
	{
		Clear();
		Place();
		foreach ( var m in Materials.Values ) m.SetMeta( "no_caustics", true );
		var random = new Random( 1912 );
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		Root = new Node3D { Name = "Sunken Liner", Transform = Frame };
		level.AddChild( Root );
		// In cells about 30 m long, a storey or two high, each side apart: only what can be seen is drawn (12/9).
		var kit = new Kit( Root ) { Cell = new Vector3( 12f, 7f, 9f ) };
		// "Down" in ship space: the way a hanging thing or a sliding plate goes (the ship is heeled, gravity is not).
		var down = (Frame.Basis.Inverse() * Vector3.Down).Normalized();   // the frame is scaled: a unit direction
		var hang = new Basis( new Quaternion( Vector3.Down, down ) );

		Hull( kit, random, R );
		Decks( kit );
		Cabins( kit, random, R, down );
		Dining( kit, random, R, down, hang );
		Kitchen( kit, random, R, down, hang );
		Stern( kit, new Random( 1915 ) );
		Bow( kit, new Random( 1916 ) );
		ForeHold( kit, new Random( 1917 ) );
		Topside( kit, random, R );
		House( kit, new Random( 1918 ) );
		Bridge( kit );
		// Alien growth: glowing pores on the hull outside.
		for ( var i = 0; i < 90; i++ )
		{
			var x = R( -44f, 44f );
			var s = random.NextDouble() < 0.5 ? -1f : 1f;
			var y = R( 0.5f, 12.5f );
			kit.Sphere( random.NextDouble() < 0.7 ? "glow_green" : "glow_purple", new Vector3( x, y, s * (HalfBeam( x ) + 0.12f) ), R( 0.06f, 0.18f ), 8 );
		}
		Kudzu( kit, down );
		Kit plug = null;
		if ( AreaTwo.ShipLevel )
		{
			BreachPlug = new Node3D { Name = "Breach Plug" };
			Root.AddChild( BreachPlug );
			plug = new Kit( BreachPlug );
			Seal( kit, plug, random, R );
		}
		kit.Commit();
		plug?.Commit();
		Lights();
		ShipMood.Build( Root );   // each room its own ambient colour and haze, the sea's murk thinned inside (12/6)
		Signs();
		BuyStation.CreateShipAmmoStation( Root, World( AmmoLocal ), turn * Shapes.LookAt( new Vector3( 0f, 0f, 1f ) ) );   // issue #74
		if ( AreaTwo.ShipLevel ) PlaceStations( level );
		GD.Print( $"[ship] {kit.Pieces} pieces in {Root.GetChildCount() - 1} meshes, {kit.Solids} colliders" );
		return Root;
	}

	// ---- The ship as the whole stage (issue #77) ----

	/// <summary>
	/// The level's buy stations when the ship is the whole stage (issue #77): in the dining saloon along the high side's
	/// wall between the tables, like the ammo locker (ship space, on the floor).
	/// </summary>
	public static readonly (BuyStationKind Kind, Vector3 Local)[] StationLocals =
	{
		(BuyStationKind.Health, new Vector3( -5.25f, FloorA + Slab * 0.5f, -7.3f )),
		(BuyStationKind.Damage, new Vector3( 14f, FloorA + Slab * 0.5f, -7.3f )),
		(BuyStationKind.Ammo, new Vector3( 20.5f, FloorA + Slab * 0.5f, -7.3f )),
	};

	/// <summary> Where the players come in (ship space): on deck B just inside the breach, the sand fallen in behind them. </summary>
	public static Vector3 ArriveLocal => new( 0f, FloorB + 0.6f, 3.2f );

	/// <summary> Moves the level's three buy stations (and what was bought at them) onto their spots in the saloon, standing on the heeled floor. </summary>
	static void PlaceStations( Node3D level )
	{
		var placed = 0;
		foreach ( var body in level.GetTree().GetNodesInGroup( "buy_station" ).OfType<Node3D>().ToList() )
		{
			if ( body.GetNodeOrNull<BuyStation>( "BuyStation" ) is not { } station || body.GetParent() is not Node3D node ) continue;
			var spot = StationLocals.FirstOrDefault( s => s.Kind == station.Kind );
			if ( spot.Local == Vector3.Zero ) continue;
			node.GlobalTransform = new Transform3D( turn * Shapes.LookAt( new Vector3( 0f, 0f, 1f ) ), World( spot.Local ) );
			placed++;
		}
		GD.Print( $"[ship] {placed} buy stations in the dining saloon" );
	}

	/// <summary>
	/// Closes the ship in (issue #77: its insides are the whole stage): an unseen wall along the hull's line from deck
	/// B's floor to well over the deckhouse roof, round the bow and the stern, so nobody leaves by a broken window, the
	/// breach or over the rail. Sand slumped in through the breach from outside closes it to the eye.
	/// </summary>
	static void Seal( Kit kit, Kit plug, Random random, Func<float, float, float> R )
	{
		const float y0 = FloorB - 0.2f, y1 = DeckMain + 14f, seg = 1f;
		for ( var x = -48.6f; x < 48.6f; x += seg )
		{
			var (w0, w1) = (HalfBeam( x ), HalfBeam( x + seg ));
			foreach ( var s in new[] { -1f, 1f } )
			{
				var dw = (w1 - w0) * s;
				var len = MathF.Sqrt( seg * seg + dw * dw ) + 0.1f;
				var turn = new Basis( Vector3.Up, -MathF.Asin( dw / len ) );
				// The wall across the breach is the plug's: the Deep Diver's wave knocks it out (`OpenBreach`).
				var across = s > 0f && MathF.Abs( x + seg * 0.5f ) < BreachHalfWidth;
				(across ? plug : kit).Solid( new Transform3D( turn, new Vector3( x + seg * 0.5f, (y0 + y1) * 0.5f, s * ((w0 + w1) * 0.5f + 0.1f) ) ), new Vector3( len, y1 - y0, 0.3f ) );
			}
		}
		foreach ( var x in new[] { -49f, 48.9f } ) kit.Solid( new Transform3D( Basis.Identity, new Vector3( x, (y0 + y1) * 0.5f, 0f ) ), new Vector3( 0.4f, y1 - y0, 2f ) );
		// The sand fallen into the breach: heaped up against its opening and spilling a little way onto deck B.
		for ( var i = 0; i < 9; i++ )
		{
			var x = -5f + i * 1.25f + R( -0.4f, 0.4f );
			plug.Sphere( "silt", new Vector3( x, FloorB + R( 0.5f, 3.5f ), 8.6f + R( 0f, 1.2f ) ), R( 2.2f, 3.2f ), 12 );
		}
		for ( var i = 0; i < 6; i++ ) plug.Sphere( "silt", new Vector3( R( -5f, 5f ), FloorB - 0.6f, R( 6.4f, 7.4f ) ), R( 1f, 1.6f ), 10 );
	}

	// ---- The hull: sides in bands with rows of windows, a bottom, a breach on the low side ----

	static void Hull( Kit kit, Random random, Func<float, float, float> R )
	{
		const float seg = 2.5f;
		for ( var x = -HalfLength + seg * 0.5f; x < HalfLength; x += seg )
		{
			var w = HalfBeam( x );
			var w0 = HalfBeam( x - seg * 0.5f );
			var w1 = HalfBeam( x + seg * 0.5f );
			// Bottom plate.
			kit.Box( "hull_red", new Vector3( x, 0.2f, 0f ), new Vector3( seg + 0.05f, 0.4f, 2f * w ) );
			foreach ( var s in new[] { -1f, 1f } )
			{
				var dw = (w1 - w0) * s;
				var len = MathF.Sqrt( seg * seg + dw * dw ) + 0.06f;
				var turn = new Basis( Vector3.Up, -MathF.Asin( dw / len ) );
				var along = turn * Vector3.Right;
				var at = new Vector3( x, 0f, s * w );
				var straight = MathF.Abs( x ) < 36f;
				var breach = s > 0f && x > -6f && x < 6f;
				void Band( string key, float y0, float y1, float offset = 0f, float length = -1f )
				{
					var l = length < 0f ? len : length;
					kit.Box( key, at + along * offset + new Vector3( 0f, (y0 + y1) * 0.5f, 0f ), new Vector3( l, y1 - y0, Wall ), turn );
				}
				if ( breach )
				{
					// Torn open: the plating is gone up to the upper window row, a few bent plates hang off the edges.
					Band( "hull_black", 9.7f, 13f );
					if ( x < -3.5f || x > 3.5f ) Band( "rust", 0f, R( 2f, 5f ) );
					continue;
				}
				if ( !straight )
				{
					Band( "hull_red", 0f, 4f ); Band( "hull_black", 4f, 12.4f ); Band( "white", 12.4f, 13f );
					continue;
				}
				Band( "hull_red", 0f, 4f );
				Band( "hull_black", 4f, 5.2f );
				Band( "hull_black", 7.2f, 9.7f );
				Band( "hull_black", 11.7f, 12.4f );
				Band( "white", 12.4f, 13f );
				// Each segment: a pillar of plating and a window. Broken ones are open (with a few shards), the rest glazed.
				foreach ( var (y0, y1) in new[] { (5.2f, 7.2f), (9.7f, 11.7f) } )
				{
					Band( "hull_black", y0, y1, -len * 0.5f + 0.6f, 1.2f );
					var windowAt = at + along * (len * 0.5f - 0.65f) + new Vector3( 0f, (y0 + y1) * 0.5f, 0f );
					var broken = random.NextDouble() < (s > 0f ? 0.65 : 0.35);
					if ( !broken )
					{
						kit.Box( "glass", windowAt, new Vector3( 1.3f, y1 - y0, 0.06f ), turn );
						continue;
					}
					for ( var k = random.Next( 2, 5 ); k > 0; k-- )
					{
						var edge = random.Next( 4 );
						var o = edge switch
						{
							0 => new Vector3( R( -0.5f, 0.5f ), (y1 - y0) * 0.5f - 0.1f, 0f ),
							1 => new Vector3( R( -0.5f, 0.5f ), -(y1 - y0) * 0.5f + 0.1f, 0f ),
							2 => new Vector3( -0.6f, R( -0.8f, 0.8f ), 0f ),
							_ => new Vector3( 0.6f, R( -0.8f, 0.8f ), 0f ),
						};
						kit.Box( "glass", windowAt + turn * o, new Vector3( R( 0.12f, 0.3f ), R( 0.15f, 0.4f ), 0.04f ), turn * new Basis( Vector3.Back, R( -0.8f, 0.8f ) ), solid: false );
					}
				}
			}
		}
		// Bent plates round the breach and a scatter of rivet-rust.
		for ( var i = 0; i < 6; i++ )
		{
			var x = random.NextDouble() < 0.5 ? R( -6.5f, -4.5f ) : R( 4.5f, 6.5f );
			kit.Box( "rust", new Vector3( x, R( 1f, 8f ), 8.4f ), new Vector3( R( 1f, 2.2f ), R( 0.8f, 1.8f ), 0.08f ), new Basis( Vector3.Up, R( -0.9f, 0.9f ) ) * new Basis( Vector3.Right, R( -0.5f, 0.5f ) ), solid: false );
		}
	}

	// ---- Alien kudzu over the outside of the ship ----

	/// <summary>
	/// A flat face of the ship the kudzu can creep over: its normal, the two directions across it, and whether a
	/// point (on it) is still on the face. Snap moves a point onto the face (the hull's sides follow its curve).
	/// </summary>
	sealed record Face( Vector3 Normal, Vector3 U, Vector3 V, Func<Vector3, bool> Inside, Func<Vector3, Vector3> Snap );

	/// <summary>
	/// Alien kudzu (playtest): creeping vines with three-lobed leaves smothering the outside of the wreck. It blankets
	/// the exposed high side of the hull (draping down from the deck rail), creeps over the main deck, the deckhouse
	/// walls and roof, climbs the low side up from the sand (the breach left open), and hangs in curtains off the
	/// low side's deck edge, straight down with the world's gravity. Leaves in neon green, deep green and purple,
	/// with glowing seed pods here and there. Only for show: no colliders. Its own seed, so the rest of the wreck
	/// is unchanged.
	/// </summary>
	static void Kudzu( Kit kit, Vector3 down )
	{
		var random = new Random( 2077 );
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		var deck = DeckMain + Slab * 0.5f;
		const float hx0 = HouseX0, hx1 = HouseX1, hz = HouseZ, hh = HouseWalls;
		var roofTop = deck + hh + 0.3f;
		float Side( float x ) => HalfBeam( x ) + Wall * 0.5f + 0.03f;
		bool OffFunnels( Vector3 p ) => new[] { 16f, 5f, -6f, -17f }.All( fx => new Vector2( p.X - fx, p.Z ).Length() > 2.1f );

		var faces = new List<(Face Face, int Patches, Func<Vector3> Start, float Drift)>
		{
			// The high side's hull (-Z), the most exposed: thick, draping down from the rail.
			(new Face( Vector3.Forward, Vector3.Right, Vector3.Up, p => p.X > -34f && p.X < 29.5f && p.Y > 0.8f && p.Y < 12.95f, p => p with { Z = -Side( p.X ) } ),
				26, () => new Vector3( R( -33f, 29f ), random.NextDouble() < 0.6 ? 12.8f : R( 3f, 12.5f ), 0f ), -0.35f),
			// The low side (+Z): climbing up from the sand (which reaches about the lower window row), not over the breach.
			(new Face( Vector3.Back, Vector3.Right, Vector3.Up, p => p.X > -34f && p.X < 29.5f && MathF.Abs( p.X ) > 7f && p.Y > 5.4f && p.Y < 12.95f, p => p with { Z = Side( p.X ) } ),
				12, () => new Vector3( random.NextDouble() < 0.5 ? R( -33f, -7.5f ) : R( 7.5f, 29f ), 5.6f, 0f ), 0.35f),
			// The main deck, round the deckhouse, clear of the rail and the aft stair's opening.
			(new Face( Vector3.Up, Vector3.Right, Vector3.Back, p => MathF.Abs( p.X ) < HalfLength - 3f && MathF.Abs( p.Z ) < HalfBeam( p.X ) - 0.5f
					&& !(p.X > hx0 - 0.2f && p.X < hx1 + 0.2f && MathF.Abs( p.Z ) < hz + 0.2f) && !(p.X > -38.7f && p.X < -24.8f && MathF.Abs( p.Z ) < 3.2f), p => p with { Y = deck + 0.02f } ),
				10, () => new Vector3( R( -42f, 40f ), 0f, R( -7f, 7f ) ), 0f),
			// The deckhouse roof, round the funnels.
			(new Face( Vector3.Up, Vector3.Right, Vector3.Back, p => p.X > hx0 && p.X < hx1 && MathF.Abs( p.Z ) < hz + 0.2f && OffFunnels( p ), p => p with { Y = roofTop + 0.02f } ),
				6, () => new Vector3( R( hx0 + 1f, hx1 - 1f ), 0f, R( -hz, hz ) ), 0f),
			// The deckhouse's two long walls, outside.
			(new Face( Vector3.Forward, Vector3.Right, Vector3.Up, p => p.X > hx0 && p.X < hx1 && p.Y > deck + 0.05f && p.Y < deck + hh, p => p with { Z = -(hz + 0.15f) } ),
				6, () => new Vector3( R( hx0 + 1f, hx1 - 1f ), deck + 0.1f, 0f ), 0.3f),
			(new Face( Vector3.Back, Vector3.Right, Vector3.Up, p => p.X > hx0 && p.X < hx1 && p.Y > deck + 0.05f && p.Y < deck + hh, p => p with { Z = hz + 0.15f } ),
				6, () => new Vector3( R( hx0 + 1f, hx1 - 1f ), deck + 0.1f, 0f ), 0.3f),
		};

		var leaves = 0;
		foreach ( var (face, patches, start, drift) in faces )
			for ( var patch = 0; patch < patches; patch++ )
			{
				var origin = face.Snap( start() );
				if ( !face.Inside( origin ) ) continue;
				// A patch: several vines spreading from one root, each a wandering walk over the face.
				for ( var vine = random.Next( 3, 7 ); vine > 0; vine-- )
				{
					var angle = R( 0f, MathF.Tau );
					var p = origin;
					var steps = random.Next( 8, 21 );
					for ( var step = 0; step < steps; step++ )
					{
						angle += R( -0.55f, 0.55f );
						var heading = face.U * MathF.Cos( angle ) + face.V * (MathF.Sin( angle ) + drift);
						var next = face.Snap( p + heading.Normalized() * 0.32f );
						if ( !face.Inside( next ) ) break;
						Stem( kit, p + face.Normal * 0.04f, next + face.Normal * 0.04f, 0.035f );
						if ( step % 2 == 1 ) leaves += Leaf( kit, random, next + face.Normal * 0.05f, face.Normal, (next - p).Normalized() );
						if ( random.NextDouble() < 0.035 ) kit.Sphere( random.NextDouble() < 0.6 ? "glow_green" : "glow_purple", next + face.Normal * 0.1f, R( 0.05f, 0.1f ), 6 );
						p = next;
					}
				}
			}

		// Curtains off the low side's deck edge: they hang straight down with the world's gravity, out from the
		// heeled hull, until they reach the sand.
		var hang = down.Normalized();
		for ( var i = 0; i < 40; i++ )
		{
			var x = R( -33f, 29f );
			if ( MathF.Abs( x ) < 6.5f ) continue;   // the breach stays open to walk in
			var p = new Vector3( x, deck - 0.1f, Side( x ) + 0.05f );
			var length = R( 1.5f, 6f );
			var sway = R( 0f, MathF.Tau );
			for ( var travelled = 0f; travelled < length; travelled += 0.3f )
			{
				var next = p + hang * 0.3f + Vector3.Right * MathF.Sin( sway + travelled * 1.3f ) * 0.05f;
				var world = Frame * next;
				if ( world.Y < SeaTerrain.HeightAt( world ) + 0.1f ) break;
				Stem( kit, p, next, 0.03f );
				var outward = Vector3.Back.Slide( hang ).Normalized();
				if ( random.NextDouble() < 0.6 ) leaves += Leaf( kit, random, next + outward * 0.04f, outward, hang );
				p = next;
			}
			if ( random.NextDouble() < 0.4 ) kit.Sphere( random.NextDouble() < 0.6 ? "glow_green" : "glow_purple", p, R( 0.06f, 0.11f ), 6 );
		}
		GD.Print( $"[ship] kudzu: {leaves} leaves" );
	}

	/// <summary> A length of vine between two points. </summary>
	static void Stem( Kit kit, Vector3 from, Vector3 to, float radius )
	{
		var axis = to - from;
		var length = axis.Length();
		if ( length < 1e-4f ) return;
		kit.Cylinder( "vine", (from + to) * 0.5f, radius, length + radius, new Basis( new Quaternion( Vector3.Up, axis / length ) ), 5 );
	}

	/// <summary> A kudzu leaf of three lobes on a face (lying on it, along the vine, fanned a little). Returns the lobes added. </summary>
	static int Leaf( Kit kit, Random random, Vector3 at, Vector3 normal, Vector3 along )
	{
		var roll = random.NextDouble();
		var key = roll < 0.5 ? "kudzu_green" : roll < 0.82 ? "kudzu_dark" : "kudzu_purple";
		var size = 0.7f + (float)random.NextDouble() * 0.6f;
		var side = (float)random.NextDouble() < 0.5f ? -1f : 1f;
		// The leaf stands off the vine to one side, its lobes spread from there.
		var across = normal.Cross( along ).Normalized() * side;
		var stalk = at + across * 0.12f * size;
		var lift = (float)random.NextDouble() * 0.35f;   // some leaves lift off the surface a little
		foreach ( var fan in new[] { -0.75f, 0f, 0.75f } )
		{
			var dir = (across * MathF.Cos( fan ) + along * MathF.Sin( fan )).Normalized();
			// The lobe's width stays flat on the face; its tip tilts up off it by `lift`. Square axes (width, up, tip).
			var width = normal.Cross( dir ).Normalized();
			var tip = (dir * MathF.Cos( lift ) + normal * MathF.Sin( lift )).Normalized();
			var up = tip.Cross( width );
			var length = (fan == 0f ? 0.2f : 0.16f) * size;
			var basis = new Basis( width * length * 0.65f, up * 0.02f, tip * length );
			kit.Add( key, LeafMesh, new Transform3D( basis, stalk + tip * length * 0.9f + up * 0.01f ) );
		}
		return 3;
	}

	/// <summary> One lobe: a low-poly unit sphere, flattened by its transform. </summary>
	static readonly SphereMesh LeafMesh = new() { Radius = 1f, Height = 2f, RadialSegments = 6, Rings = 2 };   // few triangles: there are thousands

	// ---- Floors and ramps ----

	static void Decks( Kit kit )
	{
		const float seg = 2.5f;
		for ( var x = -HalfLength + seg * 0.5f; x < HalfLength; x += seg )
		{
			var w = HalfBeam( x ) - Wall * 0.5f;
			Edges( kit, x, seg );
			if ( w < 1.2f ) continue;
			// Deck B: whole. Deck A: an opening over the grand staircase at the bow end. Main deck: one over the aft stair.
			if ( x > BowStairTop - 7.6f && x < BowStairTop )
			{
				// The hole over the stair down to the pool and baggage room, on the low side beside the grand stair.
				var z0 = BowStairZ - BowStairWidth * 0.5f;
				var z1 = BowStairZ + BowStairWidth * 0.5f;
				kit.Box( "deck_wood", new Vector3( x, FloorB, (-w + z0) * 0.5f ), new Vector3( seg + 0.04f, Slab, w + z0 ) );
				if ( w - z1 > 0.2f ) kit.Box( "deck_wood", new Vector3( x, FloorB, (w + z1) * 0.5f ), new Vector3( seg + 0.04f, Slab, w - z1 ) );
			}
			else if ( x > SternStairTop && x < -38f )
			{
				// The hole over the stair down to the engine room (issue #72), on the high side, clear of the hallway's door.
				var z0 = SternStairZ - SternStairWidth * 0.5f;
				var z1 = SternStairZ + SternStairWidth * 0.5f;
				if ( w + z0 > 0.2f ) kit.Box( "deck_wood", new Vector3( x, FloorB, (-w + z0) * 0.5f ), new Vector3( seg + 0.04f, Slab, w + z0 ) );
				kit.Box( "deck_wood", new Vector3( x, FloorB, (w + z1) * 0.5f ), new Vector3( seg + 0.04f, Slab, w - z1 ) );
			}
			else kit.Box( "deck_wood", new Vector3( x, FloorB, 0f ), new Vector3( seg + 0.04f, Slab, 2f * w ) );
			// The orlop floor: the engine room and the hold.
			if ( x < HoldEnd ) kit.Box( "rust", new Vector3( x, FloorHold, 0f ), new Vector3( seg + 0.04f, Slab, 2f * w ) );
			if ( x > ForeHoldStart && x < ForeHoldEnd ) kit.Box( "rust", new Vector3( x, FloorHold, 0f ), new Vector3( seg + 0.04f, Slab, 2f * w ) );
			Floor( kit, "carpet", x, FloorA, w, x > 26f && x < 38f );
			Floor( kit, "deck_wood", x, DeckMain, w, x > -38.5f && x < -25f );
		}
		// The pieces stop 1 short of the bow's tip: strips close it too.
		Edges( kit, HalfLength - 0.6f, 1.4f );
		// Each floor piece is as wide as the hull at its middle, so where the hull curves (the bow, the stern) its sides
		// left triangles open against the hull; players fell through them onto the sand (12/10). A strip along each
		// side, turned with the hull's line, fills them on every floor (1 cm under the planks so they never flicker).
		static void Edges( Kit kit, float x, float seg )
		{
			var (w0, w1) = (HalfBeam( x - seg * 0.5f ), HalfBeam( x + seg * 0.5f ));
			var gap = MathF.Abs( w1 - w0 ) * 0.5f;
			if ( gap < 0.02f ) return;
			var w = HalfBeam( x );
			foreach ( var s in new[] { -1f, 1f } )
			{
				var dw = (w1 - w0) * s;
				var len = MathF.Sqrt( seg * seg + dw * dw ) + 0.06f;
				var turn = new Basis( Vector3.Up, -MathF.Asin( dw / len ) );
				var inward = turn * new Vector3( 0f, 0f, -s );
				void Strip( string key, float y, float thick, float width )
				{
					if ( width < 0.05f ) return;
					kit.Box( key, new Vector3( x, y, s * w ) + inward * (Wall * 0.5f + width * 0.5f), new Vector3( len, thick, width ), turn );
				}
				var width = MathF.Min( gap + 0.45f, w - Wall * 0.5f );
				var inner = MathF.Max( w0, w1 ) - Wall * 0.5f;   // up to the hole's edge at the wide end (a little over it at the narrow end, by the stair's top)
				// Deck B stops short of the stair holes (bow: the low side, stern: the high side).
				var deckB = width;
				if ( s > 0f && x > BowStairTop - 7.6f && x < BowStairTop + 1.25f ) deckB = MathF.Min( width, inner - (BowStairZ + BowStairWidth * 0.5f) );
				if ( s < 0f && x > SternStairTop - 1.25f && x < -38f ) deckB = MathF.Min( width, inner + (SternStairZ - SternStairWidth * 0.5f) );
				Strip( "hull_red", 0.2f, 0.4f, width );
				Strip( "deck_wood", FloorB - 0.01f, Slab, deckB );
				Strip( "carpet", FloorA - 0.01f, Slab, width );
				Strip( "deck_wood", DeckMain - 0.01f, Slab, width );
				if ( x < HoldEnd || (x > ForeHoldStart && x < ForeHoldEnd) ) Strip( "rust", FloorHold - 0.01f, Slab, width );
			}
		}
		static void Floor( Kit kit, string key, float x, float y, float w, bool opening )
		{
			if ( !opening ) { kit.Box( key, new Vector3( x, y, 0f ), new Vector3( 2.54f, Slab, 2f * w ) ); return; }
			// The opening is the stair's own width (its side boards' outer faces): it was 0.4 m wider each side, a slot
			// you fell through beside the stair's top, and robots and walkers turning off the stair got lost in it
			// (playtest 12/10: the bridge and smoking room keys never found).
			const float half = StairHalf;
			foreach ( var s in new[] { -1f, 1f } )
				if ( w > half + 0.2f ) kit.Box( key, new Vector3( x, y, s * (half + w) * 0.5f ), new Vector3( 2.54f, Slab, w - half ) );
		}
		// The grand staircase: from the end of the deck B hallway up toward the bow to the dining deck, and from the
		// back of the kitchen up toward the stern to the main deck.
		// Each ramp ends at the upper slab's edge (a segment edge): ending inside it left a lip that, at 2.16x, was
		// past the navmesh's climb and cut the upper decks off.
		Ramp( kit, new Vector3( 26f, FloorB, 0f ), new Vector3( 36.98f, FloorA, 0f ) );
		Ramp( kit, new Vector3( -26f, FloorA, 0f ), new Vector3( -37.98f, DeckMain, 0f ) );
		// Down from deck B's stern room to the engine room (issue #72): you go to the stern, then down facing the bow.
		Ramp( kit, new Vector3( SternStairBottom, FloorHold, SternStairZ ), new Vector3( SternStairTop + 0.02f, FloorB, SternStairZ ), SternStairWidth );
		// A rail round the hole on deck B (the top end is the way on).
		var railY = FloorB + Slab * 0.5f + 0.55f;
		var inner = SternStairZ + SternStairWidth * 0.5f + 0.1f;
		kit.Box( "brass", new Vector3( (SternStairTop - 38f) * 0.5f + 0.2f, railY + 0.5f, inner ), new Vector3( -38f - SternStairTop - 0.4f, 0.08f, 0.08f ), solid: false );
		kit.Solid( new Transform3D( Basis.Identity, new Vector3( (SternStairTop - 38f) * 0.5f + 0.2f, railY, inner ) ), new Vector3( -38f - SternStairTop - 0.4f, 1.1f, 0.12f ) );
		kit.Box( "brass", new Vector3( -38f + 0.1f, railY + 0.5f, SternStairZ + 0.1f ), new Vector3( 0.08f, 0.08f, SternStairWidth + 0.2f ), solid: false );
		kit.Solid( new Transform3D( Basis.Identity, new Vector3( -38f + 0.1f, railY, SternStairZ + 0.1f ) ), new Vector3( 0.12f, 1.1f, SternStairWidth + 0.2f ) );
		for ( var x = SternStairTop + 0.5f; x < -38f; x += 1.5f ) kit.Cylinder( "brass", new Vector3( x, railY, inner ), 0.04f, 1.1f, sides: 6 );
		// Down from deck B's bow end to the pool and the baggage room (12/6): you come from the crew's quarters, down facing the stern.
		Ramp( kit, new Vector3( BowStairBottom, FloorHold, BowStairZ ), new Vector3( BowStairTop - 0.02f, FloorB, BowStairZ ), BowStairWidth );
		var bowRail = BowStairZ - BowStairWidth * 0.5f - 0.12f;
		var holeX0 = BowStairTop - 7.5f;
		kit.Solid( new Transform3D( Basis.Identity, new Vector3( (holeX0 + BowStairTop) * 0.5f - 0.2f, railY, bowRail ) ), new Vector3( BowStairTop - holeX0 - 0.4f, 1.1f, 0.12f ) );
		kit.Box( "brass", new Vector3( (holeX0 + BowStairTop) * 0.5f - 0.2f, railY + 0.5f, bowRail ), new Vector3( BowStairTop - holeX0 - 0.4f, 0.08f, 0.08f ), solid: false );
		kit.Solid( new Transform3D( Basis.Identity, new Vector3( holeX0 - 0.1f, railY, BowStairZ ) ), new Vector3( 0.12f, 1.1f, BowStairWidth + 0.3f ) );
		kit.Box( "brass", new Vector3( holeX0 - 0.1f, railY + 0.5f, BowStairZ ), new Vector3( 0.08f, 0.08f, BowStairWidth + 0.3f ), solid: false );
	}

	/// <summary> A carpeted ramp whose surface runs from one floor's top to the edge of the next floor's top, flush. </summary>
	/// <summary> Half the grand stair's width to its side boards' outer faces (the decks' openings over it). </summary>
	const float StairHalf = 4.6f * 0.5f + 0.15f + 0.125f;

	static void Ramp( Kit kit, Vector3 from, Vector3 to, float width = 4.6f )
	{
		from.Y += Slab * 0.5f;
		to.Y += Slab * 0.5f;
		var run = to - from;
		var dir = run.Normalized();
		var angle = MathF.Atan2( run.Y, MathF.Abs( run.X ) ) * (run.X < 0f ? -1f : 1f);
		var turn = new Basis( Vector3.Back, angle );
		var normal = turn * Vector3.Up;
		// Overhang only at the bottom (into the floor below); the top ends exactly at the upper floor's edge.
		var length = run.Length() + 0.4f;
		var mid = (from + to) * 0.5f - dir * 0.2f - normal * 0.15f;
		kit.Box( "carpet", mid, new Vector3( length, 0.3f, width ), turn );
		foreach ( var s in new[] { -1f, 1f } )
		{
			kit.Box( "dark_wood", mid + normal * 0.45f + new Vector3( 0f, 0f, s * (width * 0.5f + 0.15f) ), new Vector3( length, 0.6f, 0.25f ), turn );
			kit.Box( "brass", mid + normal * 1.05f + new Vector3( 0f, 0f, s * (width * 0.5f + 0.15f) ), new Vector3( length, 0.08f, 0.08f ), turn, solid: false );
		}
		// Steps drawn on the carpet.
		var steps = (int)(length / 0.45f);
		for ( var i = 1; i < steps; i++ )
			kit.Box( "brass", from + run * (i / (float)steps) + normal * 0.02f, new Vector3( 0.05f, 0.04f, width - 0.2f ), turn, solid: false );
	}

	// ---- Deck B: a hallway with cabins either side ----

	static void Cabins( Kit kit, Random random, Func<float, float, float> R, Vector3 down )
	{
		const float x0 = -34f, x1 = 26f, room = 5f, half = 1.3f;
		var floor = FloorB + Slab * 0.5f;
		var cabinChairs = new Random( 1914 );
		var ceiling = FloorA - Slab * 0.5f;
		var height = ceiling - floor;
		for ( var x = x0; x < x1 - 0.1f; x += room )
		{
			foreach ( var s in new[] { -1f, 1f } )
			{
				// The hallway wall with a doorway into the cabin.
				var z = s * half;
				var doorHalf = 0.65f;
				var piece = (room - 2f * doorHalf) * 0.5f;
				kit.Box( "panel", new Vector3( x + piece * 0.5f, floor + height * 0.5f, z ), new Vector3( piece, height, 0.15f ) );
				kit.Box( "panel", new Vector3( x + room - piece * 0.5f, floor + height * 0.5f, z ), new Vector3( piece, height, 0.15f ) );
				kit.Box( "panel", new Vector3( x + room * 0.5f, ceiling - (height - 2.4f) * 0.5f, z ), new Vector3( 2f * doorHalf, height - 2.4f, 0.15f ) );
				// The wall between this cabin and the next.
				var depth = 8f - Wall - half;
				kit.Box( "panel", new Vector3( x, floor + height * 0.5f, s * (half + depth * 0.5f) ), new Vector3( 0.15f, height, depth ) );
				// Furniture: a bed against the hull, a wardrobe, a little table, and things fallen about.
				var cx = x + room * 0.5f;
				var bedZ = s * (8f - Wall - 0.75f);
				// No bed in the breach's cabin: its hull is torn away, and a bed there blocked the way out (12/9).
				if ( !(s > 0f && MathF.Abs( cx + 0.6f ) < 5.5f) )
				{
					kit.Box( "dark_wood", new Vector3( cx + 0.6f, floor + 0.25f, bedZ ), new Vector3( 2.1f, 0.5f, 1.2f ) );
					kit.Box( "bedding", new Vector3( cx + 0.6f, floor + 0.58f, bedZ ), new Vector3( 2f, 0.16f, 1.1f ), solid: false );
					kit.Box( "china", new Vector3( cx + 1.4f, floor + 0.72f, bedZ ), new Vector3( 0.4f, 0.12f, 0.8f ), solid: false );
				}
				kit.Box( "dark_wood", new Vector3( cx - 1.8f, floor + 1f, s * (half + 0.45f) ), new Vector3( 1f, 2f, 0.6f ) );
				var tableAt = new Vector3( cx - 1.2f, floor, s * (half + 3.2f) );
				kit.Cylinder( "dark_wood", tableAt + new Vector3( 0f, 0.38f, 0f ), 0.06f, 0.76f );
				kit.Cylinder( "dark_wood", tableAt + new Vector3( 0f, 0.77f, 0f ), 0.4f, 0.04f );
				// A chair: inside this cabin, clear of the wardrobe, the bed (it starts at 6.3 m across) and the table leg
				// (it can tuck under the top), and of the suitcase.
				var cabin = new ChairScatter( kit, cabinChairs, floor, x + 0.1f, x + room - 0.1f,
					s > 0f ? half + 0.1f : -6.25f, s > 0f ? 6.25f : -(half + 0.1f) );
				cabin.Block( new Vector3( cx - 1.8f, floor, s * (half + 0.45f) ), 0.6f );
				cabin.Block( tableAt, 0.25f );
				if ( random.NextDouble() < 0.6 )
				{
					// Slid down the heel to the cabin's low side (against the bed on the hull side, the wall on the hallway side).
					var suitcase = new Vector3( tableAt.X + R( 0.5f, 1.2f ), floor + 0.25f, (s > 0f ? 6.25f : -(half + 0.1f)) - 0.24f );
					kit.Box( "rust", suitcase, new Vector3( 0.7f, 0.45f, 0.4f ), new Basis( Vector3.Up, R( 0f, 3f ) ), solid: false );
					cabin.Block( suitcase, 0.42f );
				}
				var chairRoll = cabin.R( 0f, 1f );
				if ( chairRoll < 0.15f )
				{
					// Still at the (bolted) table, facing it: caught on its leg.
					for ( var k = 0; k < 6; k++ )
					{
						var b = cabin.R( 0f, MathF.Tau );
						var away = new Vector3( MathF.Cos( b ), 0f, MathF.Sin( b ) );
						if ( cabin.Place( () => tableAt + away * 0.62f, 1, BackToward( away.X, away.Z ), ChairPose.Upright ) ) break;
					}
				}
				else if ( chairRoll < 0.9f )
					cabin.Settle( tableAt + new Vector3( cabin.R( -1.2f, 1.2f ), 0f, -0.7f ), cabin.R( 0f, MathF.Tau ), cabin.Chance( 0.3 ) ? ChairPose.Upright : cabin.Fallen() );
			}
		}
		// The hallway: a runner of carpet and dim wall lamps.
		kit.Box( "carpet", new Vector3( (x0 + x1) * 0.5f, floor + 0.02f, 0f ), new Vector3( x1 - x0, 0.04f, 2.2f ), solid: false );
		for ( var x = x0 + 2.5f; x < x1; x += 5f )
			foreach ( var s in new[] { -1f, 1f } )
				kit.Box( "glow_warm", new Vector3( x + 2.5f, floor + 2.6f, s * (half - 0.1f) ), new Vector3( 0.25f, 0.25f, 0.06f ), solid: false );
		// The stern end of the hallway is a wall with a doorway into the open hold.
		kit.Box( "panel", new Vector3( x0, floor + height * 0.5f, -1.6f - 0.2f ), new Vector3( 0.15f, height, 0.8f ) );
		kit.Box( "panel", new Vector3( x0, floor + height * 0.5f, 1.8f ), new Vector3( 0.15f, height, 0.8f ) );
	}

	// ---- Deck A: the dining saloon ----

	static void Dining( Kit kit, Random random, Func<float, float, float> R, Vector3 down, Basis hang )
	{
		const float x0 = -12f, x1 = 26f;
		var floor = FloorA + Slab * 0.5f;
		var ceiling = DeckMain - Slab * 0.5f;
		// White columns with gilt tops.
		foreach ( var x in new[] { -6f, 4f, 14f, 22f } )
			foreach ( var z in new[] { -4f, 4f } )
			{
				kit.Cylinder( "white", new Vector3( x, (floor + ceiling) * 0.5f, z ), 0.3f, ceiling - floor );
				kit.Cylinder( "brass", new Vector3( x, ceiling - 0.3f, z ), 0.45f, 0.4f, topRadius: 0.32f );
				kit.Solid( new Transform3D( Basis.Identity, new Vector3( x, (floor + ceiling) * 0.5f, z ) ), new Vector3( 0.6f, ceiling - floor, 0.6f ) );
			}
		// Chandeliers hang straight down (the world's down) from the ceiling: a chain, a brass crown, glowing drops.
		foreach ( var x in new[] { -2f, 9f, 18.5f } )
		{
			var top = new Vector3( x, ceiling, 0f );
			var chain = 1.6f;
			kit.Cylinder( "brass", top + down * chain * 0.5f, 0.04f, chain, hang, 6 );
			var hub = top + down * chain;
			kit.Sphere( "glow_warm", hub, 0.32f, 12 );
			kit.Cylinder( "brass", hub, 0.9f, 0.08f, hang, 16, 0.9f );
			for ( var i = 0; i < 10; i++ )
			{
				var a = i / 10f * MathF.Tau;
				var arm = hang * new Vector3( MathF.Cos( a ) * 0.85f, 0f, MathF.Sin( a ) * 0.85f );
				kit.Sphere( "glow_warm", hub + arm + down * 0.12f, 0.08f, 6 );
				kit.Sphere( "glass", hub + arm + down * 0.35f, 0.06f, 6 );
			}
		}
		// Round tables laid for dinner, chairs round them; some knocked over and slid to the low side (+Z).
		var tables = new List<Vector3>();
		foreach ( var x in new[] { -9f, -1.5f, 6.5f, 11f, 17f, 24f } )
			foreach ( var z in new[] { -5.6f, -2f, 2f, 5.6f } )
				if ( !(MathF.Abs( z ) < 3f && x > 23f) ) tables.Add( new Vector3( x + R( -0.4f, 0.4f ), floor, z ) );
		// Chairs stay inside the saloon's walls and clear of the tables (the cloth's radius is 0.82) and the columns.
		var inner = 8f - Wall - 0.05f;
		var chairs = new ChairScatter( kit, new Random( 1913 ), floor, x0 + 0.15f, x1 - 0.15f, -inner, inner );
		foreach ( var t in tables ) chairs.Block( t, 0.84f );
		chairs.Block( AmmoLocal, 0.7f );   // the ammo station (issue #74)
		foreach ( var (_, local) in StationLocals ) chairs.Block( local, 0.7f );   // the level's stations (issue #77)
		foreach ( var x in new[] { -6f, 4f, 14f, 22f } )
			foreach ( var z in new[] { -4f, 4f } )
				chairs.Block( new Vector3( x, floor, z ), 0.45f );
		var seats = new List<(Vector3 Table, float Angle)>();
		foreach ( var t in tables )
		{
			kit.Cylinder( "dark_wood", t + new Vector3( 0f, 0.38f, 0f ), 0.1f, 0.76f );
			kit.Cylinder( "cloth", t + new Vector3( 0f, 0.6f, 0f ), 0.82f, 0.36f, topRadius: 0.78f );
			kit.Solid( new Transform3D( Basis.Identity, t + new Vector3( 0f, 0.4f, 0f ) ), new Vector3( 1.3f, 0.8f, 1.3f ) );
			for ( var i = 0; i < 4; i++ )
			{
				var a = i / 4f * MathF.Tau + 0.4f;
				var at = t + new Vector3( MathF.Cos( a ) * 0.55f, 0.79f, MathF.Sin( a ) * 0.55f );
				if ( random.NextDouble() < 0.75 ) Setting( kit, random, R, at, a );
				seats.Add( (t, a) );
			}
		}
		// The tables are bolted to the deck, and so are a few chairs (a liner's saloon chairs were): those still stand
		// at their places. The rest broke loose and slid down the heel from their places, lowest first, each until it
		// met the low wall, a table or a chair already lying there (12/6: everything stood about as if the ship were
		// level). Most went over on the way.
		var loose = new List<(Vector3 Table, float Angle)>();
		foreach ( var seat in seats )
		{
			if ( chairs.R( 0f, 1f ) < 0.18f )
			{
				var (t, a) = seat;
				var outward = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
				chairs.Place( () => t + outward * chairs.R( 1.18f, 1.3f ), 3, BackToward( outward.X, outward.Z ) + chairs.R( -0.25f, 0.25f ), ChairPose.Upright );
			}
			else loose.Add( seat );
		}
		foreach ( var (t, a) in loose.OrderByDescending( l => l.Table.Z + MathF.Sin( l.Angle ) ) )
		{
			var stood = t + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * 1.3f + new Vector3( chairs.R( -0.3f, 0.3f ), 0f, 0f );
			chairs.Settle( stood, chairs.R( 0f, MathF.Tau ), chairs.Chance( 0.25 ) ? ChairPose.Upright : chairs.Fallen() );
		}
		// Plates and cutlery spilled down round them (not under them).
		for ( var i = 0; i < 60; i++ )
		{
			var at = new Vector3( R( x0 + 1f, x1 - 1f ), floor + 0.02f, R( 5.4f, 7.4f ) );
			var facing = R( 0f, MathF.Tau );
			if ( chairs.Clear( at, 0.3f ) ) Setting( kit, random, R, at, facing, spilled: true );
		}
		// Panelled walls at the saloon's ends: the kitchen side has two doorways.
		var height = ceiling - floor;
		kit.Box( "panel", new Vector3( x0, floor + height * 0.5f, 0f ), new Vector3( 0.2f, height, 2.4f ) );
		kit.Box( "panel", new Vector3( x0, floor + height * 0.5f, 6.2f ), new Vector3( 0.2f, height, 3f ) );
		kit.Box( "panel", new Vector3( x0, floor + height * 0.5f, -6.2f ), new Vector3( 0.2f, height, 3f ) );
		foreach ( var s in new[] { -1f, 1f } )
			kit.Box( "panel", new Vector3( x0, ceiling - 0.9f, s * 3.2f ), new Vector3( 0.2f, 1.8f, 1.8f ) );
	}

	/// <summary> A plate with a knife and fork beside it (and on the floor, scattered and tipped). </summary>
	static void Setting( Kit kit, Random random, Func<float, float, float> R, Vector3 at, float facing, bool spilled = false )
	{
		var turn = new Basis( Vector3.Up, facing + (spilled ? R( 0f, MathF.Tau ) : 0f) );
		if ( !spilled || random.NextDouble() < 0.6 )
			kit.Cylinder( "china", at, 0.13f, 0.015f, spilled ? turn * new Basis( Vector3.Right, R( -0.4f, 0.4f ) ) : turn, 12 );
		var side = turn * Vector3.Right;
		kit.Box( "silver", at + side * 0.19f + new Vector3( 0f, 0.004f, 0f ), new Vector3( 0.02f, 0.008f, 0.19f ), spilled ? new Basis( Vector3.Up, R( 0f, MathF.Tau ) ) : turn, solid: false );
		kit.Box( "silver", at - side * 0.19f + new Vector3( 0f, 0.004f, 0f ), new Vector3( 0.025f, 0.008f, 0.18f ), spilled ? new Basis( Vector3.Up, R( 0f, MathF.Tau ) ) : turn, solid: false );
		if ( !spilled && random.NextDouble() < 0.5 ) kit.Cylinder( "glass", at + turn * new Vector3( 0.12f, 0.08f, -0.14f ), 0.035f, 0.14f, sides: 8 );
	}

	// ---- Chairs: standing, shoved about or fallen over, always resting on the floor ----

	enum ChairPose { Upright, OnBack, OnFront, OnSide }

	/// <summary> A chair's boxes in its own space: the origin on the floor under the seat's middle, the back toward +Z. </summary>
	static readonly (string Key, Vector3 Centre, Vector3 Size)[] ChairParts =
	{
		("dark_wood", new Vector3( 0f, 0.45f, 0f ), new Vector3( 0.46f, 0.06f, 0.46f )),     // seat
		("carpet", new Vector3( 0f, 0.49f, 0f ), new Vector3( 0.42f, 0.04f, 0.42f )),        // cushion
		("dark_wood", new Vector3( 0f, 0.75f, 0.22f ), new Vector3( 0.46f, 0.6f, 0.05f )),    // back
		("dark_wood", new Vector3( -0.19f, 0.22f, -0.19f ), new Vector3( 0.04f, 0.44f, 0.04f )),
		("dark_wood", new Vector3( 0.19f, 0.22f, -0.19f ), new Vector3( 0.04f, 0.44f, 0.04f )),
		("dark_wood", new Vector3( -0.19f, 0.22f, 0.19f ), new Vector3( 0.04f, 0.44f, 0.04f )),
		("dark_wood", new Vector3( 0.19f, 0.22f, 0.19f ), new Vector3( 0.04f, 0.44f, 0.04f )),
	};

	/// <summary> The yaw that turns a chair's back toward a direction on the floor. </summary>
	static float BackToward( float x, float z ) => MathF.Atan2( x, z );

	/// <summary>
	/// Puts chairs in a room without overlaps: each one is posed, dropped so its lowest corner sits exactly on the
	/// floor, and only placed where its footprint (a circle round it) stays inside the room and clear of everything
	/// blocked so far (tables, columns, other chairs).
	/// </summary>
	sealed class ChairScatter
	{
		readonly Kit kit;
		readonly Random random;
		readonly float floor, minX, maxX, minZ, maxZ;
		readonly List<(Vector2 At, float Radius)> taken = new();

		public ChairScatter( Kit kit, Random random, float floor, float minX, float maxX, float minZ, float maxZ )
		{
			this.kit = kit;
			this.random = random;
			this.floor = floor;
			this.minX = minX;
			this.maxX = maxX;
			this.minZ = minZ;
			this.maxZ = maxZ;
		}

		public float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		public bool Chance( double p ) => random.NextDouble() < p;

		/// <summary> Something chairs must keep clear of, as a circle on the floor. </summary>
		public void Block( Vector3 at, float radius ) => taken.Add( (new Vector2( at.X, at.Z ), radius) );

		/// <summary> Is a circle on the floor inside the room and clear of everything placed? </summary>
		public bool Free( Vector3 at, float radius ) =>
			at.X - radius >= minX && at.X + radius <= maxX && at.Z - radius >= minZ && at.Z + radius <= maxZ && Clear( at, radius );

		/// <summary> Is a circle on the floor clear of everything placed (the room's edges aside)? </summary>
		public bool Clear( Vector3 at, float radius )
		{
			var p = new Vector2( at.X, at.Z );
			foreach ( var (other, r) in taken )
				if ( p.DistanceTo( other ) < radius + r ) return false;
			return true;
		}

		/// <summary> A fallen pose, picked at random: mostly on the back or a side, sometimes face down. </summary>
		public ChairPose Fallen()
		{
			var roll = random.NextDouble();
			return roll < 0.45 ? ChairPose.OnBack : roll < 0.85 ? ChairPose.OnSide : ChairPose.OnFront;
		}

		/// <summary>
		/// Tries the spots `spot` gives (up to `tries`) and places the chair at the first clear one, its footprint
		/// centred there. False if none was clear (then nothing is drawn).
		/// </summary>
		public bool Place( Func<Vector3> spot, int tries, float facing, ChairPose pose )
		{
			var (basis, lowY, middle, radius) = Prepare( pose );
			for ( var i = 0; i < tries; i++ )
			{
				var at = spot() with { Y = floor };
				if ( !Free( at, radius ) ) continue;
				Put( at, facing, basis, lowY, middle, radius );
				return true;
			}
			return false;
		}

		/// <summary>
		/// A loose chair on the heeled deck: it starts where it stood and slides down the heel (+Z) until the next step
		/// would hit something (the low wall, a bolted table, a chair that slid first). False if its start is taken.
		/// </summary>
		public bool Settle( Vector3 stood, float facing, ChairPose pose )
		{
			var (basis, lowY, middle, radius) = Prepare( pose );
			var at = stood with { Y = floor };
			at.X = Math.Clamp( at.X, minX + radius, maxX - radius );
			at.Z = MathF.Max( at.Z, minZ + radius );
			for ( var i = 1; i < 12 && !Free( at, radius ); i++ )
			{
				var x = stood.X + (i % 2 == 0 ? 1f : -1f) * ((i + 1) / 2) * 0.15f;
				if ( x - radius >= minX && x + radius <= maxX ) at.X = x;
			}
			if ( !Free( at, radius ) ) return false;
			while ( Free( at + new Vector3( 0f, 0f, 0.05f ), radius ) ) at.Z += 0.05f;
			Put( at, facing, basis, lowY, middle, radius );
			return true;
		}

		(Basis Basis, float LowY, Vector3 Middle, float Radius) Prepare( ChairPose pose )
		{
			var basis = pose switch
			{
				ChairPose.OnBack => new Basis( Vector3.Right, MathF.PI * 0.5f ),
				ChairPose.OnFront => new Basis( Vector3.Right, -MathF.PI * 0.5f ),
				ChairPose.OnSide => new Basis( Vector3.Back, Chance( 0.5 ) ? MathF.PI * 0.5f : -MathF.PI * 0.5f ),
				_ => Basis.Identity,
			};
			// The posed chair's lowest point and its footprint on the floor.
			float lowY = float.MaxValue, lowX = float.MaxValue, highX = float.MinValue, lowZ = float.MaxValue, highZ = float.MinValue;
			foreach ( var (_, centre, size) in ChairParts )
				for ( var c = 0; c < 8; c++ )
				{
					var corner = centre + new Vector3( (c & 1) == 0 ? -0.5f : 0.5f, (c & 2) == 0 ? -0.5f : 0.5f, (c & 4) == 0 ? -0.5f : 0.5f ) * size;
					var p = basis * corner;
					lowY = MathF.Min( lowY, p.Y );
					lowX = MathF.Min( lowX, p.X ); highX = MathF.Max( highX, p.X );
					lowZ = MathF.Min( lowZ, p.Z ); highZ = MathF.Max( highZ, p.Z );
				}
			var middle = new Vector3( (lowX + highX) * 0.5f, 0f, (lowZ + highZ) * 0.5f );
			return (basis, lowY, middle, 0.5f * new Vector2( highX - lowX, highZ - lowZ ).Length());
		}

		void Put( Vector3 at, float facing, Basis basis, float lowY, Vector3 middle, float radius )
		{
			Block( at, radius );
			var yaw = new Basis( Vector3.Up, facing );
			var turn = yaw * basis;
			foreach ( var (key, centre, size) in ChairParts )
				kit.Box( key, at + new Vector3( 0f, -lowY, 0f ) + yaw * (basis * centre - middle), size, turn, solid: false );
		}
	}

	/// <summary>
	/// Loose furniture on the heeled deck (12/6, user's catch: the ship lies on its side, so anything not bolted down
	/// has slid). Pieces are queued where they stood, then slid down the heel (+Z) lowest first, each stopping at the
	/// room's low wall or against whatever is already lying below it (bolted things are added as stops). Footprints
	/// are boxes on the floor: half widths along X and Z.
	/// </summary>
	sealed class Slide
	{
		readonly float wall;
		readonly List<(float X0, float X1, float Z0)> stops = new();
		readonly List<(Vector3 From, float Hx, float Hz, Action<Vector3> Draw)> loose = new();

		public Slide( float wall ) => this.wall = wall;

		/// <summary> Something bolted down: loose pieces above it come to rest against it. </summary>
		public void Stop( Vector3 centre, float hx, float hz ) => stops.Add( (centre.X - hx, centre.X + hx, centre.Z - hz) );

		public void Add( Vector3 from, float hx, float hz, Action<Vector3> draw ) => loose.Add( (from, hx, hz, draw) );

		/// <summary> A piece `width` by `depth` turned `yaw` on the floor: its footprint is the box round the turned one. </summary>
		public void Add( Vector3 from, float width, float depth, float yaw, Action<Vector3> draw )
		{
			var (c, sn) = (MathF.Abs( MathF.Cos( yaw ) ), MathF.Abs( MathF.Sin( yaw ) ));
			Add( from, 0.5f * (width * c + depth * sn), 0.5f * (width * sn + depth * c), draw );
		}

		/// <summary> Slides everything queued and draws each piece where it came to rest. </summary>
		public void Settle()
		{
			foreach ( var (start, hx, hz, draw) in loose.OrderByDescending( l => l.From.Z ) )
			{
				var limit = wall;
				foreach ( var (x0, x1, z0) in stops )
					if ( x1 > start.X - hx && x0 < start.X + hx && z0 > start.Z ) limit = MathF.Min( limit, z0 );
				var at = start with { Z = MathF.Max( start.Z, limit - hz - 0.03f ) };
				Stop( at, hx, hz );
				draw( at );
			}
			loose.Clear();
		}
	}

	// ---- Deck A: the kitchen (behind the saloon, toward the stern) ----

	static void Kitchen( Kit kit, Random random, Func<float, float, float> R, Vector3 down, Basis hang )
	{
		const float x0 = -27f, x1 = -12f;
		var floor = FloorA + Slab * 0.5f;
		var ceiling = DeckMain - Slab * 0.5f;
		// Steel counters along both sides, stoves with burners, an island in the middle.
		foreach ( var s in new[] { -1f, 1f } )
		{
			var z = s * (8f - Wall - 0.45f);
			kit.Box( "steel", new Vector3( (x0 + x1) * 0.5f, floor + 0.45f, z ), new Vector3( x1 - x0 - 1f, 0.9f, 0.8f ) );
			for ( var x = x0 + 2f; x < x1 - 1f; x += 3.2f )
			{
				kit.Box( "iron", new Vector3( x, floor + 0.47f, z ), new Vector3( 1.4f, 0.96f, 0.82f ), solid: false );
				for ( var b = 0; b < 4; b++ )
					kit.Cylinder( "steel", new Vector3( x + (b % 2 - 0.5f) * 0.6f, floor + 0.96f, z + (b / 2 - 0.5f) * 0.38f ), 0.13f, 0.03f, sides: 10 );
				if ( random.NextDouble() < 0.6 ) kit.Cylinder( "steel", new Vector3( x + 0.3f, floor + 1.12f, z ), 0.2f, 0.3f, sides: 12 );   // a stock pot left on
			}
			// Shelves of stacked plates above the counters.
			kit.Box( "steel", new Vector3( (x0 + x1) * 0.5f, floor + 2.1f, s * (8f - Wall - 0.25f) ), new Vector3( x1 - x0 - 1f, 0.05f, 0.4f ), solid: false );
			for ( var x = x0 + 1f; x < x1 - 1f; x += 0.9f )
				if ( random.NextDouble() < 0.7 ) kit.Cylinder( "china", new Vector3( x, floor + 2.2f, s * (8f - Wall - 0.25f) ), 0.13f, R( 0.08f, 0.2f ), sides: 12 );
		}
		kit.Box( "steel", new Vector3( (x0 + x1) * 0.5f + 1f, floor + 0.45f, 0f ), new Vector3( 7f, 0.9f, 1.4f ) );
		// A rack over the island with pots and pans hanging straight down.
		var rackY = ceiling - 0.9f;
		kit.Box( "iron", new Vector3( (x0 + x1) * 0.5f + 1f, rackY, 0f ), new Vector3( 6.5f, 0.06f, 0.06f ), solid: false );
		for ( var x = x0 + 5f; x < x0 + 11f; x += 0.8f )
		{
			var top = new Vector3( x, rackY, 0f );
			kit.Cylinder( "iron", top + down * 0.2f, 0.015f, 0.4f, hang, 4 );
			kit.Cylinder( random.NextDouble() < 0.5 ? "steel" : "brass", top + down * 0.55f, R( 0.12f, 0.2f ), R( 0.1f, 0.25f ), hang, 12 );
		}
		// Pans, pots and plates spilled down to the low side, and a big cauldron on its side.
		for ( var i = 0; i < 30; i++ )
		{
			var at = new Vector3( R( x0 + 1f, x1 - 1f ), floor + 0.05f, R( 3f, 6.6f ) );
			if ( random.NextDouble() < 0.5 ) kit.Cylinder( "china", at, 0.13f, 0.015f, new Basis( Vector3.Right, R( -0.3f, 0.3f ) ), 12 );
			else kit.Cylinder( "steel", at + new Vector3( 0f, 0.08f, 0f ), R( 0.12f, 0.22f ), R( 0.08f, 0.18f ), new Basis( Vector3.Right, R( 0f, 1.6f ) ) * new Basis( Vector3.Up, R( 0f, 3f ) ), 12 );
		}
		kit.Cylinder( "iron", new Vector3( x0 + 3f, floor + 0.5f, 5f ), 0.55f, 0.9f, new Basis( Vector3.Right, MathF.PI * 0.5f ) * new Basis( Vector3.Back, 0.3f ), 16 );
		// A cold room in the corner.
		kit.Box( "white", new Vector3( x0 + 1.6f, floor + 1.4f, -5.2f ), new Vector3( 2.6f, 2.8f, 2.2f ) );
	}

	// ---- The stern, low down (issue #72): deck B's stern room, the stair down, the engine room and the cargo hold ----

	static void Stern( Kit kit, Random random )
	{
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		// Deck B's stern room (behind the hallway): a few crates on the low side, clear of the stair and the door.
		var fb = FloorB + Slab * 0.5f;
		for ( var i = 0; i < 5; i++ )
		{
			var size = R( 0.9f, 1.4f );
			kit.Box( "crate", new Vector3( R( -44.5f, -36f ), fb + size * 0.5f, R( 3f, HalfBeam( -40f ) - 1.2f ) ), Vector3.One * size, new Basis( Vector3.Up, R( -0.4f, 0.4f ) ) );
		}

		var fy = FloorHold + Slab * 0.5f;
		var ceiling = FloorB - Slab * 0.5f;
		var height = ceiling - fy;
		// The engine room: one huge engine on the low side (the stair comes down the high side), its flywheel at the stern,
		// two boilers either side of the way on with glowing furnace doors, pipes overhead.
		kit.Box( "iron", new Vector3( -38.5f, fy + 1f, 4.7f ), new Vector3( 10f, 2f, 2.6f ) );
		foreach ( var x in new[] { -42f, -39.5f, -37f, -34.5f } )
		{
			kit.Cylinder( "steel", new Vector3( x, fy + 2.3f, 4.7f ), 0.75f, 0.6f, sides: 16 );
			kit.Cylinder( "brass", new Vector3( x, fy + 2.65f, 4.7f ), 0.3f, 0.12f, sides: 10 );
			kit.Cylinder( "steel", new Vector3( x, fy + 1.3f, 3.3f ), 0.12f, 1.8f, new Basis( Vector3.Right, 0.35f ), 6 );   // a connecting rod
		}
		kit.Cylinder( "iron", new Vector3( -44.6f, fy + 1.3f, 4.6f ), 1.2f, 0.4f, new Basis( Vector3.Right, MathF.PI * 0.5f ), 24 );
		kit.Cylinder( "brass", new Vector3( -44.6f, fy + 1.3f, 4.6f ), 0.25f, 0.5f, new Basis( Vector3.Right, MathF.PI * 0.5f ), 10 );
		kit.Solid( new Transform3D( Basis.Identity, new Vector3( -44.6f, fy + 1.3f, 4.6f ) ), new Vector3( 2.4f, 2.4f, 0.5f ) );
		foreach ( var s in new[] { -1f, 1f } )
		{
			var at = new Vector3( -29.3f, fy + 1.25f, s * 5.4f );
			kit.Cylinder( "rust", at, 1.2f, 3.4f, new Basis( Vector3.Back, MathF.PI * 0.5f ), 18 );
			kit.Solid( new Transform3D( Basis.Identity, at ), new Vector3( 3.4f, 2.4f, 2.4f ) );
			kit.Box( "glow_orange", at + new Vector3( -1.72f, -0.25f, 0f ), new Vector3( 0.05f, 0.5f, 0.7f ), solid: false );   // the furnace door, lit
			kit.Box( "iron", at + new Vector3( -1.72f, -0.25f, 0f ), new Vector3( 0.04f, 0.62f, 0.82f ), solid: false );
			kit.Cylinder( "iron", at + new Vector3( 0f, 1.1f, 0f ), 0.3f, height - 2.2f, sides: 10 );   // the uptake to the funnel
			kit.Cylinder( "steel", new Vector3( -37f, ceiling - 0.35f, s * 1.8f ), 0.14f, 18f, new Basis( Vector3.Back, MathF.PI * 0.5f ), 8 );
		}
		// Caged work lamps down the engine room, orange.
		for ( var x = -44f; x < EngineEnd; x += 4f )
		{
			kit.Sphere( "glow_orange", new Vector3( x, ceiling - 0.3f, 0f ), 0.18f, 8 );
			kit.Cylinder( "iron", new Vector3( x, ceiling - 0.12f, 0f ), 0.05f, 0.24f, sides: 6 );
		}
		// The bulkhead into the hold: a big doorway in the middle (the hold's doors go in it, issue #73).
		Bulkhead( kit, EngineEnd, fy, ceiling, 2.2f, 2.6f );

		// The cargo hold: stacked crates along both sides (a few slid down to the low side), barrels, a motor car
		// lashed down on the high side; the middle kept clear (the way on, issue #73, goes there).
		for ( var x = EngineEnd + 1.2f; x < HoldEnd - 1f; x += R( 1.6f, 2.3f ) )
			foreach ( var s in new[] { -1f, 1f } )
			{
				if ( s < 0f && x > -17.5f && x < -11f ) continue;   // the car
				var size = R( 1.2f, 1.7f );
				var z = s * (HalfBeam( x ) - Wall - size * 0.5f - R( 0.05f, 0.4f ));
				kit.Box( "crate", new Vector3( x, fy + size * 0.5f, z ), Vector3.One * size, new Basis( Vector3.Up, R( -0.15f, 0.15f ) ) );
				if ( random.NextDouble() < 0.55 )
				{
					var top = R( 0.9f, size );
					kit.Box( "crate", new Vector3( x + R( -0.2f, 0.2f ), fy + size + top * 0.5f, z ), Vector3.One * top, new Basis( Vector3.Up, R( -0.4f, 0.4f ) ) );
				}
			}
		for ( var i = 0; i < 6; i++ )
		{
			var size = R( 0.8f, 1.2f );
			kit.Box( "crate", new Vector3( R( EngineEnd + 3f, HoldEnd - 3f ), fy + size * 0.45f, R( 3.6f, 4.6f ) ), Vector3.One * size,
				new Basis( Vector3.Up, R( 0f, 3f ) ) * new Basis( Vector3.Right, R( -0.5f, 0.5f ) ) );
		}
		for ( var i = 0; i < 10; i++ )
		{
			var at = new Vector3( R( EngineEnd + 2f, HoldEnd - 2f ), fy + 0.5f, R( -1f, 1f ) < 0f ? R( 3.2f, 4.2f ) : R( -4.2f, -3.4f ) );
			if ( at.Z < 0f && at.X > -18f && at.X < -10.5f ) continue;
			kit.Cylinder( "rust", at, 0.4f, 1f, sides: 12 );
			kit.Solid( new Transform3D( Basis.Identity, at ), new Vector3( 0.8f, 1f, 0.8f ) );
		}
		// The motor car: body, cab, bonnet, wheels, lamps.
		var car = new Vector3( -14.2f, fy, -5.2f );
		kit.Box( "hull_red", car + new Vector3( 0f, 0.75f, 0f ), new Vector3( 4f, 0.7f, 1.7f ) );
		kit.Box( "iron", car + new Vector3( -0.6f, 1.45f, 0f ), new Vector3( 1.9f, 0.75f, 1.6f ) );
		kit.Box( "brass", car + new Vector3( 1.8f, 0.85f, 0f ), new Vector3( 0.15f, 0.5f, 1.2f ), solid: false );
		foreach ( var (dx, dz) in new[] { (1.3f, 0.85f), (1.3f, -0.85f), (-1.3f, 0.85f), (-1.3f, -0.85f) } )
			kit.Cylinder( "iron", car + new Vector3( dx, 0.4f, dz ), 0.4f, 0.22f, new Basis( Vector3.Right, MathF.PI * 0.5f ), 14 );
		foreach ( var dz in new[] { -0.55f, 0.55f } ) kit.Sphere( "glow_warm", car + new Vector3( 1.95f, 1f, dz ), 0.13f, 8 );
		// Cargo lamps down the middle, teal, and the hold's far end shut.
		for ( var x = EngineEnd + 3f; x < HoldEnd; x += 6f ) kit.Box( "glow_teal", new Vector3( x, ceiling - 0.05f, 0f ), new Vector3( 1.2f, 0.06f, 0.3f ), solid: false );
		Bulkhead( kit, HoldEnd, fy, ceiling, 0f, 0f );
	}

	/// <summary> A steel wall across the ship at `x` from the floor to the ceiling, with a doorway `doorHalf` wide each side of the middle and `doorHeight` tall (none when 0). </summary>
	static void Bulkhead( Kit kit, float x, float floor, float ceiling, float doorHalf, float doorHeight )
	{
		var w = HalfBeam( x ) - Wall * 0.5f;
		var height = ceiling - floor;
		if ( doorHalf <= 0f ) { kit.Box( "steel", new Vector3( x, floor + height * 0.5f, 0f ), new Vector3( 0.2f, height, 2f * w ) ); return; }
		foreach ( var s in new[] { -1f, 1f } )
			kit.Box( "steel", new Vector3( x, floor + height * 0.5f, s * (w + doorHalf) * 0.5f ), new Vector3( 0.2f, height, w - doorHalf ) );
		kit.Box( "steel", new Vector3( x, floor + doorHeight + (height - doorHeight) * 0.5f, 0f ), new Vector3( 0.2f, height - doorHeight, 2f * doorHalf ) );
		// Rivets round the doorway.
		for ( var i = 0; i < 10; i++ )
			foreach ( var s in new[] { -1f, 1f } )
				kit.Sphere( "brass", new Vector3( x - 0.12f, floor + 0.2f + i * doorHeight / 10f, s * (doorHalf + 0.15f) ), 0.04f, 4 );
	}

	// ---- The forward orlop (12/6): a drained swimming pool and the baggage room, down a stair at the bow ----

	static void ForeHold( Kit kit, Random random )
	{
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		var fy = FloorHold + Slab * 0.5f;
		var ceiling = FloorB - Slab * 0.5f;
		Bulkhead( kit, ForeHoldStart, fy, ceiling, 0f, 0f );
		Bulkhead( kit, ForeHoldEnd, fy, ceiling, 0f, 0f );
		// Tiles over the whole floor and up the hull a little.
		kit.Box( "tile", new Vector3( (ForeHoldStart + 23f) * 0.5f, fy + 0.01f, 0f ), new Vector3( 23f - ForeHoldStart, 0.02f, 15f ), solid: false );
		foreach ( var s in new[] { -1f, 1f } )
			kit.Box( "tile_dark", new Vector3( (ForeHoldStart + 23f) * 0.5f, fy + 0.6f, s * (8f - Wall - 0.03f) ), new Vector3( 23f - ForeHoldStart, 1.2f, 0.04f ), solid: false );
		// The pool: a basin of dark tiles inside a raised rim, gaps at both ends to walk in, ladders, a diving board, sand drifted in.
		const float px0 = 10f, px1 = 21f, pz0 = -4.6f, pz1 = 4.2f, rim = 0.45f;
		kit.Box( "tile_silt", new Vector3( (px0 + px1) * 0.5f, fy + 0.02f, (pz0 + pz1) * 0.5f ), new Vector3( px1 - px0, 0.02f, pz1 - pz0 ), solid: false );
		foreach ( var z in new[] { pz0, pz1 } ) kit.Box( "tile", new Vector3( (px0 + px1) * 0.5f, fy + rim * 0.5f, z ), new Vector3( px1 - px0 + 0.4f, rim, 0.4f ) );
		foreach ( var x in new[] { px0, px1 } )
			foreach ( var (z0, z1) in new[] { (pz0, -1f), (1f, pz1) } )
				kit.Box( "tile", new Vector3( x, fy + rim * 0.5f, (z0 + z1) * 0.5f ), new Vector3( 0.4f, rim, z1 - z0 ) );
		for ( var x = px0 + 1.5f; x < px1; x += 4f )
			foreach ( var dz in new[] { -0.3f, 0.3f } ) kit.Cylinder( "brass", new Vector3( x + dz, fy + rim + 0.4f, pz0 + 0.1f ), 0.04f, 0.8f, sides: 6 );
		kit.Box( "white", new Vector3( px1 + 0.9f, fy + 0.5f, -2.5f ), new Vector3( 0.8f, 1f, 0.8f ) );
		kit.Box( "dark_wood", new Vector3( px1 - 0.4f, fy + 1.05f, -2.5f ), new Vector3( 3f, 0.1f, 0.6f ), solid: false );
		for ( var i = 0; i < 6; i++ ) kit.Sphere( "silt", new Vector3( R( px0 + 1f, px1 - 1f ), fy - 0.25f, R( 1f, pz1 - 0.6f ) ), R( 0.5f, 1.1f ), 8 );
		// More silt: low drifts across the basin floor, heaped toward the low side (+Z), so it reads drained.
		for ( var i = 0; i < 14; i++ )
		{
			var z = R( pz0 + 0.6f, pz1 - 0.4f );
			var heap = MathX.Clamp( (z - pz0) / (pz1 - pz0), 0.2f, 1f );
			var r = R( 0.9f, 1.8f );   // a wide sphere sunk into the floor: a low mound
			kit.Sphere( "silt", new Vector3( R( px0 + 0.6f, px1 - 0.6f ), fy - r + 0.08f + heap * 0.22f, z ), r, 12 );
		}
		// Deck chairs round it, some tipped over, and two columns.
		for ( var i = 0; i < 6; i++ )
		{
			var at = new Vector3( R( px0, px1 ), fy, random.NextDouble() < 0.5 ? R( -6.6f, -5.6f ) : R( 5.2f, 6.4f ) );
			var tip = random.NextDouble() < 0.4 ? new Basis( Vector3.Right, R( 1.2f, 1.6f ) ) : Basis.Identity;
			kit.Box( "dark_wood", at + new Vector3( 0f, 0.3f, 0f ), new Vector3( 1.6f, 0.08f, 0.6f ), new Basis( Vector3.Up, R( -0.3f, 0.3f ) ) * tip, solid: false );
		}
		foreach ( var x in new[] { 8.5f, 22.5f } )
			foreach ( var z in new[] { -5.5f, 5f } )
				kit.Cylinder( "white", new Vector3( x, (fy + ceiling) * 0.5f, z ), 0.3f, ceiling - fy );
		kit.Box( "glow_teal", new Vector3( 15.5f, ceiling - 0.05f, 0f ), new Vector3( 6f, 0.06f, 0.3f ), solid: false );

		// The baggage room (forward of the pool, the high side; the stair comes down the low side): steamer trunks
		// with brass bands, suitcases, hat boxes, stacked and spilled.
		for ( var x = 24.5f; x < ForeHoldEnd - 1f; x += R( 1.4f, 2f ) )
			for ( var z = -1.2f; z > -(HalfBeam( x ) - Wall - 0.6f); z -= R( 1.1f, 1.5f ) )
			{
				if ( random.NextDouble() < 0.3 ) continue;
				var size = new Vector3( R( 1f, 1.3f ), R( 0.6f, 0.8f ), R( 0.6f, 0.75f ) );
				var turn = new Basis( Vector3.Up, R( -0.3f, 0.3f ) );
				kit.Box( random.NextDouble() < 0.5 ? "dark_wood" : "leather", new Vector3( x, fy + size.Y * 0.5f, z ), size, turn );
				kit.Box( "brass", new Vector3( x, fy + size.Y * 0.5f, z ), size + new Vector3( -size.X + 0.08f, 0.02f, 0.02f ), turn, solid: false );
				if ( random.NextDouble() < 0.5 ) kit.Box( random.NextDouble() < 0.5 ? "rust" : "crate", new Vector3( x, fy + size.Y + 0.25f, z ), new Vector3( 0.8f, 0.5f, 0.45f ), new Basis( Vector3.Up, R( 0f, 3f ) ) );
			}
		for ( var i = 0; i < 8; i++ )
			kit.Cylinder( "carpet", new Vector3( R( 24f, 34f ), fy + 0.15f, R( -1f, 1.5f ) ), 0.25f, 0.3f, new Basis( Vector3.Right, R( 0f, 1.6f ) ), 10 );
	}

	// ---- The deckhouse's insides (12/6): floors and stairs between its storeys, the lounge, gym, library, officers' cabins, smoking room; lifeboats on its roof ----

	static void House( Kit kit, Random random )
	{
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		const float hx0 = HouseX0, hx1 = HouseX1, inner = HouseZ - 0.15f;
		const float stairZ = -3.6f, stairW = 3.2f;
		var zHi = stairZ - stairW * 0.5f - 0.15f;
		var zLo = stairZ + stairW * 0.5f + 0.15f;
		// Stair k runs from storey k up to k + 1 (bottom x, top x): the first fits between the main deck's doorways.
		var stairs = new[] { (-17.8f, -9.2f), (6f, 18f) };
		for ( var k = 1; k < Storeys; k++ )
		{
			var y = StoreyFloor( k ) - 0.15f;
			var key = k == 1 ? "deck_wood" : "carpet";
			var (h0, h1) = stairs[k - 1];
			kit.Box( key, new Vector3( (hx0 + h0) * 0.5f, y, 0f ), new Vector3( h0 - hx0, 0.3f, 2f * inner ) );
			kit.Box( key, new Vector3( (h1 + hx1) * 0.5f, y, 0f ), new Vector3( hx1 - h1, 0.3f, 2f * inner ) );
			kit.Box( key, new Vector3( (h0 + h1) * 0.5f, y, (zLo + inner) * 0.5f ), new Vector3( h1 - h0, 0.3f, inner - zLo ) );
			Ramp( kit, new Vector3( h0, StoreyFloor( k - 1 ) - Slab * 0.5f, stairZ ), new Vector3( h1 - 0.02f, StoreyFloor( k ) - Slab * 0.5f, stairZ ), stairW );
			// A rail along the hole's side and across its low end.
			var railY = StoreyFloor( k ) + 0.55f;
			kit.Solid( new Transform3D( Basis.Identity, new Vector3( (h0 + h1) * 0.5f - 0.3f, railY, zLo + 0.06f ) ), new Vector3( h1 - h0 - 0.6f, 1.1f, 0.12f ) );
			kit.Box( "brass", new Vector3( (h0 + h1) * 0.5f - 0.3f, railY + 0.5f, zLo + 0.06f ), new Vector3( h1 - h0 - 0.6f, 0.08f, 0.08f ), solid: false );
			kit.Solid( new Transform3D( Basis.Identity, new Vector3( h0 - 0.06f, railY, stairZ ) ), new Vector3( 0.12f, 1.1f, stairW + 0.3f ) );
			kit.Box( "brass", new Vector3( h0 - 0.06f, railY + 0.5f, stairZ ), new Vector3( 0.08f, 0.08f, stairW + 0.3f ), solid: false );
			for ( var x = h0 + 0.5f; x < h1 - 0.5f; x += 1.5f ) kit.Cylinder( "brass", new Vector3( x, railY, zLo + 0.06f ), 0.04f, 1.1f, sides: 6 );
		}
		void Sofa( Vector3 at, float facing, float width = 2.2f, bool tipped = false )
		{
			// Tipped: lying on its back (rolled back about its length), lifted so the back rests on the floor.
			var turn = new Basis( Vector3.Up, facing ) * (tipped ? new Basis( Vector3.Right, -MathF.PI * 0.5f ) : Basis.Identity);
			if ( tipped ) at += new Vector3( 0f, 0.43f, 0f ) + new Basis( Vector3.Up, facing ) * new Vector3( 0f, 0f, -0.45f );
			kit.Box( "carpet", at + turn * new Vector3( 0f, 0.25f, 0f ), new Vector3( width, 0.45f, 0.85f ), turn );
			kit.Box( "carpet", at + turn * new Vector3( 0f, 0.75f, -0.35f ), new Vector3( width, 0.6f, 0.2f ), turn, solid: false );
			foreach ( var s in new[] { -1f, 1f } ) kit.Box( "dark_wood", at + turn * new Vector3( s * (width * 0.5f + 0.08f), 0.4f, 0f ), new Vector3( 0.16f, 0.6f, 0.85f ), turn, solid: false );
		}
		void Table( Vector3 at, Vector3 size, string top = "dark_wood", float yaw = 0f )
		{
			var turn = new Basis( Vector3.Up, yaw );
			kit.Box( top, at + new Vector3( 0f, size.Y - 0.04f, 0f ), new Vector3( size.X, 0.08f, size.Z ), turn, solid: false );
			foreach ( var (dx, dz) in new[] { (1f, 1f), (1f, -1f), (-1f, 1f), (-1f, -1f) } )
				kit.Box( "dark_wood", at + turn * new Vector3( dx * (size.X * 0.5f - 0.08f), size.Y * 0.5f, dz * (size.Z * 0.5f - 0.08f) ), new Vector3( 0.07f, size.Y, 0.07f ), turn, solid: false );
			kit.Solid( new Transform3D( turn, at + new Vector3( 0f, size.Y * 0.5f, 0f ) ), size );
		}
		void Palm( Vector3 at )
		{
			kit.Cylinder( "brass", at + new Vector3( 0f, 0.35f, 0f ), 0.35f, 0.7f, sides: 10, topRadius: 0.42f );
			kit.Solid( new Transform3D( Basis.Identity, at + new Vector3( 0f, 0.35f, 0f ) ), new Vector3( 0.8f, 0.7f, 0.8f ) );
			kit.Cylinder( "dark_wood", at + new Vector3( 0f, 1.2f, 0f ), 0.06f, 1.1f, sides: 6 );
			for ( var i = 0; i < 6; i++ )
			{
				var a = i / 6f * MathF.Tau + R( 0f, 0.5f );
				kit.Box( "kudzu_dark", at + new Vector3( MathF.Cos( a ) * 0.45f, 1.75f, MathF.Sin( a ) * 0.45f ), new Vector3( 0.95f, 0.04f, 0.28f ), new Basis( Vector3.Up, -a ) * new Basis( Vector3.Back, -0.5f ), solid: false );
			}
		}
		void Lamp( Vector3 at ) { kit.Sphere( "glow_warm", at, 0.3f, 10 ); kit.Cylinder( "brass", at + new Vector3( 0f, 0.3f, 0f ), 0.03f, 0.5f, sides: 5 ); }

		// Storey 0, the lounge: rugs, sofas facing in round low tables, a grand piano, a bar at the bow end, palms.
		var y0 = StoreyFloor( 0 );
		foreach ( var x in new[] { -3f, 6f } ) kit.Box( "carpet", new Vector3( x, y0 + 0.02f, 0f ), new Vector3( 5f, 0.03f, 7f ), solid: false );
		// Nothing in the lounge was bolted down but the bar: sofas, low tables, the piano and the palms all slid down
		// the heel and lie heaped against the low wall, the piano on top of the pile's high edge (12/6).
		var lounge = new Slide( inner );
		lounge.Stop( new Vector3( 20f, y0, 4.1f ), 1.55f, 0.4f );   // the bar
		// Slewed round as they went, one or two over on their backs.
		foreach ( var (x, z, facing) in new[] { (-5f, 4.3f, MathF.PI), (1f, 4.3f, MathF.PI), (7f, 4.3f, MathF.PI), (-3f, -4.3f, 0f), (4f, -4.3f, 0f) } )
		{
			var yaw = facing + R( -0.55f, 0.55f );
			var tipped = random.NextDouble() < 0.35;
			lounge.Add( new Vector3( x + R( -0.8f, 0.8f ), y0, z ), 2.5f, tipped ? 1.3f : 0.96f, yaw, at => Sofa( at, yaw, tipped: tipped ) );
			var tableYaw = R( -0.8f, 0.8f );
			lounge.Add( new Vector3( x + R( -1f, 1f ), y0, z * 0.67f ), 1f, 0.6f, tableYaw, at => Table( at, new Vector3( 1f, 0.45f, 0.6f ), yaw: tableYaw ) );
		}
		lounge.Add( new Vector3( 12.5f, y0, -2.8f ), 1.9f, 0.78f, piano =>
		{
			kit.Box( "hull_black", piano + new Vector3( 0f, 0.85f, 0f ), new Vector3( 2.2f, 0.32f, 1.5f ) );
			kit.Box( "hull_black", piano + new Vector3( 0.2f, 1.45f, 0.3f ), new Vector3( 1.8f, 0.04f, 1.2f ), new Basis( Vector3.Right, -0.6f ), solid: false );
			kit.Box( "china", piano + new Vector3( -1.12f, 0.98f, 0f ), new Vector3( 0.15f, 0.04f, 1.3f ), solid: false );
			foreach ( var (dx, dz) in new[] { (-0.9f, 0.6f), (-0.9f, -0.6f), (0.9f, 0f) } ) kit.Cylinder( "hull_black", piano + new Vector3( dx, 0.35f, dz ), 0.07f, 0.7f, sides: 6 );
			kit.Solid( new Transform3D( Basis.Identity, piano + new Vector3( 0f, 0.5f, 0f ) ), new Vector3( 2.2f, 1f, 1.5f ) );
		} );
		lounge.Add( new Vector3( 10.8f, y0, -2.8f ), 0.2f, 0.45f, at => kit.Box( "leather", at + new Vector3( 0f, 0.25f, 0f ), new Vector3( 0.4f, 0.5f, 0.9f ) ) );   // the piano stool
		kit.Box( "dark_wood", new Vector3( 20f, y0 + 0.55f, 4.1f ), new Vector3( 3f, 1.1f, 0.7f ) );
		kit.Box( "brass", new Vector3( 20f, y0 + 1.12f, 4.1f ), new Vector3( 3.1f, 0.04f, 0.8f ), solid: false );
		for ( var i = 0; i < 12; i++ )
			kit.Cylinder( random.NextDouble() < 0.5 ? "glass" : "book_green", new Vector3( 18.7f + i * 0.23f, y0 + 1.9f, 5.05f ), 0.07f, R( 0.3f, 0.45f ), sides: 8 );
		kit.Box( "dark_wood", new Vector3( 20f, y0 + 1.65f, 5.1f ), new Vector3( 3f, 0.06f, 0.4f ), solid: false );
		foreach ( var at in new[] { new Vector3( -23f, y0, 4.5f ), new Vector3( -23f, y0, -4.6f ), new Vector3( 21.2f, y0, -4.6f ), new Vector3( 10f, y0, 4.6f ) } )
			lounge.Add( at, 0.45f, 0.45f, Palm );
		lounge.Settle();
		foreach ( var x in new[] { -3f, 6f, 14f } ) Lamp( new Vector3( x, y0 + StoreyWall - 0.5f, 0f ) );

		// Storey 1: the gym (stern half) and the library (bow half), a wall between with a wide doorway.
		var y1 = StoreyFloor( 1 );
		foreach ( var (z0, z1) in new[] { (-inner, -1.6f), (1.6f, inner) } )
			kit.Box( "panel", new Vector3( -1f, y1 + StoreyWall * 0.5f, (z0 + z1) * 0.5f ), new Vector3( 0.15f, StoreyWall, z1 - z0 ) );
		kit.Box( "panel", new Vector3( -1f, y1 + 2.7f + (StoreyWall - 2.7f) * 0.5f, 0f ), new Vector3( 0.15f, StoreyWall - 2.7f, 3.2f ) );
		// Rowing machines, exercise bikes, a mechanical horse, a weights rack, a punching bag, mats.
		foreach ( var x in new[] { -21f, -17f, -13f, -9f } )
		{
			var at = new Vector3( x, y1, 3.6f );
			kit.Box( "iron", at + new Vector3( 0f, 0.12f, 0f ), new Vector3( 2.1f, 0.15f, 0.3f ) );
			kit.Box( "leather", at + new Vector3( R( -0.5f, 0.3f ), 0.28f, 0f ), new Vector3( 0.4f, 0.12f, 0.4f ), solid: false );
			kit.Cylinder( "steel", at + new Vector3( 0.95f, 0.35f, 0f ), 0.3f, 0.12f, new Basis( Vector3.Right, MathF.PI * 0.5f ), 12 );
			foreach ( var s in new[] { -1f, 1f } ) kit.Cylinder( "dark_wood", at + new Vector3( 0.3f, 0.5f, s * 0.6f ), 0.03f, 1.4f, new Basis( Vector3.Right, s * 1.2f ), 5 );
		}
		foreach ( var x in new[] { -6.5f, -4f } )
		{
			var at = new Vector3( x, y1, -3.6f );
			kit.Box( "iron", at + new Vector3( 0f, 0.45f, 0f ), new Vector3( 1.2f, 0.9f, 0.25f ) );
			kit.Cylinder( "steel", at + new Vector3( 0.5f, 0.45f, 0f ), 0.4f, 0.1f, new Basis( Vector3.Right, MathF.PI * 0.5f ), 14 );
			kit.Box( "leather", at + new Vector3( -0.3f, 1f, 0f ), new Vector3( 0.4f, 0.1f, 0.3f ), solid: false );
			kit.Cylinder( "steel", at + new Vector3( 0.45f, 1.1f, 0f ), 0.03f, 0.7f, new Basis( Vector3.Right, MathF.PI * 0.5f ), 5 );
		}
		var horse = new Vector3( -22.5f, y1, -1.2f );
		kit.Box( "iron", horse + new Vector3( 0f, 0.4f, 0f ), new Vector3( 0.5f, 0.8f, 0.5f ) );
		kit.Box( "leather", horse + new Vector3( 0f, 1.05f, 0f ), new Vector3( 1.4f, 0.5f, 0.45f ), solid: false );
		kit.Box( "leather", horse + new Vector3( 0.75f, 1.4f, 0f ), new Vector3( 0.3f, 0.6f, 0.3f ), new Basis( Vector3.Back, -0.4f ), solid: false );
		kit.Box( "leather", horse + new Vector3( 1f, 1.7f, 0f ), new Vector3( 0.5f, 0.25f, 0.25f ), solid: false );
		kit.Box( "iron", new Vector3( -2.5f, y1 + 0.5f, 4.6f ), new Vector3( 2.4f, 1f, 0.5f ) );
		for ( var i = 0; i < 6; i++ ) kit.Cylinder( "iron", new Vector3( -3.5f + i * 0.4f, y1 + 1.15f, 4.6f ), 0.12f, 0.3f, new Basis( Vector3.Right, MathF.PI * 0.5f ), 10 );
		kit.Cylinder( "iron", new Vector3( -7f, y1 + StoreyWall - 0.4f, 1.5f ), 0.02f, 0.8f, sides: 4 );
		kit.Cylinder( "leather", new Vector3( -7f, y1 + 1.8f, 1.5f ), 0.3f, 1.2f, sides: 12 );
		foreach ( var x in new[] { -19f, -11f } ) kit.Box( "book_blue", new Vector3( x, y1 + 0.02f, 1f ), new Vector3( 3f, 0.04f, 1.6f ), solid: false );
		kit.Box( "glow_warm", new Vector3( -12f, y1 + StoreyWall - 0.05f, 1f ), new Vector3( 8f, 0.06f, 0.3f ), solid: false );
		// The library: shelves of books down the low side and at the bow end, reading tables, a globe, books on the floor.
		string[] books = { "hull_red", "book_green", "book_blue", "buff", "leather", "panel" };
		void Shelf( Vector3 at, float yaw )
		{
			var turn = new Basis( Vector3.Up, yaw );
			kit.Box( "dark_wood", at + new Vector3( 0f, 1.3f, 0f ), new Vector3( 2f, 2.6f, 0.5f ), turn );
			for ( var row = 0; row < 4; row++ )
				for ( var b = 0; b < 5; b++ )
					kit.Box( books[random.Next( books.Length )], at + turn * new Vector3( -0.8f + b * 0.4f, 0.4f + row * 0.6f, 0.26f ), new Vector3( 0.36f, R( 0.32f, 0.45f ), 0.04f ), turn, solid: false );
		}
		for ( var x = 0.5f; x < hx1 - 1f; x += 2.2f ) Shelf( new Vector3( x, y1, inner - 0.3f ), MathF.PI );
		foreach ( var z in new[] { -2f, 2.6f } ) Shelf( new Vector3( hx1 - 0.45f, y1, z ), -MathF.PI * 0.5f );
		// The shelves are fixed to the walls; the reading tables, their stools and the globe slid down against them.
		var library = new Slide( inner );
		library.Stop( new Vector3( (0.5f + hx1) * 0.5f - 0.5f, y1, inner - 0.3f ), (hx1 - 0.5f) * 0.5f, 0.27f );
		foreach ( var z in new[] { -2f, 2.6f } ) library.Stop( new Vector3( hx1 - 0.45f, y1, z ), 0.27f, 1f );
		foreach ( var x in new[] { 3f, 9.5f, 15.5f } )
		{
			var tableYaw = R( -0.5f, 0.5f );
			library.Add( new Vector3( x, y1, 2.2f ), 1.8f, 1f, tableYaw, at =>
			{
				Table( at, new Vector3( 1.8f, 0.78f, 1f ), yaw: tableYaw );
				kit.Box( "glow_warm", at + new Vector3( R( -0.3f, 0.3f ), 0.9f, 0f ), new Vector3( 0.15f, 0.2f, 0.15f ), solid: false );
			} );
			foreach ( var s in new[] { -1f, 1f } )
			{
				var yaw = new Basis( Vector3.Up, R( -0.4f, 0.4f ) );
				library.Add( new Vector3( x + s * 0.5f, y1, 1.35f ), 0.3f, 0.3f, at => kit.Box( "leather", at + new Vector3( 0f, 0.25f, 0f ), new Vector3( 0.5f, 0.5f, 0.5f ), yaw ) );
			}
		}
		library.Add( new Vector3( 19.2f, y1, 0.4f ), 0.42f, 0.42f, at =>
		{
			kit.Cylinder( "brass", at + new Vector3( 0f, 0.45f, 0f ), 0.06f, 0.9f, sides: 6 );
			kit.Sphere( "buff", at + new Vector3( 0f, 1.2f, 0f ), 0.4f, 12 );
		} );
		library.Settle();
		for ( var i = 0; i < 25; i++ )
			kit.Box( books[random.Next( books.Length )], new Vector3( R( 0f, hx1 - 1.5f ), y1 + 0.04f, R( 3.2f, 4.6f ) ), new Vector3( 0.36f, 0.06f, 0.26f ), new Basis( Vector3.Up, R( 0f, 3f ) ), solid: false );

		// Storey 2: officers' cabins (stern half, either side of a hallway) and the smoking room (bow half).
		var y2 = StoreyFloor( 2 );
		foreach ( var (z0, z1) in new[] { (-inner, -1.6f), (1.6f, inner) } )
			kit.Box( "panel", new Vector3( -4f, y2 + StoreyWall * 0.5f, (z0 + z1) * 0.5f ), new Vector3( 0.15f, StoreyWall, z1 - z0 ) );
		kit.Box( "panel", new Vector3( -4f, y2 + 2.7f + (StoreyWall - 2.7f) * 0.5f, 0f ), new Vector3( 0.15f, StoreyWall - 2.7f, 3.2f ) );
		for ( var x = hx0; x < -4.1f; x += 5f )
			foreach ( var s in new[] { -1f, 1f } )
			{
				const float half = 1.3f;
				var w = MathF.Min( 5f, -4f - x );
				// The hallway wall with a door, the wall to the next cabin, a bunk, a desk, a chair.
				var piece = (w - 1.3f) * 0.5f;
				kit.Box( "panel", new Vector3( x + piece * 0.5f, y2 + StoreyWall * 0.5f, s * half ), new Vector3( piece, StoreyWall, 0.15f ) );
				kit.Box( "panel", new Vector3( x + w - piece * 0.5f, y2 + StoreyWall * 0.5f, s * half ), new Vector3( piece, StoreyWall, 0.15f ) );
				kit.Box( "panel", new Vector3( x + w * 0.5f, y2 + 2.5f + (StoreyWall - 2.5f) * 0.5f, s * half ), new Vector3( 1.3f, StoreyWall - 2.5f, 0.15f ) );
				if ( x > hx0 + 0.1f ) kit.Box( "panel", new Vector3( x, y2 + StoreyWall * 0.5f, s * (half + inner) * 0.5f ), new Vector3( 0.15f, StoreyWall, inner - half ) );
				var cx = x + w * 0.5f;
				kit.Box( "dark_wood", new Vector3( cx + 0.6f, y2 + 0.3f, s * (inner - 0.6f) ), new Vector3( 2f, 0.6f, 1f ) );
				kit.Box( "bedding", new Vector3( cx + 0.6f, y2 + 0.65f, s * (inner - 0.6f) ), new Vector3( 1.9f, 0.12f, 0.95f ), solid: false );
				// The desk slid to the cabin's low side: the hull on the low side, the hallway wall on the high side.
				var desk = new Vector3( cx - 1.4f, y2, s > 0f ? inner - 0.33f : -half - 0.4f );
				Table( desk, new Vector3( 1.1f, 0.78f, 0.6f ) );
				kit.Box( "china", new Vector3( desk.X + R( -0.6f, 0.6f ), y2 + 0.02f, desk.Z - R( 0.4f, 0.9f ) ), new Vector3( 0.3f, 0.02f, 0.4f ), new Basis( Vector3.Up, R( -0.5f, 0.5f ) ), solid: false );
			}
		kit.Box( "carpet", new Vector3( (hx0 - 4f) * 0.5f, y2 + 0.02f, 0f ), new Vector3( -4f - hx0, 0.03f, 2.2f ), solid: false );
		// The smoking room: leather armchairs round card tables, a fireplace at the bow end, paintings on the low side.
		// The card tables and armchairs slid down the heel into a heap on the low side; the fireplace is built in.
		var smoking = new Slide( inner );
		smoking.Stop( new Vector3( hx1 - 0.45f, y2, 3f ), 0.4f, 1.15f );
		foreach ( var table in new[] { new Vector3( 1.5f, y2, 2.4f ), new Vector3( 8.5f, y2, 2.4f ), new Vector3( 14.5f, y2, 2.6f ) } )
		{
			smoking.Add( table, 0.62f, 0.62f, at =>
			{
				kit.Cylinder( "book_green", at + new Vector3( 0f, 0.74f, 0f ), 0.6f, 0.06f, sides: 14 );
				kit.Cylinder( "dark_wood", at + new Vector3( 0f, 0.36f, 0f ), 0.08f, 0.72f, sides: 6 );
				kit.Solid( new Transform3D( Basis.Identity, at + new Vector3( 0f, 0.38f, 0f ) ), new Vector3( 1.1f, 0.76f, 1.1f ) );
				// The cards slid off and lie on the floor below it.
				for ( var i = 0; i < 5; i++ ) kit.Box( "china", at + new Vector3( R( -0.6f, 0.6f ), 0.02f, R( 0.65f, 1.1f ) ), new Vector3( 0.09f, 0.01f, 0.13f ), new Basis( Vector3.Up, R( 0f, 3f ) ), solid: false );
			} );
			for ( var i = 0; i < 4; i++ )
			{
				var a = i / 4f * MathF.Tau + 0.4f;
				var turn = new Basis( Vector3.Up, -a - MathF.PI * 0.5f + R( -0.5f, 0.5f ) );
				smoking.Add( table + new Vector3( MathF.Cos( a ) * 1.15f, 0f, MathF.Sin( a ) * 1.15f * 0.8f ), 0.45f, 0.45f, chair =>
				{
					kit.Box( "leather", chair + new Vector3( 0f, 0.25f, 0f ), new Vector3( 0.7f, 0.5f, 0.7f ), turn );
					kit.Box( "leather", chair + turn * new Vector3( 0f, 0.7f, -0.3f ), new Vector3( 0.7f, 0.5f, 0.15f ), turn, solid: false );
				} );
			}
		}
		smoking.Settle();
		var fire = new Vector3( hx1 - 0.45f, y2, 3f );
		kit.Box( "white", fire + new Vector3( 0f, 0.8f, 0f ), new Vector3( 0.6f, 1.6f, 2f ) );
		kit.Box( "glow_orange", fire + new Vector3( -0.31f, 0.45f, 0f ), new Vector3( 0.02f, 0.6f, 0.9f ), solid: false );
		kit.Box( "white", fire + new Vector3( -0.1f, 1.65f, 0f ), new Vector3( 0.8f, 0.1f, 2.3f ), solid: false );
		foreach ( var x in new[] { 1f, 7.5f, 14f } )
		{
			kit.Box( "brass", new Vector3( x, y2 + 1.9f, inner - 0.05f ), new Vector3( 1.8f, 1.2f, 0.06f ), solid: false );
			kit.Box( books[random.Next( books.Length )], new Vector3( x, y2 + 1.9f, inner - 0.09f ), new Vector3( 1.6f, 1f, 0.03f ), solid: false );
		}

		// The roof (the boat deck): lifeboats in davits along both sides between the funnels.
		var roof = DeckMain + Slab * 0.5f + HouseWalls + 0.3f;
		foreach ( var x in new[] { -21f, -11.5f, -0.5f, 10.5f } )
			foreach ( var s in new[] { -1f, 1f } )
			{
				var boat = new Vector3( x, roof + 0.9f, s * 4.2f );
				kit.Box( "white", boat, new Vector3( 3.6f, 0.7f, 1.2f ) );
				kit.Box( "dark_wood", boat + new Vector3( 0f, 0.3f, 0f ), new Vector3( 3.3f, 0.12f, 1f ), solid: false );
				kit.Cylinder( "white", boat + new Vector3( 1.8f, 0f, 0f ), 0.6f, 0.7f, sides: 10 );
				kit.Cylinder( "white", boat + new Vector3( -1.8f, 0f, 0f ), 0.6f, 0.7f, sides: 10 );
				foreach ( var dx in new[] { -1.6f, 1.6f } )
				{
					kit.Cylinder( "iron", new Vector3( x + dx, roof + 1f, s * 5.2f ), 0.06f, 2f, sides: 6 );
					kit.Cylinder( "iron", new Vector3( x + dx, roof + 2f, s * 4.7f ), 0.06f, 1.1f, new Basis( Vector3.Right, s * 1.2f ), 6 );
				}
				kit.Box( "iron", boat + new Vector3( 0f, -0.6f, 0f ), new Vector3( 3f, 0.5f, 0.3f ), solid: false );
			}
	}

	// ---- The bow (issue #72): crew quarters and the chain locker on deck B, the crew's mess on deck A ----

	static void Bow( Kit kit, Random random )
	{
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		var fb = FloorB + Slab * 0.5f;
		// Two-tier bunks along both sides, a locker at each end, kit bags dropped about.
		for ( var x = 38f; x < 43f; x += 2.5f )
			foreach ( var s in new[] { -1f, 1f } )
			{
				var z = s * (HalfBeam( x + 1.2f ) - Wall - 0.5f);
				foreach ( var y in new[] { 0.45f, 1.6f } )
				{
					kit.Box( "iron", new Vector3( x + 1.2f, fb + y, z ), new Vector3( 2.1f, 0.12f, 0.95f ), solid: y < 1f );
					kit.Box( "bedding", new Vector3( x + 1.2f, fb + y + 0.1f, z ), new Vector3( 2f, 0.1f, 0.88f ), solid: false );
				}
				foreach ( var dx in new[] { 0.15f, 2.25f } ) kit.Cylinder( "iron", new Vector3( x + dx, fb + 1f, z ), 0.04f, 2f, sides: 6 );
				if ( random.NextDouble() < 0.5 ) kit.Box( "rust", new Vector3( x + R( 0.4f, 2f ), fb + 0.2f, z - s * R( 0.8f, 1.4f ) ), new Vector3( 0.6f, 0.4f, 0.4f ), new Basis( Vector3.Up, R( 0f, 3f ) ), solid: false );
			}
		kit.Box( "glow_blue", new Vector3( 40.5f, FloorA - Slab * 0.5f - 0.05f, 0f ), new Vector3( 2f, 0.06f, 0.3f ), solid: false );
		// The chain locker at the very bow: heaps of anchor chain and the chain running up out of them.
		var heap = new Vector3( 44.6f, fb, 0f );
		for ( var i = 0; i < 40; i++ )
		{
			var a = R( 0f, MathF.Tau );
			var r = R( 0f, 1.1f );
			var y = R( 0.1f, 0.9f ) * (1f - r / 1.3f);
			kit.Cylinder( "iron", heap + new Vector3( MathF.Cos( a ) * r, y, MathF.Sin( a ) * r ), 0.16f, 0.08f, new Basis( Vector3.Right, R( 0f, 3f ) ) * new Basis( Vector3.Up, a ), 8, 0.16f );
		}
		kit.Solid( new Transform3D( Basis.Identity, heap + new Vector3( 0f, 0.35f, 0f ) ), new Vector3( 2f, 0.7f, 2f ) );
		for ( var y = 1f; y < FloorA - fb; y += 0.35f )
			kit.Cylinder( "iron", heap + new Vector3( 0.2f, y, 0f ), 0.14f, 0.3f, new Basis( Vector3.Up, y * 3f ) * new Basis( Vector3.Right, MathF.PI * 0.5f ), 8 );

		// The crew's mess on deck A: long tables along both sides with benches, mugs and plates, a stove at the end.
		var fa = FloorA + Slab * 0.5f;
		foreach ( var s in new[] { -1f, 1f } )
		{
			var z = s * (HalfBeam( 41f ) - Wall - 1.4f);
			kit.Box( "dark_wood", new Vector3( 40.5f, fa + 0.74f, z ), new Vector3( 3.6f, 0.08f, 0.9f ), solid: false );
			kit.Solid( new Transform3D( Basis.Identity, new Vector3( 40.5f, fa + 0.39f, z ) ), new Vector3( 3.6f, 0.78f, 0.9f ) );
			foreach ( var dx in new[] { -1.6f, 1.6f } ) kit.Box( "dark_wood", new Vector3( 40.5f + dx, fa + 0.36f, z ), new Vector3( 0.1f, 0.72f, 0.7f ), solid: false );
			foreach ( var dz in new[] { -0.8f, 0.8f } )
				kit.Box( "dark_wood", new Vector3( 40.5f, fa + 0.22f, z + dz ), new Vector3( 3.4f, 0.44f, 0.3f ) );
			for ( var i = 0; i < 5; i++ )
				kit.Cylinder( random.NextDouble() < 0.5 ? "china" : "steel", new Vector3( 39f + i * 0.75f, fa + 0.82f, z + R( -0.3f, 0.3f ) ), 0.09f, 0.14f, sides: 8 );
		}
		kit.Box( "iron", new Vector3( 44.3f, fa + 0.5f, 0f ), new Vector3( 1f, 1f, 1.2f ) );
		kit.Box( "glow_orange", new Vector3( 43.78f, fa + 0.4f, 0f ), new Vector3( 0.04f, 0.3f, 0.5f ), solid: false );
		kit.Box( "glow_blue", new Vector3( 41f, DeckMain - Slab * 0.5f - 0.05f, 0f ), new Vector3( 2f, 0.06f, 0.3f ), solid: false );
	}

	// ---- The bridge (issue #72): a wheelhouse on the main deck ahead of the deckhouse ----

	static void Bridge( Kit kit )
	{
		var deck = DeckMain + Slab * 0.5f;
		const float x0 = 23.5f, x1 = 29f, hz = 5f, hh = 3f;
		// The front: a wall to the sill, then a row of windows (mostly broken), then the roof's lip.
		kit.Box( "white", new Vector3( x1, deck + 0.5f, 0f ), new Vector3( 0.25f, 1f, 2f * hz ) );
		kit.Box( "white", new Vector3( x1, deck + hh - 0.3f, 0f ), new Vector3( 0.25f, 0.6f, 2f * hz ) );
		for ( var z = -hz + 1f; z < hz; z += 2f )
		{
			kit.Box( "white", new Vector3( x1, deck + 1.7f, z - 1f ), new Vector3( 0.25f, 1.4f, 0.3f ) );
			if ( MathF.Abs( z ) > 2f ) kit.Box( "glass", new Vector3( x1, deck + 1.7f, z ), new Vector3( 0.05f, 1.4f, 1.7f ), solid: false );
		}
		kit.Solid( new Transform3D( Basis.Identity, new Vector3( x1, deck + 1.7f, 0f ) ), new Vector3( 0.25f, 1.4f, 2f * hz ) );
		// The sides with a doorway each, the back with one in the middle.
		foreach ( var s in new[] { -1f, 1f } )
		{
			kit.Box( "white", new Vector3( (x0 + 25f) * 0.5f, deck + hh * 0.5f, s * hz ), new Vector3( 25f - x0, hh, 0.25f ) );
			kit.Box( "white", new Vector3( (26.5f + x1) * 0.5f, deck + hh * 0.5f, s * hz ), new Vector3( x1 - 26.5f, hh, 0.25f ) );
			kit.Box( "white", new Vector3( 25.75f, deck + 2.4f + (hh - 2.4f) * 0.5f, s * hz ), new Vector3( 1.5f, hh - 2.4f, 0.25f ) );
			kit.Box( "white", new Vector3( x0, deck + hh * 0.5f, s * (hz + 1.2f) * 0.5f ), new Vector3( 0.25f, hh, hz - 1.2f ) );
		}
		kit.Box( "white", new Vector3( x0, deck + 2.4f + (hh - 2.4f) * 0.5f, 0f ), new Vector3( 0.25f, hh - 2.4f, 2.4f ) );
		kit.Box( "white", new Vector3( (x0 + x1) * 0.5f, deck + hh + 0.15f, 0f ), new Vector3( x1 - x0 + 0.5f, 0.3f, 2f * hz + 0.5f ) );
		// The wheel on its stand, the engine telegraph, the chart table, the compass.
		var wheel = new Vector3( 27.5f, deck, 0f );
		kit.Box( "helm_wood", wheel + new Vector3( 0f, 0.55f, 0f ), new Vector3( 0.4f, 1.1f, 0.4f ) );
		var face = new Basis( Vector3.Back, MathF.PI * 0.5f );
		// A ship's wheel (12/6: it was a solid disc and read as a blob): an open rim of short segments, a hub, and eight
		// spokes running out past the rim into handles.
		var hub = wheel + new Vector3( -0.3f, 1.3f, 0f );
		const float rim = 0.48f;
		for ( var i = 0; i < 20; i++ )
		{
			var a = (i + 0.5f) / 20f * MathF.Tau;
			kit.Cylinder( "helm_wood", hub + new Vector3( 0f, MathF.Sin( a ) * rim, MathF.Cos( a ) * rim ), 0.035f, 2f * rim * MathF.Sin( MathF.PI / 20f ) + 0.02f, new Basis( Vector3.Right, -a ), 6 );
		}
		kit.Cylinder( "helm_wood", hub, 0.14f, 0.1f, face, 14 );
		kit.Cylinder( "brass", hub + new Vector3( -0.04f, 0f, 0f ), 0.08f, 0.12f, face, 10 );
		for ( var i = 0; i < 8; i++ )
		{
			var a = i / 8f * MathF.Tau;
			var along = new Basis( Vector3.Right, -a + MathF.PI * 0.5f );
			var dir = new Vector3( 0f, MathF.Sin( a ), MathF.Cos( a ) );
			kit.Cylinder( "helm_wood", hub + dir * (rim * 0.5f + 0.05f), 0.022f, rim - 0.06f, along, 6 );
			kit.Cylinder( "helm_wood", hub + dir * (rim + 0.13f), 0.032f, 0.22f, along, 6, topRadius: 0.024f );
		}
		kit.Cylinder( "brass", new Vector3( 27.8f, deck + 0.55f, 2f ), 0.12f, 1.1f, sides: 10 );
		kit.Cylinder( "brass", new Vector3( 27.8f, deck + 1.25f, 2f ), 0.3f, 0.2f, new Basis( Vector3.Back, MathF.PI * 0.5f ), 16 );
		kit.Solid( new Transform3D( Basis.Identity, new Vector3( 27.8f, deck + 0.7f, 2f ) ), new Vector3( 0.5f, 1.4f, 0.5f ) );
		kit.Box( "dark_wood", new Vector3( 25.2f, deck + 0.85f, -3.6f ), new Vector3( 2f, 0.1f, 1.2f ) );
		kit.Box( "cloth", new Vector3( 25.2f, deck + 0.91f, -3.6f ), new Vector3( 1.4f, 0.02f, 0.9f ), solid: false );
		kit.Solid( new Transform3D( Basis.Identity, new Vector3( 25.2f, deck + 0.45f, -3.6f ) ), new Vector3( 2f, 0.9f, 1.2f ) );
		kit.Cylinder( "brass", new Vector3( 26.2f, deck + 0.6f, -2f ), 0.2f, 1.2f, sides: 10 );
		kit.Sphere( "glass", new Vector3( 26.2f, deck + 1.3f, -2f ), 0.25f, 10 );
	}

	/// <summary>
	/// Way-finding (issue #72): signs at the turns, each in its section's colour, saying what is that way. Double-sided,
	/// unshaded, so they read in the dark.
	/// </summary>
	static void Signs()
	{
		void Sign( string text, Vector3 at, float yaw, Color colour )
		{
			var label = new Label3D
			{
				Text = text, FontSize = 72, PixelSize = 0.006f, Modulate = colour, OutlineSize = 14, OutlineModulate = new Color( 0f, 0f, 0f, 0.85f ),
			};
			Root.AddChild( label );
			label.Transform = new Transform3D( new Basis( Vector3.Up, yaw ), at );
		}
		var fb = FloorB + Slab * 0.5f;
		var fa = FloorA + Slab * 0.5f;
		var warm = new Color( 1f, 0.85f, 0.55f );
		var blue = new Color( 0.55f, 0.75f, 1f );
		var orange = new Color( 1f, 0.6f, 0.3f );
		var teal = new Color( 0.4f, 1f, 0.9f );
		// In the hallway by the breach, on the high side's wall: stern one way, bow the other.
		Sign( "< ENGINE ROOM, CARGO HOLD", new Vector3( -3.5f, fb + 2.2f, -1.2f ), 0f, orange );
		Sign( "CREW, DINING SALOON >", new Vector3( 3.5f, fb + 2.2f, -1.2f ), 0f, blue );
		// The hallway's ends.
		Sign( "STAIRS UP: DINING SALOON\nAHEAD: CREW QUARTERS, POOL", new Vector3( 25.6f, fb + 3.2f, 0f ), -MathF.PI * 0.5f, blue );
		Sign( "DOWN: SWIMMING POOL, BAGGAGE ROOM", new Vector3( BowStairTop - 7.6f, fb + 2.2f, BowStairZ ), MathF.PI * 0.5f, teal );
		Sign( "ENGINE ROOM, CARGO HOLD\nDOWN THE STAIRS AT THE STERN", new Vector3( -33.6f, fb + 3.2f, 0f ), -MathF.PI * 0.5f, orange );
		Sign( "DOWN: ENGINE ROOM", new Vector3( -37.8f, fb + 2.2f, SternStairZ ), MathF.PI * 0.5f, orange );
		// The way into the hold, from the engine room.
		Sign( "CARGO HOLD", new Vector3( EngineEnd - 0.2f, FloorHold + Slab * 0.5f + 2.75f, 0f ), -MathF.PI * 0.5f, teal );
		// Deck A: the crew's mess at the bow, the way up at the kitchen's back.
		Sign( "CREW MESS", new Vector3( 37.6f, fa + 3.4f, 0f ), -MathF.PI * 0.5f, blue );
		Sign( "UP: MAIN DECK, LOUNGE, BRIDGE", new Vector3( -25.6f, fa + 3.2f, 0f ), MathF.PI * 0.5f, warm );
		// The deckhouse's stairs.
		Sign( "UP: GYM, LIBRARY", new Vector3( -9f, StoreyFloor( 0 ) + 2.9f, -3.6f ), -MathF.PI * 0.5f, warm );
		Sign( "UP: SMOKING ROOM, OFFICERS", new Vector3( 5.7f, StoreyFloor( 1 ) + 2.9f, -3.6f ), -MathF.PI * 0.5f, warm );
	}

	// ---- Topside: deckhouse, funnels, masts, railings ----

	static void Topside( Kit kit, Random random, Func<float, float, float> R )
	{
		const float hx0 = HouseX0, hx1 = HouseX1, hz = HouseZ, hh = StoreyWall;
		// The white deckhouse, three storeys: walls with windows (some broken), doorways on the main deck, floors
		// between (with the stairs' holes, `House`), a flat roof.
		for ( var storey = 0; storey < Storeys; storey++ )
		{
		var deck = StoreyFloor( storey );
		foreach ( var s in new[] { -1f, 1f } )
			for ( var x = hx0; x < hx1 - 0.1f; x += 3f )
			{
				var door = storey == 0 && ((int)((x - hx0) / 3f)) % 4 == 1;
				if ( door )
				{
					kit.Box( "white", new Vector3( x + 0.4f, deck + hh * 0.5f, s * hz ), new Vector3( 0.8f, hh, 0.25f ) );
					kit.Box( "white", new Vector3( x + 2.6f, deck + hh * 0.5f, s * hz ), new Vector3( 0.8f, hh, 0.25f ) );
					kit.Box( "white", new Vector3( x + 1.5f, deck + 2.5f + (hh - 2.5f) * 0.5f, s * hz ), new Vector3( 1.4f, hh - 2.5f, 0.25f ) );
					continue;
				}
				kit.Box( "white", new Vector3( x + 1.5f, deck + 0.5f, s * hz ), new Vector3( 3f, 1f, 0.25f ) );
				kit.Box( "white", new Vector3( x + 1.5f, deck + 2.9f, s * hz ), new Vector3( 3f, 1f, 0.25f ) );
				kit.Box( "white", new Vector3( x + 0.3f, deck + 1.7f, s * hz ), new Vector3( 0.6f, 1.4f, 0.25f ) );
				if ( random.NextDouble() < 0.6 ) kit.Box( "glass", new Vector3( x + 1.8f, deck + 1.7f, s * hz ), new Vector3( 2.4f, 1.4f, 0.05f ) );
			}
		foreach ( var x in new[] { hx0, hx1 } )
		{
			kit.Box( "white", new Vector3( x, deck + hh * 0.5f, -3.5f ), new Vector3( 0.25f, hh, 4f ) );
			kit.Box( "white", new Vector3( x, deck + hh * 0.5f, 3.5f ), new Vector3( 0.25f, hh, 4f ) );
			if ( storey == 0 ) kit.Box( "white", new Vector3( x, deck + 2.6f + (hh - 2.6f) * 0.5f, 0f ), new Vector3( 0.25f, hh - 2.6f, 3f ) );
			else
			{
				kit.Box( "white", new Vector3( x, deck + 0.5f, 0f ), new Vector3( 0.25f, 1f, 3f ) );
				kit.Box( "white", new Vector3( x, deck + 2.9f, 0f ), new Vector3( 0.25f, 1f, 3f ) );
				kit.Box( "glass", new Vector3( x, deck + 1.7f, 0f ), new Vector3( 0.05f, 1.4f, 3f ) );
			}
		}
		}
		var deckMain = DeckMain + Slab * 0.5f;
		kit.Box( "white", new Vector3( (hx0 + hx1) * 0.5f, deckMain + HouseWalls + 0.15f, 0f ), new Vector3( hx1 - hx0 + 0.5f, 0.3f, 2f * hz + 0.5f ) );
		// Four buff funnels with black tops, raked back, on the roof.
		var roof = deckMain + HouseWalls + 0.3f;
		var rake = new Basis( Vector3.Back, MathX.Rad( 7f ) );
		foreach ( var x in new[] { 16f, 5f, -6f, -17f } )
		{
			var baseAt = new Vector3( x, roof, 0f );
			kit.Add( "buff", new CylinderMesh { TopRadius = 1.6f, BottomRadius = 1.7f, Height = 8f, RadialSegments = 18 }, new Transform3D( rake, baseAt + rake * new Vector3( 0f, 4f, 0f ) ) );
			kit.Add( "hull_black", new CylinderMesh { TopRadius = 1.62f, BottomRadius = 1.62f, Height = 1.8f, RadialSegments = 18 }, new Transform3D( rake, baseAt + rake * new Vector3( 0f, 8.9f, 0f ) ) );
			kit.Solid( new Transform3D( rake, baseAt + rake * new Vector3( 0f, 4.9f, 0f ) ), new Vector3( 3f, 9.8f, 3f ) );
		}
		// Masts fore and aft.
		var deck0 = deckMain;
		kit.Cylinder( "iron", new Vector3( 40f, deck0 + 9f, 0f ), 0.22f, 18f, rake, 8 );
		kit.Cylinder( "iron", new Vector3( -44f, deck0 + 8f, 0f ), 0.2f, 16f, rake, 8 );
		// Railings along the deck edges (the rail is solid: it catches you on the low side).
		const float seg = 2.5f;
		for ( var x = -HalfLength + 2f; x < HalfLength - 2f; x += seg )
			foreach ( var s in new[] { -1f, 1f } )
			{
				var z = s * (HalfBeam( x ) - 0.25f);
				kit.Cylinder( "white", new Vector3( x, deck0 + 0.5f, z ), 0.04f, 1f, sides: 6 );
				kit.Box( "white", new Vector3( x + seg * 0.5f, deck0 + 1f, (z + s * (HalfBeam( x + seg ) - 0.25f)) * 0.5f ), new Vector3( seg, 0.06f, 0.06f ), solid: false );
				kit.Solid( new Transform3D( Basis.Identity, new Vector3( x + seg * 0.5f, deck0 + 0.55f, (z + s * (HalfBeam( x + seg ) - 0.25f)) * 0.5f ) ), new Vector3( seg, 1.1f, 0.12f ) );
			}
	}

	static void Lights()
	{
		void Light( Vector3 at, Color c, float energy, float range )
		{
			var l = new OmniLight3D { LightColor = c, LightEnergy = energy, OmniRange = range * Scale, ShadowEnabled = false, LightVolumetricFogEnergy = ShipMood.LampHalo };   // a light's reach ignores the node's scale
			Root.AddChild( l );
			l.Position = at;
		}
		var warm = new Color( 1f, 0.8f, 0.5f );
		foreach ( var x in new[] { -2f, 9f, 18.5f } ) Light( new Vector3( x, DeckMain - 2.2f, 0f ), warm, 1.6f, 11f );
		Light( new Vector3( -19f, DeckMain - 1.5f, 0f ), new Color( 0.75f, 0.9f, 1f ), 1.2f, 10f );
		foreach ( var x in new[] { -24f, -6f, 12f } ) Light( new Vector3( x, FloorA - 1.2f, 0f ), new Color( 0.95f, 0.93f, 0.85f ), 0.45f, 10f );   // 1.1 and warm: the narrow cream hallway glowed orange (12/6)
		Light( new Vector3( 4f, FloorA - 1.4f, 0f ), new Color( 0.4f, 1f, 0.45f ), 0.8f, 8f );
		Light( new Vector3( 32f, FloorA, 0f ), warm, 1f, 9f );
		// Issue #72's sections: the engine room orange, the hold teal, the crew blue, the bridge warm.
		var hold = FloorHold + Slab * 0.5f;
		// Bright enough to read the room from its door (the first pass was near black in the shots).
		Light( new Vector3( -40f, hold + 2.4f, 0f ), new Color( 1f, 0.55f, 0.25f ), 3.2f, 11f );
		Light( new Vector3( -31f, hold + 2f, 0f ), new Color( 1f, 0.5f, 0.2f ), 2.6f, 8f );
		Light( new Vector3( -23f, hold + 2.5f, 0f ), new Color( 0.35f, 1f, 0.85f ), 2.6f, 10f );
		Light( new Vector3( -13.5f, hold + 2.5f, 0f ), new Color( 0.35f, 1f, 0.85f ), 2.6f, 10f );
		Light( new Vector3( 40.5f, FloorB + 3f, 0f ), new Color( 0.5f, 0.7f, 1f ), 2.6f, 8f );
		Light( new Vector3( 41f, FloorA + 3f, 0f ), new Color( 0.5f, 0.7f, 1f ), 2.4f, 8f );
		Light( new Vector3( 26.5f, DeckMain + 2.4f, 0f ), warm, 2.2f, 7f );
		Light( new Vector3( -41f, FloorB + 3f, 2f ), new Color( 1f, 0.65f, 0.35f ), 2f, 9f );
		// The deckhouse's storeys and the forward orlop (12/6).
		Light( new Vector3( -3f, StoreyFloor( 0 ) + 2.6f, 0f ), warm, 2.2f, 10f );
		Light( new Vector3( 13f, StoreyFloor( 0 ) + 2.6f, 0f ), warm, 2.2f, 10f );
		Light( new Vector3( -12f, StoreyFloor( 1 ) + 2.6f, 1f ), new Color( 0.9f, 0.95f, 1f ), 2f, 10f );
		Light( new Vector3( 10f, StoreyFloor( 1 ) + 2.6f, 1f ), warm, 2f, 10f );
		Light( new Vector3( -14f, StoreyFloor( 2 ) + 2.6f, 0f ), warm, 1.6f, 9f );
		Light( new Vector3( 10f, StoreyFloor( 2 ) + 2.6f, 1f ), new Color( 1f, 0.7f, 0.4f ), 2f, 10f );
		Light( new Vector3( 15.5f, FloorHold + 2.6f, 0f ), new Color( 0.35f, 1f, 0.9f ), 2.4f, 10f );
		Light( new Vector3( 30f, FloorHold + 2.6f, -2f ), warm, 2f, 8f );
	}

	/// <summary> A point inside the ship (ship space) in the world. </summary>
	public static Vector3 World( Vector3 local ) => Frame * local;

	/// <summary> The way in from the sand (ship space): the breach on the low side, on deck B. Paths in and out go through it (Nav.Path). </summary>
	public static Vector3 Breach => new( 0f, FloorB + 0.6f, 5f );

	// ---- The Deep Diver's wave on the ship stage (12/9, user's ask: fight it outside) ----

	/// <summary> Half the width of the sealed wall across the breach that the Diver's wave knocks out (ship space). </summary>
	public const float BreachHalfWidth = 6.5f;
	/// <summary> How far out from the breach the sand slopes down to the deck (metres). </summary>
	public const float BreachRamp = 7f;
	/// <summary> How far out from the hull's low side the Diver comes down, and its arena's radius round there (metres). </summary>
	public const float ArenaOut = 30f, ArenaRadius = 40f;
	/// <summary> The sand and the unseen wall in the breach (the ship stage), freed when it opens. </summary>
	public static Node3D BreachPlug { get; private set; }
	public static bool BreachOpen { get; private set; }

	/// <summary> Where the Deep Diver lands on the ship stage: on the sand off the breach. </summary>
	public static Vector3 ArenaSpot
	{
		get
		{
			var p = Frame * new Vector3( 0f, 0f, HalfBeam( 0f ) + ArenaOut / Scale );
			return p with { Y = SeaTerrain.HeightAt( p ) };
		}
	}

	/// <summary> The ship and the sand off the breach in the world, for the ship stage's navmesh. </summary>
	public static Aabb StageBounds( float margin )
	{
		var arena = ArenaSpot;
		return WorldBounds( margin ).Merge( new Aabb( arena - new Vector3( ArenaRadius, 10f, ArenaRadius ), new Vector3( ArenaRadius * 2f, 50f, ArenaRadius * 2f ) ) );
	}

	/// <summary> Knocks the sand out of the breach so the players can get out to the Deep Diver: the plug goes (a slam,
	/// sand thrown in), and the navmesh is baked again through the gap. </summary>
	public static void OpenBreach()
	{
		if ( BreachOpen || BreachPlug is null || !GodotObject.IsInstanceValid( BreachPlug ) ) return;
		BreachOpen = true;
		var at = World( Breach + new Vector3( 0f, 1.5f, 3f ) );
		var tree = BreachPlug.GetTree();
		BreachPlug.GetParent()?.RemoveChild( BreachPlug );
		BreachPlug.QueueFree();
		BreachPlug = null;
		Sfx.Play( "hermit_slam", at, 1f );
		if ( tree?.CurrentScene is Node3D level )
		{
			ShockRing.Send( level, at with { Y = SeaTerrain.HeightAt( at ) + 0.1f }, 14f, 12f, 0f, 0f, null, sand: true );
			Nav.Rebake( level );
		}
		GameHud.Announce( "THE HULL IS BREACHED: GET OUT TO THE DEEP DIVER", new Color( 1f, 0.75f, 0.3f ) );
		GD.Print( "[ship] the breach is open" );
	}

	/// <summary> Keeps a point outside the hull (`margin` metres off its sides and ends, flat): the Deep Diver on the sand. </summary>
	public static Vector3 KeepOut( Vector3 world, float margin )
	{
		if ( !Placed ) return world;
		// Measured at the hull's foot (the ship is heeled: a point's height would shift its place across the hull).
		var local = Frame.AffineInverse() * (world with { Y = Frame.Origin.Y });
		var m = margin / Scale;
		if ( MathF.Abs( local.X ) > HalfLength + m ) return world;
		var w = HalfBeam( Math.Clamp( local.X, -HalfLength, HalfLength ) ) + m;
		if ( MathF.Abs( local.Z ) > w ) return world;
		var pushed = local with { Z = local.Z >= 0f ? w : -w };
		var outWorld = Frame * pushed;
		return world with { X = outWorld.X, Z = outWorld.Z };
	}

	/// <summary> Whether a world point is inside the ship: below the main deck in the hull, in the deckhouse or on the bridge. </summary>
	/// <summary> The ship's box in the world (every corner of its ship-space bounds), grown by `margin` metres. </summary>
	public static Aabb WorldBounds( float margin )
	{
		var box = new Aabb( Frame * new Vector3( -HalfLength - 1f, -1f, -10f ), Vector3.Zero );
		foreach ( var x in new[] { -HalfLength - 1f, HalfLength + 1f } )
			foreach ( var y in new[] { -1f, DeckMain + HouseWalls + 8f } )
				foreach ( var z in new[] { -10f, 10f } )
					box = box.Expand( Frame * new Vector3( x, y, z ) );
		return box.Grow( margin );
	}

	public static bool Inside( Vector3 world )
	{
		if ( !Placed ) return false;
		var l = Frame.AffineInverse() * world;
		if ( MathF.Abs( l.X ) > HalfLength || MathF.Abs( l.Z ) > HalfBeam( l.X ) || l.Y < FloorHold - 1f ) return false;
		if ( l.Y < DeckMain ) return true;
		if ( l.X > 23.5f && l.X < 29f && MathF.Abs( l.Z ) < 5f ) return l.Y < DeckMain + 3.2f;   // the bridge
		return l.X > HouseX0 && l.X < HouseX1 && MathF.Abs( l.Z ) < HouseZ && l.Y < DeckMain + HouseWalls;
	}

	/// <summary>
	/// Where walkers come out inside the ship (issue #74): the breach and every deck's rooms, deep down to the engine
	/// room and the hold (the hold only once its doors are open). Not the cabins: some are loot rooms with shut doors.
	/// </summary>
	public static readonly string[] SpawnRooms =
	{
		"breach", "hallway", "dining", "kitchen", "lounge", "gym", "library", "smoking room", "officers",
		"bridge", "mess", "crew", "pool", "baggage", "stern room", "engine room", "hold",
	};

	/// <summary> The spawn spots on the navmesh that are at least `away` from every living player (world, metres). </summary>
	public static List<Vector3> SpawnSpots( Node3D any, float away )
	{
		var spots = new List<Vector3>();
		if ( !Placed ) return spots;
		foreach ( var (name, local) in Rooms )
		{
			if ( Array.IndexOf( SpawnRooms, name ) < 0 ) continue;
			if ( name == "hold" && !ShipKeys.Open ) continue;
			var world = World( local );
			var on = Nav.Closest( any, world );
			if ( on.DistanceTo( world ) > 2.5f ) continue;
			if ( PlayerSurvivor.All.Any( p => p.IsAlive && p.RealPosition.DistanceTo( on ) < away ) ) continue;
			spots.Add( on );
		}
		return spots;
	}

	/// <summary> One named room's spot on the navmesh (world), or null when the ship is not placed or the room is off it. </summary>
	public static Vector3? SpawnSpot( Node3D any, string room )
	{
		if ( !Placed ) return null;
		foreach ( var (name, local) in Rooms )
		{
			if ( name != room ) continue;
			var world = World( local );
			var on = Nav.Closest( any, world );
			return on.DistanceTo( world ) > 2.5f ? null : on;
		}
		return null;
	}

	/// <summary> The ammo station in the dining saloon, against the high side's wall between two tables (ship space, on the floor). </summary>
	public static Vector3 AmmoLocal => new( 2.5f, FloorA + Slab * 0.5f, -7.3f );

	/// <summary> Places worth visiting inside (ship space): the hallway, the dining saloon, the kitchen, the breach. </summary>
	public static readonly (string Name, Vector3 Local)[] Rooms =
	{
		("breach", new Vector3( 0f, FloorB + 0.6f, 5f )),
		("hallway", new Vector3( -10f, FloorB + 0.6f, 0f )),
		("cabin", new Vector3( -6.5f, FloorB + 0.6f, -4f )),
		("dining", new Vector3( 4f, FloorA + 0.6f, 0f )),
		("kitchen", new Vector3( -19f, FloorA + 0.6f, 2.4f )),
		("deck", new Vector3( 30f, DeckMain + 0.6f, 0f )),
		// Issue #72: the bridge on deck, the bow's crew quarters and mess, then down at the stern to the engine room and hold.
		("lounge", new Vector3( 2f, StoreyFloor( 0 ) + 0.42f, 1f )),
		("gym", new Vector3( -14f, StoreyFloor( 1 ) + 0.42f, 1.5f )),
		("library", new Vector3( 10f, StoreyFloor( 1 ) + 0.42f, 0.3f )),
		("smoking room", new Vector3( 10f, StoreyFloor( 2 ) + 0.42f, -0.5f )),
		("officers", new Vector3( -14f, StoreyFloor( 2 ) + 0.42f, 0f )),
		("bridge", new Vector3( 26.5f, DeckMain + 0.6f, 2f )),
		("mess", new Vector3( 40.5f, FloorA + 0.6f, 0f )),
		("crew", new Vector3( 40f, FloorB + 0.6f, 0f )),
		("pool", new Vector3( 15.5f, FloorHold + 0.6f, -0.5f )),
		("baggage", new Vector3( 30f, FloorHold + 0.6f, 0f )),
		("stern room", new Vector3( -41f, FloorB + 0.6f, 2f )),
		("engine room", new Vector3( -37f, FloorHold + 0.6f, 1f )),
		("hold", new Vector3( -17f, FloorHold + 0.6f, 0f )),
	};
}
