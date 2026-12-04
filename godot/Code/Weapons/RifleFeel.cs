using Godot;

/// <summary>
/// The rifle's shot, made to feel better (user's ask 12/4, "make it look and feel better to shoot"): a bright tracer
/// from the muzzle to where the round lands, a brass casing flipping out of the right side of the gun, and every shot
/// pitched a touch differently so held fire doesn't drone.
/// </summary>
public static class RifleFeel
{
	static StandardMaterial3D tracer, brass;
	static readonly BoxMesh TracerMesh = new() { Size = new Vector3( 0.018f, 0.018f, 1f ) };
	static readonly CylinderMesh CasingMesh = new() { TopRadius = 0.0055f, BottomRadius = 0.0055f, Height = 0.026f, RadialSegments = 8, Rings = 1 };
	/// <summary> Testing: tracers and casings so far. </summary>
	public static int Tracers, Casings;

	public static float Pitch() => Rng.Float( 0.94f, 1.06f );

	/// <summary> A streak of light from `from` to `to`, gone in a blink. </summary>
	public static void Tracer( Node parent, Vector3 from, Vector3 to, Color? tint = null )
	{
		var length = from.DistanceTo( to );
		if ( length < 0.5f ) return;
		tracer ??= new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			EmissionEnabled = true, EmissionEnergyMultiplier = 4f, AlbedoColor = new Color( 1f, 0.85f, 0.5f, 0.85f ), Emission = new Color( 1f, 0.8f, 0.45f ),
		};
		tracer.SetMeta( "no_caustics", true );
		var streak = new MeshInstance3D { Name = "Tracer", Mesh = TracerMesh, MaterialOverride = tracer, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		parent.AddChild( streak );
		// A short bolt that races down the path rather than a line drawn all the way at once.
		var dir = (to - from) / length;
		var bolt = MathF.Min( length, 6f );
		streak.LookAtFromPosition( from + dir * bolt * 0.5f, from + dir * bolt, MathF.Abs( dir.Y ) > 0.95f ? Vector3.Right : Vector3.Up );
		streak.Scale = new Vector3( 1f, 1f, bolt );
		var time = MathF.Max( 0.03f, length / 260f );
		var tween = streak.CreateTween();
		tween.TweenProperty( streak, "global_position", to - dir * bolt * 0.5f, time );
		tween.TweenCallback( Callable.From( streak.QueueFree ) );
		Tracers++;
	}

	/// <summary> A spent casing kicked out of the ejection port: up and to the right, tumbling, then gone. </summary>
	public static void Casing( Node parent, Vector3 at, Basis aim )
	{
		brass ??= new StandardMaterial3D { AlbedoColor = new Color( 0.85f, 0.65f, 0.25f ), Metallic = 0.8f, Roughness = 0.3f };
		var casing = new Casing { Name = "Casing", Velocity = aim.X * Rng.Float( 2.2f, 3f ) + aim.Y * Rng.Float( 1.4f, 2.2f ) - aim.Z * 0.3f, Spin = Rng.InSphere( 30f ) };
		parent.AddChild( casing );
		casing.AddChild( new MeshInstance3D { Mesh = CasingMesh, MaterialOverride = brass, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, RotationDegrees = new Vector3( 0f, 0f, 90f ) } );
		casing.GlobalPosition = at;
		casing.GlobalBasis = aim;
		Casings++;
	}
}

/// <summary> A spent casing falling under gravity, spinning, for half a second. </summary>
public partial class Casing : Node3D
{
	public Vector3 Velocity, Spin;
	TimeSince age;

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		if ( age > 0.6f ) { QueueFree(); return; }
		Velocity += Vector3.Down * 12f * dt;
		GlobalPosition += Velocity * dt;
		Rotation += Spin * dt;
	}
}
