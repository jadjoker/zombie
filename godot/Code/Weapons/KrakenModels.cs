using Godot;

/// <summary>
/// The Kraken-Bot's models (issue #52), built in code in gun space (inches, +X along the barrel, +Z up): the Octopus Gun
/// (a drum body and a loaded spiked stake; its one tentacle is drawn in the world out of the muzzle, `KrakenTentacle`) and the Anchor Flail (a
/// brass winch grip with a barnacled ship's anchor on a chain). The world tentacle (`KrakenTentacle`) and the flail
/// anchor in the water (`KrakenFlail`) are drawn here too. `Pose` moves both the first person model and the one in the
/// robot's hands in third person, so the two views match.
/// </summary>
public static class KrakenModels
{
	// The gun's mouth is the kraken cannon's bore, so the live tentacle grows straight out of it (12/4: it started out at
	// the loaded stake's glowing tip, which showed as a blue line between the gun and the arm).
	public static readonly Vector3 GunMuzzle = new( 16.9f, 0f, 2.4f ), AnchorMuzzle = new( 8f, 0f, 2.4f );

	public static StandardMaterial3D Hide => GunKit.Paint( KrakenFx.Maroon, 0.55f );
	public static StandardMaterial3D Pale => GunKit.Paint( KrakenFx.Sucker, 0.5f );
	public static StandardMaterial3D Brass => GunKit.Paint( KrakenFx.Brass, 0.3f, 0.8f );
	public static StandardMaterial3D Purple => GunKit.Paint( KrakenFx.Purple, 0.5f );
	public static StandardMaterial3D Glow => GunKit.Paint( KrakenFx.Teal, 0.2f, 0f, 2.2f );
	public static StandardMaterial3D Iron => GunKit.Paint( KrakenFx.Iron, 0.7f, 0.5f );
	public static StandardMaterial3D Barnacle => GunKit.Paint( KrakenFx.BarnacleColour, 0.9f );

	/// <summary>
	/// The Octopus Gun (weapon redesign, user's ask "go bolder", then no octopus face): a squat iron ship's cannon in the
	/// kraken's grip. A fat brass-banded breech with a cascabel knob at the back, a glass jar on top with a curled
	/// tentacle tip glowing inside, a revolving iron drum ("Drum": it turns a notch a shot), a flared muzzle with the loaded
	/// stake poking out ("Stake"), and two tentacles spiralling round the whole gun from under the breech to the muzzle.
	/// </summary>
	public static void OctopusGun( Node3D gun )
	{
		GunKit.Grip( gun, Purple, Brass );
		var black = GunKit.Paint( new Color( 0.03f, 0.03f, 0.05f ), 0.6f );
		// The breech: a fat round iron reinforce with brass bands and a teal glow band, the cascabel knob behind it.
		GunKit.Hull( gun, new[] { (-3.4f, 1.6f, 1.6f, 2.6f), (-2.4f, 2.6f, 2.6f, 2.6f), (0.5f, 3.0f, 3.0f, 2.6f), (3.6f, 2.7f, 2.7f, 2.5f), (4.4f, 2.2f, 2.2f, 2.4f) }, Iron, 2f, 36, "Breech" );
		GunKit.Band( gun, new Vector3( -2.3f, 0f, 2.6f ), 2.66f, 0.45f, Brass );
		GunKit.Band( gun, new Vector3( 0.6f, 0f, 2.6f ), 3.04f, 0.3f, Glow );
		GunKit.Band( gun, new Vector3( 3.2f, 0f, 2.55f ), 2.82f, 0.45f, Brass );
		GunKit.Strut( gun, new Vector3( -3.2f, 0f, 2.6f ), new Vector3( -4.6f, 0f, 2.6f ), 0.55f, Brass );
		GunKit.Ball( gun, new Vector3( -5.1f, 0f, 2.6f ), 1.0f, Brass );
		GunKit.Band( gun, new Vector3( -4.4f, 0f, 2.6f ), 0.8f, 0.3f, Iron );
		// The jar on top: brass base and lid on four rods, glass, a curled glowing tentacle tip inside.
		var glass = new StandardMaterial3D { AlbedoColor = new Color( 0.85f, 0.9f, 1f, 0.22f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f, Metallic = 0.1f, RimEnabled = true, Rim = 0.6f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		var jar = new Vector3( 0.4f, 0f, 5.3f );
		GunKit.Cap( gun, jar, Vector3.Up, 1.9f, 0.6f, Brass );
		GunKit.Ball( gun, jar + new Vector3( 0f, 0f, 1.8f ), 1.75f, glass );
		GunKit.Cap( gun, jar + new Vector3( 0f, 0f, 3.6f ), Vector3.Up, 1.2f, 0.5f, Brass );
		GunKit.Ball( gun, jar + new Vector3( 0f, 0f, 4.2f ), 0.4f, Glow );
		for ( var k = 0; k < 4; k++ )
		{
			var a = (k + 0.5f) / 4f * MathF.Tau;
			var o = new Vector3( MathF.Cos( a ) * 1.85f, MathF.Sin( a ) * 1.85f, 0f );
			GunKit.Rod( gun, jar + o, jar + o * 0.62f + new Vector3( 0f, 0f, 3.6f ), 0.14f, Brass, 6 );
		}
		var curl = new Vector3[7];
		for ( var i = 0; i < curl.Length; i++ )
		{
			var t = i / (curl.Length - 1f);
			var a = t * MathF.Tau * 1.1f;
			var rad = 0.95f * (1f - t * 0.6f);
			curl[i] = jar + new Vector3( MathF.Cos( a ) * rad, MathF.Sin( a ) * rad * 0.6f, 0.7f + t * 1.9f );
		}
		for ( var i = 0; i + 1 < curl.Length; i++ )
		{
			var r = 0.58f - i * 0.06f;
			GunKit.Strut( gun, curl[i], curl[i + 1], r, Purple, 10 );
			GunKit.Ball( gun, curl[i + 1], r, Purple );
			GunKit.Ball( gun, curl[i].Lerp( curl[i + 1], 0.5f ) + new Vector3( 0f, 0f, -r * 0.7f ), r * 0.45f, Glow );
		}
		// The drum: iron, brass rims, six glowing chamber windows round it.
		var drum = new Node3D { Name = "Drum", Position = new Vector3( 6.2f, 0f, 2.4f ) };
		gun.AddChild( drum );
		GunKit.Barrel( drum, Vector3.Zero, 3f, 3.6f, Iron, 3f, 24 );
		foreach ( var x in new[] { -1.8f, 1.8f } ) GunKit.Barrel( drum, new Vector3( x, 0f, 0f ), 3.2f, 0.5f, Brass, 3.2f, 24 );
		for ( var k = 0; k < 6; k++ )
		{
			var a = k / 6f * MathF.Tau;
			GunKit.Ball( drum, new Vector3( 0f, MathF.Cos( a ) * 2.85f, MathF.Sin( a ) * 2.85f ), 0.6f, Glow );
		}
		// The barrel: iron, tapering then flaring into a ship's cannon muzzle, brass bands, a dark bore.
		GunKit.Hull( gun, new[] { (7.6f, 2.5f, 2.5f, 2.4f), (9.4f, 2.0f, 2.0f, 2.4f), (13.6f, 1.7f, 1.7f, 2.4f), (15.4f, 1.9f, 1.9f, 2.4f), (16.4f, 2.6f, 2.6f, 2.4f), (16.9f, 2.4f, 2.4f, 2.4f) }, Iron, 2f, 32, "Barrel" );
		GunKit.Band( gun, new Vector3( 9.6f, 0f, 2.4f ), 2.05f, 0.4f, Brass );
		GunKit.Band( gun, new Vector3( 15.3f, 0f, 2.4f ), 1.95f, 0.4f, Brass );
		GunKit.Band( gun, new Vector3( 16.5f, 0f, 2.4f ), 2.68f, 0.35f, Brass );
		GunKit.Cap( gun, new Vector3( 16.95f, 0f, 2.4f ), Vector3.Right, 1.5f, 0.05f, black );
		var stake = new Node3D { Name = "Stake", Position = new Vector3( 13f, 0f, 2.4f ) };
		gun.AddChild( stake );
		BuildStake( stake, 1f );
		// Two tentacles spiralling round the gun from under the breech to the muzzle, tapering, suckers on the inside,
		// one curling up over the muzzle.
		foreach ( var (start, end, turns, curls) in new[] { (-MathF.PI / 2f - 0.5f, 16f, 1.25f, true), (-MathF.PI / 2f + 0.5f, 12f, 0.9f, false) } )
		{
			const int n = 12;
			var pts = new List<Vector3>();
			for ( var i = 0; i <= n; i++ )
			{
				var t = i / (float)n;
				var x = 1.5f + t * (end - 1.5f);
				var a = start + t * turns * MathF.Tau * (start < -MathF.PI / 2f ? 1f : -1f);
				var round = x < 4.6f ? 3.2f : x < 8.4f ? 3.45f : x < 15f ? 2.15f : 2.4f;
				pts.Add( new Vector3( x, MathF.Cos( a ) * round, 2.4f + MathF.Sin( a ) * round ) );
			}
			if ( curls )
			{
				var tip = pts[^1];
				pts.Add( tip + new Vector3( 1.4f, 0f, 1.2f ) );
				pts.Add( tip + new Vector3( 1.2f, 0f, 2.6f ) );
				pts.Add( tip + new Vector3( 0.1f, 0f, 2.8f ) );
			}
			for ( var i = 0; i + 1 < pts.Count; i++ )
			{
				var r = 1.15f - 0.7f * i / pts.Count;
				GunKit.Strut( gun, pts[i], pts[i + 1], r, Hide, 14 );
				GunKit.Ball( gun, pts[i + 1], r, Hide );
				var mid = pts[i].Lerp( pts[i + 1], 0.5f );
				var axis = new Vector3( mid.X, 0f, 2.4f );
				var side = (mid - axis).Normalized();
				if ( i % 2 == 0 ) GunKit.Ball( gun, mid - side * r * 0.75f + new Vector3( 0f, 0f, 0f ), r * 0.5f, Pale );
				else GunKit.Ball( gun, mid + new Vector3( 0f, 0f, 0f ) - side * r * 0.2f + (side.Cross( Vector3.Right ).Normalized() * r * 0.8f), r * 0.38f, Pale );
			}
		}
	}

	/// <summary> The spiked stake Eruption fires: a brass-banded spike with a glowing tip (gun inches, scaled by `s`). </summary>
	public static void BuildStake( Node3D at, float s )
	{
		GunKit.Barrel( at, new Vector3( 1.5f * s, 0f, 0f ), 0.6f * s, 3f * s, Iron, 0.6f * s, 10 );
		GunKit.Barrel( at, new Vector3( 0.6f * s, 0f, 0f ), 0.75f * s, 0.4f * s, Brass, 0.75f * s, 10 );
		GunKit.Spike( at, new Vector3( 3f * s, 0f, 0f ), new Vector3( 5.2f * s, 0f, 0f ), 0.7f * s, Glow );
		for ( var k = 0; k < 3; k++ )
		{
			var a = k / 3f * MathF.Tau;
			GunKit.Spike( at, new Vector3( 2.6f * s, MathF.Cos( a ) * 0.5f * s, MathF.Sin( a ) * 0.5f * s ), new Vector3( 1.8f * s, MathF.Cos( a ) * 1.3f * s, MathF.Sin( a ) * 1.3f * s ), 0.25f * s, Iron, 5 );
		}
	}

	/// <summary>
	/// The Anchor Flail (weapon redesign): a ship's wheel of a winch ("Winch": it spins as the chain pays out) on the
	/// gun's near side, a brass chain drum with iron flanges and links of chain round it, an iron frame, and a big
	/// barnacled anchor hung forward off its ring ("Anchor Head": gone while it is out on its chain).
	/// </summary>
	public static void AnchorFlail( Node3D gun )
	{
		var wood = GunKit.Paint( new Color( 0.55f, 0.34f, 0.18f ), 0.65f );
		GunKit.Grip( gun, Purple, Brass );
		GunKit.Hull( gun, new[] { (-2.4f, 1.3f, 1.2f, 1.6f), (0f, 1.9f, 1.6f, 1.8f), (5.5f, 1.6f, 1.3f, 2.0f), (7.2f, 1.0f, 0.9f, 2.4f) }, Iron, 3f, 28, "Frame" );
		foreach ( var y in new[] { -2.4f, 2.4f } ) GunKit.Block( gun, new Vector3( 2.5f, y, 2.0f ), new Vector3( 3.0f, 0.4f, 4.2f ), Iron );
		var winch = new Node3D { Name = "Winch", Position = new Vector3( 2.5f, 0f, 2.4f ) };
		gun.AddChild( winch );
		// The chain drum and its links.
		GunKit.Part( winch, GunKit.Rimmed( 2.2f, 2.2f, 3.6f, 28 ), Brass, Vector3.Zero, null, "Chain Drum" );
		foreach ( var y in new[] { -1f, 1f } ) GunKit.Cap( winch, new Vector3( 0f, y * 1.8f, 0f ), new Vector3( 0f, y, 0f ), 2.9f, 0.3f, Iron, 28 );
		for ( var k = 0; k < 12; k++ )
		{
			var a = k / 12f * MathF.Tau;
			var radial = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			foreach ( var y in new[] { -0.7f, 0.7f } )
			{
				var link = GunKit.Part( winch, new TorusMesh { InnerRadius = 0.22f, OuterRadius = 0.48f, Rings = 12, RingSegments = 6 }, Iron, radial * 2.35f + new Vector3( 0f, y, 0f ), GunKit.Along( radial ), "Link" );
				if ( k % 2 == 1 ) link.Basis = link.Basis * new Basis( Vector3.Up, MathF.PI * 0.5f );
			}
		}
		// The ship's wheel on the near side: a wooden rim, eight spokes through it with turned handles, a brass hub.
		const float W = 2.9f;
		var rim = GunKit.Part( winch, new TorusMesh { InnerRadius = 3.0f, OuterRadius = 3.6f, Rings = 36, RingSegments = 10 }, wood, new Vector3( 0f, W, 0f ), null, "Wheel" );
		GunKit.Part( winch, new TorusMesh { InnerRadius = 3.15f, OuterRadius = 3.45f, Rings = 36, RingSegments = 8 }, Brass, new Vector3( 0f, W + 0.2f, 0f ), null, "Wheel Band" );
		GunKit.Cap( winch, new Vector3( 0f, 1.8f, 0f ), Vector3.Up, 1.1f, W - 1.6f, Brass, 20 );
		for ( var k = 0; k < 8; k++ )
		{
			var a = k / 8f * MathF.Tau + MathF.PI / 8f;
			var dir = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			GunKit.Strut( winch, new Vector3( 0f, W, 0f ) + dir * 0.8f, new Vector3( 0f, W, 0f ) + dir * 3.4f, 0.24f, wood, 10 );
			GunKit.Strut( winch, new Vector3( 0f, W, 0f ) + dir * 3.6f, new Vector3( 0f, W, 0f ) + dir * 4.6f, 0.36f, wood, 12 );
			GunKit.Ball( winch, new Vector3( 0f, W, 0f ) + dir * 4.7f, 0.42f, wood );
		}
		GunKit.Barrel( gun, new Vector3( 7.4f, 0f, 2.4f ), 1.0f, 0.9f, Brass, 0.8f, 18 );
		var head = new Node3D { Name = "Anchor Head", Position = new Vector3( 8f, 0f, 2.4f ) };
		gun.AddChild( head );
		BuildAnchor( head, 1.2f );
	}

	/// <summary>
	/// A ship's anchor laid along +X from its ring (gun inches, scaled by `s`): the shank, the stock across it, the crown
	/// at the front and two curved arms with flukes sweeping back, crusted with barnacles.
	/// </summary>
	public static void BuildAnchor( Node3D at, float s )
	{
		GunKit.Part( at, new TorusMesh { InnerRadius = 0.6f * s, OuterRadius = 1.2f * s, Rings = 20, RingSegments = 10 }, Iron, Vector3.Zero, new Basis( Vector3.Right, MathF.PI * 0.5f ) );
		GunKit.Barrel( at, new Vector3( 6f * s, 0f, 0f ), 0.7f * s, 10f * s, Iron, 0.85f * s, 10 );
		GunKit.Block( at, new Vector3( 2.2f * s, 0f, 0f ), new Vector3( 0.8f * s, 7f * s, 0.8f * s ), Iron );
		GunKit.Ball( at, new Vector3( 11.2f * s, 0f, 0f ), 1.2f * s, Iron );
		foreach ( var side in new[] { 1f, -1f } )
		{
			var prev = new Vector3( 11.2f * s, 0f, 0f );
			for ( var k = 1; k <= 4; k++ )
			{
				var a = k / 4f * MathF.PI * 0.55f;
				var p = new Vector3( 11.2f * s - MathF.Sin( a ) * 3.2f * s, 0f, side * (1f - MathF.Cos( a )) * 4.6f * s + side * 0.4f * s );
				GunKit.Strut( at, prev, p, 0.55f * s, Iron, 8 );
				prev = p;
			}
			GunKit.Spike( at, prev + new Vector3( 1.2f * s, 0f, side * 0.6f * s ), prev + new Vector3( -2.2f * s, 0f, side * 0.4f * s ), 1.1f * s, Iron, 4 );
		}
		for ( var k = 0; k < 7; k++ ) GunKit.Ball( at, new Vector3( (3f + k * 1.2f) * s, ((k * 37) % 5 - 2) * 0.25f * s, ((k * 53) % 3 - 1) * 0.6f * s ), (0.35f + (k % 3) * 0.12f) * s, Barnacle );
		Rust( at, s );
	}

	public static StandardMaterial3D RustPaint => GunKit.Paint( KrakenFx.Rust, 0.95f );
	public static StandardMaterial3D RustDark => GunKit.Paint( KrakenFx.RustDark, 0.95f );

	/// <summary>
	/// Small rust spots on the anchor (user's ask 12/10): low caps of a ball sunk into the iron (the shank, the stock,
	/// the crown and both arms), two shades of rust.
	/// </summary>
	static void Rust( Node3D at, float s )
	{
		void Spot( Vector3 surface, Vector3 normal, float r, int k )
		{
			var n = normal.Normalized();
			var cap = GunKit.Ball( at, surface - n * r * 0.6f, r, k % 3 == 0 ? RustDark : RustPaint );
			cap.Name = "Rust";
		}
		// The shank (radius 0.7 to 0.85 along X from 1 to 11).
		var shank = new (float x, float a)[] { (2.6f, 0.4f), (4.3f, 2.5f), (5.6f, 4.4f), (7.4f, 1.3f), (9.1f, 3.6f), (10.2f, 5.6f) };
		for ( var k = 0; k < shank.Length; k++ )
		{
			var (x, a) = shank[k];
			var radius = MathX.Lerp( 0.7f, 0.85f, (x - 1f) / 10f );
			var n = new Vector3( 0f, MathF.Cos( a ), MathF.Sin( a ) );
			Spot( new Vector3( x * s, 0f, 0f ) + n * radius * s, n, (0.28f + (k % 2) * 0.1f) * s, k );
		}
		// The stock and the crown.
		Spot( new Vector3( 2.6f * s, 2.4f * s, 0.1f * s ), Vector3.Right, 0.3f * s, 1 );
		Spot( new Vector3( 2.2f * s, -2.9f * s, 0.4f * s ), Vector3.Back, 0.26f * s, 3 );
		Spot( new Vector3( 11.2f * s, 0f, 0f ) + new Vector3( 0.5f, 0.85f, 0.2f ).Normalized() * 1.2f * s, new Vector3( 0.5f, 0.85f, 0.2f ), 0.36f * s, 2 );
		// One on each arm, part way round its curve.
		foreach ( var side in new[] { 1f, -1f } )
		{
			var a = 2.5f / 4f * MathF.PI * 0.55f;
			var p = new Vector3( 11.2f * s - MathF.Sin( a ) * 3.2f * s, 0f, side * (1f - MathF.Cos( a )) * 4.6f * s + side * 0.4f * s );
			var n = new Vector3( 0f, side, 0.3f * side );
			Spot( p + n.Normalized() * 0.55f * s, n, 0.27f * s, side > 0f ? 4 : 0 );
		}
	}

	/// <summary>
	/// Poses a Kraken-Bot model (the first person one or the one in the robot's hands): the drum turns a notch with each stake, the stake shows when one is loaded, the anchor leaves the grip
	/// while it is out on its chain and the winch spins as the chain pays out.
	/// </summary>
	public static void Pose( PlayerWeapon weapon, Node3D root )
	{
		if ( root is null || !GodotObject.IsInstanceValid( root ) ) return;
		var now = (float)Clock.Now;
		if ( weapon.OctoGun )
		{
			if ( root.FindChild( "Drum", true, false ) is Node3D drum ) drum.Rotation = new Vector3( weapon.DrumTurn, 0f, 0f );
			if ( root.FindChild( "Stake", true, false ) is Node3D stake ) stake.Visible = false;   // the tentacle fills the mouth now (12/4); stakes are counted on the HUD
		}
		if ( weapon.Anchor )
		{
			if ( root.FindChild( "Anchor Head", true, false ) is Node3D head ) head.Visible = !weapon.AnchorOut;
			if ( root.FindChild( "Winch", true, false ) is Node3D winch ) winch.Rotation = new Vector3( 0f, weapon.WinchTurn, 0f );
		}
	}
}

/// <summary>
/// A mechanical tentacle drawn in the water (the swat's lash, an eruption's, the squeeze's arm, Call of the Deep): a chain
/// of tapering maroon segments with pale suckers down one side, laid along any curve each frame.
/// </summary>
public partial class KrakenTentacle : Node3D
{
	int pieces = 16;
	MeshInstance3D[] segs, suckers;
	static CylinderMesh segMesh;
	static SphereMesh suckerMesh;
	Vector3[] pts;

	/// <summary> How many pieces it is laid in (a long wrap needs more). </summary>
	public int Pieces => pieces;

	public static KrakenTentacle Make( Node parent, string name = "Tentacle", int pieces = 16 )
	{
		segMesh ??= new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 10, Rings = 1 };
		suckerMesh ??= new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 8, Rings = 4 };
		var t = new KrakenTentacle { Name = name, TopLevel = true, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };   // placed every frame (interpolated, it shook as the robot walked)
		t.pieces = Math.Max( 2, pieces );
		t.segs = new MeshInstance3D[t.pieces];
		t.suckers = new MeshInstance3D[t.pieces];
		t.pts = new Vector3[t.pieces + 1];
		parent.AddChild( t );
		for ( var i = 0; i < t.pieces; i++ )
		{
			t.segs[i] = new MeshInstance3D { Mesh = segMesh, MaterialOverride = i % 3 == 2 ? KrakenModels.Brass : KrakenModels.Hide, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			t.suckers[i] = new MeshInstance3D { Mesh = suckerMesh, MaterialOverride = KrakenModels.Pale, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			t.AddChild( t.segs[i] );
			t.AddChild( t.suckers[i] );
		}
		t.Visible = false;
		return t;
	}

	/// <summary> Lays it along a quadratic curve from `a` (the root) bowing through `bow` to `b` (the tip). </summary>
	public void Curve( Vector3 a, Vector3 bow, Vector3 b, float rootRadius, float tipRadius, float wiggle = 0f )
	{
		var now = (float)Clock.Now;
		var side = (b - a).Cross( Vector3.Up ).SafeNormal();
		if ( side == Vector3.Zero ) side = Vector3.Right;
		for ( var i = 0; i <= pieces; i++ )
		{
			var t = i / (float)pieces;
			var u = 1f - t;
			pts[i] = u * u * a + 2f * u * t * bow + t * t * b + side * MathF.Sin( t * 9f - now * 12f ) * wiggle * t;
		}
		Lay( pts, rootRadius, tipRadius );
	}

	/// <summary>
	/// Lays it through the given points (Pieces + 1 of them), full thickness up to `holdUntil` of the way along, then
	/// tapering to the tip. Suckers go on the side facing `inward` when it is given (a wrap's, against the body).
	/// </summary>
	public void Lay( Vector3[] points, float rootRadius, float tipRadius, float holdUntil = 0f, Vector3[] inward = null )
	{
		Visible = true;
		for ( var i = 0; i < pieces; i++ )
		{
			var from = points[i];
			var to = points[i + 1];
			var axis = to - from;
			var length = axis.Length();
			var along = (i + 0.5f) / pieces;
			var r = along <= holdUntil ? rootRadius : MathX.Lerp( rootRadius, tipRadius, (along - holdUntil) / MathF.Max( 1e-3f, 1f - holdUntil ) );
			if ( length < 1e-4f ) { segs[i].Visible = suckers[i].Visible = false; continue; }
			segs[i].Visible = suckers[i].Visible = true;
			var dir = axis / length;
			var turn = GunKit.Along( dir );
			segs[i].GlobalTransform = new Transform3D( turn * Basis.FromScale( new Vector3( r, length * 1.15f + r * 0.3f, r ) ), (from + to) * 0.5f );
			// A sucker on the under side of each piece (the side facing down the curve's bend), or against the body.
			var under = inward is not null ? (inward[i] - dir * inward[i].Dot( dir )).SafeNormal() : (turn * Vector3.Back).SafeNormal();
			suckers[i].GlobalTransform = new Transform3D( Basis.FromScale( Vector3.One * r * 0.45f ), (from + to) * 0.5f + under * r * 0.8f );
		}
	}

	public new void Hide() => Visible = false;
}

/// <summary> The anchor out in the water on its chain (the flail's swing and cast, Sunken Ship). </summary>
public partial class KrakenFlail : Node3D
{
	const int Links = 18;
	Node3D anchor;
	readonly MeshInstance3D[] links = new MeshInstance3D[Links];
	public static readonly float AnchorScale = 0.055f;   // metres per gun inch: a 0.75 m anchor

	public static KrakenFlail Make( Node parent )
	{
		var f = new KrakenFlail { Name = "Kraken Flail", TopLevel = true, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
		parent.AddChild( f );
		f.anchor = new Node3D { Name = "Anchor", TopLevel = true };
		f.AddChild( f.anchor );
		// The anchor node's own frame is gun space (X along the anchor, Z up); the body just scales inches to metres.
		var body = new Node3D { Name = "Body", Basis = Basis.FromScale( Vector3.One * AnchorScale ) };
		f.anchor.AddChild( body );
		KrakenModels.BuildAnchor( body, 1f );
		var mesh = new TorusMesh { InnerRadius = 0.025f, OuterRadius = 0.05f, Rings = 8, RingSegments = 5 };
		for ( var i = 0; i < Links; i++ )
		{
			f.links[i] = new MeshInstance3D { Mesh = mesh, MaterialOverride = KrakenModels.Iron, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
			f.AddChild( f.links[i] );
		}
		f.Visible = false;
		return f;
	}

	/// <summary> The anchor at `at` heading along `heading` (its crown leads), the chain from `hand` sagging to it. </summary>
	public void Place( Vector3 hand, Vector3 at, Vector3 heading )
	{
		Visible = true;
		heading = heading.SafeNormal();
		if ( heading == Vector3.Zero ) heading = (at - hand).SafeNormal();
		if ( heading == Vector3.Zero ) heading = Vector3.Forward;
		// Gun space +X is the anchor's length: turn +X onto the heading, +Z as near up as it goes.
		var up = (Vector3.Up - heading * heading.Dot( Vector3.Up )).SafeNormal();
		if ( up == Vector3.Zero ) up = Vector3.Back;
		anchor.GlobalTransform = new Transform3D( new Basis( heading, heading.Cross( up ) * -1f, up ), at - heading * 0.05f );
		var span = hand.DistanceTo( at );
		for ( var i = 0; i < Links; i++ )
		{
			var t = (i + 0.5f) / Links;
			var p = hand.Lerp( at, t ) + Vector3.Down * MathF.Sin( t * MathF.PI ) * MathF.Min( 0.35f, span * 0.06f );
			var along = (at - hand).SafeNormal();
			if ( along == Vector3.Zero ) along = Vector3.Forward;
			var turn = GunKit.Along( along ) * new Basis( Vector3.Up, i % 2 == 0 ? 0f : MathF.PI * 0.5f ) * new Basis( Vector3.Right, MathF.PI * 0.5f );
			links[i].GlobalTransform = new Transform3D( turn, p );
		}
	}

	public new void Hide() => Visible = false;
}
