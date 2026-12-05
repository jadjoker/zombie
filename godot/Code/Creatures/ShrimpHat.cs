using Godot;

/// <summary> A hat knocked off a mob (the Charioteer, the turtle, the philosopher; it began as the pistol shrimp's): it flips up, then drifts down rocking and settles on the floor for a while. </summary>
public partial class ShrimpHat : Node3D
{
	public Vector3 Velocity;
	float age, spin = 7f;

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		var floor = SeaTerrain.HeightAt( GlobalPosition.X, GlobalPosition.Z );
		if ( GlobalPosition.Y > floor + 0.03f )
		{
			Velocity += Vector3.Down * 2.2f * dt;
			Velocity = Velocity.Lerp( Velocity with { X = 0f, Z = 0f }, dt * 0.8f );
			GlobalPosition += Velocity * dt;
			spin = MathX.Approach( spin, 0f, dt * 4f );
			Rotation = new Vector3( MathF.Sin( age * 3f ) * 0.4f * (1f - MathF.Min( 1f, age / 4f )), Rotation.Y + spin * dt, MathF.Cos( age * 2.6f ) * 0.3f * (1f - MathF.Min( 1f, age / 4f )) );
		}
		else
		{
			GlobalPosition = GlobalPosition with { Y = floor + 0.03f };
			Rotation = Rotation with { X = 0f, Z = 0f };
		}
		if ( age > 20f ) QueueFree();
	}
}
