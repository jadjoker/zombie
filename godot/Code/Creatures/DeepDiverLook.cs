using Godot;

/// <summary>
/// The Deep Diver's look and motion, built in code in metres (facing -Z, root on the ground, about 17 m to the top of the
/// helmet). A patched, barnacled canvas suit on two lead boots with brass toe caps; a brass corselet bolted round the
/// shoulders; a great brass helmet with one huge round porthole (an alien eye peers through the green glass) and two small
/// barred side ports; two ribbed air hoses from the back of the helmet to a riveted tank on its back; brass-cuffed mitts; a
/// belt of glowing specimen jars; a long net on a pole in its right hand. The legs step by two-bone reach so the boots plant on
/// the sand; arms and body follow springs posed per move.
/// </summary>
public partial class DeepDiver
{
	static readonly Color Canvas = new( 0.62f, 0.52f, 0.36f );
	static readonly Color CanvasDark = new( 0.45f, 0.36f, 0.24f );
	static readonly Color Brass = new( 0.8f, 0.58f, 0.24f );
	static readonly Color Patina = new( 0.32f, 0.6f, 0.5f );
	static readonly Color Lead = new( 0.24f, 0.25f, 0.28f );
	static readonly Color Goo = new( 0.45f, 1f, 0.5f );
	static readonly Color Rubber = new( 0.12f, 0.11f, 0.1f );

	const float HipY = 7.2f, Thigh = 3.5f, Shin = 3.4f, AnkleY = 0.85f, HipX = 1.55f;
	const float UpperArm = 3.3f, Forearm = 3.1f;

	Node3D body, chest, helmet, eyeBall, glass, netPole, hoop;
	readonly Node3D[] shoulders = new Node3D[2], elbows = new Node3D[2], hands = new Node3D[2];
	readonly Node3D[] thighs = new Node3D[2], shins = new Node3D[2], boots = new Node3D[2];
	readonly List<MeshInstance3D>[] hoses = { new(), new() };
	readonly List<CreaturePart>[] hoseParts = { new(), new() };
	MeshInstance3D glassMesh;
	StandardMaterial3D eyeGlow;
	OmniLight3D portLight;
	float dying;

	// Feet: where each boot is planted, and a step in progress.
	readonly Vector3[] foot = new Vector3[2], stepFrom = new Vector3[2], stepTo = new Vector3[2];
	readonly float[] stepT = { 1f, 1f };
	bool feetSet;
	/// <summary> Where the stomping boot comes down (set as the stomp starts). </summary>
	Vector3 stompPlant;

	// Springs.
	float lean, leanV, bob, armL, armLV, armR, armRV, swing, swingV, reach, reachV, hunch, hunchV;

	public Vector3 PortholeAt => helmet is not null && IsInstanceValid( helmet ) ? helmet.ToGlobal( new Vector3( 0f, 0f, -2.3f ) ) : GlobalPosition + Vector3.Up * 15f;
	public Vector3 ChestAt => chest is not null && IsInstanceValid( chest ) ? chest.GlobalPosition : GlobalPosition + Vector3.Up * 10f;
	public Vector3 HoopAt => hoop is not null && IsInstanceValid( hoop ) ? hoop.GlobalPosition : GlobalPosition + Forward * 10f;
	public Vector3 HandAt( int side ) => hands[side] is { } h && IsInstanceValid( h ) ? h.GlobalPosition : GlobalPosition + Vector3.Up * 8f;
	public Vector3 FootAt( int side ) => feetSet ? foot[side] : GlobalPosition + GlobalBasis.X * (side == 0 ? -HipX : HipX);
	/// <summary> The boot it stomps with: the right one. </summary>
	int StompFoot => 1;

	void Build()
	{
		var canvas = Sculpt.Paint( Canvas, 0.85f );
		var canvasDark = Sculpt.Paint( CanvasDark, 0.9f );
		var brass = Sculpt.Paint( Brass, 0.32f, 0.85f );
		var patina = Sculpt.Paint( Patina, 0.6f, 0.3f );
		var lead = Sculpt.Paint( Lead, 0.5f, 0.6f );
		var rubber = Sculpt.Paint( Rubber, 0.6f );
		var barnacle = Sculpt.Paint( new Color( 0.82f, 0.8f, 0.72f ), 0.8f );
		var weed = Sculpt.Paint( new Color( 0.22f, 0.4f, 0.2f ), 0.8f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		eyeGlow = Sculpt.Glow( Goo, 2.5f );

		body = new Node3D { Name = "Body" };
		AddChild( body );

		// ---- The legs: thigh and shin nodes aimed every frame (Animate), lead boots on the ends ----
		for ( var side = 0; side < 2; side++ )
		{
			thighs[side] = new Node3D { Name = "Thigh" };
			AddChild( thighs[side] );
			thighs[side].TopLevel = true;
			SmoothKit.Tube( thighs[side], Vector3.Zero, Vector3.Down * Thigh, 1.25f, 1f, canvas, "Thigh" );
			SmoothKit.Ball( thighs[side], Vector3.Down * Thigh, Vector3.One * 2.1f, canvasDark, null, "Knee Patch" );
			shins[side] = new Node3D { Name = "Shin" };
			AddChild( shins[side] );
			shins[side].TopLevel = true;
			SmoothKit.Tube( shins[side], Vector3.Zero, Vector3.Down * Shin, 1f, 0.85f, canvas, "Shin" );
			Sculpt.Limb( shins[side], Vector3.Down * (Shin - 0.5f), Vector3.Down * (Shin - 0.1f), 1.0f, 1.0f, brass, "Ankle Band" );
			boots[side] = new Node3D { Name = "Boot" };
			AddChild( boots[side] );
			boots[side].TopLevel = true;
			SmoothKit.Ball( boots[side], new Vector3( 0f, 0.25f, -0.3f ), new Vector3( 2.1f, 1.4f, 3.2f ), lead, null, "Boot" );
			SmoothKit.Ball( boots[side], new Vector3( 0f, 0.2f, -1.55f ), new Vector3( 1.7f, 1.0f, 1.0f ), brass, null, "Toe Cap" );
			Sculpt.Block( boots[side], new Vector3( 0f, -0.35f, -0.3f ), new Vector3( 2.2f, 0.3f, 3.3f ), lead, null, "Sole" );
			Sculpt.Limb( boots[side], new Vector3( -1.08f, 0.45f, -0.3f ), new Vector3( 1.08f, 0.45f, -0.3f ), 0.12f, 0.12f, brass, "Strap" );
			for ( var k = 0; k < 3; k++ ) Sculpt.Blob( boots[side], new Vector3( Rng.Float( -0.8f, 0.8f ), 0.75f, Rng.Float( -1f, 0.6f ) ), Vector3.One * Rng.Float( 0.25f, 0.4f ), barnacle, name: "Barnacle" );
			Parts( thighs[side], LegIndex, Vector3.Down, Thigh, 1.1f, 3 );
			Parts( shins[side], LegIndex, Vector3.Down, Shin, 0.95f, 3 );
			var bootPart = CreaturePart.Create( this, BootIndex, "Diver Boot", 1.2f );
			boots[side].AddChild( bootPart );
			bootPart.Position = new Vector3( 0f, 0.2f, -0.4f );
		}

		// ---- The body: a barrel of patched canvas, a belt of specimen jars ----
		chest = Sculpt.Joint( body, new Vector3( 0f, HipY + 3.2f, 0f ), "Chest" );
		SmoothKit.Ball( body, new Vector3( 0f, HipY + 0.3f, 0f ), new Vector3( 4.4f, 2.4f, 3.6f ), canvas, null, "Hips" );
		SmoothKit.Ball( chest, Vector3.Zero, new Vector3( 5.6f, 5.4f, 4.6f ), canvas, null, "Barrel" );
		SmoothKit.Ball( chest, new Vector3( -1.2f, -0.8f, -2.05f ), new Vector3( 1.3f, 1.1f, 0.3f ), canvasDark, null, "Patch" );
		SmoothKit.Ball( chest, new Vector3( 1.5f, 0.9f, -1.9f ), new Vector3( 1f, 1.2f, 0.3f ), canvasDark, null, "Patch" );
		for ( var k = 0; k < 7; k++ )
		{
			var a = Rng.Float( 0f, MathF.Tau );
			Sculpt.Blob( chest, new Vector3( MathF.Cos( a ) * 2.5f, Rng.Float( -2f, 1f ), MathF.Sin( a ) * 2.1f ), Vector3.One * Rng.Float( 0.25f, 0.45f ), barnacle, name: "Barnacle" );
		}
		for ( var k = 0; k < 4; k++ ) Sculpt.Limb( chest, new Vector3( Rng.Float( -2f, 2f ), -1.8f, -1.9f ), new Vector3( Rng.Float( -2f, 2f ), -3.6f, -2f ), 0.1f, 0.03f, weed, "Weed" );
		// The belt and its jars.
		SmoothKit.Ball( body, new Vector3( 0f, HipY + 1.2f, 0f ), new Vector3( 4.9f, 0.6f, 4.1f ), Sculpt.Paint( new Color( 0.3f, 0.2f, 0.12f ), 0.7f ), null, "Belt" );
		SmoothKit.Ball( body, new Vector3( 0f, HipY + 1.2f, -2.05f ), new Vector3( 0.9f, 0.7f, 0.2f ), brass, null, "Buckle" );
		var glassJar = Sculpt.Membrane( new Color( 0.7f, 0.95f, 0.9f ), 0.35f );
		for ( var k = 0; k < 5; k++ )
		{
			var a = MathX.Rad( -150f + k * 30f );
			var at = new Vector3( MathF.Cos( a ) * 2.5f, HipY + 0.6f, MathF.Sin( a ) * 2.1f + 0.15f );
			Sculpt.Limb( body, at + Vector3.Down * 0.55f, at + Vector3.Up * 0.55f, 0.42f, 0.42f, glassJar, "Jar" );
			Sculpt.Limb( body, at + Vector3.Up * 0.55f, at + Vector3.Up * 0.72f, 0.46f, 0.46f, brass, "Jar Lid" );
			Sculpt.Blob( body, at, new Vector3( 0.35f, 0.2f, 0.2f ), Sculpt.Glow( k % 2 == 0 ? Goo : new Color( 1f, 0.5f, 0.85f ), 1.6f ), name: "Specimen" );
		}
		Parts( chest, TorsoIndex, Vector3.Down, 3.4f, 2.6f, 2, Vector3.Up * 1.6f );
		var hips = CreaturePart.Create( this, TorsoIndex, "Diver Hips", 2.2f );
		body.AddChild( hips );
		hips.Position = new Vector3( 0f, HipY + 0.6f, 0f );

		// ---- The corselet: brass plates bolted over the shoulders ----
		SmoothKit.Ball( chest, new Vector3( 0f, 2.5f, 0f ), new Vector3( 6.2f, 1.6f, 5.2f ), brass, null, "Corselet" );
		for ( var k = 0; k < 12; k++ )
		{
			var a = k / 12f * MathF.Tau;
			Sculpt.Blob( chest, new Vector3( MathF.Cos( a ) * 2.95f, 2.35f, MathF.Sin( a ) * 2.45f ), Vector3.One * 0.3f, patina, name: "Wing Nut" );
		}

		// ---- The helmet: the great porthole, two barred side ports, the hose fittings ----
		helmet = Sculpt.Joint( chest, new Vector3( 0f, 5f, 0f ), "Helmet" );
		SmoothKit.Ball( helmet, Vector3.Zero, Vector3.One * 4.8f, brass, null, "Helmet" );
		SmoothKit.Ball( helmet, new Vector3( 0f, 2.3f, 0f ), new Vector3( 1.2f, 0.5f, 1.2f ), patina, null, "Top Valve" );
		Sculpt.Limb( helmet, new Vector3( 0f, 0f, -2.05f ), new Vector3( 0f, 0f, -2.55f ), 1.55f, 1.6f, brass, "Port Ring" );
		eyeBall = Sculpt.Joint( helmet, new Vector3( 0f, 0f, -1.1f ), "Eye" );
		var almond = new Node3D { Name = "Alien Eye" };
		eyeBall.AddChild( almond );
		Sculpt.Blob( almond, Vector3.Zero, new Vector3( 1.4f, 2f, 1.1f ), eyeGlow, name: "Eye Rim" );
		Sculpt.Blob( almond, new Vector3( 0f, 0f, -0.12f ), new Vector3( 1.2f, 1.75f, 1f ), black, name: "Eye" );
		Sculpt.Blob( almond, new Vector3( 0.3f, 0.45f, -0.55f ), Vector3.One * 0.22f, Sculpt.Glow( Colors.White, 2f ), name: "Glint" );
		almond.Rotation = new Vector3( 0f, 0f, MathX.Rad( 20f ) );
		glass = Sculpt.Joint( helmet, new Vector3( 0f, 0f, -2.35f ), "Glass" );
		var glassMat = Sculpt.Membrane( new Color( 0.55f, 0.95f, 0.75f ), 0.28f );
		glassMesh = SmoothKit.Ball( glass, Vector3.Zero, new Vector3( 3.05f, 3.05f, 0.55f ), glassMat, null, "Porthole Glass" );
		foreach ( var x in new[] { -1f, 1f } )
		{
			var port = new Vector3( x * 2.25f, 0.2f, -0.3f );
			Sculpt.Limb( helmet, port - new Vector3( x * 0.3f, 0f, 0f ), port + new Vector3( x * 0.15f, 0f, 0f ), 0.75f, 0.75f, brass, "Side Port" );
			SmoothKit.Ball( helmet, port + new Vector3( x * 0.16f, 0f, 0f ), new Vector3( 0.15f, 1.2f, 1.2f ), black, null, "Side Port Dark" );
			for ( var b = -1; b <= 1; b++ ) Sculpt.Limb( helmet, port + new Vector3( x * 0.2f, -0.6f, b * 0.35f ), port + new Vector3( x * 0.2f, 0.6f, b * 0.35f ), 0.06f, 0.06f, brass, "Bar" );
		}
		Parts( helmet, HelmetIndex, Vector3.Up, 0.1f, 2.4f, 1 );
		var eyePart = CreaturePart.Create( this, EyeIndex, "Diver Eye", 1.1f );
		eyeBall.AddChild( eyePart );
		var glassPart = CreaturePart.Create( this, GlassIndex, "Diver Porthole", 1.55f );
		glass.AddChild( glassPart );
		portLight = new OmniLight3D { LightColor = Goo, LightEnergy = 2f, OmniRange = 9f, ShadowEnabled = false };
		glass.AddChild( portLight );
		portLight.Position = new Vector3( 0f, 0f, -0.8f );

		// ---- The tank on its back, and the two hoses up to the helmet ----
		var tank = Sculpt.Joint( chest, new Vector3( 0f, 0.4f, 2.6f ), "Tank" );
		Sculpt.Limb( tank, new Vector3( 0f, -2f, 0f ), new Vector3( 0f, 2f, 0f ), 1.15f, 1.15f, patina, "Tank" );
		SmoothKit.Ball( tank, new Vector3( 0f, 2f, 0f ), new Vector3( 2.3f, 1.2f, 2.3f ), patina, null, "Tank Top" );
		SmoothKit.Ball( tank, new Vector3( 0f, -2f, 0f ), new Vector3( 2.3f, 1f, 2.3f ), patina, null, "Tank Bottom" );
		foreach ( var y in new[] { -1.2f, 0f, 1.2f } ) Sculpt.Limb( tank, new Vector3( 0f, y - 0.1f, 0f ), new Vector3( 0f, y + 0.1f, 0f ), 1.2f, 1.2f, brass, "Tank Band" );
		var tankPart = CreaturePart.Create( this, TankIndex, "Diver Tank", 1.2f );
		tank.AddChild( tankPart );
		for ( var side = 0; side < 2; side++ )
		{
			var x = side == 0 ? -1f : 1f;
			var from = new Vector3( x * 1.1f, 5.6f, 1.9f );   // the helmet's back
			var to = new Vector3( x * 0.7f, 2.5f, 3.1f );      // the tank's top
			var mid = (from + to) * 0.5f + new Vector3( x * 1.5f, 0.4f, 1.6f );
			var steps = 6;
			var prev = from;
			for ( var k = 1; k <= steps; k++ )
			{
				var t = k / (float)steps;
				var p = (1f - t) * (1f - t) * from + 2f * (1f - t) * t * mid + t * t * to;
				hoses[side].Add( Sculpt.Limb( chest, prev, p, 0.32f, 0.32f, rubber, "Hose" ) );
				hoses[side].Add( Sculpt.Limb( chest, p - (p - prev).Normalized() * 0.08f, p + (p - prev).Normalized() * 0.08f, 0.38f, 0.38f, brass, "Hose Rib" ) );
				if ( k % 2 == 1 )
				{
					var part = CreaturePart.Create( this, HoseLIndex + side, side == 0 ? "Diver Hose L" : "Diver Hose R", 0.55f );
					chest.AddChild( part );
					part.Position = (prev + p) * 0.5f;
					hoseParts[side].Add( part );
				}
				prev = p;
			}
		}

		// ---- The arms: canvas sleeves, brass cuffs, mitts; the net on a pole in the right ----
		for ( var side = 0; side < 2; side++ )
		{
			var x = side == 0 ? -1f : 1f;
			shoulders[side] = Sculpt.Joint( chest, new Vector3( x * 3.1f, 1.4f, 0f ), "Shoulder" );
			SmoothKit.Ball( shoulders[side], Vector3.Zero, Vector3.One * 2.2f, canvas, null, "Shoulder" );
			SmoothKit.Tube( shoulders[side], Vector3.Zero, Vector3.Down * UpperArm, 0.95f, 0.85f, canvas, "Upper Arm" );
			elbows[side] = Sculpt.Joint( shoulders[side], Vector3.Down * UpperArm, "Elbow" );
			SmoothKit.Ball( elbows[side], Vector3.Zero, Vector3.One * 1.75f, canvasDark, null, "Elbow Patch" );
			SmoothKit.Tube( elbows[side], Vector3.Zero, Vector3.Down * Forearm, 0.85f, 0.75f, canvas, "Forearm" );
			Sculpt.Limb( elbows[side], Vector3.Down * (Forearm - 0.45f), Vector3.Down * Forearm, 0.85f, 0.85f, brass, "Cuff" );
			hands[side] = Sculpt.Joint( elbows[side], Vector3.Down * (Forearm + 0.6f), "Hand" );
			SmoothKit.Ball( hands[side], Vector3.Zero, new Vector3( 1.6f, 1.5f, 1.3f ), canvasDark, null, "Mitt" );
			SmoothKit.Ball( hands[side], new Vector3( -x * 0.55f, 0.15f, -0.45f ), new Vector3( 0.6f, 0.9f, 0.6f ), canvasDark, null, "Thumb" );
			Parts( shoulders[side], ArmIndex, Vector3.Down, UpperArm, 0.9f, 2 );
			Parts( elbows[side], ArmIndex, Vector3.Down, Forearm + 0.6f, 0.85f, 2 );
		}
		netPole = Sculpt.Joint( hands[1], Vector3.Zero, "Net Pole" );
		var wood = Sculpt.Paint( new Color( 0.45f, 0.3f, 0.16f ), 0.8f );
		Sculpt.Limb( netPole, new Vector3( 0f, 0f, 2f ), new Vector3( 0f, 0f, -9f ), 0.22f, 0.18f, wood, "Pole" );
		hoop = Sculpt.Joint( netPole, new Vector3( 0f, 0f, -11.2f ), "Hoop" );
		var ring = new MeshInstance3D { Name = "Hoop Ring", Mesh = new TorusMesh { InnerRadius = 2.05f, OuterRadius = 2.3f, Rings = 32, RingSegments = 8 }, MaterialOverride = brass };
		hoop.AddChild( ring );
		ring.Rotation = new Vector3( MathF.PI / 2f, 0f, 0f );
		var mesh = Sculpt.Membrane( new Color( 0.75f, 0.7f, 0.55f ), 0.45f );
		mesh.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
		var bag = new MeshInstance3D { Name = "Net Bag", Mesh = new CylinderMesh { TopRadius = 2.15f, BottomRadius = 0.6f, Height = 3.4f, RadialSegments = 20, Rings = 4, CapTop = false }, MaterialOverride = mesh };
		hoop.AddChild( bag );
		bag.Position = new Vector3( 0f, -1.6f, 0f );
		for ( var k = 0; k < 10; k++ )
		{
			var a = k / 10f * MathF.Tau;
			Sculpt.Limb( hoop, new Vector3( MathF.Cos( a ) * 2.15f, 0f, MathF.Sin( a ) * 2.15f ), new Vector3( MathF.Cos( a ) * 0.6f, -3.3f, MathF.Sin( a ) * 0.6f ), 0.04f, 0.04f, Sculpt.Paint( new Color( 0.55f, 0.5f, 0.38f ), 0.9f ), "Cord" );
		}
	}

	/// <summary> Hit spheres along a limb (its own axis). </summary>
	void Parts( Node3D on, int index, Vector3 along, float length, float radius, int count, Vector3? offset = null )
	{
		for ( var k = 0; k < count; k++ )
		{
			var part = CreaturePart.Create( this, index, $"Diver {index}", radius );
			on.AddChild( part );
			part.Position = (offset ?? Vector3.Zero) + along * length * (count == 1 ? 0f : k / (float)(count - 1));
		}
	}

	void LoseHose( int side )
	{
		foreach ( var m in hoses[side] ) if ( IsInstanceValid( m ) ) m.Visible = false;
		foreach ( var p in hoseParts[side] ) if ( IsInstanceValid( p ) ) p.QueueFree();
		hoseParts[side].Clear();
		ventSide[side] = true;
	}
	readonly bool[] ventSide = new bool[2];

	void BreakGlass()
	{
		if ( glass is null || !IsInstanceValid( glass ) ) return;
		var at = glass.GlobalPosition;
		foreach ( var p in glass.GetChildren().OfType<CreaturePart>().ToList() ) p.QueueFree();
		if ( glassMesh is not null && IsInstanceValid( glassMesh ) ) glassMesh.Visible = false;
		gore?.GooBurst( at, Forward, new Color( 0.7f, 0.95f, 0.9f ), 16, 300f, 1f );
		for ( var i = 0; i < 20; i++ ) GpuFx.Bubble( at + Rng.InSphere( 1.2f ), Rng.Float( 0.1f, 0.3f ), Rng.Float( 0f, 0.4f ), Rng.Float( 1f, 2f ) );
	}

	/// <summary> Two-bone reach: the knee bends forward so the hip and the boot meet the given points. </summary>
	void Leg( int side, Vector3 hip, Vector3 ankle )
	{
		var forward = Forward;
		var to = ankle - hip;
		var d = MathF.Min( to.Length(), Thigh + Shin - 0.01f );
		var dir = to.Normalized();
		var a = MathF.Acos( MathX.Clamp( (Thigh * Thigh + d * d - Shin * Shin) / (2f * Thigh * d), -1f, 1f ) );
		var bendAxis = dir.Cross( forward ).SafeNormal();
		if ( bendAxis == Vector3.Zero ) bendAxis = GlobalBasis.X;
		var thighDir = dir.Rotated( bendAxis, -a );
		var knee = hip + thighDir * Thigh;
		thighs[side].GlobalTransform = new Transform3D( DownAlong( thighDir, forward ), hip );
		shins[side].GlobalTransform = new Transform3D( DownAlong( (ankle - knee).Normalized(), forward ), knee );
	}

	/// <summary> A basis whose -Y runs along `down`, its -Z as near `forward` as it can. </summary>
	static Basis DownAlong( Vector3 down, Vector3 forward )
	{
		var y = -down.Normalized();
		var z = (-forward - y * (-forward).Dot( y )).SafeNormal();
		if ( z == Vector3.Zero ) z = Vector3.Back;
		return new Basis( y.Cross( z ), y, z );
	}

	void Animate( float dt )
	{
		if ( body is null ) return;
		var t = (float)Clock.Now;
		var a = (float)sinceAct;
		var basis = GlobalBasis.Orthonormalized();
		var right = basis.X;
		var forward = Forward;
		if ( !feetSet )
		{
			for ( var s = 0; s < 2; s++ ) foot[s] = GlobalPosition + right * (s == 0 ? -HipX : HipX) + Vector3.Up * AnkleY;
			feetSet = true;
		}

		// ---- Feet: step when a boot is left far behind where it would rest; one at a time ----
		var stride = 3.2f;
		for ( var s = 0; s < 2; s++ )
		{
			var rest = GlobalPosition + right * (s == 0 ? -HipX : HipX) + forward * moving * 1.4f;
			rest = rest with { Y = GroundAt( rest ) + AnkleY };
			var other = 1 - s;
			var stomping = act == Act.Stomp && s == StompFoot;
			if ( stomping )
			{
				// Up high, then down hard where it stands.
				var lift = a < StompLift ? SmoothKit.Ease( a / (StompLift * 0.8f) ) : MathF.Max( 0f, 1f - (a - StompLift) * 12f );
				var plant = stompPlant;
				foot[s] = plant + Vector3.Up * 4.5f * lift - forward * 0.6f * lift;
				if ( a >= StompLift ) foot[s] = plant;
				stepT[s] = 1f;
				continue;
			}
			if ( stepT[s] < 1f )
			{
				stepT[s] = MathF.Min( 1f, stepT[s] + dt / 0.55f );
				var p = stepFrom[s].Lerp( stepTo[s], SmoothKit.Ease( stepT[s] ) );
				foot[s] = p + Vector3.Up * MathF.Sin( stepT[s] * MathF.PI ) * 1.4f;
				if ( stepT[s] >= 1f ) { Sfx.Play( "kraken_slam", foot[s], 0.35f, 1.6f ); SeaStir.SiltRing( foot[s] with { Y = foot[s].Y - AnkleY }, 0.5f ); }
				continue;
			}
			if ( foot[s].DistanceTo( rest ) > stride * (0.5f + 0.5f * MathF.Abs( moving )) + 0.4f && stepT[other] >= 1f && act != Act.Dead )
			{
				stepT[s] = 0f;
				stepFrom[s] = foot[s];
				stepTo[s] = rest + (rest - foot[s]).Flat().SafeNormal() * 0.6f;
				stepTo[s] = stepTo[s] with { Y = GroundAt( stepTo[s] ) + AnkleY };
			}
		}

		// ---- The body over the feet: bob with the steps, lean into the move ----
		var mid = (foot[0] + foot[1]) * 0.5f;
		var stepping = MathF.Max( stepT[0] < 1f ? MathF.Sin( stepT[0] * MathF.PI ) : 0f, stepT[1] < 1f ? MathF.Sin( stepT[1] * MathF.PI ) : 0f );
		var leanTo = moving * 0.08f;
		var hunchTo = 0f;
		var armLTo = 0.15f;
		var armRTo = 0.25f;
		var swingTo = 0f;
		var reachTo = 0f;
		switch ( act )
		{
			case Act.Stomp: leanTo = -0.08f; armLTo = 0.9f; break;
			case Act.Net:
				// The net back over the shoulder, then across in front, then down.
				if ( a < NetWindup ) { armRTo = 2.6f; swingTo = 1.3f; leanTo = -0.12f; }
				else if ( a < NetWindup + NetSwing ) { armRTo = 1.4f; swingTo = MathX.Lerp( 1.3f, -1.1f, (a - NetWindup) / NetSwing ); leanTo = 0.12f; }
				else { armRTo = 0.5f; swingTo = -0.6f; leanTo = 0.2f; hunchTo = 0.3f; }
				break;
			case Act.Jar:
				var phase = (a - JarAim) % 0.9f;
				armLTo = a < JarAim ? -0.3f : phase < 0.35f ? 2.8f : 1.2f;
				reachTo = a < JarAim ? 1f : 0f;
				break;
			case Act.Flash: leanTo = 0.18f; hunchTo = 0.35f; armLTo = 0.6f; armRTo = 0.6f; break;
			case Act.Stagger: leanTo = -0.12f + 0.06f * MathF.Sin( a * 5f ); armLTo = 2.4f; armRTo = 2.4f; hunchTo = -0.2f; break;
			case Act.Dead: leanTo = 0.35f * dying; hunchTo = 0.6f * dying; armLTo = 0f; armRTo = 0f; break;
		}
		SmoothKit.Spring( ref lean, ref leanV, leanTo, 2.2f, 0.6f, dt );
		SmoothKit.Spring( ref hunch, ref hunchV, hunchTo, 2.5f, 0.7f, dt );
		SmoothKit.Spring( ref armL, ref armLV, armLTo, 2.4f, 0.65f, dt );
		SmoothKit.Spring( ref armR, ref armRV, armRTo, act == Act.Net ? 3.2f : 2.4f, 0.65f, dt );
		SmoothKit.Spring( ref swing, ref swingV, swingTo, act == Act.Net && a >= NetWindup ? 5f : 2.5f, 0.75f, dt );
		SmoothKit.Spring( ref reach, ref reachV, reachTo, 3f, 0.7f, dt );
		bob = MathX.Lerp( bob, stepping * 0.35f, 1f - MathF.Exp( -10f * dt ) );
		var sink = act == Act.Dead ? dying * 3f : 0f;
		var pelvis = new Vector3( mid.X, GlobalPosition.Y + HipY - 0.35f + bob - sink, mid.Z );
		body.GlobalTransform = new Transform3D( basis, pelvis - Vector3.Up * HipY );
		chest.Rotation = new Vector3( -lean - hunch * 0.5f, 0f, 0.04f * MathF.Sin( t * 0.9f ) );
		helmet.Rotation = new Vector3( -hunch * 0.6f, 0.08f * MathF.Sin( t * 0.5f ), 0f );

		// Legs to the boots.
		for ( var s = 0; s < 2; s++ )
		{
			var hip = body.ToGlobal( new Vector3( s == 0 ? -HipX : HipX, HipY - 0.2f, 0f ) );
			var ankle = foot[s];
			if ( hip.DistanceTo( ankle ) > Thigh + Shin ) ankle = hip + (ankle - hip).Normalized() * (Thigh + Shin - 0.01f);
			Leg( s, hip, ankle );
			boots[s].GlobalTransform = new Transform3D( basis, ankle + Vector3.Down * 0.15f );
		}

		// Arms: hanging with a slow sway, raised by the moves; the right one swings the net.
		var walkSwing = MathF.Sin( t * 2.2f ) * 0.2f * MathF.Abs( moving );
		shoulders[0].Rotation = new Vector3( armL + walkSwing + reach * 0.4f, -reach * 0.3f, -0.25f - reach * 0.2f );
		shoulders[1].Rotation = new Vector3( armR - walkSwing, swing, 0.25f );
		elbows[0].Rotation = new Vector3( 0.35f + reach * 0.9f, 0f, 0f );
		elbows[1].Rotation = new Vector3( 0.4f, 0f, 0f );
		netPole.Rotation = new Vector3( -0.9f + armR * 0.2f, 0f, 0f );

		// The eye: it looks for the nearest player; it glows hot charging the flash.
		var charge = FlashCharging ? MathX.Clamp( a / FlashCharge, 0f, 1f ) : 0f;
		var flare = act == Act.Flash && a >= FlashCharge ? MathF.Max( 0f, 1f - (a - FlashCharge) * 2.5f ) : 0f;
		eyeGlow.EmissionEnergyMultiplier = 2.5f + charge * 12f + flare * 40f;
		if ( portLight is not null ) { portLight.LightEnergy = 2f + charge * 10f + flare * 40f; portLight.OmniRange = 9f + flare * 30f; }
		if ( Nearest is { } prey && eyeBall is not null )
		{
			var local = helmet.GlobalBasis.Orthonormalized().Inverse() * (prey.RealPosition + Vector3.Up - eyeBall.GlobalPosition).Normalized();
			eyeBall.Position = new Vector3( MathX.Clamp( local.X, -0.5f, 0.5f ) * 0.5f, MathX.Clamp( local.Y, -0.5f, 0.5f ) * 0.4f, -1.1f );
		}
		// Cut hoses whip and vent.
		for ( var s = 0; s < 2; s++ )
			if ( ventSide[s] && Rng.Float() < 0.5f )
				GpuFx.Bubble( chest.ToGlobal( new Vector3( s == 0 ? -1.1f : 1.1f, 5.6f, 1.9f ) ) + Rng.InSphere( 0.3f ), Rng.Float( 0.08f, 0.2f ), 0f, Rng.Float( 0.8f, 1.6f ) );
		if ( act == Act.Walk && Rng.Float() < dt * 1.5f ) GpuFx.Bubble( PortholeAt + Vector3.Up * 2.5f, Rng.Float( 0.12f, 0.25f ), 0f, 2f );
	}
}
