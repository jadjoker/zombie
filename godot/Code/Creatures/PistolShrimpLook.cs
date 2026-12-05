using Godot;

/// <summary>
/// The pistol shrimp's look (issue #56: a real snapping shrimp the alien trash evolved; no cowboy kit), built in code in
/// metres (facing -Z, standing on the floor, about knee to waist high): a lean salmon pink shrimp with red bands, the
/// classic alien eyes peeking out under its head shield, long whip antennae, a small claw it snips, a curling tail fan,
/// and one absurdly huge snapping claw grown round a swallowed battery: the black and copper cell shows through cracks
/// in the shell with neon green fluid glowing in them (brighter as it charges and heats, pulsing when it overheats),
/// a brass terminal at the back, and two copper prongs at the tip that spark as it cocks.
/// </summary>
public partial class PistolShrimp
{
	/// <summary> Drawn this many times the model (playtest 12/2: 60% bigger, easier to see and hit). </summary>
	public const float Size = 1.6f;
	static readonly Color Shell = new( 1f, 0.56f, 0.42f );
	static readonly Color Stripe = new( 0.86f, 0.28f, 0.24f );
	static readonly Color Belly = new( 1f, 0.86f, 0.78f );
	static readonly Color Copper = new( 0.85f, 0.45f, 0.2f );
	static readonly Color Brass = new( 0.85f, 0.7f, 0.3f );
	static readonly Color Neon = new( 0.35f, 1f, 0.35f );
	public override Color Blood => new( 0.4f, 1f, 0.5f );
	public override GibRecipe Gibs => GibRecipes.Crab( Shell, Belly, Blood );

	Node3D body, head, tail, bigArm, bigWrist, hammer, smallWrist;
	readonly List<Node3D> legs = new();
	readonly List<Node3D> tailLinks = new();
	readonly List<Node3D> feelers = new();
	OmniLight3D flashLight, batteryLight;
	StandardMaterial3D spark, fluid;
	float snapFlash, cock, cockVel, raise, raiseVel, snip, gait, lean, leanVel, lastSteam;

	/// <summary> The mouth of the big claw (between the prongs, where the bubble comes from), in the world. </summary>
	public Vector3 MuzzleAt => bigWrist is not null && IsInstanceValid( bigWrist ) && !ClawGone ? bigWrist.GlobalTransform * new Vector3( 0f, 0f, -0.46f ) : GlobalPosition + Vector3.Up * 0.5f * Size;

	/// <summary> The battery in the claw, in the world (tests aim at it). </summary>
	public Vector3 BatteryAt => bigWrist is not null && IsInstanceValid( bigWrist ) && !ClawGone ? bigWrist.GlobalTransform * new Vector3( 0.06f, 0.06f, -0.12f ) : GlobalPosition;

	void Build()
	{
		var shell = Sculpt.Paint( Shell, 0.3f );
		var stripe = Sculpt.Paint( Stripe, 0.35f );
		var belly = Sculpt.Paint( Belly, 0.45f );
		var copper = Sculpt.Paint( Copper, 0.3f, 0.75f );
		var brass = Sculpt.Paint( Brass, 0.3f, 0.8f );
		var casing = Sculpt.Paint( new Color( 0.07f, 0.07f, 0.08f ), 0.35f, 0.3f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		var rim = Sculpt.Glow( new Color( 0.3f, 1f, 0.35f ), 2.5f );
		spark = Sculpt.Glow( new Color( 0.85f, 1f, 0.85f ), 0f );
		fluid = Sculpt.Glow( Neon, 1.5f );

		body = new Node3D { Name = "Body", Position = new Vector3( 0f, 0.42f * Size, 0f ), Scale = Vector3.One * Size };
		AddChild( body );
		// The carapace and its bands, the pale belly.
		SmoothKit.Ball( body, new Vector3( 0f, 0f, -0.05f ), new Vector3( 0.34f, 0.3f, 0.62f ), shell, null, "Carapace" );
		for ( var k = 0; k < 3; k++ )
			SmoothKit.Ball( body, new Vector3( 0f, 0.01f, -0.2f + k * 0.16f ), new Vector3( 0.35f, 0.29f, 0.045f ), stripe, null, "Band" );
		SmoothKit.Ball( body, new Vector3( 0f, -0.08f, -0.03f ), new Vector3( 0.28f, 0.19f, 0.55f ), belly, null, "Belly" );
		head = Sculpt.Joint( body, new Vector3( 0f, 0.04f, -0.32f ), "Head" );
		// The head shield: a rounded hood the eyes peek out from under, with a short rostrum.
		SmoothKit.Ball( head, new Vector3( 0f, 0.06f, -0.06f ), new Vector3( 0.26f, 0.12f, 0.22f ), shell, null, "Head Shield" );
		Sculpt.Cone( head, new Vector3( 0f, 0.07f, -0.15f ), new Vector3( 0f, 0.06f, -0.24f ), 0.035f, shell, 8, "Rostrum" );

		// The eyes: alien almonds on glowing rims, tucked under the shield's front edge.
		foreach ( var x in new[] { -1f, 1f } )
		{
			var stalkTo = new Vector3( x * 0.08f, 0.02f, -0.15f );
			SmoothKit.Tube( head, new Vector3( x * 0.04f, 0.02f, -0.06f ), stalkTo, 0.03f, 0.025f, shell, "Eye Stalk" );
			var eye = new Node3D { Name = "Alien Eye", Position = stalkTo };
			head.AddChild( eye );
			eye.Basis = new Basis( new Quaternion( Vector3.Back, new Vector3( x * 0.6f, 0.1f, -0.8f ).Normalized() ) ) * new Basis( Vector3.Back, -x * MathX.Rad( 38f ) );
			Sculpt.Blob( eye, Vector3.Zero, new Vector3( 0.065f, 0.1f, 0.055f ), rim, name: "Eye Rim" );
			Sculpt.Blob( eye, new Vector3( 0f, 0f, 0.012f ), new Vector3( 0.054f, 0.088f, 0.05f ), black, name: "Eye" );
			var part = CreaturePart.Create( this, x < 0f ? 2 : 3, x < 0f ? "Shrimp Eye L" : "Shrimp Eye R", 0.07f );
			head.AddChild( part );
			part.Position = stalkTo;
			// Long whip antennae sweeping back.
			var feeler = Sculpt.Joint( head, new Vector3( x * 0.04f, 0.03f, -0.16f ), "Feeler" );
			SmoothKit.Tube( feeler, Vector3.Zero, new Vector3( x * 0.25f, 0.35f, 0.1f ), 0.012f, 0.008f, stripe, "Feeler Piece" );
			SmoothKit.Tube( feeler, new Vector3( x * 0.25f, 0.35f, 0.1f ), new Vector3( x * 0.4f, 0.4f, 0.65f ), 0.008f, 0.004f, stripe, "Feeler Piece" );
			feelers.Add( feeler );
		}

		// The big claw on the right, as big again as the shrimp: an arm, a huge palm, a fixed finger and the cocking finger.
		bigArm = Sculpt.Joint( body, new Vector3( 0.15f, -0.04f, -0.26f ), "Big Arm" );
		SmoothKit.Tube( bigArm, Vector3.Zero, new Vector3( 0.07f, -0.02f, -0.2f ), 0.05f, 0.055f, shell, "Arm" );
		bigWrist = Sculpt.Joint( bigArm, new Vector3( 0.07f, -0.02f, -0.2f ), "Big Wrist" );
		SmoothKit.Ball( bigWrist, new Vector3( 0f, 0f, -0.12f ), new Vector3( 0.23f, 0.2f, 0.36f ), shell, null, "Palm" );
		SmoothKit.Ball( bigWrist, new Vector3( 0f, -0.02f, -0.13f ), new Vector3( 0.235f, 0.04f, 0.28f ), stripe, null, "Palm Band" );
		SmoothKit.Tube( bigWrist, new Vector3( 0f, -0.04f, -0.27f ), new Vector3( 0f, -0.05f, -0.44f ), 0.065f, 0.04f, shell, "Fixed Finger" );
		hammer = Sculpt.Joint( bigWrist, new Vector3( 0f, 0.06f, -0.22f ), "Snapping Finger" );
		SmoothKit.Tube( hammer, Vector3.Zero, new Vector3( 0f, 0.0f, -0.22f ), 0.055f, 0.035f, shell, "Snapping Finger" );
		SmoothKit.Ball( hammer, new Vector3( 0f, 0.02f, -0.02f ), new Vector3( 0.08f, 0.07f, 0.08f ), stripe, null, "Knuckle" );

		// The battery it grew round: the cell bulging out of the palm's top, seen through cracks with green glowing in them.
		SmoothKit.Tube( bigWrist, new Vector3( 0.06f, 0.07f, -0.02f ), new Vector3( 0.06f, 0.07f, -0.22f ), 0.06f, 0.06f, casing, "Battery Cell" );
		SmoothKit.Tube( bigWrist, new Vector3( 0.06f, 0.07f, -0.22f ), new Vector3( 0.06f, 0.07f, -0.25f ), 0.062f, 0.062f, copper, "Battery Band" );
		SmoothKit.Tube( bigWrist, new Vector3( 0.06f, 0.07f, 0.0f ), new Vector3( 0.06f, 0.07f, 0.04f ), 0.022f, 0.022f, brass, "Battery Terminal" );
		for ( var k = 0; k < 4; k++ )
		{
			// Jagged cracks across the shell round the cell, the fluid glowing in them.
			var z = -0.03f - k * 0.055f;
			var side = k % 2 == 0 ? 1f : -1f;
			Sculpt.Limb( bigWrist, new Vector3( 0.1f + side * 0.02f, 0.09f, z ), new Vector3( 0.12f, 0.03f, z - 0.03f ), 0.012f, 0.006f, fluid, "Crack" );
			Sculpt.Limb( bigWrist, new Vector3( 0.02f, 0.11f, z + 0.01f ), new Vector3( 0.0f, 0.12f, z - 0.025f ), 0.01f, 0.005f, fluid, "Crack" );
		}
		Sculpt.Blob( bigWrist, new Vector3( 0.07f, 0.1f, -0.12f ), new Vector3( 0.03f, 0.02f, 0.09f ), fluid, name: "Battery Window" );
		var batteryPart = CreaturePart.Create( this, 6, "Shrimp Battery", 0.08f );
		bigWrist.AddChild( batteryPart );
		batteryPart.Position = new Vector3( 0.06f, 0.07f, -0.12f );
		batteryLight = new OmniLight3D { Name = "Battery Glow", LightColor = Neon, LightEnergy = 0.4f, OmniRange = 1.4f, ShadowEnabled = false, Position = new Vector3( 0.06f, 0.14f, -0.12f ) };
		bigWrist.AddChild( batteryLight );
		// The prongs at the tip: two copper spikes with a spark jumping between them.
		foreach ( var x in new[] { -1f, 1f } )
			Sculpt.Cone( bigWrist, new Vector3( x * 0.03f, -0.03f, -0.4f ), new Vector3( x * 0.035f, -0.02f, -0.5f ), 0.014f, copper, 6, "Prong" );
		Sculpt.Blob( bigWrist, new Vector3( 0f, -0.02f, -0.48f ), new Vector3( 0.05f, 0.02f, 0.02f ), spark, name: "Spark" );
		var clawPart = CreaturePart.Create( this, 5, "Shrimp Big Claw", 0.13f );
		bigWrist.AddChild( clawPart );
		clawPart.Position = new Vector3( 0f, -0.03f, -0.2f );
		flashLight = new OmniLight3D { Name = "Snap Flash", LightColor = new Color( 0.8f, 1f, 0.85f ), LightEnergy = 0f, OmniRange = 4f, ShadowEnabled = false, Position = new Vector3( 0f, 0f, -0.46f ) };
		bigWrist.AddChild( flashLight );

		// The little claw on the left, snipping now and then.
		var smallArm = Sculpt.Joint( body, new Vector3( -0.12f, -0.05f, -0.26f ), "Small Arm" );
		SmoothKit.Tube( smallArm, Vector3.Zero, new Vector3( -0.04f, -0.02f, -0.14f ), 0.022f, 0.022f, shell, "Arm" );
		smallWrist = Sculpt.Joint( smallArm, new Vector3( -0.04f, -0.02f, -0.14f ), "Small Wrist" );
		SmoothKit.Ball( smallWrist, new Vector3( 0f, 0f, -0.04f ), new Vector3( 0.05f, 0.04f, 0.09f ), shell, null, "Small Palm" );
		SmoothKit.Tube( smallWrist, new Vector3( 0.01f, 0f, -0.07f ), new Vector3( 0.012f, 0.0f, -0.12f ), 0.012f, 0.006f, shell, "Small Finger" );
		SmoothKit.Tube( smallWrist, new Vector3( -0.01f, 0f, -0.07f ), new Vector3( -0.012f, 0.0f, -0.12f ), 0.012f, 0.006f, shell, "Small Finger" );

		// Four pairs of thin walking legs, banded.
		for ( var k = 0; k < 8; k++ )
		{
			var x = k < 4 ? -1f : 1f;
			var row = k % 4;
			var hip = Sculpt.Joint( body, new Vector3( x * 0.11f, -0.12f, -0.18f + row * 0.11f ), "Hip" );
			var knee = new Vector3( x * 0.14f, 0.06f, 0f );
			var foot = new Vector3( x * 0.22f, -0.3f, (row - 1.5f) * 0.04f );
			SmoothKit.Tube( hip, Vector3.Zero, knee, 0.018f, 0.016f, shell, "Thigh" );
			SmoothKit.Tube( hip, knee, foot, 0.016f, 0.008f, k % 2 == 0 ? stripe : shell, "Shin" );
			hip.SetMeta( "side", x );
			legs.Add( hip );
		}

		// The tail: five banded links curling under, and a fan.
		tail = Sculpt.Joint( body, new Vector3( 0f, 0.02f, 0.26f ), "Tail" );
		var link = tail;
		for ( var k = 0; k < 5; k++ )
		{
			var r = MathX.Lerp( 0.15f, 0.07f, k / 4f );
			SmoothKit.Ball( link, new Vector3( 0f, 0f, 0.06f ), new Vector3( r * 2f, r * 1.7f, 0.15f ), k % 2 == 0 ? shell : stripe, null, "Tail Link" );
			tailLinks.Add( link );
			if ( k == 1 )
			{
				var tailPart = CreaturePart.Create( this, 4, "Shrimp Tail", 0.13f );
				link.AddChild( tailPart );
				tailPart.Position = new Vector3( 0f, 0f, 0.06f );
			}
			link = Sculpt.Joint( link, new Vector3( 0f, -0.01f, 0.11f ), "Tail Link" );
		}
		for ( var k = 0; k < 5; k++ )
		{
			var a = (k - 2f) * 0.4f;
			SmoothKit.Fin( link, Vector3.Zero, SmoothKit.Aim( new Vector3( MathF.Sin( a ), 0f, MathF.Cos( a ) ), Vector3.Up ), 0.16f, 0.09f, k == 2 ? stripe : shell, 0.05f );
		}
		tailLinks.Add( link );

		// What else can be shot: the head (0) and the body (1).
		var headPart = CreaturePart.Create( this, 0, "Shrimp Head", 0.15f );
		head.AddChild( headPart );
		var bodyPart = CreaturePart.Create( this, 1, "Shrimp Body", 0.2f );
		body.AddChild( bodyPart );
		bodyPart.Position = new Vector3( 0f, 0f, 0.05f );
	}

	void Pose( float t, float dt )
	{
		var a = (float)sinceAct;
		var drawing = act is Act.Draw or Act.Fan or Act.Charge && fired == 0;
		var draw = DrawFor( act );
		var charge = drawing ? MathX.Clamp( a / draw, 0f, 1f ) : 0f;
		// The snapping finger cocks open during the draw and slams on each snap; the claw rises to aim.
		SmoothKit.Spring( ref cock, ref cockVel, charge, drawing ? 3f : 12f, 0.5f, dt );
		var raiseWant = act is Act.Draw or Act.Fan or Act.Blast or Act.Charge ? 1f : act == Act.Overheat ? 0.4f : 0f;
		SmoothKit.Spring( ref raise, ref raiseVel, raiseWant, 4f, 0.6f, dt );
		var leanWant = act is Act.Stagger or Act.Shorted ? -1f : drawing ? 0.3f : 0f;
		SmoothKit.Spring( ref lean, ref leanVel, leanWant, 3f, 0.5f, dt );
		snapFlash = MathX.Approach( snapFlash, 0f, dt * 8f );

		var speed = Puppet ? puppetSpeed : agent?.Velocity.Flat().Length() ?? 0f;
		gait += dt * (2f + speed * 5f);
		var twitch = act == Act.Shorted ? new Vector3( Rng.Float( -0.12f, 0.12f ), Rng.Float( -0.12f, 0.12f ), Rng.Float( -0.12f, 0.12f ) ) : Vector3.Zero;
		body.Position = new Vector3( 0f, (0.42f + MathF.Abs( MathF.Sin( gait ) ) * 0.015f * MathF.Min( 1f, speed )) * Size, 0f );
		body.Rotation = new Vector3( lean * 0.3f - snapFlash * 0.15f, 0f, MathF.Sin( gait * 0.5f ) * 0.03f * MathF.Min( 1f, speed ) ) + twitch;
		for ( var i = 0; i < legs.Count; i++ )
		{
			var side = (float)legs[i].GetMeta( "side" );
			var phase = gait + (i % 4) * 1.5f + (side < 0f ? 0f : MathF.PI);
			var step = MathF.Min( 1f, speed / 2f );
			legs[i].Rotation = new Vector3( 0f, MathF.Sin( phase ) * 0.4f * step, side * MathF.Max( 0f, MathF.Cos( phase ) ) * 0.25f * step );
		}
		for ( var i = 0; i < tailLinks.Count; i++ )
			tailLinks[i].Rotation = new Vector3( 0.18f + MathF.Sin( t * 2f - i * 0.6f ) * 0.06f + (act == Act.Strafe ? MathF.Sin( t * 9f - i ) * 0.1f : 0f), 0f, 0f );
		foreach ( var f in feelers ) f.Rotation = new Vector3( MathF.Sin( t * 1.6f + f.Position.X * 20f ) * 0.15f, MathF.Sin( t * 1.1f + f.Position.X * 9f ) * 0.15f, 0f );
		if ( !ClawGone )
		{
			// Up from the hip to point along the aim; an overheated claw shakes.
			var local = GlobalTransform.AffineInverse() * aim;
			var pitchToAim = MathF.Atan2( local.Y - 0.4f, MathF.Max( 0.5f, -local.Z ) );
			var shake = act == Act.Overheat ? MathF.Sin( t * 40f ) * 0.06f : 0f;
			bigArm.Rotation = new Vector3( raise * (0.3f + pitchToAim) - snapFlash * 0.4f + shake, raise * -0.1f, shake * 0.5f );
			bigWrist.Rotation = new Vector3( -raise * 0.2f, 0f, 0f );
			hammer.Rotation = new Vector3( cock * 0.9f, 0f, 0f );
			// The battery: dim at rest, brighter with heat and as it charges, pulsing hot when overheated, flickering when shorted.
			var glow = 1.2f + Heat * 0.8f + charge * (act == Act.Charge ? 6f : 3f);
			if ( act == Act.Overheat ) glow = 6f + MathF.Sin( t * 14f ) * 3f;
			if ( act == Act.Shorted ) glow = Rng.Float() < 0.3f ? 8f : 0.3f;
			fluid.EmissionEnergyMultiplier = glow;
			batteryLight.LightEnergy = glow * 0.35f;
			spark.EmissionEnergyMultiplier = drawing ? 8f * MathF.Pow( MathF.Max( 0f, MathF.Sin( a * (act == Act.Charge ? 30f : 18f) ) ), 4f ) : act == Act.Shorted && Rng.Float() < 0.25f ? 8f : 0f;
			flashLight.LightEnergy = snapFlash * 6f;
			// Steam off the claw while it overheats.
			if ( act == Act.Overheat && t - lastSteam > 0.08f )
			{
				lastSteam = t;
				var at = bigWrist.GlobalTransform * new Vector3( 0.06f, 0.12f, -0.12f );
				GpuFx.SandPuff( at, Vector3.Up * Rng.Float( 1f, 2f ) + Rng.InSphere( 0.4f ), new Color( 0.9f, 0.95f, 0.95f ), Rng.Float( 0.8f, 1.6f ), Rng.Float( 0.6f, 1f ) );
			}
			if ( act == Act.Shorted && Rng.Float() < 0.15f ) Sparks( BatteryAt, 2 );
		}
		// The little claw snips now and then.
		snip += dt * (act == Act.Strafe ? 14f : 4f);
		smallWrist.Rotation = new Vector3( 0f, 0f, MathF.Max( 0f, MathF.Sin( snip ) ) * 0.4f );
	}

	/// <summary> The big claw is shot off: it falls away as a gib and the shrimp can only rush and pinch. </summary>
	void ShootClawOff()
	{
		ClawGone = true;
		ClawsOff++;
		if ( bigArm is not null && IsInstanceValid( bigArm ) )
		{
			GibKit.Chips( Gibs, bigWrist.GlobalPosition, Vector3.Up, Ahead, 0.12f, 3, 0.5f );
			Sparks( bigWrist.GlobalPosition, 10 );
			TrashBits.Spill( GetTree().CurrentScene, bigWrist.GlobalPosition, Ahead, TrashBits.Kind.Battery );
			bigArm.Visible = false;
			DropParts( bigArm );
		}
		Sfx.Play( "shell_crack", MuzzleAt, 0.9f, 1.3f );
		Sfx.Play( "shrimp_short", MuzzleAt, 0.7f, 1.2f );
		if ( !IsDead && !Puppet ) Begin( Act.Walk );
	}

	/// <summary> Frees the hit shapes under a node that came off (so shots there pass through). </summary>
	static void DropParts( Node node )
	{
		foreach ( var child in node.GetChildren() )
		{
			if ( child is CreaturePart part ) part.QueueFree();
			else DropParts( child );
		}
	}
}
