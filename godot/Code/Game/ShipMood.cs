using Godot;

/// <summary>
/// The sunken liner's insides, lit room by room (12/6, user's ask: the wreck darker, but the ship far too dark inside
/// and all one colour). Each section of the ship (ship space boxes, <see cref="Zones"/>) gets:
/// a reflection probe set to "interior" with its own ambient colour, so walls and furniture read in the dark instead of
/// going black, and tinted to the room; a fog volume that takes most of the sea's blue murk out (it is what turned every
/// lamp into a big halo and every room the same teal); and a thin haze of the room's own colour for its mood.
/// Built with the ship (<see cref="ShipWreck.Build"/>), so it goes when the ship goes.
/// </summary>
public static class ShipMood
{
	/// <summary> How much of the sea's murk a room takes out (the wreck site's is about 0.02). </summary>
	public const float MurkCut = 0.024f;
	/// <summary> How much the ship's lamps light the haze (1 is Godot's default: big blurry halos that hid the rooms). </summary>
	public const float LampHalo = 0.5f;
	/// <summary> All the rooms' ambient together (the first pass left dark wood and iron near black). </summary>
	public const float AmbientBoost = 2.2f;
	/// <summary> The room's own haze. </summary>
	public const float HazeDensity = 0.005f;
	/// <summary> A soft light in each room's colour, filling it (the ambient alone leaves the dark hull walls black). </summary>
	public const float FillEnergy = 0.38f;

	/// <summary> How much of each room's colour shows (second pass, 12/6: the first was garish, the hallway all orange). </summary>
	public const float Saturation = 0.55f;
	/// <summary> A room's colour pulled toward grey by <see cref="Saturation"/>. </summary>
	public static Color Muted( Color c )
	{
		var grey = c.R * 0.3f + c.G * 0.55f + c.B * 0.15f;
		return new Color( grey, grey, grey ).Lerp( c, Saturation );
	}

	public readonly record struct Zone( string Name, Vector3 Min, Vector3 Max, Color Colour, float Ambient );

	const float B = ShipWreck.FloorB, A = ShipWreck.FloorA, D = ShipWreck.DeckMain, H = ShipWreck.FloorHold;
	const float X0 = ShipWreck.HouseX0, X1 = ShipWreck.HouseX1, HZ = ShipWreck.HouseZ;
	static float S( int k ) => ShipWreck.StoreyFloor( k );

	/// <summary> The ship's sections, stern to bow and bottom to top (ship space), each with its colour and how bright its ambient is. </summary>
	public static Zone[] Zones => new Zone[]
	{
		// The orlop: the engine room's furnace red, the hold's teal, the pool's aqua, the baggage room's dusty violet.
		new( "engine room", new( -48f, H - 1f, -8f ), new( ShipWreck.EngineEnd, B, 8f ), new( 1f, 0.42f, 0.18f ), 0.55f ),
		new( "hold", new( ShipWreck.EngineEnd, H - 1f, -8f ), new( ShipWreck.HoldEnd, B, 8f ), new( 0.3f, 0.95f, 0.8f ), 0.45f ),
		new( "pool", new( ShipWreck.ForeHoldStart, H - 1f, -8f ), new( 24f, B, 8f ), new( 0.75f, 0.85f, 0.8f ), 0.4f ),   // was aqua: with the teal tiles it read as water (12/6)
		new( "baggage", new( 24f, H - 1f, -8f ), new( ShipWreck.ForeHoldEnd, B, 8f ), new( 0.75f, 0.55f, 1f ), 0.45f ),
		// Deck B: the stern room's rust, the hallway and cabins' old sodium amber, the crew's cold blue.
		new( "stern room", new( -48f, B, -8f ), new( -33f, A, 8f ), new( 1f, 0.55f, 0.3f ), 0.45f ),
		new( "hallway", new( -33f, B, -8f ), new( 33f, A, 8f ), new( 0.85f, 0.85f, 0.75f ), 0.18f ),
		new( "crew", new( 33f, B, -8f ), new( 48f, A, 8f ), new( 0.45f, 0.65f, 1f ), 0.8f ),
		// Deck A: the kitchen's sick fluorescent green, the dining saloon's chandelier gold, the mess's dull cream.
		new( "kitchen", new( -48f, A, -8f ), new( -12f, D, 8f ), new( 0.6f, 1f, 0.6f ), 0.8f ),
		new( "dining", new( -12f, A, -8f ), new( 26f, D, 8f ), new( 1f, 0.8f, 0.45f ), 0.6f ),
		new( "mess", new( 26f, A, -8f ), new( 48f, D, 8f ), new( 1f, 0.9f, 0.7f ), 0.75f ),
		// The deckhouse: the lounge's rose, the gym's clinical white-blue, the library's green lamps, the officers'
		// cream, the smoking room's deep red; the bridge's instrument green.
		new( "lounge", new( X0, D, -HZ ), new( X1, S( 1 ), HZ ), new( 1f, 0.6f, 0.55f ), 0.55f ),
		new( "gym", new( X0, S( 1 ), -HZ ), new( -1f, S( 2 ), HZ ), new( 0.75f, 0.9f, 1f ), 0.55f ),
		new( "library", new( -1f, S( 1 ), -HZ ), new( X1, S( 2 ), HZ ), new( 0.65f, 1f, 0.5f ), 0.5f ),
		new( "officers", new( X0, S( 2 ), -HZ ), new( -4f, D + ShipWreck.HouseWalls, HZ ), new( 1f, 0.92f, 0.75f ), 0.7f ),
		new( "smoking room", new( -4f, S( 2 ), -HZ ), new( X1, D + ShipWreck.HouseWalls, HZ ), new( 1f, 0.35f, 0.25f ), 0.8f ),
		new( "bridge", new( 23.5f, D, -5f ), new( 29f, D + 3.2f, 5f ), new( 0.45f, 1f, 0.6f ), 0.5f ),
	};

	/// <summary> The zone a world point is in, if any. </summary>
	public static Zone? At( Vector3 world )
	{
		if ( !ShipWreck.Placed ) return null;
		var l = ShipWreck.Frame.AffineInverse() * world;
		foreach ( var z in Zones )
			if ( l.X >= z.Min.X && l.X < z.Max.X && l.Y >= z.Min.Y && l.Y < z.Max.Y && l.Z >= z.Min.Z && l.Z < z.Max.Z ) return z;
		return null;
	}

	public static int Built { get; private set; }

	public static void Build( Node3D root )
	{
		Built = 0;
		var turn = ShipWreck.Turn;
		var scale = ShipWreck.Scale;
		var cut = new FogMaterial { Density = -MurkCut, Albedo = Colors.White, EdgeFade = 0.05f };
		foreach ( var z in Zones )
		{
			var centre = ShipWreck.World( (z.Min + z.Max) * 0.5f );
			var size = (z.Max - z.Min) * scale;
			var at = new Transform3D( turn, centre );

			var probe = new ReflectionProbe
			{
				Name = $"Mood {z.Name}",
				TopLevel = true,
				Size = size,
				Interior = true,
				AmbientMode = ReflectionProbe.AmbientModeEnum.Color,
				AmbientColor = Muted( z.Colour ),
				AmbientColorEnergy = z.Ambient * AmbientBoost,
				Intensity = 0.35f,
				UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
				BlendDistance = 1.5f,
				MaxDistance = size.Length(),
			};
			root.AddChild( probe );
			probe.GlobalTransform = at;

			var clear = new FogVolume { Name = $"Clear {z.Name}", TopLevel = true, Size = size, Shape = RenderingServer.FogVolumeShape.Box, Material = cut };
			root.AddChild( clear );
			clear.GlobalTransform = at;

			var haze = new FogVolume
			{
				Name = $"Haze {z.Name}", TopLevel = true, Size = size, Shape = RenderingServer.FogVolumeShape.Box,
				Material = new FogMaterial { Density = HazeDensity, Albedo = Muted( z.Colour ), Emission = Muted( z.Colour ) * 0.003f, EdgeFade = 0.1f },
			};
			root.AddChild( haze );
			haze.GlobalTransform = at;
			// The fill: in the middle of the room, reaching its far corners, no shadows and no glow in the haze.
			var fill = new OmniLight3D
			{
				Name = $"Fill {z.Name}", TopLevel = true, LightColor = Muted( z.Colour ), LightEnergy = FillEnergy, OmniRange = size.Length() * 0.55f,
				OmniAttenuation = 0.6f, ShadowEnabled = false, LightVolumetricFogEnergy = 0f, LightSpecular = 0.3f,
			};
			root.AddChild( fill );
			fill.GlobalPosition = centre;
			Built++;
		}
	}
}
