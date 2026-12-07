using Godot;

/// <summary>
/// The drowned crew's look (issue #77), built in code in metres (facing -Z, feet on the floor, about 1.8 m tall):
/// grimy bones (porous, silt stained) jointed like a puppet so they walk, swing and fall into a heap; a skull with a
/// loose jaw that chatters and pale cyan lights in the sockets (red when the officer rallies them); rotted rags of the
/// rank's uniform, its hat, its tool, and seaweed and barnacles grown on. Each one is a little different (its `Seed`):
/// build, hunch, head tilt, a missing jaw or forearm, rag colours, hat or none, how much weed.
/// </summary>
public partial class DrownedCrew
{
	public static readonly Color BoneColour = new( 0.86f, 0.82f, 0.7f );
	static readonly Color GlowCyan = new( 0.45f, 0.95f, 1f ), GlowRed = new( 1f, 0.25f, 0.15f );

	Node3D body, pelvis, spine, chest, head, jaw, armL, armR, elbowL, elbowR, handL, handR, hipL, hipR, kneeL, kneeR, weapon;
	StandardMaterial3D eyes;
	OmniLight3D coalLight;
	float hunch, tilt, gait, fold, foldVel, swing, swingVel, lift, liftVel;
	bool noJaw, noForearm;

	/// <summary> The right hand in the world (thrown things leave from it). </summary>
	public Vector3 HandAt => handR is not null && IsInstanceValid( handR ) ? handR.GlobalPosition : GlobalPosition + Vector3.Up * 1.4f;

	// Shared materials: one set for every crewman.
	static StandardMaterial3D bone, boneDark, weed, barnacle, black, brass, steel, wood, coal;
	static readonly Dictionary<string, StandardMaterial3D> cloth = new();

	static void Materials()
	{
		if ( bone is not null ) return;
		bone = ShipTextures.Scanned( ShipTextures.Mud, new Color( 1.25f, 1.2f, 1.02f ), 0.3f );
		boneDark = ShipTextures.Scanned( ShipTextures.Mud, new Color( 0.8f, 0.74f, 0.6f ), 0.3f );
		weed = Sculpt.Paint( new Color( 0.18f, 0.36f, 0.16f ), 0.7f );
		barnacle = ShipTextures.Scanned( ShipTextures.Rock, new Color( 0.9f, 0.88f, 0.82f ), 0.15f );
		black = new StandardMaterial3D { AlbedoColor = new Color( 0.01f, 0.01f, 0.012f ), Roughness = 1f };
		brass = ShipTextures.Scanned( ShipTextures.Scratched, new Color( 1f, 0.78f, 0.38f ), 0.3f, 0.85f );
		steel = ShipTextures.Scanned( ShipTextures.Scratched, new Color( 0.75f, 0.75f, 0.78f ), 0.3f, 0.8f );
		wood = ShipTextures.Scanned( ShipTextures.DarkWood, new Color( 0.9f, 0.7f, 0.55f ), 0.4f );
		coal = Sculpt.Glow( new Color( 1f, 0.45f, 0.1f ), 3f );
	}

	static StandardMaterial3D Cloth( Color c )
	{
		var key = c.ToHtml( false );
		if ( !cloth.TryGetValue( key, out var m ) ) cloth[key] = m = ShipTextures.Scanned( ShipTextures.Linen, c, 0.35f );
		return m;
	}

	/// <summary> A built look to copy: its bones, where the joints are in it, and the build's random picks. </summary>
	sealed class Look
	{
		public Node3D Body;
		public NodePath[] Joints;
		public StandardMaterial3D Eyes;
		public float Hunch, Tilt;
		public bool NoJaw, NoForearm;
	}
	// A few looks per rank, each sculpted once: sculpting and merging one costs 20 to 75 ms, a copy about 1 ms, and
	// building a fresh one for every crewman that rose in the ship was a lag spike each time.
	const int Variants = 5;
	static readonly Dictionary<(Rank, int), Look> looks = new();

	Node3D[] JointFields() => new[] { pelvis, spine, chest, head, jaw, armL, armR, elbowL, elbowR, handL, handR, hipL, hipR, kneeL, kneeR, weapon, coalLight };

	static Look MakeLook( Rank kind, int variant )
	{
		var maker = new DrownedCrew { Kind = kind, Seed = (int)kind * 7919 + variant * 104729 + 17 };
		maker.Sculpted();
		var look = new Look { Body = maker.body, Eyes = maker.eyes, Hunch = maker.hunch, Tilt = maker.tilt, NoJaw = maker.noJaw, NoForearm = maker.noForearm };
		// Joints that clashed with a sibling's name got a made-up one that a copy does not keep: give them their own.
		var joints = maker.JointFields();
		for ( var i = 0; i < joints.Length; i++ )
			if ( joints[i] is { } j && j.Name.ToString().Contains( '@' ) ) j.Name = $"Joint {i}";
		look.Joints = joints.Select( j => j is null ? null : maker.body.GetPathTo( j ) ).ToArray();
		maker.RemoveChild( maker.body );
		maker.Free();
		return look;
	}

	/// <summary> Builds this crewman's look ahead of time (the ship stage warms them up while it loads). </summary>
	public static void Prepare( Rank kind, int variant )
	{
		Materials();
		if ( !looks.ContainsKey( (kind, variant) ) ) looks[(kind, variant)] = MakeLook( kind, variant );
	}

	/// <summary> Every look not built yet, one per call (false once they all are). </summary>
	public static bool PrepareNext()
	{
		foreach ( var kind in Enum.GetValues<Rank>() )
			for ( var v = 0; v < Variants; v++ )
				if ( !looks.ContainsKey( (kind, v) ) ) { Prepare( kind, v ); return true; }
		return false;
	}

	void Build()
	{
		var variant = (int)((uint)Seed % Variants);
		Prepare( Kind, variant );
		var look = looks[(Kind, variant)];
		body = (Node3D)look.Body.Duplicate();
		body.Scale = Vector3.One * Size;
		AddChild( body );
		Node3D J( int i ) => look.Joints[i] is { } path ? body.GetNode<Node3D>( path ) : null;
		(pelvis, spine, chest, head, jaw) = (J( 0 ), J( 1 ), J( 2 ), J( 3 ), J( 4 ));
		(armL, armR, elbowL, elbowR, handL, handR) = (J( 5 ), J( 6 ), J( 7 ), J( 8 ), J( 9 ), J( 10 ));
		(hipL, hipR, kneeL, kneeR, weapon) = (J( 11 ), J( 12 ), J( 13 ), J( 14 ), J( 15 ));
		coalLight = J( 16 ) as OmniLight3D;
		(hunch, tilt, noJaw, noForearm) = (look.Hunch, look.Tilt, look.NoJaw, look.NoForearm);
		// Its own eyes (they turn red when it is rallied): the copy shares the look's glow material until swapped.
		eyes = Sculpt.Glow( GlowCyan, 4f );
		foreach ( var mi in head.FindChildren( "*", nameof( MeshInstance3D ), true, false ).OfType<MeshInstance3D>() )
			if ( mi.MaterialOverride == look.Eyes ) mi.MaterialOverride = eyes;

		// What can be shot: the skull (0, the weak spot), the chest (1), the hips (2), the arms (3, 4), the knees (5).
		Hitbox( head, Skull, "Crew Skull", 0.15f, new Vector3( 0f, 0.07f, -0.02f ) );
		Hitbox( chest, Chest, "Crew Ribs", 0.22f, new Vector3( 0f, -0.06f, -0.02f ) );
		Hitbox( pelvis, Hips, "Crew Hips", 0.18f, Vector3.Zero );
		Hitbox( elbowL, LeftArm, "Crew Left Arm", 0.1f, Vector3.Zero );
		Hitbox( elbowR, RightArm, "Crew Right Arm", 0.11f, new Vector3( 0f, -0.1f, 0f ) );
		Hitbox( kneeL, Legs, "Crew Left Leg", 0.12f, new Vector3( 0f, 0.1f, 0f ) );
		Hitbox( kneeR, Legs, "Crew Right Leg", 0.12f, new Vector3( 0f, 0.1f, 0f ) );
	}

	void Sculpted()
	{
		Materials();
		var r = new Random( Seed );
		float R( float a, float b ) => a + (float)r.NextDouble() * (b - a);
		hunch = Kind == Rank.Officer ? R( -0.08f, 0f ) : R( -0.32f, -0.08f );
		tilt = R( -0.3f, 0.3f );
		noJaw = r.NextDouble() < 0.15;
		noForearm = Kind == Rank.Deckhand && r.NextDouble() < 0.18;
		eyes = Sculpt.Glow( GlowCyan, 4f );

		// A touch down: the navmesh it stands on sits a little over the floor.
		body = new Node3D { Name = "Body", Position = new Vector3( 0f, -0.09f, 0f ) };
		AddChild( body );
		pelvis = Sculpt.Joint( body, new Vector3( 0f, 0.98f, 0f ), "Pelvis" );
		SmoothKit.Ball( pelvis, new Vector3( 0f, 0f, 0f ), new Vector3( 0.3f, 0.14f, 0.16f ), bone, null, "Pelvis Bone" );
		foreach ( var x in new[] { -1f, 1f } ) SmoothKit.Ball( pelvis, new Vector3( x * 0.11f, 0.03f, 0.01f ), new Vector3( 0.12f, 0.12f, 0.06f ), boneDark, null, "Hip Socket" );
		spine = Sculpt.Joint( pelvis, new Vector3( 0f, 0.05f, 0.02f ), "Spine" );
		for ( var k = 0; k < 6; k++ ) SmoothKit.Ball( spine, new Vector3( 0f, 0.04f + k * 0.07f, 0.04f ), new Vector3( 0.06f, 0.05f, 0.06f ), k % 2 == 0 ? bone : boneDark, null, "Vertebra" );
		chest = Sculpt.Joint( spine, new Vector3( 0f, 0.42f, 0f ), "Chest" );
		// The ribcage: ribs curving round from the spine to the breastbone, shorter toward the bottom.
		for ( var k = 0; k < 5; k++ )
		{
			var y = 0.08f - k * 0.075f;
			var w = 0.16f - k * 0.012f;
			foreach ( var x in new[] { -1f, 1f } )
			{
				if ( r.NextDouble() < 0.08 ) continue;   // a broken one
				SmoothKit.Tube( chest, new Vector3( x * 0.02f, y, 0.06f ), new Vector3( x * w, y - 0.03f, 0.0f ), 0.014f, 0.013f, bone, "Rib" );
				SmoothKit.Tube( chest, new Vector3( x * w, y - 0.03f, 0.0f ), new Vector3( x * (w - 0.05f), y - 0.06f, -0.11f ), 0.013f, 0.011f, bone, "Rib" );
			}
		}
		SmoothKit.Tube( chest, new Vector3( 0f, 0.07f, -0.12f ), new Vector3( 0f, -0.2f, -0.1f ), 0.02f, 0.016f, boneDark, "Breastbone" );
		// Collarbones and shoulder blades.
		foreach ( var x in new[] { -1f, 1f } )
		{
			SmoothKit.Tube( chest, new Vector3( x * 0.02f, 0.13f, -0.06f ), new Vector3( x * 0.19f, 0.13f, 0f ), 0.014f, 0.014f, bone, "Collarbone" );
			SmoothKit.Ball( chest, new Vector3( x * 0.11f, 0.06f, 0.08f ), new Vector3( 0.12f, 0.14f, 0.03f ), boneDark, null, "Shoulder Blade" );
		}
		// The neck and the skull.
		var neck = Sculpt.Joint( chest, new Vector3( 0f, 0.16f, 0.02f ), "Neck" );
		SmoothKit.Tube( neck, Vector3.Zero, new Vector3( 0f, 0.1f, 0f ), 0.03f, 0.028f, boneDark, "Neck Bones" );
		head = Sculpt.Joint( neck, new Vector3( 0f, 0.12f, 0f ), "Head" );
		SmoothKit.Ball( head, new Vector3( 0f, 0.1f, 0.01f ), new Vector3( 0.2f, 0.21f, 0.24f ), bone, null, "Cranium" );
		SmoothKit.Ball( head, new Vector3( 0f, 0.03f, -0.07f ), new Vector3( 0.16f, 0.11f, 0.12f ), bone, null, "Face" );
		foreach ( var x in new[] { -1f, 1f } )
		{
			SmoothKit.Ball( head, new Vector3( x * 0.045f, 0.07f, -0.12f ), new Vector3( 0.06f, 0.055f, 0.04f ), black, null, "Eye Socket" );
			SmoothKit.Ball( head, new Vector3( x * 0.045f, 0.07f, -0.125f ), new Vector3( 0.018f, 0.018f, 0.018f ), eyes, null, "Eye Light" );
			SmoothKit.Ball( head, new Vector3( x * 0.085f, 0.03f, -0.07f ), new Vector3( 0.04f, 0.03f, 0.07f ), boneDark, null, "Cheekbone" );
		}
		Sculpt.Cone( head, new Vector3( 0f, 0.02f, -0.13f ), new Vector3( 0f, 0.045f, -0.14f ), 0.018f, black, 3, "Nose Hole" );
		for ( var k = 0; k < 6; k++ ) Sculpt.Block( head, new Vector3( (k - 2.5f) * 0.017f, -0.015f, -0.125f ), new Vector3( 0.014f, 0.022f, 0.01f ), bone, name: "Tooth" );
		jaw = Sculpt.Joint( head, new Vector3( 0f, -0.01f, -0.02f ), "Jaw" );
		if ( !noJaw )
		{
			SmoothKit.Ball( jaw, new Vector3( 0f, -0.035f, -0.07f ), new Vector3( 0.13f, 0.045f, 0.1f ), boneDark, null, "Jawbone" );
			for ( var k = 0; k < 5; k++ ) Sculpt.Block( jaw, new Vector3( (k - 2f) * 0.017f, -0.012f, -0.105f ), new Vector3( 0.013f, 0.018f, 0.01f ), bone, name: "Tooth" );
		}

		// Arms: shoulder, upper arm, elbow, forearm, a bony hand.
		(armL, elbowL, handL) = Arm( -1f, noForearm );
		(armR, elbowR, handR) = Arm( 1f, false );
		// Legs: hip, thigh, knee, shin, foot.
		(hipL, kneeL) = Leg( -1f );
		(hipR, kneeR) = Leg( 1f );

		Dress( r );
		Grown( r );
		// Over a hundred little bones, rags and barnacles: one mesh per material on each joint, or a ship full of them lags.
		Merge( body );
	}

	/// <summary> A joint's own meshes made into one per material (they move together anyway), all the way down the tree. </summary>
	static void Merge( Node3D node )
	{
		var groups = new Dictionary<Material, List<MeshInstance3D>>();
		foreach ( var child in node.GetChildren() )
		{
			if ( child is MeshInstance3D mi && mi.GetChildCount() == 0 && mi.Mesh is { } mesh && mesh.GetSurfaceCount() == 1 && mi.Visible
				&& (mi.MaterialOverride ?? mi.GetActiveMaterial( 0 )) is { } material )
			{
				if ( !groups.TryGetValue( material, out var list ) ) groups[material] = list = new();
				list.Add( mi );
			}
			else if ( child is Node3D n and not CreaturePart ) Merge( n );
		}
		foreach ( var (material, list) in groups )
		{
			if ( list.Count < 2 ) continue;
			var st = new SurfaceTool();
			st.Begin( Mesh.PrimitiveType.Triangles );
			foreach ( var mi in list ) st.AppendFrom( mi.Mesh, 0, mi.Transform );
			node.AddChild( new MeshInstance3D { Name = list[0].Name, Mesh = st.Commit(), MaterialOverride = material } );
			foreach ( var mi in list ) { node.RemoveChild( mi ); mi.QueueFree(); }
		}
	}

	void Hitbox( Node3D on, int index, string name, float radius, Vector3 at )
	{
		var part = CreaturePart.Create( this, index, name, radius );
		on.AddChild( part );
		part.Position = at;
	}

	(Node3D Shoulder, Node3D Elbow, Node3D Hand) Arm( float x, bool stump )
	{
		var shoulder = Sculpt.Joint( chest, new Vector3( x * 0.2f, 0.12f, 0f ), "Shoulder" );
		SmoothKit.Ball( shoulder, Vector3.Zero, new Vector3( 0.06f, 0.06f, 0.06f ), boneDark, null, "Shoulder Knob" );
		SmoothKit.Tube( shoulder, Vector3.Zero, new Vector3( 0f, -0.29f, 0f ), 0.022f, 0.018f, bone, "Upper Arm" );
		var elbow = Sculpt.Joint( shoulder, new Vector3( 0f, -0.3f, 0f ), "Elbow" );
		SmoothKit.Ball( elbow, Vector3.Zero, new Vector3( 0.045f, 0.045f, 0.045f ), boneDark, null, "Elbow Knob" );
		var hand = Sculpt.Joint( elbow, new Vector3( 0f, -0.27f, 0f ), "Hand" );
		if ( stump ) { SmoothKit.Tube( elbow, Vector3.Zero, new Vector3( 0f, -0.1f, 0f ), 0.018f, 0.012f, bone, "Broken Forearm" ); return (shoulder, elbow, hand); }
		SmoothKit.Tube( elbow, Vector3.Zero, new Vector3( x * 0.012f, -0.27f, 0f ), 0.016f, 0.014f, bone, "Radius" );
		SmoothKit.Tube( elbow, new Vector3( -x * 0.012f, 0f, 0f ), new Vector3( -x * 0.004f, -0.27f, 0.005f ), 0.013f, 0.012f, boneDark, "Ulna" );
		SmoothKit.Ball( hand, new Vector3( 0f, -0.03f, 0f ), new Vector3( 0.06f, 0.06f, 0.035f ), bone, null, "Palm" );
		for ( var f = 0; f < 4; f++ )
			SmoothKit.Tube( hand, new Vector3( (f - 1.5f) * 0.015f, -0.05f, 0f ), new Vector3( (f - 1.5f) * 0.018f, -0.11f, -0.025f ), 0.007f, 0.005f, bone, "Finger" );
		SmoothKit.Tube( hand, new Vector3( -x * 0.025f, -0.03f, -0.01f ), new Vector3( -x * 0.04f, -0.07f, -0.04f ), 0.008f, 0.006f, bone, "Thumb" );
		return (shoulder, elbow, hand);
	}

	(Node3D Hip, Node3D Knee) Leg( float x )
	{
		var hip = Sculpt.Joint( pelvis, new Vector3( x * 0.1f, -0.04f, 0f ), "Hip" );
		SmoothKit.Tube( hip, Vector3.Zero, new Vector3( 0f, -0.43f, 0f ), 0.028f, 0.022f, bone, "Thigh Bone" );
		var knee = Sculpt.Joint( hip, new Vector3( 0f, -0.44f, 0f ), "Knee" );
		SmoothKit.Ball( knee, Vector3.Zero, new Vector3( 0.06f, 0.06f, 0.06f ), boneDark, null, "Kneecap" );
		SmoothKit.Tube( knee, Vector3.Zero, new Vector3( 0f, -0.43f, 0f ), 0.022f, 0.018f, bone, "Shin Bone" );
		SmoothKit.Tube( knee, new Vector3( x * 0.02f, -0.02f, 0.01f ), new Vector3( x * 0.02f, -0.42f, 0.01f ), 0.011f, 0.01f, boneDark, "Fibula" );
		var ankle = Sculpt.Joint( knee, new Vector3( 0f, -0.44f, 0f ), "Ankle" );
		SmoothKit.Ball( ankle, new Vector3( 0f, -0.01f, 0.02f ), new Vector3( 0.06f, 0.05f, 0.07f ), boneDark, null, "Heel" );
		for ( var t = 0; t < 4; t++ )
			SmoothKit.Tube( ankle, new Vector3( (t - 1.5f) * 0.016f, -0.015f, 0f ), new Vector3( (t - 1.5f) * 0.02f, -0.035f, -0.14f ), 0.008f, 0.006f, bone, "Toe" );
		return (hip, knee);
	}

	/// <summary> The rank's rotted uniform, hat and tool. </summary>
	void Dress( Random r )
	{
		float R( float a, float b ) => a + (float)r.NextDouble() * (b - a);
		// A rag on a joint: a thin cloth panel, frayed by being a few uneven strips.
		void Rag( Node3D on, Vector3 at, Vector3 size, Color c, float turnY = 0f, float droop = 0f )
		{
			var m = Cloth( c );
			var strips = 3;
			for ( var i = 0; i < strips; i++ )
			{
				var w = size.X / strips;
				var h = size.Y * R( 0.55f, 1f );
				var x = at.X - size.X * 0.5f + w * (i + 0.5f);
				Sculpt.Block( on, new Vector3( x, at.Y - (size.Y - h) * 0.5f, at.Z ), new Vector3( w * 0.92f, h, size.Z ), m, new Basis( Vector3.Up, turnY ) * new Basis( Vector3.Right, droop + R( -0.08f, 0.08f ) ), "Rag" );
			}
		}
		Color Fade( Color c ) => c.Lerp( new Color( 0.45f, 0.48f, 0.4f ), R( 0.2f, 0.45f ) );
		var hat = r.NextDouble() < 0.8;
		switch ( Kind )
		{
			case Rank.Deckhand:
			{
				// A striped jersey in shreds, rolled trousers, a bandana or a watch cap, a boat hook.
				var shirt = Fade( r.NextDouble() < 0.5 ? new Color( 0.2f, 0.28f, 0.55f ) : new Color( 0.8f, 0.78f, 0.72f ) );
				Rag( chest, new Vector3( 0f, -0.05f, -0.13f ), new Vector3( 0.3f, 0.3f, 0.02f ), shirt );
				Rag( chest, new Vector3( 0f, -0.02f, 0.1f ), new Vector3( 0.3f, 0.26f, 0.02f ), shirt );
				for ( var k = 0; k < 3; k++ ) Sculpt.Block( chest, new Vector3( 0f, 0.02f - k * 0.08f, -0.142f ), new Vector3( 0.28f, 0.02f, 0.012f ), Cloth( new Color( 0.12f, 0.12f, 0.16f ) ), name: "Stripe" );
				Trousers( Fade( new Color( 0.3f, 0.28f, 0.24f ) ), 0.25f );
				if ( hat )
				{
					if ( r.NextDouble() < 0.5 ) SmoothKit.Ball( head, new Vector3( 0f, 0.17f, 0.02f ), new Vector3( 0.22f, 0.12f, 0.25f ), Cloth( Fade( new Color( 0.6f, 0.1f, 0.1f ) ) ), null, "Bandana" );
					else SmoothKit.Tube( head, new Vector3( 0f, 0.13f, 0.01f ), new Vector3( 0f, 0.25f, 0.02f ), 0.11f, 0.09f, Cloth( Fade( new Color( 0.15f, 0.17f, 0.25f ) ) ), "Watch Cap" );
				}
				weapon = Sculpt.Joint( handR, new Vector3( 0f, -0.06f, 0f ), "Boat Hook" );
				SmoothKit.Tube( weapon, new Vector3( 0f, 0.35f, 0f ), new Vector3( 0f, -0.75f, 0f ), 0.018f, 0.018f, wood, "Pole" );
				SmoothKit.Tube( weapon, new Vector3( 0f, -0.75f, 0f ), new Vector3( 0f, -0.92f, 0f ), 0.012f, 0.008f, steel, "Spike" );
				SmoothKit.Tube( weapon, new Vector3( 0f, -0.8f, 0f ), new Vector3( 0f, -0.82f, -0.1f ), 0.01f, 0.006f, steel, "Hook" );
				break;
			}
			case Rank.Cook:
			{
				// Whites gone grey, an apron, a tall toque, a cleaver.
				var whites = Fade( new Color( 0.92f, 0.9f, 0.85f ) );
				Rag( chest, new Vector3( 0f, -0.05f, -0.13f ), new Vector3( 0.32f, 0.32f, 0.02f ), whites );
				Rag( pelvis, new Vector3( 0f, -0.12f, -0.1f ), new Vector3( 0.3f, 0.42f, 0.015f ), Fade( new Color( 0.85f, 0.82f, 0.75f ) ), droop: -0.1f );
				Trousers( Fade( new Color( 0.35f, 0.35f, 0.33f ) ), 0.4f );
				if ( hat )
				{
					var toque = Cloth( whites );
					SmoothKit.Tube( head, new Vector3( 0f, 0.15f, 0.01f ), new Vector3( R( -0.03f, 0.03f ), 0.33f, 0.02f ), 0.1f, 0.12f, toque, "Toque" );
					SmoothKit.Ball( head, new Vector3( 0f, 0.34f, 0.02f ), new Vector3( 0.27f, 0.12f, 0.27f ), toque, null, "Toque Top" );
				}
				weapon = Sculpt.Joint( handR, new Vector3( 0f, -0.05f, 0f ), "Cleaver" );
				CleaverModel( weapon );
				break;
			}
			case Rank.Steward:
			{
				// A white mess jacket in tatters with brass buttons, a black bow tie, a tray in the left hand.
				var jacket = Fade( new Color( 0.95f, 0.94f, 0.9f ) );
				Rag( chest, new Vector3( -0.09f, -0.05f, -0.13f ), new Vector3( 0.13f, 0.3f, 0.02f ), jacket, -0.25f );
				Rag( chest, new Vector3( 0.09f, -0.05f, -0.13f ), new Vector3( 0.13f, 0.3f, 0.02f ), jacket, 0.25f );
				Rag( chest, new Vector3( 0f, -0.02f, 0.1f ), new Vector3( 0.32f, 0.3f, 0.02f ), jacket );
				for ( var k = 0; k < 3; k++ ) SmoothKit.Ball( chest, new Vector3( 0.03f, 0.03f - k * 0.08f, -0.15f ), Vector3.One * 0.022f, brass, null, "Button" );
				foreach ( var x in new[] { -1f, 1f } ) Sculpt.Cone( chest, new Vector3( 0f, 0.13f, -0.08f ), new Vector3( x * 0.06f, 0.13f, -0.09f ), 0.025f, black, 4, "Bow Tie" );
				Trousers( Fade( new Color( 0.12f, 0.12f, 0.14f ) ), 0.5f );
				weapon = Sculpt.Joint( handL, new Vector3( 0f, -0.08f, -0.05f ), "Tray" );
				SmoothKit.Tube( weapon, new Vector3( 0f, 0f, 0f ), new Vector3( 0f, 0.015f, 0f ), 0.2f, 0.2f, steel, "Tray" );
				for ( var k = 0; k < 3; k++ ) SmoothKit.Tube( weapon, new Vector3( R( -0.06f, 0.06f ), 0.02f + k * 0.012f, R( -0.06f, 0.06f ) ), new Vector3( 0f, 0.03f + k * 0.012f, 0f ) + new Vector3( R( -0.06f, 0.06f ), 0f, R( -0.06f, 0.06f ) ) * 0.2f, 0.09f, 0.1f, Cloth( new Color( 0.95f, 0.95f, 0.92f ) ), "Plate" );
				break;
			}
			case Rank.Stoker:
			{
				// Bare to the ribs, coal burning in them still; a singlet in rags round the hips, a flat cap, a shovel.
				for ( var k = 0; k < 7; k++ ) SmoothKit.Ball( chest, new Vector3( R( -0.08f, 0.08f ), R( -0.22f, -0.02f ), R( -0.06f, 0.04f ) ), Vector3.One * R( 0.04f, 0.08f ), k % 3 == 0 ? black : coal, null, "Coal" );
				coalLight = new OmniLight3D { Name = "Coal Glow", LightColor = new Color( 1f, 0.5f, 0.15f ), LightEnergy = 1.4f, OmniRange = 3.5f, ShadowEnabled = false, Position = new Vector3( 0f, -0.1f, -0.15f ) };
				chest.AddChild( coalLight );
				Rag( pelvis, new Vector3( 0f, 0.05f, -0.11f ), new Vector3( 0.32f, 0.2f, 0.02f ), Fade( new Color( 0.35f, 0.3f, 0.25f ) ) );
				Trousers( Fade( new Color( 0.18f, 0.16f, 0.14f ) ), 0.6f );
				if ( hat )
				{
					var cap = Cloth( Fade( new Color( 0.22f, 0.2f, 0.18f ) ) );
					SmoothKit.Ball( head, new Vector3( 0f, 0.18f, 0f ), new Vector3( 0.24f, 0.09f, 0.27f ), cap, null, "Flat Cap" );
					Sculpt.Block( head, new Vector3( 0f, 0.16f, -0.14f ), new Vector3( 0.18f, 0.015f, 0.08f ), cap, name: "Cap Peak" );
				}
				weapon = Sculpt.Joint( handR, new Vector3( 0f, -0.06f, 0f ), "Shovel" );
				SmoothKit.Tube( weapon, new Vector3( 0f, 0.3f, 0f ), new Vector3( 0f, -0.75f, 0f ), 0.02f, 0.02f, wood, "Handle" );
				Sculpt.Block( weapon, new Vector3( 0f, -0.9f, -0.02f ), new Vector3( 0.26f, 0.32f, 0.02f ), ShipTextures.Scanned( ShipTextures.Rust, Colors.White, 0.3f, 0.5f ), new Basis( Vector3.Right, 0.2f ), "Blade" );
				break;
			}
			case Rank.Officer:
			{
				// A navy coat in rags with brass buttons and epaulettes, a peaked cap with its badge, a cutlass, a pipe.
				var navy = Fade( new Color( 0.1f, 0.13f, 0.28f ) );
				Rag( chest, new Vector3( -0.09f, -0.08f, -0.13f ), new Vector3( 0.14f, 0.42f, 0.02f ), navy, -0.2f );
				Rag( chest, new Vector3( 0.09f, -0.08f, -0.13f ), new Vector3( 0.14f, 0.42f, 0.02f ), navy, 0.2f );
				Rag( chest, new Vector3( 0f, -0.1f, 0.1f ), new Vector3( 0.34f, 0.5f, 0.02f ), navy );
				for ( var k = 0; k < 4; k++ ) foreach ( var x in new[] { -1f, 1f } ) SmoothKit.Ball( chest, new Vector3( x * 0.07f, 0.04f - k * 0.08f, -0.15f ), Vector3.One * 0.024f, brass, null, "Button" );
				foreach ( var x in new[] { -1f, 1f } ) SmoothKit.Ball( chest, new Vector3( x * 0.2f, 0.16f, 0f ), new Vector3( 0.1f, 0.03f, 0.08f ), brass, null, "Epaulette" );
				Trousers( navy, 0.7f );
				var capCloth = Cloth( Fade( new Color( 0.08f, 0.09f, 0.16f ) ) );
				SmoothKit.Tube( head, new Vector3( 0f, 0.17f, 0.01f ), new Vector3( 0f, 0.23f, 0.01f ), 0.1f, 0.12f, capCloth, "Cap" );
				SmoothKit.Tube( head, new Vector3( 0f, 0.23f, 0.01f ), new Vector3( 0f, 0.245f, 0.01f ), 0.12f, 0.11f, capCloth, "Cap Top" );
				Sculpt.Block( head, new Vector3( 0f, 0.16f, -0.14f ), new Vector3( 0.2f, 0.015f, 0.08f ), black, new Basis( Vector3.Right, 0.25f ), "Visor" );
				SmoothKit.Ball( head, new Vector3( 0f, 0.2f, -0.14f ), new Vector3( 0.05f, 0.04f, 0.015f ), brass, null, "Badge" );
				SmoothKit.Tube( chest, new Vector3( 0.05f, 0.08f, -0.14f ), new Vector3( 0.06f, -0.05f, -0.15f ), 0.004f, 0.004f, brass, "Pipe Chain" );
				weapon = Sculpt.Joint( handR, new Vector3( 0f, -0.06f, 0f ), "Cutlass" );
				SmoothKit.Tube( weapon, new Vector3( 0f, 0.08f, 0f ), new Vector3( 0f, -0.02f, 0f ), 0.016f, 0.016f, wood, "Grip" );
				Sculpt.Block( weapon, new Vector3( 0f, -0.03f, 0f ), new Vector3( 0.03f, 0.02f, 0.1f ), brass, name: "Guard" );
				for ( var k = 0; k < 4; k++ )
					Sculpt.Block( weapon, new Vector3( 0f, -0.1f - k * 0.13f, -0.01f - k * k * 0.008f ), new Vector3( 0.008f, 0.135f, 0.045f - k * 0.004f ), steel, new Basis( Vector3.Right, -k * 0.07f ), "Blade" );
				break;
			}
			case Rank.Bandleader:
			{
				// A tailcoat in tatters, a bowler, a violin under the chin and a bow.
				var coat = Fade( new Color( 0.14f, 0.12f, 0.12f ) );
				Rag( chest, new Vector3( 0f, -0.04f, -0.13f ), new Vector3( 0.3f, 0.28f, 0.02f ), Fade( new Color( 0.85f, 0.85f, 0.8f ) ) );
				Rag( chest, new Vector3( 0f, -0.25f, 0.11f ), new Vector3( 0.3f, 0.6f, 0.02f ), coat, droop: 0.15f );
				Trousers( coat, 0.6f );
				if ( hat )
				{
					var felt = Cloth( Fade( new Color( 0.1f, 0.09f, 0.08f ) ) );
					SmoothKit.Ball( head, new Vector3( 0f, 0.2f, 0.01f ), new Vector3( 0.22f, 0.17f, 0.24f ), felt, null, "Bowler" );
					SmoothKit.Tube( head, new Vector3( 0f, 0.15f, 0.01f ), new Vector3( 0f, 0.16f, 0.01f ), 0.17f, 0.17f, felt, "Brim" );
				}
				weapon = Sculpt.Joint( handL, new Vector3( 0f, -0.05f, -0.02f ), "Violin" );
				SmoothKit.Ball( weapon, new Vector3( 0f, -0.12f, 0f ), new Vector3( 0.14f, 0.24f, 0.05f ), wood, null, "Violin Body" );
				SmoothKit.Tube( weapon, new Vector3( 0f, 0f, 0f ), new Vector3( 0f, 0.15f, 0f ), 0.012f, 0.012f, black, "Neck" );
				SmoothKit.Ball( weapon, new Vector3( 0f, 0.17f, 0f ), Vector3.One * 0.03f, wood, null, "Scroll" );
				var bow = Sculpt.Joint( handR, new Vector3( 0f, -0.05f, 0f ), "Bow" );
				SmoothKit.Tube( bow, new Vector3( 0f, 0f, 0.25f ), new Vector3( 0f, 0f, -0.35f ), 0.006f, 0.005f, wood, "Bow Stick" );
				break;
			}
		}
	}

	/// <summary> Trouser legs in rags down to `length` of the shin. </summary>
	void Trousers( Color c, float length )
	{
		var m = Cloth( c );
		foreach ( var (hip, knee) in new[] { (hipL, kneeL), (hipR, kneeR) } )
		{
			SmoothKit.Tube( hip, new Vector3( 0f, 0.04f, 0f ), new Vector3( 0f, -0.42f, 0f ), 0.08f, 0.065f, m, "Trouser Leg" );
			if ( length > 0.3f ) SmoothKit.Tube( knee, new Vector3( 0f, 0.02f, 0f ), new Vector3( 0f, -0.43f * length, 0.01f ), 0.065f, 0.055f, m, "Trouser Shin" );
		}
		SmoothKit.Ball( pelvis, new Vector3( 0f, 0f, 0f ), new Vector3( 0.33f, 0.18f, 0.2f ), m, null, "Trouser Seat" );
	}

	/// <summary> Seaweed trailing off it and barnacles on the bones. </summary>
	void Grown( Random r )
	{
		float R( float a, float b ) => a + (float)r.NextDouble() * (b - a);
		var on = new[] { chest, pelvis, armL, armR, head, hipL, hipR };
		var weeds = 2 + r.Next( 5 );
		for ( var i = 0; i < weeds; i++ )
		{
			var j = on[r.Next( on.Length )];
			var from = new Vector3( R( -0.1f, 0.1f ), R( -0.1f, 0.05f ), R( -0.08f, 0.08f ) );
			var mid = from + new Vector3( R( -0.04f, 0.04f ), -R( 0.1f, 0.2f ), R( -0.04f, 0.04f ) );
			SmoothKit.Tube( j, from, mid, 0.012f, 0.009f, weed, "Weed" );
			SmoothKit.Tube( j, mid, mid + new Vector3( R( -0.04f, 0.04f ), -R( 0.1f, 0.25f ), R( -0.04f, 0.04f ) ), 0.009f, 0.003f, weed, "Weed" );
		}
		var barnacles = 3 + r.Next( 7 );
		for ( var i = 0; i < barnacles; i++ )
		{
			var j = on[r.Next( on.Length )];
			Sculpt.Cone( j, new Vector3( R( -0.08f, 0.08f ), R( -0.12f, 0.08f ), R( -0.06f, 0.06f ) ), new Vector3( R( -0.08f, 0.08f ), R( -0.12f, 0.08f ), R( -0.06f, 0.06f ) ) * 1.02f + Vector3.Up * 0.03f, R( 0.015f, 0.03f ), barnacle, 6, "Barnacle" );
		}
	}

	/// <summary> The cook's cleaver (also what flies when he throws it): a broad rusty blade on a wooden grip, along -Y. </summary>
	public static void CleaverModel( Node3D parent )
	{
		Materials();
		SmoothKit.Tube( parent, new Vector3( 0f, 0.06f, 0f ), new Vector3( 0f, -0.06f, 0f ), 0.018f, 0.018f, wood, "Grip" );
		Sculpt.Block( parent, new Vector3( 0f, -0.17f, -0.05f ), new Vector3( 0.012f, 0.2f, 0.13f ), ShipTextures.Scanned( ShipTextures.Rust, new Color( 0.9f, 0.85f, 0.8f ), 0.2f, 0.6f ), name: "Blade" );
	}

	/// <summary> A dinner plate: white china with a gold rim, lying flat. </summary>
	public static void PlateModel( Node3D parent )
	{
		Materials();
		SmoothKit.Tube( parent, Vector3.Zero, new Vector3( 0f, 0.015f, 0f ), 0.11f, 0.13f, Cloth( new Color( 0.97f, 0.96f, 0.93f ) ), "Plate" );
		SmoothKit.Tube( parent, new Vector3( 0f, 0.012f, 0f ), new Vector3( 0f, 0.017f, 0f ), 0.135f, 0.135f, brass, "Rim" );
	}

	void Pose( float t, float dt )
	{
		var a = (float)sinceAct;
		// How far down into a heap: falls fast with a bounce, climbs back over the reform.
		var foldWant = act == Act.Collapsed ? 1f : act == Act.Reform ? 1f - Smooth( a / ReformDuration ) : 0f;
		if ( act == Act.Reform ) { fold = foldWant; foldVel = 0f; }
		else SmoothKit.Spring( ref fold, ref foldVel, foldWant, 7f, 0.45f, dt );
		var f = MathX.Clamp( fold, 0f, 1.15f );

		var speed = Puppet ? puppetSpeed : agent?.Velocity.Flat().Length() ?? 0f;
		var step = MathF.Min( 1f, speed / 2.5f ) * (1f - f);
		gait += dt * (1.5f + speed * 2.6f);
		var s = MathF.Sin( gait );
		// Arms: the attack swings (`swing` 0 rest .. 1 raised .. back down) and a lift for holding things up.
		var (swingWant, liftWant) = ArmWants( a );
		SmoothKit.Spring( ref swing, ref swingVel, swingWant, act is Act.Swipe or Act.Throw or Act.Slam ? 9f : 5f, 0.55f, dt );
		SmoothKit.Spring( ref lift, ref liftVel, liftWant, 5f, 0.6f, dt );

		var lurch = Kind == Rank.Deckhand ? MathF.Sin( gait * 0.5f ) * 0.08f * step : 0f;
		pelvis.Position = new Vector3( 0f, MathX.Lerp( 0.98f + MathF.Abs( s ) * 0.03f * step, 0.16f, MathF.Min( f, 1f ) ), MathX.Lerp( 0f, 0.15f, f ) );
		pelvis.Rotation = new Vector3( MathX.Lerp( 0f, -0.3f, f ), s * 0.12f * step, MathX.Lerp( s * 0.05f * step + lurch, 0.35f, f ) );
		var lean = act == Act.Lunge && a > 0.35f && a < 0.8f ? -0.5f : act == Act.Slam ? (a < 0.8f ? 0.15f : -0.35f) : 0f;
		spine.Rotation = new Vector3( MathX.Lerp( hunch + lean, -1.2f, f ), MathX.Lerp( -s * 0.1f * step, 0.4f, f ), MathX.Lerp( 0f, -0.3f, f ) );
		head.Rotation = new Vector3( MathX.Lerp( -hunch * 0.6f + MathF.Sin( t * 0.7f + Seed ) * 0.08f, -0.6f, f ), MathF.Sin( t * 0.5f + Seed * 0.3f ) * 0.25f, MathX.Lerp( tilt, 0.9f, f ) );
		// The jaw chatters, wider when it attacks or the officer's pipe is going.
		var chatter = (act is Act.Swipe or Act.Slam or Act.Lunge || RallyOn ? 0.35f : 0.12f) * MathF.Abs( MathF.Sin( t * (RallyOn ? 18f : 9f) + Seed ) );
		jaw.Rotation = new Vector3( -chatter - f * 0.3f, 0f, 0f );
		// Legs: a stiff, shambling walk; folded under in a heap.
		hipL.Rotation = new Vector3( MathX.Lerp( s * 0.5f * step, 1.35f, f ), 0f, MathX.Lerp( 0f, -0.4f, f ) );
		hipR.Rotation = new Vector3( MathX.Lerp( -s * 0.5f * step, 1.2f, f ), 0f, MathX.Lerp( 0f, 0.5f, f ) );
		kneeL.Rotation = new Vector3( MathX.Lerp( -MathF.Max( 0f, -s ) * 0.8f * step, -0.3f, f ), 0f, 0f );
		kneeR.Rotation = new Vector3( MathX.Lerp( -MathF.Max( 0f, s ) * 0.8f * step, -0.5f, f ), 0f, 0f );
		// Arms: hanging forward a little (the deckhand reaching), swinging with the walk, posed by the move; limp in a heap.
		var reach = Kind == Rank.Deckhand ? 0.5f : 0.15f;
		var rArm = new Vector3( reach - s * 0.25f * step + swing * 2.3f, -swing * 0.3f, 0.12f + swing * -0.2f );
		var lArm = new Vector3( reach + s * 0.25f * step + lift * 1.3f, lift * 0.5f, -0.12f - lift * 0.1f );
		if ( act == Act.Slam ) lArm = rArm with { Z = -rArm.Z };
		if ( act == Act.Play ) rArm = new Vector3( 1.1f + MathF.Sin( t * 7f ) * 0.35f, 0.6f + MathF.Sin( t * 7f ) * 0.3f, 0.2f );
		armR.Rotation = rArm.Lerp( new Vector3( 0.2f, 0f, 0.7f ), MathF.Min( f, 1f ) );
		armL.Rotation = lArm.Lerp( new Vector3( 0.3f, 0f, -0.8f ), MathF.Min( f, 1f ) );
		elbowR.Rotation = new Vector3( MathX.Lerp( 0.25f + swing * 0.3f, 0.1f, f ), 0f, 0f );
		elbowL.Rotation = new Vector3( MathX.Lerp( 0.25f + lift * (Kind == Rank.Officer ? 1.6f : 0.9f), 0.1f, f ), 0f, 0f );
		if ( weapon is not null && IsInstanceValid( weapon ) && Kind is Rank.Deckhand or Rank.Stoker ) weapon.Rotation = new Vector3( 1.2f, 0f, 0f );
		if ( weapon is not null && IsInstanceValid( weapon ) && Kind is Rank.Cook or Rank.Officer ) weapon.Rotation = new Vector3( 0.6f + swing * 0.6f, 0f, 0f );
		if ( weapon is not null && IsInstanceValid( weapon ) && Kind == Rank.Steward ) weapon.Rotation = new Vector3( -1.4f, 0f, 0f );
		// In a heap it shivers now and then, more as it is about to get up.
		if ( act == Act.Collapsed && a > ReformTime - 1.5f ) spine.Rotation += new Vector3( Rng.Float( -0.04f, 0.04f ), 0f, Rng.Float( -0.04f, 0.04f ) );
		// The eyes: cyan, red when rallied, dim in a heap, flaring as it reforms; the stoker's coals breathe.
		var glow = act == Act.Collapsed ? 0.6f : act == Act.Reform ? 3f + 4f * MathF.Sin( a * 20f ) * (1f - a / ReformDuration) : 4f;
		var colour = RallyOn ? GlowRed : GlowCyan;
		eyes.Emission = colour;
		eyes.AlbedoColor = colour;
		eyes.EmissionEnergyMultiplier = glow;
		if ( coalLight is not null ) coalLight.LightEnergy = 1.2f + 0.5f * MathF.Sin( t * 2.3f + Seed ) + (act == Act.Slam ? 1.5f : 0f);
	}

	static float Smooth( float x ) { x = MathX.Clamp( x, 0f, 1f ); return x * x * (3f - 2f * x); }

	/// <summary> The right arm's swing and the left arm's lift for what it's doing. </summary>
	(float Swing, float Lift) ArmWants( float a )
	{
		var holding = Kind is Rank.Steward or Rank.Bandleader ? 0.6f : 0f;   // the tray, the violin
		switch ( act )
		{
			case Act.Swipe: return (a < 0.45f ? 1.1f : -0.1f, holding);
			case Act.Slam: return (a < 0.8f ? 1.25f : 0.15f, 0f);
			case Act.Throw:
			{
				var windup = Kind == Rank.Steward ? 0.45f : 0.55f;
				var whip = a < windup ? 1.2f : (a - windup) % 0.16f < 0.08f ? 0.45f : 1.0f;
				return (whip, holding);
			}
			case Act.Lunge: return (a < 0.35f ? 0.3f : 0.68f, 0f);
			case Act.Whistle: return (0f, 1.2f);
			case Act.Play: return (0.5f, 1f);
			default: return (0f, holding * (ArmGone ? 0f : 1f));
		}
	}

	/// <summary> The weapon arm is shot off: the forearm and what it held fall away; it only claws now. </summary>
	void ShootArmOff()
	{
		ArmGone = true;
		ArmsOff++;
		if ( elbowR is not null && IsInstanceValid( elbowR ) )
		{
			GibKit.Chips( Gibs, elbowR.GlobalPosition, Vector3.Up, Ahead, 0.08f, 3, 0.5f );
			foreach ( var child in elbowR.GetChildren() )
				if ( child is CreaturePart part ) part.QueueFree();
				else if ( child is Node3D n ) n.Visible = false;
		}
		// The steward's tray and the bandleader's violin go too: they were the arms' whole act.
		if ( weapon is not null && IsInstanceValid( weapon ) ) weapon.Visible = false;
		Sfx.Play( "bone_rattle", HandAt, 0.9f, 0.8f );
		if ( !IsDead && !Puppet && act != Act.Collapsed ) Begin( Act.Stagger );
	}

	/// <summary> Dead for good: the bones fly apart (the skull, ribs and long bones as loose pieces) and the eyes go out. </summary>
	void ScatterBones()
	{
		if ( GetTree().CurrentScene is not Node3D scene ) return;
		foreach ( var (joint, size) in new[] { (head, 1.4f), (chest, 1.2f), (pelvis, 1f), (armL, 0.8f), (armR, 0.8f), (hipL, 0.9f), (hipR, 0.9f) } )
		{
			if ( joint is null || !IsInstanceValid( joint ) ) continue;
			var at = joint.GlobalTransform;
			var piece = new Node3D { Name = "Crew Bones" };
			scene.AddChild( piece );
			piece.GlobalTransform = at;
			foreach ( var child in joint.GetChildren().OfType<MeshInstance3D>().ToList() ) child.Reparent( piece, true );
			var push = (lastShotDirection.Flat().SafeNormal() * Rng.Float( 80f, 200f ) + Rng.InSphere( 120f ) + Vector3.Up * Rng.Float( 80f, 180f ));
			var gib = Gib.Attach( piece, gore, 0.12f * size / U.In, 50f, 4f * size, push * U.In, Blood, addCollider: true );
			gib.AngularVelocity = Rng.InSphere( 6f );
			Fx.Expire( piece, Rng.Float( 8f, 12f ) );
		}
	}
}
