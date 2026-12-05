using Godot;

/// <summary>
/// The main menu's sign (user's ask, and the game's name): a close-up of a weathered NO DUMPING sign on a pier post, the dock behind
/// it to the right. Enamel board, a red border and header, rusty bolts with streaks, alien goo oozing over the top edge. The menu's
/// buttons are painted on its face (<see cref="MainMenu"/> lays them over <see cref="FaceCorners"/>). Built in code, held in front of
/// the menu camera with a slow sway.
/// </summary>
public partial class NoDumpingSign : Node3D
{
	public const float Width = 1.15f, Height = 1.6f;
	/// <summary> The header band at the top (the rest of the face is for the menu). </summary>
	public const float Header = 0.42f;
	static readonly Color Enamel = new( 0.93f, 0.9f, 0.8f ), Red = new( 0.78f, 0.1f, 0.08f ), Rust = new( 0.45f, 0.24f, 0.1f ), Wood = new( 0.36f, 0.25f, 0.16f );
	static readonly Color Goo = new( 0.45f, 1f, 0.3f );
	Node3D board;
	readonly List<MeshInstance3D> drips = new();
	float time;
	/// <summary> A sunken copy out on the sea floor (issue #60): dirtier enamel, less glow, and the drips run on their own. </summary>
	bool sunk;

	public static NoDumpingSign Make( Node parent )
	{
		var s = new NoDumpingSign { Name = "No Dumping Sign" };
		parent.AddChild( s );
		s.Build();
		return s;
	}

	static StandardMaterial3D Mat( Color c, float rough = 0.8f, float metal = 0f, float glow = 0f ) => new()
	{
		AlbedoColor = c, Roughness = rough, Metallic = metal,
		EmissionEnabled = glow > 0f, Emission = c, EmissionEnergyMultiplier = glow,
	};

	MeshInstance3D Box( Node3D on, Vector3 size, Vector3 at, StandardMaterial3D mat, Vector3 rot = default )
	{
		var m = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = at, Rotation = rot };
		on.AddChild( m );
		return m;
	}

	void Build()
	{
		board = new Node3D { Name = "Board", Rotation = new Vector3( 0f, 0f, -0.035f ) };
		AddChild( board );
		// A little glow of their own, so the enamel stays cream and the red stays red at night (filmed: both went brown).
		var enamel = sunk ? Mat( Grime, 0.85f, 0f, 0.12f ) : Mat( Enamel, 0.55f, 0f, 0.45f );
		var red = sunk ? Mat( Red.Darkened( 0.25f ), 0.85f, 0f, 0.12f ) : Mat( Red, 0.6f, 0f, 0.3f );
		var rust = Mat( Rust, 0.9f );
		var dark = Mat( new Color( 0.2f, 0.2f, 0.22f ), 0.4f, 0.6f );
		// The board and its red border.
		Box( board, new Vector3( Width, Height, 0.04f ), Vector3.Zero, enamel );
		var b = 0.05f;
		Box( board, new Vector3( Width, b, 0.05f ), new Vector3( 0f, Height * 0.5f - b * 0.5f, 0.005f ), red );
		Box( board, new Vector3( Width, b, 0.05f ), new Vector3( 0f, -Height * 0.5f + b * 0.5f, 0.005f ), red );
		Box( board, new Vector3( b, Height, 0.05f ), new Vector3( -Width * 0.5f + b * 0.5f, 0f, 0.005f ), red );
		Box( board, new Vector3( b, Height, 0.05f ), new Vector3( Width * 0.5f - b * 0.5f, 0f, 0.005f ), red );
		// The header: a red band, white letters.
		var top = Height * 0.5f - b;
		Box( board, new Vector3( Width - b * 2f, Header, 0.045f ), new Vector3( 0f, top - Header * 0.5f, 0.004f ), red );
		Words( "NO DUMPING", new Vector3( 0f, top - Header * 0.42f, 0.03f ), 0.0034f, Enamel, UiStyle.Display, 48 );
		Words( "VIOLATORS WILL BE LIQUIDATED", new Vector3( 0f, top - Header * 0.83f, 0.03f ), 0.0011f, Enamel, UiStyle.LabelBold, 48 );
		// Bolts, each bleeding a rust streak down the enamel.
		foreach ( var (x, y) in new[] { (-1f, 1f), (1f, 1f), (-1f, -1f), (1f, -1f) } )
		{
			var at = new Vector3( x * (Width * 0.5f - 0.09f), y * (Height * 0.5f - 0.09f), 0.03f );
			var bolt = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.025f, Height = 0.02f, RadialSegments = 8 }, MaterialOverride = dark, Position = at, Rotation = new Vector3( MathF.PI / 2f, 0f, 0f ) };
			board.AddChild( bolt );
			Box( board, new Vector3( 0.016f, 0.14f, 0.002f ), at + new Vector3( 0.004f, -0.09f, -0.008f ), rust );
		}
		// Rust streaks and blooms on the face (never over the words area much).
		var rng = new RandomNumberGenerator { Seed = 7 };
		for ( var i = 0; i < 9; i++ )
		{
			var x = rng.RandfRange( -Width * 0.45f, Width * 0.45f );
			var y = rng.RandfRange( -Height * 0.48f, Height * 0.42f );
			var tall = rng.RandfRange( 0.05f, 0.2f );
			var m = Mat( Rust with { A = rng.RandfRange( 0.35f, 0.7f ) }, 0.9f );
			m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
			var edge = MathF.Abs( x ) > Width * 0.36f || y < -Height * 0.4f;
			if ( !edge ) continue;
			Box( board, new Vector3( rng.RandfRange( 0.01f, 0.03f ), tall, 0.002f ), new Vector3( x, y, 0.0225f ), m );
		}
		// A bent, chipped corner (bottom right): a dark chip and a curl.
		Box( board, new Vector3( 0.12f, 0.08f, 0.046f ), new Vector3( Width * 0.5f - 0.05f, -Height * 0.5f + 0.03f, 0f ), dark, new Vector3( 0f, 0f, 0.5f ) );
		// The post behind it, down out of view, with a band of rope.
		var post = new MeshInstance3D { Name = "Post", Mesh = new CylinderMesh { TopRadius = 0.11f, BottomRadius = 0.13f, Height = 4f, RadialSegments = 10 }, MaterialOverride = Mat( Wood, 0.95f ), Position = new Vector3( 0.05f, -1.3f, -0.15f ) };
		board.AddChild( post );
		var rope = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.12f, OuterRadius = 0.17f, Rings = 16, RingSegments = 6 }, MaterialOverride = Mat( new Color( 0.7f, 0.6f, 0.4f ), 0.95f ), Position = new Vector3( 0.05f, -Height * 0.5f - 0.12f, -0.15f ) };
		board.AddChild( rope );
		// Alien goo oozing over the top edge, a few drips running down.
		var goo = Mat( Goo, 0.3f, 0f, 0.8f );
		// A lumpy run of goo along the left of the top edge, spilling over the front in drips of different lengths.
		for ( var i = 0; i < 7; i++ )
		{
			var x = -Width * 0.46f + i * 0.075f + rng.RandfRange( -0.02f, 0.02f );
			var r = rng.RandfRange( 0.025f, 0.045f ) * (1f - i * 0.08f);
			var blob = new MeshInstance3D { Mesh = new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 10, Rings = 5 }, MaterialOverride = goo, Position = new Vector3( x, Height * 0.5f + 0.005f, 0.015f ), Scale = new Vector3( 1.5f, 0.75f, 1.1f ) };
			board.AddChild( blob );
			if ( i % 3 == 2 ) continue;
			var drip = new MeshInstance3D { Mesh = new CapsuleMesh { Radius = r * 0.35f, Height = rng.RandfRange( 0.06f, 0.16f ), RadialSegments = 8, Rings = 3 }, MaterialOverride = goo, Position = new Vector3( x, Height * 0.5f - 0.05f, 0.03f ) };
			board.AddChild( drip );
			drips.Add( drip );
		}
	}

	void Words( string text, Vector3 at, float pixel, Color colour, Font font, int size )
	{
		var l = new Label3D { Text = text, Font = font, FontSize = size, PixelSize = pixel, Modulate = sunk ? colour.Darkened( 0.35f ) : colour, Position = at, OutlineSize = 0, Shaded = false, DoubleSided = false };
		board.AddChild( l );
	}

	/// <summary> The four corners of the face under the header (top left, top right, bottom right, bottom left), in the world. </summary>
	public Vector3[] FaceCorners()
	{
		var b = 0.07f;
		var top = Height * 0.5f - 0.05f - Header - 0.02f;
		var bottom = -Height * 0.5f + b;
		var x = Width * 0.5f - b;
		return new[] { board.ToGlobal( new Vector3( -x, top, 0.03f ) ), board.ToGlobal( new Vector3( x, top, 0.03f ) ), board.ToGlobal( new Vector3( x, bottom, 0.03f ) ), board.ToGlobal( new Vector3( -x, bottom, 0.03f ) ) };
	}

	/// <summary> Held in front of the camera: down to the left, turned a little toward the dock, with a slow sway. </summary>
	public void Hold( Transform3D camera, float dt )
	{
		var b = camera.Basis.Orthonormalized();
		var at = camera.Origin + b * new Vector3( -0.62f + 0.01f * MathF.Sin( time * 0.6f ), -0.05f + 0.012f * MathF.Sin( time * 0.83f ), -2.15f );
		var turn = new Basis( Vector3.Up, 0.16f + 0.012f * MathF.Sin( time * 0.5f ) ) * new Basis( Vector3.Right, -0.03f );
		GlobalTransform = new Transform3D( b * turn, at );
		Drip( dt );
	}

	public override void _Process( double delta )
	{
		if ( sunk ) Drip( (float)delta );
	}

	/// <summary> The drips creep down and start again. </summary>
	void Drip( float dt )
	{
		time += dt;
		for ( var i = 0; i < drips.Count; i++ )
		{
			var u = (time * 0.05f + i * 0.37f) % 1f;
			drips[i].Scale = new Vector3( 1f, 0.6f + 1.4f * u, 1f );
			drips[i].Position = drips[i].Position with { Y = Height * 0.5f - 0.05f - 0.09f * u };
		}
	}
}
