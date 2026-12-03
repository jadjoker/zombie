using Godot;

/// <summary>
/// The Kraken-Bot's models (issue #52), built in code in gun space (inches, +X along the barrel, +Z up): the Octopus Gun
/// (a drum body with six mechanical tentacles curled under the muzzle and a loaded spiked stake) and the Anchor Flail (a
/// brass winch grip with a barnacled ship's anchor on a chain). The world tentacle (`KrakenTentacle`) and the flail
/// anchor in the water (`KrakenFlail`) are drawn here too. `Pose` moves both the first person model and the one in the
/// robot's hands in third person, so the two views match.
/// </summary>
public static class KrakenModels
{
	public static readonly Vector3 GunMuzzle = new( 17f, 0f, 2.2f ), AnchorMuzzle = new( 8f, 0f, 2.4f );
	const int Arms = 6;

	public static StandardMaterial3D Hide => GunKit.Paint( KrakenFx.Maroon, 0.55f );
	public static StandardMaterial3D Pale => GunKit.Paint( KrakenFx.Sucker, 0.5f );
	public static StandardMaterial3D Brass => GunKit.Paint( KrakenFx.Brass, 0.3f, 0.8f );
	public static StandardMaterial3D Purple => GunKit.Paint( KrakenFx.Purple, 0.5f );
	public static StandardMaterial3D Glow => GunKit.Paint( KrakenFx.Teal, 0.2f, 0f, 2.2f );
	public static StandardMaterial3D Iron => GunKit.Paint( KrakenFx.Iron, 0.7f, 0.5f );
	public static StandardMaterial3D Barnacle => GunKit.Paint( KrakenFx.BarnacleColour, 0.9f );

	public static void OctopusGun( Node3D gun )
	{
		// The grip and a brass trigger guard, a maroon drum body with teal glow rings and a glass window.
		GunKit.Box( gun, new Vector3( -0.6f, 0f, -3.8f ), new Vector3( 2.8f, 2.4f, 7.4f ), Purple, 16f );
		GunKit.Box( gun, new Vector3( 1.6f, 0f, -1.6f ), new Vector3( 3.2f, 0.5f, 0.4f ), Brass );
		GunKit.AlongX( gun, new Vector3( -3.2f, 0f, 2.4f ), 1.2f, 4f, Purple, 1.5f, 14 );
		var drum = new Node3D { Name = "Drum", Position = new Vector3( 6f, 0f, 2.4f ) };
		gun.AddChild( drum );
		GunKit.AlongX( drum, Vector3.Zero, 3f, 8f, Hide, 3f, 22 );
		for ( var i = -1; i <= 1; i++ ) GunKit.AlongX( drum, new Vector3( i * 2.6f, 0f, 0f ), 3.15f, 0.5f, i == 0 ? Glow : Brass, 3.15f, 22 );
		for ( var k = 0; k < 6; k++ )
		{
			// Sucker rings painted round the drum.
			var a = k / 6f * MathF.Tau;
			GunKit.Ball( drum, new Vector3( -1.3f + (k % 2) * 2.6f, MathF.Cos( a ) * 2.95f, MathF.Sin( a ) * 2.95f ), 0.55f, Pale );
		}
		// The muzzle: a brass mouth ring with the stake in it.
		GunKit.AlongX( gun, new Vector3( 11f, 0f, 2.4f ), 2.2f, 2f, Brass, 1.8f, 18 );
		var stake = new Node3D { Name = "Stake", Position = new Vector3( 12f, 0f, 2.4f ) };
		gun.AddChild( stake );
		BuildStake( stake, 1f );
		// Six tentacles curled under and round the muzzle, like a squid's mouth: each a chain of joints it can curl.
		var arms = new Node3D { Name = "Tentacles", Position = new Vector3( 11.5f, 0f, 2.4f ) };
		gun.AddChild( arms );
		for ( var i = 0; i < Arms; i++ )
		{
			var a = MathF.PI * 0.5f + (i - (Arms - 1) * 0.5f) / Arms * MathF.PI * 1.5f;   // round the bottom and sides
			var root = new Node3D { Name = $"Arm {i}", Position = new Vector3( 0f, MathF.Cos( a ) * 2f, -MathF.Sin( a ) * 2f ), Rotation = new Vector3( a - MathF.PI * 0.5f, 0f, 0f ) };
			arms.AddChild( root );
			var parent = root;
			for ( var j = 0; j < 4; j++ )
			{
				var r = 0.75f * (1f - j * 0.2f);
				var joint = new Node3D { Name = $"Joint {j}", Position = j == 0 ? Vector3.Zero : new Vector3( 1.8f, 0f, 0f ) };
				parent.AddChild( joint );
				GunKit.AlongX( joint, new Vector3( 0.9f, 0f, 0f ), r, 1.8f, Hide, r * 0.85f, 10 );
				GunKit.Ball( joint, new Vector3( 0.9f, 0f, -r * 0.8f ), r * 0.4f, Pale );
				GunKit.Ball( joint, Vector3.Zero, r * 1.05f, Brass );
				parent = joint;
			}
		}
	}

	/// <summary> The spiked stake Eruption fires: a brass-banded spike with a glowing tip (gun inches, scaled by `s`). </summary>
	public static void BuildStake( Node3D at, float s )
	{
		GunKit.AlongX( at, new Vector3( 1.5f * s, 0f, 0f ), 0.6f * s, 3f * s, Iron, 0.6f * s, 10 );
		GunKit.AlongX( at, new Vector3( 0.6f * s, 0f, 0f ), 0.75f * s, 0.4f * s, Brass, 0.75f * s, 10 );
		GunKit.Spike( at, new Vector3( 3f * s, 0f, 0f ), new Vector3( 5.2f * s, 0f, 0f ), 0.7f * s, Glow );
		for ( var k = 0; k < 3; k++ )
		{
			var a = k / 3f * MathF.Tau;
			GunKit.Spike( at, new Vector3( 2.6f * s, MathF.Cos( a ) * 0.5f * s, MathF.Sin( a ) * 0.5f * s ), new Vector3( 1.8f * s, MathF.Cos( a ) * 1.3f * s, MathF.Sin( a ) * 1.3f * s ), 0.25f * s, Iron, 5 );
		}
	}

	public static void AnchorFlail( Node3D gun )
	{
		// A brass winch grip with a coil of chain, and the anchor hanging forward off its ring.
		GunKit.Box( gun, new Vector3( -0.6f, 0f, -3.8f ), new Vector3( 2.8f, 2.4f, 7.4f ), Purple, 16f );
		var winch = new Node3D { Name = "Winch", Position = new Vector3( 2.5f, 0f, 2.4f ) };
		gun.AddChild( winch );
		GunKit.Part( winch, new CylinderMesh { TopRadius = 2.6f, BottomRadius = 2.6f, Height = 3.2f, RadialSegments = 18, Rings = 1 }, Brass, Vector3.Zero );
		for ( var k = 0; k < 8; k++ )
		{
			var a = k / 8f * MathF.Tau;
			GunKit.Box( winch, new Vector3( MathF.Cos( a ) * 2.7f, 0f, MathF.Sin( a ) * 2.7f ), new Vector3( 0.6f, 3.4f, 0.4f ), Iron );
		}
		GunKit.Box( gun, new Vector3( 5.5f, 0f, 2.4f ), new Vector3( 4f, 1f, 1f ), Iron );
		var head = new Node3D { Name = "Anchor Head", Position = new Vector3( 8f, 0f, 2.4f ) };
		gun.AddChild( head );
		BuildAnchor( head, 1f );
	}

	/// <summary>
	/// A ship's anchor laid along +X from its ring (gun inches, scaled by `s`): the shank, the stock across it, the crown
	/// at the front and two curved arms with flukes sweeping back, crusted with barnacles.
	/// </summary>
	public static void BuildAnchor( Node3D at, float s )
	{
		GunKit.Part( at, new TorusMesh { InnerRadius = 0.6f * s, OuterRadius = 1.2f * s, Rings = 12, RingSegments = 6 }, Iron, Vector3.Zero, new Basis( Vector3.Right, MathF.PI * 0.5f ) );
		GunKit.AlongX( at, new Vector3( 6f * s, 0f, 0f ), 0.7f * s, 10f * s, Iron, 0.85f * s, 10 );
		GunKit.Box( at, new Vector3( 2.2f * s, 0f, 0f ), new Vector3( 0.8f * s, 7f * s, 0.8f * s ), Iron );
		GunKit.Ball( at, new Vector3( 11.2f * s, 0f, 0f ), 1.2f * s, Iron );
		foreach ( var side in new[] { 1f, -1f } )
		{
			var prev = new Vector3( 11.2f * s, 0f, 0f );
			for ( var k = 1; k <= 4; k++ )
			{
				var a = k / 4f * MathF.PI * 0.55f;
				var p = new Vector3( 11.2f * s - MathF.Sin( a ) * 3.2f * s, 0f, side * (1f - MathF.Cos( a )) * 4.6f * s + side * 0.4f * s );
				GunKit.Rod( at, prev, p, 0.55f * s, Iron, 8 );
				prev = p;
			}
			GunKit.Spike( at, prev + new Vector3( 1.2f * s, 0f, side * 0.6f * s ), prev + new Vector3( -2.2f * s, 0f, side * 0.4f * s ), 1.1f * s, Iron, 4 );
		}
		for ( var k = 0; k < 7; k++ ) GunKit.Ball( at, new Vector3( (3f + k * 1.2f) * s, ((k * 37) % 5 - 2) * 0.25f * s, ((k * 53) % 3 - 1) * 0.6f * s ), (0.35f + (k % 3) * 0.12f) * s, Barnacle );
	}

	/// <summary>
	/// Poses a Kraken-Bot model (the first person one or the one in the robot's hands): the tentacles curl and lash with
	/// the swat, the drum turns a notch with each stake, the stake shows when one is loaded, the anchor leaves the grip
	/// while it is out on its chain and the winch spins as the chain pays out.
	/// </summary>
	public static void Pose( PlayerWeapon weapon, Node3D root )
	{
		if ( root is null || !GodotObject.IsInstanceValid( root ) ) return;
		var now = (float)Clock.Now;
		if ( weapon.OctoGun )
		{
			if ( root.FindChild( "Tentacles", true, false ) is Node3D arms )
			{
				var lash = weapon.SwatLash;   // -1 to 1 across the swing, 0 at rest
				var wind = weapon.SwatWind;   // 0 to 1, coiled back
				for ( var i = 0; i < Arms; i++ )
				{
					if ( arms.GetNodeOrNull<Node3D>( $"Arm {i}" ) is not { } arm ) continue;
					var curl = 0.35f + 0.12f * MathF.Sin( now * 2.2f + i * 1.3f ) - 0.3f * MathF.Abs( lash ) + 0.45f * wind;
					var sway = 0.1f * MathF.Sin( now * 1.7f + i ) + lash * 0.5f;
					for ( var j = 0; j < 4; j++ )
						if ( arm.FindChild( $"Joint {j}", true, false ) is Node3D joint )
							joint.Rotation = new Vector3( 0f, -curl * (0.5f + 0.25f * j), sway * (j == 0 ? 1f : 0.4f) );
				}
			}
			if ( root.FindChild( "Drum", true, false ) is Node3D drum ) drum.Rotation = new Vector3( weapon.DrumTurn, 0f, 0f );
			if ( root.FindChild( "Stake", true, false ) is Node3D stake ) stake.Visible = weapon.Ammo > 0 && weapon.TimeSinceShot > 0.3f && !weapon.IsReloading;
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
	const int Pieces = 16;
	readonly MeshInstance3D[] segs = new MeshInstance3D[Pieces];
	readonly MeshInstance3D[] suckers = new MeshInstance3D[Pieces];
	static CylinderMesh segMesh;
	static SphereMesh suckerMesh;
	readonly Vector3[] pts = new Vector3[Pieces + 1];

	public static KrakenTentacle Make( Node parent, string name = "Tentacle" )
	{
		segMesh ??= new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 10, Rings = 1 };
		suckerMesh ??= new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 8, Rings = 4 };
		var t = new KrakenTentacle { Name = name, TopLevel = true };
		parent.AddChild( t );
		for ( var i = 0; i < Pieces; i++ )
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
		for ( var i = 0; i <= Pieces; i++ )
		{
			var t = i / (float)Pieces;
			var u = 1f - t;
			pts[i] = u * u * a + 2f * u * t * bow + t * t * b + side * MathF.Sin( t * 9f - now * 12f ) * wiggle * t;
		}
		Lay( pts, rootRadius, tipRadius );
	}

	/// <summary> Lays it through the given points (Pieces + 1 of them), tapering root to tip. </summary>
	public void Lay( Vector3[] points, float rootRadius, float tipRadius )
	{
		Visible = true;
		for ( var i = 0; i < Pieces; i++ )
		{
			var from = points[i];
			var to = points[i + 1];
			var axis = to - from;
			var length = axis.Length();
			var r = MathX.Lerp( rootRadius, tipRadius, (i + 0.5f) / Pieces );
			if ( length < 1e-4f ) { segs[i].Visible = suckers[i].Visible = false; continue; }
			segs[i].Visible = suckers[i].Visible = true;
			var dir = axis / length;
			var turn = GunKit.Along( dir );
			segs[i].GlobalTransform = new Transform3D( turn * Basis.FromScale( new Vector3( r, length * 1.15f, r ) ), (from + to) * 0.5f );
			// A sucker on the under side of each piece (the side facing down the curve's bend).
			var under = (turn * Vector3.Back).SafeNormal();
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
		var f = new KrakenFlail { Name = "Kraken Flail", TopLevel = true };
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
