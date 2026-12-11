using Godot;

/// <summary>
/// Captain-Bot's uniform (user's ask): a peaked captain's cap (white top, navy band, gold braid, black visor and a gold
/// anchor badge), gold epaulettes with fringe, a white shirt front with a navy tie and two rows of gold buttons on the
/// navy coat, a gold aiguillette from the left shoulder and gold cuffs. Built in character inches (X ahead, Y left, Z up)
/// on the robot's bones, on the third person rig and the robot picker's tank alike.
/// </summary>
public partial class PlayerRig
{
	readonly List<Node> captainAttachments = new();
	bool captainDressed;

	/// <summary> Puts the uniform on (true) or takes it off. </summary>
	void SetCaptainGear( bool on )
	{
		if ( on == captainDressed || skeleton is null ) return;
		captainDressed = on;
		foreach ( var a in captainAttachments ) if ( IsInstanceValid( a ) ) a.QueueFree();
		captainAttachments.Clear();
		if ( on ) DressCaptain( ( bone, offset ) => OnBone( bone, offset, captainAttachments ) );
	}

	/// <summary> Builds the uniform, `on( bone, offset )` giving a node on that bone in character inches. </summary>
	public static void DressCaptain( Func<string, Vector3, Node3D> on )
	{
		var navy = GunKit.Paint( CaptainFx.Navy, 0.55f );
		var white = GunKit.Paint( CaptainFx.White, 0.5f );
		var gold = GunKit.Paint( CaptainFx.Gold, 0.3f, 0.85f );
		var black = GunKit.Paint( new Color( 0.03f, 0.03f, 0.04f ), 0.15f, 0.3f );

		// ---- The cap, sitting on the top of the head, tipped back a touch. ----
		// Snug down over the crown (user's ask: it sat high and big): 2.6 in lower, 8% smaller.
		if ( on( "head", new Vector3( 0.3f, 0f, 12.6f ) ) is { } headAt )
		{
			var cap = new Node3D { Name = "Captain Cap", Basis = new Basis( Vector3.Left, MathX.Rad( 6f ) ).Scaled( Vector3.One * 0.92f ) };
			headAt.AddChild( cap );
			var upright = new Basis( Vector3.Right, MathF.PI * 0.5f );   // a cylinder's Y (Godot) turned to Z up
			GunKit.Part( cap, new CylinderMesh { TopRadius = 7.3f, BottomRadius = 7.1f, Height = 2.8f, RadialSegments = 32 }, navy, new Vector3( 0f, 0f, 1.4f ), upright );
			GunKit.Part( cap, new TorusMesh { InnerRadius = 7.05f, OuterRadius = 7.55f, Rings = 32, RingSegments = 8 }, gold, new Vector3( 0f, 0f, 0.15f ), upright );
			GunKit.Part( cap, new TorusMesh { InnerRadius = 7.2f, OuterRadius = 7.6f, Rings = 32, RingSegments = 8 }, gold, new Vector3( 0f, 0f, 2.75f ), upright );
			// The white top, wider than the band and puffed, a little higher at the front.
			GunKit.Part( cap, new CylinderMesh { TopRadius = 9f, BottomRadius = 7.4f, Height = 1.8f, RadialSegments = 32 }, white, new Vector3( 0.4f, 0f, 3.7f ), upright );
			var top = GunKit.Part( cap, new SphereMesh { Radius = 9f, Height = 18f, RadialSegments = 32, Rings = 12 }, white, new Vector3( 0.4f, 0f, 4.6f ), upright );
			top.Scale = new Vector3( 1f, 0.12f, 1f );
			// The black patent visor out the front, tipped down, with gold oak leaves along it.
			var visor = new Node3D { Name = "Visor", Position = new Vector3( 6.4f, 0f, 0.2f ), Basis = new Basis( Vector3.Left, MathX.Rad( -18f ) ) };
			cap.AddChild( visor );
			var brim = GunKit.Part( visor, new CylinderMesh { TopRadius = 6.6f, BottomRadius = 6.6f, Height = 0.4f, RadialSegments = 24 }, black, new Vector3( 0.2f, 0f, 0f ), upright );
			brim.Scale = new Vector3( 0.55f, 1f, 1f );
			for ( var i = -3; i <= 3; i++ ) if ( i != 0 ) GunKit.Ball( visor, new Vector3( 2.6f - 0.15f * Math.Abs( i ), i * 1.3f, 0.3f ), 0.45f, gold );
			// The chin cord across the front of the band and the gold anchor badge in a wreath.
			GunKit.Rod( cap, new Vector3( 7.25f, 5.5f, 0.9f ), new Vector3( 7.25f, -5.5f, 0.9f ), 0.28f, gold );
			GunKit.Cap( cap, new Vector3( 7.3f, 0f, 2.3f ), new Vector3( 1f, 0f, 0f ), 1.9f, 0.2f, navy );
			for ( var i = 0; i < 9; i++ )
			{
				var a = MathX.Rad( 200f + i * 17.5f );
				GunKit.Ball( cap, new Vector3( 7.5f, MathF.Cos( a ) * 1.9f, 2.6f + MathF.Sin( a ) * 1.9f ), 0.42f, gold );
			}
			Anchor( cap, new Vector3( 7.6f, 0f, 2.5f ), 1f, gold );
		}

		// ---- Epaulettes: gold boards on the shoulders with a fringe hanging off the outer end. ----
		foreach ( var (bone, side) in new[] { ("upper_L", 1f), ("upper_R", -1f) } )
		{
			if ( on( bone, new Vector3( 0f, side * 2.6f, 4.6f ) ) is not { } shoulder ) continue;
			GunKit.Block( shoulder, new Vector3( 0f, 0f, 0f ), new Vector3( 5.4f, 5f, 0.9f ), gold, 0f, 0.3f );
			GunKit.Block( shoulder, new Vector3( 0f, 0f, 0.35f ), new Vector3( 4.2f, 3.8f, 0.6f ), navy, 0f, 0.2f );
			GunKit.Ball( shoulder, new Vector3( 0f, -side * 1.8f, 0.6f ), 0.6f, gold );   // the button by the neck
			for ( var i = 0; i < 7; i++ )
			{
				var x = -2.4f + i * 0.8f;
				GunKit.Rod( shoulder, new Vector3( x, side * 2.5f, 0f ), new Vector3( x, side * 2.9f, -2.6f ), 0.22f, gold, 6 );
			}
		}

		// ---- The coat front: a white shirt V with a navy tie, two rows of gold buttons, a gold aiguillette. ----
		if ( on( "spine", new Vector3( 0f, 0f, 0f ) ) is { } chest )
		{
			const float front = 6.5f;
			GunKit.Block( chest, new Vector3( front - 0.2f, 0f, 11.2f ), new Vector3( 0.8f, 4.4f, 3.4f ), white, 0f, 0.3f );
			GunKit.Block( chest, new Vector3( front - 0.2f, 0f, 9.4f ), new Vector3( 0.8f, 2.4f, 1.6f ), white, 0f, 0.3f );
			GunKit.Block( chest, new Vector3( front + 0.25f, 0f, 10.2f ), new Vector3( 0.4f, 1f, 3.6f ), navy, 0f, 0.15f );
			GunKit.Ball( chest, new Vector3( front + 0.3f, 0f, 12.1f ), 0.7f, navy );
			for ( var row = 0; row < 3; row++ )
				foreach ( var y in new[] { 2.4f, -2.4f } )
					GunKit.Ball( chest, new Vector3( front + 0.1f, y, 7.6f - row * 2.6f ), 0.55f, gold );
			// The aiguillette: gold cord looping from the left shoulder down across the chest and back up.
			GunKit.Pipe( chest, new[] { new Vector3( 1f, 9.5f, 14.5f ), new Vector3( front - 0.6f, 6.8f, 11.5f ), new Vector3( front + 0.2f, 4f, 6.5f ), new Vector3( front, 2.8f, 9.5f ), new Vector3( front - 0.6f, 5.5f, 13.5f ) }, 0.3f, gold );
			// A gold belt buckle low on the coat.
			GunKit.Block( chest, new Vector3( front - 0.3f, 0f, 0.4f ), new Vector3( 0.6f, 2f, 1.5f ), gold, 0f, 0.2f );
		}

		// ---- Gold cuffs round the wrists. ----
		foreach ( var bone in new[] { "hand_L", "hand_R" } )
		{
			if ( on( bone, new Vector3( 0f, 0f, 2.4f ) ) is not { } wrist ) continue;
			GunKit.Part( wrist, new TorusMesh { InnerRadius = 2.2f, OuterRadius = 2.9f, Rings = 20, RingSegments = 8 }, gold, Vector3.Zero, new Basis( Vector3.Right, MathF.PI * 0.5f ) );
		}
	}

	/// <summary> A small upright anchor badge facing ahead (+X) at `at`, `s` inches a unit. </summary>
	static void Anchor( Node3D parent, Vector3 at, float s, Material gold )
	{
		GunKit.Rod( parent, at + new Vector3( 0f, 0f, 1.3f * s ), at + new Vector3( 0f, 0f, -1.3f * s ), 0.16f * s, gold, 6 );
		GunKit.Rod( parent, at + new Vector3( 0f, 0.7f * s, 0.8f * s ), at + new Vector3( 0f, -0.7f * s, 0.8f * s ), 0.13f * s, gold, 6 );
		GunKit.Part( parent, new TorusMesh { InnerRadius = 0.2f * s, OuterRadius = 0.36f * s, Rings = 12, RingSegments = 6 }, gold, at + new Vector3( 0f, 0f, 1.55f * s ), new Basis( Vector3.Forward, MathF.PI * 0.5f ) * new Basis( Vector3.Right, MathF.PI * 0.5f ) );
		foreach ( var side in new[] { 1f, -1f } )
		{
			var prev = at + new Vector3( 0f, 0f, -1.3f * s );
			for ( var k = 1; k <= 3; k++ )
			{
				var a = k / 3f * MathF.PI * 0.5f;
				var p = at + new Vector3( 0f, side * MathF.Sin( a ) * 0.9f * s, (-1.3f + (1f - MathF.Cos( a )) * 0.9f) * s );
				GunKit.Rod( parent, prev, p, 0.13f * s, gold, 6 );
				prev = p;
			}
			GunKit.Ball( parent, prev, 0.2f * s, gold );
		}
	}
}
