using Godot;

/// <summary>
/// The pistol shrimp's look, built in code in metres (facing -Z, standing on the floor, about knee to waist high): a lean
/// orange and red alien shrimp with the classic alien eyes on short stalks, long whip antennae, one huge snapping claw with
/// a brass hammer knuckle (its six-shooter) and one small claw it twirls, a curling tail fan like a duster coat, and the
/// cowboy kit: a battered brown hat (part 6, knocked off by a shot), a red bandana, and little boots with gold spurs on the
/// front walking legs that jingle as it scuttles.
/// </summary>
public partial class PistolShrimp
{
	/// <summary> Drawn this many times the model (playtest 12/2: 60% bigger, easier to see and hit). </summary>
	public const float Size = 1.6f;
	static readonly Color Shell = new( 0.92f, 0.36f, 0.16f );
	static readonly Color Stripe = new( 0.75f, 0.12f, 0.1f );
	static readonly Color Belly = new( 1f, 0.78f, 0.6f );
	static readonly Color Brass = new( 0.85f, 0.65f, 0.25f );
	static readonly Color HatBrown = new( 0.45f, 0.28f, 0.14f );
	static readonly Color BootBrown = new( 0.32f, 0.18f, 0.08f );
	public override Color Blood => new( 0.4f, 1f, 0.5f );
	public override GibRecipe Gibs => GibRecipes.Crab( Shell, Belly, Blood );

	Node3D body, head, tail, bigArm, bigWrist, hammer, smallWrist, hat;
	readonly List<Node3D> legs = new();
	readonly List<Node3D> tailLinks = new();
	readonly List<Node3D> feelers = new();
	Label3D drawSign;
	OmniLight3D flashLight;
	StandardMaterial3D glint;
	float snapFlash, cock, cockVel, raise, raiseVel, twirl, gait, lean, leanVel, lastJingle;

	/// <summary> The mouth of the big claw (where the bubble comes from), in the world. </summary>
	public Vector3 MuzzleAt => bigWrist is not null && IsInstanceValid( bigWrist ) && !ClawGone ? bigWrist.GlobalTransform * new Vector3( 0f, 0f, -0.34f ) : GlobalPosition + Vector3.Up * 0.5f * Size;

	void Build()
	{
		var shell = Sculpt.Paint( Shell, 0.35f );
		var stripe = Sculpt.Paint( Stripe, 0.4f );
		var belly = Sculpt.Paint( Belly, 0.5f );
		var brass = Sculpt.Paint( Brass, 0.3f, 0.8f );
		var felt = Sculpt.Paint( HatBrown, 0.85f );
		var dark = Sculpt.Paint( HatBrown.Darkened( 0.4f ), 0.85f );
		var leather = Sculpt.Paint( BootBrown, 0.6f );
		var red = Sculpt.Paint( new Color( 0.8f, 0.08f, 0.08f ), 0.7f );
		var white = Sculpt.Paint( new Color( 0.95f, 0.95f, 0.9f ), 0.7f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		var rim = Sculpt.Glow( new Color( 0.3f, 1f, 0.35f ), 2.5f );
		glint = Sculpt.Glow( new Color( 1f, 0.95f, 0.7f ), 0f );

		body = new Node3D { Name = "Body", Position = new Vector3( 0f, 0.42f * Size, 0f ), Scale = Vector3.One * Size };
		AddChild( body );
		// The carapace and its stripes, the rostrum spike, the pale belly.
		SmoothKit.Ball( body, new Vector3( 0f, 0f, -0.05f ), new Vector3( 0.36f, 0.32f, 0.62f ), shell, null, "Carapace" );
		for ( var k = 0; k < 3; k++ )
			SmoothKit.Ball( body, new Vector3( 0f, 0.01f, -0.22f + k * 0.16f ), new Vector3( 0.37f, 0.31f, 0.05f ), stripe, null, "Stripe" );
		SmoothKit.Ball( body, new Vector3( 0f, -0.08f, -0.03f ), new Vector3( 0.3f, 0.2f, 0.55f ), belly, null, "Belly" );
		head = Sculpt.Joint( body, new Vector3( 0f, 0.04f, -0.32f ), "Head" );
		Sculpt.Cone( head, new Vector3( 0f, 0.02f, -0.02f ), new Vector3( 0f, 0.06f, -0.22f ), 0.05f, shell, 8, "Rostrum" );

		// The eyes: alien almonds on glowing rims, on short stalks.
		foreach ( var x in new[] { -1f, 1f } )
		{
			var stalkTo = new Vector3( x * 0.09f, 0.13f, -0.1f );
			SmoothKit.Tube( head, new Vector3( x * 0.05f, 0.05f, -0.02f ), stalkTo, 0.03f, 0.025f, shell, "Eye Stalk" );
			var eye = new Node3D { Name = "Alien Eye", Position = stalkTo };
			head.AddChild( eye );
			eye.Basis = new Basis( new Quaternion( Vector3.Back, new Vector3( x * 0.6f, 0.2f, -0.8f ).Normalized() ) ) * new Basis( Vector3.Back, -x * MathX.Rad( 38f ) );
			Sculpt.Blob( eye, Vector3.Zero, new Vector3( 0.07f, 0.11f, 0.06f ), rim, name: "Eye Rim" );
			Sculpt.Blob( eye, new Vector3( 0f, 0f, 0.012f ), new Vector3( 0.058f, 0.095f, 0.055f ), black, name: "Eye" );
			var part = CreaturePart.Create( this, x < 0f ? 2 : 3, x < 0f ? "Shrimp Eye L" : "Shrimp Eye R", 0.07f );
			head.AddChild( part );
			part.Position = stalkTo;
			// Long whip antennae sweeping back over the hat.
			var feeler = Sculpt.Joint( head, new Vector3( x * 0.04f, 0.04f, -0.12f ), "Feeler" );
			SmoothKit.Tube( feeler, Vector3.Zero, new Vector3( x * 0.25f, 0.35f, 0.1f ), 0.012f, 0.008f, stripe, "Feeler Piece" );
			SmoothKit.Tube( feeler, new Vector3( x * 0.25f, 0.35f, 0.1f ), new Vector3( x * 0.4f, 0.4f, 0.65f ), 0.008f, 0.004f, stripe, "Feeler Piece" );
			feelers.Add( feeler );
		}

		// The hat: a dented crown with a band, a wide brim turned up at the sides, tipped back on its head.
		hat = new Node3D { Name = "Hat", Position = new Vector3( 0f, 0.2f, -0.02f ), Rotation = new Vector3( 0.18f, 0f, 0.06f ) };
		head.AddChild( hat );
		SmoothKit.Ball( hat, new Vector3( 0f, 0.012f, 0f ), new Vector3( 0.42f, 0.03f, 0.46f ), felt, null, "Brim" );
		foreach ( var x in new[] { -1f, 1f } )
			SmoothKit.Ball( hat, new Vector3( x * 0.17f, 0.04f, 0f ), new Vector3( 0.1f, 0.03f, 0.4f ), felt, Basis.FromEuler( new Vector3( 0f, 0f, x * 0.7f ) ), "Brim Curl" );
		SmoothKit.Ball( hat, new Vector3( 0f, 0.08f, 0f ), new Vector3( 0.22f, 0.15f, 0.26f ), felt, null, "Crown" );
		SmoothKit.Ball( hat, new Vector3( 0f, 0.045f, 0f ), new Vector3( 0.235f, 0.045f, 0.275f ), dark, null, "Band" );
		Sculpt.Blob( hat, new Vector3( 0f, 0.15f, 0.01f ), new Vector3( 0.05f, 0.02f, 0.18f ), dark, name: "Dent" );
		var hatPart = CreaturePart.Create( this, 6, "Shrimp Hat", 0.13f );
		hat.AddChild( hatPart );
		hatPart.Position = new Vector3( 0f, 0.07f, 0f );

		// The bandana: a red kerchief knotted at the neck, the point hanging down the front, white spots.
		Sculpt.Blob( body, new Vector3( 0f, 0.02f, -0.3f ), new Vector3( 0.3f, 0.1f, 0.1f ), red, name: "Bandana" );
		Sculpt.Cone( body, new Vector3( 0f, -0.02f, -0.34f ), new Vector3( 0f, -0.16f, -0.36f ), 0.1f, red, 3, "Bandana Point" );
		foreach ( var x in new[] { -0.07f, 0.06f } )
			Sculpt.Blob( body, new Vector3( x, -0.04f, -0.37f ), Vector3.One * 0.018f, white, name: "Bandana Spot" );

		// The big claw (its six-shooter) on the right: an arm, a fat palm, a fixed finger and the hammer on top.
		bigArm = Sculpt.Joint( body, new Vector3( 0.14f, -0.04f, -0.26f ), "Big Arm" );
		SmoothKit.Tube( bigArm, Vector3.Zero, new Vector3( 0.06f, -0.02f, -0.18f ), 0.04f, 0.045f, shell, "Arm" );
		bigWrist = Sculpt.Joint( bigArm, new Vector3( 0.06f, -0.02f, -0.18f ), "Big Wrist" );
		SmoothKit.Ball( bigWrist, new Vector3( 0f, 0f, -0.1f ), new Vector3( 0.16f, 0.14f, 0.26f ), shell, null, "Palm" );
		SmoothKit.Ball( bigWrist, new Vector3( 0f, 0.035f, -0.12f ), new Vector3( 0.165f, 0.03f, 0.2f ), stripe, null, "Palm Stripe" );
		SmoothKit.Tube( bigWrist, new Vector3( 0f, -0.03f, -0.2f ), new Vector3( 0f, -0.04f, -0.34f ), 0.05f, 0.03f, shell, "Fixed Finger" );
		hammer = Sculpt.Joint( bigWrist, new Vector3( 0f, 0.05f, -0.16f ), "Hammer" );
		SmoothKit.Tube( hammer, Vector3.Zero, new Vector3( 0f, 0.01f, -0.18f ), 0.04f, 0.03f, shell, "Hammer Finger" );
		SmoothKit.Ball( hammer, new Vector3( 0f, 0.035f, 0.0f ), new Vector3( 0.07f, 0.06f, 0.07f ), brass, null, "Hammer Knuckle" );
		Sculpt.Blob( hammer, new Vector3( 0.02f, 0.065f, 0.0f ), Vector3.One * 0.02f, glint, name: "Glint" );
		var clawPart = CreaturePart.Create( this, 5, "Shrimp Big Claw", 0.11f );
		bigWrist.AddChild( clawPart );
		clawPart.Position = new Vector3( 0f, 0f, -0.12f );
		flashLight = new OmniLight3D { Name = "Snap Flash", LightColor = new Color( 0.8f, 0.95f, 1f ), LightEnergy = 0f, OmniRange = 4f, ShadowEnabled = false, Position = new Vector3( 0f, 0f, -0.34f ) };
		bigWrist.AddChild( flashLight );

		// The little claw on the left, twirled like a pistol.
		var smallArm = Sculpt.Joint( body, new Vector3( -0.12f, -0.05f, -0.26f ), "Small Arm" );
		SmoothKit.Tube( smallArm, Vector3.Zero, new Vector3( -0.04f, -0.02f, -0.14f ), 0.022f, 0.022f, shell, "Arm" );
		smallWrist = Sculpt.Joint( smallArm, new Vector3( -0.04f, -0.02f, -0.14f ), "Small Wrist" );
		SmoothKit.Ball( smallWrist, new Vector3( 0f, 0f, -0.04f ), new Vector3( 0.05f, 0.04f, 0.09f ), shell, null, "Small Palm" );
		SmoothKit.Tube( smallWrist, new Vector3( 0.01f, 0f, -0.07f ), new Vector3( 0.012f, 0.0f, -0.12f ), 0.012f, 0.006f, shell, "Small Finger" );
		SmoothKit.Tube( smallWrist, new Vector3( -0.01f, 0f, -0.07f ), new Vector3( -0.012f, 0.0f, -0.12f ), 0.012f, 0.006f, shell, "Small Finger" );

		// Four pairs of walking legs; the front two pairs wear boots with gold spurs.
		for ( var k = 0; k < 8; k++ )
		{
			var x = k < 4 ? -1f : 1f;
			var row = k % 4;
			var hip = Sculpt.Joint( body, new Vector3( x * 0.11f, -0.12f, -0.18f + row * 0.11f ), "Hip" );
			var knee = new Vector3( x * 0.14f, 0.06f, 0f );
			var foot = new Vector3( x * 0.22f, -0.3f, (row - 1.5f) * 0.04f );
			SmoothKit.Tube( hip, Vector3.Zero, knee, 0.018f, 0.016f, shell, "Thigh" );
			SmoothKit.Tube( hip, knee, foot, 0.016f, 0.01f, shell, "Shin" );
			if ( row < 2 )
			{
				// A little cowboy boot: a shaft, a pointed toe, a heel, and a spur rowel at the back.
				SmoothKit.Tube( hip, foot + new Vector3( 0f, 0.09f, 0f ), foot + new Vector3( 0f, 0.01f, 0f ), 0.03f, 0.028f, leather, "Boot Shaft" );
				SmoothKit.Ball( hip, foot + new Vector3( 0f, -0.005f, -0.025f ), new Vector3( 0.05f, 0.03f, 0.09f ), leather, null, "Boot Toe" );
				Sculpt.Blob( hip, foot + new Vector3( 0f, -0.01f, 0.025f ), new Vector3( 0.035f, 0.03f, 0.03f ), dark, name: "Boot Heel" );
				var rowel = foot + new Vector3( 0f, 0.01f, 0.06f );
				Sculpt.Limb( hip, foot + new Vector3( 0f, 0.01f, 0.03f ), rowel, 0.005f, 0.005f, brass, "Spur" );
				for ( var p = 0; p < 5; p++ )
				{
					var a = p * MathF.Tau / 5f;
					Sculpt.Cone( hip, rowel, rowel + new Vector3( 0f, MathF.Sin( a ), MathF.Cos( a ) ) * 0.022f, 0.005f, brass, 4, "Rowel" );
				}
			}
			hip.SetMeta( "side", x );
			legs.Add( hip );
		}

		// The tail: five banded links curling under, and a fan that flicks like a duster coat.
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
			SmoothKit.Fin( link, Vector3.Zero, SmoothKit.Aim( new Vector3( MathF.Sin( a ), 0f, MathF.Cos( a ) ), Vector3.Up ), 0.16f, 0.09f, shell, 0.05f );
		}
		tailLinks.Add( link );

		// What else can be shot: the head (0) and the body (1).
		var headPart = CreaturePart.Create( this, 0, "Shrimp Head", 0.15f );
		head.AddChild( headPart );
		var bodyPart = CreaturePart.Create( this, 1, "Shrimp Body", 0.2f );
		body.AddChild( bodyPart );
		bodyPart.Position = new Vector3( 0f, 0f, 0.05f );

		// "DRAW!" over its head while it squares up.
		drawSign = new Label3D
		{
			Name = "Draw Sign", Text = "DRAW!", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 64, PixelSize = 0.004f,
			Modulate = new Color( 1f, 0.85f, 0.3f ), OutlineModulate = new Color( 0.3f, 0.1f, 0.02f ), OutlineSize = 14, NoDepthTest = true,
			Position = new Vector3( 0f, 1.05f * Size, 0f ), Visible = false, Font = UiStyle.Display,
		};
		AddChild( drawSign );
	}

	void Pose( float t, float dt )
	{
		var a = (float)sinceAct;
		var drawing = act is Act.Draw or Act.Fan && fired == 0;
		var draw = act == Act.Fan ? FanDrawTime : DrawTime;
		// The hammer cocks back during the draw and slams on each snap; the claw rises to aim.
		var cockWant = drawing ? MathX.Clamp( a / draw, 0f, 1f ) : 0f;
		SmoothKit.Spring( ref cock, ref cockVel, cockWant, drawing ? 3f : 12f, 0.5f, dt );
		var raiseWant = act is Act.Draw or Act.Fan or Act.Blast ? 1f : 0f;
		SmoothKit.Spring( ref raise, ref raiseVel, raiseWant, 4f, 0.6f, dt );
		var leanWant = act == Act.Stagger ? -1f : drawing ? 0.3f : 0f;
		SmoothKit.Spring( ref lean, ref leanVel, leanWant, 3f, 0.5f, dt );
		snapFlash = MathX.Approach( snapFlash, 0f, dt * 8f );

		var speed = Puppet ? puppetSpeed : agent?.Velocity.Flat().Length() ?? 0f;
		gait += dt * (2f + speed * 5f);
		body.Position = new Vector3( 0f, (0.42f + MathF.Abs( MathF.Sin( gait ) ) * 0.015f * MathF.Min( 1f, speed )) * Size, 0f );
		body.Rotation = new Vector3( lean * 0.3f - snapFlash * 0.15f, 0f, MathF.Sin( gait * 0.5f ) * 0.03f * MathF.Min( 1f, speed ) );
		for ( var i = 0; i < legs.Count; i++ )
		{
			var side = (float)legs[i].GetMeta( "side" );
			var phase = gait + (i % 4) * 1.5f + (side < 0f ? 0f : MathF.PI);
			var step = MathF.Min( 1f, speed / 2f );
			legs[i].Rotation = new Vector3( 0f, MathF.Sin( phase ) * 0.4f * step, side * MathF.Max( 0f, MathF.Cos( phase ) ) * 0.25f * step );
		}
		// The spurs jingle as it scuttles.
		if ( speed > 1f && t - lastJingle > 0.45f ) { lastJingle = t; Sfx.Play( "spur_jingle", GlobalPosition, 0.35f, Rng.Float( 0.95f, 1.15f ) ); }
		for ( var i = 0; i < tailLinks.Count; i++ )
			tailLinks[i].Rotation = new Vector3( 0.18f + MathF.Sin( t * 2f - i * 0.6f ) * 0.06f + (act == Act.Strafe ? MathF.Sin( t * 9f - i ) * 0.1f : 0f), 0f, 0f );
		foreach ( var f in feelers ) f.Rotation = new Vector3( MathF.Sin( t * 1.6f + f.Position.X * 20f ) * 0.15f, MathF.Sin( t * 1.1f + f.Position.X * 9f ) * 0.15f, 0f );
		if ( !ClawGone )
		{
			// Up from the hip to point along the aim.
			var local = GlobalTransform.AffineInverse() * aim;
			var pitchToAim = MathF.Atan2( local.Y - 0.4f, MathF.Max( 0.5f, -local.Z ) );
			bigArm.Rotation = new Vector3( raise * (0.3f + pitchToAim) - snapFlash * 0.4f, raise * -0.1f, 0f );
			bigWrist.Rotation = new Vector3( -raise * 0.2f, 0f, 0f );
			hammer.Rotation = new Vector3( cock * 0.9f, 0f, 0f );
			glint.EmissionEnergyMultiplier = drawing ? 6f * MathF.Pow( MathF.Max( 0f, MathF.Sin( a * 12f ) ), 4f ) : 0f;
			flashLight.LightEnergy = snapFlash * 6f;
		}
		// The little claw twirls while it strafes (and idles round now and then).
		twirl += dt * (act == Act.Strafe ? 18f : MathF.Max( 0f, MathF.Sin( t * 0.4f ) ) * 6f);
		smallWrist.Rotation = new Vector3( 0f, 0f, twirl );
		drawSign.Visible = drawing && !IsDead;
		drawSign.Scale = Vector3.One * (1f + 0.15f * MathF.Sin( t * 14f ));
	}

	/// <summary> The big claw is shot off: it falls away as a gib and the shrimp can only rush and pinch. </summary>
	void ShootClawOff()
	{
		ClawGone = true;
		ClawsOff++;
		if ( bigArm is not null && IsInstanceValid( bigArm ) )
		{
			GibKit.Chips( Gibs, bigWrist.GlobalPosition, Vector3.Up, Ahead, 0.12f, 3, 0.5f );
			bigArm.Visible = false;
			DropParts( bigArm );
		}
		Sfx.Play( "shell_crack", MuzzleAt, 0.9f, 1.3f );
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

	/// <summary> The hat flies off with the shot and floats down. </summary>
	void KnockHatOff( Vector3 direction, bool slow = false )
	{
		if ( HatGone || hat is null || !IsInstanceValid( hat ) ) return;
		HatGone = true;
		HatsOff++;
		var at = hat.GlobalTransform;
		var flying = new ShrimpHat { Name = "Shrimp Hat Flying", Velocity = direction.Flat().SafeNormal() * (slow ? 1f : 3f) + Vector3.Up * (slow ? 1.5f : 3f) };
		GetTree().CurrentScene.AddChild( flying );
		hat.Reparent( flying, false );
		flying.GlobalTransform = at;
		hat.Transform = Transform3D.Identity;
		DropParts( hat );
		hat = null;
		Sfx.Play( "shrimp_ricochet", at.Origin, 0.6f, 1.3f );
	}
}

/// <summary> A shrimp's hat knocked off: it flips up, then drifts down rocking and settles on the floor for a while. </summary>
public partial class ShrimpHat : Node3D
{
	public Vector3 Velocity;
	float age, spin = 7f;

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		var floor = SeaTerrain.HeightAt( GlobalPosition.X, GlobalPosition.Z );
		if ( GlobalPosition.Y > floor + 0.03f )
		{
			Velocity += Vector3.Down * 2.2f * dt;
			Velocity = Velocity.Lerp( Velocity with { X = 0f, Z = 0f }, dt * 0.8f );
			GlobalPosition += Velocity * dt;
			spin = MathX.Approach( spin, 0f, dt * 4f );
			Rotation = new Vector3( MathF.Sin( age * 3f ) * 0.4f * (1f - MathF.Min( 1f, age / 4f )), Rotation.Y + spin * dt, MathF.Cos( age * 2.6f ) * 0.3f * (1f - MathF.Min( 1f, age / 4f )) );
		}
		else
		{
			GlobalPosition = GlobalPosition with { Y = floor + 0.03f };
			Rotation = Rotation with { X = 0f, Z = 0f };
		}
		if ( age > 20f ) QueueFree();
	}
}
