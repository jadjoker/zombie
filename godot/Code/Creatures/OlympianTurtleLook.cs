using Godot;

/// <summary>
/// The Olympian Turtle's look, built in code in metres (facing -Z): a green sea turtle standing on its hind flippers, a
/// cream plastron in front and a domed shell of scutes on its back, the classic alien eyes, a gold laurel wreath, a gold
/// medal on a ribbon, a torch in the left flipper. The shell flies off as the discus, an iron ball sits in the right
/// flipper for the shot put, and a ring on the sand marks where the ball will land.
/// </summary>
public partial class OlympianTurtle
{
	static readonly Color SkinGreen = new( 0.35f, 0.6f, 0.4f );
	static readonly Color ShellBrown = new( 0.42f, 0.36f, 0.18f );
	static readonly Color Scute = new( 0.55f, 0.48f, 0.22f );
	static readonly Color Plastron = new( 0.95f, 0.88f, 0.65f );
	static readonly Color Gold = new( 0.96f, 0.76f, 0.26f );
	public override Color Blood => new( 0.4f, 1f, 0.5f );
	public override GibRecipe Gibs => GibRecipes.Crab( ShellBrown, Plastron, Blood );

	Node3D body, shell, head, armL, armR, legL, legR, ball, torch;
	readonly List<MeshInstance3D> flames = new();
	CreaturePart shellPart;
	MeshInstance3D ring;
	StandardMaterial3D ringMat;
	Vector3 shellRest;
	float slapKick;

	void Build()
	{
		var skin = Sculpt.Paint( SkinGreen, 0.5f );
		var spots = Sculpt.Paint( SkinGreen.Darkened( 0.3f ), 0.5f );
		var shellMat = Sculpt.Paint( ShellBrown, 0.45f );
		var scute = Sculpt.Paint( Scute, 0.4f );
		var cream = Sculpt.Paint( Plastron, 0.55f );
		var gold = Sculpt.Paint( Gold, 0.25f, 0.9f );
		var laurel = Sculpt.Paint( new Color( 0.85f, 0.7f, 0.2f ), 0.3f, 0.8f );
		var red = Sculpt.Paint( new Color( 0.8f, 0.1f, 0.12f ), 0.6f );
		var blue = Sculpt.Paint( new Color( 0.15f, 0.3f, 0.8f ), 0.6f );
		var iron = Sculpt.Paint( new Color( 0.2f, 0.2f, 0.22f ), 0.35f, 0.8f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		var rim = Sculpt.Glow( new Color( 0.3f, 1f, 0.35f ), 2.5f );

		body = new Node3D { Name = "Body" };
		AddChild( body );

		// Hind legs: stubby, standing on flat flipper feet.
		legL = Sculpt.Joint( body, new Vector3( -0.25f, 0.6f, 0.05f ), "Leg L" );
		legR = Sculpt.Joint( body, new Vector3( 0.25f, 0.6f, 0.05f ), "Leg R" );
		foreach ( var (leg, x) in new[] { (legL, -1f), (legR, 1f) } )
		{
			SmoothKit.Tube( leg, Vector3.Zero, new Vector3( x * 0.05f, -0.5f, -0.05f ), 0.15f, 0.12f, skin, "Leg" );
			SmoothKit.Ball( leg, new Vector3( x * 0.06f, -0.56f, -0.18f ), new Vector3( 0.16f, 0.05f, 0.26f ), skin, null, "Foot" );
		}

		// The body, the plastron in front with its seams.
		SmoothKit.Ball( body, new Vector3( 0f, 1.0f, 0f ), new Vector3( 0.46f, 0.6f, 0.36f ), skin, null, "Torso" );
		// The plastron is flush with the belly (playtest 12/2: it was a separate cream ball that read as a giant egg), its seams
		// laid on its surface. Sizes here are whole widths: SmoothKit balls are one across.
		SmoothKit.Ball( body, new Vector3( 0f, 1.0f, -0.04f ), new Vector3( 0.42f, 0.54f, 0.3f ), cream, null, "Plastron" );
		static float PlastronFront( float dy ) => -0.04f - 0.15f * MathF.Sqrt( MathF.Max( 0f, 1f - dy * dy / (0.27f * 0.27f) ) );
		for ( var k = 0; k < 4; k++ )
		{
			var dy = (k - 1.5f) * 0.12f;
			var half = 0.21f * MathF.Sqrt( MathF.Max( 0f, 1f - dy * dy / (0.27f * 0.27f) ) );
			Sculpt.Block( body, new Vector3( 0f, 1.0f + dy, PlastronFront( dy ) + 0.01f ), new Vector3( half * 1.6f, 0.012f, 0.012f ), spots, null, "Plastron Seam" );
		}
		for ( var k = 0; k < 5; k++ )
		{
			var dy = (k - 2f) * 0.09f;
			Sculpt.Block( body, new Vector3( 0f, 1.0f + dy, PlastronFront( dy ) + 0.01f ), new Vector3( 0.012f, 0.1f, 0.012f ), spots, null, "Plastron Seam" );
		}
		var plastron = CreaturePart.Create( this, 2, "Turtle Plastron", 0.45f );
		body.AddChild( plastron );
		plastron.Position = new Vector3( 0f, 1.0f, -0.18f );
		SmoothKit.Tube( body, new Vector3( 0f, 0.55f, 0.25f ), new Vector3( 0f, 0.4f, 0.45f ), 0.08f, 0.02f, skin, "Tail" );

		// The shell: a dome of scutes with a gold rim. It is the discus.
		shellRest = new Vector3( 0f, 1.05f, 0.22f );
		shell = Sculpt.Joint( body, shellRest, "Shell" );
		// Playtest 12/2: the rim and scutes were laid out as if the dome were twice its size, so they floated off it and the
		// back looked hollow. Now a filled dome a little wider than the body, an underside that closes the gap to the body,
		// scutes on its surface and the gold rim round its edge.
		const float HalfW = 0.35f, HalfH = 0.43f, HalfD = 0.18f;
		SmoothKit.Ball( shell, Vector3.Zero, new Vector3( HalfW * 2f, HalfH * 2f, HalfD * 2f ), shellMat, null, "Shell Dome" );
		SmoothKit.Ball( shell, new Vector3( 0f, 0f, -0.1f ), new Vector3( HalfW * 1.75f, HalfH * 1.8f, 0.3f ), Sculpt.Paint( ShellBrown.Darkened( 0.25f ), 0.5f ), null, "Shell Under" );
		for ( var row = -1; row <= 1; row++ )
			for ( var col = -1; col <= 1; col++ )
			{
				if ( row != 0 && col != 0 ) continue;
				var x = col * 0.16f;
				var y = row * 0.22f;
				var z = HalfD * MathF.Sqrt( MathF.Max( 0f, 1f - x * x / (HalfW * HalfW) - y * y / (HalfH * HalfH) ) ) - 0.012f;
				SmoothKit.Ball( shell, new Vector3( x, y, z ), new Vector3( 0.15f, 0.17f, 0.05f ), scute, null, "Scute" );
			}
		foreach ( var (x, y) in new[] { (-0.2f, -0.24f), (0.2f, -0.24f), (-0.2f, 0.24f), (0.2f, 0.24f) } )
		{
			var z = HalfD * MathF.Sqrt( MathF.Max( 0f, 1f - x * x / (HalfW * HalfW) - y * y / (HalfH * HalfH) ) ) - 0.015f;
			SmoothKit.Ball( shell, new Vector3( x, y, z ), new Vector3( 0.12f, 0.13f, 0.045f ), scute, null, "Scute" );
		}
		for ( var k = 0; k < 16; k++ )
		{
			float A( int i ) => i / 16f * MathF.Tau;
			var p0 = new Vector3( MathF.Cos( A( k ) ) * (HalfW - 0.01f), MathF.Sin( A( k ) ) * (HalfH - 0.01f), 0f );
			var p1 = new Vector3( MathF.Cos( A( k + 1 ) ) * (HalfW - 0.01f), MathF.Sin( A( k + 1 ) ) * (HalfH - 0.01f), 0f );
			Sculpt.Limb( shell, p0, p1, 0.03f, 0.03f, gold, "Shell Rim" );
		}
		shellPart = CreaturePart.Create( this, 1, "Turtle Shell", 0.42f );
		shell.AddChild( shellPart );
		shellPart.Position = new Vector3( 0f, 0f, 0.08f );

		// The neck and head: alien eyes, a beak, a gold laurel wreath.
		SmoothKit.Tube( body, new Vector3( 0f, 1.5f, -0.05f ), new Vector3( 0f, 1.72f, -0.15f ), 0.14f, 0.12f, skin, "Neck" );
		head = Sculpt.Joint( body, new Vector3( 0f, 1.82f, -0.2f ), "Head" );
		SmoothKit.Ball( head, Vector3.Zero, new Vector3( 0.2f, 0.18f, 0.25f ), skin, null, "Skull" );
		SmoothKit.Ball( head, new Vector3( 0f, -0.05f, -0.2f ), new Vector3( 0.12f, 0.07f, 0.1f ), spots, null, "Beak" );
		for ( var k = 0; k < 5; k++ ) SmoothKit.Ball( head, new Vector3( Rng.Float( -0.15f, 0.15f ), Rng.Float( 0f, 0.12f ), Rng.Float( -0.1f, 0.12f ) ), Vector3.One * 0.035f, spots, null, "Head Spot" );
		foreach ( var x in new[] { -1f, 1f } )
		{
			var eye = Sculpt.Joint( head, new Vector3( x * 0.12f, 0.05f, -0.15f ), "Turtle Eye" );
			SmoothKit.Ball( eye, Vector3.Zero, new Vector3( 0.07f, 0.045f, 0.035f ), rim, null, "Eye Rim" ).Rotation = new Vector3( 0f, x * 0.4f, x * 0.5f );
			SmoothKit.Ball( eye, new Vector3( x * 0.005f, 0f, -0.012f ), new Vector3( 0.06f, 0.036f, 0.03f ), black, null, "Eye" ).Rotation = new Vector3( 0f, x * 0.4f, x * 0.5f );
		}
		for ( var k = 0; k < 14; k++ )
		{
			var ang = k / 14f * MathF.Tau;
			if ( MathF.Abs( MathF.Sin( ang * 0.5f ) ) < 0.12f ) continue;   // open at the front
			var at = new Vector3( MathF.Sin( ang ) * 0.2f, 0.13f, -MathF.Cos( ang ) * 0.22f );
			var leaf = SmoothKit.Ball( head, at, new Vector3( 0.03f, 0.018f, 0.065f ), laurel, null, "Laurel Leaf" );
			leaf.Rotation = new Vector3( 0.4f, -ang + (k % 2 == 0 ? 0.6f : -0.6f), 0f );
		}
		var headPart = CreaturePart.Create( this, 0, "Turtle Head", 0.22f );
		head.AddChild( headPart );

		// The medal on its ribbon.
		Sculpt.Limb( body, new Vector3( -0.15f, 1.55f, -0.18f ), new Vector3( 0f, 1.25f, -0.4f ), 0.025f, 0.025f, red, "Ribbon" );
		Sculpt.Limb( body, new Vector3( 0.15f, 1.55f, -0.18f ), new Vector3( 0f, 1.25f, -0.4f ), 0.025f, 0.025f, blue, "Ribbon" );
		SmoothKit.Ball( body, new Vector3( 0f, 1.2f, -0.42f ), new Vector3( 0.1f, 0.1f, 0.025f ), gold, null, "Medal" );

		// Front flippers: the left holds the torch high, the right the shot put ball.
		armL = Sculpt.Joint( body, new Vector3( -0.42f, 1.35f, -0.05f ), "Arm L" );
		SmoothKit.Tube( armL, Vector3.Zero, new Vector3( -0.15f, -0.35f, -0.3f ), 0.1f, 0.07f, skin, "Flipper" );
		SmoothKit.Ball( armL, new Vector3( -0.18f, -0.42f, -0.36f ), new Vector3( 0.09f, 0.14f, 0.05f ), skin, null, "Flipper Tip" );
		torch = Sculpt.Joint( armL, new Vector3( -0.18f, -0.4f, -0.4f ), "Torch" );
		Sculpt.Cone( torch, new Vector3( 0f, -0.25f, 0f ), new Vector3( 0f, 0.15f, 0f ), 0.07f, gold, 10, "Torch Handle" );
		SmoothKit.Tube( torch, new Vector3( 0f, 0.15f, 0f ), new Vector3( 0f, 0.25f, 0f ), 0.1f, 0.12f, gold, "Torch Cup" );
		var hot = Sculpt.Glow( new Color( 1f, 0.55f, 0.1f ), 4f );
		var core = Sculpt.Glow( new Color( 0.3f, 0.9f, 1f ), 3f );
		for ( var i = 0; i < 3; i++ ) flames.Add( SmoothKit.Ball( torch, new Vector3( 0f, 0.35f + i * 0.08f, 0f ), new Vector3( 0.1f - i * 0.025f, 0.16f, 0.1f - i * 0.025f ), i == 0 ? core : hot, null, "Torch Flame" ) );
		torch.AddChild( new OmniLight3D { LightColor = new Color( 1f, 0.6f, 0.2f ), LightEnergy = 1.5f, OmniRange = 4f, ShadowEnabled = false, Position = Vector3.Up * 0.4f } );
		var torchPart = CreaturePart.Create( this, 3, "Turtle Torch", 0.18f );
		torch.AddChild( torchPart );
		torchPart.Position = new Vector3( 0f, 0.3f, 0f );

		armR = Sculpt.Joint( body, new Vector3( 0.42f, 1.35f, -0.05f ), "Arm R" );
		SmoothKit.Tube( armR, Vector3.Zero, new Vector3( 0.15f, -0.35f, -0.3f ), 0.1f, 0.07f, skin, "Flipper" );
		SmoothKit.Ball( armR, new Vector3( 0.18f, -0.42f, -0.36f ), new Vector3( 0.09f, 0.14f, 0.05f ), skin, null, "Flipper Tip" );

		// The shot put ball (top level while it flies) and its landing ring.
		ball = new Node3D { Name = "Shot Put", TopLevel = true, Visible = false };
		AddChild( ball );
		SmoothKit.Ball( ball, Vector3.Zero, Vector3.One * 0.13f, iron, null, "Shot Put Ball" );   // 13 cm across: a real shot put is about 12
		ringMat = Sculpt.Glow( new Color( 1f, 0.75f, 0.2f ), 2f );
		ringMat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		ring = SmoothKit.Ball( this, Vector3.Zero, new Vector3( ShotPutRadius, 0.02f, ShotPutRadius ), ringMat, null, "Shot Put Ring" );
		ring.TopLevel = true;
		ring.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		ring.Visible = false;
	}

	void Pose( float t, float dt )
	{
		var a = (float)sinceAct;
		var speed = Puppet ? puppetSpeed : agent?.Velocity.Flat().Length() ?? 0f;
		slapKick = MathX.Approach( slapKick, 0f, dt * 3f );

		// A waddle: it rocks side to side, legs stepping with its speed.
		var step = MathF.Min( 1f, speed / 3f );
		var ph = t * (6f + speed * 1.5f);
		legL.Rotation = new Vector3( MathF.Sin( ph ) * 0.5f * step, 0f, 0f );
		legR.Rotation = new Vector3( -MathF.Sin( ph ) * 0.5f * step, 0f, 0f );
		var lean = act == Act.Torch && a >= TorchWindup ? -0.35f : 0f;
		var spin = 0f;
		if ( act == Act.Discus && a < DiscusWindup ) spin = a / DiscusWindup * MathF.Tau * 1.25f;
		body.Rotation = new Vector3( lean, spin, MathF.Sin( ph ) * 0.08f * step );
		body.Position = new Vector3( 0f, MathF.Abs( MathF.Sin( ph ) ) * 0.04f * step, 0f );
		head.Rotation = new Vector3( MathF.Sin( t * 1.3f ) * 0.08f, MathF.Sin( t * 0.7f ) * 0.15f, 0f );

		// The torch arm: held high, thrust forward on the run.
		armL.Rotation = act == Act.Torch ? new Vector3( -1.3f, 0f, -0.2f ) : new Vector3( -0.9f + MathF.Sin( t * 1.5f ) * 0.08f, 0f, -0.15f );
		for ( var i = 0; i < flames.Count; i++ ) flames[i].Scale = new Vector3( 1f, 1f + 0.3f * MathF.Sin( t * 14f + i * 2f ) + (act == Act.Torch ? 0.5f : 0f), 1f );

		// The right arm: the discus fling, the shot put push from the neck, the slap.
		var right = Vector3.Zero;
		if ( act == Act.Discus ) right = a < DiscusWindup ? new Vector3( 0f, 0f, 1.2f ) : new Vector3( -0.6f, 0f, 0.3f );
		else if ( act == Act.ShotPut ) right = a < ShotPutWindup ? new Vector3( -2f, 0f, 0.6f ) : new Vector3( -2.2f + MathF.Min( 1f, (a - ShotPutWindup) * 4f ) * 0.8f, 0f, 0.2f );
		else right = new Vector3( -slapKick * 1.5f, slapKick * 0.6f, 0.2f );
		armR.Rotation = right;

		// The shell: on its back, or flying flat and spinning as the discus.
		var flying = act == Act.Discus && a >= DiscusWindup && a < DiscusWindup + DiscusFlight && !IsDead;
		if ( shell is not null && IsInstanceValid( shell ) && shell.GetParent() == body )
		{
			if ( flying )
			{
				shell.TopLevel = true;
				shell.GlobalPosition = DiscusAt( a - DiscusWindup );
				shell.GlobalBasis = new Basis( Vector3.Up, t * 14f ) * new Basis( Vector3.Right, -MathF.PI * 0.5f );
			}
			else
			{
				shell.TopLevel = false;
				shell.Position = shellRest;
				shell.Rotation = Vector3.Zero;
			}
			if ( shellPart?.Collider is { } col ) col.Disabled = flying;
		}
		if ( flying && (int)(a * 4f) != (int)((a - dt) * 4f) ) Sfx.Play( "discus_spin", shell.GlobalPosition, 0.6f );

		// The shot put: in the flipper through the wind-up, then a lob; the ring marks the landing.
		var putting = act == Act.ShotPut && !IsDead;
		ball.Visible = putting && !landed;
		if ( ball.Visible )
			ball.GlobalPosition = a < ShotPutWindup ? armR.GlobalPosition + armR.GlobalBasis * new Vector3( 0.2f, -0.42f, -0.4f ) : BallAt( a - ShotPutWindup );
		ring.Visible = putting && !landed;
		if ( ring.Visible )
		{
			var at = putTarget;
			at.Y = Sculpt.FloorBelow( this, putTarget + Vector3.Up * 2f, 6f ) + 0.05f;
			ring.GlobalPosition = at;
			var locked = a >= ShotPutWindup - LockBefore;
			ringMat.AlbedoColor = (locked ? new Color( 1f, 0.25f, 0.15f ) : new Color( 1f, 0.75f, 0.2f )) with { A = 0.25f + 0.2f * MathF.Sin( t * 14f ) };
		}

		if ( !IsDead ) DropFlames();
	}

	/// <summary> Dead, the shell comes off and tumbles away. </summary>
	void ThrowShell()
	{
		if ( shell is null || !IsInstanceValid( shell ) || shell.GetParent() != body ) return;
		foreach ( var child in shell.GetChildren() ) if ( child is CreaturePart part ) part.QueueFree();
		shell.TopLevel = false;
		var at = shell.GlobalTransform;
		var flyingShell = new ShrimpHat { Name = "Turtle Shell", Velocity = lastShotDirection * 3f + Vector3.Up * 2.5f + Rng.InSphere( 1f ) };
		GetTree().CurrentScene.AddChild( flyingShell );
		shell.Reparent( flyingShell, false );
		flyingShell.GlobalTransform = at;
		shell.Transform = Transform3D.Identity;
	}
}
