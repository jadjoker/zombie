using Godot;

/// <summary>
/// Bits of the alien trash a mutated mob grew round, spilled with its gore (issues #56, #57: the story is that the
/// aliens' trash made the sea's mobs evolve): a battery, bottle caps, a crushed can, sea glass chips. Each flips out,
/// drifts down rocking and lies on the floor a while, then sinks away. Built once per kind and shared; at most `Max`
/// lie about at once (the oldest goes first).
/// </summary>
public partial class TrashBits : Node3D
{
	public enum Kind { Battery, BottleCap, Can, Glass }
	public const int Max = 24;
	const float Life = 14f;
	static readonly List<TrashBits> live = new();
	public static int Spilled;

	Vector3 velocity;
	float age, spin, settleY;

	/// <summary> Spills one of each kind given (plus a couple of extra caps or chips) out of `at`, thrown along `away`. </summary>
	public static void Spill( Node scene, Vector3 at, Vector3 away, params Kind[] kinds )
	{
		if ( scene is null ) return;
		foreach ( var k in kinds ) One( scene, at, away, k );
		var extra = kinds.Contains( Kind.Glass ) ? Kind.Glass : Kind.BottleCap;
		for ( var i = 0; i < 2; i++ ) One( scene, at, away, extra );
	}

	static void One( Node scene, Vector3 at, Vector3 away, Kind kind )
	{
		while ( live.Count >= Max ) { var old = live[0]; live.RemoveAt( 0 ); if ( IsInstanceValid( old ) ) old.QueueFree(); }
		var t = new TrashBits { Name = $"Trash {kind}" };
		t.AddChild( Model( kind ) );
		scene.AddChild( t );
		t.GlobalPosition = at + Rng.InSphere( 0.2f );
		t.Rotation = new Vector3( Rng.Float( 0f, MathF.Tau ), Rng.Float( 0f, MathF.Tau ), Rng.Float( 0f, MathF.Tau ) );
		t.velocity = (away.Flat().SafeNormal() * 1.5f + Rng.InSphere( 1f ) * 2.5f) with { Y = Rng.Float( 2f, 4f ) };
		t.spin = Rng.Float( 4f, 9f ) * (Rng.Float() < 0.5f ? -1f : 1f);
		t.settleY = kind == Kind.Can ? 0.05f : 0.02f;
		live.Add( t );
		Spilled++;
	}

	public override void _ExitTree() => live.Remove( this );

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		var floor = SeaTerrain.HeightAt( GlobalPosition.X, GlobalPosition.Z ) + settleY;
		if ( age > Life ) floor -= (age - Life) * 0.3f;   // sinks into the sand at the end
		if ( GlobalPosition.Y > floor + 0.01f && age <= Life )
		{
			// Underwater: it slows fast and rocks down.
			velocity += Vector3.Down * 3f * dt;
			velocity = velocity.Lerp( velocity with { X = 0f, Z = 0f }, dt * 1.2f );
			velocity.Y = MathF.Max( velocity.Y, -1.6f );
			GlobalPosition += velocity * dt;
			spin = MathX.Approach( spin, 0f, dt * 3f );
			Rotation += new Vector3( spin * 0.6f, spin, spin * 0.3f ) * dt;
		}
		else
		{
			GlobalPosition = GlobalPosition with { Y = floor };
			Rotation = Rotation.Lerp( Rotation with { X = 0f, Z = 0f }, MathF.Min( 1f, dt * 6f ) );
		}
		if ( age > Life + 1.5f ) QueueFree();
	}

	static readonly Dictionary<Kind, Node3D> models = new();

	/// <summary> A copy of a kind's model (built once, then duplicated). </summary>
	static Node3D Model( Kind kind )
	{
		if ( !models.TryGetValue( kind, out var m ) || !IsInstanceValid( m ) ) models[kind] = m = Build( kind );
		return (Node3D)m.Duplicate();
	}

	static Node3D Build( Kind kind )
	{
		var root = new Node3D { Name = kind.ToString() };
		var neon = Sculpt.Glow( new Color( 0.35f, 1f, 0.35f ), 2.5f );
		switch ( kind )
		{
			case Kind.Battery:
			{
				// A fat cell: a black and copper can, a brass nub, neon green leaking from a split.
				var black = Sculpt.Paint( new Color( 0.08f, 0.08f, 0.09f ), 0.4f );
				var copper = Sculpt.Paint( new Color( 0.85f, 0.45f, 0.2f ), 0.35f, 0.7f );
				var brass = Sculpt.Paint( new Color( 0.85f, 0.7f, 0.3f ), 0.3f, 0.8f );
				SmoothKit.Tube( root, new Vector3( 0f, -0.09f, 0f ), new Vector3( 0f, 0.02f, 0f ), 0.045f, 0.045f, black, "Cell" );
				SmoothKit.Tube( root, new Vector3( 0f, 0.02f, 0f ), new Vector3( 0f, 0.09f, 0f ), 0.045f, 0.045f, copper, "Cell Top" );
				SmoothKit.Tube( root, new Vector3( 0f, 0.09f, 0f ), new Vector3( 0f, 0.11f, 0f ), 0.016f, 0.016f, brass, "Nub" );
				Sculpt.Blob( root, new Vector3( 0.04f, -0.03f, 0f ), new Vector3( 0.012f, 0.05f, 0.02f ), neon, name: "Leak" );
				break;
			}
			case Kind.BottleCap:
			{
				// A crimped cap: a flat disc and a ring of little teeth, red or blue.
				var paint = Sculpt.Paint( Rng.Float() < 0.5f ? new Color( 0.85f, 0.15f, 0.12f ) : new Color( 0.15f, 0.35f, 0.85f ), 0.35f, 0.6f );
				SmoothKit.Tube( root, Vector3.Zero, new Vector3( 0f, 0.012f, 0f ), 0.04f, 0.04f, paint, "Cap" );
				for ( var i = 0; i < 10; i++ )
				{
					var a = i * MathF.Tau / 10f;
					Sculpt.Blob( root, new Vector3( MathF.Cos( a ) * 0.042f, 0.004f, MathF.Sin( a ) * 0.042f ), new Vector3( 0.01f, 0.012f, 0.01f ), paint, name: "Crimp" );
				}
				break;
			}
			case Kind.Can:
			{
				// A crushed soda can: squashed in the middle, a silver top, a neon green label stripe.
				var tin = Sculpt.Paint( new Color( 0.75f, 0.77f, 0.8f ), 0.25f, 0.9f );
				var label = Sculpt.Paint( new Color( 0.75f, 0.1f, 0.35f ), 0.5f );
				SmoothKit.Tube( root, new Vector3( 0f, -0.08f, 0f ), new Vector3( 0f, -0.02f, 0f ), 0.05f, 0.035f, label, "Can Bottom" );
				SmoothKit.Tube( root, new Vector3( 0f, -0.02f, 0f ), new Vector3( 0.015f, 0.04f, 0f ), 0.035f, 0.05f, label, "Can Top" );
				SmoothKit.Tube( root, new Vector3( 0.015f, 0.04f, 0f ), new Vector3( 0.015f, 0.055f, 0f ), 0.05f, 0.045f, tin, "Lid" );
				Sculpt.Blob( root, new Vector3( 0.05f, -0.05f, 0f ), new Vector3( 0.006f, 0.025f, 0.03f ), neon, name: "Stripe" );
				break;
			}
			case Kind.Glass:
			{
				// A chip of frosted sea glass, green with a faint glow.
				var glass = new StandardMaterial3D { AlbedoColor = new Color( 0.45f, 0.85f, 0.55f, 0.75f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.35f, EmissionEnabled = true, Emission = new Color( 0.2f, 0.8f, 0.3f ), EmissionEnergyMultiplier = 0.6f };
				Sculpt.Cone( root, Vector3.Zero, new Vector3( 0.03f, 0.02f, 0.06f ), 0.035f, glass, 4, "Glass Chip" );
				break;
			}
		}
		return root;
	}
}
