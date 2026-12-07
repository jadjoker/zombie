using Godot;
using System.Text.Json;

/// <summary>
/// Builds a level converted from an s&box scene (Tools/godot/convert_scene.py writes levels/name.json): the sun,
/// ambient light, fog and sky, every box and model with its material and tint, colliders, kelp sway, enemy spawn
/// points, the wave director; then the player and the HUD. Root script of the level scenes.
/// </summary>
public partial class Level : Node3D
{
	[Export] public string LevelName = "water_level";

	public PlayerController Player { get; private set; }
	public static Level Current { get; private set; }

	static readonly Dictionary<string, Material> materials = new();
	readonly Dictionary<string, Node3D> byPath = new();
	static readonly Dictionary<string, PackedScene> models = new();
	static readonly Dictionary<string, ShaderMaterial> nature = new();
	ProceduralMap proceduralMap;
	/// <summary> Where the level's own props, stations and spawn points are (and how wide), for anything placed after. </summary>
	readonly List<(Vector3 Position, float Radius)> taken = new();

	/// <summary> A nature material (nature.gdshader) seen in this level, by its s&box name (bark, leaves...). </summary>
	public static ShaderMaterial NatureMaterial( string name ) => nature.TryGetValue( name, out var m ) ? m : null;

	// Cleared on unload: travelling to the test range kept the old level (and its underwater feel) as current.
	public override void _ExitTree()
	{
		if ( Current == this ) Current = null;
		// The material caches belong to this level: the water level adds a caustics pass to its materials, which
		// would otherwise ride along into the next level under the same names.
		foreach ( var m in materials.Values ) if ( m is BaseMaterial3D b ) b.NextPass = null;
		materials.Clear();
		nature.Clear();
	}

	public override void _Ready()
	{
		Current = this;
		var args = OS.GetCmdlineUserArgs();
		var i = Array.IndexOf( args, "--level" );
		if ( i >= 0 && i + 1 < args.Length ) LevelName = args[i + 1];

		var json = Godot.FileAccess.GetFileAsString( $"res://levels/{LevelName}.json" );
		using var doc = JsonDocument.Parse( json );
		var root = doc.RootElement;
		var settings = root.GetProperty( "settings" );
		BuildEnvironment( settings );

		foreach ( var o in root.GetProperty( "objects" ).EnumerateArray() ) Build( o );
		// The forest builds its procedural world in place of the hand-made arena (before the navmesh).
		proceduralMap?.Build( this, path => byPath.TryGetValue( path, out var n ) && IsInstanceValid( n ) ? n : null );
		var water = LevelName.Contains( "water", StringComparison.OrdinalIgnoreCase );
		// Every load starts on the near side of the teleporter.
		SeaTerrain.Area = 1;
		Caustics.SetStrength( Caustics.DefaultStrength );   // a game over in the Abyss left them off
		AbyssMood.Reset();
		ShipWreck.Clear();
		// The water level's sea floor is rolling terrain (issue #35): built, and the level fitted to it, before the
		// dressing and the navmesh.
		if ( water && !OS.GetCmdlineUserArgs().Contains( "--flat-floor" ) ) { SeaTerrain.Build( this ); SeaTerrain.Fit( this ); }
		// The crashed saucer (issue #75): on level ground, before the dressing (which keeps off it) and the navmesh.
		if ( water && SeaTerrain.Active ) AlienSaucer.Build( this, taken );
		// Sea life and landmarks go in before the navmesh (the anchor and the wreck are solid).
		if ( water ) { SeaDressing.Add( this, taken ); SeaTerrain.Settle( FindChild( "Sea Dressing", false, false ) as Node3D ); }
		// The coral reef round the starting basin and the floating alien plants (issue #35).
		if ( water && SeaTerrain.Active ) AlienReef.Add( this, taken );
		if ( AlienSaucer.Placed && GetNodeOrNull<AlienFloaters>( "Alien Floaters" ) is { } floaters )
			floaters.Resettle( AlienSaucer.Covers );   // no floaters bobbing inside the hull
		if ( water ) DumpingSigns.Place( this, taken );   // the sunken NO DUMPING signs (issue #60)
		// Plants and rocks made solid once they are all in place (so the navmesh goes round them too).
		if ( water ) VegetationColliders.Add( this );
		// Junk piles (issue #61): solid, so before the navmesh.
		if ( water ) JunkPile.Lay( this );
		Nav.Bake( this );
		if ( water ) Caustics.AddTo( this );
		if ( water ) AlienBarrel.Clear();   // none on the first stage
		if ( water && SeaTerrain.Active ) SeaMine.Lay( this );
		if ( water && SeaTerrain.Active ) Atmosphere.Add( this );   // light shafts and far leviathans (the clutter pass)

		var spawn = settings.TryGetProperty( "player_spawn", out var sp ) ? V3( sp ) : Vector3.Zero;
		Player = PlayerFactory.Create( this, spawn + Vector3.Up * 0.05f );
		// The creatures that come apart the most build their piece templates now, a little each frame.
		if ( water )
		{
			GoreSystem.Get( this );
			GibKit.Prewarm( GibRecipes.Crab( new Color( 0.6f, 0.3f, 0.2f ), new Color( 0.9f, 0.8f, 0.6f ), new Color( 0.35f, 1f, 0.28f ) ) );   // every crab and spider shade
			GibKit.Prewarm( GibRecipes.Jelly( new Color( 0.5f, 0.3f, 0.9f ), new Color( 0.9f, 0.9f, 1f ), new Color( 0.35f, 1f, 0.28f ), false ) );   // Bloobers
			GibKit.Prewarm( GibRecipes.Jelly( new Color( 0.5f, 0.3f, 0.9f ), new Color( 0.9f, 0.9f, 1f ), new Color( 0.35f, 1f, 0.28f ), true ) );   // Squiliens
			GibKit.Prewarm( GibRecipes.RockyShark( new Color( 0.35f, 1f, 0.28f ) ) );
			GibKit.Prewarm( MC61.GibsFor );
			GibKit.Prewarm( Kraken.GibsFor );
			ShaderPrep.Run( Player );   // every look compiled behind a loading screen, once a launch
			ShaderWarmup.Run( Player );   // the effects' first-draw stalls happen now, on the dock, not in the first fight
		}   // enemies stand off the scenery (the clutter pass)
		if ( settings.TryGetProperty( "stylize", out var sty ) )
		{
			var ink = sty.GetProperty( "ink" );
			Player.Camera.AddChild( new GlobalStylize
			{
				Style = Enum.Parse<GlobalStylize.Look>( (string)ProjectSettings.GetSetting( "game/look", "" ) is { Length: > 0 } look ? look : GameSettings.Look is { Length: > 0 } mine ? mine : sty.GetProperty( "style" ).GetString() ),
				Strength = sty.GetProperty( "strength" ).GetSingle(),
				Outline = sty.GetProperty( "outline" ).GetSingle(),
				OutlineWidth = sty.GetProperty( "outline_width" ).GetSingle(),
				InkColor = new Color( ink[0].GetSingle(), ink[1].GetSingle(), ink[2].GetSingle() ),
				Bands = sty.GetProperty( "bands" ).GetSingle(),
				PixelSize = sty.GetProperty( "pixel_size" ).GetSingle(),
			} );
		}
		if ( WaveDirector.Current is null ) AddChild( new WaveDirector() );
		// Scripted tests spawn what they need themselves (pass --waves to let the director run as in a real game).
		if ( AutoTest.Requested && !OS.GetCmdlineUserArgs().Contains( "--waves" ) && WaveDirector.Current is { } d ) d.SpawningPaused = true;
		if ( AutoTest.Requested ) AddChild( new AutoTest() );
	}

	static Vector3 V3( JsonElement e ) => new( e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle() );
	static Color Col( JsonElement e ) => new( e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle(), e.GetArrayLength() > 3 ? e[3].GetSingle() : 1f );
	static Quaternion Quat( JsonElement e ) => new Quaternion( e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle(), e[3].GetSingle() ).Normalized();

	void BuildEnvironment( JsonElement s )
	{
		var skyTint = s.TryGetProperty( "sky_tint", out var st ) ? Col( st ) : new Color( 0.5f, 0.6f, 0.7f );
		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Sky,
			Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial { SkyTopColor = skyTint * 0.8f, SkyHorizonColor = skyTint * 1.3f, GroundHorizonColor = skyTint, GroundBottomColor = skyTint * 0.4f, SunAngleMax = 30f } },
			AmbientLightSource = Godot.Environment.AmbientSource.Color,
			AmbientLightColor = s.TryGetProperty( "ambient", out var amb ) ? Col( amb ) : new Color( 0.2f, 0.2f, 0.2f ),
			AmbientLightEnergy = 3f,
			TonemapMode = Godot.Environment.ToneMapper.Agx,
			// A gentle grade: a touch of contrast, colour pulled back a little so it reads less garish.
			AdjustmentEnabled = true,
			AdjustmentContrast = 1.06f,
			AdjustmentSaturation = 0.94f,
			// Bloom only on real highlights (glowing eyes, lamps, the sun on the water).
			GlowEnabled = true,
			GlowIntensity = 0.45f,
			GlowBloom = 0.04f,
			GlowHdrThreshold = 1.0f,
			GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Softlight,
			// Contact shadows in creases and under things, and a little light bounced between surfaces.
			SsaoEnabled = true,
			SsaoRadius = 1.4f,
			SsaoIntensity = 1.8f,
			SsaoPower = 1.4f,
			SsaoDetail = 0.6f,
			SsilEnabled = true,
			SsilRadius = 4f,
			SsilIntensity = 0.7f,
		};
		if ( s.TryGetProperty( "fog", out var fog ) )
		{
			env.FogEnabled = true;
			env.FogMode = Godot.Environment.FogModeEnum.Depth;
			env.FogLightColor = Col( fog.GetProperty( "color" ) );
			env.FogDepthBegin = fog.GetProperty( "start" ).GetSingle();
			env.FogDepthEnd = fog.GetProperty( "end" ).GetSingle();
			env.FogDepthCurve = fog.GetProperty( "falloff" ).GetSingle();
			env.FogDensity = 1f;
			env.FogSkyAffect = 1f;
		}
		var underwater = LevelName.Contains( "water", StringComparison.OrdinalIgnoreCase );
		if ( underwater && s.TryGetProperty( "fog", out var murk ) )
		{
			// Underwater: murk you can see light move through. Volumetric fog lit by the sun (shafts where it
			// is shadowed by rocks and kelp), and a sky that is brighter overhead and fades to dark below.
			var water = Col( murk.GetProperty( "color" ) );
			env.VolumetricFogEnabled = true;
			env.VolumetricFogDensity = 0.02f;
			env.VolumetricFogAlbedo = water.Lightened( 0.25f );
			env.VolumetricFogEmission = water * 0.12f;
			env.VolumetricFogAnisotropy = 0.65f;
			env.VolumetricFogLength = 90f;
			env.VolumetricFogDetailSpread = 1.5f;
			env.VolumetricFogSkyAffect = 0.3f;
			env.Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial
			{
				SkyTopColor = water.Lightened( 0.35f ) * 1.4f, SkyHorizonColor = water, GroundHorizonColor = water * 0.8f, GroundBottomColor = water * 0.25f,
				SunAngleMax = 20f, SkyCurve = 0.25f,
			} };
		}
		AddChild( new WorldEnvironment { Environment = env } );
		GameSettings.ApplyGraphics();   // the light look on a Steam Deck
		if ( s.TryGetProperty( "sun", out var sun ) )
		{
			AddChild( new DirectionalLight3D
			{
				Quaternion = Quat( sun.GetProperty( "rot" ) ),
				LightColor = Col( sun.GetProperty( "color" ) ),
				ShadowEnabled = sun.GetProperty( "shadows" ).GetBoolean(),
				DirectionalShadowMaxDistance = 60f,
				// Softer shadow edges, and the sun lights the volumetric fog (the shafts underwater).
				ShadowBlur = 1.5f,
				LightAngularDistance = 1.2f,
				LightVolumetricFogEnergy = 2.5f,
			} );
		}
	}

	void Build( JsonElement o )
	{
		var node = new Node3D { Name = o.GetProperty( "name" ).GetString() };
		// Godot renames siblings that share a name (a dozen "Kelp" become @Node3D@...): keep the kind to find them by.
		node.SetMeta( "kind", o.GetProperty( "name" ).GetString() );
		var parentPath = o.TryGetProperty( "parent", out var pp ) ? pp.GetString() : "";
		( byPath.TryGetValue( parentPath, out var parent ) ? parent : this ).AddChild( node );
		byPath[o.GetProperty( "path" ).GetString()] = node;
		node.Transform = new Transform3D( new Basis( Quat( o.GetProperty( "rot" ) ) ) * Basis.FromScale( V3( o.GetProperty( "scale" ) ) ), V3( o.GetProperty( "pos" ) ) );

		// Anything standing on the floor claims its spot (not the floor and walls themselves).
		var scale = V3( o.GetProperty( "scale" ) );
		var footprint = MathF.Max( MathF.Abs( scale.X ), MathF.Abs( scale.Z ) );
		if ( footprint < 15f && (o.TryGetProperty( "model", out _ ) || o.TryGetProperty( "collider", out _ ) || o.TryGetProperty( "buy_station", out _ ) || o.TryGetProperty( "spawn_point", out _ )) )
			taken.Add( (node.GlobalPosition, MathX.Clamp( footprint * (o.TryGetProperty( "model", out _ ) ? 1.6f : 0.9f), 1f, 6f )) );

		var tint = o.TryGetProperty( "tint", out var t ) ? Col( t ) : Colors.White;
		var shadows = !o.TryGetProperty( "shadows", out var sh ) || sh.GetBoolean();
		JsonElement? mat = o.TryGetProperty( "material", out var m ) && m.ValueKind == JsonValueKind.Object ? m : null;

		if ( o.TryGetProperty( "box", out _ ) || o.TryGetProperty( "sphere", out _ ) )
		{
			var box = o.TryGetProperty( "box", out _ );
			var mesh = new MeshInstance3D
			{
				Mesh = box ? new BoxMesh { Size = Vector3.One * 50f * U.In } : new SphereMesh { Radius = 32f * U.In, Height = 64f * U.In },
				MaterialOverride = MakeMaterial( mat, tint, triplanar: true ),
				CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
			};
			node.AddChild( mesh );
			TintNature( mesh, tint );
		}
		if ( o.TryGetProperty( "model", out var model ) && model.ValueKind == JsonValueKind.String )
		{
			var path = model.GetString();
			node.SetMeta( "model", path );   // which model it is (VegetationColliders shapes plants by it)
			if ( !models.TryGetValue( path, out var scene ) ) models[path] = scene = ResourceLoader.Exists( path ) ? GD.Load<PackedScene>( path ) : null;
			if ( scene is not null )
			{
				var instance = scene.Instantiate<Node3D>();
				instance.Scale = Vector3.One * 2.54f;   // FBX at 0.01 per inch -> metres
				node.AddChild( instance );
				var material = MakeMaterial( mat, tint, triplanar: false );
				foreach ( var mesh in instance.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
				{
					mesh.MaterialOverride = material;
					mesh.CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
					TintNature( mesh, tint );
				}
			}
		}
		if ( o.TryGetProperty( "collider", out var col ) )
		{
			var body = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0 };
			node.AddChild( body );
			body.AddChild( new CollisionShape3D { Shape = new BoxShape3D { Size = V3( col.GetProperty( "size" ) ).Abs() * U.In }, Position = V3( col.GetProperty( "center" ) ) } );
		}
		if ( o.TryGetProperty( "sway", out var sway ) )
			node.AddChild( new Sway { Amount = sway.GetProperty( "amount" ).GetSingle(), Period = sway.GetProperty( "period" ).GetSingle() } );
		if ( o.TryGetProperty( "spawn_point", out _ ) ) node.AddToGroup( "spawn_point" );
		if ( o.TryGetProperty( "buy_station", out var bs ) )
		{
			node.AddChild( new BuyStation
			{
				Name = "BuyStation",
				Kind = Enum.Parse<BuyStationKind>( bs.GetProperty( "Kind" ).GetString() ),
				Title = bs.GetProperty( "Title" ).GetString(),
				Cost = bs.GetProperty( "Cost" ).GetInt32(),
				CostIncrease = bs.GetProperty( "CostIncrease" ).GetInt32(),
				MaxPurchases = bs.GetProperty( "MaxPurchases" ).GetInt32(),
				HealthPerPurchase = bs.GetProperty( "HealthPerPurchase" ).GetSingle(),
			} );
			node.AddToGroup( "buy_station" );
			BuyStation.Dress( node, Enum.Parse<BuyStationKind>( bs.GetProperty( "Kind" ).GetString() ), tint );
		}
		if ( o.TryGetProperty( "marine_snow", out _ ) ) AddChild( new MarineSnow() );
		if ( o.TryGetProperty( "dock_house", out var dock ) )
		{
			var house = new DockHouse();
			if ( dock.TryGetProperty( "SurfaceHeight", out var surf ) ) house.SurfaceHeight = surf.GetSingle();
			if ( dock.TryGetProperty( "DiveBloobers", out var db ) ) house.DiveBloobers = db.GetInt32();
			if ( dock.TryGetProperty( "PierLength", out var pl ) ) house.PierLength = pl.GetSingle();
			AddChild( house );
		}
		if ( o.TryGetProperty( "wave_director", out var wd ) && WaveDirector.Current is null )
		{
			var director = new WaveDirector();
			// The scene's own settings (open world, spawn mix, health and pacing), by name.
			if ( wd.ValueKind == JsonValueKind.Object ) ApplySettings( director, wd );
			AddChild( director );
			director.GlobalPosition = node.GlobalPosition;
		}
		if ( o.TryGetProperty( "procedural_map", out var pm ) )
		{
			proceduralMap = new ProceduralMap { Name = "Procedural World" };
			ApplySettings( proceduralMap, pm );
			AddChild( proceduralMap );
		}
		// s&box TextRenderer world text ("AMMO", "HEALTH") is skipped: no floating words (user's ask).
		if ( o.TryGetProperty( "point_light", out var pl2 ) )
		{
			// s&box light colours carry the brightness (above 1); Godot splits colour and energy.
			var c = Col( pl2.GetProperty( "color" ) );
			var energy = MathF.Max( c.R, MathF.Max( c.G, c.B ) );
			node.AddChild( new OmniLight3D
			{
				LightColor = energy > 0f ? new Color( c.R / energy, c.G / energy, c.B / energy ) : Colors.White,
				LightEnergy = energy * 0.3f,   // s&box brightness is not Godot energy: tuned so a lit floor keeps its texture
				OmniRange = pl2.GetProperty( "radius" ).GetSingle(),
				OmniAttenuation = pl2.GetProperty( "attenuation" ).GetSingle(),
				ShadowEnabled = pl2.GetProperty( "shadows" ).GetBoolean(),
			} );
		}
	}

	/// <summary> What a converted object was called in the s&box scene ("Kelp", "Cliff"...), even after Godot renamed it. </summary>
	public static string Kind( Node n ) => n.HasMeta( "kind" ) ? (string)n.GetMeta( "kind" ) : n.Name.ToString();

	/// <summary> Sets public fields of a node from an s&box component's saved properties (matching names). </summary>
	static void ApplySettings( object target, JsonElement values )
	{
		var type = target.GetType();
		foreach ( var prop in values.EnumerateObject() )
		{
			var field = type.GetField( prop.Name );
			if ( field is null ) continue;
			var v = prop.Value;
			try
			{
				object value = field.FieldType switch
				{
					var t when t == typeof( float ) => v.GetSingle(),
					var t when t == typeof( int ) => v.GetInt32(),
					var t when t == typeof( bool ) => v.GetBoolean(),
					var t when t == typeof( string ) => v.GetString(),
					var t when t.IsEnum => Enum.Parse( t, v.GetString() ),
					_ => null,
				};
				if ( value is not null ) field.SetValue( target, value );
			}
			catch ( Exception e ) { GD.PrintErr( $"Level: setting {prop.Name}: {e.Message}" ); }
		}
	}

	static void TintNature( MeshInstance3D mesh, Color tint )
	{
		if ( mesh.MaterialOverride is ShaderMaterial { Shader: { } sh } && sh.ResourcePath.EndsWith( "nature.gdshader" ) )
			mesh.SetInstanceShaderParameter( "tint", new Vector3( tint.R, tint.G, tint.B ) );
	}

	static ShaderMaterial MakeNature( string name, JsonElement n )
	{
		if ( nature.TryGetValue( name, out var cached ) ) return cached;
		var m = new ShaderMaterial { Shader = GD.Load<Shader>( "res://assets/shaders/nature.gdshader" ) };
		foreach ( var prop in n.EnumerateObject() )
		{
			var v = prop.Value;
			if ( v.ValueKind == JsonValueKind.String ) m.SetShaderParameter( prop.Name, GD.Load<Texture2D>( v.GetString() ) );
			else if ( v.ValueKind == JsonValueKind.Number ) m.SetShaderParameter( prop.Name, v.GetSingle() );
			else if ( v.ValueKind == JsonValueKind.Array ) m.SetShaderParameter( prop.Name, new Color( v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle() ) );
		}
		nature[name] = m;
		return m;
	}

	/// <summary> Fine organic bumps (a seamless noise normal map) for plain coloured props. </summary>
	static readonly NoiseTexture2D Bumps = new()
	{
		Width = 512, Height = 512, Seamless = true, AsNormalMap = true, BumpStrength = 6f, GenerateMipmaps = true,
		Noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.035f, FractalType = FastNoiseLite.FractalTypeEnum.Fbm, FractalOctaves = 3 },
	};

	static Material MakeMaterial( JsonElement? m, Color tint, bool triplanar )
	{
		if ( m is { } nm && nm.TryGetProperty( "nature", out var nat ) ) return MakeNature( nm.GetProperty( "name" ).GetString(), nat );
		if ( m is { } fm && fm.TryGetProperty( "shader", out var fx ) && fx.GetString() is { } fxName && fxName.StartsWith( "fx_" ) )
		{
			Material f = fxName switch
			{
				"fx_ghost" => FxMaterials.Ghost( tint ),
				"fx_dissolve" => FxMaterials.Dissolve( tint ),
				"fx_hologram" => FxMaterials.Hologram(),
				"fx_iridescent" => FxMaterials.Iridescent( tint ),
				"fx_glowbulb" => FxMaterials.GlowBulb( tint ),
				"fx_invisible" => FxMaterials.Invisible,
				_ => null,
			};
			if ( f is not null ) return f;
		}
		var key = (m?.GetProperty( "name" ).GetString() ?? "plain") + tint.ToHtml() + triplanar;
		if ( materials.TryGetValue( key, out var cached ) ) return cached;
		var material = new StandardMaterial3D { AlbedoColor = tint, Roughness = 0.85f };
		if ( m is { } mat )
		{
			if ( mat.TryGetProperty( "tint", out var mt ) ) material.AlbedoColor = tint * new Color( mt[0].GetSingle(), mt[1].GetSingle(), mt[2].GetSingle() );
			if ( mat.TryGetProperty( "metal", out var metal ) ) material.Metallic = metal.GetSingle();
			if ( mat.TryGetProperty( "albedo", out var a ) ) material.AlbedoTexture = GD.Load<Texture2D>( a.GetString() );
			if ( mat.TryGetProperty( "normal", out var n ) ) { material.NormalEnabled = true; material.NormalTexture = GD.Load<Texture2D>( n.GetString() ); }
			if ( mat.TryGetProperty( "rough", out var r ) ) { material.RoughnessTexture = GD.Load<Texture2D>( r.GetString() ); material.Roughness = 1f; }
			var uv = mat.TryGetProperty( "uv", out var u ) ? u.GetSingle() : 1f;
			if ( material.AlbedoTexture is not null )
			{
				// The s&box models carry UVs; the dev boxes and anything without get world-space triplanar mapping.
				if ( triplanar ) { material.Uv1Triplanar = true; material.Uv1WorldTriplanar = true; material.Uv1Scale = Vector3.One * 0.4f; }
				else material.Uv1Scale = new Vector3( uv, uv, 1f );
			}
			var name = mat.GetProperty( "name" ).GetString();
			if ( name is "slime" or "jelly" or "eelskin" ) material.Roughness = 0.35f;
		}
		if ( material.AlbedoTexture is null && material.Metallic < 0.3f )
		{
			// Plain coloured props (coral, sponges, painted blocks): a fine bumpy surface, a little light let through
			// at the edges and a soft rim, so they read as living things rather than flat plastic.
			material.NormalEnabled = true;
			material.NormalTexture = Bumps;
			material.NormalScale = 0.6f;
			material.Uv1Triplanar = true;
			material.Uv1WorldTriplanar = true;
			material.Uv1Scale = Vector3.One * 1.6f;
			material.Roughness = 0.62f;
			material.RimEnabled = true;
			material.Rim = 0.3f;
			material.RimTint = 0.7f;
			material.SubsurfScatterEnabled = true;
			material.SubsurfScatterStrength = 0.25f;
			material.SubsurfScatterSkinMode = false;
		}
		materials[key] = material;
		return material;
	}
}

/// <summary> Port of s&box Sway: gently rocks an object around its base, like kelp in a current. </summary>
public partial class Sway : Node
{
	public float Amount = 6f;
	public float Period = 5f;
	Basis rest;
	float phase;
	bool started;
	Node3D target;
	Vector3 at;
	// The lean from stirs (SeaStir): a flat world vector, its length the angle in radians, on a spring.
	Vector2 lean, leanVelocity;
	bool leaning;
	static int seenStir = SeaStir.Seq;
	const float MaxLean = 0.75f;
	/// <summary> Tests: how far it leans from stirs (radians) and which way (flat, world). </summary>
	public float Lean => lean.Length();
	public Vector3 LeanDir => new Vector3( lean.X, 0f, lean.Y ).SafeNormal();
	public Node3D Plant => target;
	public static IReadOnlyList<Sway> Active => active;

	// Every sway is driven from one place (there are a couple of hundred plants; each running its own per-frame
	// callback cost more than the swaying itself). Same motion as before.
	static readonly List<Sway> active = new();
	static ulong drivenFrame = ulong.MaxValue;

	public override void _Ready()
	{
		phase = Rng.Float( 0f, MathF.PI * 2f );
		Period *= Rng.Float( 0.8f, 1.25f );
		target = GetParent<Node3D>();
		active.Add( this );
		// Only the first sway in the list processes; it moves them all.
		SetProcess( active.Count == 1 );
	}

	public override void _ExitTree()
	{
		active.Remove( this );
		// If the driver went, hand the job to another.
		if ( active.Count > 0 ) active[0].SetProcess( true );
	}

	public override void _Process( double delta )
	{
		var frame = Engine.GetProcessFrames();
		if ( frame == drivenFrame ) return;
		drivenFrame = frame;
		var now = (float)Clock.Now;
		// Near plants every frame; the slow sway of far ones in turns (every 3rd frame past 20 m, every 8th past 60 m).
		var eye = GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
		var dt = (float)delta;
		Stirred();
		var pulling = SeaStir.Pulling;
		for ( var i = active.Count - 1; i >= 0; i-- )
		{
			var s = active[i];
			if ( !IsInstanceValid( s ) || !IsInstanceValid( s.target ) ) { active.RemoveAt( i ); continue; }
			if ( s.started && (pulling || s.leaning) ) s.StepLean( dt, pulling );
			if ( s.started && !s.leaning )
			{
				var d = s.at.DistanceSquaredTo( eye );
				var every = d < 400f ? 1UL : d < 3600f ? 3UL : 8UL;
				if ( every > 1 && ((ulong)i + frame) % every != 0 ) continue;
			}
			s.Pose( now );
		}
	}

	void Pose( float now )
	{
		// The rest pose is taken on the first frame, not on entering the tree: copies of a plant get their own turn
		// and size after they are added, which _Ready would miss (they all snapped back to the original's).
		if ( !started ) { rest = target.Basis; at = target.GlobalPosition; started = true; }
		var t = now * MathF.PI * 2f / MathF.Max( 0.5f, Period ) + phase;
		var pitch = MathF.Sin( t ) * Amount;
		var roll = MathF.Sin( t * 0.63f + 1.7f ) * Amount * 0.6f;
		var basis = rest * new Angles( pitch, 0f, roll ).ToBasis();
		if ( leaning && lean.LengthSquared() > 1e-6f )
		{
			// Tip the top toward the lean: a turn about up x lean, given in the parent's space.
			var amount = lean.Length();
			var axis = Vector3.Up.Cross( new Vector3( lean.X, 0f, lean.Y ) / amount );
			if ( target.GetParent() is Node3D parent ) axis = (parent.GlobalBasis.Inverse() * axis).SafeNormal();
			if ( axis != Vector3.Zero ) basis = new Basis( axis, amount ) * basis;
		}
		target.Basis = basis;
	}

	/// <summary> New stirs shove the plants near them over (once for all plants). </summary>
	static void Stirred()
	{
		var stirs = SeaStir.Recent;
		if ( stirs.Count == 0 || stirs[^1].Seq <= seenStir ) return;
		for ( var k = 0; k < stirs.Count; k++ )
		{
			var st = stirs[k];
			if ( st.Seq <= seenStir || st.Strength <= 0f ) continue;
			var r2 = st.Radius * st.Radius;
			foreach ( var s in active )
			{
				if ( !s.started ) continue;
				var d = s.target.GlobalPosition - st.At;   // live: plants can be moved after their first pose
				var flat = new Vector2( d.X, d.Z );
				var dist2 = flat.LengthSquared() + d.Y * d.Y * 0.5f;
				if ( dist2 > r2 ) continue;
				var falloff = 1f - MathF.Sqrt( dist2 ) / st.Radius;
				var dir = flat.LengthSquared() > 0.0001f ? flat.Normalized() : new Vector2( 1f, 0f );
				s.leanVelocity += dir * st.Strength * falloff * Rng.Float( 3.5f, 5f );
				s.leaning = true;
			}
		}
		seenStir = stirs[^1].Seq;
	}

	/// <summary> The lean's spring: back upright with a wobble, or toward the Gore Vac's nozzle while it pulls. </summary>
	void StepLean( float dt, bool pulling )
	{
		var goal = Vector2.Zero;
		if ( pulling )
		{
			var to = SeaStir.PullFrom - target.GlobalPosition;
			var dist = to.Length();
			if ( dist > 0.3f && dist < SeaStir.PullReach )
			{
				var cone = (-to / dist).Dot( SeaStir.PullDir );
				if ( cone > 0.8f )
				{
					var flat = new Vector2( to.X, to.Z );
					if ( flat.LengthSquared() > 0.0001f )
						goal = flat.Normalized() * 0.55f * (1f - dist / SeaStir.PullReach) * MathX.Clamp( (cone - 0.8f) / 0.15f, 0f, 1f );
				}
			}
			if ( goal != Vector2.Zero ) leaning = true;
		}
		if ( !leaning ) return;
		const float k = 11f, c = 2.6f;
		leanVelocity += ((goal - lean) * k - leanVelocity * c) * dt;
		lean += leanVelocity * dt;
		if ( lean.Length() > MaxLean ) { lean = lean.Normalized() * MaxLean; leanVelocity *= 0.5f; }
		if ( goal == Vector2.Zero && lean.LengthSquared() < 1e-5f && leanVelocity.LengthSquared() < 1e-4f )
		{
			lean = leanVelocity = Vector2.Zero;
			leaning = false;
			Pose( (float)Clock.Now );
		}
	}
}
