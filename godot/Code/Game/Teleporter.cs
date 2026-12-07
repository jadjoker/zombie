using Godot;

/// <summary>
/// The teleportation station (issue #35). After wave 10 is cleared it zaps in near where the player landed, on a spot
/// clear of everything, and wave 11 waits until the player steps in and uses it. On the far side is the wreck site
/// (<see cref="AreaTwo"/>). A glowing pad ringed by three pylons with a swirling beam; it arrives in a burst of
/// lightning. Metres.
/// </summary>
public partial class Teleporter : Node3D
{
	public static Teleporter Current { get; private set; }
	/// <summary> How close (metres, across the ground) the player must be to use it. </summary>
	public const float Reach = 2.2f;
	/// <summary> The clear space it needs round it (metres). </summary>
	public const float Clearance = 2.6f;

	public bool Arrival;
	/// <summary> In the Abyss the way on is the hole under the statue (user's design, <see cref="AbyssKeys"/>), not a pad. </summary>
	public bool Hole { get; private set; }
	/// <summary> On the shore when the ship is the second stage (issue #77): the way on is a breach in the liner's hull, not a pad. </summary>
	public bool Breach { get; private set; }
	public const float BreachReach = 2.2f;
	/// <summary>
	/// The whole liner comes down out of the sky first (user's ask): it dives bow first from this high over `BreachFall`
	/// seconds, coming in from astern; the bow strikes, then the rest of it slams down over `SlamTime`.
	/// </summary>
	public const float BreachHeight = 280f, BreachFall = 4.6f, SlamTime = 0.6f, BowPitch = 0.14f, ComeIn = 80f;
	/// <summary> How far the hit throws players and stuns creatures (metres). </summary>
	public const float BlastReach = 45f;
	Node3D drop, look;
	MeshInstance3D shadow;
	Transform3D shipPlace;
	LinerShell.Parts liner;
	float slam = -1f;
	// After the hit: the forward funnel and foremast topple, the hull rocks and settles, silt rains down.
	float topple = -1f, settle = -1f, rain = -1f;
	bool funnelDown, mastDown;
	// The murk thins while it falls so the whole ship can be seen coming, and thickens again after.
	Godot.Environment murk;
	float murkEnd, murkDensity, murkBack = -1f;
	bool landed;
	public bool Landed => landed;
	float aftershock;
	float bounce = -1f;
	readonly List<MeshInstance3D> loose = new();   // seconds since the hit, while the hull rebounds and settles
	public const float HoleRadius = 2.6f;
	TimeSince born;
	Node3D swirl;
	Node3D beam, rings;
	OmniLight3D glow;
	bool taking;

	static readonly Color Green = new( 0.35f, 1f, 0.3f );
	static readonly Color Purple = new( 0.66f, 0.25f, 1f );

	/// <summary> Zaps the station in near a spot, on the clearest ground nearby. </summary>
	public static Teleporter Spawn( Node3D level, Vector3 near, bool exact = false )
	{
		var at = exact ? near : FindSpot( level, near );   // online, a joiner puts it where the host's is
		var t = new Teleporter { Name = "Teleporter" };
		level.AddChild( t );
		t.GlobalPosition = at;
		// In the wreck's hold (issue #73) it stands on the heeled floor, so it leans with the ship.
		if ( SeaTerrain.Area == SeaTerrain.Wreck && ShipKeys.InHold( at ) ) t.GlobalBasis = ShipWreck.Turn;
		Current = t;
		Net.Instance?.SendTeleporter( at );
		return t;
	}

	/// <summary>
	/// The best spot within 14 m of `near`: on the navmesh, flat, nothing solid in a cylinder over it, and as far as
	/// possible from every prop, plant, station and spawn point (at least the station's clearance).
	/// </summary>
	public static Vector3 FindSpot( Node3D level, Vector3 near )
	{
		var obstacles = Obstacles( level );
		var best = Nav.Closest( level, near );
		var bestScore = float.MinValue;
		for ( var r = 3f; r <= 14f; r += 1.5f )
			for ( var i = 0; i < 20; i++ )
			{
				var a = i / 20f * MathF.Tau + r;
				var want = near + new Vector3( MathF.Cos( a ) * r, 0f, MathF.Sin( a ) * r );
				if ( SeaTerrain.Active ) want.Y = SeaTerrain.HeightAt( want );
				var spot = Nav.Closest( level, want );
				if ( spot.Flat().DistanceTo( want.Flat() ) > 0.6f ) continue;
				var clear = obstacles.Count > 0 ? obstacles.Min( o => o.Flat().DistanceTo( spot.Flat() ) ) : 10f;
				if ( clear < Clearance || !SpaceFree( level, spot ) ) continue;
				var score = MathF.Min( clear, 5f ) - r * 0.08f;
				if ( score > bestScore ) { bestScore = score; best = spot; }
			}
		return best;
	}

	/// <summary> Everything placed on the sea floor that the station must not overlap. </summary>
	public static List<Vector3> Obstacles( Node3D level )
	{
		var list = new List<Vector3>();
		foreach ( var n in level.FindChildren( "*", "Node3D", true, false ).OfType<Node3D>() )
		{
			var parent = n.GetParent();
			if ( parent is null ) continue;
			var kind = Level.Kind( parent );
			if ( kind is "Dressing" or "Buy Stations" or "Zombie Spawns" || parent.Name.ToString() is "Sea Dressing" || n.GetNodeOrNull<BuyStation>( "BuyStation" ) is not null || n.Name.ToString() == "Floater" )
				list.Add( n.GlobalPosition );
		}
		return list;
	}

	/// <summary> Nothing solid (other than the ground) in the station's space. </summary>
	static bool SpaceFree( Node3D level, Vector3 at )
	{
		var space = level.GetWorld3D().DirectSpaceState;
		var query = new PhysicsShapeQueryParameters3D
		{
			Shape = new CylinderShape3D { Radius = Clearance - 0.4f, Height = 2.8f },
			Transform = new Transform3D( Basis.Identity, at + Vector3.Up * 1.7f ),
			CollisionMask = Layers.World | Layers.Plant,
		};
		return space.IntersectShape( query, 1 ).Count == 0;
	}

	public override void _Ready()
	{
		born = 0f;
		if ( !Arrival && SeaTerrain.Area == SeaTerrain.Shore && AreaTwo.ShipLevel )
		{
			Breach = true;
			BuildBreach();
			return;
		}
		if ( !Arrival && SeaTerrain.Area == SeaTerrain.Caves )
		{
			Hole = true;
			BuildHole();
			AbyssStatue.SlideAside();
			return;
		}
		Build();
		if ( !Arrival )
		{
			Sfx.Play( "beam_charge", GlobalPosition, 1f );
			Sfx.Play( "beam_fire", GlobalPosition, 1f, 0.8f );
			Lightning();
		}
	}

	public override void _ExitTree()
	{
		if ( Current == this ) Current = null;
		if ( murk is not null && murkBack < 1f ) Murk( 0f );
	}

	/// <summary> How clear the water is for the fall: 0 the level's own murk, 1 clear enough to see the whole liner. </summary>
	void Murk( float clear )
	{
		if ( murk is null || !IsInstanceValid( murk ) ) return;
		murk.FogDepthEnd = Mathf.Lerp( murkEnd, MathF.Max( murkEnd, 420f ), clear );
		murk.VolumetricFogDensity = Mathf.Lerp( murkDensity, murkDensity * 0.15f, clear );
	}

	static StandardMaterial3D Glow( Color c, float e, float alpha = 1f ) => new()
	{
		AlbedoColor = c with { A = alpha }, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = e, Roughness = 0.3f,
		Transparency = alpha < 1f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
		ShadingMode = alpha < 1f ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
		CullMode = BaseMaterial3D.CullModeEnum.Disabled,
	};

	void Build()
	{
		var iron = new StandardMaterial3D { AlbedoColor = new Color( 0.12f, 0.12f, 0.14f ), Metallic = 0.7f, Roughness = 0.35f };
		void Add( Mesh mesh, Material m, Vector3 at, Node3D parent = null )
		{
			var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = m, Position = at, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			(parent ?? this).AddChild( mi );
		}
		Add( new CylinderMesh { TopRadius = 1.7f, BottomRadius = 1.9f, Height = 0.3f, RadialSegments = 32 }, iron, new Vector3( 0f, 0.15f, 0f ) );
		Add( new TorusMesh { InnerRadius = 1.3f, OuterRadius = 1.5f, Rings = 40, RingSegments = 8 }, Glow( Green, 3f ), new Vector3( 0f, 0.32f, 0f ) );
		Add( new CylinderMesh { TopRadius = 1.2f, BottomRadius = 1.2f, Height = 0.04f, RadialSegments = 32 }, Glow( Purple, 1.5f ), new Vector3( 0f, 0.31f, 0f ) );
		for ( var i = 0; i < 3; i++ )
		{
			var a = i / 3f * MathF.Tau;
			var at = new Vector3( MathF.Cos( a ) * 1.75f, 0f, MathF.Sin( a ) * 1.75f );
			Add( new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.18f, Height = 3f, RadialSegments = 8 }, iron, at + new Vector3( 0f, 1.5f, 0f ) );
			Add( new SphereMesh { Radius = 0.18f, Height = 0.36f }, Glow( Green, 4f ), at + new Vector3( 0f, 3.1f, 0f ) );
		}
		beam = new Node3D { Name = "Beam" };
		AddChild( beam );
		Add( new CylinderMesh { TopRadius = 1.05f, BottomRadius = 1.15f, Height = 3.2f, RadialSegments = 24, CapTop = false, CapBottom = false }, Glow( Green, 2f, 0.22f ), new Vector3( 0f, 1.9f, 0f ), beam );
		rings = new Node3D { Name = "Rings" };
		AddChild( rings );
		for ( var i = 0; i < 3; i++ )
			Add( new TorusMesh { InnerRadius = 0.95f, OuterRadius = 1.05f, Rings = 32, RingSegments = 6 }, Glow( i % 2 == 0 ? Green : Purple, 3f ), new Vector3( 0f, 0.4f + i, 0f ), rings );
		glow = new OmniLight3D { LightColor = Green, LightEnergy = 1.5f, OmniRange = 7f, ShadowEnabled = false, Position = new Vector3( 0f, 1.5f, 0f ) };
		AddChild( glow );
		// Solid pylons, so nothing walks through them; the pad itself is walked onto.
		var body = new StaticBody3D { CollisionLayer = Layers.World, CollisionMask = 0 };
		AddChild( body );
		for ( var i = 0; i < 3; i++ )
		{
			var a = i / 3f * MathF.Tau;
			body.AddChild( new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.2f, Height = 3f }, Position = new Vector3( MathF.Cos( a ) * 1.75f, 1.5f, MathF.Sin( a ) * 1.75f ) } );
		}
	}

	/// <summary> The arrival: bolts of lightning from above and a flash. </summary>
	void Lightning()
	{
		var bolt = Glow( new Color( 0.75f, 1f, 0.8f ), 6f );
		for ( var b = 0; b < 5; b++ )
		{
			var node = new Node3D { Name = "Bolt" };
			AddChild( node );
			var p = new Vector3( Rng.Float( -1.5f, 1.5f ), 14f, Rng.Float( -1.5f, 1.5f ) );
			for ( var k = 0; k < 8; k++ )
			{
				var next = new Vector3( Rng.Float( -1.4f, 1.4f ), p.Y - Rng.Float( 1.4f, 2.2f ), Rng.Float( -1.4f, 1.4f ) ) * new Vector3( 0.6f, 1f, 0.6f );
				if ( k == 7 ) next = new Vector3( 0f, 0.3f, 0f );
				var mid = (p + next) * 0.5f;
				var len = p.DistanceTo( next );
				var mi = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3( 0.06f, len, 0.06f ) }, MaterialOverride = bolt, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
				node.AddChild( mi );
				mi.Transform = new Transform3D( new Basis( new Quaternion( Vector3.Up, (next - p).Normalized() ) ), mid );
				p = next;
			}
			var tween = node.CreateTween();
			tween.TweenInterval( 0.08f + b * 0.07f );
			tween.TweenCallback( Callable.From( node.QueueFree ) );
		}
		glow.LightEnergy = 12f;
		Scale = Vector3.One * 0.05f;
	}

	/// <summary> A dark pit ringed with broken stone, a cold glow far down it and bubbles rising out. </summary>
	void BuildHole()
	{
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.012f, 0.02f ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		AddChild( new MeshInstance3D { Name = "Pit", Mesh = new CylinderMesh { TopRadius = HoleRadius, BottomRadius = HoleRadius * 0.7f, Height = 0.06f, RadialSegments = 32 }, MaterialOverride = black, Position = new Vector3( 0f, 0.04f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		var random = new Random( 77 );
		for ( var i = 0; i < 14; i++ )
		{
			var a = i / 14f * MathF.Tau + (float)random.NextDouble() * 0.2f;
			var size = 0.35f + (float)random.NextDouble() * 0.35f;
			AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = size, Height = size * 1.4f, RadialSegments = 7, Rings = 4 }, MaterialOverride = AbyssKeys.Stone, Position = new Vector3( MathF.Cos( a ) * (HoleRadius + 0.15f), 0.05f, MathF.Sin( a ) * (HoleRadius + 0.15f) ), Rotation = new Vector3( (float)random.NextDouble(), (float)random.NextDouble() * 3f, 0f ) } );
		}
		// A slow swirl of faint light over the dark, as if something far below were lit.
		swirl = new Node3D { Name = "Swirl" };
		AddChild( swirl );
		var cold = new StandardMaterial3D { AlbedoColor = new Color( 0.35f, 0.7f, 1f, 0.35f ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		for ( var i = 0; i < 3; i++ )
			swirl.AddChild( new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.5f + i * 0.6f, OuterRadius = 0.62f + i * 0.6f, Rings = 28, RingSegments = 4 }, MaterialOverride = cold, Position = new Vector3( 0f, 0.09f, 0f ), Scale = new Vector3( 1f, 0.05f, 1f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		glow = new OmniLight3D { LightColor = new Color( 0.45f, 0.75f, 1f ), LightEnergy = 0f, OmniRange = 7f, ShadowEnabled = false, Position = new Vector3( 0f, 0.6f, 0f ) };
		AddChild( glow );
		Visible = true;
	}

	public override void _Process( double delta )
	{
		if ( Hole ) { HoleProcess( (float)delta ); return; }
		if ( Breach ) { BreachProcess( (float)delta ); return; }
		var t = (float)born;
		// Grow in with a little overshoot, then hum.
		if ( !Arrival && t < 1.2f ) Scale = Vector3.One * MathF.Max( 0.05f, 1f + MathF.Sin( MathF.Min( t / 0.6f, 1f ) * MathF.PI * 1.5f ) * 0.15f * MathF.Max( 0f, 1f - t ) - MathF.Max( 0f, 1f - t / 0.5f ) );
		else Scale = Vector3.One;
		beam.Rotation = new Vector3( 0f, t * 1.6f, 0f );
		var i = 0;
		foreach ( var ring in rings.GetChildren().OfType<Node3D>() )
		{
			var phase = (t * 0.6f + i / 3f) % 1f;
			ring.Position = new Vector3( 0f, 0.4f + phase * 2.8f, 0f );
			ring.Scale = Vector3.One * (1f - phase * 0.3f);
			i++;
		}
		glow.LightEnergy = MathX.Lerp( glow.LightEnergy, 1.5f + MathF.Sin( t * 5f ) * 0.4f, 1f - MathF.Exp( -3f * (float)delta ) );
	}

	/// <summary> True when the player is standing at the pad (the prompt shows "Teleport"). </summary>
	public bool InReach( PlayerController controller ) =>
		!Arrival && !taking && (!Breach || landed) && (float)born > (Hole ? AbyssStatue.SlideTime : 1f) && controller.GlobalPosition.Flat().DistanceTo( GlobalPosition.Flat() ) < (Hole ? HoleRadius : Breach ? BreachReach : Reach) && MathF.Abs( controller.GlobalPosition.Y - GlobalPosition.Y ) < 2.5f;

	/// <summary>
	/// A stretch of the sunken liner's hull showing through the shore's rim (issue #77): black plating over a red
	/// bottom with a white band and a row of dark portholes, torn open at the foot into a breach that goes back into
	/// the dark. Local space: the breach's mouth at the origin on the ground, the basin toward +Z. Walking into the
	/// mouth takes you through (into the ship, the second stage).
	/// </summary>
	void BuildBreach()
	{
		// Face the basin's middle; clear the sea props from where the hull stands.
		var toMiddle = (-GlobalPosition).Flat();
		if ( toMiddle.LengthSquared() > 0.01f ) GlobalBasis = new Basis( Vector3.Up, MathF.Atan2( toMiddle.X, toMiddle.Z ) );
		if ( GetParent() is Node3D level ) ClearFootprint( level );
		murk = GetTree().CurrentScene?.FindChildren( "*", "WorldEnvironment", true, false ).OfType<WorldEnvironment>().FirstOrDefault()?.Environment;
		if ( murk is not null ) { murkEnd = murk.FogDepthEnd; murkDensity = murk.VolumetricFogDensity; }
		var red = ShipTextures.Scanned( ShipTextures.Paint, new Color( 0.72f, 0.2f, 0.14f ), 3f );
		var black = ShipTextures.Scanned( ShipTextures.Plates, new Color( 0.62f, 0.62f, 0.66f ), 4f );
		var white = ShipTextures.Scanned( ShipTextures.Paint, Colors.White, 3f );
		var rust = ShipTextures.Scanned( ShipTextures.Rust, Colors.White, 3f );
		var dark = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.012f, 0.015f ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		// Everything that falls hangs off `drop`; it starts high above and lands at the end of BreachFall.
		drop = new Node3D { Name = "Drop", Position = new Vector3( 0f, BreachHeight, 0f ) };
		AddChild( drop );
		var body = new StaticBody3D { Name = "Hull", CollisionLayer = Layers.World, CollisionMask = 0 };
		drop.AddChild( body );
		// The meshes hang off `look`, apart from the collision, so the landing's squash can scale them (Jolt won't scale a body).
		look = new Node3D { Name = "Look" };
		drop.AddChild( look );
		// Its shadow on the sand, growing and darkening as it comes.
		shadow = new MeshInstance3D { Name = "Shadow", Mesh = new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 0.05f, RadialSegments = 32 }, Position = new Vector3( 0f, 0.08f, -13f ), Scale = new Vector3( 20f, 1f, 6f ),
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color( 0f, 0f, 0f, 0.15f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } };
		AddChild( shadow );
		// The hull leans back (the ship lies heeled over); `Plate` puts a box on its face.
		var lean = new Basis( Vector3.Right, -0.38f );
		// The rest of the liner, bow to stern, round this section.
		shipPlace = new Transform3D( lean, new Vector3( 0f, 0f, -1.2f ) );
		var watch = System.Diagnostics.Stopwatch.StartNew();
		liner = LinerShell.Build( look, body, shipPlace );
		GD.Print( $"[breach] liner built in {watch.Elapsed.TotalMilliseconds:0} ms" );
		void Plate( Material m, Vector3 centre, Vector3 size, bool solid = true )
		{
			var at = lean * centre + new Vector3( 0f, 0f, -1.2f );
			look.AddChild( new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = m, Position = at, Basis = lean } );
			if ( solid ) body.AddChild( new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = at, Basis = lean } );
		}
		const float half = 22f, gap = 3.2f, mouth = 6.5f;
		// Plating either side of the breach and over it, in its bands: red bottom, black, a white band at the deck line.
		foreach ( var s in new[] { -1f, 1f } )
		{
			var w = half - gap;
			var cx = s * (gap + w * 0.5f);
			Plate( red, new Vector3( cx, 2.5f, 0f ), new Vector3( w, 7f, 0.6f ) );
			Plate( black, new Vector3( cx, 14f, 0f ), new Vector3( w, 16f, 0.6f ) );
		}
		Plate( black, new Vector3( 0f, mouth + (22f - mouth) * 0.5f, 0f ), new Vector3( gap * 2f + 0.1f, 22f - mouth, 0.6f ) );
		Plate( white, new Vector3( 0f, 22.8f, 0f ), new Vector3( half * 2f, 1.6f, 0.65f ) );
		// A row of dark portholes, each bleeding a rust streak down the plating.
		var streak = ShipTextures.Scanned( ShipTextures.Rust, new Color( 0.8f, 0.55f, 0.4f ), 1.5f );
		var scratched = ShipTextures.Scanned( ShipTextures.Scratched, new Color( 0.5f, 0.5f, 0.52f ), 2f );
		var silt = ShipTextures.Scanned( ShipTextures.Mud, new Color( 0.75f, 0.7f, 0.6f ), 3f );
		var streaks = new Random( 7702 );
		for ( var x = -half + 3f; x < half - 2f; x += 4f )
		{
			if ( MathF.Abs( x ) <= gap + 1f ) continue;
			Plate( dark, new Vector3( x, 15f, 0.32f ), new Vector3( 1.6f, 1.6f, 0.05f ), solid: false );
			Plate( scratched, new Vector3( x, 15f, 0.3f ), new Vector3( 2f, 2f, 0.04f ), solid: false );
			var len = 2f + (float)streaks.NextDouble() * 5f;
			Plate( streak, new Vector3( x + ((float)streaks.NextDouble() - 0.5f) * 0.4f, 14f - len * 0.5f, 0.31f ), new Vector3( 0.35f + (float)streaks.NextDouble() * 0.3f, len, 0.03f ), solid: false );
		}
		// Riveted strakes along the plating, rust weeping from the seams, and silt caked over the bottom from years down here.
		foreach ( var y in new[] { 9f, 12.5f, 18.5f } )
			Plate( scratched, new Vector3( 0f, y, 0.31f ), new Vector3( half * 2f, 0.18f, 0.06f ), solid: false );
		for ( var i = 0; i < 16; i++ )
		{
			var x = -half + 1f + (float)streaks.NextDouble() * (half * 2f - 2f);
			if ( MathF.Abs( x ) < gap + 0.5f ) continue;
			var len = 1.5f + (float)streaks.NextDouble() * 4f;
			Plate( streak, new Vector3( x, 9f - len * 0.5f, 0.31f ), new Vector3( 0.2f + (float)streaks.NextDouble() * 0.3f, len, 0.03f ), solid: false );
		}
		Plate( silt, new Vector3( 0f, 0.6f, 0.34f ), new Vector3( half * 2f + 0.4f, 1.6f, 0.1f ), solid: false );
		for ( var i = 0; i < 10; i++ )
		{
			var x = -half + (float)streaks.NextDouble() * half * 2f;
			if ( MathF.Abs( x ) < gap + 0.5f ) continue;
			Plate( silt, new Vector3( x, 1.4f + (float)streaks.NextDouble() * 1.4f, 0.35f ), new Vector3( 1f + (float)streaks.NextDouble() * 3f, 0.6f + (float)streaks.NextDouble(), 0.08f ), solid: false );
		}
		// Loose plates that tear off when it hits (see Land), hung on the face for now.
		for ( var i = 0; i < 6; i++ )
		{
			var px = (i % 2 == 0 ? -1f : 1f) * (gap + 3f + i * 2.5f);
			var plate = new MeshInstance3D { Name = "Loose Plate", Mesh = new BoxMesh { Size = new Vector3( 2.2f, 1.6f, 0.12f ) }, MaterialOverride = rust, Position = lean * new Vector3( px, 5f + i * 2.4f, 0.4f ) + new Vector3( 0f, 0f, -1.2f ), Basis = lean };
			look.AddChild( plate );
			loose.Add( plate );
		}
		// Torn plates bent out round the breach.
		var random = new Random( 7701 );
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		for ( var i = 0; i < 7; i++ )
		{
			var s = i % 2 == 0 ? -1f : 1f;
			var at = lean * new Vector3( s * (gap + R( -0.4f, 0.6f )), R( 0.5f, mouth + 0.5f ), 0.4f ) + new Vector3( 0f, 0f, -1.2f );
			look.AddChild( new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3( R( 1.2f, 2.4f ), R( 1f, 2f ), 0.1f ) }, MaterialOverride = rust, Position = at, Basis = lean * new Basis( Vector3.Up, s * R( 0.4f, 1.1f ) ) * new Basis( Vector3.Right, R( -0.3f, 0.3f ) ) } );
		}
		// The dark inside, going back: unlit walls round a black depth, a faint warm light far in.
		var hole = new MeshInstance3D { Name = "Inside", Mesh = new BoxMesh { Size = new Vector3( gap * 2f, mouth, 10f ) }, MaterialOverride = dark, Position = new Vector3( 0f, mouth * 0.5f, -7f ) };
		drop.AddChild( hole );
		glow = new OmniLight3D { LightColor = new Color( 1f, 0.75f, 0.45f ), LightEnergy = 0f, OmniRange = 6f, ShadowEnabled = false, Position = new Vector3( 0f, 2f, -2.5f ) };
		drop.AddChild( glow );
		// A deep rumble everywhere and a first tremor: something very big is coming.
		Sfx.Play( "surge", GlobalPosition, 1f, 0.5f );
		foreach ( var p in PlayerSurvivor.All ) p.Juice?.Shake( 0.15f );
	}

	/// <summary> The breach: a few bubbles out of it, a slow breathing glow; walking into the mouth takes you through. </summary>
	void BreachProcess( float dt )
	{
		var t = (float)born;
		if ( !landed )
		{
			// Falling bow first, faster and faster, coming in from astern with a slow roll; the bow strikes, then the
			// stern slams down (the bow's foot stays put as it pivots).
			float pitch;
			if ( slam < 0f )
			{
				var k = Mathf.Clamp( t / BreachFall, 0f, 1f );
				pitch = Mathf.Lerp( 0.42f, BowPitch, k );
				drop.Position = new Vector3( LinerShell.Half * (1f - MathF.Cos( pitch )) - ComeIn * (1f - k), LinerShell.Half * MathF.Sin( pitch ) + BreachHeight * (1f - k * k), 0f );
				drop.Rotation = new Vector3( 0.22f * (1f - k), 0f, -pitch + 0.04f * (1f - k) * MathF.Sin( t * 1.3f ) );
				shadow.Scale = new Vector3( Mathf.Lerp( 30f, 125f, k ), 1f, Mathf.Lerp( 8f, 18f, k ) );
				shadow.Position = new Vector3( -ComeIn * (1f - k), 0.08f, -13f );
				((StandardMaterial3D)shadow.MaterialOverride).AlbedoColor = new Color( 0f, 0f, 0f, Mathf.Lerp( 0.1f, 0.7f, k ) );
				foreach ( var p in PlayerSurvivor.All ) p.Juice?.Shake( dt * 0.6f * k * k );
				Murk( Mathf.Clamp( t / 0.8f, 0f, 1f ) );
				// A wake of bubbles streaming off its whole length as it plunges, thicker the faster it goes.
				for ( var i = 0; i < (int)(dt * 260f * k) + 1; i++ )
					WaterBubble.Create( look.GlobalTransform * (shipPlace * new Vector3( Rng.Float( -LinerShell.Half, LinerShell.Half ), Rng.Float( LinerShell.Deck, LinerShell.Deck + 14f ), Rng.Float( -LinerShell.Beam, 0f ) )), Rng.Float( 0.4f, 1.6f ), 0f, Rng.Float( 1f, 2.5f ) );
				// Silt and old sea pouring off its bottom, left hanging behind as it drops: long trails up into the murk.
				for ( var i = 0; i < (int)(dt * 90f) + 1; i++ )
					GpuFx.SandPuff( ShipPoint( Rng.Float( -LinerShell.Half + 5f, LinerShell.Half - 10f ), LinerShell.Keel + Rng.Float( 0f, 3f ), Rng.Float( -LinerShell.Beam, 0f ) ), Rng.InSphere( 1f ) * 1.5f, new Color( 0.5f, 0.46f, 0.38f ), Rng.Float( 3f, 7f ), Rng.Float( 2f, 3.5f ) );
				foreach ( var f in liner.Funnels )
					if ( Rng.Float() < dt * 12f ) WaterBubble.Create( f.GlobalTransform * new Vector3( Rng.Float( -2f, 2f ), 18.5f, Rng.Float( -2f, 2f ) ), Rng.Float( 0.5f, 1.5f ), 0f, Rng.Float( 1.5f, 3f ) );
				if ( k >= 1f ) { slam = 0f; BowHit(); }
				return;
			}
			slam += dt;
			var sl = Mathf.Clamp( slam / SlamTime, 0f, 1f );
			pitch = BowPitch * (1f - sl * sl);
			drop.Position = new Vector3( LinerShell.Half * (1f - MathF.Cos( pitch )), LinerShell.Half * MathF.Sin( pitch ), 0f );
			drop.Rotation = new Vector3( 0f, 0f, -pitch );
			foreach ( var p in PlayerSurvivor.All ) p.Juice?.Shake( dt * 1.5f );
			// The hull ploughs in from the bow aft as it comes down: sand thrown up where it touches.
			var touch = LinerShell.Half - (LinerShell.Half * 2f) * sl;
			for ( var i = 0; i < 3; i++ )
				GpuFx.SandPuff( GlobalPosition + GlobalBasis * new Vector3( touch + Rng.Float( -10f, 30f ), 0.5f, Rng.Float( 0f, 4f ) ), GlobalBasis * new Vector3( Rng.Float( -2f, 2f ), Rng.Float( 6f, 14f ), Rng.Float( 3f, 9f ) ), new Color( 0.62f, 0.56f, 0.44f ), Rng.Float( 3f, 6f ), Rng.Float( 1.5f, 2.5f ) );
			if ( sl >= 1f ) Land();
			return;
		}
		// The rebound: up a couple of metres, down, a smaller hop, settled; each touch down another jolt.
		if ( bounce >= 0f )
		{
			bounce += dt;
			var h = bounce < 0.55f ? 3f * MathF.Sin( bounce / 0.55f * MathF.PI ) : bounce < 0.85f ? 0.5f * MathF.Sin( (bounce - 0.55f) / 0.3f * MathF.PI ) : 0f;
			drop.Position = new Vector3( 0f, h, 0f );
			drop.Rotation = new Vector3( 0.01f * h, 0f, 0.004f * h );
			// Squash on the hit, springing back: wider and lower, then a little taller, then still.
			var sq = 0.02f * MathF.Exp( -bounce * 5f ) * MathF.Cos( bounce * 26f );
			look.Scale = new Vector3( 1f + sq, 1f - sq * 1.4f, 1f + sq * 0.5f );
			if ( bounce >= 0.55f && bounce - dt < 0.55f ) Thud( 0.7f );
			if ( bounce >= 0.85f ) { bounce = -1f; drop.Position = Vector3.Zero; drop.Rotation = Vector3.Zero; look.Scale = Vector3.One; Thud( 0.4f ); settle = 0f; Sfx.Play( "hull_groan", GlobalPosition, 1f, 0.6f ); }
		}
		// Aftershocks, long and rolling, with a couple of late jolts.
		if ( aftershock > 0f )
		{
			aftershock -= dt;
			foreach ( var p in PlayerSurvivor.All ) p.Juice?.Shake( dt * 0.9f * aftershock );
			if ( aftershock < 2.4f && aftershock + dt >= 2.4f ) Thud( 0.5f );
			if ( aftershock < 1.2f && aftershock + dt >= 1.2f ) Thud( 0.3f );
		}
		if ( murkBack >= 0f && murkBack < 1f ) { murkBack = MathF.Min( 1f, murkBack + dt / 7f ); Murk( 1f - murkBack ); }
		AfterHit( dt );
		glow.LightEnergy = 1f + 0.35f * MathF.Sin( t * 1.3f );
		if ( Rng.Float() < dt * 3f ) WaterBubble.Create( GlobalPosition + GlobalBasis * new Vector3( Rng.Float( -2.5f, 2.5f ), Rng.Float( 0.5f, 4f ), -1f ), Rng.Float( 0.2f, 0.5f ), 0f, Rng.Float( 1f, 2f ) );
		if ( PlayerSurvivor.Local is { IsAlive: true } me && me.Controller is { } c && InReach( c ) ) Take( c );
	}

	/// <summary>
	/// The hull hits the sea floor: the biggest shake in the game for everyone, booms, a sand shockwave rolling out,
	/// a burst of bubbles and silt, anyone right under it shoved clear. Then the breach is open.
	/// </summary>
	void Land()
	{
		var watch = System.Diagnostics.Stopwatch.StartNew();
		landed = true;
		drop.Position = Vector3.Zero;
		drop.Rotation = Vector3.Zero;
		shadow.QueueFree();
		murkBack = 0f;
		born = 1.5f;
		aftershock = 4.5f;
		bounce = 0f;
		var at = GlobalPosition;
		// Booms layered and pitched down, a second wave of them a beat later.
		Sfx.Play( "leviathan_crash", at, 1f, 0.55f );
		Sfx.Play( "missile_boom", at, 1f, 0.45f );
		Sfx.Play( "dive_impact", at, 1f, 0.4f );
		Sfx.Play( "kraken_slam", at, 1f, 0.5f );
		Sfx.Play( "anchor_slam", at, 1f, 0.6f );
		GetTree().CreateTimer( 0.25 ).Timeout += () => { Sfx.Play( "missile_boom", at, 1f, 0.35f ); Sfx.Play( "leviathan_crash", at, 0.8f, 0.45f ); };
		// Hit-stop: the world nearly freezes for a breath on contact (not in the autotests, which time things).
		if ( Engine.TimeScale == 1.0 && !AutoTest.Requested )
		{
			Engine.TimeScale = 0.08;
			GetTree().CreateTimer( 0.28, true, false, true ).Timeout += () => { if ( Engine.TimeScale == 0.08 ) Engine.TimeScale = 1.0; };
		}
		foreach ( var p in PlayerSurvivor.All )
		{
			p.Juice?.Shake( 1f );
			p.Juice?.KickFov( 14f );
			if ( p.Controller is { } c && IsInstanceValid( c ) )
			{
				// Right under it: out from under first. Then the blast throws everyone near off their feet, away from it.
				var local = GlobalBasis.Inverse() * (c.GlobalPosition - at);
				if ( MathF.Abs( local.X ) < LinerShell.Half && local.Z < 3f && local.Z > -32f )
					c.GlobalPosition = Nav.Closest( this, at + GlobalBasis * new Vector3( local.X, 0f, 6f ) ) + Vector3.Up * 0.3f;
				var away = (c.GlobalPosition - HullPoint( c.GlobalPosition )).Flat();
				var d = away.Length();
				if ( d < BlastReach )
				{
					var f = 1f - d / BlastReach;
					var dir = d > 0.1f ? away / d : GlobalBasis.Z;
					c.Jump( dir * 14f * f + Vector3.Up * (4f + 9f * f) );
				}
			}
		}
		// Anything under the hull is crushed; anything near is knocked senseless for a moment.
		foreach ( var cr in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( cr ) ) continue;
			var local = GlobalBasis.Inverse() * (cr.GlobalPosition - at);
			var near = cr.GlobalPosition.DistanceTo( HullPoint( cr.GlobalPosition ) );
			if ( MathF.Abs( local.X ) < LinerShell.Half && local.Z < 2f && local.Z > -30f && local.Y < 40f )
				cr.ReceiveShot( 0, 1_000_000f, Vector3.Down, cr.GlobalPosition, at + Vector3.Up * 20f, null, false );
			else if ( near < BlastReach )
				cr.Stun( 2.5f * (1f - near / BlastReach) + 0.5f );
		}
		// The loose plates tear off and tumble away.
		if ( GetTree().CurrentScene is Node3D root )
			foreach ( var plate in loose )
			{
				if ( !IsInstanceValid( plate ) ) continue;
				var where = plate.GlobalTransform;
				plate.GetParent().RemoveChild( plate );
				var chunk = new DebrisChunk { Name = "Torn Plate", Size = 30f, Trail = true };
				root.AddChild( chunk );
				chunk.GlobalTransform = where;
				plate.Transform = Transform3D.Identity;
				chunk.AddChild( plate );
				chunk.Velocity = (GlobalBasis * new Vector3( Rng.Float( -0.5f, 0.5f ), 0f, 1f )).Normalized() * Rng.Float( 500f, 1200f ) + Vector3.Up * Rng.Float( 1200f, 2200f );
				chunk.Spin = Rng.InSphere( 1f ) * Rng.Float( 4f, 10f );
				Fx.Expire( chunk, 14f );
			}
		loose.Clear();
		// Every other lifeboat is torn out of its davits and flung.
		if ( GetTree().CurrentScene is Node3D root2 )
			for ( var i = 0; i < liner.Boats.Count; i += 2 )
			{
				var boat = liner.Boats[i];
				if ( !IsInstanceValid( boat ) ) continue;
				var where = boat.GlobalTransform;
				boat.GetParent().RemoveChild( boat );
				var chunk = new DebrisChunk { Name = "Torn Lifeboat", Size = 60f, Trail = true };
				root2.AddChild( chunk );
				chunk.GlobalTransform = new Transform3D( Basis.Identity, where.Origin );
				boat.Transform = new Transform3D( where.Basis, Vector3.Zero );
				chunk.AddChild( boat );
				chunk.Velocity = (GlobalBasis * new Vector3( Rng.Float( -0.4f, 0.4f ), 0f, 1f )).Normalized() * Rng.Float( 400f, 900f ) + Vector3.Up * Rng.Float( 900f, 1600f );
				chunk.Spin = Rng.InSphere( 1f ) * Rng.Float( 2f, 5f );
				Fx.Expire( chunk, 16f );
			}
		topple = 0f;
		rain = 0f;
		// A curtain of sand thrown up the whole length of the hull, rolling out toward the basin.
		for ( var i = 0; i < 140; i++ )
			GpuFx.SandPuff( GlobalPosition + GlobalBasis * new Vector3( Rng.Float( -LinerShell.Half, LinerShell.Half ), Rng.Float( 0f, 2f ), Rng.Float( 0f, 5f ) ),
				GlobalBasis * new Vector3( Rng.Float( -3f, 3f ), Rng.Float( 6f, 24f ), Rng.Float( 4f, 16f ) ), new Color( 0.62f, 0.56f, 0.44f ).Lerp( new Color( 0.35f, 0.32f, 0.27f ), Rng.Float() ), Rng.Float( 3f, 7f ), Rng.Float( 2f, 4f ) );
		if ( GetTree().CurrentScene is { } scene )
			foreach ( var x in new[] { -0.7f * LinerShell.Half, 0f, 0.7f * LinerShell.Half } )
				foreach ( var (speed, reach) in new[] { (40f, 110f), (24f, 70f) } )
					ShockRing.Send( scene, at + GlobalBasis * new Vector3( x, 0f, 2f ), speed, reach, 0f, 0f, this, sand: true );
		var flash = new OmniLight3D { LightColor = new Color( 1f, 0.85f, 0.6f ), LightEnergy = 16f, OmniRange = 120f, ShadowEnabled = false, Position = new Vector3( 0f, 4f, 4f ) };
		AddChild( flash );
		var fade = flash.CreateTween();
		fade.TweenProperty( flash, "light_energy", 0f, 1.4f );
		fade.TweenCallback( Callable.From( flash.QueueFree ) );
		for ( var i = 0; i < 260; i++ )
			WaterBubble.Create( at + GlobalBasis * new Vector3( Rng.Float( -LinerShell.Half, LinerShell.Half ), Rng.Float( 0f, 6f ), Rng.Float( -3f, 10f ) ), Rng.Float( 0.4f, 1.6f ), Rng.Float( 0f, 0.6f ), Rng.Float( 2f, 5f ) );
		Crater( at );
		GD.Print( $"[breach] the hit took {watch.Elapsed.TotalMilliseconds:0} ms" );
	}

	/// <summary> The ground gives: craters along the hull's foot, a fountain of rock and sand, sand clouds rolling out (the dive landing's recipe, much bigger). </summary>
	void Crater( Vector3 at )
	{
		var sceneRoot = GetTree().CurrentScene as Node3D;
		if ( sceneRoot is null ) return;
		// The ground gives way along the hull bow to stern, a beat apart, each with its own boom.
		// (Sand and rock only: the dive's glowing craters, seven of them, read as a yellow ooze and churned the rim.)
		foreach ( var f in new[] { 0.7f, 0f, -0.7f } )
		{
			var x = f * LinerShell.Half;
			var spot = at + GlobalBasis * new Vector3( x, 0f, 3f );
			var delay = (LinerShell.Half - x) / (LinerShell.Half * 2f) * 0.45f;
			GetTree().CreateTimer( delay, false ).Timeout += () =>
			{
				if ( !IsInstanceValid( this ) || !IsInstanceValid( sceneRoot ) ) return;
				Sfx.Play( "rock_crumble", spot, 1f, Rng.Float( 0.5f, 0.7f ) );
				var cloud = new SandCloud { Name = "Hull Cloud", Radius = 420f, Power = 0.8f };
				sceneRoot.AddChild( cloud );
				cloud.GlobalPosition = spot;
				Fx.Expire( cloud, 9f );
			};
		}
		var rock = ShipTextures.Scanned( ShipTextures.Rock, new Color( 0.85f, 0.8f, 0.7f ), 0.6f );
		var mud = ShipTextures.Scanned( ShipTextures.Mud, Colors.White, 0.6f );
		var shard = ShipTextures.Scanned( ShipTextures.Rust, Colors.White, 0.8f, 0.6f );
		for ( var i = 0; i < 70; i++ )
		{
			var big = i % 5 == 0;
			var size = big ? Rng.Float( 18f, 40f ) : Rng.Float( 5f, 14f );
			var outward = (GlobalBasis * new Vector3( Rng.Float( -0.8f, 0.8f ), 0f, 1f )).Normalized();
			var chunk = new DebrisChunk { Name = "Hull Debris", Size = size, Trail = big };
			sceneRoot.AddChild( chunk );
			chunk.GlobalPosition = at + GlobalBasis * new Vector3( Rng.Float( -LinerShell.Half, LinerShell.Half ), Rng.Float( 0.5f, 3f ), Rng.Float( 1f, 5f ) );
			chunk.Rotation = Rng.InSphere( 3f );
			var tint = new Color( 0.62f, 0.55f, 0.43f ).Lerp( new Color( 0.3f, 0.27f, 0.24f ), Rng.Float() );
			if ( big ) chunk.AddChild( DiveCrater.Boulder( size / 110f, tint ) );
			else if ( i % 4 == 1 ) chunk.AddChild( new MeshInstance3D { Mesh = Shapes.Box, Scale = new Vector3( size * 1.6f, size * 0.12f, size ) * U.In, MaterialOverride = shard } );   // a shard of hull plate
			else chunk.AddChild( new MeshInstance3D { Mesh = Shapes.Box, Scale = new Vector3( size * Rng.Float( 0.6f, 1.3f ), size * Rng.Float( 0.5f, 1f ), size ) * U.In, MaterialOverride = i % 2 == 0 ? rock : mud } );
			chunk.Velocity = outward * Rng.Float( 300f, 1100f ) + Vector3.Up * Rng.Float( 900f, 2400f ) * (big ? 0.7f : 1f);
			chunk.Spin = Rng.InSphere( 1f ) * Rng.Float( 5f, 16f );
			Fx.Expire( chunk, Rng.Float( 9f, 14f ) );
		}
	}

	/// <summary>
	/// Clears the sea props (and their colliders) off the ground the liner lands on, and a strip in front of it so it
	/// can be seen from across the basin: one pass over the dressing, a rectangle in the breach's own frame.
	/// </summary>
	void ClearFootprint( Node3D level )
	{
		var watch = System.Diagnostics.Stopwatch.StartNew();
		var toLocal = GlobalTransform.AffineInverse();
		var cleared = 0;
		foreach ( var node in level.FindChildren( "*", "Node3D", true, false ) )
		{
			if ( node is not Node3D n || n.IsQueuedForDeletion() || n.GetParent() is not { } holder ) continue;
			var local = toLocal * n.GlobalPosition;
			if ( MathF.Abs( local.X ) > LinerShell.Half + 8f || local.Z > 22f || local.Z < -LinerShell.Beam - 28f ) continue;
			if ( !(Level.Kind( holder ) == "Dressing" || holder.Name.ToString() == "Sea Dressing") ) continue;
			VegetationColliders.RemoveSolid( n );
			n.QueueFree();
			cleared++;
		}
		GD.Print( $"[breach] {cleared} props cleared under and before the liner in {watch.Elapsed.TotalMilliseconds:0} ms" );
	}

	/// <summary> A point in the liner's own space, in the world (as it is now, falling or settled). </summary>
	Vector3 ShipPoint( float x, float y, float z ) => look.GlobalTransform * (shipPlace * new Vector3( x, y, z ));

	/// <summary>
	/// After the hit: the forward funnel tears off its base and topples (a crash where it lands), the foremast snaps,
	/// the hull rocks a while and settles with a groan, and silt rains back down over it.
	/// </summary>
	void AfterHit( float dt )
	{
		if ( topple >= 0f )
		{
			topple += dt;
			// The funnel leans, slowly then all at once, over to the low side; the mast goes a moment later.
			var fa = MathF.Min( 1.35f, 0.5f * MathF.Max( 0f, topple - 0.3f ) * MathF.Max( 0f, topple - 0.3f ) * 1.6f );
			if ( liner.Funnels.Count > 0 ) liner.Funnels[0].Rotation = new Vector3( -fa, 0f, -fa * 0.25f );
			if ( fa >= 1.35f && !funnelDown )
			{
				funnelDown = true;
				var top = ShipPoint( LinerShell.Funnels[0] - 4f, LinerShell.Deck + 4f, -LinerShell.Beam - 4f );
				Sfx.Play( "leviathan_crash", top, 1f, 0.75f );
				Sfx.Play( "chariot_crash", top, 1f, 0.5f );
				foreach ( var p in PlayerSurvivor.All ) p.Juice?.Shake( 0.45f );
				for ( var i = 0; i < 40; i++ ) GpuFx.SandPuff( top + Rng.InSphere( 6f ), Rng.InSphere( 1f ) * 6f + Vector3.Up * 4f, new Color( 0.3f, 0.28f, 0.25f ), Rng.Float( 2f, 5f ), Rng.Float( 1.5f, 2.5f ) );
				for ( var i = 0; i < 40; i++ ) WaterBubble.Create( top + Rng.InSphere( 6f ), Rng.Float( 0.4f, 1.2f ), 0f, Rng.Float( 1.5f, 3f ) );
			}
			var ma = MathF.Min( 1.2f, 0.5f * MathF.Max( 0f, topple - 1.1f ) * MathF.Max( 0f, topple - 1.1f ) * 1.3f );
			if ( liner.Masts.Count > 0 ) liner.Masts[0].Rotation = new Vector3( -ma * 0.7f, 0f, -ma * 0.5f );
			if ( ma >= 1.2f && !mastDown )
			{
				mastDown = true;
				Sfx.Play( "anchor_slam", ShipPoint( LinerShell.Half * 0.8f, LinerShell.Deck, -LinerShell.Beam ), 1f, 0.6f );
				foreach ( var p in PlayerSurvivor.All ) p.Juice?.Shake( 0.25f );
			}
			if ( funnelDown && mastDown ) topple = -1f;
		}
		// Rocking on its keel, less and less, the plates groaning.
		if ( settle >= 0f )
		{
			settle += dt;
			var roll = 0.025f * MathF.Exp( -settle * 0.9f ) * MathF.Sin( settle * 2.4f );
			drop.Rotation = new Vector3( roll, 0f, roll * 0.15f );
			if ( settle > 1.6f && settle - dt <= 1.6f ) Sfx.Play( "hull_groan", GlobalPosition, 0.8f, 0.5f );
			if ( settle > 5f ) { settle = -1f; drop.Rotation = Vector3.Zero; }
		}
		// What was thrown up comes back down over it.
		if ( rain >= 0f )
		{
			rain += dt;
			for ( var i = 0; i < (int)(dt * 25f) + 1; i++ )
				GpuFx.SandPuff( GlobalPosition + GlobalBasis * new Vector3( Rng.Float( -LinerShell.Half, LinerShell.Half ), Rng.Float( 25f, 55f ), Rng.Float( -30f, 25f ) ), Vector3.Down * Rng.Float( 2f, 5f ), new Color( 0.55f, 0.5f, 0.4f ), Rng.Float( 1.5f, 3.5f ), Rng.Float( 3f, 5f ) );
			if ( rain > 5f ) rain = -1f;
		}
	}

	/// <summary> The nearest point on the hull's foot (the line along its near side) to a spot. </summary>
	Vector3 HullPoint( Vector3 at )
	{
		var local = GlobalBasis.Inverse() * (at - GlobalPosition);
		return GlobalPosition + GlobalBasis * new Vector3( Mathf.Clamp( local.X, -LinerShell.Half, LinerShell.Half ), 0f, 0f );
	}

	/// <summary> The bow strikes first: a deep boom, a jolt, a crater and a spray of rock where the stem digs in. </summary>
	void BowHit()
	{
		var bow = GlobalPosition + GlobalBasis * new Vector3( LinerShell.Half - 8f, 0f, -10f );
		Sfx.Play( "leviathan_crash", bow, 1f, 0.5f );
		Sfx.Play( "dive_impact", bow, 1f, 0.35f );
		Sfx.Play( "anchor_slam", bow, 1f, 0.45f );
		foreach ( var p in PlayerSurvivor.All ) { p.Juice?.Shake( 0.75f ); p.Juice?.KickFov( 6f ); }
		if ( GetTree().CurrentScene is not Node3D root ) return;
		ShockRing.Send( root, bow, 30f, 70f, 0f, 0f, this, sand: true );
		var cloud = new SandCloud { Name = "Bow Cloud", Radius = 480f, Power = 1f };
		root.AddChild( cloud );
		cloud.GlobalPosition = bow;
		Fx.Expire( cloud, 9f );
		foreach ( var cr in Creature.Everyone.ToList() )
			if ( IsInstanceValid( cr ) && cr.GlobalPosition.DistanceTo( bow ) < 14f ) cr.ReceiveShot( 0, 1_000_000f, Vector3.Down, cr.GlobalPosition, bow + Vector3.Up * 20f, null, false );
		var rock = ShipTextures.Scanned( ShipTextures.Rock, new Color( 0.85f, 0.8f, 0.7f ), 0.6f );
		for ( var i = 0; i < 24; i++ )
		{
			var size = i % 4 == 0 ? Rng.Float( 18f, 36f ) : Rng.Float( 5f, 14f );
			var chunk = new DebrisChunk { Name = "Bow Debris", Size = size, Trail = i % 4 == 0 };
			root.AddChild( chunk );
			chunk.GlobalPosition = bow + Rng.InSphere( 6f ).Flat() + Vector3.Up;
			chunk.AddChild( i % 4 == 0 ? DiveCrater.Boulder( size / 110f, new Color( 0.55f, 0.5f, 0.4f ) ) : new MeshInstance3D { Mesh = Shapes.Box, Scale = Vector3.One * size * U.In, MaterialOverride = rock } );
			chunk.Velocity = (Rng.InSphere( 1f ).Flat() * Rng.Float( 300f, 1000f )) + Vector3.Up * Rng.Float( 1200f, 2600f );
			chunk.Spin = Rng.InSphere( 1f ) * Rng.Float( 5f, 14f );
			Fx.Expire( chunk, Rng.Float( 8f, 12f ) );
		}
		for ( var i = 0; i < 80; i++ )
			WaterBubble.Create( bow + Rng.InSphere( 10f ).Flat() + Vector3.Up * Rng.Float( 0f, 8f ), Rng.Float( 0.4f, 1.4f ), 0f, Rng.Float( 2f, 4f ) );
	}

	/// <summary> A touch down after the hit: a boom, a jolt for everyone, a sand ring, a puff of bubbles. </summary>
	void Thud( float power )
	{
		var at = GlobalPosition;
		Sfx.Play( "dive_impact", at, power, 0.5f );
		foreach ( var p in PlayerSurvivor.All ) p.Juice?.Shake( 0.6f * power );
		if ( GetTree().CurrentScene is { } scene ) ShockRing.Send( scene, at + GlobalBasis * new Vector3( 0f, 0f, 2f ), 22f, 30f * power, 0f, 0f, this, sand: true );
		for ( var i = 0; i < 30 * power; i++ )
			WaterBubble.Create( at + GlobalBasis * new Vector3( Rng.Float( -22f, 22f ), Rng.Float( 0f, 2f ), Rng.Float( 0f, 4f ) ), Rng.Float( 0.3f, 0.9f ), 0f, Rng.Float( 1.5f, 3f ) );
	}

	/// <summary> The hole opens as the statue slides off it; walking onto it drops you in. </summary>
	void HoleProcess( float dt )
	{
		var t = (float)born;
		var open = Mathf.Clamp( (t - AbyssStatue.SlideTime * 0.3f) / (AbyssStatue.SlideTime * 0.7f), 0f, 1f );
		swirl.Rotation = new Vector3( 0f, t * 0.5f, 0f );
		glow.LightEnergy = 1.4f * open + 0.3f * MathF.Sin( t * 2f ) * open;
		if ( open > 0f && Rng.Float() < dt * 6f ) WaterBubble.Create( GlobalPosition + Rng.OnSphere().Flat().SafeNormal() * Rng.Float( 0f, HoleRadius * 0.8f ) + Vector3.Up * 0.2f, Rng.Float( 0.2f, 0.6f ), 0f, Rng.Float( 1f, 2f ) );
		if ( PlayerSurvivor.Local is { IsAlive: true } me && me.Controller is { } c && InReach( c ) && c.GlobalPosition.Flat().DistanceTo( GlobalPosition.Flat() ) < HoleRadius * 0.75f ) Take( c );
	}

	/// <summary> Into the beam: a fade to a loading screen, and out the other side in the next area, where its first wave begins. </summary>
	public void Take( PlayerController controller, bool fromHost = false )
	{
		if ( taking ) return;
		// Online the host takes everyone through together: a joiner asks it to.
		if ( Net.IsClient && !fromHost ) { Net.Instance?.RequestTeleport(); return; }
		if ( Net.IsHost ) Net.Instance?.SendTeleportAll();
		taking = true;
		Sfx.Play2D( "surge", 1f );
		Sfx.Play2D( "beam_fire", 0.8f, 1.3f );
		// Fade to black, show the loading screen, build the next area behind it, then fade back in.
		var fade = new ColorRect { Color = new Color( 0f, 0f, 0f, 0f ), MouseFilter = Control.MouseFilterEnum.Ignore };
		fade.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		var layer = new CanvasLayer { Layer = 50, Name = "Teleport Fade" };
		GetTree().CurrentScene.AddChild( layer );
		layer.AddChild( fade );
		var loading = new LoadingScreen
		{
			Name = "Loading",
			Destination = Areas.NextName,
			Modulate = new Color( 1f, 1f, 1f, 0f ),
		};
		layer.AddChild( loading );
		controller.UseInputControls = false;
		var tween = layer.CreateTween();
		tween.TweenProperty( fade, "color:a", 1f, 0.3f );
		tween.TweenProperty( loading, "modulate:a", 1f, 0.25f );
		tween.TweenCallback( Callable.From( () => loading.Progress = 0.35f ) );
		tween.TweenInterval( 0.35f );   // drawn on screen before the build holds up the frames
		tween.TweenCallback( Callable.From( () =>
		{
			if ( !IsInstanceValid( this ) ) return;   // freed meanwhile (a restart): stay in this area
			var level = GetTree().CurrentScene as Node3D;
			Areas.Next( level, controller );
			loading.Progress = 1f;
			QueueFree();
		} ) );
		tween.TweenInterval( 0.9f );
		tween.TweenProperty( loading, "modulate:a", 0f, 0.35f );
		tween.TweenProperty( fade, "color:a", 0f, 0.6f );
		tween.TweenCallback( Callable.From( () =>
		{
			controller.UseInputControls = true;
			layer.QueueFree();
		} ) );
	}
}
