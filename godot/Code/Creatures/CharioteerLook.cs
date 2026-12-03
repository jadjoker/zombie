using Godot;

/// <summary>
/// The Charioteer's look, built in code in metres (facing -Z): a red crab in a gold Greek helmet with a red crest, the
/// classic alien eyes on stalks, standing in a gold and marble chariot on two spoked wheels, a whip in one claw. Two
/// seahorses (gold and teal, red plumes, gold collars) pull it on yokes. Wheels turn with its speed, the seahorses
/// gallop, rear and paw while it lines up, and a glowing strip marks the charge line on the sand.
/// </summary>
public partial class Charioteer
{
	static readonly Color CrabRed = new( 0.85f, 0.2f, 0.12f );
	static readonly Color CrabBelly = new( 0.98f, 0.8f, 0.62f );
	static readonly Color Gold = new( 0.96f, 0.76f, 0.26f );
	static readonly Color Marble = new( 0.92f, 0.9f, 0.85f );
	static readonly Color Crest = new( 0.8f, 0.05f, 0.1f );
	static readonly Color[] HorseColours = { new( 0.98f, 0.72f, 0.2f ), new( 0.2f, 0.72f, 0.7f ) };
	public override Color Blood => new( 0.4f, 1f, 0.5f );
	public override GibRecipe Gibs => GibRecipes.Crab( CrabRed, CrabBelly, Blood );

	static readonly string[] VictoryLines = { "VENI, VIDI, VICI!", "VICTORY LAP!", "HAIL ME!", "TO THE COLOSSEUM!", "ROAD KILL!" };

	/// <summary> Playtest 12/2: the crab was hidden in the chariot and its claws went through the front. The chariot is
	/// drawn `ChariotSize` up, the crab `CrabSize` up and riding at `RideHeight`, its claws over the front rim. </summary>
	public const float ChariotSize = 1.2f, CrabSize = 1.3f, RideHeight = 1.5f;
	Node3D body, crab, chariot, whip, armL, armR;
	readonly Node3D[] horses = new Node3D[2], horseHeads = new Node3D[2], wheels = new Node3D[2];
	readonly List<Node3D>[] horseTails = { new(), new() };
	readonly List<Node3D> whipLinks = new(), crabLegs = new();
	MeshInstance3D strip;
	StandardMaterial3D stripMat;
	Label3D sign;
	float whipKick, pinchKick, footBlend, footVel, gallop, wheelTurn, rear, rearVel;

	/// <summary> Where a seahorse is in the world. </summary>
	public Vector3 HorseAt( int side ) => horses[side] is { } h && IsInstanceValid( h ) && h.GetParent() == body ? h.GlobalPosition + Vector3.Up * 1.1f : GlobalPosition + Vector3.Up;
	public Vector3 CrabAt => crab is not null ? crab.GlobalPosition : GlobalPosition + Vector3.Up;

	void Build()
	{
		var red = Sculpt.Paint( CrabRed, 0.4f );
		var belly = Sculpt.Paint( CrabBelly, 0.5f );
		var gold = Sculpt.Paint( Gold, 0.25f, 0.9f );
		var marble = Sculpt.Paint( Marble, 0.3f );
		var crest = Sculpt.Paint( Crest, 0.6f );
		var wood = Sculpt.Paint( new Color( 0.45f, 0.28f, 0.15f ), 0.7f );
		var leather = Sculpt.Paint( new Color( 0.35f, 0.18f, 0.08f ), 0.6f );
		var black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f };
		var rim = Sculpt.Glow( new Color( 0.3f, 1f, 0.35f ), 2.5f );

		body = new Node3D { Name = "Body" };
		AddChild( body );

		// The chariot: a marble tub with a gold rim and a curved gold front, on two spoked wheels.
		chariot = Sculpt.Joint( body, new Vector3( 0f, 0f, 0.45f ), "Chariot" );
		chariot.Scale = Vector3.One * ChariotSize;
		Sculpt.Block( chariot, new Vector3( 0f, 0.58f, 0f ), new Vector3( 1.2f, 0.08f, 0.9f ), wood, null, "Chariot Floor" );
		for ( var k = 0; k < 5; k++ )
		{
			var ang = (k - 2f) * 0.32f;
			var at = new Vector3( MathF.Sin( ang ) * 0.58f, 0.92f, -MathF.Cos( ang ) * 0.42f );
			Sculpt.Block( chariot, at, new Vector3( 0.3f, 0.66f, 0.07f ), k == 2 ? gold : marble, new Basis( Vector3.Up, -ang ) * new Basis( Vector3.Right, 0.12f ), "Chariot Front" );
		}
		foreach ( var x in new[] { -1f, 1f } )
		{
			Sculpt.Block( chariot, new Vector3( x * 0.6f, 0.82f, 0.05f ), new Vector3( 0.07f, 0.44f, 0.8f ), marble, null, "Chariot Side" );
			Sculpt.Limb( chariot, new Vector3( x * 0.62f, 1.05f, 0.45f ), new Vector3( x * 0.62f, 1.05f, -0.25f ), 0.035f, 0.035f, gold, "Chariot Rim" );
		}
		Sculpt.Limb( chariot, new Vector3( -0.45f, 1.27f, -0.4f ), new Vector3( 0.45f, 1.27f, -0.4f ), 0.04f, 0.04f, gold, "Chariot Rim" );
		SmoothKit.Ball( chariot, new Vector3( 0f, 0.95f, -0.5f ), new Vector3( 0.3f, 0.3f, 0.06f ), crest, null, "Emblem" );
		SmoothKit.Ball( chariot, new Vector3( 0f, 0.95f, -0.53f ), new Vector3( 0.14f, 0.14f, 0.04f ), gold, null, "Emblem Boss" );
		Sculpt.Limb( chariot, new Vector3( -0.75f, 0.5f, 0.05f ), new Vector3( 0.75f, 0.5f, 0.05f ), 0.04f, 0.04f, wood, "Axle" );
		for ( var side = 0; side < 2; side++ )
		{
			var x = side == 0 ? -1f : 1f;
			var wheel = Sculpt.Joint( chariot, new Vector3( x * 0.74f, 0.5f, 0.05f ), "Wheel" );
			SmoothKit.Tube( wheel, new Vector3( -0.05f, 0f, 0f ), new Vector3( 0.05f, 0f, 0f ), 0.5f, 0.5f, gold, "Tyre" );
			SmoothKit.Tube( wheel, new Vector3( -0.06f, 0f, 0f ), new Vector3( 0.06f, 0f, 0f ), 0.43f, 0.43f, wood, "Wheel Face" );
			SmoothKit.Ball( wheel, new Vector3( x * 0.06f, 0f, 0f ), Vector3.One * 0.14f, gold, null, "Hub" );
			for ( var k = 0; k < 6; k++ )
			{
				var ang = k * MathF.PI / 3f;
				Sculpt.Limb( wheel, new Vector3( x * 0.065f, 0f, 0f ), new Vector3( x * 0.065f, MathF.Sin( ang ) * 0.42f, MathF.Cos( ang ) * 0.42f ), 0.025f, 0.02f, gold, "Spoke" );
			}
			wheels[side] = wheel;
		}
		var armour = CreaturePart.Create( this, 4, "Chariot", 0.55f );
		chariot.AddChild( armour );
		armour.Position = new Vector3( 0f, 0.8f, -0.2f );

		// The crab: red, a gold helmet with a red crest, alien eyes on stalks, a whip in its left claw.
		crab = Sculpt.Joint( body, new Vector3( 0f, RideHeight, 0.45f ), "Crab" );
		crab.Scale = Vector3.One * CrabSize;
		SmoothKit.Ball( crab, Vector3.Zero, new Vector3( 0.72f, 0.36f, 0.58f ), red, null, "Crab Shell" );
		SmoothKit.Ball( crab, new Vector3( 0f, -0.1f, 0f ), new Vector3( 0.62f, 0.2f, 0.5f ), belly, null, "Crab Belly" );
		SmoothKit.Ball( crab, new Vector3( 0f, 0.16f, 0.02f ), new Vector3( 0.46f, 0.26f, 0.44f ), gold, null, "Helmet" );
		SmoothKit.Ball( crab, new Vector3( 0f, 0.36f, 0.02f ), new Vector3( 0.07f, 0.26f, 0.56f ), crest, null, "Helmet Crest" );
		foreach ( var x in new[] { -1f, 1f } )
		{
			SmoothKit.Ball( crab, new Vector3( x * 0.2f, 0.06f, -0.12f ), new Vector3( 0.08f, 0.2f, 0.16f ), gold, null, "Cheek Guard" );
			var stalkTo = new Vector3( x * 0.12f, 0.34f, -0.3f );
			SmoothKit.Tube( crab, new Vector3( x * 0.08f, 0.08f, -0.24f ), stalkTo, 0.03f, 0.026f, red, "Eye Stalk" );
			var almond = Sculpt.Joint( crab, stalkTo, "Alien Eye" );
			almond.Basis = new Basis( new Quaternion( Vector3.Back, new Vector3( x * 0.4f, 0.2f, -0.9f ).Normalized() ) ) * new Basis( Vector3.Back, -x * MathX.Rad( 38f ) );
			Sculpt.Blob( almond, Vector3.Zero, new Vector3( 0.085f, 0.13f, 0.075f ), rim, name: "Eye Rim" );
			Sculpt.Blob( almond, new Vector3( 0f, 0f, 0.012f ), new Vector3( 0.07f, 0.11f, 0.065f ), black, name: "Eye" );
		}
		for ( var k = 0; k < 6; k++ )
		{
			var x = k < 3 ? -1f : 1f;
			var hip = Sculpt.Joint( crab, new Vector3( x * 0.3f, -0.06f, -0.15f + (k % 3) * 0.15f ), "Crab Leg" );
			SmoothKit.Tube( hip, Vector3.Zero, new Vector3( x * 0.22f, 0.12f, 0f ), 0.035f, 0.03f, red, "Thigh" );
			SmoothKit.Tube( hip, new Vector3( x * 0.22f, 0.12f, 0f ), new Vector3( x * 0.32f, -0.42f, 0f ), 0.03f, 0.012f, red, "Shin" );
			hip.SetMeta( "side", x );
			crabLegs.Add( hip );
		}
		armR = Sculpt.Joint( crab, new Vector3( 0.3f, 0.02f, -0.2f ), "Arm R" );
		SmoothKit.Tube( armR, Vector3.Zero, new Vector3( 0.05f, 0.12f, -0.3f ), 0.05f, 0.045f, red, "Arm" );
		SmoothKit.Ball( armR, new Vector3( 0.05f, 0.14f, -0.42f ), new Vector3( 0.2f, 0.16f, 0.28f ), red, null, "Claw" );
		SmoothKit.Ball( armR, new Vector3( 0.05f, 0.22f, -0.55f ), new Vector3( 0.08f, 0.06f, 0.18f ), red, null, "Claw Finger" );
		armL = Sculpt.Joint( crab, new Vector3( -0.3f, 0.02f, -0.2f ), "Arm L" );
		SmoothKit.Tube( armL, Vector3.Zero, new Vector3( -0.08f, 0.3f, -0.12f ), 0.05f, 0.045f, red, "Arm" );
		SmoothKit.Ball( armL, new Vector3( -0.08f, 0.38f, -0.16f ), new Vector3( 0.2f, 0.16f, 0.24f ), red, null, "Claw" );
		whip = Sculpt.Joint( armL, new Vector3( -0.08f, 0.42f, -0.2f ), "Whip" );
		Sculpt.Limb( whip, Vector3.Zero, new Vector3( 0f, 0.35f, 0f ), 0.03f, 0.025f, gold, "Whip Handle" );
		var link = Sculpt.Joint( whip, new Vector3( 0f, 0.35f, 0f ), "Whip Link" );
		for ( var k = 0; k < 7; k++ )
		{
			var len = 0.32f;
			Sculpt.Limb( link, Vector3.Zero, new Vector3( 0f, len, 0f ), MathX.Lerp( 0.022f, 0.008f, k / 6f ), MathX.Lerp( 0.018f, 0.005f, k / 6f ), leather, "Whip Lash" );
			whipLinks.Add( link );
			link = Sculpt.Joint( link, new Vector3( 0f, len, 0f ), "Whip Link" );
		}
		var head = CreaturePart.Create( this, 0, "Charioteer Head", 0.22f );
		crab.AddChild( head );
		head.Position = new Vector3( 0f, 0.18f, -0.25f );
		var shell = CreaturePart.Create( this, 1, "Charioteer Body", 0.36f );
		crab.AddChild( shell );

		// The seahorses on their yokes.
		for ( var side = 0; side < 2; side++ ) BuildHorse( side, gold, crest, black, rim );

		// The charge line: a glowing strip on the sand while it lines up.
		stripMat = Sculpt.Glow( new Color( 1f, 0.75f, 0.2f ), 2f );
		stripMat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		stripMat.AlbedoColor = stripMat.AlbedoColor with { A = 0.5f };
		strip = Sculpt.Block( body, Vector3.Zero, new Vector3( ChargeHitRadius * 1.6f, 0.03f, 1f ), stripMat, null, "Charge Line" );
		strip.TopLevel = true;
		strip.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		strip.Visible = false;

		sign = new Label3D
		{
			Name = "Victory Sign", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 60, PixelSize = 0.004f,
			Modulate = new Color( 1f, 0.85f, 0.3f ), OutlineModulate = new Color( 0.4f, 0.05f, 0.05f ), OutlineSize = 14, NoDepthTest = true,
			Position = new Vector3( 0f, 2.7f, 0f ), Visible = false, Font = UiStyle.Display,
		};
		AddChild( sign );
	}

	void BuildHorse( int side, Material gold, Material crest, Material black, Material rim )
	{
		var x = side == 0 ? -1f : 1f;
		var skin = Sculpt.Paint( HorseColours[side], 0.4f );
		var pale = Sculpt.Paint( HorseColours[side].Lightened( 0.4f ), 0.5f );
		var dark = Sculpt.Paint( HorseColours[side].Darkened( 0.3f ), 0.45f );
		var h = Sculpt.Joint( body, new Vector3( x * 0.55f, 0f, -1.9f ), "Seahorse" );
		SmoothKit.Ball( h, new Vector3( 0f, 0.95f, 0.02f ), new Vector3( 0.36f, 0.62f, 0.42f ), skin, null, "Seahorse Belly" );
		SmoothKit.Ball( h, new Vector3( 0f, 0.95f, -0.1f ), new Vector3( 0.26f, 0.5f, 0.26f ), pale, null, "Seahorse Front" );
		SmoothKit.Ball( h, new Vector3( 0f, 1.28f, -0.06f ), new Vector3( 0.3f, 0.36f, 0.34f ), skin, null, "Seahorse Chest" );
		for ( var k = 0; k < 4; k++ ) SmoothKit.Ball( h, new Vector3( 0f, 0.75f + k * 0.18f, -0.17f ), new Vector3( 0.24f, 0.05f, 0.08f ), dark, null, "Seahorse Ridge" );
		SmoothKit.Ball( h, new Vector3( 0f, 1.25f, -0.06f ), new Vector3( 0.36f, 0.1f, 0.38f ), gold, null, "Collar" );
		SmoothKit.Fin( h, new Vector3( 0f, 1.05f, 0.18f ), SmoothKit.Aim( new Vector3( 0f, 0.1f, 1f ).Normalized(), Vector3.Up ), 0.3f, 0.32f, pale, 0.05f );
		var head = Sculpt.Joint( h, new Vector3( 0f, 1.52f, -0.12f ), "Seahorse Head" );
		SmoothKit.Ball( head, Vector3.Zero, new Vector3( 0.24f, 0.24f, 0.3f ), skin, null, "Seahorse Skull" );
		SmoothKit.Tube( head, new Vector3( 0f, -0.04f, -0.1f ), new Vector3( 0f, -0.1f, -0.42f ), 0.07f, 0.045f, skin, "Snout" );
		Sculpt.Cone( head, new Vector3( 0f, 0.1f, 0.02f ), new Vector3( 0f, 0.3f, 0.06f ), 0.07f, dark, 6, "Coronet" );
		SmoothKit.Ball( head, new Vector3( 0f, 0.36f, 0.12f ), new Vector3( 0.05f, 0.2f, 0.3f ), crest, null, "Plume" );
		foreach ( var ex in new[] { -1f, 1f } )
		{
			var eye = Sculpt.Joint( head, new Vector3( ex * 0.11f, 0.04f, -0.03f ), "Alien Eye" );
			eye.Basis = new Basis( new Quaternion( Vector3.Back, new Vector3( ex * 0.8f, 0.1f, -0.5f ).Normalized() ) ) * new Basis( Vector3.Back, -ex * MathX.Rad( 38f ) );
			Sculpt.Blob( eye, Vector3.Zero, new Vector3( 0.06f, 0.09f, 0.05f ), rim, name: "Eye Rim" );
			Sculpt.Blob( eye, new Vector3( 0f, 0f, 0.01f ), new Vector3( 0.05f, 0.075f, 0.045f ), black, name: "Eye" );
		}
		// The bridle and reins back to the chariot.
		SmoothKit.Tube( head, new Vector3( 0f, -0.05f, -0.2f ), new Vector3( -x * 0.5f, -0.4f, 1.55f ), 0.012f, 0.012f, crest, "Rein" );
		// The tail curls down and forward under it.
		var link = Sculpt.Joint( h, new Vector3( 0f, 0.68f, 0.06f ), "Seahorse Tail" );
		for ( var k = 0; k < 6; k++ )
		{
			var r = MathX.Lerp( 0.13f, 0.04f, k / 5f );
			var next = new Vector3( 0f, -0.11f, -0.035f * k + 0.04f );
			SmoothKit.Tube( link, Vector3.Zero, next, r, r * 0.85f, k % 2 == 0 ? skin : dark, "Tail Piece" );
			horseTails[side].Add( link );
			link = Sculpt.Joint( link, next, "Seahorse Tail" );
		}
		// The yoke pole to the chariot.
		Sculpt.Limb( body, new Vector3( x * 0.5f, 1.2f, -1.75f ), new Vector3( x * 0.12f, 0.8f, -0.05f ), 0.035f, 0.035f, gold, "Yoke" );
		var part = CreaturePart.Create( this, 2 + side, side == 0 ? "Seahorse L" : "Seahorse R", 0.42f );
		h.AddChild( part );
		part.Position = new Vector3( 0f, 1.1f, -0.03f );
		horses[side] = h;
		horseHeads[side] = head;
	}

	void ShowVictory() { if ( sign is not null ) sign.Text = VictoryLines[Rng.Int( 0, VictoryLines.Length - 1 )]; }

	void Pose( float t, float dt )
	{
		var a = (float)sinceAct;
		var speed = Puppet ? (act == Act.Charge ? ChargeSpeed : puppetSpeed) : act == Act.Charge ? ChargeSpeed * MathF.Max( 0.6f, HorsePower ) : agent?.Velocity.Flat().Length() ?? 0f;
		SmoothKit.Spring( ref footBlend, ref footVel, OnFoot && act != Act.Crash || (act == Act.Crash && a > 0.5f) ? 1f : 0f, 3f, 0.55f, dt );
		SmoothKit.Spring( ref rear, ref rearVel, act == Act.LineUp ? 1f : act == Act.Dazed ? -0.5f : 0f, 5f, 0.4f, dt );
		whipKick = MathX.Approach( whipKick, 0f, dt * 2.2f );
		pinchKick = MathX.Approach( pinchKick, 0f, dt * 3f );
		gallop += dt * (2f + speed * 1.2f);
		wheelTurn += dt * speed / 0.5f;

		foreach ( var w in wheels ) if ( w is not null && IsInstanceValid( w ) ) w.Rotation = new Vector3( -wheelTurn, 0f, 0f );

		// The seahorses gallop, rear and paw while it lines up, toss their heads.
		for ( var side = 0; side < 2; side++ )
		{
			var h = horses[side];
			if ( h is null || !IsInstanceValid( h ) || h.GetParent() != body ) continue;
			var phase = gallop * 2.2f + side * 1.3f;
			var g = MathF.Min( 1f, speed / 5f );
			var paw = act == Act.LineUp ? MathF.Max( 0f, MathF.Sin( t * 9f + side * 2f ) ) * 0.25f : 0f;
			h.Position = new Vector3( (side == 0 ? -1f : 1f) * 0.55f, MathF.Abs( MathF.Sin( phase ) ) * 0.18f * g + rear * 0.25f, -1.9f );
			h.Rotation = new Vector3( MathF.Sin( phase ) * 0.12f * g + rear * 0.45f + paw, MathF.Sin( t * 1.3f + side ) * 0.05f, 0f );
			horseHeads[side].Rotation = new Vector3( MathF.Sin( phase + 1f ) * 0.15f * g - rear * 0.35f + MathF.Sin( t * 2f + side ) * 0.05f, 0f, 0f );
			var tail = horseTails[side];
			for ( var i = 0; i < tail.Count; i++ ) tail[i].Rotation = new Vector3( 0.25f + MathF.Sin( phase - i * 0.5f ) * 0.12f + rear * 0.08f, 0f, MathF.Sin( t * 1.7f - i * 0.4f ) * 0.06f );
		}

		// The crab: rides high in the chariot, thrown out and down on its legs when it crashes.
		var ride = new Vector3( 0f, RideHeight + MathF.Abs( MathF.Sin( gallop * 2.2f ) ) * 0.05f * MathF.Min( 1f, speed / 5f ), 0.45f );
		var foot = new Vector3( 0f, 0.45f * CrabSize + MathF.Abs( MathF.Sin( t * 6f ) ) * 0.03f, 0f );
		crab.Position = ride.Lerp( foot, MathX.Clamp( footBlend, 0f, 1.2f ) );
		var dizzy = act == Act.Dazed || act == Act.Crash ? MathF.Sin( t * 9f ) * 0.25f : 0f;
		var lean = act == Act.Charge ? -0.25f : act == Act.Victory ? 0.15f : 0f;
		crab.Rotation = new Vector3( lean, act == Act.Victory ? MathF.Sin( t * 3f ) * 0.4f : 0f, dizzy );
		for ( var i = 0; i < crabLegs.Count; i++ )
		{
			var sx = (float)crabLegs[i].GetMeta( "side" );
			var step = footBlend > 0.5f ? MathF.Min( 1f, speed / 2f ) : 0f;
			var ph = t * 10f + (i % 3) * 2f + (sx < 0f ? 0f : MathF.PI);
			// Riding, the legs tuck in under it (they stuck out through the chariot's sides).
			var tuck = -sx * 0.5f * (1f - MathX.Clamp( footBlend, 0f, 1f ));
			crabLegs[i].Rotation = new Vector3( 0f, MathF.Sin( ph ) * 0.4f * step, sx * MathF.Max( 0f, MathF.Cos( ph ) ) * 0.3f * step + tuck );
		}

		// The whip: raised and twirled while it lines up or winds up, lashed forward on the crack; the claw snaps.
		var winding = (act == Act.Whip && a < WhipWindup) || act == Act.LineUp || act == Act.Victory;
		armL.Rotation = new Vector3( winding ? -0.6f : whipKick * 1.4f, winding ? MathF.Sin( t * 12f ) * 0.4f : 0f, 0f );
		for ( var i = 0; i < whipLinks.Count; i++ )
		{
			var lash = whipKick > 0.01f ? -1.1f * whipKick * (i == 0 ? 1.2f : 0.5f) : 0f;
			var hang = 0.35f + MathF.Sin( t * 3f - i * 0.7f ) * 0.15f;
			whipLinks[i].Rotation = new Vector3( winding ? MathF.Sin( t * 14f - i * 0.8f ) * 0.5f : hang + lash, 0f, 0f );
		}
		armR.Rotation = new Vector3( -pinchKick * 0.9f, 0f, 0f );

		// The charge line on the sand.
		strip.Visible = act == Act.LineUp && !IsDead;
		if ( strip.Visible )
		{
			var mid = GlobalPosition + chargeDir * (ChargeLength * 0.5f + 1f);
			mid.Y = Sculpt.FloorBelow( this, mid + Vector3.Up * 2f, 8f ) + 0.06f;
			strip.GlobalTransform = new Transform3D( Shapes.LookAt( chargeDir ).Scaled( new Vector3( 1f, 1f, ChargeLength ) ), mid );
			var locked = a >= LineUpTime - LockBefore;
			stripMat.AlbedoColor = (locked ? new Color( 1f, 0.25f, 0.15f ) : new Color( 1f, 0.75f, 0.2f )) with { A = 0.35f + 0.25f * MathF.Sin( t * 14f ) };
		}
		sign.Visible = act == Act.Victory && !IsDead;
		sign.Scale = Vector3.One * (1f + 0.12f * MathF.Sin( t * 12f ));
	}

	/// <summary> A seahorse cut loose swims off up and away. </summary>
	void LooseHorse( int side )
	{
		var h = horses[side];
		if ( h is null || !IsInstanceValid( h ) || h.GetParent() != body ) return;
		foreach ( var child in h.GetChildren() ) if ( child is CreaturePart part ) part.QueueFree();
		var at = h.GlobalTransform;
		var free = new LooseSeahorse { Name = "Loose Seahorse", Velocity = Ahead * 3f + Vector3.Up * 2.5f + (side == 0 ? -1f : 1f) * GlobalBasis.X * 2f };
		GetTree().CurrentScene.AddChild( free );
		h.Reparent( free, false );
		free.GlobalTransform = at;
		h.Transform = Transform3D.Identity;
	}

	/// <summary> The chariot crashes: it tips over and tumbles away; the crab is left on its legs. </summary>
	void ThrowChariot()
	{
		if ( chariot is null || !IsInstanceValid( chariot ) || chariot.GetParent() != body ) return;
		foreach ( var child in chariot.GetChildren() ) if ( child is CreaturePart part ) part.QueueFree();
		foreach ( var child in body.GetChildren() ) if ( child is MeshInstance3D m && m.Name.ToString().StartsWith( "Yoke" ) ) m.QueueFree();
		var at = chariot.GlobalTransform;
		var flying = new ShrimpHat { Name = "Chariot Wreck", Velocity = Ahead * 3f + Vector3.Up * 2.5f + Rng.InSphere( 1f ) };
		GetTree().CurrentScene.AddChild( flying );
		chariot.Reparent( flying, false );
		flying.GlobalTransform = at;
		chariot.Transform = Transform3D.Identity;
		for ( var i = 0; i < 10; i++ ) GpuFx.SandPuff( at.Origin + Rng.InSphere( 0.8f ) + Vector3.Up * 0.5f, Rng.InSphere( 3f ), new Color( 0.85f, 0.8f, 0.65f ), Rng.Float( 3f, 5f ), Rng.Float( 0.5f, 1.1f ) );
	}
}

/// <summary> A seahorse cut loose from the Charioteer's yoke: swims up and off, shrinking away. </summary>
public partial class LooseSeahorse : Node3D
{
	public Vector3 Velocity;
	float age;

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		GlobalPosition += Velocity * dt;
		Velocity = Velocity.Lerp( Velocity.Flat().SafeNormal() * 5f + Vector3.Up * 1.5f, dt );
		Rotation = Rotation with { X = MathF.Sin( age * 8f ) * 0.15f, Z = MathF.Sin( age * 5f ) * 0.1f };
		if ( age > 3f ) Scale = Vector3.One * MathF.Max( 0.01f, 1f - (age - 3f) / 1.5f );
		if ( age > 4.5f ) QueueFree();
	}
}
