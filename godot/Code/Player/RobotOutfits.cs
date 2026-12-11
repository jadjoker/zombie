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
	}

	/// <summary> A sleeveless body of cloth round the torso, from `low` to `high` inches up the spine bone (an open cone, wider at the chest). </summary>
	static MeshInstance3D Shell( Node3D spine, float low, float high, Material material, float grow = ShellGrow )
	{
		var shell = GunKit.Part( spine, new CylinderMesh { BottomRadius = WaistR + grow, TopRadius = ChestR + grow, Height = high - low, RadialSegments = 32, CapTop = false, CapBottom = false }, material, new Vector3( 0.2f, 0f, (low + high) * 0.5f ), Upright );
		shell.Scale = new Vector3( 1f, 1f, ShellWide );
		return shell;
	}

	const float WaistR = 5.7f, ChestR = 7f, ShellWide = 1.08f, ShellGrow = 0.7f;

	/// <summary> A band of trim round a Shell from `low` to `high`, centred `z` up, `height` tall, just outside it. </summary>
	static void Band( Node3D spine, float low, float high, float z, float height, Material material, float grow = ShellGrow )
	{
		float R( float at ) => WaistR + grow + 0.08f + (at - low) / (high - low) * (ChestR - WaistR);
		GunKit.Part( spine, new CylinderMesh { BottomRadius = R( z - height * 0.5f ), TopRadius = R( z + height * 0.5f ), Height = height, RadialSegments = 32, CapTop = false, CapBottom = false }, material, new Vector3( 0.2f, 0f, z ), Upright ).Scale = new Vector3( 1f, 1f, ShellWide );
	}

	/// <summary> The two straps of a vest or apron, from the chest front over the shoulders and down the back. </summary>
	static void Straps( Node3D spine, float y, float radius, Material material )
	{
		foreach ( var s in new[] { 1f, -1f } )
			GunKit.Pipe( spine, new[] { new Vector3( 6.6f, s * y, 13.5f ), new Vector3( 4.6f, s * (y + 0.6f), 17.4f ), new Vector3( -2f, s * (y + 0.8f), 18.6f ), new Vector3( -8.6f, s * (y + 0.4f), 15f ) }, radius, material );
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
		var front = new Node3D { Name = "Front", Position = new Vector3( 0.75f, 0f, 0f ) };   // the details out on the vest's face
		spine.AddChild( front );
		Shell( spine, 2f, 15.5f, flannel );
		// The plaid: dark bands round the vest and down the front.
		foreach ( var z in new[] { 5f, 10f } ) Band( spine, 2f, 15.5f, z, 0.9f, check );
		foreach ( var y in new[] { 2.8f, -2.8f } )
			GunKit.Block( front, new Vector3( 6.65f, y, 9f ), new Vector3( 0.3f, 0.7f, 12f ), check, 6f, 0.1f );
		// The open front, snap buttons and two chest pockets with flaps.
		GunKit.Block( front, new Vector3( 6.75f, 0f, 9f ), new Vector3( 0.3f, 2.2f, 13f ), denim, 6f, 0.1f );
		foreach ( var y in new[] { 1.3f, -1.3f } )
			for ( var k = 0; k < 4; k++ ) GunKit.Ball( front, new Vector3( 6.9f + k * 0.12f, y, 4f + k * 3f ), 0.35f, steel );
		foreach ( var y in new[] { 4f, -4f } )
		{
			GunKit.Block( spine, new Vector3( 7f, y, 11f ), new Vector3( 0.4f, 2.6f, 2.6f ), flannel, 6f, 0.15f );
			GunKit.Block( front, new Vector3( 7.25f, y, 12.2f ), new Vector3( 0.4f, 2.8f, 0.8f ), check, 6f, 0.15f );
		}
		// A work belt with a tape measure on the hip.
		Belt( spine, 1f, leather, steel );
		GunKit.Block( spine, new Vector3( 1.5f, -6.4f, -1.4f ), new Vector3( 2.4f, 1.2f, 2.4f ), yellow, 0f, 0.4f );
		GunKit.Cap( spine, new Vector3( 1.5f, -7.05f, -1.4f ), new Vector3( 0f, -1f, 0f ), 0.8f, 0.15f, check );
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
		var front = new Node3D { Name = "Front", Position = new Vector3( 0.75f, 0f, 0f ) };   // the details out on the vest's face
		spine.AddChild( front );
		Shell( spine, 2.5f, 15f, orange );
		Straps( spine, 4f, 0.9f, orange );
		// Two silver bands round the body and up over the shoulders.
		foreach ( var z in new[] { 5f, 9f } ) Band( spine, 2.5f, 15f, z, 1f, silver );
		Straps( spine, 4f, 0.45f, silver );
		// The zip and a name badge.
		GunKit.Block( front, new Vector3( 6.8f, 0f, 8.8f ), new Vector3( 0.2f, 0.4f, 12.5f ), steel, 6f, 0.05f );
		GunKit.Block( front, new Vector3( 7.1f, 3.6f, 11.6f ), new Vector3( 0.3f, 2.2f, 1.2f ), silver, 6f, 0.1f );
		// The tool belt: pouches on both hips, a hammer and a red screwdriver.
		Belt( spine, 1.2f, leather, steel );
		foreach ( var s in new[] { 1f, -1f } )
		{
			GunKit.Block( spine, new Vector3( 3.2f, s * 6.1f, -3.2f ), new Vector3( 3f, 1.6f, 3.4f ), leather, 0f, 0.4f );
			GunKit.Block( spine, new Vector3( 3.2f, s * 6.5f, -1.8f ), new Vector3( 3.2f, 1.2f, 0.8f ), leather, 0f, 0.3f );
		}
		GunKit.Rod( spine, new Vector3( 1.2f, 6.9f, -0.6f ), new Vector3( 1.2f, 7.2f, -7f ), 0.35f, leather, 8 );
		GunKit.Block( spine, new Vector3( 1.2f, 7.1f, -0.4f ), new Vector3( 3.2f, 0.8f, 0.9f ), steel, 0f, 0.2f );
		GunKit.Rod( spine, new Vector3( 5f, -6.9f, -1.2f ), new Vector3( 5f, -7.1f, -4.4f ), 0.4f, red, 8 );
		GunKit.Rod( spine, new Vector3( 5f, -7.1f, -4.4f ), new Vector3( 5f, -7.2f, -6.4f ), 0.12f, steel, 6 );
	}

	// ---- Chef-Bot: a white apron and a red neckerchief. ----
	static void Apron( Func<string, Vector3, Node3D> on )
	{
		var white = GunKit.Paint( new Color( 0.96f, 0.95f, 0.92f ), 0.85f );
		var red = GunKit.Paint( new Color( 0.82f, 0.14f, 0.16f ), 0.75f );
		var wood = GunKit.Paint( new Color( 0.6f, 0.4f, 0.2f ), 0.7f );
		if ( on( "spine", Vector3.Zero ) is not { } spine ) return;
		spine.Name = "Outfit chefbot";
		// The bib over the chest, its neck strap round the back of the neck, the ties round the waist knotted behind.
		GunKit.Block( spine, new Vector3( 6.85f, 0f, 9f ), new Vector3( 0.4f, 7.4f, 10f ), white, 6f, 0.15f );
		GunKit.Pipe( spine, new[] { new Vector3( 7f, 3.5f, 13.8f ), new Vector3( 5f, 4.6f, 17.6f ), new Vector3( 0f, 3.8f, 19.4f ), new Vector3( -2f, 0f, 19.6f ), new Vector3( 0f, -3.8f, 19.4f ), new Vector3( 5f, -4.6f, 17.6f ), new Vector3( 7f, -3.5f, 13.8f ) }, 0.4f, white );
		var tie = GunKit.Part( spine, new TorusMesh { InnerRadius = 5.6f, OuterRadius = 6.2f, Rings = 32, RingSegments = 6 }, white, new Vector3( 0f, 0f, 2.6f ), Upright );
		tie.Scale = new Vector3( 1.05f, 1f, 1.1f );
		GunKit.Ball( spine, new Vector3( -10.2f, 0f, 2.6f ), 0.9f, white );
		foreach ( var s in new[] { 1f, -1f } ) GunKit.Pipe( spine, new[] { new Vector3( -10.2f, 0f, 2.6f ), new Vector3( -10.8f, s * 1.8f, 0f ), new Vector3( -10.6f, s * 2.4f, -3f ) }, 0.35f, white );
		// A pocket on the bib with a wooden spoon in it.
		GunKit.Block( spine, new Vector3( 7.2f, 0f, 7f ), new Vector3( 0.3f, 4f, 2.6f ), white, 6f, 0.1f );
		GunKit.Rod( spine, new Vector3( 7.3f, 1.2f, 6f ), new Vector3( 7.5f, 1.6f, 11f ), 0.25f, wood, 6 );
		PlayerRig.Ellipsoid( spine, new Vector3( 7.5f, 1.65f, 11.6f ), 0.9f, new Vector3( 0.5f, 0.8f, 1.2f ), wood );
		// The red neckerchief, knotted at the throat with its two points out to one side.
		GunKit.Part( spine, new TorusMesh { InnerRadius = 4.4f, OuterRadius = 5.5f, Rings = 28, RingSegments = 8 }, red, new Vector3( 0.4f, 0f, 17.4f ), Upright ).Scale = new Vector3( 1f, 1.3f, 1f );
		GunKit.Ball( spine, new Vector3( 5.4f, -1f, 16.6f ), 1.1f, red );
		GunKit.Pipe( spine, new[] { new Vector3( 5.6f, -1.2f, 16.4f ), new Vector3( 6.4f, -2.4f, 14.6f ), new Vector3( 6.6f, -2.6f, 13.2f ) }, 0.6f, red );
		GunKit.Pipe( spine, new[] { new Vector3( 5.6f, -1.4f, 16.6f ), new Vector3( 6.2f, -3.2f, 15.6f ), new Vector3( 6.4f, -4f, 14.4f ) }, 0.5f, red );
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
		// Two red straps from the trouser band up over the shoulders, crossing in an X on the back.
		foreach ( var s in new[] { 1f, -1f } )
		{
			GunKit.Pipe( spine, new[] { new Vector3( 5.9f, s * 3.2f, 0.6f ), new Vector3( 6.85f, s * 3.4f, 8f ), new Vector3( 6.6f, s * 3.6f, 13.6f ), new Vector3( 4.4f, s * 4.2f, 17.6f ), new Vector3( -2f, s * 4.4f, 18.8f ), new Vector3( -8.6f, s * 2.6f, 15f ), new Vector3( -10.2f, -s * 1.6f, 8f ), new Vector3( -9.4f, -s * 3.4f, 1f ) }, 0.55f, red );
			// Gold clips where they meet the band, front and back.
			GunKit.Block( spine, new Vector3( 6.1f, s * 3.2f, 1.6f ), new Vector3( 0.4f, 1.6f, 1.2f ), gold, 6f, 0.15f );
			GunKit.Block( spine, new Vector3( -9.6f, -s * 3.4f, 1.8f ), new Vector3( 0.4f, 1.6f, 1.2f ), gold, -8f, 0.15f );
		}
		GunKit.Ball( spine, new Vector3( -10.2f, 0f, 8.6f ), 0.7f, gold );   // where the X crosses
		// The trouser band.
		Belt( spine, 0.8f, black, gold );
		// A pink bow tie with a gold knot.
		foreach ( var s in new[] { 1f, -1f } )
			GunKit.Part( spine, new CylinderMesh { BottomRadius = 0.2f, TopRadius = 1.4f, Height = 2.4f, RadialSegments = 12 }, pink, new Vector3( 6.6f, s * 1.3f, 15.4f ), new Basis( new Vector3( 1f, 0f, 0f ), s * MathF.PI * 0.5f ) ).Scale = new Vector3( 1f, 1f, 0.6f );
		GunKit.Ball( spine, new Vector3( 6.8f, 0f, 15.4f ), 0.75f, gold );
		// A row of arcade token buttons down the front.
		for ( var k = 0; k < 3; k++ ) GunKit.Cap( spine, new Vector3( 6.9f - k * 0.18f, 0f, 11.6f - k * 3.2f ), new Vector3( 1f, 0f, 0f ), 0.6f, 0.2f, gold );
	}

	// ---- Kraken-Bot: a yellow fisherman's rain slicker. ----
	static void Slicker( Func<string, Vector3, Node3D> on )
	{
		var yellow = GunKit.Paint( new Color( 1f, 0.82f, 0.12f ), 0.35f );
		var dark = GunKit.Paint( new Color( 0.62f, 0.46f, 0.06f ), 0.4f );
		var black = GunKit.Paint( new Color( 0.06f, 0.06f, 0.07f ), 0.4f );
		if ( on( "spine", Vector3.Zero ) is not { } spine ) return;
		spine.Name = "Outfit krakenbot";
		var front = new Node3D { Name = "Front", Position = new Vector3( 0.7f, 0f, 0f ) };   // the details out on the vest's face
		spine.AddChild( front );
		Shell( spine, -1f, 15.8f, yellow, 0.6f );
		// A high collar turned up round the neck.
		var collar = GunKit.Part( spine, new CylinderMesh { BottomRadius = 6f, TopRadius = 6.6f, Height = 3.2f, RadialSegments = 28, CapTop = false, CapBottom = false }, yellow, new Vector3( 0.4f, 0f, 17.4f ), Upright );
		collar.Scale = new Vector3( 1f, 1f, 1.05f );
		// The storm flap down the front with black toggle clasps, two big patch pockets low down.
		GunKit.Block( front, new Vector3( 7.35f, -0.6f, 7.4f ), new Vector3( 0.4f, 2f, 16f ), yellow, 6f, 0.15f );
		for ( var k = 0; k < 4; k++ )
		{
			var z = 13f - k * 3.6f;
			GunKit.Rod( front, new Vector3( 7.7f - k * 0.38f * 0.1f, -1.6f, z ), new Vector3( 7.7f - k * 0.04f, 0.4f, z ), 0.32f, black, 6 );
		}
		foreach ( var s in new[] { 1f, -1f } )
		{
			GunKit.Block( front, new Vector3( 6.9f, s * 4f, 1.8f ), new Vector3( 0.4f, 3.2f, 3.4f ), yellow, 6f, 0.15f );
			GunKit.Block( front, new Vector3( 7.15f, s * 4f, 3.6f ), new Vector3( 0.4f, 3.4f, 0.9f ), dark, 6f, 0.15f );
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
			// The zip down the front and its pull, a red rocket patch on the left of the chest, gold wings on the right.
			GunKit.Pipe( spine, new[] { new Vector3( 6.9f, 0f, 14f ), new Vector3( 6.95f, 0f, 9f ), new Vector3( 6f, 0f, 4f ), new Vector3( 5f, 0f, 0.5f ) }, 0.2f, steel );
			GunKit.Block( spine, new Vector3( 7.1f, 0.25f, 10.5f ), new Vector3( 0.3f, 0.6f, 1.2f ), steel, 0f, 0.1f );
			GunKit.Cap( spine, new Vector3( 6.95f, 3.6f, 11f ), new Vector3( 1f, 0f, 0f ), 1.7f, 0.25f, red );
			GunKit.Rod( spine, new Vector3( 7.2f, 3.6f, 10.1f ), new Vector3( 7.2f, 3.6f, 11.7f ), 0.32f, fleece, 8 );
			GunKit.Part( spine, new CylinderMesh { BottomRadius = 0.32f, TopRadius = 0f, Height = 0.6f, RadialSegments = 8 }, red, new Vector3( 7.2f, 3.6f, 12f ), Upright );
			GunKit.Block( spine, new Vector3( 6.95f, -3.6f, 11.2f ), new Vector3( 0.3f, 3.8f, 0.55f ), gold, 0f, 0.1f );
			GunKit.Ball( spine, new Vector3( 7.05f, -3.6f, 11.2f ), 0.55f, gold );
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
		var coat = GunKit.Paint( new Color( 0.55f, 0.09f, 0.1f ), 0.6f );
		if ( on( "spine", Vector3.Zero ) is { } spine )
		{
			spine.Name = "Outfit hookbot";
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
			// The cuirass: sculpted bronze chest muscles, a teal and bronze belt.
			foreach ( var s in new[] { 1f, -1f } )
				PlayerRig.Ellipsoid( spine, new Vector3( 6.5f, s * 3.1f, 11.4f ), 3.2f, new Vector3( 0.42f, 1f, 0.72f ), bronze );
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
