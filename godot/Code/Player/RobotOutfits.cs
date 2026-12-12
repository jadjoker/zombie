using Godot;

/// <summary>
/// Outfits to match the hats (user's ask 12/11), like Captain-Bot's uniform: Rocket-Bot a leather flight jacket (fleece
/// collar, a white scarf streaming back, zip, patches), Hook-Bot a pirate (a crimson coat, a white jabot, a baldric, a wide
/// belt, an orange sash, big cuffs), Trident-Bot a Greek hoplite (a bronze cuirass, a red cape, a skirt of leather strips,
/// leather bracers), Vac-Bot a flannel work vest, Eel-Bot a hi-vis vest and tool belt, Chef-Bot an apron and neckerchief,
/// Pinball-Bot suspenders and a bow tie, Kraken-Bot a yellow rain slicker. No boots or greaves: every robot keeps its own
/// feet (user's ask 12/11). Each is the Costume slot of the robot's look (RobotLooks.cs), worn or not on its own. Their paints carry the rest (PlayerRig.Paint "Rocket", "Hook",
/// "Trident"). Character inches (X ahead, Y left, Z up) from each bone's rest spot. The body, measured: the chest front is
/// 6.8 in ahead of the spine bone, the waist 5.2 in round, the hips 8, the backpack out to 10 behind, the shins about 4.8
/// and the forearms 3.
/// </summary>
public static class RobotOutfits
{
	public static void Dress( string robot, Func<string, Vector3, Node3D> on )
	{
		if ( robot == RobotClass.RamBot.Id ) Aviator( on );
		else if ( robot == RobotClass.HookBot.Id ) Pirate( on );
		else if ( robot == RobotClass.TridentBot.Id ) Hoplite( on );
		else if ( robot == RobotClass.VacBot.Id ) WorkVest( on );
		else if ( robot == RobotClass.EelBot.Id ) HiVis( on );
		else if ( robot == RobotClass.ChefBot.Id ) Apron( on );
		else if ( robot == RobotClass.PinballBot.Id ) Suspenders( on );
		else if ( robot == RobotClass.KrakenBot.Id ) Slicker( on );
		else if ( robot == RobotClass.CaptainBot.Id ) PlayerRig.DressCaptain( on, false, true );
	}

	// The torso, measured off the model (12/11, user's asks: a round tube stuck out at the waist and sank into the chest's
	// sides; an ellipse still let the chest's square corners and knobs poke through).
	/// <summary> The robot's torso measured round the spine bone (survivor.fbx, spine and pelvis vertices, the backpack left out): inches out at every 15 degrees from straight ahead (0) round to straight back (180), a row an inch up from -2 to 18, each the most of its rows either side so cloth drapes over the bumps. </summary>
	static readonly float[,] Torso =
	{
		{ 6.0f, 6.1f, 6.5f, 7.2f, 7.4f, 7.4f, 7.0f, 7.1f, 7.1f, 6.8f, 6.0f, 4.4f, 4.9f },   // -2
		{ 6.0f, 6.1f, 6.5f, 7.2f, 7.4f, 7.4f, 7.0f, 7.1f, 7.1f, 6.8f, 6.0f, 4.4f, 4.9f },   // -1
		{ 6.0f, 6.0f, 6.3f, 7.0f, 7.2f, 7.2f, 6.9f, 7.0f, 7.0f, 6.7f, 5.9f, 4.3f, 4.7f },   // 0
		{ 4.7f, 4.8f, 5.2f, 5.4f, 5.5f, 5.5f, 5.3f, 5.3f, 5.3f, 5.2f, 4.5f, 4.3f, 4.1f },   // 1
		{ 5.5f, 5.8f, 5.8f, 6.2f, 6.3f, 6.3f, 6.0f, 6.1f, 6.1f, 5.7f, 5.0f, 4.6f, 4.3f },   // 2
		{ 5.6f, 6.1f, 6.2f, 6.2f, 6.3f, 6.3f, 6.0f, 6.1f, 6.1f, 6.3f, 6.3f, 5.4f, 5.1f },   // 3
		{ 5.7f, 6.1f, 6.9f, 7.3f, 7.4f, 8.2f, 8.2f, 7.0f, 6.9f, 6.8f, 6.8f, 5.4f, 5.1f },   // 4
		{ 6.0f, 6.1f, 6.9f, 7.4f, 7.4f, 8.2f, 8.2f, 7.0f, 6.9f, 6.8f, 6.8f, 5.4f, 5.1f },   // 5
		{ 6.6f, 7.2f, 8.5f, 8.5f, 7.4f, 8.2f, 8.2f, 7.0f, 6.9f, 6.8f, 6.8f, 5.4f, 5.1f },   // 6
		{ 6.6f, 7.3f, 8.6f, 8.6f, 8.5f, 8.7f, 8.7f, 7.9f, 7.8f, 6.9f, 6.8f, 5.2f, 4.7f },   // 7
		{ 6.6f, 7.3f, 8.6f, 8.6f, 8.5f, 8.7f, 8.7f, 7.9f, 7.8f, 7.3f, 6.8f, 5.2f, 5.0f },   // 8
		{ 6.8f, 7.3f, 8.6f, 8.6f, 8.5f, 8.7f, 8.7f, 7.9f, 7.8f, 7.3f, 6.3f, 5.2f, 5.0f },   // 9
		{ 6.9f, 7.3f, 8.6f, 8.6f, 8.5f, 8.7f, 8.7f, 8.5f, 8.4f, 7.8f, 6.8f, 5.2f, 5.1f },   // 10
		{ 6.9f, 7.2f, 8.5f, 8.8f, 8.9f, 8.9f, 8.6f, 8.5f, 8.4f, 7.8f, 6.8f, 5.2f, 5.1f },   // 11
		{ 6.9f, 7.0f, 7.6f, 8.8f, 8.9f, 8.9f, 8.6f, 8.5f, 8.4f, 7.8f, 6.8f, 5.4f, 5.1f },   // 12
		{ 6.9f, 7.0f, 7.6f, 8.8f, 8.9f, 8.9f, 8.6f, 8.5f, 8.4f, 7.8f, 6.8f, 5.4f, 5.1f },   // 13
		{ 6.8f, 7.0f, 7.6f, 8.8f, 8.9f, 8.9f, 8.6f, 8.5f, 8.4f, 7.1f, 6.8f, 5.4f, 5.1f },   // 14
		{ 5.9f, 6.4f, 7.2f, 8.1f, 8.6f, 8.6f, 8.4f, 8.4f, 8.2f, 7.1f, 6.3f, 5.4f, 5.1f },   // 15
		{ 5.7f, 5.7f, 7.0f, 8.1f, 8.6f, 8.6f, 8.4f, 8.4f, 8.2f, 7.1f, 4.7f, 4.2f, 4.1f },   // 16
		{ 4.7f, 5.2f, 5.7f, 6.7f, 7.3f, 7.3f, 7.2f, 7.2f, 7.0f, 5.8f, 4.7f, 4.2f, 4.1f },   // 17
		{ 4.7f, 5.2f, 5.7f, 6.7f, 7.2f, 7.2f, 5.8f, 5.8f, 5.8f, 5.4f, 4.7f, 4.2f, 3.9f },   // 18
	};
	const float TorsoLow = -2f, TorsoStep = 15f, ProfileBack = 5f, ShellGrow = 0.45f;

	/// <summary> The torso's reach `degrees` round from straight ahead (either side) at height `z`, from `Torso`. </summary>
	static float Reach( float z, float degrees )
	{
		var rows = Torso.GetLength( 0 );
		var cols = Torso.GetLength( 1 );
		var fz = MathX.Clamp( z - TorsoLow, 0f, rows - 1.001f );
		var fa = MathX.Clamp( MathF.Abs( degrees ) / TorsoStep, 0f, cols - 1.001f );
		int r = (int)fz, c = (int)fa;
		float u = fz - r, v = fa - c;
		var low = MathX.Lerp( Torso[r, c], Torso[r, c + 1], v );
		var high = MathX.Lerp( Torso[r + 1, c], Torso[r + 1, c + 1], v );
		return MathX.Lerp( low, high, u );
	}

	/// <summary> The cloth at height `z`, `degrees` round from straight ahead (left positive), `off` past the shell. </summary>
	static Vector3 Round( float z, float degrees, float off = 0f )
	{
		var a = MathX.Rad( degrees );
		var r = Reach( z, degrees ) + ShellGrow + off;
		return new Vector3( MathF.Cos( a ) * r, MathF.Sin( a ) * r, z );
	}

	/// <summary> How far ahead of the spine bone the cloth's face is at height `z` and `y` to the side (character inches), `off` past the shell. </summary>
	static float Face( float z, float off = 0f, float y = 0f )
	{
		var ahead = Reach( z, 0f ) + ShellGrow + off;
		for ( var i = 0; i < 4; i++ )
		{
			var r = Reach( z, MathX.Deg( MathF.Atan2( MathF.Abs( y ), ahead ) ) ) + ShellGrow + off;
			ahead = MathF.Sqrt( MathF.Max( 0.01f, r * r - y * y ) );
		}
		return ahead;
	}

	/// <summary> The cloth's side at height `z`, `off` past the shell. </summary>
	static float Side( float z, float off = 0f ) => Reach( z, 90f ) + ShellGrow + off;

	/// <summary>
	/// Cloth wrapped round the torso from `low` to `high` inches up the spine bone, following its measured shape `off` past
	/// it: all the way round, or only the front `arc` degrees either side (a bib). Character inches on the spine bone.
	/// </summary>
	static MeshInstance3D Shell( Node3D spine, float low, float high, Material material, float off = 0f, float arc = 180f, string name = "Shell", float open = 0f )
	{
		var st = new SurfaceTool();
		st.Begin( Mesh.PrimitiveType.Triangles );
		var rings = Math.Max( 2, (int)MathF.Ceiling( (high - low) / 0.8f ) + 1 );
		var full = arc >= 180f && open <= 0f;
		var seg = full || open > 0f ? 40 : Math.Max( 6, (int)(arc / 6f) );
		Vector3 At( int r, int k, out Vector3 normal )
		{
			var z = MathX.Lerp( low, high, r / (float)(rings - 1) );
			// `open`: everything but the front `open` degrees either side (a coat worn open).
			var a = full ? k / (float)seg * MathF.Tau : open > 0f ? MathX.Rad( MathX.Lerp( open, 360f - open, k / (float)seg ) ) : MathX.Rad( MathX.Lerp( -arc, arc, k / (float)seg ) );
			var deg = MathX.Deg( a );
			if ( deg > 180f ) deg -= 360f;
			// Normal from the surface's slope round and up.
			var round = Round( z, deg + 2f, off ) - Round( z, deg - 2f, off );
			var up = Round( z + 0.4f, deg, off ) - Round( z - 0.4f, deg, off );
			var at = Round( z, deg, off );
			normal = round.Cross( up ).Normalized();
			if ( normal.Dot( new Vector3( at.X, at.Y, 0f ) ) < 0f ) normal = -normal;
			return at;
		}
		for ( var r = 0; r < rings - 1; r++ )
			for ( var k = 0; k < seg; k++ )
			{
				var p00 = At( r, k, out var n00 ); var p01 = At( r, k + 1, out var n01 );
				var p10 = At( r + 1, k, out var n10 ); var p11 = At( r + 1, k + 1, out var n11 );
				void V( Vector3 p, Vector3 n ) { st.SetNormal( n ); st.AddVertex( p ); }
				V( p00, n00 ); V( p10, n10 ); V( p11, n11 );
				V( p00, n00 ); V( p11, n11 ); V( p01, n01 );
			}
		var m = new MeshInstance3D { Name = name, Mesh = st.Commit(), MaterialOverride = TwoSided( material ) };
		spine.AddChild( m );
		return m;
	}

	static Material TwoSided( Material m )
	{
		if ( m is not StandardMaterial3D s ) return m;
		var copy = (StandardMaterial3D)s.Duplicate();
		copy.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
		return copy;
	}

	/// <summary> A band of trim round the shell, `height` tall, centred `z` up. </summary>
	static void Band( Node3D spine, float z, float height, Material material, float off = 0.12f ) => Shell( spine, z - height * 0.5f, z + height * 0.5f, material, off, 180f, "Band" );

	/// <summary> A strap from the chest's face at `zFront`, `y` out, over the shoulder and down the back, `off` past the shell. </summary>
	static void Strap( Node3D spine, float y, float zFront, float radius, Material material, float off = 0f )
	{
		GunKit.Pipe( spine, new[] {
			new Vector3( Face( zFront, off + radius, y ), y, zFront ), new Vector3( Face( 16f, off + radius, y * 1.05f ), y * 1.05f, 16.6f ),
			new Vector3( 2f, y * 1.1f, 19.4f ), new Vector3( -4f, y * 1.1f, 19f ), new Vector3( -9.6f, y, 15f ) }, radius, material );
	}

	/// <summary> A flat thing on the cloth's face at height `z`, `y` across, standing `off` off it, tilted to the chest. </summary>
	static MeshInstance3D OnFace( Node3D spine, float y, float z, Vector3 size, Material material, float off = 0f )
	{
		var lean = MathF.Atan2( Face( z + 1f, 0f, y ) - Face( z - 1f, 0f, y ), 2f );
		return GunKit.Block( spine, new Vector3( Face( z, off + size.X * 0.5f, y ), y, z ), size, material, MathX.Deg( lean ), MathF.Min( 0.15f, size.X * 0.4f ) );
	}

	// ---- Vac-Bot: a red flannel work vest. ----
	static void WorkVest( Func<string, Vector3, Node3D> on )
	{
		var flannel = GunKit.Paint( new Color( 0.66f, 0.12f, 0.1f ), 0.95f );
		var check = GunKit.Paint( new Color( 0.12f, 0.08f, 0.08f ), 0.95f );
		var denim = GunKit.Paint( new Color( 0.22f, 0.34f, 0.55f ), 0.9f );
		var leather = GunKit.Paint( new Color( 0.42f, 0.27f, 0.13f ), 0.75f );
		var steel = GunKit.Paint( new Color( 0.7f, 0.72f, 0.75f ), 0.35f, 0.8f );
		var yellow = GunKit.Paint( new Color( 0.98f, 0.78f, 0.15f ), 0.5f );
		if ( on( "spine", Vector3.Zero ) is not { } spine ) return;
		spine.Name = "Outfit vacbot";
		Shell( spine, 1.5f, 16f, flannel );
		// The plaid: dark bands round the vest and dark stripes down the front.
		foreach ( var z in new[] { 4.5f, 9f, 13.5f } ) Band( spine, z, 0.9f, check );
		foreach ( var y in new[] { 3.2f, -3.2f } )
			for ( var z = 2f; z < 15.5f; z += 1.5f ) OnFace( spine, y, z, new Vector3( 0.12f, 0.7f, 1.6f ), check );
		// The open front, snap buttons, two chest pockets with flaps.
		for ( var z = 2f; z < 15.5f; z += 1.5f ) OnFace( spine, 0f, z, new Vector3( 0.15f, 2.2f, 1.6f ), denim );
		foreach ( var y in new[] { 1.4f, -1.4f } )
			foreach ( var z in new[] { 4f, 7.5f, 11f } ) GunKit.Ball( spine, new Vector3( Face( z, 0.25f, y ), y, z ), 0.35f, steel );
		foreach ( var y in new[] { 4.4f, -4.4f } )
		{
			OnFace( spine, y, 11f, new Vector3( 0.3f, 2.6f, 2.6f ), flannel, 0.05f );
			OnFace( spine, y, 12.4f, new Vector3( 0.3f, 2.8f, 0.8f ), check, 0.3f );
		}
		// A work belt with a tape measure on the hip.
		Belt( spine, 0.6f, leather, steel );
		GunKit.Block( spine, new Vector3( 1.5f, -6.6f, -1.4f ), new Vector3( 2.4f, 1.2f, 2.4f ), yellow, 0f, 0.4f );
		GunKit.Cap( spine, new Vector3( 1.5f, -7.25f, -1.4f ), new Vector3( 0f, -1f, 0f ), 0.8f, 0.15f, check );
	}

	// ---- Eel-Bot: a hi-vis vest with silver stripes and a tool belt. ----
	static void HiVis( Func<string, Vector3, Node3D> on )
	{
		var orange = GunKit.Paint( new Color( 1f, 0.45f, 0.08f ), 0.6f, 0f, 0.25f );
		var silver = GunKit.Paint( new Color( 0.88f, 0.9f, 0.92f ), 0.15f, 0.9f );
		var leather = GunKit.Paint( new Color( 0.36f, 0.22f, 0.1f ), 0.75f );
		var steel = GunKit.Paint( new Color( 0.7f, 0.72f, 0.75f ), 0.35f, 0.8f );
		var red = GunKit.Paint( new Color( 0.8f, 0.14f, 0.12f ), 0.5f );
		if ( on( "spine", Vector3.Zero ) is not { } spine ) return;
		spine.Name = "Outfit eelbot";
		Shell( spine, 2f, 15.5f, orange );
		foreach ( var y in new[] { 4.2f, -4.2f } ) Strap( spine, y, 14.5f, 0.9f, orange );
		// Two silver bands round the body and silver stripes up over the shoulders.
		foreach ( var z in new[] { 5f, 9f } ) Band( spine, z, 1f, silver );
		foreach ( var y in new[] { 4.2f, -4.2f } ) Strap( spine, y, 14.5f, 0.45f, silver, 0.55f );
		// The zip and a name badge.
		for ( var z = 2.4f; z < 15f; z += 1.2f ) OnFace( spine, 0f, z, new Vector3( 0.12f, 0.4f, 1.25f ), steel );
		OnFace( spine, 3.8f, 12f, new Vector3( 0.2f, 2.2f, 1.2f ), silver );
		// The tool belt: pouches on both hips, a hammer and a red screwdriver.
		Belt( spine, 0.8f, leather, steel );
		foreach ( var s in new[] { 1f, -1f } )
		{
			GunKit.Block( spine, new Vector3( 3.2f, s * 6.4f, -3.2f ), new Vector3( 3f, 1.6f, 3.4f ), leather, 0f, 0.4f );
			GunKit.Block( spine, new Vector3( 3.2f, s * 6.8f, -1.8f ), new Vector3( 3.2f, 1.2f, 0.8f ), leather, 0f, 0.3f );
		}
		GunKit.Rod( spine, new Vector3( 1.2f, 7.2f, -0.6f ), new Vector3( 1.2f, 7.5f, -7f ), 0.35f, leather, 8 );
		GunKit.Block( spine, new Vector3( 1.2f, 7.4f, -0.4f ), new Vector3( 3.2f, 0.8f, 0.9f ), steel, 0f, 0.2f );
		GunKit.Rod( spine, new Vector3( 5f, -7.2f, -1.2f ), new Vector3( 5f, -7.4f, -4.4f ), 0.4f, red, 8 );
		GunKit.Rod( spine, new Vector3( 5f, -7.4f, -4.4f ), new Vector3( 5f, -7.5f, -6.4f ), 0.12f, steel, 6 );
	}

	// ---- Chef-Bot: a white apron and a red neckerchief. ----
	static void Apron( Func<string, Vector3, Node3D> on )
	{
		var white = GunKit.Paint( new Color( 0.96f, 0.95f, 0.92f ), 0.85f );
		var red = GunKit.Paint( new Color( 0.82f, 0.14f, 0.16f ), 0.75f );
		var wood = GunKit.Paint( new Color( 0.6f, 0.4f, 0.2f ), 0.7f );
		if ( on( "spine", Vector3.Zero ) is not { } spine ) return;
		spine.Name = "Outfit chefbot";
		// The bib over the chest, following it; its neck strap round the back of the neck; the ties round the waist knotted behind.
		Shell( spine, 1f, 14f, white, 0f, 38f, "Bib" );
		foreach ( var s in new[] { 1f, -1f } )
			GunKit.Pipe( spine, new[] { new Vector3( Face( 13.6f, 0.3f, s * 3.6f ), s * 3.6f, 13.6f ), new Vector3( Face( 16f, 0.4f, s * 4.4f ), s * 4.4f, 16.6f ), new Vector3( 1f, s * 4.2f, 19.6f ), new Vector3( -2f, s * 2.4f, 20f ), new Vector3( -3f, 0f, 20f ) }, 0.4f, white );
		Band( spine, 1.6f, 1.2f, white, 0.1f );
		GunKit.Ball( spine, new Vector3( -ProfileBack - ShellGrow - 4.8f, 0f, 1.6f ), 0.9f, white );   // the bow, on the backpack's foot
		foreach ( var s in new[] { 1f, -1f } ) GunKit.Pipe( spine, new[] { new Vector3( -10.2f, 0f, 1.6f ), new Vector3( -10.8f, s * 1.8f, -0.8f ), new Vector3( -10.6f, s * 2.4f, -3.6f ) }, 0.35f, white );
		// A pocket on the bib with a wooden spoon in it.
		OnFace( spine, 0f, 6.5f, new Vector3( 0.25f, 4f, 2.6f ), white, 0.1f );
		GunKit.Rod( spine, new Vector3( Face( 6f, 0.4f, 1.2f ), 1.2f, 6f ), new Vector3( Face( 11f, 0.6f, 1.6f ), 1.6f, 11f ), 0.25f, wood, 6 );
		PlayerRig.Ellipsoid( spine, new Vector3( Face( 11.6f, 0.7f, 1.65f ), 1.65f, 11.6f ), 0.9f, new Vector3( 0.5f, 0.8f, 1.2f ), wood );
		// The red neckerchief, knotted at the throat with its two points out to one side.
		GunKit.Part( spine, new TorusMesh { InnerRadius = 4.4f, OuterRadius = 5.5f, Rings = 28, RingSegments = 8 }, red, new Vector3( 0.2f, 0f, 17.6f ), Upright ).Scale = new Vector3( 1f, 1.3f, 1.05f );
		GunKit.Ball( spine, new Vector3( 5.2f, -1f, 16.8f ), 1.1f, red );
		GunKit.Pipe( spine, new[] { new Vector3( 5.4f, -1.2f, 16.6f ), new Vector3( Face( 15f, 0.8f, -2.4f ), -2.4f, 15f ), new Vector3( Face( 13.4f, 0.9f, -2.6f ), -2.6f, 13.4f ) }, 0.6f, red );
		GunKit.Pipe( spine, new[] { new Vector3( 5.4f, -1.4f, 16.8f ), new Vector3( Face( 15.8f, 0.8f, -3.2f ), -3.2f, 15.8f ), new Vector3( Face( 14.6f, 0.9f, -4f ), -4f, 14.6f ) }, 0.5f, red );
		// The apron skirt from the waist down over the thighs, a panel in front and narrower ones at the sides.
		if ( on( "pelvis", Vector3.Zero ) is { } hips )
		{
			PlayerRig.Slab( hips, new Vector3( 7.6f, 0f, -3.4f ), new Vector3( 0.35f, 9.4f, 11f ), new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( -6f ) ), white );
			foreach ( var s in new[] { 1f, -1f } )
				PlayerRig.Slab( hips, new Vector3( 5.6f, s * 5.6f, -3f ), new Vector3( 0.35f, 4f, 10f ), new Basis( new Vector3( 0f, 0f, 1f ), s * MathX.Rad( 42f ) ) * new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( -6f ) ), white );
			GunKit.Block( hips, new Vector3( 8.1f, 0f, -8.6f ), new Vector3( 0.3f, 9.4f, 0.6f ), red, -6f, 0.1f );   // a red hem
		}
	}

	// ---- Pinball-Bot: suspenders and a bow tie, arcade colours. ----
	static void Suspenders( Func<string, Vector3, Node3D> on )
	{
		var red = GunKit.Paint( new Color( 0.88f, 0.12f, 0.2f ), 0.6f );
		var gold = GunKit.Paint( new Color( 0.98f, 0.78f, 0.2f ), 0.3f, 0.85f );
		var pink = GunKit.Paint( new Color( 1f, 0.3f, 0.85f ), 0.5f );
		var black = GunKit.Paint( new Color( 0.06f, 0.06f, 0.07f ), 0.5f );
		if ( on( "spine", Vector3.Zero ) is not { } spine ) return;
		spine.Name = "Outfit pinballbot";
		// Two red straps from the trouser band up the chest's face, over the shoulders, crossing in an X on the back.
		foreach ( var s in new[] { 1f, -1f } )
		{
			var front = new List<Vector3>();
			for ( var z = 0.6f; z <= 15f; z += 2f ) front.Add( new Vector3( Face( z, 0.1f, s * 3.4f ), s * 3.4f, z ) );
			front.AddRange( new[] { new Vector3( Face( 16f, 0.5f, s * 4f ), s * 4f, 16.8f ), new Vector3( 2f, s * 4.6f, 19.6f ), new Vector3( -4f, s * 4.6f, 19.2f ), new Vector3( -9.4f, s * 2.6f, 15f ), new Vector3( -10.4f, -s * 1.6f, 8f ), new Vector3( -9.6f, -s * 3.4f, 1f ) } );
			GunKit.Pipe( spine, front.ToArray(), 0.55f, red );
			// Gold clips where they meet the band, front and back.
			OnFace( spine, s * 3.4f, 1.6f, new Vector3( 0.4f, 1.6f, 1.2f ), gold, 0.5f );
			GunKit.Block( spine, new Vector3( -9.8f, -s * 3.4f, 1.8f ), new Vector3( 0.4f, 1.6f, 1.2f ), gold, -8f, 0.15f );
		}
		GunKit.Ball( spine, new Vector3( -10.4f, 0f, 8.6f ), 0.7f, gold );   // where the X crosses
		Belt( spine, 0.6f, black, gold );
		// A pink bow tie with a gold knot, at the collar.
		foreach ( var s in new[] { 1f, -1f } )
			GunKit.Part( spine, new CylinderMesh { BottomRadius = 0.2f, TopRadius = 1.4f, Height = 2.4f, RadialSegments = 12 }, pink, new Vector3( Face( 16f, 0.6f, s * 1.3f ), s * 1.3f, 16.2f ), new Basis( new Vector3( 1f, 0f, 0f ), s * MathF.PI * 0.5f ) ).Scale = new Vector3( 1f, 1f, 0.6f );
		GunKit.Ball( spine, new Vector3( Face( 16f, 0.9f ), 0f, 16.2f ), 0.75f, gold );
		// A row of arcade token buttons down the front.
		foreach ( var z in new[] { 12f, 8.8f, 5.6f } ) GunKit.Cap( spine, new Vector3( Face( z, 0.05f ), 0f, z ), new Vector3( 1f, 0f, 0f ), 0.6f, 0.2f, gold );
	}

	// ---- Kraken-Bot: a yellow fisherman's rain slicker. ----
	static void Slicker( Func<string, Vector3, Node3D> on )
	{
		var yellow = GunKit.Paint( new Color( 1f, 0.82f, 0.12f ), 0.35f );
		var dark = GunKit.Paint( new Color( 0.62f, 0.46f, 0.06f ), 0.4f );
		var black = GunKit.Paint( new Color( 0.06f, 0.06f, 0.07f ), 0.4f );
		if ( on( "spine", Vector3.Zero ) is not { } spine ) return;
		spine.Name = "Outfit krakenbot";
		Shell( spine, -1f, 16.5f, yellow, 0.15f );
		// A high collar turned up round the neck.
		GunKit.Part( spine, new CylinderMesh { BottomRadius = 5.6f, TopRadius = 6.3f, Height = 3f, RadialSegments = 28, CapTop = false, CapBottom = false }, yellow, new Vector3( 0.2f, 0f, 17.8f ), Upright ).Scale = new Vector3( 1f, 1f, 1.1f );
		// The storm flap down the front with black toggles, two big patch pockets low down.
		for ( var z = -0.4f; z < 16f; z += 1.4f ) OnFace( spine, -0.6f, z, new Vector3( 0.3f, 2f, 1.5f ), yellow, 0.15f );
		foreach ( var z in new[] { 13f, 9.4f, 5.8f, 2.2f } )
			GunKit.Rod( spine, new Vector3( Face( z, 0.65f, -1.6f ), -1.6f, z ), new Vector3( Face( z, 0.65f, 0.4f ), 0.4f, z ), 0.32f, black, 6 );
		foreach ( var s in new[] { 1f, -1f } )
		{
			OnFace( spine, s * 4f, 2f, new Vector3( 0.3f, 3.2f, 3.4f ), yellow, 0.15f );
			OnFace( spine, s * 4f, 3.8f, new Vector3( 0.3f, 3.4f, 0.9f ), dark, 0.4f );
		}
		// The coat's skirt flaring over the hips, in panels so the legs swing through.
		if ( on( "pelvis", Vector3.Zero ) is { } hips )
			for ( var i = 0; i < 12; i++ )
			{
				var a = (i + 0.5f) / 12f * MathF.Tau;
				var d = new Vector3( MathF.Cos( a ) * 7f, MathF.Sin( a ) * 8.4f, 0f );
				var turn = new Basis( new Vector3( 0f, 0f, 1f ), MathF.Atan2( d.Y, d.X ) ) * new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( 5f ) );
				PlayerRig.Slab( hips, d + new Vector3( 0f, 0f, -2.2f ), new Vector3( 0.4f, 4.6f, 7f ), turn, yellow );
			}
		// Wide yellow cuffs.
		foreach ( var bone in new[] { "hand_L", "hand_R" } )
			if ( on( bone, new Vector3( 0f, 0f, 3.6f ) ) is { } wrist )
			{
				HatlessRig.Drum( wrist, Vector3.Zero, 3.1f, 3.6f, 3.4f, yellow );
				GunKit.Part( wrist, new TorusMesh { InnerRadius = 3.4f, OuterRadius = 3.9f, Rings = 24, RingSegments = 8 }, dark, new Vector3( 0f, 0f, -1.6f ), Upright );
			}
	}

	static readonly Basis Upright = new( Vector3.Right, MathF.PI * 0.5f );

	/// <summary> A belt round the waist (the spine bone's rest spot), `drop` inches down. </summary>
	static void Belt( Node3D spine, float drop, Material leather, Material buckle )
	{
		var belt = GunKit.Part( spine, new TorusMesh { InnerRadius = 5f, OuterRadius = 6.1f, Rings = 32, RingSegments = 8 }, leather, new Vector3( 0f, 0f, -drop ), Upright );
		belt.Scale = new Vector3( 0.95f, 1.8f, 1.05f );   // a little flatter front to back, taller
		GunKit.Block( spine, new Vector3( 5.9f, 0f, -drop ), new Vector3( 0.6f, 2.4f, 2f ), buckle, 0f, 0.2f );
	}

	// ---- Rocket-Bot: a leather flight jacket. ----
	static void Aviator( Func<string, Vector3, Node3D> on )
	{
		var fleece = GunKit.Paint( new Color( 0.92f, 0.86f, 0.74f ), 0.95f );
		var scarf = GunKit.Paint( new Color( 0.96f, 0.95f, 0.9f ), 0.8f );
		var leather = GunKit.Paint( new Color( 0.22f, 0.13f, 0.07f ), 0.7f );
		var steel = GunKit.Paint( new Color( 0.72f, 0.74f, 0.78f ), 0.3f, 0.8f );
		var red = GunKit.Paint( new Color( 0.85f, 0.15f, 0.12f ), 0.5f );
		var gold = GunKit.Paint( new Color( 0.95f, 0.75f, 0.25f ), 0.3f, 0.85f );
		if ( on( "spine", Vector3.Zero ) is { } spine )
		{
			spine.Name = "Outfit rambot";
			// The fleece collar turned up round the neck, the scarf wrapped over it with its tails streaming back.
			var collar = GunKit.Part( spine, new TorusMesh { InnerRadius = 4.2f, OuterRadius = 6.6f, Rings = 28, RingSegments = 10 }, fleece, new Vector3( 0.4f, 0f, 16.6f ), Upright );
			collar.Scale = new Vector3( 1f, 1.6f, 1f );
			GunKit.Part( spine, new TorusMesh { InnerRadius = 3.4f, OuterRadius = 4.8f, Rings = 24, RingSegments = 8 }, scarf, new Vector3( 0.6f, 0f, 18.6f ), Upright );
			GunKit.Pipe( spine, new[] { new Vector3( -3.6f, 1.6f, 18.4f ), new Vector3( -8f, 2.6f, 16f ), new Vector3( -11.6f, 3.8f, 11.5f ), new Vector3( -13.4f, 3.2f, 6.5f ) }, 0.9f, scarf );
			GunKit.Pipe( spine, new[] { new Vector3( -3.6f, -0.4f, 18f ), new Vector3( -8.4f, 0.4f, 15f ), new Vector3( -11.8f, 1.2f, 10f ), new Vector3( -12.6f, 0.4f, 4.4f ) }, 0.8f, scarf );
			// The jacket itself (12/12, user's note: like the pirate coat, paint alone sat inside the body): a mid brown
			// leather shell round the torso, knitted bands at the waist, then the zip, a red rocket patch on the left of the
			// chest and gold wings on the right, all on the jacket's face.
			var hide = GunKit.Paint( new Color( 0.46f, 0.27f, 0.13f ), 0.65f );
			Shell( spine, -0.6f, 16.4f, hide, 0.3f, 180f, "Jacket" );
			Band( spine, 0f, 1.6f, leather, 0.55f );
			GunKit.Pipe( spine, new[] { new Vector3( Face( 14f, 0.45f ), 0f, 14f ), new Vector3( Face( 9f, 0.45f ), 0f, 9f ), new Vector3( Face( 4f, 0.45f ), 0f, 4f ), new Vector3( Face( 0.5f, 0.45f ), 0f, 0.5f ) }, 0.2f, steel );
			GunKit.Block( spine, new Vector3( Face( 10.5f, 0.7f, 0.25f ), 0.25f, 10.5f ), new Vector3( 0.3f, 0.6f, 1.2f ), steel, 0f, 0.1f );
			GunKit.Cap( spine, new Vector3( Face( 11f, 0.4f, 3.6f ), 3.6f, 11f ), new Vector3( 1f, 0f, 0f ), 1.7f, 0.25f, red );
			var patch = Face( 11f, 0.7f, 3.6f );
			GunKit.Rod( spine, new Vector3( patch, 3.6f, 10.1f ), new Vector3( patch, 3.6f, 11.7f ), 0.32f, fleece, 8 );
			GunKit.Part( spine, new CylinderMesh { BottomRadius = 0.32f, TopRadius = 0f, Height = 0.6f, RadialSegments = 8 }, red, new Vector3( patch, 3.6f, 12f ), Upright );
			OnFace( spine, -3.6f, 11.2f, new Vector3( 0.3f, 3.8f, 0.55f ), gold, 0.4f );
			GunKit.Ball( spine, new Vector3( Face( 11.2f, 0.6f, -3.6f ), -3.6f, 11.2f ), 0.55f, gold );
			Belt( spine, 1f, leather, steel );
		}
		// Fleece cuffs.
		foreach ( var bone in new[] { "hand_L", "hand_R" } )
			if ( on( bone, new Vector3( 0f, 0f, 2.6f ) ) is { } wrist )
				GunKit.Part( wrist, new TorusMesh { InnerRadius = 2.3f, OuterRadius = 3.4f, Rings = 20, RingSegments = 8 }, fleece, Vector3.Zero, Upright );
	}

	// ---- Hook-Bot: a pirate. ----
	static void Pirate( Func<string, Vector3, Node3D> on )
	{
		var white = GunKit.Paint( new Color( 0.95f, 0.94f, 0.9f ), 0.85f );
		var leather = GunKit.Paint( new Color( 0.3f, 0.18f, 0.09f ), 0.7f );
		var black = GunKit.Paint( new Color( 0.07f, 0.06f, 0.06f ), 0.5f );
		var gold = GunKit.Paint( new Color( 0.95f, 0.75f, 0.25f ), 0.3f, 0.85f );
		var sash = GunKit.Paint( new Color( 1f, 0.55f, 0.18f ), 0.85f );
		var coat = GunKit.Paint( new Color( 0.09f, 0.07f, 0.08f ), 0.55f );   // black (12/12: crimson on the crimson body never showed)
		if ( on( "spine", Vector3.Zero ) is { } spine )
		{
			spine.Name = "Outfit hookbot";
			// The coat itself (12/12, user's ask: the body paint alone never read as a coat): a long black frock coat worn
			// open over the crimson body, gold piping down its front edges, wide turned-back lapels at the chest.
			Shell( spine, -1.5f, 16.8f, coat, 0.25f, 180f, "Coat", 32f );
			foreach ( var s in new[] { 1f, -1f } )
			{
				var edge = new List<Vector3>();
				for ( var z = 16.8f; z >= -1.6f; z -= 2.3f ) edge.Add( Round( z, s * 32f, 0.4f ) );
				GunKit.Pipe( spine, edge.ToArray(), 0.35f, gold );
				// The lapel: a wedge folded back from the collar to mid chest.
				var top = Round( 16.2f, s * 30f, 0.6f );
				var low = Round( 10.5f, s * 33f, 0.6f );
				var outer = Round( 14.5f, s * 58f, 0.6f );
				GunKit.Pipe( spine, new[] { top, outer, low }, 0.9f, coat );
				GunKit.Pipe( spine, new[] { top + new Vector3( 0.3f, 0f, 0f ), outer + new Vector3( 0.3f, 0f, 0f ), low + new Vector3( 0.3f, 0f, 0f ) }, 0.3f, gold );
			}
			// A stand collar round the back of the neck.
			GunKit.Part( spine, new CylinderMesh { BottomRadius = 5.8f, TopRadius = 6.2f, Height = 2.4f, RadialSegments = 28, CapTop = false, CapBottom = false }, TwoSided( coat ), new Vector3( -0.6f, 0f, 17.8f ), Upright );
			// A white jabot: three frills down the chest.
			for ( var k = 0; k < 3; k++ )
				HatlessRig.Frill( spine, new Vector3( 7f - k * 0.1f, 0f, 13f - k * 1.7f ), 1.9f - k * 0.25f, white );
			// The baldric: a leather strap from the left shoulder across to the right hip, with a gold buckle.
			GunKit.Pipe( spine, new[] { new Vector3( 3.5f, 6.8f, 16.5f ), new Vector3( 7.1f, 3.6f, 10.5f ), new Vector3( 6.9f, -1.2f, 5f ), new Vector3( 5.4f, -5.6f, 0f ), new Vector3( 4.4f, -7.8f, -3.5f ) }, 0.6f, leather );
			GunKit.Pipe( spine, new[] { new Vector3( 3.5f, 6.8f, 16.5f ), new Vector3( -3f, 7.2f, 15.5f ), new Vector3( -9.8f, 4f, 9f ), new Vector3( -9.6f, -3f, 2f ), new Vector3( -5f, -7.8f, -3.5f ) }, 0.6f, leather );
			GunKit.Block( spine, new Vector3( 7.5f, 2.2f, 8.6f ), new Vector3( 0.4f, 1.8f, 1.6f ), gold, 0f, 0.15f );
			// Gold coat buttons either side of the jabot.
			foreach ( var y in new[] { 3.4f, -3.4f } )
				for ( var k = 0; k < 3; k++ ) GunKit.Ball( spine, new Vector3( 6.9f - k * 0.35f, y, 9.6f - k * 2.6f ), 0.5f, gold );
			Belt( spine, 1.2f, black, gold );
			// An orange sash knotted on the left hip, its tails hanging outside the hip.
			GunKit.Ball( spine, new Vector3( 4.4f, 5.4f, -1.4f ), 1.3f, sash );
			GunKit.Pipe( spine, new[] { new Vector3( 4.4f, 5.6f, -1.6f ), new Vector3( 5.2f, 8f, -5f ), new Vector3( 4.8f, 9f, -10f ) }, 0.7f, sash );
			GunKit.Pipe( spine, new[] { new Vector3( 4f, 5.4f, -1.8f ), new Vector3( 3.4f, 8.2f, -4.6f ), new Vector3( 2.6f, 9.2f, -9f ) }, 0.6f, sash );
		}
		// The coat's skirts down to the knees, open at the front, in panels so the legs swing through; gold along the hem.
		if ( on( "pelvis", Vector3.Zero ) is { } hips )
			for ( var i = 0; i < 10; i++ )
			{
				var a = MathX.Rad( 40f + (i + 0.5f) / 10f * 280f );
				var d = new Vector3( MathF.Cos( a ) * 7.4f, MathF.Sin( a ) * 8.8f, 0f );
				var turn = new Basis( new Vector3( 0f, 0f, 1f ), MathF.Atan2( d.Y, d.X ) ) * new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( 7f ) );
				PlayerRig.Slab( hips, d + new Vector3( 0f, 0f, -7f ), new Vector3( 0.4f, 5.6f, 16f ), turn, coat );
				PlayerRig.Slab( hips, d + new Vector3( MathF.Cos( a ) * 1f, MathF.Sin( a ) * 1f, -14.6f ), new Vector3( 0.45f, 5.6f, 0.8f ), turn, gold );
			}
		// Big turned-back cuffs, gold edged.
		foreach ( var bone in new[] { "hand_L", "hand_R" } )
			if ( on( bone, new Vector3( 0f, 0f, 3.6f ) ) is { } wrist )
			{
				HatlessRig.Drum( wrist, Vector3.Zero, 3f, 3.7f, 3.2f, coat );
				GunKit.Part( wrist, new TorusMesh { InnerRadius = 3.5f, OuterRadius = 4f, Rings = 24, RingSegments = 8 }, gold, new Vector3( 0f, 0f, 1.6f ), Upright );
			}
	}

	// ---- Trident-Bot: a Greek hoplite. ----
	static void Hoplite( Func<string, Vector3, Node3D> on )
	{
		var bronze = GunKit.Paint( new Color( 0.82f, 0.58f, 0.26f ), 0.35f, 0.8f );
		var red = GunKit.Paint( new Color( 0.7f, 0.1f, 0.1f ), 0.85f );
		var leather = GunKit.Paint( new Color( 0.42f, 0.26f, 0.13f ), 0.75f );
		var teal = GunKit.Paint( new Color( 0.12f, 0.6f, 0.58f ), 0.45f );
		if ( on( "spine", Vector3.Zero ) is { } spine )
		{
			spine.Name = "Outfit tridentbot";
			// The cuirass (12/12, user's note: the old chest muscles sat mostly inside the body): a bronze shell all round the
			// torso, rolled rims at the neck and waist, sculpted chest and stomach muscles standing proud of it, a teal belt.
			var plate = GunKit.Paint( new Color( 0.95f, 0.72f, 0.36f ), 0.4f, 0.3f );   // brighter and less mirror-like than the trim: full metal read black in the dark water
			Shell( spine, 0.4f, 16.6f, plate, 0.45f, 180f, "Cuirass" );
			Band( spine, 16.3f, 0.9f, bronze, 0.75f );
			Band( spine, 0.8f, 0.9f, bronze, 0.75f );
			foreach ( var s in new[] { 1f, -1f } )
			{
				PlayerRig.Ellipsoid( spine, new Vector3( Face( 11.6f, 0.2f, s * 3f ), s * 3f, 11.6f ), 3f, new Vector3( 0.3f, 1f, 0.68f ), plate );
				for ( var k = 0; k < 3; k++ )
				{
					var z = 7.4f - k * 2.1f;
					PlayerRig.Ellipsoid( spine, new Vector3( Face( z, 0.25f, s * 1.5f ), s * 1.5f, z ), 1.3f, new Vector3( 0.32f, 1f, 0.75f ), plate );
				}
			}
			Belt( spine, 1.4f, teal, bronze );
			// The red cape from the shoulders down the back, outside the backpack, clasped with bronze discs in front.
			// Five panels in an arc round the backpack, each angled and set a little in or out, so it hangs in folds; it
			// flares and lengthens a touch toward the middle (a flat board before, user's note).
			var cape = new Node3D { Name = "Cape", Position = new Vector3( -4f, 0f, 14.5f ), Basis = new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( 6f ) ) };
			spine.AddChild( cape );
			for ( var i = -2; i <= 2; i++ )
			{
				var a = MathX.Rad( i * 17f );
				var r = 7.2f + (i % 2 == 0 ? 0f : 0.5f);
				var length = 30f - MathF.Abs( i ) * 1.5f;
				var panel = new Vector3( -MathF.Cos( a ) * r, MathF.Sin( a ) * r, -length * 0.5f );
				PlayerRig.Slab( cape, panel, new Vector3( 0.4f, 3.9f, length ), new Basis( new Vector3( 0f, 0f, 1f ), a ), red );
			}
			GunKit.Part( cape, new TorusMesh { InnerRadius = 6.9f, OuterRadius = 7.9f, Rings = 24, RingSegments = 6 }, red, new Vector3( -0.6f, 0f, 0f ), Upright ).Scale = new Vector3( 0.55f, 1f, 1.15f );
			foreach ( var s in new[] { 1f, -1f } )
			{
				GunKit.Pipe( spine, new[] { new Vector3( 5.8f, s * 6f, 14.6f ), new Vector3( 0f, s * 7f, 19f ), new Vector3( -10.5f, s * 6.5f, 14.2f ) }, 0.6f, red );
				GunKit.Cap( spine, new Vector3( 6.2f, s * 6f, 14.4f ), new Vector3( 1f, 0f, 0f ), 1.2f, 0.4f, bronze );
			}
		}
		// The pteruges: a skirt of leather strips with bronze studs, hanging from the belt over the hips.
		if ( on( "pelvis", Vector3.Zero ) is { } hips )
			for ( var i = 0; i < 16; i++ )
			{
				var a = i / 16f * MathF.Tau;
				var d = new Vector3( MathF.Cos( a ) * 7f, MathF.Sin( a ) * 8.8f, 0f );
				var turn = new Basis( new Vector3( 0f, 0f, 1f ), MathF.Atan2( d.Y, d.X ) ) * new Basis( new Vector3( 0f, 1f, 0f ), MathX.Rad( 8f ) );
				var at = d + new Vector3( 0f, 0f, -0.6f );
				PlayerRig.Slab( hips, at, new Vector3( 0.4f, 2.6f, 7f ), turn, leather );
				GunKit.Ball( hips, at + turn * new Vector3( 0.25f, 0f, -3.2f ), 0.4f, bronze );
			}
		// Leather bracers on the forearms (no greaves: the robots keep their own legs and feet, user's ask 12/11).
		foreach ( var (bone, s) in new[] { ("lower_L", 1f), ("lower_R", -1f) } )
			if ( on( bone, new Vector3( 0f, s * 0.7f, -4.2f ) ) is { } arm )
			{
				HatlessRig.Drum( arm, Vector3.Zero, 3.4f, 3.3f, 4.2f, leather );
				GunKit.Part( arm, new TorusMesh { InnerRadius = 3.25f, OuterRadius = 3.7f, Rings = 20, RingSegments = 6 }, bronze, new Vector3( 0f, 0f, 1.9f ), Upright );
			}
	}
}

/// <summary> Small shape helpers for the outfits. </summary>
static class HatlessRig
{
	static readonly Basis Upright = new( Vector3.Right, MathF.PI * 0.5f );

	public static MeshInstance3D Drum( Node3D parent, Vector3 at, float bottom, float top, float height, Material material ) =>
		GunKit.Part( parent, new CylinderMesh { BottomRadius = bottom, TopRadius = top, Height = height, RadialSegments = 24 }, material, at, Upright );

	/// <summary> A ruffled frill facing ahead: a flattened disc with a wavy edge of little balls. </summary>
	public static void Frill( Node3D parent, Vector3 at, float radius, Material material )
	{
		PlayerRig.Ellipsoid( parent, at, radius, new Vector3( 0.3f, 1f, 0.55f ), material );
		for ( var k = 0; k < 7; k++ )
		{
			var a = MathX.Rad( 200f + k * 23.3f );
			GunKit.Ball( parent, at + new Vector3( 0.1f, MathF.Cos( a ) * radius * 0.95f, MathF.Sin( a ) * radius * 0.5f ), 0.4f, material );
		}
	}
}
