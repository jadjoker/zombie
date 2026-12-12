using Godot;

/// <summary>
/// Port of s&box PlayerRig + PlayerAppearance: the third-person robot (models/characters/survivor), its paint job,
/// the gun in its hands, and the over-the-shoulder camera. In s&box the robot copied an unseen citizen skeleton (walk,
/// jump, crouch, hold poses); that skeleton is Facepunch's, so here a small procedural driver makes the same targets:
/// a walk cycle for the ankles, a crouch, a lean, the aim pitch through spine and head, and the hands on the gun.
/// The rest is the s&box code: two-bone IK for arms and legs, the slide, swimming, the surge curl and superman,
/// the jet-foot propellers and the two-handed axe swing. All of it works in s&box character space (inches, x forward,
/// y left, z up, feet at the origin) and converts to the skeleton at the end.
/// </summary>
public partial class PlayerRig : Node
{
	public float SlideLean = 48f;
	public Vector2 SlideHips = new( -9f, 17f );
	// Over-the-shoulder camera (back, sideways, up), from PlayerAppearance.
	public Vector3 ShoulderOffset = new( 95f, 26f, 4f );
	public Vector3 AimShoulderOffset = new( 55f, 22f, 2f );
	public Vector3 ExtraPullBack = new( 25f, 0f, 4f );
	public Vector3 FlyingPullBack = new( 55f, 4f, 14f );
	/// <summary> The extra pull back and up while driving the Food Truck (12/12: the camera sat inside its kitchen). </summary>
	public Vector3 TruckPullBack = new( 170f, -20f, 50f );
	float truckCam;

	PlayerController controller;
	PlayerSurvivor survivor;
	PlayerMovement movement;
	WaterFeel water;
	Jetpack jet;
	PlayerMelee melee;
	WeaponInventory inventory;

	Node3D rigRoot;           // the character frame: feet, facing (and tilts for slide, swim, surge)
	Node3D model;
	Skeleton3D skeleton;
	readonly List<MeshInstance3D> meshes = new();
	Transform3D K;            // rig root space (Godot metres) to skeleton space
	Basis kRot;
	readonly Dictionary<string, int> bones = new();
	readonly Dictionary<string, Vector3> restPos = new();   // s&box character space, inches
	readonly Dictionary<string, Basis> restRot = new();     // s&box character space
	bool ready;
	RobotRagdoll ragdoll;
	/// <summary> Downed: the robot's own skeleton gone floppy (`RobotRagdoll.Floppy`, user's ask 12/11). </summary>
	RobotRagdoll floppy;
	/// <summary> How far above the robot's feet its floppy pelvis is held. </summary>
	const float FloppyLift = 0.35f;
	string appliedSkin;

	float slidePropTime, slideHeading, diveTime, diveAmount;
	bool wasSliding;
	/// <summary> The slide is a comic head-first dive (playtest 11/12): it leans forward, falls into it, bounces and the foot propellers propel it. The old folded-leg sit is switched off. </summary>
	const bool FoldedSlide = false;
	float slideBlend, slideHold, swimBlend, swimPhase, chargeBlend, surgeBlend, jetBlend, propSpin, flyingCam;
	float swimPitch, swimRoll;
	Vector3 swimMove, swimAccel, lastSwimLocal;
	Basis slideYaw = Basis.Identity;
	TimeSince timeSincePropBubble;
	readonly Dictionary<string, Node3D> props = new(), propSpinners = new();
	Node3D worldAxe;
	readonly Dictionary<PlayerWeapon, (Node3D Root, AnimationPlayer Player, Skeleton3D Skeleton)> worldGuns = new();

	// Procedural driver state.
	float gait, duck, air, bodyYaw;
	bool hasYaw;

	public override void _Ready()
	{
		Name = "PlayerRig";
		controller = GetParent<PlayerController>();
	}

	public override void _ExitTree()
	{
		if ( rigRoot is not null && IsInstanceValid( rigRoot ) ) rigRoot.QueueFree();
		if ( floppy is not null && IsInstanceValid( floppy ) ) floppy.QueueFree();
	}

	// ---- s&box space helpers (the same axes as the s&box code; converted at the end) ----

	/// <summary> s&box directions to Godot ones, as a basis (x forward, y left, z up). </summary>
	static readonly Basis M = new( new Vector3( 0, 0, -1 ), new Vector3( -1, 0, 0 ), new Vector3( 0, 1, 0 ) );
	static Basis ToG( Basis s ) => M * s * M.Transposed();
	static Basis ToS( Basis g ) => M.Transposed() * g * M;
	static Vector3 G2S( Vector3 g ) => M.Transposed() * g / U.In;   // Godot metres to s&box inches
	/// <summary> s&box Angles( pitch, yaw, roll ).ToRotation() in s&box space. </summary>
	static Basis SAng( float pitch, float yaw, float roll ) => ToS( new Angles( pitch, yaw, roll ).ToBasis() );
	static Basis SAxis( Vector3 axis, float degrees ) => new( axis.Normalized(), MathX.Rad( degrees ) );
	/// <summary> s&box Rotation.LookAt( forward, up ) in s&box space. </summary>
	static Basis SLook( Vector3 forward, Vector3 up )
	{
		var x = forward.Normalized();
		var y = up.Cross( x );
		if ( y.LengthSquared() < 1e-6f ) y = new Vector3( 0, 0, 1 ).Cross( x );
		if ( y.LengthSquared() < 1e-6f ) y = new Vector3( 0, 1, 0 );
		y = y.Normalized();
		return new Basis( x, y, x.Cross( y ) );
	}
	static Basis FromTo( Vector3 a, Vector3 b )
	{
		a = a.Normalized(); b = b.Normalized();
		var d = a.Dot( b );
		if ( d > 0.99999f ) return Basis.Identity;
		if ( d < -0.99999f )
		{
			var axis = a.Cross( new Vector3( 1, 0, 0 ) );
			if ( axis.LengthSquared() < 1e-6f ) axis = a.Cross( new Vector3( 0, 1, 0 ) );
			return new Basis( axis.Normalized(), MathF.PI );
		}
		return new Basis( new Quaternion( a, b ) );
	}
	static Vector3 SFwd => new( 1, 0, 0 );
	static Vector3 SLeft => new( 0, 1, 0 );
	static Vector3 SUp => new( 0, 0, 1 );

	// ---- setup ----

	bool Setup()
	{
		survivor = controller.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" );
		movement = controller.GetNodeOrNull<PlayerMovement>( "PlayerMovement" );
		water = controller.GetNodeOrNull<WaterFeel>( "WaterFeel" );
		jet = controller.GetNodeOrNull<Jetpack>( "Jetpack" );
		melee = controller.GetNodeOrNull<PlayerMelee>( "PlayerMelee" );
		inventory = controller.GetNodeOrNull<WeaponInventory>( "WeaponInventory" );

		rigRoot = new Node3D { Name = "Survivor Rig", TopLevel = true, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
		controller.AddChild( rigRoot );
		rigRoot.GlobalTransform = new Transform3D( Basis.Identity, controller.GlobalPosition );
		model = GD.Load<PackedScene>( RobotModel ).Instantiate<Node3D>();
		// Like the creature sculpts: the FBX is 0.01 per inch with s&box forward along -Y; turn it to face Godot -Z.
		model.Basis = new Basis( Vector3.Up, MathF.PI ) * Basis.FromScale( Vector3.One * 2.54f );
		rigRoot.AddChild( model );
		skeleton = model.FindChildren( "*", "Skeleton3D", true, false ).OfType<Skeleton3D>().FirstOrDefault();
		if ( skeleton is null ) return false;
		foreach ( var mesh in model.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
		{
			// Paint pinned to the skin once, first or third person (it slid over the limbs as they bent, see PaintUv).
			baseMeshes.Add( mesh.Mesh );   // (with its head antenna; a costume trims it, ApplySkin)
			mesh.Mesh = PaintUv.Pinned( mesh.Mesh, PaintedSlot );
			meshes.Add( mesh );
		}

		K = rigRoot.GlobalTransform.AffineInverse() * skeleton.GlobalTransform;
		kRot = K.Basis.Orthonormalized();
		for ( var b = 0; b < skeleton.GetBoneCount(); b++ )
		{
			var name = skeleton.GetBoneName( b );
			bones[name] = b;
			var rest = skeleton.GetBoneGlobalRest( b );
			restPos[name] = G2S( K * rest.Origin );
			restRot[name] = ToS( kRot * rest.Basis.Orthonormalized() );
		}
		return bones.Count > 10;
	}

	/// <summary> Sets a bone from s&box character space: where it is, and its turn from the rest pose. </summary>
	void Put( string name, Vector3 position, Basis delta, float scale = 1f )
	{
		if ( !bones.TryGetValue( name, out var bone ) ) return;
		var rot = ToG( delta * restRot[name] );
		var skelBasis = kRot.Inverse() * rot;
		if ( scale != 1f ) skelBasis = skelBasis.Scaled( Vector3.One * scale );
		skeleton.SetBoneGlobalPose( bone, new Transform3D( skelBasis, K.AffineInverse() * U.Sbox( position ) ) );
	}

	Vector3 RestDir( string from, string to ) => (restPos[to] - restPos[from]).Normalized();

	/// <summary> Where a two-bone chain bends: the elbow or knee, on the side the pole points to. </summary>
	static Vector3 Bend( Vector3 root, Vector3 target, float upper, float lower, Vector3 pole, out Vector3 reached )
	{
		var d = target - root;
		var dist = MathX.Clamp( d.Length(), MathF.Abs( upper - lower ) + 0.05f, upper + lower - 0.05f );
		var dir = d.Length() > 0.001f ? d.Normalized() : new Vector3( 0, 0, -1 );
		reached = root + dir * dist;
		var along = (dist * dist + upper * upper - lower * lower) / (2f * dist);
		var h = MathF.Sqrt( MathF.Max( upper * upper - along * along, 0f ) );
		var p = pole - dir * pole.Dot( dir );
		p = p.Length() > 0.001f ? p.Normalized() : new Vector3( -1, 0, 0 );
		return root + dir * along + p * h;
	}

	// ---- every frame ----

	public bool ShowsBody => controller.SeenFromOutside;

	/// <summary> For tests: how far into the slide's dive it is (0 upright, 1 flat on its belly). </summary>
	public float DiveAmount => diveAmount;
	/// <summary> How far Trident-Bot's surge lifts its head and back off flat (added to the surge direction). </summary>
	public const float TridentSurgeLift = 0.55f;
	/// <summary> For tests: which way the body's head points. </summary>
	public Vector3 BodyUp => rigRoot.GlobalBasis.Orthonormalized().Y;

	/// <summary> The middle of the robot's head in the world (the bag jelly wraps it), or null before the model is set up. </summary>
	public Vector3? HeadCentre()
	{
		if ( skeleton is null || !IsInstanceValid( skeleton ) || !rigRoot.Visible ) return null;   // hidden (first person): not posed
		var b = skeleton.FindBone( "head" );
		if ( b < 0 ) return null;
		var pose = skeleton.GlobalTransform * skeleton.GetBoneGlobalPose( b );
		return pose.Origin + BodyUp * 0.14f;
	}

	/// <summary> The middle of `controller`'s head: its rig's, else a little over its eye. </summary>
	public static Vector3 HeadOf( PlayerController controller ) =>
		controller.GetNodeOrNull<PlayerRig>( "PlayerRig" )?.HeadCentre() ?? controller.EyeTransform.Origin + Vector3.Up * 0.05f;
	/// <summary> For tests: the way the gun in the robot's hands is pointing (its barrel), when it is shown. </summary>
	public Vector3? GunForward()
	{
		foreach ( var (_, gun) in worldGuns )
			if ( IsInstanceValid( gun.Root ) && gun.Root.Visible && gun.Root.FindChild( "Muzzle", true, false ) is Node3D muzzle )
				return muzzle.GlobalBasis.Y.Normalized();
		return null;
	}
	/// <summary> Where the muzzle of the gun in the robot's hands is (third person), for the flash and tracers; null when none shows. </summary>
	public Transform3D? WorldMuzzle()
	{
		foreach ( var (_, gun) in worldGuns )
			if ( IsInstanceValid( gun.Root ) && gun.Root.IsVisibleInTree() && gun.Root.FindChild( "Muzzle", true, false ) is Node3D muzzle )
				return muzzle.GlobalTransform;
		return null;
	}
	PlayerWeapon Held => inventory?.Current;

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		if ( !ready ) { ready = Setup(); if ( !ready ) return; }
		var alive = !(survivor?.IsDead ?? false);   // (downed is not dead: it lies there, PlayerRigMoves)
		// Step 8: on death the body goes limp as a real ragdoll (gone again on respawn).
		if ( !alive && ragdoll is null )
		{
			ApplySkin();
			PlaceFrame( dt );
			// Bled out floppy: the death ragdoll takes over from the pose the floppy body is in.
			var from = controller.Velocity;
			if ( floppy is not null ) { from = floppy.Velocity; FreeFloppy( false ); }
			else Pose( dt );
			ragdoll = RobotRagdoll.Create( model, from, meshes );
			// The robot comes apart: a couple of limbs at least, the head now and then, oil everywhere.
			ragdoll.BreakApart( Rng.Int( 2, 4 ), Rng.Float() < 0.45f, controller.Velocity + Rng.OnSphere().Flat() * 2f );
			// The camera leaves the eyes and watches the body (issues #34 and #40).
			deathCamAt = controller.Camera.GlobalPosition;
			// From behind where they were looking, or the nearest side with room if something is in the way there.
			var behind = MathX.Rad( controller.EyeAngles.Yaw );   // looking along -(sin, cos) of the yaw, so +(sin, cos) is behind
			deathCamAngle = behind;
			var most = -1f;
			for ( var i = 0; i < 8; i++ )
			{
				var angle = behind + (i % 2 == 0 ? 1f : -1f) * ((i + 1) / 2) * MathF.PI * 0.25f;
				var body = ragdoll.Centre + Vector3.Up * 0.3f;
				var to = body + new Vector3( MathF.Sin( angle ), 0f, MathF.Cos( angle ) ) * 3.8f + Vector3.Up * 2.1f;
				// Swept from a little above the body: it is lying on the sea bed, and a sweep that starts touching it sees no room at all.
				var tr = Trace.Sphere( controller, 0.25f, body + Vector3.Up * 0.5f, to, Layers.World, new Godot.Collections.Array<Rid> { controller.GetRid() } );
				var room = tr.Hit && !tr.StartedSolid ? tr.Distance : 4.4f;
				if ( room > most + 0.3f ) { most = room; deathCamAngle = angle; }
			}
			controller.CameraOverride = DeathCamera;
			diedAt = Clock.Now;
		}
		else if ( alive && ragdoll is not null )
		{
			if ( IsInstanceValid( ragdoll ) ) ragdoll.QueueFree();
			ragdoll = null;
			controller.CameraOverride = null;
			if ( !controller.IsRemote ) Spectate.Stop();
		}
		// Downed: the body goes floppy, held where the robot is (lying, carried, thrown); back up, it stands again.
		var downed = alive && survivor is { Downed: true };
		if ( downed && floppy is null ) floppy = RobotRagdoll.Floppy( skeleton, controller.Velocity, () => controller.GlobalPosition + Vector3.Up * FloppyLift );
		else if ( !downed && floppy is not null && alive ) FreeFloppy( true );
		var show = alive && (ShowsBody || DevFlags.FreeCam && ShowsBody) && !(jet is not null && jet.Rolling && Jetpack.RollHidesRobot);   // inside a solid roll ball
		Flatten( dt );   // timed even in first person, where the body isn't drawn
		rigRoot.Visible = show;
		UpdateCamera( dt );
		if ( !show )
		{
			foreach ( var (_, gun) in worldGuns ) gun.Root.Visible = false;
			return;
		}
		ApplySkin();
		PlaceFrame( dt );
		Squash( dt );
		if ( floppy is not null )
		{
			// The bodies pose the skeleton: no gun in a floppy hand.
			foreach ( var (_, gun) in worldGuns ) gun.Root.Visible = false;
			return;
		}
		Pose( dt );
	}

	float pancakeAge = 99f, pancakeTime;

	/// <summary> Squashed flat by a teammate's mallet (`TeamPlay`, #97): flat for `seconds`, then it springs back up. Every machine. </summary>
	public void Pancake( float seconds ) { pancakeAge = 0f; pancakeTime = seconds; }

	/// <summary> How flat the robot is now (0 normal, 1 a pancake; a little below 0 as it springs back). </summary>
	public float Flatness { get; private set; }

	void Flatten( float dt )
	{
		pancakeAge += dt;
		if ( pancakeAge > pancakeTime + 0.6f || floppy is not null ) { Flatness = 0f; return; }
		var t = pancakeAge;
		Flatness = t < 0.06f ? t / 0.06f
			: t < pancakeTime ? 1f
			: MathF.Max( 0f, 1f - (t - pancakeTime) / 0.12f ) - 0.3f * MathF.Sin( (t - pancakeTime) * 22f ) * MathF.Exp( -(t - pancakeTime) * 7f ) * MathX.Clamp( (t - pancakeTime) / 0.12f, 0f, 1f );
	}

	/// <summary> The pancake: the whole body squashed about its feet (wide and flat), held, then a wobbly spring back. </summary>
	void Squash( float dt )
	{
		var a = Flatness;
		if ( a == 0f ) return;
		rigRoot.GlobalBasis = Basis.FromScale( new Vector3( 1f + 0.6f * a, MathF.Max( 0.15f, 1f - 0.8f * a ), 1f + 0.6f * a ) ) * rigRoot.GlobalBasis;
	}

	void FreeFloppy( bool resetPose )
	{
		if ( IsInstanceValid( floppy ) ) floppy.QueueFree();
		floppy = null;
		if ( resetPose && IsInstanceValid( skeleton ) ) skeleton.ResetBonePoses();
	}


	/// <summary> Our own over-the-shoulder camera, tightening in while aiming (PlayerAppearance). </summary>
	Vector3 deathCamAt;
	double diedAt;
	float deathCamAngle;

	/// <summary>
	/// Dead: the camera pulls back and up from where the eyes were, keeps the ragdoll in the middle of the view and
	/// drifts slowly round it, staying clear of walls.
	/// </summary>
	Transform3D? DeathCamera( float dt )
	{
		// Online, after a moment: watch a teammate who is still in the fight.
		if ( !controller.IsRemote && Spectate.Camera( controller, (float)(Clock.Now - diedAt), dt ) is { } watching ) return watching;
		if ( ragdoll is null || !IsInstanceValid( ragdoll ) ) return null;
		var body = ragdoll.Centre + Vector3.Up * 0.3f;
		deathCamAngle += dt * 0.25f;
		var wanted = body + new Vector3( MathF.Sin( deathCamAngle ), 0f, MathF.Cos( deathCamAngle ) ) * 3.8f + Vector3.Up * 2.1f;
		var above = body + Vector3.Up * 0.5f;
		var tr = Trace.Sphere( controller, 0.25f, above, wanted, Layers.World, new Godot.Collections.Array<Rid> { controller.GetRid() } );
		if ( tr.Hit && !tr.StartedSolid )
		{
			wanted = above + (wanted - above).SafeNormal() * MathF.Max( 0.6f, tr.Distance );
			// Something is in the way on this side: swing round it rather than sit pressed up close.
			if ( tr.Distance < 2.5f ) deathCamAngle += dt * 1.6f;
		}
		deathCamAt = deathCamAt.Lerp( wanted, 1f - MathF.Exp( -3f * dt ) );
		// Aimed a little over the body, so it sits below the You Died text and not under it.
		var look = body + Vector3.Up * 1f - deathCamAt;
		if ( look.LengthSquared() < 0.01f ) look = Vector3.Forward;
		return new Transform3D( Shapes.LookAt( look ), deathCamAt );
	}

	void UpdateCamera( float dt )
	{
		if ( !controller.SeenFromOutside ) return;
		var aim = Held?.AimAmount ?? 0f;
		var flying = (movement?.IsFloating ?? false) || (jet is not null && (jet.Thrusting || jet.Surging || jet.Charging)) || (!controller.IsOnGround && (water?.Swimming ?? 0f) > 0.5f);
		flyingCam = MathX.Lerp( flyingCam, flying ? 1f : 0f, 1f - MathF.Exp( -2.5f * dt ) );
		truckCam = MathX.Lerp( truckCam, jet is { Trucking: true } ? 1f : 0f, 1f - MathF.Exp( -6f * dt ) );
		var pull = (ExtraPullBack + FlyingPullBack * flyingCam + TruckPullBack * truckCam) * (1f - aim);
		var offset = ShoulderOffset.Lerp( AimShoulderOffset, aim ) + pull;
		controller.CameraOffset = offset * U.In;
	}

	/// <summary> A robot paint's colours (frame, body, accent, metal), or null. </summary>
	public static Color[] PaintColours( string paint ) => paint is not null && Paint.TryGetValue( paint, out var c ) ? c : null;

	static readonly Dictionary<string, Color[]> Paint = new()
	{
		// frame, body, accent, metal (from the s&box survivor materials and outfits)
		["Default"] = new[] { new Color( 0.17f, 0.18f, 0.21f ), new Color( 0.74f, 0.78f, 0.82f ), new Color( 0.95f, 0.52f, 0.14f ), new Color( 0.88f, 0.90f, 0.93f ) },
		["Rust"] = new[] { new Color( 0.20f, 0.16f, 0.14f ), new Color( 0.58f, 0.36f, 0.22f ), new Color( 0.78f, 0.66f, 0.30f ), new Color( 0.62f, 0.50f, 0.40f ) },
		["Stealth"] = new[] { new Color( 0.08f, 0.08f, 0.10f ), new Color( 0.20f, 0.21f, 0.25f ), new Color( 0.75f, 0.12f, 0.14f ), new Color( 0.40f, 0.41f, 0.46f ) },
		// The Trident-Bot, a Greek hoplite to match its helmet (user's ask 12/11): a bronze cuirass, a red tunic frame, teal
		// shoulders, dark bronze fittings (RobotOutfits.cs adds the cape, the skirt, greaves and bracers).
		["Trident"] = new[] { new Color( 0.58f, 0.1f, 0.1f ), new Color( 0.78f, 0.55f, 0.25f ), new Color( 0.12f, 0.6f, 0.58f ), new Color( 0.5f, 0.34f, 0.16f ) },
		// The Rocket-Bot, an aviator to match its flight cap (user's ask 12/11): a brown leather jacket, a dark frame, fleece
		// shoulders, steel fittings.
		["Rocket"] = new[] { new Color( 0.13f, 0.1f, 0.09f ), new Color( 0.45f, 0.28f, 0.15f ), new Color( 0.92f, 0.86f, 0.74f ), new Color( 0.7f, 0.72f, 0.76f ) },
		// The Vac-Bot: the white suit green camo with purple (Camo), the shoulders yellow.
		["Vac"] = new[] { new Color( 0.10f, 0.16f, 0.09f ), new Color( 0.24f, 0.70f, 0.20f ), new Color( 1f, 0.84f, 0.10f ), new Color( 0.55f, 0.80f, 0.45f ) },
		// The Hook-Bot, a pirate to match its tricorn (user's ask 12/11; was a fisherman's orange buoy suit): a crimson coat, a
		// near black frame, gold shoulders, brass fittings.
		["Hook"] = new[] { new Color( 0.12f, 0.08f, 0.06f ), new Color( 0.55f, 0.09f, 0.1f ), new Color( 0.92f, 0.72f, 0.28f ), new Color( 0.80f, 0.64f, 0.30f ) },
		// The Eel-Bot: a deep navy moray hide with yellow spots and electric blue streaks, a black frame, copper shoulders.
		["Eel"] = new[] { new Color( 0.05f, 0.06f, 0.09f ), new Color( 0.10f, 0.18f, 0.32f ), new Color( 0.85f, 0.50f, 0.25f ), new Color( 0.55f, 0.85f, 1f ) },
		// The Chef-Bot: chef's whites with red gingham, a steel frame, red shoulders, chrome.
		["Chef"] = new[] { new Color( 0.62f, 0.64f, 0.68f ), new Color( 0.96f, 0.96f, 0.93f ), new Color( 0.80f, 0.12f, 0.14f ), new Color( 0.85f, 0.87f, 0.9f ) },
		// The Pinball-Bot: a purple playfield, a dark cabinet frame, neon yellow shoulders, chrome.
		["Pinball"] = new[] { new Color( 0.10f, 0.08f, 0.16f ), new Color( 0.36f, 0.14f, 0.72f ), new Color( 1f, 0.86f, 0.12f ), new Color( 0.90f, 0.92f, 0.95f ) },
		// The Kraken-Bot: a maroon hide with pale sucker rings, a dark wine frame, brass shoulders and trim.
		["Kraken"] = new[] { new Color( 0.18f, 0.05f, 0.08f ), new Color( 0.47f, 0.1f, 0.17f ), new Color( 0.86f, 0.66f, 0.3f ), new Color( 0.86f, 0.7f, 0.4f ) },
		// The Captain-Bot: a navy coat, a dark navy frame, gold shoulders, steel trim (the uniform is gear, PlayerRigCaptain.cs).
		["Captain"] = new[] { new Color( 0.05f, 0.06f, 0.14f ), new Color( 0.1f, 0.14f, 0.32f ), new Color( 0.95f, 0.75f, 0.25f ), new Color( 0.62f, 0.65f, 0.72f ) },
		["Hazard"] = new[] { new Color( 0.14f, 0.14f, 0.16f ), new Color( 0.96f, 0.80f, 0.14f ), new Color( 0.12f, 0.12f, 0.14f ), new Color( 0.80f, 0.80f, 0.84f ) },
		["Frost"] = new[] { new Color( 0.30f, 0.38f, 0.50f ), new Color( 0.90f, 0.94f, 0.98f ), new Color( 0.30f, 0.58f, 0.90f ), new Color( 0.80f, 0.88f, 0.96f ) },
		["Gold"] = new[] { new Color( 0.20f, 0.17f, 0.14f ), new Color( 0.92f, 0.70f, 0.22f ), new Color( 0.70f, 0.12f, 0.14f ), new Color( 0.98f, 0.86f, 0.50f ) },
	};

	/// <summary> Paints whose body wears camo: the dark blotch colour and the purple. </summary>
	static readonly Dictionary<string, Color[]> Camo = new() { ["Vac"] = new[] { new Color( 0.08f, 0.32f, 0.10f ), new Color( 0.52f, 0.20f, 0.80f ) } };

	/// <summary> Paints whose dark frame wears yellow and black camo (none now: Trident-Bot went back to plain yellow, user's choice). </summary>
	static readonly HashSet<string> FrameCamo = new();

	/// <summary> The yellow and black camo: yellow ground, black and deep gold blotches. </summary>
	public static readonly Color CamoYellow = new( 1f, 0.82f, 0.1f ), CamoBlack = new( 0.035f, 0.035f, 0.045f ), CamoGold = new( 0.62f, 0.44f, 0.04f );
	static ImageTexture yellowCamo;
	public static ImageTexture YellowCamo => yellowCamo ??= CamoTexture( CamoYellow, CamoBlack, CamoGold );

	/// <summary> One tile of camo: the ground with dark green and purple blotches from two wrapped noise fields. </summary>
	public static ImageTexture CamoTexture( Color ground, Color dark, Color purple )
	{
		const int size = 256;
		var image = Image.CreateEmpty( size, size, false, Image.Format.Rgba8 );
		for ( var y = 0; y < size; y++ )
			for ( var x = 0; x < size; x++ )
			{
				var u = (x + 0.5f) / size;
				var v = (y + 0.5f) / size;
				var c = ground;
				if ( TileNoise( u, v, 11 ) > 0.56f ) c = dark;
				if ( TileNoise( u, v, 47 ) > 0.6f ) c = purple;
				image.SetPixel( x, y, c );
			}
		image.GenerateMipmaps();
		return ImageTexture.CreateFromImage( image );
	}

	/// <summary>
	/// The Hook-Bot's suit: a life buoy's bands, wide orange and white stripes on the slant, each white band edged with
	/// a thin navy line like the rope on a buoy.
	/// </summary>
	public static ImageTexture BuoyTexture( Color orange, Color white, Color navy )
	{
		const int size = 256;
		var image = Image.CreateEmpty( size, size, false, Image.Format.Rgba8 );
		for ( var y = 0; y < size; y++ )
			for ( var x = 0; x < size; x++ )
			{
				// Two stripe pairs a tile, slanted so they wrap.
				var t = ((x + y) / (float)size * 2f) % 1f;
				var c = t < 0.5f ? orange : white;
				var edge = MathF.Min( MathF.Abs( t - 0.5f ), MathF.Min( t, 1f - t ) );
				if ( edge < 0.025f ) c = navy;
				image.SetPixel( x, y, c );
			}
		image.GenerateMipmaps();
		return ImageTexture.CreateFromImage( image );
	}

	/// <summary> The Kraken-Bot's hide: rows of pale sucker rings (a darker cup in each) on maroon. </summary>
	public static ImageTexture SuckerTexture( Color hide, Color ring )
	{
		const int size = 256, cells = 8;
		var image = Image.CreateEmpty( size, size, false, Image.Format.Rgba8 );
		var cup = hide.Darkened( 0.35f );
		for ( var y = 0; y < size; y++ )
			for ( var x = 0; x < size; x++ )
			{
				var v = (y + 0.5f) / size * cells;
				// Every other row shifted half a cell: suckers in staggered pairs like an arm's underside.
				var u = (x + 0.5f) / size * cells + ((int)MathF.Floor( v ) % 2 == 0 ? 0f : 0.5f);
				var du = u - MathF.Floor( u ) - 0.5f;
				var dv = v - MathF.Floor( v ) - 0.5f;
				var d = MathF.Sqrt( du * du + dv * dv );
				var c = hide;
				if ( d < 0.36f ) c = ring;
				if ( d < 0.26f ) c = hide.Lightened( 0.12f );
				if ( d < 0.13f ) c = cup;
				image.SetPixel( x, y, c );
			}
		image.GenerateMipmaps();
		return ImageTexture.CreateFromImage( image );
	}

	/// <summary>
	/// A node on a bone, placed `offset` inches from the bone in character space at rest and turned to character space,
	/// so what is built under it in character inches (X ahead, Y left, Z up) sits there and moves with the bone. The
	/// bone attachment goes in `into`, to be freed with the gear.
	/// </summary>
	Node3D OnBone( string bone, Vector3 offset, List<Node> into ) => GearOn( skeleton, K, bone, offset, into );

	/// <summary> `OnBone` for any robot model (the picker's too): `k` is the rig root (robot facing -Z, metres) to skeleton space. </summary>
	public static Node3D GearOn( Skeleton3D skeleton, Transform3D k, string bone, Vector3 offset, List<Node> into )
	{
		var K = k;
		var b = skeleton.FindBone( bone );
		if ( b < 0 ) return null;
		// A bone attachment only follows its bone as a direct child of the skeleton.
		var attach = new BoneAttachment3D { Name = $"Gear {bone}", BoneName = bone };
		skeleton.AddChild( attach );
		into.Add( attach );
		var rest = skeleton.GetBoneGlobalRest( b );
		// Rig root space: the bone at rest, and where the gear should be (character inches turned into Godot metres).
		var restRig = K * rest;
		var want = new Transform3D( M * Basis.FromScale( Vector3.One * U.In ), restRig.Origin + M * offset * U.In );
		var node = new Node3D { Name = "Gear" };
		attach.AddChild( node );
		node.Transform = restRig.AffineInverse() * want;
		return node;
	}

	/// <summary> The Eel-Bot's suit: a navy moray hide with round yellow spots (one or two a cell) and thin electric streaks. </summary>
	public static ImageTexture EelTexture( Color hide, Color spot, Color streak )
	{
		const int size = 256, cells = 7;
		var image = Image.CreateEmpty( size, size, false, Image.Format.Rgba8 );
		for ( var y = 0; y < size; y++ )
			for ( var x = 0; x < size; x++ )
			{
				var u = x / (float)size * cells;
				var v = y / (float)size * cells;
				int cx = (int)u, cy = (int)v;
				float fu = u - cx, fv = v - cy;
				var c = hide.Lerp( Colors.Black, 0.25f * Hash( cx, cy, 5 ) );
				var sx = 0.3f + 0.4f * Hash( cx, cy, 9 );
				var sy = 0.3f + 0.4f * Hash( cx, cy, 13 );
				var r = 0.12f + 0.1f * Hash( cx, cy, 17 );
				var d = MathF.Sqrt( (fu - sx) * (fu - sx) + (fv - sy) * (fv - sy) );
				if ( d < r ) c = spot.Lerp( Colors.White, 0.3f * (1f - d / r) );
				// A zigzag streak along each row, here and there.
				var zig = 0.5f + 0.18f * MathF.Sin( fu * MathF.Tau * 2f );
				if ( Hash( cx, cy, 23 ) < 0.3f && MathF.Abs( fv - zig ) < 0.035f ) c = streak;
				image.SetPixel( x, y, c );
			}
		image.GenerateMipmaps();
		return ImageTexture.CreateFromImage( image );
	}

	/// <summary> The Chef-Bot's suit: chef's whites crossed with red gingham bands, like a kitchen cloth. </summary>
	/// <summary> The Captain-Bot's coat: navy wool with faint pinstripes. </summary>
	public static ImageTexture PinstripeTexture( Color navy, Color stripe )
	{
		const int size = 128, stripes = 10;
		var image = Image.CreateEmpty( size, size, false, Image.Format.Rgba8 );
		for ( var y = 0; y < size; y++ )
			for ( var x = 0; x < size; x++ )
			{
				var u = x / (float)size * stripes % 1f;
				var weave = ((x + y) % 4 == 0 ? 0.03f : 0f);
				image.SetPixel( x, y, (u < 0.08f ? stripe : navy).Lightened( weave ) );
			}
		image.GenerateMipmaps();
		return ImageTexture.CreateFromImage( image );
	}

	public static ImageTexture GinghamTexture( Color white, Color red )
	{
		const int size = 256, cells = 8;
		var image = Image.CreateEmpty( size, size, false, Image.Format.Rgba8 );
		for ( var y = 0; y < size; y++ )
			for ( var x = 0; x < size; x++ )
			{
				var a = (x / (float)size * cells) % 1f < 0.5f;
				var b = (y / (float)size * cells) % 1f < 0.5f;
				var c = a && b ? red : a || b ? white.Lerp( red, 0.45f ) : white;
				image.SetPixel( x, y, c );
			}
		image.GenerateMipmaps();
		return ImageTexture.CreateFromImage( image );
	}

	/// <summary>
	/// The Pinball-Bot's suit: a purple playfield with yellow stars, pink pop bumpers ringed in white, and cyan lane
	/// arrows (a jittered grid, so it wraps).
	/// </summary>
	public static ImageTexture PlayfieldTexture( Color purple, Color yellow, Color pink, Color cyan )
	{
		const int size = 256, cells = 6;
		var image = Image.CreateEmpty( size, size, false, Image.Format.Rgba8 );
		for ( var y = 0; y < size; y++ )
			for ( var x = 0; x < size; x++ )
			{
				var u = (x + 0.5f) / size * cells;
				var v = (y + 0.5f) / size * cells;
				int cx = (int)MathF.Floor( u ), cy = (int)MathF.Floor( v );
				float fu = u - cx - 0.5f, fv = v - cy - 0.5f;
				var kind = Hash( cx, cy, 31 );
				var c = purple;
				var r = MathF.Sqrt( fu * fu + fv * fv );
				if ( kind < 0.35f )
				{
					// A five-pointed star.
					var a = MathF.Atan2( fv, fu );
					var edge = 0.2f + 0.1f * MathF.Cos( 5f * a );
					if ( r < edge ) c = yellow;
				}
				else if ( kind < 0.7f )
				{
					if ( r < 0.26f ) c = Colors.White;
					if ( r < 0.2f ) c = pink;
					if ( r < 0.07f ) c = Colors.White;
				}
				else if ( fv > -0.25f && fv < 0.25f && MathF.Abs( fu ) < 0.3f - (fv + 0.25f) * 0.6f ) c = cyan;   // an arrow pointing up the lane
				image.SetPixel( x, y, c );
			}
		image.GenerateMipmaps();
		return ImageTexture.CreateFromImage( image );
	}

	/// <summary> Smooth value noise that wraps at the tile's edges, two octaves, 0 to 1. </summary>
	static float TileNoise( float u, float v, int seed )
	{
		float sum = 0f, weight = 0f, amp = 1f;
		for ( var cells = 4; cells <= 8; cells *= 2 )
		{
			var fx = u * cells; var fy = v * cells;
			int x0 = (int)fx, y0 = (int)fy;
			float tx = fx - x0, ty = fy - y0;
			tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
			float At( int x, int y ) => Hash( ((x % cells) + cells) % cells, ((y % cells) + cells) % cells, seed + cells );
			var top = MathX.Lerp( At( x0, y0 ), At( x0 + 1, y0 ), tx );
			var bottom = MathX.Lerp( At( x0, y0 + 1 ), At( x0 + 1, y0 + 1 ), tx );
			sum += amp * MathX.Lerp( top, bottom, ty );
			weight += amp;
			amp *= 0.45f;
		}
		return sum / weight;
	}

	static float Hash( int x, int y, int seed )
	{
		var h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
		h = (h ^ (h >> 13)) * 1274126177u;
		return ((h ^ (h >> 16)) & 0xffff) / 65535f;
	}

	/// <summary> The robot model everyone loads (rig, ragdoll, picker): an AI remake from survivor_ai/&lt;version&gt;/ when
	/// <see cref="DefaultRobot"/> names one, `--robot &lt;version&gt;` to try another, `--robot none` for the original. </summary>
	public static readonly string RobotModel = RobotPath();
	const string DefaultRobot = "";
	const string OriginalRobot = "res://assets/models/characters/survivor/survivor.fbx";

	static string RobotPath()
	{
		var args = OS.GetCmdlineUserArgs();
		var i = Array.IndexOf( args, "--robot" );
		var version = i >= 0 && i + 1 < args.Length ? args[i + 1] : DefaultRobot;
		var path = $"res://assets/models/characters/survivor_ai/{version}/survivor.fbx";
		return version is not ("" or "none") && ResourceLoader.Exists( path ) ? path : OriginalRobot;
	}

	readonly List<Node> earAttachments = new();
	readonly List<Mesh> baseMeshes = new();
	RobotLooks.Antenna? appliedAntenna;

	static bool PaintedSlot( Material m ) => m?.ResourceName is "frame" or "body" or "accent" or "metal";

	void ApplySkin()
	{
		// The robot's look (RobotLooks): its hat, its costume and its antenna, each picked on its own; Top is the model's own
		// head antenna, the others fold it away and put antennas on the ear pods. A robot with its own paint wears it
		// whatever skin is picked.
		var robot = controller.Robot;
		var look = controller.Look;
		SetHat( robot.Id, look.Hat, look.Costume );
		SetHookHand( robot == RobotClass.HookBot );
		var wanted = robot.Paint ?? CharacterSkins.Current;
		if ( appliedSkin == wanted && appliedAntenna == look.Antenna ) return;
		appliedSkin = wanted;
		var top = look.Antenna == RobotLooks.Antenna.Top;
		if ( (appliedAntenna == RobotLooks.Antenna.Top) != top || appliedAntenna is null )
			for ( var i = 0; i < meshes.Count && i < baseMeshes.Count; i++ )
				meshes[i].Mesh = PaintUv.Pinned( top ? baseMeshes[i] : RobotAntenna.Trimmed( baseMeshes[i] ), PaintedSlot );
		appliedAntenna = look.Antenna;
		PaintRobot( meshes, appliedSkin );
		// The ear antennas, in this paint's metal and glow (RobotAntenna.cs).
		foreach ( var a in earAttachments ) if ( IsInstanceValid( a ) ) a.QueueFree();
		earAttachments.Clear();
		RobotAntenna.Ears( meshes, ( bone, offset ) => OnBone( bone, offset, earAttachments ), look.Antenna );
	}

	/// <summary> Paints the robot model's meshes in a skin (its frame, body, accent and metal slots, camo and glow). The rig and the robot picker's tanks. </summary>
	public static void PaintRobot( IReadOnlyList<MeshInstance3D> meshes, string appliedSkin )
	{
		var paint = Paint.TryGetValue( appliedSkin, out var p ) ? p : Paint["Default"];
		var frameCamo = FrameCamo.Contains( appliedSkin );
		var camo = Camo.TryGetValue( appliedSkin, out var camoColours ) ? CamoTexture( paint[1], camoColours[0], camoColours[1] )
			: appliedSkin == "Eel" ? EelTexture( paint[1], new Color( 0.98f, 0.85f, 0.25f ), new Color( 0.55f, 0.9f, 1f ) )
			: appliedSkin == "Chef" ? GinghamTexture( paint[1], new Color( 0.82f, 0.14f, 0.16f ) )
			: appliedSkin == "Pinball" ? PlayfieldTexture( paint[1], new Color( 1f, 0.86f, 0.12f ), new Color( 1f, 0.3f, 0.85f ), new Color( 0.2f, 0.9f, 1f ) )
			: appliedSkin == "Kraken" ? SuckerTexture( paint[1], new Color( 0.96f, 0.7f, 0.72f ) )
			: appliedSkin == "Captain" ? PinstripeTexture( paint[1], new Color( 0.22f, 0.28f, 0.5f ) ) : null;
		// About three tiles of camo from head to foot, whatever units the model's meshes are in.
		var extent = meshes.Select( m => m.Mesh.GetAabb().GetLongestAxisSize() ).DefaultIfEmpty( 1f ).Max();
		foreach ( var mesh in meshes )
		{
			var pinned = PaintUv.IsPinned( mesh.Mesh );
			for ( var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++ )
			{
				var slot = mesh.Mesh.SurfaceGetMaterial( i )?.ResourceName ?? "";
				if ( slot == "glow" ) { mesh.SetSurfaceOverrideMaterial( i, FxMaterials.GlowBulb( CharacterSkins.GlowOf( appliedSkin ), 2.5f ) ); continue; }
				StandardMaterial3D m = slot switch
				{
					"frame" => Shapes.Material( paint[0], "smooth" ),
					"body" => Shapes.Material( paint[1], "smooth" ),
					"accent" => Shapes.Material( paint[2], "smooth" ),
					"metal" => Shapes.Material( paint[3], "smooth" ),
					_ => null,
				};
				if ( m is null ) continue;
				m.Metallic = slot is "body" or "metal" ? 0.5f : 0.2f;
				if ( slot == "body" && camo is not null )
				{
					// Camo fixed to the model (object space triplanar), so it rides along as it moves.
					m.AlbedoTexture = camo;
					m.AlbedoColor = Colors.White;
					m.Uv1Triplanar = true;
					m.Uv1WorldTriplanar = false;
					m.Uv1Scale = Vector3.One * 3f / MathF.Max( 0.01f, extent );
					m.Metallic = appliedSkin is "Hook" or "Rocket" or "Eel" or "Chef" or "Pinball" or "Kraken" or "Captain" ? 0.05f : 0.25f;   // the stripes and polyps read brighter less metallic
				}
				if ( slot == "frame" && frameCamo )
				{
					m.AlbedoTexture = YellowCamo;
					m.AlbedoColor = Colors.White;
					m.Uv1Triplanar = true;
					m.Uv1WorldTriplanar = false;
					m.Uv1Scale = Vector3.One * 3f / MathF.Max( 0.01f, extent );
				}
				if ( pinned ) m.Uv1Triplanar = false;   // same scale, read from the pinned UVs
				mesh.SetSurfaceOverrideMaterial( i, m );
			}
		}
	}

	/// <summary> The character frame: feet and facing, tilted for the slide, swimming and the surge (the s&box driver moves). </summary>
	void PlaceFrame( float dt )
	{
		var feet = controller.DrawnPosition;
		var wantYaw = controller.EyeAngles.Yaw;
		if ( !hasYaw ) { bodyYaw = wantYaw; hasYaw = true; }
		bodyYaw += Mathf.Wrap( wantYaw - bodyYaw, -180f, 180f ) * MathX.Clamp( dt * 14f, 0f, 1f );
		var yawRot = new Angles( 0f, bodyYaw, 0f ).ToBasis();
		var rot = yawRot;
		var pos = feet;

		var sliding = (movement?.IsSliding ?? false) && !(movement?.IsFloating ?? false);
		if ( sliding ) slideHold = 0.18f;
		// The fall: it leans forward slowly, then drops faster and faster, lands a touch past flat and bounces back;
		// the propellers kick in as it lands. When the slide ends it springs back up.
		const float fallTime = 0.3f;
		if ( sliding ) diveTime += dt; else diveTime = 0f;
		if ( sliding )
		{
			var t = diveTime / fallTime;
			diveAmount = t < 1f ? MathF.Pow( t, 2.4f ) : 1f + 0.12f * MathF.Sin( (t - 1f) * fallTime * 15f ) * MathF.Exp( -(t - 1f) * fallTime * 9f );
		}
		else diveAmount = MathX.Approach( diveAmount, 0f, dt * 3.2f );
		if ( sliding && diveTime > fallTime * 0.85f ) slidePropTime = 0.14f;
		wasSliding = sliding;
		slidePropTime = MathF.Max( 0f, slidePropTime - dt );
		slideHold = MathF.Max( 0f, slideHold - dt );
		var wantSlide = slideHold > 0f && (survivor?.IsAlive ?? true) && !(movement?.IsFloating ?? false) ? 1f : 0f;
		slideBlend = MathX.Approach( slideBlend, wantSlide, dt * (wantSlide > slideBlend ? 8f : 3.2f) );
		swimBlend = MathX.Approach( swimBlend, slideBlend > 0.001f ? 0f : (water?.Swimming ?? 0f), dt * 4f );

		var hips = 34.8f * U.In;
		if ( swimBlend > 0.001f )
		{
			var velocity = G2S( controller.Velocity );
			var local = SAng( 0f, bodyYaw, 0f ).Inverse() * velocity;
			var forward = MathX.Clamp( local.X / 260f, -1f, 1f );
			var sideways = MathX.Clamp( local.Y / 260f, -1f, 1f );
			var rising = MathX.Clamp( velocity.Z / 250f, -1f, 1f );
			swimMove = new Vector3( forward, sideways, rising );
			var accel = (local - lastSwimLocal) / MathF.Max( dt, 0.001f );
			lastSwimLocal = local;
			swimAccel = swimAccel.Lerp( accel, 1f - MathF.Exp( -6f * dt ) );
			var speed = new Vector2( local.X, local.Y ).Length();
			swimPhase += dt * (3.2f + speed / 70f);
			var idle = 1f - MathX.Clamp( speed / 120f, 0f, 1f );
			var drift = (float)Clock.Now;
			var pitch = (forward > 0f ? 44f * forward : 20f * forward) - 16f * rising + MathX.Clamp( swimAccel.X * 0.02f, -10f, 10f ) + (8f + 3f * MathF.Sin( drift * 1.3f )) * idle;
			var roll = -26f * sideways + MathX.Clamp( -swimAccel.Y * 0.015f, -8f, 8f ) + 2.5f * MathF.Sin( drift * 0.9f ) * idle;
			swimPitch = MathX.Lerp( swimPitch, pitch, 1f - MathF.Exp( -5f * dt ) );
			swimRoll = MathX.Lerp( swimRoll, roll, 1f - MathF.Exp( -5f * dt ) );
			rot = yawRot * new Angles( swimPitch * swimBlend, 0f, swimRoll * swimBlend ).ToBasis();
			var bob = Vector3.Up * MathF.Sin( drift * 1.6f ) * 1.8f * idle * swimBlend * U.In;
			pos = feet + Vector3.Up * hips + bob - rot * (Vector3.Up * hips);
		}

		jetBlend = MathX.Approach( jetBlend, (jet?.Thrusting ?? false) || (jet?.Surging ?? false) || slidePropTime > 0f ? 1f : 0f, dt * ((jet?.Surging ?? false) ? 12f : (jet?.Thrusting ?? false) || slidePropTime > 0f ? 6f : 3f) );   // the props snap out for a surge
		chargeBlend = MathX.Lerp( chargeBlend, jet?.Charging ?? false ? jet.Charge : 0f, 1f - MathF.Exp( -12f * dt ) );
		surgeBlend = MathX.Approach( surgeBlend, jet?.Surging ?? false ? 1f : 0f, dt * ((jet?.Surging ?? false) ? 10f : 3f) );
		propSpin = (propSpin + dt * 1800f * jetBlend * (1f + 1.5f * chargeBlend + ((jet?.Surging ?? false) ? 1f : 0f))) % 360f;
		if ( (chargeBlend > 0.01f || surgeBlend > 0.001f) && slideBlend <= 0.001f )
		{
			var q = rot.GetRotationQuaternion();
			if ( chargeBlend > 0.01f ) q = q.SafeSlerp( (yawRot * new Angles( 28f, 0f, 0f ).ToBasis()).GetRotationQuaternion(), chargeBlend );
			if ( surgeBlend > 0.001f )
			{
				var dir = jet.SurgeDirection.IsNearlyZero() ? -yawRot.Z : jet.SurgeDirection.Normalized();
				// Trident-Bot rides its thrust with its head and back up a little, looking ahead past the weapon.
				if ( controller.Robot == RobotClass.TridentBot ) dir = (dir + Vector3.Up * TridentSurgeLift).Normalized();
				// Head toward the burst, belly toward the ground (or forward when going straight up).
				var belly = Vector3.Down - dir * Vector3.Down.Dot( dir );
				if ( belly.Length() < 0.2f ) belly = -yawRot.Z;
				var superman = Basis.LookingAt( belly.Normalized(), dir );   // forward = belly, up = head
				var e = surgeBlend * surgeBlend * (3f - 2f * surgeBlend);
				q = q.SafeSlerp( superman.GetRotationQuaternion(), e );
			}
			rot = new Basis( q );
			pos = feet + Vector3.Up * hips - rot * (Vector3.Up * hips);
		}

		if ( slideBlend > 0.001f )
		{
			slideYaw = yawRot;
			var d = MathX.Clamp( diveAmount, 0f, 1f );
			var ease = d * d * (3f - 2f * d);
			// Head first along the way it is travelling, belly to the ground.
			var heading = controller.Velocity.Flat();
			if ( heading.Length() > 0.5f ) slideHeading = MathF.Atan2( heading.X, -heading.Z );
			var along = new Vector3( MathF.Sin( slideHeading ), 0f, -MathF.Cos( slideHeading ) );
			var dive = Basis.LookingAt( Vector3.Down, (along + Vector3.Up * 0.14f).Normalized() );
			rot = new Basis( rot.GetRotationQuaternion().SafeSlerp( dive.GetRotationQuaternion(), d ) );
			// Landing: the head dips a little past flat, then bounces back up.
			if ( sliding && diveTime > fallTime )
				rot = new Basis( Vector3.Up.Cross( along ).Normalized(), MathX.Rad( (diveAmount - 1f) * 60f ) ) * rot;
			var pelvisRest = feet + Vector3.Up * hips;
			var pelvisDive = feet + Vector3.Up * (11f * U.In);
			var pelvis = pelvisRest.Lerp( pelvisDive, ease );
			pos = pelvis - rot * (Vector3.Up * hips);
		}
		MoveFrame( dt, yawRot, feet, hips, ref rot, ref pos );
		EmoteFrame( dt, yawRot, feet, hips, ref rot, ref pos );
		rigRoot.GlobalTransform = new Transform3D( rot, pos );
	}

	// ---- the procedural driver (stands in for the citizen animation) ----

	/// <summary> A world point in s&box character space. </summary>
	Vector3 Char( Vector3 world ) => G2S( rigRoot.GlobalTransform.AffineInverse() * world );
	Vector3 CharDir( Vector3 worldDir ) => M.Transposed() * (rigRoot.GlobalBasis.Orthonormalized().Inverse() * worldDir);

	void Pose( float dt )
	{
		var aimPitch = MathX.Clamp( controller.EyeAngles.Pitch, -80f, 80f );
		// Diving, the body is on its belly: the gun still points where the player is aiming, measured from the body.
		var aimYawChar = 0f;
		// The surge tilts the body too: Trident-Bot's head looks and its weapon points the real way, measured from the body.
		var diveBlend = MathX.Clamp( MathF.Max( diveAmount, controller.Robot == RobotClass.TridentBot ? surgeBlend : 0f ), 0f, 1f );
		if ( diveBlend > 0.001f )
		{
			var aimChar = CharDir( -controller.EyeAngles.ToBasis().Z );
			var charPitch = -MathX.Deg( MathF.Asin( MathX.Clamp( aimChar.Z, -1f, 1f ) ) );
			aimPitch = MathX.Lerp( aimPitch, MathX.Clamp( charPitch, -80f, 80f ), diveBlend );
			aimYawChar = MathX.Clamp( MathX.Deg( MathF.Atan2( aimChar.Y, aimChar.X ) ), -70f, 70f ) * diveBlend;
		}
		var velS = CharDir( controller.Velocity ) / U.In;
		var flat = new Vector2( velS.X, velS.Y );
		var speed = flat.Length();
		var grounded = controller.IsOnGround;
		air = MathX.Approach( air, grounded ? 0f : 1f, dt * 6f );
		duck = MathX.Approach( duck, controller.IsDucking && grounded ? 1f : 0f, dt * 6f );
		var moving = MathX.Clamp( speed / 60f, 0f, 1f ) * (1f - air);
		var run = MathX.Clamp( (speed - 200f) / 250f, 0f, 1f );
		gait += dt * MathX.Clamp( speed / 13f, 0f, 30f );
		var moveDir = speed > 1f ? new Vector3( flat.X / speed, flat.Y / speed, 0f ) : SFwd;
		var stride = MathX.Clamp( speed * 0.045f, 0f, 15f ) * (1f - 0.4f * duck);

		// Hips: lowered by the crouch, bobbing with the steps, leaning into a run.
		var pelvisPos = restPos["pelvis"] + new Vector3( 0f, 0f, -14f * duck + (-MathF.Cos( gait * 2f ) * 1.2f - 0.6f) * moving );
		var pelvisRot = SAxis( SUp, MathF.Sin( gait ) * 7f * moving ) * SAng( 4f * run + 10f * duck, 0f, 0f );
		Put( "pelvis", pelvisPos, pelvisRot );

		var spinePos = pelvisPos + pelvisRot * (restPos["spine"] - restPos["pelvis"]);
		var spineRot = SAng( aimPitch * 0.45f + 6f * run, -MathF.Sin( gait ) * 5f * moving + aimYawChar * 0.35f, 0f );
		var swinging = melee is not null && melee.IsSwinging;
		(Vector3 Grip, Basis Rot, float Twist, float Weight) axePose = swinging ? SwingPose() : default;
		if ( swinging ) spineRot = SAxis( SUp, axePose.Twist * axePose.Weight ) * spineRot;
		// The Kraken-Bot's swat and anchor swing turn the body into the blow.
		if ( !swinging && Held is { } kraken && (kraken.OctoGun || kraken.Anchor) && kraken.KrakenTwist != 0f ) spineRot = SAxis( SUp, kraken.KrakenTwist ) * spineRot;
		spineRot = EmoteSpine( MoveSpine( spineRot ) );
		Put( "spine", spinePos, spineRot );

		if ( swinging )
		{
			worldAxe ??= BuildWorldAxe();
			var axeOut = melee.SwingTime > 0.035f && melee.SwingTime < PlayerMelee_Cooldown - 0.065f;
			worldAxe.Visible = axeOut;
			worldAxe.GlobalTransform = rigRoot.GlobalTransform * new Transform3D( ToG( axePose.Rot ), U.Sbox( axePose.Grip ) );
		}
		else if ( worldAxe is not null ) worldAxe.Visible = false;

		var headPos = spinePos + spineRot * (restPos["head"] - restPos["spine"]);
		Put( "head", headPos, EmoteHead( MoveHead( SAng( aimPitch * 0.9f, aimYawChar * 0.5f, 0f ) ) ) );

		// The gun in hand: held at the chest and pointing along the aim; the hands go where the gun's hands are.
		var held = Held;
		var gunShown = held is not null && !(worldAxe?.Visible ?? false) && !MoveHidesGun && !EmoteHidesGun && !TestHideGun && !controller.HandsFull;
		// Guns of weapons the robot no longer carries (another robot was picked): gone, not left hanging in the water.
		foreach ( var stale in worldGuns.Keys.Where( w => !IsInstanceValid( w ) || w.GetParent() != controller ).ToList() )
		{
			if ( IsInstanceValid( worldGuns[stale].Root ) ) worldGuns[stale].Root.QueueFree();
			worldGuns.Remove( stale );
		}
		Vector3? gripR = null, gripL = null;
		foreach ( var weapon in controller.GetChildren().OfType<PlayerWeapon>() )
		{
			var gun = WorldGun( weapon );
			var on = gunShown && weapon == held;
			gun.Root.Visible = on;
			if ( !on ) continue;
			var aimS = SAng( aimPitch * 0.85f, aimYawChar, 0f );
			var pivot = spinePos + spineRot * new Vector3( 4f, -2f, 10f );    // upper chest, a touch right
			var handAt = pivot + aimS * new Vector3( 10f, -4.5f, -7f );
			// Turn the gun with the aim, then slide it so its right-hand bone lands at the hand spot.
			gun.Root.GlobalBasis = rigRoot.GlobalBasis * ToG( aimS );
			// Trident-Bot's surge thrust: the weapon points along the aim in the world, whatever the diving body is doing
			// (measured from the body on its belly, the aim clamps and the weapon pointed at the sand).
			if ( weapon.SurgePose > 0f || (weapon.Spear && weapon.SpearThrust > 0f) ) gun.Root.GlobalBasis = AlongAim( controller.EyeAngles.Forward );
			gun.Root.GlobalPosition = rigRoot.GlobalTransform * U.Sbox( handAt );
			// The spear is held by its shaft: the purple grip lands in the right hand (the rig's hand bones sit off the shaft).
			var spearBody = weapon.Spear ? SpearBody( weapon, gun.Root ) : null;
			var r = spearBody is not null ? spearBody.GlobalTransform * SpearGripAt : BoneWorld( gun.Skeleton, "hand_R" );
			gun.Root.GlobalPosition += rigRoot.GlobalTransform * U.Sbox( handAt ) - r;
			// Trident-Bot's surge thrust: the weapon driven forward along the aim, the hands going with it.
			if ( weapon.SurgePose != 0f ) gun.Root.GlobalPosition += controller.EyeAngles.Forward * weapon.SurgePose * 0.35f;
			// The spear's own thrust (left click): cocked back, then stabbed out ahead along the aim, the arm going with it.
			else if ( weapon.Spear && weapon.SpearThrust != 0f ) gun.Root.GlobalPosition += controller.EyeAngles.Forward * weapon.SpearThrust * 0.24f;   // no further than the arms reach, so the fists stay on the shaft
			// Chef-Bot's mallet: one-handed, the whole gun (and so the right fist) turned about the chest by the swing,
			// raised over the shoulder at rest, brought down along the aim onto the crosshair on the blow.
			if ( weapon.Mallet )
			{
				var at = rigRoot.GlobalTransform * U.Sbox( pivot );
				var aimW = controller.EyeAngles.Forward;
				var axis = aimW.Cross( Vector3.Up );
				if ( axis.LengthSquared() > 1e-4f )
				{
					var turn = new Basis( axis.Normalized(), weapon.MalletAngle - ChefFx.MalletTilt );   // the handle stands up out of the fist like a grip
					gun.Root.GlobalTransform = new Transform3D( turn * gun.Root.GlobalBasis, at + turn * (gun.Root.GlobalPosition - at) );
				}
			}
			if ( spearBody is not null )
			{
				// Both fists round the shaft: the right on the grip, the left a hand's width ahead. The wrist sits a
				// little above and behind the shaft so the closed fist wraps it.
				var t = spearBody.GlobalTransform;
				var along = t.Basis.X.Normalized();
				var lift = Vector3.Up * 0.035f - along * 0.04f;
				gripR = Char( t * SpearGripAt + lift );
				gripL = Char( t * SpearLeftAt + lift );
			}
			else
			{
				gripR = Char( BoneWorld( gun.Skeleton, "hand_R" ) );
				gripL = weapon.Mallet ? null : Char( BoneWorld( gun.Skeleton, "hand_L" ) );
			}
			if ( weapon.Bumpers || weapon.Pinball ) PinballParts( weapon, gun.Root );
			if ( weapon.OctoGun || weapon.Anchor ) KrakenModels.Pose( weapon, gun.Root );
			if ( weapon.Siphon ) SiphonModels.Pose( weapon, gun.Root );
			if ( weapon.ChainGun ) CaptainModels.PoseCannon( gun.Root, weapon.TimeSinceShot, 1f / weapon.CurrentFireRate );
			if ( weapon.HarpoonGun ) HarpoonParts( weapon, gun.Root, pivot, aimS, ref gripL );
			var anim = weapon.IsReloading && !weapon.HarpoonGun ? "reload" : "idle";
			if ( gun.Player.HasAnimation( anim ) && gun.Player.CurrentAnimation != anim ) gun.Player.Play( anim );
		}

		var now = (float)Clock.Now;
		foreach ( var s in new[] { "L", "R" } )
		{
			var side = s == "L" ? 1f : -1f;
			var shoulder = spinePos + spineRot * (restPos[$"upper_{s}"] - restPos["spine"]);
			var upperLen = (restPos[$"lower_{s}"] - restPos[$"upper_{s}"]).Length();
			var lowerLen = (restPos[$"hand_{s}"] - restPos[$"lower_{s}"]).Length();
			// No gun: arms hang and swing with the steps.
			var swing = MathF.Sin( gait + (s == "L" ? MathF.PI : 0f) ) * 7f * moving;
			var wristTarget = shoulder + new Vector3( 2f + swing, side * 2.5f, -(upperLen + lowerLen) * 0.92f );
			var armPole = new Vector3( -0.6f, side * 0.6f, -1f );
			if ( (s == "R" ? gripR : gripL) is { } grip ) { wristTarget = grip; armPole = new Vector3( -0.4f, side * 0.9f, -1f ); }
			if ( swinging )
			{
				var along = s == "R" ? 1.5f : 8f;
				var onAxe = axePose.Grip + axePose.Rot * new Vector3( along, 0f, 2.2f );
				var w = axePose.Weight;
				wristTarget = wristTarget.Lerp( onAxe, w );
				armPole = armPole.Normalized().Lerp( new Vector3( -0.2f, side, -0.9f ).Normalized(), w );
			}
			MoveArm( s, side, shoulder, upperLen + lowerLen, ref wristTarget, ref armPole );
			EmoteArm( s, side, shoulder, upperLen + lowerLen, ref wristTarget, ref armPole );
			var elbow = Bend( shoulder, wristTarget, upperLen, lowerLen, armPole, out var wrist );
			var upperRot = FromTo( RestDir( $"upper_{s}", $"lower_{s}" ), elbow - shoulder );
			var lowerRot = FromTo( RestDir( $"lower_{s}", $"hand_{s}" ), wrist - elbow );
			Put( $"upper_{s}", shoulder, upperRot );
			Put( $"lower_{s}", elbow, lowerRot );
			Put( $"hand_{s}", wrist, lowerRot );

			// Leg: a walk cycle for the ankle (the citizen did this), feet tucked a little in the air.
			var hip = pelvisPos + pelvisRot * (restPos[$"thigh_{s}"] - restPos["pelvis"]);
			var thighLen = (restPos[$"shin_{s}"] - restPos[$"thigh_{s}"]).Length();
			var shinLen = (restPos[$"foot_{s}"] - restPos[$"shin_{s}"]).Length();
			var phase = gait + (s == "L" ? 0f : MathF.PI);
			var ankleRest = new Vector3( 0f, restPos[$"foot_{s}"].Y, restPos[$"foot_{s}"].Z );
			var step = moveDir * MathF.Cos( phase ) * stride;
			var lift = MathF.Max( 0f, MathF.Sin( phase ) ) * (4f + 4f * run) * moving;
			var ankleTarget = ankleRest + step + new Vector3( 0f, 0f, lift );
			if ( duck > 0.001f ) ankleTarget += new Vector3( s == "L" ? 2f : -3f, side * 1.5f, 0f ) * duck;
			ankleTarget = ankleTarget.Lerp( hip + new Vector3( s == "L" ? 4f : -3f, side * 1.5f, -(thighLen + shinLen) * 0.78f ), air );
			var kneePole = new Vector3( 20f, side * 2f, 0f );
			var footLift = 0f;
			if ( FoldedSlide && slideBlend > 0.001f )
			{
				var ease = slideBlend * slideBlend * (3f - 2f * slideBlend);
				var lead = s == "R";
				var spot = lead ? new Vector3( 34f, -5.5f, 6.5f ) : new Vector3( -2f, 7.5f, 5.2f );
				var slideTarget = Char( controller.DrawnPosition + slideYaw * U.Sbox( spot ) );
				ankleTarget = ankleTarget.Lerp( slideTarget, ease );
				var slidePole = CharDir( slideYaw * ToG( Basis.Identity ) * U.Sbox( lead ? new Vector3( 0.4f, 0f, 1f ) : new Vector3( 0.6f, 0f, 1f ) ) ) / U.In;
				kneePole = kneePole.Lerp( slidePole * 30f, ease );
				footLift = lead ? 38f * ease : 0f;
			}
			if ( swimBlend > 0.001f )
			{
				var hanging = hip + new Vector3( 0f, 0f, -(thighLen + shinLen) * 0.9f ) + new Vector3( 0f, side * 1.5f, 0f );
				ankleTarget = ankleTarget.Lerp( hanging, swimBlend );
				kneePole = kneePole.Lerp( new Vector3( 30f, 0f, 0f ), swimBlend );
				var kick = MathF.Sin( swimPhase + (s == "L" ? 0f : MathF.PI) );
				var effort = 0.5f + 0.5f * MathX.Clamp( new Vector2( swimMove.X, swimMove.Y ).Length() + MathF.Abs( swimMove.Z ), 0f, 1f );
				var back = MathF.Max( 0f, -swimMove.X );
				var trail = new Vector3( -1f, 0f, 0f ) * (3f + kick * 2f) * (1f - back) + SFwd * back * (1.5f + kick * 5f);
				var sideMove = SLeft * (-swimMove.Y * 7f) + SLeft * side * 1.5f * kick * MathF.Abs( swimMove.Y );
				ankleTarget += (SUp * (kick * 7f * effort * (1f - 0.7f * back) + 2.5f * back) + trail + sideMove) * swimBlend;
			}
			if ( chargeBlend > 0.01f )
			{
				var tuck = hip + new Vector3( 11f, side * 2f, -13f );
				ankleTarget = ankleTarget.Lerp( tuck, chargeBlend );
				kneePole = kneePole.Lerp( new Vector3( 30f, 0f, 20f ), chargeBlend );
			}
			if ( jetBlend > 0.001f && chargeBlend < 0.5f )
			{
				var straight = hip + new Vector3( 0f, 0f, -(thighLen + shinLen) * 0.97f ) + new Vector3( 0f, -side * 1.2f, 0f );
				straight += SFwd * MathF.Sin( now * 40f + (s == "L" ? 0f : 1.7f) ) * 0.4f;
				ankleTarget = ankleTarget.Lerp( straight, jetBlend );
				kneePole = kneePole.Lerp( new Vector3( 30f, 0f, 0f ), jetBlend );
			}
			MoveLeg( s, side, hip, thighLen + shinLen, ref ankleTarget, ref kneePole );
			EmoteLeg( s, side, hip, thighLen + shinLen, ref ankleTarget, ref kneePole );
			var knee = Bend( hip, ankleTarget, thighLen, shinLen, kneePole, out var ankle );
			Put( $"thigh_{s}", hip, FromTo( RestDir( $"thigh_{s}", $"shin_{s}" ), knee - hip ) );
			Put( $"shin_{s}", knee, FromTo( RestDir( $"shin_{s}", $"foot_{s}" ), ankle - knee ) );

			// Foot: toes along the facing (tipping up with the step), flat for the slide's folded foot.
			var toeTip = MathF.Max( 0f, -MathF.Cos( phase ) ) * 15f * moving;
			var footRot = SAng( -toeTip * 0.5f, 0f, 0f );
			if ( FoldedSlide && slideBlend > 0.001f )
			{
				var slideForward = CharDir( slideYaw * ToG( SAng( -footLift, 0f, 0f ) ) * U.Sbox( SFwd ) ) / U.In;
				var up = CharDir( Vector3.Up );
				footRot = new Basis( footRot.GetRotationQuaternion().SafeSlerp( SLook( slideForward, up ).GetRotationQuaternion(), slideBlend ) );
			}
			if ( jetBlend > 0.001f )
			{
				var downRot = SLook( new Vector3( 0.05f, 0f, -1f ), SFwd );
				footRot = new Basis( footRot.GetRotationQuaternion().SafeSlerp( downRot.GetRotationQuaternion(), jetBlend ) );
			}
			var bootScale = 1f - 0.65f * jetBlend;
			Put( $"foot_{s}", ankle, footRot, bootScale );
			PlaceProp( s, ankle + footRot * SFwd * 4f * bootScale, footRot );
		}
	}

	const float PlayerMelee_Cooldown = 0.55f;

	/// <summary> Tests: the gun put away (the costume shots, so it doesn't hide the chest). </summary>
	public static bool TestHideGun;

	(Node3D Root, AnimationPlayer Player, Skeleton3D Skeleton) WorldGun( PlayerWeapon weapon )
	{
		var modelName = weapon.ViewModelName;
		if ( worldGuns.TryGetValue( weapon, out var gun ) && IsInstanceValid( gun.Root ) )
		{
			if ( (string)gun.Root.GetMeta( "model", "" ) == modelName ) return gun;
			gun.Root.QueueFree();   // a different rifle design was picked
		}
		gun = WeaponModels.Create( modelName );
		gun.Root.SetMeta( "model", modelName );
		gun.Root.Name = $"World {weapon.DisplayName}";
		gun.Root.TopLevel = true;
		rigRoot.AddChild( gun.Root );
		// Only the gun: the first-person arms (the robot's plates, joints and trim) are hidden, the rig's own hands hold it.
		var hide = new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color( 0, 0, 0, 0 ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		foreach ( var mesh in gun.Root.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
		{
			mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
			for ( var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++ )
			{
				var n = mesh.Mesh.SurfaceGetMaterial( i )?.ResourceName ?? "";
				if ( n is "sleeve" or "glove" or "plate" or "joint" or "trim" ) mesh.SetSurfaceOverrideMaterial( i, hide );
			}
		}
		if ( gun.Player.HasAnimation( "idle" ) ) gun.Player.Play( "idle" );
		worldGuns[weapon] = gun;
		return gun;
	}

	/// <summary> A gun basis with its barrel along `aim` and its top as near up as it can be. </summary>
	static Basis AlongAim( Vector3 aim )
	{
		var barrel = (M * new Vector3( 1f, 0f, 0f )).Normalized();
		var top = (M * new Vector3( 0f, 0f, 1f )).Normalized();
		aim = aim.Normalized();
		var up = (Vector3.Up - aim * aim.Dot( Vector3.Up )).Normalized();
		if ( up.LengthSquared() < 0.01f ) up = Vector3.Back;
		var from = new Basis( barrel, top, barrel.Cross( top ) );
		var to = new Basis( aim, up, aim.Cross( up ) );
		return to * from.Inverse();
	}

	/// <summary> Where the hands hold the spear, in its body's own frame (s&box units along the shaft): the purple grip and a hand's width ahead. </summary>
	static readonly Vector3 SpearGripAt = new( 0.5f, 0f, 0.6f ), SpearLeftAt = new( 13f, 0f, 0.6f );
	readonly Dictionary<PlayerWeapon, Node3D> spearBodies = new();
	Node3D SpearBody( PlayerWeapon weapon, Node3D root )
	{
		if ( spearBodies.TryGetValue( weapon, out var body ) && IsInstanceValid( body ) && body.IsInsideTree() && root.IsAncestorOf( body ) ) return body;
		body = root.FindChild( "Spear", true, false ) as Node3D;
		if ( body is not null ) spearBodies[weapon] = body;
		return body;
	}

	static Vector3 BoneWorld( Skeleton3D skel, string name )
	{
		var b = skel.FindBone( name );
		return b < 0 ? skel.GlobalPosition : skel.GlobalTransform * skel.GetBoneGlobalPose( b ).Origin;
	}

	// ---- the two-handed axe swing (s&box keys, body space, inches) ----

	readonly record struct AxeKey( float Time, Vector3 Grip, Vector3 Haft, Vector3 Edge, float Twist );
	static readonly AxeKey[] SwingKeys =
	{
		new( 0.00f, new Vector3( 15f, -11f, 44f ), new Vector3( 0.35f, 0.1f, 0.93f ), new Vector3( 1f, 0f, 0f ), 0f ),
		new( 0.07f, new Vector3( 12f, -12f, 50f ), new Vector3( 0.2f, 0.1f, 0.97f ), new Vector3( 1f, 0.2f, 0f ), 8f ),
		new( 0.15f, new Vector3( 3f, -11f, 64f ), new Vector3( -0.55f, -0.15f, 0.82f ), new Vector3( 0.5f, 0.3f, 0.8f ), 26f ),
		new( 0.24f, new Vector3( 22f, -2f, 47f ), new Vector3( 0.9f, 0.25f, -0.1f ), new Vector3( 0f, 0.45f, -0.9f ), -12f ),
		new( 0.31f, new Vector3( 17f, 9f, 34f ), new Vector3( 0.5f, 0.6f, -0.6f ), new Vector3( 0f, 0.7f, -0.7f ), -28f ),
		new( 0.55f, new Vector3( 15f, -11f, 44f ), new Vector3( 0.35f, 0.1f, 0.93f ), new Vector3( 1f, 0f, 0f ), 0f ),
	};

	static Basis AxeRotation( Vector3 haft, Vector3 edge )
	{
		var x = haft.Normalized();
		var e = (edge - x * edge.Dot( x )).Normalized();
		return SLook( x, -e );      // haft along X, the edge toward -Z
	}

	static Vector3 CatmullRom( Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t )
	{
		var t2 = t * t; var t3 = t2 * t;
		return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
	}

	static float CatmullRom( float p0, float p1, float p2, float p3, float t )
	{
		var t2 = t * t; var t3 = t2 * t;
		return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
	}

	(Vector3 Grip, Basis Rot, float Twist, float Weight) SwingPose()
	{
		var t = MathX.Clamp( melee.SwingTime, 0f, PlayerMelee_Cooldown );
		var n = SwingKeys.Length;
		var i = 0;
		while ( i < n - 2 && t > SwingKeys[i + 1].Time ) i++;
		var k0 = SwingKeys[Math.Max( i - 1, 0 )];
		var k1 = SwingKeys[i];
		var k2 = SwingKeys[i + 1];
		var k3 = SwingKeys[Math.Min( i + 2, n - 1 )];
		var u = k2.Time > k1.Time ? MathX.Clamp( (t - k1.Time) / (k2.Time - k1.Time), 0f, 1f ) : 1f;
		var side = melee.LeftSwing ? -1f : 1f;
		Vector3 Mir( Vector3 v ) => new( v.X, v.Y * side, v.Z );
		var grip = CatmullRom( Mir( k0.Grip ), Mir( k1.Grip ), Mir( k2.Grip ), Mir( k3.Grip ), u );
		var haft = CatmullRom( Mir( k0.Haft ), Mir( k1.Haft ), Mir( k2.Haft ), Mir( k3.Haft ), u );
		var edge = CatmullRom( Mir( k0.Edge ), Mir( k1.Edge ), Mir( k2.Edge ), Mir( k3.Edge ), u );
		var twist = CatmullRom( k0.Twist, k1.Twist, k2.Twist, k3.Twist, u ) * side;
		static float Smooth( float x ) { x = MathX.Clamp( x, 0f, 1f ); return x * x * (3f - 2f * x); }
		var weight = MathF.Min( Smooth( t / 0.08f ), Smooth( (PlayerMelee_Cooldown - t) / 0.14f ) );
		return (grip, AxeRotation( haft, edge ), twist, weight);
	}

	/// <summary> A fire axe from boxes (origin at the grip, haft along +X, edge toward -Z; s&box sizes). </summary>
	Node3D BuildWorldAxe()
	{
		var root = new Node3D { Name = "World Axe" };
		rigRoot.AddChild( root );
		root.TopLevel = true;
		void Part( Vector3 at, Vector3 size, Color color ) => Shapes.Part( root, "Axe Part", at, Shapes.BoxSize( size.X, size.Y, size.Z ), color, box: true );
		Part( new Vector3( 12f, 0, 0 ), new Vector3( 28f, 1.9f, 1.9f ), new Color( 0.55f, 0.34f, 0.18f ) );
		Part( new Vector3( 2.5f, 0, 0 ), new Vector3( 6f, 2.3f, 2.3f ), new Color( 0.27f, 0.3f, 0.18f ) );
		Part( new Vector3( 26f, 0, 0 ), new Vector3( 4.4f, 2.6f, 4.2f ), new Color( 0.82f, 0.12f, 0.1f ) );
		Part( new Vector3( 26.4f, 0, -4.8f ), new Vector3( 5.6f, 1.4f, 5.6f ), new Color( 0.82f, 0.12f, 0.1f ) );
		Part( new Vector3( 26.6f, 0, -7.6f ), new Vector3( 6.6f, 0.7f, 1.4f ), new Color( 0.85f, 0.87f, 0.9f ) );
		Part( new Vector3( 26f, 0, 3.8f ), new Vector3( 2.8f, 1.6f, 4f ), new Color( 0.3f, 0.32f, 0.35f ) );
		return root;
	}

	// ---- jet feet: the boots fold into little propellers ----

	Node3D BuildProp( string side )
	{
		var root = new Node3D { Name = $"Prop {side}" };
		rigRoot.AddChild( root );
		root.TopLevel = true;
		var spinner = new Node3D { Name = "Spinner" };
		root.AddChild( spinner );
		var metal = new Color( 0.85f, 0.87f, 0.9f );
		var accent = new Color( 0.95f, 0.52f, 0.14f );
		Shapes.Part( root, "Hub", Vector3.Zero, Shapes.Ellipsoid( 3f ), accent, shadow: false );
		for ( var i = 0; i < 3; i++ )
		{
			var yaw = i * 120f;
			var blade = SAng( 0f, yaw, 0f ) * new Vector3( 5.2f, 0f, 0f );
			var piece = Shapes.Part( spinner, "Blade", blade, Vector3.One, metal, box: true, shadow: false );
			piece.Basis = ToG( SAng( 0f, yaw, 0f ) * SAng( 0f, 0f, 18f ) ) * Basis.FromScale( Shapes.BoxSize( 8.5f, 3f, 0.5f ) );
		}
		propSpinners[side] = spinner;
		return root;
	}

	void PlaceProp( string side, Vector3 tipChar, Basis footRot )
	{
		if ( jetBlend <= 0.01f )
		{
			if ( props.TryGetValue( side, out var hidden ) ) hidden.Visible = false;
			return;
		}
		if ( !props.TryGetValue( side, out var prop ) || !IsInstanceValid( prop ) ) props[side] = prop = BuildProp( side );
		prop.Visible = true;
		var open = jetBlend + 0.3f * MathF.Sin( jetBlend * MathF.PI );
		var rot = rigRoot.GlobalBasis.Orthonormalized() * ToG( footRot * SAng( 90f, 0f, 0f ) );
		prop.GlobalTransform = new Transform3D( rot.Scaled( Vector3.One * MathF.Max( 0.001f, open ) ), rigRoot.GlobalTransform * U.Sbox( tipChar ) );
		if ( propSpinners.TryGetValue( side, out var spinner ) ) spinner.Basis = ToG( SAng( 0f, propSpin * (side == "L" ? 1f : -1f), 0f ) );
		if ( jetBlend > 0.5f && timeSincePropBubble > 0.025f )
		{
			if ( side == "R" ) timeSincePropBubble = 0f;
			WaterBubble.Create( prop.GlobalPosition + (Vector3.Down * 3f + Rng.InSphere( 2.5f )) * U.In, Rng.Float( 0.35f, 0.9f ), 0f, Rng.Float( 0.6f, 1.2f ) );
		}
	}
}
