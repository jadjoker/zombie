using Godot;

/// <summary>
/// Outfits to match the hats (user's ask 12/11), like Captain-Bot's uniform: Rocket-Bot a leather flight jacket (fleece
/// collar, a white scarf streaming back, zip, patches), Hook-Bot a pirate (a crimson coat, a white jabot, a baldric, a wide
/// belt, an orange sash, big cuffs, boot tops), Trident-Bot a Greek hoplite (a bronze cuirass, a red cape, a skirt of
/// leather strips, bronze greaves, leather bracers). Their paints carry the rest (PlayerRig.Paint "Rocket", "Hook",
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
		// Black boot tops flared below the knee, a turned-down leather cuff.
		foreach ( var bone in new[] { "shin_L", "shin_R" } )
			if ( on( bone, new Vector3( 0.3f, 0f, -6.4f ) ) is { } shin )
			{
				HatlessRig.Drum( shin, Vector3.Zero, 4.9f, 5.6f, 4.4f, black );
				GunKit.Part( shin, new TorusMesh { InnerRadius = 5.3f, OuterRadius = 6.1f, Rings = 24, RingSegments = 8 }, leather, new Vector3( 0f, 0f, 2.2f ), Upright );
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
		// Leather bracers on the forearms, bronze greaves on the shins.
		foreach ( var (bone, s) in new[] { ("lower_L", 1f), ("lower_R", -1f) } )
			if ( on( bone, new Vector3( 0f, s * 0.7f, -4.2f ) ) is { } arm )
			{
				HatlessRig.Drum( arm, Vector3.Zero, 3.4f, 3.3f, 4.2f, leather );
				GunKit.Part( arm, new TorusMesh { InnerRadius = 3.25f, OuterRadius = 3.7f, Rings = 20, RingSegments = 6 }, bronze, new Vector3( 0f, 0f, 1.9f ), Upright );
			}
		foreach ( var bone in new[] { "shin_L", "shin_R" } )
			if ( on( bone, new Vector3( 0.2f, 0f, -5f ) ) is { } shin )
			{
				HatlessRig.Drum( shin, Vector3.Zero, 4.9f, 5.3f, 7.4f, bronze );
				PlayerRig.Ellipsoid( shin, new Vector3( 4.9f, 0f, 1.5f ), 2.2f, new Vector3( 0.4f, 1f, 1.2f ), bronze );   // the knee boss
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
