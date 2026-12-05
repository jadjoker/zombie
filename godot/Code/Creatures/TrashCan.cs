using Godot;

/// <summary>
/// The garden eel's home (issue #58, "No Dumping"): a dented steel trash can half buried in the sand over its hole, its lid
/// shut while the eel sleeps. When the eel wakes (a player came near) the lid pops open with a clang and the eel comes up out
/// of the can; once it has sunk back in, the lid drops shut again. The can outlives its eel: the bed's new eel moves into the
/// same can. Every copy of the game builds its own (joiners from their puppet eels), so nothing extra goes over the network.
/// Metres; the node sits on the sand at the hole's mouth.
/// </summary>
public partial class TrashCan : Node3D
{
	public static readonly List<TrashCan> All = new();
	public const float Radius = 0.19f, Showing = 0.32f, Buried = 0.3f;
	const float OpenAngle = 1.95f;   // the lid flipped up and back past upright, hanging on its hinge
	/// <summary> Tests: lids that popped open. </summary>
	public static int Pops;

	GardenEel eel;
	Node3D lid;
	float open, openVel, shut = 99f, orphan;
	public bool IsOpen => open > 1f;
	public float LidAngle => open;
	public GardenEel Eel => eel;

	public override void _EnterTree() => All.Add( this );
	public override void _ExitTree() => All.Remove( this );

	/// <summary> The can over this eel's hole: the one already there (its last eel died), or a new one. </summary>
	public static TrashCan For( GardenEel eel )
	{
		var hole = eel.GlobalPosition;
		var can = All.FirstOrDefault( c => IsInstanceValid( c ) && !c.IsQueuedForDeletion() && c.GlobalPosition.Flat().DistanceTo( hole.Flat() ) < 0.05f );
		if ( can is null )
		{
			can = new TrashCan { Name = "Trash Can" };
			(eel.GetParent() ?? eel).AddChild( can );
			can.GlobalPosition = hole;
			can.Build( hole );
		}
		can.eel = eel;
		can.orphan = 0f;
		return can;
	}

	public static void Clear()
	{
		foreach ( var c in All.ToList() ) if ( IsInstanceValid( c ) ) { c.GetParent()?.RemoveChild( c ); c.QueueFree(); }
	}

	static StandardMaterial3D Mat( Color c, float rough, float metal = 0f, float glow = 0f ) => new()
	{
		AlbedoColor = c, Roughness = rough, Metallic = metal,
		EmissionEnabled = glow > 0f, Emission = c, EmissionEnergyMultiplier = glow,
	};

	void Build( Vector3 hole )
	{
		// Each can a little different: its lean (away from the hole's neighbours is not known here, so a small one any way),
		// its turn, how much of it shows, its colour.
		var seed = (ulong)(MathF.Abs( hole.X * 73.1f ) + MathF.Abs( hole.Z * 191.7f ) * 7f) + 1;
		var r = new RandomNumberGenerator { Seed = seed };
		var body = new Node3D { Name = "Can" };
		AddChild( body );
		// Leaning as if it sank in crooked (the lean is mostly round the hinge's side-to-side axis, so the lid still opens up).
		body.Rotation = new Vector3( r.RandfRange( -0.16f, 0.16f ), r.RandfRange( 0f, MathF.Tau ), r.RandfRange( -0.12f, 0.12f ) );
		var tall = Showing + Buried;
		// Flat, readable colours (dark metal went black in the sea's light): galvanised grey, faded blue, rusty orange.
		var paints = new[] { new Color( 0.7f, 0.74f, 0.74f ), new Color( 0.38f, 0.55f, 0.72f ), new Color( 0.78f, 0.45f, 0.2f ) };
		var steel = Mat( paints[r.RandiRange( 0, paints.Length - 1 )], 0.6f, 0.15f, 0.12f );
		steel.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
		var dark = Mat( new Color( 0.05f, 0.05f, 0.05f ), 1f );
		dark.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
		var rust = Mat( new Color( 0.42f, 0.22f, 0.1f ), 0.95f );
		var goo = Mat( new Color( 0.45f, 1f, 0.3f ), 0.3f, 0f, 0.9f );
		// The can: open at the top, a little wider there, ribbed, its bottom half under the sand. Dark inside.
		var mid = Showing - tall * 0.5f;
		body.AddChild( new MeshInstance3D { Name = "Wall", Mesh = new CylinderMesh { TopRadius = Radius, BottomRadius = Radius * 0.9f, Height = tall, RadialSegments = 18, CapTop = false }, MaterialOverride = steel, Position = new Vector3( 0f, mid, 0f ) } );
		body.AddChild( new MeshInstance3D { Name = "Inside", Mesh = new CylinderMesh { TopRadius = Radius - 0.012f, BottomRadius = Radius - 0.012f, Height = Showing + 0.02f, RadialSegments = 18, CapTop = false }, MaterialOverride = dark, Position = new Vector3( 0f, (Showing - 0.02f) * 0.5f - 0.02f, 0f ) } );
		foreach ( var y in new[] { Showing * 0.35f, Showing * 0.72f } )
			body.AddChild( new MeshInstance3D { Name = "Rib", Mesh = new TorusMesh { InnerRadius = Radius - 0.004f, OuterRadius = Radius + 0.012f, Rings = 18, RingSegments = 6 }, MaterialOverride = steel, Position = new Vector3( 0f, y, 0f ) } );
		body.AddChild( new MeshInstance3D { Name = "Rim", Mesh = new TorusMesh { InnerRadius = Radius - 0.008f, OuterRadius = Radius + 0.016f, Rings = 18, RingSegments = 6 }, MaterialOverride = steel, Position = new Vector3( 0f, Showing, 0f ) } );
		// Dents (dark smudged patches), rust streaks running down from the rim, a side handle.
		for ( var i = 0; i < 4; i++ )
		{
			var a = r.RandfRange( 0f, MathF.Tau );
			var dir = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			var streak = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3( r.RandfRange( 0.012f, 0.03f ), r.RandfRange( 0.06f, 0.18f ), 0.004f ) }, MaterialOverride = rust };
			body.AddChild( streak );
			streak.Position = dir * (Radius + 0.002f) + Vector3.Up * (Showing - 0.06f - r.RandfRange( 0f, 0.08f ));
			streak.Basis = new Basis( Vector3.Up, MathF.Atan2( dir.X, dir.Z ) );
		}
		foreach ( var side in new[] { -1f, 1f } )
		{
			var grip = new MeshInstance3D { Name = "Handle", Mesh = new TorusMesh { InnerRadius = 0.025f, OuterRadius = 0.037f, Rings = 10, RingSegments = 5 }, MaterialOverride = steel };
			body.AddChild( grip );
			grip.Position = new Vector3( side * (Radius + 0.02f), Showing * 0.85f, 0f );
			grip.Rotation = new Vector3( MathF.PI / 2f, 0f, MathF.PI / 2f );
			grip.Scale = new Vector3( 1f, 1f, 0.6f );
		}
		// Alien goo slopped over the rim, a drip or two down the side (it is the aliens' trash).
		var gooAt = r.RandfRange( 0f, MathF.Tau );
		for ( var i = 0; i < 4; i++ )
		{
			var a = gooAt + i * 0.28f;
			var dir = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			var blob = 0.026f - i * 0.004f;
			body.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = blob, Height = blob * 1.4f, RadialSegments = 8, Rings = 4 }, MaterialOverride = goo, Position = dir * (Radius + 0.012f) + Vector3.Up * Showing } );
			if ( i % 2 == 0 )
				body.AddChild( new MeshInstance3D { Mesh = new CapsuleMesh { Radius = blob * 0.4f, Height = r.RandfRange( 0.06f, 0.13f ), RadialSegments = 6, Rings = 2 }, MaterialOverride = goo, Position = dir * (Radius + 0.014f) + Vector3.Up * (Showing - 0.05f) } );
		}
		// The lid: a shallow dome with a handle, hinged at the back of the rim.
		var hinge = new Node3D { Name = "Hinge", Position = new Vector3( 0f, Showing + 0.012f, Radius ) };
		body.AddChild( hinge );
		lid = new Node3D { Name = "Lid" };
		hinge.AddChild( lid );
		var cap = new MeshInstance3D { Name = "Lid Disc", Mesh = new CylinderMesh { TopRadius = Radius + 0.01f, BottomRadius = Radius + 0.022f, Height = 0.025f, RadialSegments = 18 }, MaterialOverride = steel, Position = new Vector3( 0f, 0f, -Radius ) };
		lid.AddChild( cap );
		lid.AddChild( new MeshInstance3D { Name = "Lid Dome", Mesh = new SphereMesh { Radius = Radius, Height = 0.07f, RadialSegments = 18, Rings = 5, IsHemisphere = true }, MaterialOverride = steel, Position = new Vector3( 0f, 0.01f, -Radius ), Scale = new Vector3( 1f, 1f, 1f ) } );
		var knob = new MeshInstance3D { Name = "Lid Handle", Mesh = new TorusMesh { InnerRadius = 0.035f, OuterRadius = 0.05f, Rings = 10, RingSegments = 5 }, MaterialOverride = steel, Position = new Vector3( 0f, 0.065f, -Radius ), Rotation = new Vector3( MathF.PI / 2f, 0f, 0f ), Scale = new Vector3( 1f, 1f, 0.55f ) };
		lid.AddChild( knob );
		// Something to bump into (the player and the navmesh; shots go by, so the eel inside can still be hit low down).
		var solid = new StaticBody3D { Name = "Can Solid", CollisionLayer = Layers.Plant, CollisionMask = 0 };
		AddChild( solid );
		solid.AddChild( new CollisionShape3D { Shape = new CylinderShape3D { Radius = Radius + 0.01f, Height = Showing + 0.03f }, Position = new Vector3( 0f, (Showing + 0.03f) * 0.5f, 0f ) } );
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		var alive = eel is not null && IsInstanceValid( eel ) && !eel.IsDead;
		if ( !alive )
		{
			// Waits for the bed's next eel; a can nobody moved into for longer than a regrow takes is gone with its area.
			orphan += dt;
			if ( orphan > EelBed.RegrowMax + 20f ) { QueueFree(); return; }
		}
		var wantOpen = alive && !eel.Hidden;
		shut = wantOpen ? 0f : shut + dt;
		var want = wantOpen || shut < 0.6f ? OpenAngle : 0f;
		if ( wantOpen && open < 0.3f && openVel < 4f ) Pop();
		var wasOpen = open;
		SmoothKit.Spring( ref open, ref openVel, want, want > 0f ? 4.5f : 2.2f, want > 0f ? 0.35f : 0.8f, dt );
		if ( open < 0f ) { if ( wasOpen > 0.05f && openVel < -1f ) Sfx.Play( "can_clang", GlobalPosition + Vector3.Up * Showing, 0.25f, 1.35f ); open = 0f; openVel = 0f; }
		lid.Rotation = new Vector3( -open, 0f, 0f );
	}

	/// <summary> The lid pops: a kick up off the rim, a clang, a puff of silt out of the can. </summary>
	void Pop()
	{
		Pops++;
		openVel = 16f;
		var top = GlobalPosition + Vector3.Up * Showing;
		Sfx.Play( "can_clang", top, 0.75f, (float)GD.RandRange( 0.92, 1.08 ) );
		for ( var i = 0; i < 5; i++ )
		{
			var dir = (new Vector3( (float)GD.RandRange( -0.4, 0.4 ), 1f, (float)GD.RandRange( -0.4, 0.4 ) )).Normalized();
			GpuFx.SandPuff( top, dir * (float)GD.RandRange( 0.4, 1f ), new Color( 0.55f, 0.53f, 0.47f, 0.6f ), (float)GD.RandRange( 2.5, 4.5 ), (float)GD.RandRange( 0.5, 0.9 ) );
		}
	}

	/// <summary> Tests: the lid to its rest pose now (open or shut), for still shots. </summary>
	public void SetLid( bool isOpen ) { open = isOpen ? OpenAngle : 0f; openVel = 0f; shut = isOpen ? 0f : 99f; lid.Rotation = new Vector3( -open, 0f, 0f ); }
}
