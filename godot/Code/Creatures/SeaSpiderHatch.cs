using Godot;

/// <summary>
/// The ally spider hatching out of its egg (<see cref="SpiderEgg"/>, user's ask 12/4): it starts curled up in the
/// bottom of the shell at <see cref="HatchStartSize"/> of its size, unfolds its legs and stands, chirps and shakes the
/// shell off, then grows to full size over <see cref="HatchTime"/> s. It stays put while it hatches. Runs on puppets too
/// (the age goes with the spawn), so joiners see it grow.
/// </summary>
public partial class SeaSpider
{
	public const float HatchTime = 4.2f;
	public const float HatchStartSize = 0.3f;
	/// <summary> Its full size (what <see cref="Size"/> grows to while hatching). </summary>
	public float GrownSize;
	float hatchAge = -1f;
	float hatchCrouch;
	bool chirped;

	public bool Hatching => hatchAge >= 0f;
	public float HatchAge => hatchAge;

	public void StartHatch( float age = 0f )
	{
		if ( GrownSize <= 0f ) GrownSize = Size;
		hatchAge = age;
		chirped = age > 1.3f;
		HatchStep( 0f );
	}

	void HatchStep( float dt )
	{
		if ( hatchAge < 0f ) return;
		hatchAge += dt;
		var t = hatchAge;
		// Curled up, then the legs push out and it stands.
		hatchCrouch = 1f - SmoothKit.Ease( MathX.Clamp( (t - 0.25f) / 1.1f, 0f, 1f ) );
		// Grows with a little overshoot at the end.
		var g = MathX.Clamp( (t - 0.5f) / (HatchTime - 0.5f), 0f, 1f );
		var grow = SmoothKit.Ease( g ) + MathF.Sin( g * MathF.PI ) * 0.06f * g;
		Size = MathX.Lerp( GrownSize * HatchStartSize, GrownSize, grow );
		if ( !chirped && t > 1.3f )
		{
			chirped = true;
			Sfx.Play( "spider_chirp", GlobalPosition + Vector3.Up * 0.4f, 0.8f, 1.15f );
		}
		// A shake to get the shell off (host: puppets take its turn from the host).
		if ( !Net.IsClient && t > 1.5f && t < 2.2f )
			GlobalBasis = new Basis( Vector3.Up, MathF.Sin( (t - 1.5f) * 38f ) * 0.18f * (1f - (t - 1.5f) / 0.7f) * dt * 12f ) * GlobalBasis;
		if ( t >= HatchTime ) { Size = GrownSize; hatchAge = -1f; hatchCrouch = 0f; }
	}

	/// <summary> Hatching: stays put, turns to its robot once it can stand. </summary>
	bool HatchThink( PlayerSurvivor owner, float dt )
	{
		if ( !Hatching ) return false;
		agent.Stop();
		NetVelocity = Vector3.Zero;
		if ( hatchAge > 2.3f && owner is not null ) Face( (owner.WorldPosition - GlobalPosition).Flat(), 4f, dt );
		return true;
	}
}
