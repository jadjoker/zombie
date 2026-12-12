using Godot;

/// <summary>
/// The rebuild station (friendslop, user's ask 12/11, #98): replaces hold-E revive. One per stage, a few metres from
/// where the team respawns (it moves with them to the next area). A downed robot carried or thrown onto its pad is
/// welded back together by two robot arms in <see cref="RebuildTime"/> and gets up with <see cref="RebuildShare"/> of its
/// health. A tall beam marks it from across the map. The downed robot's own machine decides (it knows where it is);
/// every machine animates the arms and plays the ding when a robot on the pad gets up. Online only.
/// </summary>
public partial class RebuildStation : Node3D
{
	public const float Radius = 1.9f, RebuildTime = 1.2f, RebuildShare = 0.5f, Offset = 4.5f, HelpWindow = 4f;
	public static RebuildStation Current { get; private set; }
	/// <summary> Tests: robots rebuilt here (seen on this machine). </summary>
	public static int Rebuilt;
	/// <summary> Where the pad's middle is now. </summary>
	public static Vector3? At => Current is { } s && IsInstanceValid( s ) && s.Visible ? s.GlobalPosition : null;

	int placedArea = -1;
	float placeTimer, work, clock;
	Node3D armA, armB;
	MeshInstance3D beam, tipA, tipB;
	OmniLight3D light;
	readonly Dictionary<PlayerSurvivor, bool> onPad = new();
	static readonly Color Steel = new( 0.32f, 0.36f, 0.42f ), Gold = new( 1f, 0.72f, 0.2f ), Glow = new( 0.4f, 0.85f, 1f );

	/// <summary> Is this point on the pad (a robot's feet or body). </summary>
	public static bool OnPad( Vector3 p ) => At is { } at && p.Flat().DistanceTo( at.Flat() ) < Radius && MathF.Abs( p.Y - at.Y ) < 2.5f;

	public static void Ensure( Node parent )
	{
		if ( Current is not null && IsInstanceValid( Current ) ) return;
		Current = new RebuildStation { Name = "Rebuild Station", TopLevel = true };
		parent.AddChild( Current );
	}

	public override void _ExitTree() { if ( Current == this ) Current = null; }

	public override void _Ready()
	{
		var steel = new StandardMaterial3D { AlbedoColor = Steel, Metallic = 0.5f, Roughness = 0.45f };
		var gold = new StandardMaterial3D { AlbedoColor = Gold, EmissionEnabled = true, Emission = Gold, EmissionEnergyMultiplier = 0.6f };
		var glow = new StandardMaterial3D { AlbedoColor = Glow, EmissionEnabled = true, Emission = Glow, EmissionEnergyMultiplier = 2.5f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		var haze = new StandardMaterial3D { AlbedoColor = Glow with { A = 0.13f }, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled, BlendMode = BaseMaterial3D.BlendModeEnum.Add };
		void Part( Node3D to, Mesh mesh, Material m, Vector3 at, Basis? b = null ) =>
			to.AddChild( new MeshInstance3D { Mesh = mesh, MaterialOverride = m, Transform = new Transform3D( b ?? Basis.Identity, at ) } );

		// The pad: a low steel disc with a gold rim and a glowing ring where the body goes.
		Part( this, new CylinderMesh { TopRadius = Radius, BottomRadius = Radius + 0.1f, Height = 0.18f, RadialSegments = 32 }, steel, new Vector3( 0f, 0.09f, 0f ) );
		Part( this, new TorusMesh { InnerRadius = Radius - 0.08f, OuterRadius = Radius + 0.04f, Rings = 32, RingSegments = 8 }, gold, new Vector3( 0f, 0.19f, 0f ) );
		Part( this, new TorusMesh { InnerRadius = 0.75f, OuterRadius = 0.85f, Rings = 28, RingSegments = 6 }, glow, new Vector3( 0f, 0.19f, 0f ) );
		// Two posts with a crossbar and the sign.
		foreach ( var x in new[] { -1f, 1f } )
			Part( this, new CylinderMesh { TopRadius = 0.1f, BottomRadius = 0.14f, Height = 2.6f, RadialSegments = 10 }, steel, new Vector3( x * (Radius + 0.15f), 1.3f, 0f ) );
		Part( this, new BoxMesh { Size = new Vector3( Radius * 2f + 0.6f, 0.22f, 0.22f ) }, steel, new Vector3( 0f, 2.6f, 0f ) );
		AddChild( new Label3D { Text = "REBUILD", FontSize = 96, PixelSize = 0.006f, Modulate = Gold, OutlineSize = 18, Billboard = BaseMaterial3D.BillboardModeEnum.FixedY, Position = new Vector3( 0f, 3.05f, 0f ) } );
		// The arms: hung from the crossbar, each a shoulder, a long forearm and a welding tip.
		Node3D Arm( float x, out MeshInstance3D tip )
		{
			var root = new Node3D { Position = new Vector3( x * 0.9f, 2.5f, 0f ) };
			AddChild( root );
			Part( root, new SphereMesh { Radius = 0.14f, Height = 0.28f }, gold, Vector3.Zero );
			Part( root, new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.07f, Height = 1.5f, RadialSegments = 8 }, steel, new Vector3( 0f, -0.75f, 0f ) );
			tip = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.07f, Height = 0.14f }, MaterialOverride = glow, Position = new Vector3( 0f, -1.55f, 0f ) };
			root.AddChild( tip );
			return root;
		}
		armA = Arm( -1f, out tipA );
		armB = Arm( 1f, out tipB );
		// The beam: seen from across the map.
		beam = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.6f, BottomRadius = 0.9f, Height = 18f, RadialSegments = 16, CapTop = false, CapBottom = false }, MaterialOverride = haze, Position = new Vector3( 0f, 9f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild( beam );
		light = new OmniLight3D { LightColor = Glow, LightEnergy = 1.2f, OmniRange = 5f, ShadowEnabled = false, Position = new Vector3( 0f, 1.5f, 0f ) };
		AddChild( light );
		Visible = false;
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		clock += dt;
		Visible = Net.Online || AutoTest.Requested && TestShow;
		if ( !Visible ) return;
		Place( dt );
		// Anyone downed on the pad: the arms get to work.
		var busy = false;
		foreach ( var s in PlayerSurvivor.All )
		{
			if ( s?.Controller is null || !IsInstanceValid( s ) ) continue;
			var on = s.Downed && OnPad( s.Controller.GlobalPosition );
			busy |= on;
			// Was down on the pad, now up: rebuilt (every machine sees it the same way).
			if ( onPad.TryGetValue( s, out var was ) && was && !s.Downed && !s.IsDead ) Done( s );
			onPad[s] = on;
		}
		work = MathX.Approach( work, busy ? 1f : 0f, dt * 4f );
		var swing = work * (0.55f + 0.12f * MathF.Sin( clock * 17f ));
		armA.Rotation = new Vector3( 0f, 0f, -swing );
		armB.Rotation = new Vector3( 0f, 0f, swing );
		var spark = busy && MathF.Sin( clock * 31f ) > 0.3f;
		tipA.Scale = tipB.Scale = Vector3.One * (spark ? 1.8f : 1f);
		light.LightEnergy = 1.2f + work * (spark ? 2.5f : 1f);
		if ( busy && spark && Rng.Float( 0f, 1f ) < dt * 12f ) TeamPlay.Sparks( (tipA.GlobalPosition + tipB.GlobalPosition) * 0.5f, Glow );
	}

	void Done( PlayerSurvivor s )
	{
		Rebuilt++;
		// The run's awards: this machine's robot brought them in.
		if ( PlayerSurvivor.Local is { } me && me != s && me.LastCarried == s && Clock.Now - me.LastCarriedAt < 30.0 ) RunAwards.Mine.Rebuilds++;
		var at = s.Controller.GlobalPosition + Vector3.Up * 0.9f;
		Sfx.Play( "rebuild_ding", at, 1f );
		PinballPopup.Show( at + Vector3.Up * 0.6f, "REBUILT!", Gold, 1f );
		TeamPlay.Sparks( at, Glow );
		TeamPlay.Sparks( at, Gold );
		if ( AutoTest.Requested ) GD.Print( $"[autotest] rebuild: {s.Controller.Name} rebuilt at the station" );
	}

	/// <summary> A few metres from where the team respawns in this area, on the navmesh (the same spot on every machine). </summary>
	void Place( float dt )
	{
		// Checked every couple of seconds (a new area, or the navmesh rebuilt since).
		placeTimer -= dt;
		if ( placedArea == SeaTerrain.Area && placeTimer > 0f ) return;
		placeTimer = 2f;
		if ( WaveDirector.Current is not { } director ) return;
		// The first open spot in rings around the respawn point (not on a shop machine, rock or wall).
		var home = director.RespawnBase();
		Vector3? found = null, fallback = null;
		for ( var ring = 0; ring < 3 && found is null; ring++ )
			for ( var i = 0; i < 8; i++ )
			{
				var angle = MathF.PI * 0.25f * (i + 0.5f);
				var want = home + new Vector3( MathF.Cos( angle ), 0f, MathF.Sin( angle ) ) * (Offset * 1.41f + ring * 2.5f);
				var spot = Nav.Closest( director, want );
				if ( spot.DistanceTo( want ) > 12f ) continue;   // the navmesh isn't there yet
				fallback ??= spot;
				if ( spot.Flat().DistanceTo( want.Flat() ) < 1.5f && SpaceFree( spot ) ) { found = spot; break; }
			}
		if ( (found ?? fallback) is not { } best ) return;
		var spot2 = best with { Y = best.Y - 0.05f };
		if ( placedArea != SeaTerrain.Area || spot2.DistanceTo( GlobalPosition ) > 0.3f ) GlobalPosition = spot2;
		placedArea = SeaTerrain.Area;
	}

	static readonly CylinderShape3D Room = new() { Radius = Radius + 0.4f, Height = 3f };

	/// <summary> Nothing solid (other than the ground) where the pad and posts go. </summary>
	bool SpaceFree( Vector3 at )
	{
		var query = new PhysicsShapeQueryParameters3D
		{
			Shape = Room,
			Transform = new Transform3D( Basis.Identity, at + Vector3.Up * 1.8f ),
			CollisionMask = Layers.World | Layers.Plant,
		};
		return GetWorld3D().DirectSpaceState.IntersectShape( query, 1 ).Count == 0;
	}

	/// <summary> Tests offline: show it anyway. </summary>
	public static bool TestShow;
}
