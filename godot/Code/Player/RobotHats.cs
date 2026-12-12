using Godot;

/// <summary>
/// Every robot's own hat (user's ask 12/11), its Hat slot (RobotLooks.cs, off until picked): Rocket-Bot an aviator cap with goggles and a
/// rocket fin, Vac-Bot a backwards trucker cap, Trident-Bot a crested Greek helmet, Hook-Bot a pirate tricorn, Eel-Bot a hard hat
/// with a lightning bolt, Chef-Bot a toque, Pinball-Bot a propeller beanie, Kraken-Bot a little octopus. Each has a
/// costume to match, a slot of its own (RobotOutfits.cs); Captain-Bot's cap and uniform are its slots too (PlayerRigCaptain.cs).
/// Built in character inches (X ahead, Y left, Z up) on the bones, on the third person rig and the robot picker's tank
/// alike. Keyed by robot, so every machine draws the same hat on every player.
/// The head is about 6 in round where the hats sit (12.6 in up the head bone), 7.7 in at the ear pods below, and its top
/// is 3.9 in above that: domes are open half spheres from the rim up, wider than the head (whole balls cut back into the
/// head under the rim and showed it through, user's note 12/11).
/// </summary>
public partial class PlayerRig
{
	readonly List<Node> hatAttachments = new();
	string hatFor;
	bool hatOn, costumeOn;

	/// <summary> Puts this robot's hat and costume on as picked (RobotLooks), and takes the last ones off. </summary>
	void SetHat( string robot, bool hat, bool costume )
	{
		if ( (robot == hatFor && hat == hatOn && costume == costumeOn) || skeleton is null ) return;
		hatFor = robot;
		hatOn = hat;
		costumeOn = costume;
		foreach ( var a in hatAttachments ) if ( IsInstanceValid( a ) ) a.QueueFree();
		hatAttachments.Clear();
		Node3D On( string bone, Vector3 offset ) => OnBone( bone, offset, hatAttachments );
		if ( costume ) RobotOutfits.Dress( robot, On );
		if ( hat ) DressHat( robot, On );
	}

	static readonly Basis Upright = new( Vector3.Right, MathF.PI * 0.5f );   // a mesh's Y (Godot) turned to Z up
	static readonly Basis FacingAhead = new( new Vector3( 0f, 0f, 1f ), -MathF.PI * 0.5f );   // a mesh's Y turned to X ahead

	/// <summary> Builds the robot's hat, `on( bone, offset )` giving a node on that bone in character inches. </summary>
	public static void DressHat( string robot, Func<string, Vector3, Node3D> on )
	{
		if ( robot == RobotClass.CaptainBot.Id ) { DressCaptain( on, true, false ); return; }   // the captain's peaked cap (PlayerRigCaptain.cs)
		if ( on( "head", new Vector3( 0.3f, 0f, 12.6f ) ) is not { } headAt ) return;
		var hat = new Node3D { Name = $"Hat {robot}", Basis = new Basis( Vector3.Left, MathX.Rad( 4f ) ) };
		headAt.AddChild( hat );
		if ( robot == RobotClass.RamBot.Id ) Aviator( hat );
		else if ( robot == RobotClass.VacBot.Id ) Trucker( hat );
		else if ( robot == RobotClass.TridentBot.Id ) Galea( hat );
		else if ( robot == RobotClass.HookBot.Id ) Tricorn( hat );
		else if ( robot == RobotClass.EelBot.Id ) HardHat( hat );
		else if ( robot == RobotClass.ChefBot.Id ) Toque( hat );
		else if ( robot == RobotClass.PinballBot.Id ) Beanie( hat );
		else if ( robot == RobotClass.KrakenBot.Id ) Octopus( hat );
	}

	/// <summary> A ball squashed or stretched along each axis. </summary>
	internal static MeshInstance3D Ellipsoid( Node3D parent, Vector3 at, float radius, Vector3 scale, Material material )
	{
		var m = GunKit.Part( parent, new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 32, Rings = 16 }, material, at );
		m.Scale = scale;
		return m;
	}

	/// <summary> An open half sphere standing on `at`, `radius` round and `height` tall. </summary>
	internal static MeshInstance3D Dome( Node3D parent, Vector3 at, float radius, float height, Material material ) =>
		GunKit.Part( parent, new SphereMesh { Radius = radius, Height = height, IsHemisphere = true, RadialSegments = 32, Rings = 12 }, material, at, Upright );

	internal static MeshInstance3D Ring( Node3D parent, Vector3 at, float inner, float outer, Material material, Basis? turn = null ) =>
		GunKit.Part( parent, new TorusMesh { InnerRadius = inner, OuterRadius = outer, Rings = 32, RingSegments = 8 }, material, at, turn ?? Upright );

	internal static MeshInstance3D Slab( Node3D parent, Vector3 at, Vector3 size, Basis turn, Material material ) =>
		GunKit.Part( parent, new BoxMesh { Size = size }, material, at, turn );

	/// <summary> An upright cylinder (Z up) centred on `at`. </summary>
	internal static MeshInstance3D Drum( Node3D parent, Vector3 at, float bottom, float top, float height, Material material, int sides = 32 ) =>
		GunKit.Part( parent, new CylinderMesh { BottomRadius = bottom, TopRadius = top, Height = height, RadialSegments = sides }, material, at, Upright );

	// ---- Rocket-Bot: a leather aviator cap with ear flaps over the ear pods, goggles pushed up and a red rocket fin. ----
	static void Aviator( Node3D hat )
	{
		var leather = GunKit.Paint( new Color( 0.42f, 0.25f, 0.13f ), 0.75f );
		var strap = GunKit.Paint( new Color( 0.22f, 0.13f, 0.07f ), 0.7f );
		var fleece = GunKit.Paint( new Color( 0.92f, 0.86f, 0.74f ), 0.9f );
		var brass = GunKit.Paint( new Color( 0.85f, 0.65f, 0.3f ), 0.3f, 0.85f );
		var lens = GunKit.Paint( new Color( 0.35f, 0.75f, 0.85f ), 0.08f, 0.2f );
		var red = GunKit.Paint( new Color( 0.85f, 0.15f, 0.12f ), 0.45f );
		Dome( hat, Vector3.Zero, 7.2f, 5f, leather );
		Ring( hat, new Vector3( 0f, 0f, 0.1f ), 7f, 7.8f, fleece );   // a fleece rim
		// Ear flaps hanging from the rim outside the ear pods (7.7 in out); the antenna comes through them.
		foreach ( var s in new[] { 1f, -1f } )
		{
			GunKit.Block( hat, new Vector3( -0.4f, s * 8.2f, -3f ), new Vector3( 4.6f, 0.8f, 6.2f ), leather, 0f, 0.4f );
			GunKit.Block( hat, new Vector3( -0.4f, s * 8.65f, -5.6f ), new Vector3( 4.6f, 0.3f, 1.2f ), fleece, 0f, 0.15f );
		}
		// Goggles on the forehead: a strap round the cap, two brass rims with glass, a bridge.
		Ring( hat, new Vector3( 0f, 0f, 2.6f ), 6.1f, 6.6f, strap );
		foreach ( var s in new[] { 1f, -1f } )
		{
			var at = new Vector3( 6.2f, s * 2.2f, 2.8f );
			Ring( hat, at, 1.3f, 2f, brass, FacingAhead );
			Ellipsoid( hat, at + new Vector3( 0.1f, 0f, 0f ), 1.45f, new Vector3( 0.45f, 1f, 1f ), lens );
		}
		GunKit.Rod( hat, new Vector3( 6.6f, 0.6f, 2.8f ), new Vector3( 6.6f, -0.6f, 2.8f ), 0.3f, brass, 6 );
		// The rocket fin standing up off the crown.
		GunKit.Block( hat, new Vector3( -1.8f, 0f, 5.4f ), new Vector3( 5f, 0.5f, 2.4f ), red, 0f, 0.2f );
		GunKit.Block( hat, new Vector3( -3.6f, 0f, 6.4f ), new Vector3( 1.6f, 0.5f, 1.6f ), red, 0f, 0.2f );
	}

	// ---- Vac-Bot: a lime trucker cap worn backwards (user's pick 12/11): bill and badge behind, the snapback strap over
	// the visor. ----
	static void Trucker( Node3D hat )
	{
		var lime = GunKit.Paint( new Color( 0.45f, 0.85f, 0.2f ), 0.6f );
		var white = GunKit.Paint( new Color( 0.93f, 0.93f, 0.9f ), 0.7f );
		var dark = GunKit.Paint( new Color( 0.15f, 0.3f, 0.08f ), 0.6f );
		var purple = GunKit.Paint( new Color( 0.52f, 0.2f, 0.8f ), 0.5f );
		Dome( hat, Vector3.Zero, 7.1f, 4.8f, lime );
		Ring( hat, new Vector3( 0f, 0f, 0.15f ), 6.9f, 7.45f, dark );
		GunKit.Ball( hat, new Vector3( 0f, 0f, 4.8f ), 0.8f, dark );
		// The bill out the back, tipped down a little.
		var bill = new Node3D { Name = "Bill", Position = new Vector3( -6.4f, 0f, 0.4f ), Basis = new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( -12f ) ) };
		hat.AddChild( bill );
		var brim = GunKit.Part( bill, new CylinderMesh { TopRadius = 5.6f, BottomRadius = 5.6f, Height = 0.45f, RadialSegments = 24 }, lime, new Vector3( -1.4f, 0f, 0f ), Upright );
		brim.Scale = new Vector3( 0.6f, 1f, 1f );
		// The white badge (purple swirl, the Vac-Bot's camo purple) at the back, the snapback strap and its gap in front.
		Ellipsoid( hat, new Vector3( -6.15f, 0f, 2.4f ), 1.7f, new Vector3( 0.3f, 1.1f, 0.85f ), white );
		Ring( hat, new Vector3( -6.6f, 0f, 2.4f ), 0.5f, 0.85f, purple, FacingAhead );
		GunKit.Block( hat, new Vector3( 6.9f, 0f, 1f ), new Vector3( 0.5f, 3.6f, 1f ), dark, 0f, 0.2f );
		GunKit.Block( hat, new Vector3( 6.6f, 0f, 2.1f ), new Vector3( 0.4f, 2.2f, 0.9f ), dark, 0f, 0.2f );
	}

	// ---- Trident-Bot: a bronze Greek helmet with cheek guards and a tall red crest, a teal band. ----
	static void Galea( Node3D hat )
	{
		var bronze = GunKit.Paint( new Color( 0.82f, 0.58f, 0.26f ), 0.35f, 0.8f );
		var teal = GunKit.Paint( new Color( 0.12f, 0.6f, 0.58f ), 0.45f );
		var red = GunKit.Paint( new Color( 0.75f, 0.1f, 0.1f ), 0.85f );
		Dome( hat, Vector3.Zero, 7.4f, 5.8f, bronze );
		Ring( hat, new Vector3( 0f, 0f, 0.2f ), 7.2f, 7.9f, teal );
		// Cheek guards outside the ear pods, ahead of the antennas.
		foreach ( var s in new[] { 1f, -1f } )
			GunKit.Block( hat, new Vector3( 3.4f, s * 7.6f, -2.4f ), new Vector3( 3.6f, 0.7f, 5f ), bronze, 0f, 0.3f );
		GunKit.Block( hat, new Vector3( -0.5f, 0f, 5.9f ), new Vector3( 9f, 1.2f, 1.6f ), bronze, 0f, 0.3f );   // the crest's holder
		// The crest: a tall half disc of red bristles front to back, bronze edged.
		GunKit.Part( hat, new CylinderMesh { TopRadius = 7f, BottomRadius = 7f, Height = 1.6f, RadialSegments = 32 }, red, new Vector3( -1f, 0f, 5f ) );
		GunKit.Part( hat, new TorusMesh { InnerRadius = 6.8f, OuterRadius = 7.4f, Rings = 32, RingSegments = 6 }, bronze, new Vector3( -1f, 0f, 5f ) ).Scale = new Vector3( 1f, 0.5f, 1f );
	}

	// ---- Hook-Bot: a pirate tricorn, three sides turned up with gold trim, a corner to the front, an orange feather. ----
	static void Tricorn( Node3D hat )
	{
		var felt = GunKit.Paint( new Color( 0.2f, 0.12f, 0.08f ), 0.8f );
		var gold = GunKit.Paint( new Color( 0.95f, 0.75f, 0.25f ), 0.3f, 0.85f );
		var plume = GunKit.Paint( new Color( 1f, 0.58f, 0.2f ), 0.8f );
		Drum( hat, new Vector3( 0f, 0f, 2.8f ), 7f, 5.8f, 5.6f, felt );
		Ellipsoid( hat, new Vector3( 0f, 0f, 5.6f ), 5.8f, new Vector3( 1f, 1f, 0.3f ), felt );
		// Three brim sides turned up and leaning well out, low enough to show the crown, meeting in corners.
		foreach ( var deg in new[] { 60f, 180f, 300f } )
		{
			var a = MathX.Rad( deg );
			var turn = new Basis( new Vector3( 0f, 0f, 1f ), a ) * new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( 38f ) );
			var centre = new Vector3( MathF.Cos( a ), MathF.Sin( a ), 0f ) * 7.4f + new Vector3( 0f, 0f, 1.5f );
			Slab( hat, centre, new Vector3( 0.6f, 15f, 3.6f ), turn, felt );
			GunKit.Rod( hat, centre + turn * new Vector3( 0.1f, 7.5f, 1.8f ), centre + turn * new Vector3( 0.1f, -7.5f, 1.8f ), 0.34f, gold, 8 );
		}
		GunKit.Ball( hat, new Vector3( 10.2f, 0f, 2.6f ), 0.6f, gold );   // a gold button on the front corner
		var feather = Ellipsoid( hat, new Vector3( -2f, 4.6f, 6.4f ), 3.4f, new Vector3( 1.4f, 0.22f, 0.4f ), plume );
		feather.Rotation = new Vector3( 0f, MathX.Rad( -25f ), MathX.Rad( -20f ) );
	}

	// ---- Eel-Bot: a deep navy hard hat (the Eel-Bot's hide) with a ridge, a wide brim, an electric stripe, a glowing bolt. ----
	static void HardHat( Node3D hat )
	{
		var navy = GunKit.Paint( new Color( 0.08f, 0.15f, 0.32f ), 0.35f );
		var bolt = GunKit.Paint( new Color( 1f, 0.88f, 0.2f ), 0.4f, 0f, 2f );
		var spark = GunKit.Paint( new Color( 0.55f, 0.85f, 1f ), 0.3f, 0f, 1.5f );
		Dome( hat, Vector3.Zero, 7.3f, 5.6f, navy );
		var brim = Drum( hat, new Vector3( 0.8f, 0f, 0.1f ), 9.1f, 8.8f, 0.5f, navy );
		brim.Scale = new Vector3( 1.08f, 1f, 1f );
		Ring( hat, new Vector3( 0f, 0f, 0.7f ), 7.15f, 7.55f, spark );
		GunKit.Block( hat, new Vector3( -0.6f, 0f, 5.6f ), new Vector3( 11f, 1.4f, 1.4f ), navy, 0f, 0.5f );
		// The bolt on the front, a zigzag of three bars.
		Slab( hat, new Vector3( 6.6f, 0.55f, 3.4f ), new Vector3( 0.4f, 0.7f, 2f ), new Basis( Vector3.Right, MathX.Rad( 28f ) ), bolt );
		Slab( hat, new Vector3( 6.85f, 0f, 2.5f ), new Vector3( 0.4f, 1.7f, 0.55f ), Basis.Identity, bolt );
		Slab( hat, new Vector3( 7f, -0.55f, 1.6f ), new Vector3( 0.4f, 0.7f, 2f ), new Basis( Vector3.Right, MathX.Rad( 28f ) ), bolt );
	}

	// ---- Chef-Bot: a tall puffed white toque on a band. ----
	static void Toque( Node3D hat )
	{
		var white = GunKit.Paint( new Color( 0.96f, 0.96f, 0.94f ), 0.8f );
		var orange = GunKit.Paint( new Color( 1f, 0.62f, 0.15f ), 0.6f );
		Drum( hat, new Vector3( 0f, 0f, 2f ), 7f, 7.2f, 4.4f, white );
		Ring( hat, new Vector3( 0f, 0f, 0.2f ), 6.9f, 7.5f, orange );
		for ( var i = 0; i < 6; i++ )
		{
			var a = i / 6f * MathF.Tau;
			Ellipsoid( hat, new Vector3( MathF.Cos( a ) * 4.5f, MathF.Sin( a ) * 4.5f, 7.8f ), 4f, new Vector3( 1f, 1f, 1.05f ), white );
		}
		Ellipsoid( hat, new Vector3( 0f, 0f, 9f ), 4.8f, Vector3.One, white );
	}

	// ---- Pinball-Bot: a pink propeller beanie with a yellow and a cyan stripe and a little visor; the propeller spins. ----
	static void Beanie( Node3D hat )
	{
		var pink = GunKit.Paint( new Color( 1f, 0.35f, 0.85f ), 0.6f );
		var yellow = GunKit.Paint( new Color( 1f, 0.85f, 0.2f ), 0.45f );
		var cyan = GunKit.Paint( new Color( 0.25f, 0.85f, 1f ), 0.45f );
		Dome( hat, Vector3.Zero, 7f, 5f, pink );
		Ring( hat, new Vector3( 0f, 0f, 0.2f ), 6.85f, 7.4f, yellow );
		Ring( hat, new Vector3( 0f, 0f, 3.2f ), 5.25f, 5.75f, cyan );
		var visor = new Node3D { Name = "Visor", Position = new Vector3( 6f, 0f, 0.3f ), Basis = new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( 12f ) ) };
		hat.AddChild( visor );
		var brim = GunKit.Part( visor, new CylinderMesh { TopRadius = 4.6f, BottomRadius = 4.6f, Height = 0.4f, RadialSegments = 24 }, yellow, new Vector3( 1f, 0f, 0f ), Upright );
		brim.Scale = new Vector3( 0.55f, 1f, 1f );
		GunKit.Rod( hat, new Vector3( 0f, 0f, 4.6f ), new Vector3( 0f, 0f, 6.6f ), 0.35f, yellow, 8 );
		var spin = new HatSpinner { Name = "Propeller", Position = new Vector3( 0f, 0f, 6.7f ) };
		hat.AddChild( spin );
		GunKit.Ball( spin, Vector3.Zero, 0.7f, yellow );
		foreach ( var (s, paint) in new[] { (1f, cyan), (-1f, yellow) } )
			Slab( spin, new Vector3( s * 2.9f, 0f, 0f ), new Vector3( 4.8f, 1.3f, 0.2f ), new Basis( Vector3.Right, MathX.Rad( s * 18f ) ), paint );
	}

	// ---- Kraken-Bot: a little maroon octopus sat on the head: its webbed skirt over the crown, eight tentacles draped down
	// the sides and back (off the visor and clear of the ear antennas), big round eyes. ----
	static void Octopus( Node3D hat )
	{
		var hide = GunKit.Paint( new Color( 0.62f, 0.16f, 0.24f ), 0.5f );
		var pale = GunKit.Paint( new Color( 0.95f, 0.8f, 0.75f ), 0.6f );
		var white = GunKit.Paint( new Color( 0.97f, 0.97f, 0.95f ), 0.3f );
		var black = GunKit.Paint( new Color( 0.03f, 0.03f, 0.04f ), 0.15f, 0.3f );
		Dome( hat, Vector3.Zero, 7f, 4.8f, hide );
		Ring( hat, new Vector3( 0f, 0f, 0.15f ), 6.8f, 7.4f, hide );
		Ellipsoid( hat, new Vector3( -0.8f, 0f, 6.6f ), 5f, new Vector3( 1f, 1f, 1.15f ), hide );
		foreach ( var s in new[] { 1f, -1f } )
		{
			GunKit.Ball( hat, new Vector3( 3.6f, s * 1.9f, 5.8f ), 1.5f, white );
			GunKit.Ball( hat, new Vector3( 4.8f, s * 1.9f, 5.7f ), 0.7f, black );
			GunKit.Ball( hat, new Vector3( 5.3f, s * 1.75f, 6f ), 0.22f, white );   // a glint
		}
		foreach ( var deg in new[] { 55f, 125f, 160f, 200f, 235f, 305f } )   // 6 arms: 4 at the sides (user's ask), 2 behind (two fewer, user's ask 12/12)
		{
			var a = MathX.Rad( deg );
			var d = new Vector3( MathF.Cos( a ), MathF.Sin( a ), 0f );
			var up = new Vector3( 0f, 0f, 1f );
			var points = new[] { d * 4.6f + up * 4.2f, d * 7f + up * 1.2f, d * 7.8f - up * 2.4f, d * 8.6f - up * 5.4f, d * 9.5f - up * 4.8f };
			GunKit.Pipe( hat, points, 0.9f, hide );
			GunKit.Ball( hat, points[4], 0.9f, hide );
			for ( var k = 1; k <= 3; k++ ) GunKit.Ball( hat, points[k] - d * 0.6f, 0.35f, pale );   // suckers on the underside
		}
	}
}

/// <summary> Spins a hat's propeller: a steady turn, faster as its robot moves. </summary>
public partial class HatSpinner : Node3D
{
	CharacterBody3D body;

	public override void _Ready()
	{
		PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		for ( var n = GetParent(); n is not null; n = n.GetParent() )
			if ( n is CharacterBody3D c ) { body = c; break; }
	}

	public override void _Process( double delta )
	{
		var speed = 6f + (body is not null && IsInstanceValid( body ) ? body.Velocity.Length() * 3f : 0f);
		RotateObjectLocal( new Vector3( 0f, 0f, 1f ), MathF.Min( speed, 30f ) * (float)delta );
	}
}
