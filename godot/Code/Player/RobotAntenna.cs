using Godot;

/// <summary>
/// The robot's antenna slot (RobotLooks): Top is the model's own; One side and Both sides move it off the top of the head
/// to the ear pods (user's ask 12/11: it poked through the hats; one side or both, or none, picked in the robot picker).
/// `Trimmed` folds the model's own antenna (stalk, collar and glowing ball, a small column on the head's top) down inside the
/// head; `Ears` builds new ones on the head bone, out of the ear pods, angled up and back, in the robot's metal and glow
/// paint, springing a little as the head moves. Rig and picker alike.
/// </summary>
public static class RobotAntenna
{

	// The model's antenna, in its mesh space (0.01 per inch, Z up): a column off centre over the head's top.
	static readonly Vector2 Column = new( -0.036f, -0.01f );
	const float ColumnHalf = 0.03f, Above = 0.698f;
	static readonly Vector3 Tucked = new( -0.036f, -0.01f, 0.68f );   // inside the head

	static readonly Dictionary<Mesh, Mesh> made = new();
	static readonly float[] OneEar = { 1f }, BothEars = { 1f, -1f };

	/// <summary> The robot mesh with its antenna folded away (the same mesh again for a mesh that is no robot). </summary>
	public static Mesh Trimmed( Mesh source )
	{
		if ( source is not ArrayMesh mesh || mesh.GetBlendShapeCount() > 0 ) return source;
		if ( made.TryGetValue( mesh, out var done ) ) return done;
		var result = new ArrayMesh();
		for ( var s = 0; s < mesh.GetSurfaceCount(); s++ )
		{
			var material = mesh.SurfaceGetMaterial( s );
			var arrays = mesh.SurfaceGetArrays( s );
			if ( material?.ResourceName is "metal" or "frame" or "glow" )
			{
				var v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
				for ( var i = 0; i < v.Length; i++ )
					if ( v[i].Z > Above && MathF.Abs( v[i].X - Column.X ) < ColumnHalf && MathF.Abs( v[i].Y - Column.Y ) < ColumnHalf ) v[i] = Tucked;
				arrays[(int)Mesh.ArrayType.Vertex] = v;
			}
			result.AddSurfaceFromArrays( mesh.SurfaceGetPrimitiveType( s ), arrays, null, null, mesh.SurfaceGetFormat( s ) & Mesh.ArrayFormat.FlagUse8BoneWeights );
			result.SurfaceSetMaterial( s, material );
			result.SurfaceSetName( s, mesh.SurfaceGetName( s ) );
		}
		result.ResourceName = mesh.ResourceName;
		made[mesh] = result;
		made[result] = result;
		return result;
	}

	/// <summary> The painted material of a slot ("metal", "glow") on the robot's meshes. </summary>
	static Material Slot( IEnumerable<MeshInstance3D> meshes, string slot )
	{
		foreach ( var m in meshes )
			for ( var i = 0; i < m.Mesh.GetSurfaceCount(); i++ )
				if ( m.Mesh.SurfaceGetMaterial( i )?.ResourceName == slot ) return m.GetSurfaceOverrideMaterial( i ) ?? m.Mesh.SurfaceGetMaterial( i );
		return null;
	}

	/// <summary> Builds the ear antennas picked (RobotLooks: one on the left ear, both, or none), `on( bone, offset )` giving a node on that bone in character inches. </summary>
	public static void Ears( IEnumerable<MeshInstance3D> meshes, Func<string, Vector3, Node3D> on, RobotLooks.Antenna antenna )
	{
		if ( antenna is not (RobotLooks.Antenna.OneSide or RobotLooks.Antenna.BothSides) ) return;
		var metal = Slot( meshes, "metal" ) ?? GunKit.Paint( new Color( 0.6f, 0.62f, 0.66f ), 0.35f, 0.6f );
		var glow = Slot( meshes, "glow" ) ?? GunKit.Paint( Colors.White, 0.3f, 0f, 2f );
		foreach ( var s in antenna == RobotLooks.Antenna.OneSide ? OneEar : BothEars )
		{
			// The ear pod is a metal disc 7.4 in out to the side, 9.2 in up the head bone.
			if ( on( "head", new Vector3( 0f, s * 7.4f, 9.2f ) ) is not { } ear ) continue;
			ear.Name = s > 0f ? "Ear Antenna L" : "Ear Antenna R";
			GunKit.Part( ear, new CylinderMesh { TopRadius = 0.9f, BottomRadius = 1.1f, Height = 1.2f, RadialSegments = 12 }, metal, new Vector3( 0f, s * 0.5f, 0f ) );
			var spring = new AntennaSpring { Name = "Spring", Position = new Vector3( 0f, s * 1f, 0.2f ) };
			ear.AddChild( spring );
			var tip = new Vector3( -2.2f, s * 3.4f, 6f );
			GunKit.Rod( spring, Vector3.Zero, tip, 0.28f, metal, 8 );
			GunKit.Ball( spring, Vector3.Zero, 0.55f, metal );
			GunKit.Ball( spring, tip, 1.3f, glow );
		}
	}
}

/// <summary> An antenna that lags its head a little and springs back, wobbling as the robot moves and lands. </summary>
public partial class AntennaSpring : Node3D
{
	Vector3 lastPos, lastVel, tilt, tiltVel;
	bool started;

	public override void _Ready() => PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;

	public override void _Process( double delta )
	{
		var dt = MathF.Max( (float)delta, 1e-4f );
		var parent = GetParent<Node3D>();
		var pos = parent.GlobalPosition;
		if ( !started ) { lastPos = pos; started = true; }
		var vel = (pos - lastPos) / dt;
		var accel = (vel - lastVel) / dt;
		lastPos = pos;
		lastVel = vel;
		// Acceleration in the ear's own frame pushes the tip the other way; a damped spring brings it back.
		var push = parent.GlobalBasis.Inverse() * accel;
		push = push.LimitLength( 400f );
		tiltVel += (-push * 0.0006f - tilt * 160f - tiltVel * 9f) * dt;
		tilt += tiltVel * dt;
		tilt = tilt.LimitLength( 0.35f );
		Basis = new Basis( new Vector3( 1f, 0f, 0f ), tilt.Y ) * new Basis( new Vector3( 0f, 1f, 0f ), -tilt.X );
	}
}
