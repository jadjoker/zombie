using Godot;

/// <summary>
/// The robot picker's stage (user's ask 12/3: "a turntable ... in the charging tanks ... robots dancing in the tanks as
/// you're selecting"): a ring of glass charging tanks on a turntable in its own little world, one robot in each. The
/// picked tank turns to the front, wakes its robot and it dances; the rest hang asleep, charging. ClassPicker draws it
/// full screen behind its few words and buttons.
/// </summary>
public partial class PickerStage : SubViewportContainer
{
	const float Radius = 4.4f;
	static float Step => MathF.Tau / RobotClass.All.Length;

	SubViewport view;
	Node3D ring;
	PickerTank[] tanks;
	float angle, targetAngle, time;
	public int Selected { get; private set; }

	/// <summary> The turntable has (nearly) stopped on the picked tank. </summary>
	public bool Settled => MathF.Abs( targetAngle - angle ) < 0.02f;

	public override void _Ready()
	{
		Name = "Picker Stage";
		Stretch = true;
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset( LayoutPreset.FullRect );
		view = new SubViewport
		{
			OwnWorld3D = true, TransparentBg = false, ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, PhysicsObjectPicking = false,
		};
		AddChild( view );
		var world = new Node3D { Name = "Tank Room" };
		view.AddChild( world );
		Room( world );
		ring = new Node3D { Name = "Turntable" };
		world.AddChild( ring );
		Turntable( ring );
	}

	/// <summary> The tanks and robots are made the first time the picker opens (not with every level). </summary>
	void Fill()
	{
		if ( tanks is not null ) return;
		tanks = new PickerTank[RobotClass.All.Length];
		for ( var i = 0; i < tanks.Length; i++ )
		{
			var a = i * Step;
			var tank = new PickerTank( RobotClass.All[i], i ) { Name = RobotClass.All[i].Name };
			ring.AddChild( tank );
			tank.Transform = new Transform3D( new Basis( Vector3.Up, a ), new Vector3( MathF.Sin( a ), 0f, MathF.Cos( a ) ) * Radius );
			tanks[i] = tank;
		}
	}

	/// <summary> The tank of this robot (null until the picker first opens). </summary>
	public PickerTank Tank( int index ) => tanks is not null && index >= 0 && index < tanks.Length ? tanks[index] : null;

	/// <summary> Running only while the picker is up. </summary>
	public void SetLive( bool live )
	{
		if ( live ) Fill();
		Visible = live;
		view.RenderTargetUpdateMode = live ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
		SetProcess( live );
	}

	/// <summary> Turns the picked tank to the front (the short way round), or straight there with `snap`. </summary>
	public void Select( int index, bool snap = false )
	{
		var n = RobotClass.All.Length;
		index = ((index % n) + n) % n;
		var steps = index - Selected;
		if ( steps > n / 2 ) steps -= n;
		if ( steps < -n / 2 ) steps += n;
		Selected = index;
		targetAngle -= steps * Step;
		if ( snap ) { angle = targetAngle; foreach ( var t in tanks ) t.Wake( t.Index == index, true ); }
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.05f );
		time += dt;
		// The turntable glides round and settles (a critically damped ease, quick at first).
		angle += (targetAngle - angle) * (1f - MathF.Exp( -dt * 7f ));
		ring.Rotation = new Vector3( 0f, angle, 0f );
		foreach ( var t in tanks ) t.Wake( t.Index == Selected && MathF.Abs( targetAngle - angle ) < 0.25f );
		foreach ( var t in tanks ) t.Tick( time, dt );
	}

	static readonly Color Wood = new( 0.55f, 0.37f, 0.21f ), WoodDark = new( 0.36f, 0.23f, 0.13f ), WoodPale = new( 0.68f, 0.5f, 0.32f );
	static readonly Color LampColour = new( 1f, 0.85f, 0.5f );

	/// <summary> A wooden room like the dock house inside: plank floor and walls, beams, a few warm lamps; a camera on the front tank. </summary>
	static void Room( Node3D world )
	{
		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color( 0.05f, 0.035f, 0.025f ),
			AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color( 1f, 0.82f, 0.62f ), AmbientLightEnergy = 0.38f,
			TonemapMode = Godot.Environment.ToneMapper.Filmic, GlowEnabled = true, GlowIntensity = 0.3f, GlowBloom = 0f, GlowHdrThreshold = 1.1f,
		};
		world.AddChild( new WorldEnvironment { Environment = env } );
		var camera = new Camera3D { Name = "Picker Camera", Fov = 39f, Current = true };
		world.AddChild( camera );
		var eye = new Vector3( 0f, 2.35f, Radius + 8.1f );
		var at = new Vector3( 0f, 1.0f, Radius );
		camera.GlobalTransform = new Transform3D( Basis.LookingAt( at - eye, Vector3.Up ), eye );
		var key = new DirectionalLight3D { LightEnergy = 0.45f, LightColor = new Color( 1f, 0.9f, 0.75f ), ShadowEnabled = true };
		world.AddChild( key );
		key.GlobalTransform = new Transform3D( Basis.LookingAt( new Vector3( -0.4f, -1f, -0.7f ), Vector3.Up ), Vector3.Zero );
		var spot = new SpotLight3D { LightEnergy = 4f, SpotRange = 7f, SpotAngle = 24f, LightColor = LampColour, ShadowEnabled = false };
		world.AddChild( spot );
		spot.GlobalTransform = new Transform3D( Basis.LookingAt( Vector3.Down, Vector3.Forward ), new Vector3( 0f, 5.8f, Radius + 0.3f ) );

		Material Plank( Color c ) => new StandardMaterial3D { AlbedoColor = c, Roughness = 0.85f };
		var wood = Plank( Wood ); var dark = Plank( WoodDark ); var pale = Plank( WoodPale );
		// Floor planks running across the view, every third paler (as on the pier).
		for ( var i = 0; i < 46; i++ )
		{
			var z = -16.5f + i * 0.72f;
			GunKit.Box( world, new Vector3( 0f, -0.06f, z ), new Vector3( 34f, 0.1f, 0.68f ), i % 3 == 0 ? pale : wood );
		}
		// Walls of upright planks in a ring round the turntable, with a dark sill and top rail.
		const float wall = 16f, high = 8f;
		const int planks = 130;
		for ( var i = 0; i < planks; i++ )
		{
			var a = i / (float)planks * MathF.Tau;
			var p = new Vector3( MathF.Sin( a ), 0f, MathF.Cos( a ) ) * wall;
			var plank = GunKit.Box( world, p + Vector3.Up * high * 0.5f, new Vector3( MathF.Tau * wall / planks - 0.03f, high, 0.12f ), i % 3 == 0 ? pale : wood );
			plank.Rotation = new Vector3( 0f, a, 0f );
		}
		GunKit.Part( world, new CylinderMesh { TopRadius = wall - 0.08f, BottomRadius = wall - 0.08f, Height = 0.35f, RadialSegments = 64, CapTop = false, CapBottom = false }, dark, new Vector3( 0f, 0.17f, 0f ) );
		// Ceiling beams and the dark roof above them.
		foreach ( var x in new[] { -9f, -4.5f, 0f, 4.5f, 9f } ) GunKit.Box( world, new Vector3( x, high - 0.2f, 0f ), new Vector3( 0.35f, 0.4f, wall * 2f ), dark );
		GunKit.Box( world, new Vector3( 0f, high + 0.05f, 0f ), new Vector3( wall * 2.2f, 0.1f, wall * 2.2f ), dark );
		// A few hanging lamps (the dock's warm bulbs).
		var bulb = new StandardMaterial3D { AlbedoColor = LampColour, EmissionEnabled = true, Emission = LampColour, EmissionEnergyMultiplier = 2f };
		foreach ( var p in new[] { new Vector3( -6.5f, 5f, 2f ), new Vector3( 6.5f, 5f, 2f ), new Vector3( 0f, 5.2f, -6f ) } )
		{
			GunKit.Rod( world, p, p with { Y = high - 0.4f }, 0.015f, dark, 4 );
			GunKit.Ball( world, p, 0.12f, bulb );
			var lamp = new OmniLight3D { LightColor = LampColour, LightEnergy = 1f, OmniRange = 7f, ShadowEnabled = false };
			world.AddChild( lamp );
			lamp.Position = p + Vector3.Down * 0.2f;
		}
	}

	/// <summary> The turntable: a round dark wood platform with a pale rim. </summary>
	static void Turntable( Node3D ring )
	{
		var dark = new StandardMaterial3D { AlbedoColor = WoodDark, Roughness = 0.8f };
		var pale = new StandardMaterial3D { AlbedoColor = WoodPale, Roughness = 0.8f };
		GunKit.Part( ring, new CylinderMesh { TopRadius = Radius + 1.2f, BottomRadius = Radius + 1.25f, Height = 0.16f, RadialSegments = 64 }, dark, Vector3.Zero );
		GunKit.Part( ring, new TorusMesh { InnerRadius = Radius + 1.14f, OuterRadius = Radius + 1.24f, Rings = 64, RingSegments = 6 }, pale, new Vector3( 0f, 0.07f, 0f ) );
	}
}

/// <summary> One charging tank with its robot: asleep and charging, or awake and dancing (each robot has its own dance). </summary>
public partial class PickerTank : Node3D
{
	public readonly int Index;
	readonly RobotClass robot;
	readonly Color tint;
	Skeleton3D skeleton;
	Node3D model;
	OmniLight3D light;
	MeshInstance3D[] sweeps;
	MeshInstance3D chargeBar;
	readonly List<ShaderMaterial> eyes = new();
	Quaternion[] restLocal, restGlobal;
	Vector3 pelvisRest;
	Basis pelvisParent;
	float awake, wantAwake;

	public RobotClass Robot => robot;
	List<MeshInstance3D> meshes;
	readonly List<Mesh> baseMeshes = new();
	readonly List<Node> gear = new();
	RobotLooks.Look? dressedAs;

	/// <summary> Dresses the robot in a look (RobotLooks): its hat, costume and antenna as picked. Captain-Bot always wears its uniform. </summary>
	public void Dress( RobotLooks.Look look )
	{
		if ( look == dressedAs || meshes is null ) return;
		dressedAs = look;
		var top = look.Antenna == RobotLooks.Antenna.Top;
		for ( var i = 0; i < meshes.Count; i++ ) meshes[i].Mesh = top ? baseMeshes[i] : RobotAntenna.Trimmed( baseMeshes[i] );
		PlayerRig.PaintRobot( meshes, robot.Paint ?? CharacterSkins.Current );
		eyes.Clear();
		foreach ( var mesh in meshes )
			for ( var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++ )
				if ( mesh.GetSurfaceOverrideMaterial( i ) is ShaderMaterial eye ) eyes.Add( eye );
		foreach ( var g in gear ) if ( IsInstanceValid( g ) ) g.QueueFree();
		gear.Clear();
		if ( skeleton is null ) return;
		// The rig's gear is built facing -Z; this model faces +Z.
		var rigFrame = new Transform3D( model.Basis * (new Basis( Vector3.Up, MathF.PI ) * Basis.FromScale( Vector3.One * 2.54f )).Inverse(), model.Position );
		var k = rigFrame.AffineInverse() * model.Transform * (model.GlobalTransform.AffineInverse() * skeleton.GlobalTransform);
		Node3D On( string bone, Vector3 offset ) => PlayerRig.GearOn( skeleton, k, bone, offset, gear );
		if ( robot.Paint == "Captain" ) PlayerRig.DressCaptain( On );
		if ( robot == RobotClass.HookBot ) HookHand.OnArm( skeleton, k, gear );   // his left hand is a hook (HookWrist folds the hand)
		if ( look.Costume ) RobotOutfits.Dress( robot.Id, On );
		if ( look.Hat ) PlayerRig.DressHat( robot.Id, On );
		RobotAntenna.Ears( meshes, On, look.Antenna );
	}

	public PickerTank( RobotClass robot, int index )
	{
		this.robot = robot;
		Index = index;
		tint = robot.Tint;
	}

	public override void _Ready()
	{
		var steel = GunKit.Paint( new Color( 0.2f, 0.22f, 0.26f ), 0.3f, 0.85f );
		var dark = GunKit.Paint( new Color( 0.07f, 0.08f, 0.1f ), 0.5f, 0.6f );
		var glow = GunKit.Paint( tint, 0.4f, 0f, 1.1f );
		// The base with its lit ring, the lid and four struts.
		GunKit.Part( this, new CylinderMesh { TopRadius = 0.97f, BottomRadius = 1.05f, Height = 0.32f, RadialSegments = 32 }, steel, new Vector3( 0f, 0.16f, 0f ) );
		GunKit.Part( this, new TorusMesh { InnerRadius = 0.9f, OuterRadius = 0.94f, Rings = 48, RingSegments = 6 }, glow, new Vector3( 0f, 0.33f, 0f ) );
		GunKit.Part( this, new CylinderMesh { TopRadius = 0.82f, BottomRadius = 1.01f, Height = 0.3f, RadialSegments = 32 }, steel, new Vector3( 0f, 2.98f, 0f ) );
		for ( var i = 0; i < 4; i++ )
		{
			var a = (i + 0.5f) * MathF.Tau / 4f;
			var at = new Vector3( MathF.Sin( a ), 0f, MathF.Cos( a ) ) * 0.97f;
			GunKit.Rod( this, at + Vector3.Up * 0.3f, at + Vector3.Up * 2.86f, 0.028f, steel, 8 );
		}
		// The charge readout on the front of the base: a dark slot with a bar that fills (full when awake).
		GunKit.Box( this, new Vector3( 0f, 0.17f, 1.025f ), new Vector3( 0.46f, 0.1f, 0.03f ), dark, 0f ).Rotation = new Vector3( -0.24f, 0f, 0f );
		chargeBar = GunKit.Box( this, new Vector3( 0f, 0.17f, 1.042f ), new Vector3( 0.42f, 0.06f, 0.012f ), glow, 0f );
		chargeBar.Rotation = new Vector3( -0.24f, 0f, 0f );

		// The robot, facing out, in its robot's paint.
		model = GD.Load<PackedScene>( PlayerRig.RobotModel ).Instantiate<Node3D>();
		AddChild( model );
		model.Transform = new Transform3D( Basis.FromScale( Vector3.One * 2.54f ), new Vector3( 0f, 0.34f, 0f ) );
		meshes = model.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().ToList();
		foreach ( var mesh in meshes ) { baseMeshes.Add( mesh.Mesh ); mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; }
		skeleton = model.FindChildren( "*", "Skeleton3D", true, false ).OfType<Skeleton3D>().FirstOrDefault();
		if ( skeleton is not null )
		{
			var n = skeleton.GetBoneCount();
			restLocal = new Quaternion[n];
			restGlobal = new Quaternion[n];
			for ( var b = 0; b < n; b++ )
			{
				restLocal[b] = skeleton.GetBoneRest( b ).Basis.GetRotationQuaternion();
				restGlobal[b] = skeleton.GetBoneGlobalRest( b ).Basis.GetRotationQuaternion();
			}
			pelvisRest = skeleton.GetBoneRest( Pelvis ).Origin;
			pelvisParent = skeleton.GetBoneGlobalRest( skeleton.GetBoneParent( Pelvis ) ).Basis.Orthonormalized();
		}
		if ( robot == RobotClass.HookBot && skeleton is not null ) skeleton.AddChild( new HookWrist { Name = "Hook Wrist" } );
		Dress( RobotLooks.Chosen( robot.Id ) );

		// The glass, a faint charge in the water, rings of light sweeping up and bubbles.
		var glass = new StandardMaterial3D
		{
			AlbedoColor = new Color( 0.75f, 0.92f, 1f, 0.08f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.04f,
			MetallicSpecular = 1f, RimEnabled = true, Rim = 1f, RimTint = 0.1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		GunKit.Part( this, new CylinderMesh { TopRadius = GlassRadius + 0.02f, BottomRadius = GlassRadius + 0.02f, Height = 2.5f, RadialSegments = 40, CapTop = false, CapBottom = false }, glass, new Vector3( 0f, 1.58f, 0f ), null, "Glass" );
		var water = new StandardMaterial3D
		{
			AlbedoColor = tint with { A = 0.025f }, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Front,
		};
		GunKit.Part( this, new CylinderMesh { TopRadius = GlassRadius, BottomRadius = GlassRadius, Height = 2.46f, RadialSegments = 32 }, water, new Vector3( 0f, 1.58f, 0f ), null, "Charge" );
		var sweep = new StandardMaterial3D
		{
			AlbedoColor = tint with { A = 0.35f }, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			EmissionEnabled = true, Emission = tint, EmissionEnergyMultiplier = 0.6f,
		};
		sweeps = new MeshInstance3D[1];
		for ( var i = 0; i < sweeps.Length; i++ )
		{
			sweeps[i] = GunKit.Part( this, new TorusMesh { InnerRadius = GlassRadius - 0.005f, OuterRadius = GlassRadius + 0.01f, Rings = 40, RingSegments = 4 }, sweep, Vector3.Up, null, "Sweep" );
			sweeps[i].Transparency = 1f;
		}
		var bubble = new StandardMaterial3D
		{
			AlbedoColor = new Color( 0.9f, 0.97f, 1f, 0.3f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		};
		var bubbles = new CpuParticles3D
		{
			Name = "Bubbles", Amount = 7, Lifetime = 3.2, Preprocess = 3.2, Mesh = new SphereMesh { Radius = 0.018f, Height = 0.036f, RadialSegments = 6, Rings = 3 },
			EmissionShape = CpuParticles3D.EmissionShapeEnum.Ring, EmissionRingRadius = 0.7f, EmissionRingInnerRadius = 0.05f, EmissionRingHeight = 0.02f, EmissionRingAxis = Vector3.Up,
			Direction = Vector3.Up, Spread = 6f, Gravity = new Vector3( 0f, 0.18f, 0f ), InitialVelocityMin = 0.35f, InitialVelocityMax = 0.6f,
			ScaleAmountMin = 0.6f, ScaleAmountMax = 1.4f, MaterialOverride = bubble, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			LocalCoords = true,
		};
		AddChild( bubbles );
		bubbles.Position = new Vector3( 0f, 0.4f, 0f );
		light = new OmniLight3D { LightColor = tint, LightEnergy = 0.8f, OmniRange = 2.1f, ShadowEnabled = false };
		AddChild( light );
		light.Position = new Vector3( 0f, 1.6f, 0.25f );
	}

	/// <summary> Wake (dance) or sleep; `now` without the ease (opening the picker). </summary>
	public void Wake( bool on, bool now = false )
	{
		wantAwake = on ? 1f : 0f;
		if ( now ) awake = wantAwake;
	}

	public void Tick( float time, float dt )
	{
		if ( skeleton is null ) return;
		// It boots up a little slower than it nods off.
		awake = Mathf.MoveToward( awake, wantAwake, dt * (wantAwake > awake ? 1.8f : 2.6f) );
		var on = awake * awake * (3f - 2f * awake);
		var phase = Index * 1.7f;
		// Rings of charge sweep up the tank (faster when it's awake), and the readout fills.
		for ( var i = 0; i < sweeps.Length; i++ )
		{
			var u = (time * (0.2f + 0.25f * on) + i * 0.5f + phase) % 1f;
			sweeps[i].Position = new Vector3( 0f, 0.4f + u * 2.35f, 0f );
			sweeps[i].Transparency = 1f - MathF.Sin( u * MathF.PI ) * (0.25f + 0.45f * on);
		}
		var charge = Mathf.Lerp( 0.25f + 0.6f * ((time * 0.13f + phase) % 1f), 1f, on );
		chargeBar.Scale = new Vector3( MathF.Max( 0.02f, charge ), 1f, 1f );
		chargeBar.Position = new Vector3( -0.21f * (1f - charge), 0.17f, 1.042f );
		light.LightEnergy = 0.25f + 1.1f * on;
		foreach ( var e in eyes ) e.SetShaderParameter( "glow_strength", 0.5f + 2.2f * on );

		var asleep = Asleep( time + phase );
		var pose = on <= 0f ? asleep : Pose.Lerp( asleep, Dance( robot, time ), on );
		// Asleep it floats in the water a little; awake it stands and dances on the base.
		model.Position = new Vector3( 0f, 0.34f + (1f - on) * (0.05f + 0.025f * MathF.Sin( (time + phase) * 1.1f )), 0f );
		Apply( pose );
	}

	/// <summary> Inside of the glass (m from the tank's middle), and the underside of the lid. </summary>
	public const float GlassRadius = 0.95f, LidBottom = 2.85f;

	/// <summary>
	/// Tests: the robot's dance at `time`, fully awake: how far out from the tank's middle its arms and legs reach (each
	/// bone plus the bulk of the part round it) and how high anything comes. Leaves it posed.
	/// </summary>
	public int WidestBone;

	public (float Reach, float Top) Clearance( float time )
	{
		if ( skeleton is null ) return (0f, 0f);
		model.Position = new Vector3( 0f, 0.34f, 0f );
		Apply( Dance( robot, time ) );
		skeleton.ForceUpdateAllBoneTransforms();
		var reach = 0f; var top = 0f;
		var toTank = GlobalTransform.AffineInverse() * skeleton.GlobalTransform;
		for ( var b = 1; b < skeleton.GetBoneCount(); b++ )
		{
			// The hands and feet stick out past their bones; the shoulder balls are wide; the head has its antenna.
			var bulk = b is 6 or 9 ? 0.15f : b is 4 or 7 ? 0.17f : b is 5 or 8 ? 0.11f : b is 12 or 15 ? 0.14f : 0.1f;
			var at = toTank * skeleton.GetBoneGlobalPose( b ).Origin;
			var r = new Vector2( at.X, at.Z ).Length() + bulk;
			if ( r > reach ) { reach = r; WidestBone = b; }
			top = MathF.Max( top, at.Y + (b == Head ? 0.75f : bulk) );
		}
		return (reach, top);
	}

	// ---- the dances ----

	/// <summary> One frame of a dance: how far each joint turns from standing (radians; pelvis moves in metres of the model). </summary>
	public struct Pose
	{
		public float Drop, Sway, HipYaw, HipRoll, SpinePitch, SpineYaw, SpineRoll, HeadPitch, HeadYaw, HeadRoll;
		public float LFwd, LOut, LTwist, LElbow, RFwd, ROut, RTwist, RElbow, LKick, RKick, Hop;

		public static Pose Lerp( in Pose a, in Pose b, float t )
		{
			float L( float x, float y ) => x + (y - x) * t;
			return new Pose
			{
				Drop = L( a.Drop, b.Drop ), Sway = L( a.Sway, b.Sway ), HipYaw = L( a.HipYaw, b.HipYaw ), HipRoll = L( a.HipRoll, b.HipRoll ),
				SpinePitch = L( a.SpinePitch, b.SpinePitch ), SpineYaw = L( a.SpineYaw, b.SpineYaw ), SpineRoll = L( a.SpineRoll, b.SpineRoll ),
				HeadPitch = L( a.HeadPitch, b.HeadPitch ), HeadYaw = L( a.HeadYaw, b.HeadYaw ), HeadRoll = L( a.HeadRoll, b.HeadRoll ),
				LFwd = L( a.LFwd, b.LFwd ), LOut = L( a.LOut, b.LOut ), LTwist = L( a.LTwist, b.LTwist ), LElbow = L( a.LElbow, b.LElbow ),
				RFwd = L( a.RFwd, b.RFwd ), ROut = L( a.ROut, b.ROut ), RTwist = L( a.RTwist, b.RTwist ), RElbow = L( a.RElbow, b.RElbow ),
				LKick = L( a.LKick, b.LKick ), RKick = L( a.RKick, b.RKick ), Hop = L( a.Hop, b.Hop ),
			};
		}
	}

	const float Bpm = 116f;
	static float Sin( float beats ) => MathF.Sin( beats * MathF.Tau );
	static float Cos( float beats ) => MathF.Cos( beats * MathF.Tau );
	/// <summary> 1 on the beat, easing to 0 between. </summary>
	static float OnBeat( float beats ) => 0.5f + 0.5f * Cos( beats );
	static float Smooth( float x ) { x = Math.Clamp( x, 0f, 1f ); return x * x * (3f - 2f * x); }

	/// <summary> Powered down: head bowed, arms loose, breathing. </summary>
	static Pose Asleep( float t ) => new()
	{
		HeadPitch = 0.42f + 0.03f * MathF.Sin( t * 1.3f ), SpinePitch = 0.12f + 0.02f * MathF.Sin( t * 1.3f ),
		LFwd = 0.12f, LOut = 0.06f, LElbow = 0.3f, RFwd = 0.1f, ROut = 0.08f, RElbow = 0.28f, LKick = 0.06f,
	};

	/// <summary> Each robot's own dance, to the same beat. </summary>
	static Pose Dance( RobotClass robot, float time )
	{
		var b = time * Bpm / 60f;
		return robot.Id switch
		{
			"vacbot" => RobotDance( b ),
			"tridentbot" => Disco( b ),
			"hookbot" => Sprinkler( b ),
			"eelbot" => Electric( b ),
			"chefbot" => Stir( b ),
			"pinballbot" => Flippers( b ),
			"krakenbot" => Tentacles( b ),
			"captainbot" => Hornpipe( b ),
			_ => Groove( b ),
		};
	}

	/// <summary> Ram-Bot: a bouncing two-step with the elbows pumping. </summary>
	static Pose Groove( float b ) => new()
	{
		Drop = 0.035f * OnBeat( b ), HeadPitch = 0.14f * OnBeat( b ) - 0.04f, Sway = 0.025f * Sin( b * 0.5f ),
		SpineYaw = 0.22f * Sin( b * 0.5f ), HipYaw = -0.1f * Sin( b * 0.5f ), SpineRoll = -0.05f * Sin( b * 0.5f ),
		LFwd = 0.55f + 0.45f * Sin( b * 0.5f ), LElbow = 1.6f, LOut = 0.18f,
		RFwd = 0.55f - 0.45f * Sin( b * 0.5f ), RElbow = 1.6f, ROut = 0.18f,
	};

	/// <summary> Vac-Bot: the robot (what else), snapping from pose to pose every half beat. </summary>
	static readonly Pose[] RobotKeys =
	{
		new() { LFwd = 0.3f, LElbow = 1.57f, RFwd = 0.3f, RElbow = 1.57f },
		new() { LFwd = 1.35f, LElbow = 0.9f, RFwd = 0.3f, RElbow = 1.57f, HeadYaw = 0.45f },
		new() { LFwd = 0.3f, LElbow = 1.57f, RFwd = 1.35f, RElbow = 0.9f, HeadYaw = -0.45f },
		new() { LFwd = 0.3f, LElbow = 1.57f, RFwd = 0.3f, RElbow = 1.57f, SpineYaw = 0.5f, HeadYaw = 0.3f, Drop = 0.03f },
		new() { LFwd = 0.3f, LElbow = 1.57f, RFwd = 0.3f, RElbow = 1.57f, SpineYaw = -0.5f, HeadYaw = -0.3f, Drop = 0.03f },
		new() { LFwd = 1.4f, LElbow = 0.55f, RFwd = 1.4f, RElbow = 0.55f, HeadPitch = -0.15f },
		new() { LOut = 0.95f, LTwist = 1.57f, LElbow = 1.8f, ROut = 0.95f, RTwist = 1.57f, RElbow = 1.57f, Drop = 0.04f },
		new() { LFwd = 0.2f, LElbow = 0.4f, RFwd = 0.2f, RElbow = 0.4f, HeadRoll = 0.3f },
	};

	static Pose RobotDance( float b )
	{
		var slot = b * 2f;
		var k = (int)MathF.Floor( slot );
		var from = RobotKeys[((k - 1) % RobotKeys.Length + RobotKeys.Length) % RobotKeys.Length];
		var to = RobotKeys[(k % RobotKeys.Length + RobotKeys.Length) % RobotKeys.Length];
		return Pose.Lerp( from, to, Smooth( (slot - k) / 0.18f ) );
	}

	/// <summary> Trident-Bot: the disco point, up to the sky and down across, hand on hip. </summary>
	static Pose Disco( float b )
	{
		var up = Smooth( 0.5f + 0.5f * Sin( b * 0.5f - 0.125f ) * 1.6f );
		return new Pose
		{
			ROut = Mathf.Lerp( -0.25f, 0.32f, up ), RFwd = Mathf.Lerp( 0.7f, 2.7f, up ), RElbow = 0.35f,
			LOut = 0.75f, LFwd = -0.35f, LTwist = -1.2f, LElbow = 1.7f,
			HeadYaw = Mathf.Lerp( 0.25f, -0.35f, up ), HeadPitch = Mathf.Lerp( 0.25f, -0.3f, up ),
			Sway = 0.04f * Sin( b * 0.5f ), HipRoll = 0.09f * Sin( b * 0.5f ), SpineRoll = -0.12f * Sin( b * 0.5f ), Drop = 0.02f * OnBeat( b ),
		};
	}

	/// <summary> Hook-Bot: the sprinkler, ticking round in steps and sweeping back. </summary>
	static Pose Sprinkler( float b )
	{
		var u = (b / 8f) % 1f;
		var turn = u < 0.75f ? MathF.Floor( u / 0.75f * 6f ) / 5f : 1f - (u - 0.75f) / 0.25f;
		var yaw = -0.6f + 1.2f * turn;
		return new Pose
		{
			SpineYaw = yaw, HeadYaw = yaw * 0.4f, HipYaw = yaw * 0.25f,
			LOut = 1.3f, LTwist = 1.5f, LElbow = 2.2f, LFwd = 0.2f,
			RFwd = 1.5f, ROut = 0.1f, RElbow = 0.25f,
			Drop = 0.025f * OnBeat( b * 2f ), LKick = 0.1f,
		};
	}

	/// <summary> Eel-Bot: a body wave from the hips up, arms buzzing. </summary>
	static Pose Electric( float b )
	{
		var w = b * 0.5f;
		return new Pose
		{
			Sway = 0.035f * Sin( w ), SpineRoll = -0.16f * Sin( w - 0.12f ), HeadRoll = 0.2f * Sin( w - 0.25f ),
			SpinePitch = 0.1f * Sin( b * 0.5f + 0.25f ), HeadPitch = -0.12f * Sin( b * 0.5f ),
			LFwd = 0.9f + 0.12f * Sin( b * 4f ), LOut = 0.35f, LElbow = 0.8f + 0.25f * Sin( b * 4f + 0.3f ),
			RFwd = 0.9f + 0.12f * Sin( b * 4f + 0.5f ), ROut = 0.35f, RElbow = 0.8f + 0.25f * Sin( b * 4f + 0.8f ),
			Drop = 0.03f * OnBeat( b ),
		};
	}

	/// <summary> Chef-Bot: stirring the pot, hand on hip, nodding along. </summary>
	static Pose Stir( float b ) => new()
	{
		RFwd = 0.85f + 0.22f * Sin( b * 0.5f ), ROut = 0.15f + 0.25f * Cos( b * 0.5f ), RElbow = 1.25f,
		LOut = 0.75f, LFwd = -0.2f, LTwist = -1.2f, LElbow = 1.7f,
		HeadPitch = 0.15f * OnBeat( b ), SpinePitch = 0.08f, SpineYaw = -0.12f * Sin( b * 0.5f ),
		Drop = 0.02f * OnBeat( b ), Sway = 0.015f * Sin( b * 0.5f ),
	};

	/// <summary> Pinball-Bot: flipper arms snapping up in turn, hopping on the beat. </summary>
	static Pose Flippers( float b )
	{
		float Flip( float x ) { var u = ((x % 1f) + 1f) % 1f; return u < 0.12f ? Smooth( u / 0.12f ) : 1f - Smooth( (u - 0.12f) / 0.4f ); }
		return new Pose
		{
			LOut = 0.2f + 0.35f * Flip( b * 0.5f ), LTwist = 1.4f, LElbow = 0.6f + 0.7f * Flip( b * 0.5f ), LFwd = 0.3f,
			ROut = 0.2f + 0.35f * Flip( b * 0.5f + 0.5f ), RTwist = 1.4f, RElbow = 0.6f + 0.7f * Flip( b * 0.5f + 0.5f ), RFwd = 0.3f,
			Hop = 0.06f * MathF.Max( 0f, Sin( b * 0.5f ) ) * MathF.Max( 0f, Sin( b * 0.5f ) ),
			HeadYaw = 0.25f * Sin( b * 0.5f ), SpineRoll = 0.08f * Sin( b * 0.5f ), LKick = 0.25f * Flip( b * 0.5f + 0.5f ), RKick = 0.25f * Flip( b * 0.5f ),
		};
	}

	/// <summary> Kraken-Bot: arms up and swaying like tentacles. </summary>
	static Pose Tentacles( float b )
	{
		var w = b * 0.25f;
		return new Pose
		{
			LFwd = 2.5f + 0.25f * Sin( w ), LOut = 0.45f + 0.25f * Sin( w + 0.25f ), LElbow = 0.5f + 0.4f * Sin( b * 0.5f ),
			RFwd = 2.5f + 0.25f * Sin( w + 0.5f ), ROut = 0.45f + 0.25f * Sin( w + 0.75f ), RElbow = 0.5f + 0.4f * Sin( b * 0.5f + 0.4f ),
			Sway = 0.05f * Sin( w * 2f ), HipRoll = 0.1f * Sin( w * 2f ), SpineRoll = -0.14f * Sin( w * 2f - 0.1f ), HeadRoll = 0.16f * Sin( w * 2f - 0.2f ),
			Drop = 0.03f * OnBeat( b ), HeadPitch = -0.15f,
		};
	}

	/// <summary> Captain-Bot: a sailor's hornpipe, arms folded and heels kicking, and every eight beats a salute. </summary>
	static Pose Hornpipe( float b )
	{
		var kick = Sin( b * 0.5f );
		var jig = new Pose
		{
			LFwd = 1.1f, LOut = -0.35f, LElbow = 2.1f, RFwd = 1.05f, ROut = -0.3f, RElbow = 2.2f,
			LKick = 0.4f * MathF.Max( 0f, kick ), RKick = 0.4f * MathF.Max( 0f, -kick ),
			Hop = 0.03f * OnBeat( b ), HipRoll = 0.06f * kick, SpineRoll = -0.05f * kick, HeadPitch = -0.08f, HeadRoll = 0.08f * kick,
		};
		var salute = new Pose
		{
			LFwd = 0.05f, LOut = 0.08f, LElbow = 0.1f, RFwd = 1.5f, ROut = 1.05f, RElbow = 2.45f, RTwist = 0.4f,
			HeadPitch = -0.12f, HeadYaw = -0.08f, SpinePitch = -0.05f,
		};
		var u = b % 8f;
		var t = u < 6f ? 0f : Smooth( MathF.Min( (u - 6f) / 0.35f, (8f - u) / 0.35f ) );
		return Pose.Lerp( jig, salute, t );
	}

	// ---- posing the skeleton ----

	const int Pelvis = 1, Spine = 2, Head = 3, UpperL = 4, LowerL = 5, UpperR = 7, LowerR = 8, ThighL = 10, ShinL = 11, FootL = 12, ThighR = 13, ShinR = 14, FootR = 15;
	const float ThighLength = 0.157f, ShinLength = 0.136f;

	// The model's own space: X is the robot's left, Y its back, Z up.
	static Quaternion Yaw( float a ) => new( Vector3.Back, a );
	static Quaternion Pitch( float a ) => new( Vector3.Right, a );    // + leans forward
	static Quaternion Roll( float a ) => new( Vector3.Up, a );        // about the back axis

	/// <summary> Turns a bone by `turn` (in the model's space, as at rest), carried along by its parents. </summary>
	void Turn( int bone, Quaternion turn )
	{
		var g = restGlobal[bone];
		skeleton.SetBonePoseRotation( bone, restLocal[bone] * (g.Inverse() * turn * g) );
	}

	void Apply( in Pose p )
	{
		var hips = Yaw( p.HipYaw ) * Roll( p.HipRoll );
		skeleton.SetBonePosePosition( Pelvis, pelvisRest + pelvisParent.Inverse() * new Vector3( p.Sway, 0f, p.Hop - p.Drop ) );
		Turn( Pelvis, hips );
		Turn( Spine, Yaw( p.SpineYaw ) * Pitch( p.SpinePitch ) * Roll( p.SpineRoll ) );
		Turn( Head, Yaw( p.HeadYaw ) * Pitch( p.HeadPitch ) * Roll( p.HeadRoll ) );
		Arm( UpperL, LowerL, 1f, p.LFwd, p.LOut, p.LTwist, p.LElbow );
		Arm( UpperR, LowerR, -1f, p.RFwd, p.ROut, p.RTwist, p.RElbow );
		Leg( ThighL, ShinL, FootL, 1f, hips, p.Drop, p.Sway, p.LKick );
		Leg( ThighR, ShinR, FootR, -1f, hips, p.Drop, p.Sway, p.RKick );
	}

	/// <summary> An arm: raised forward, out to the side (side +1 left, -1 right), twisted, and bent at the elbow. </summary>
	void Arm( int upper, int lower, float side, float fwd, float outward, float twist, float elbow )
	{
		Turn( upper, Roll( -side * outward ) * Pitch( -fwd ) * Yaw( side * twist ) );
		Turn( lower, Pitch( -elbow ) );
	}

	/// <summary> A leg holding its foot on the base while the hips drop and sway (two-bone IK), plus a kick up. </summary>
	void Leg( int thigh, int shin, int foot, float side, Quaternion hips, float drop, float sway, float kick )
	{
		var reach = MathF.Max( 0.12f, ThighLength + ShinLength - 0.002f - MathF.Max( 0f, drop ) );
		float Angle( float a, float b2, float c ) => MathF.Acos( Math.Clamp( (a * a + b2 * b2 - c * c) / (2f * a * b2), -1f, 1f ) );
		var hip = Angle( ThighLength, reach, ShinLength ) + kick;
		var knee = MathF.PI - Angle( ThighLength, ShinLength, reach ) + kick * 1.6f;
		var lean = MathF.Asin( Math.Clamp( sway / reach, -0.5f, 0.5f ) );
		Turn( thigh, hips.Inverse() * Roll( lean ) * Pitch( -hip ) );
		Turn( shin, Pitch( knee ) );
		Turn( foot, Pitch( hip - knee ) * Roll( -lean ) );
	}
}
