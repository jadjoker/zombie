using Godot;

/// <summary>
/// The gory death burst every mob gets (user's ask: every mob, now and later, bursts like the first ones, the Rocky
/// Shark, the Squilien and the eels): two goo bursts, a spray out along the shot and one down, a squelch, its own gib
/// pieces thrown, and close by a shake and goo on the visor. A point blank kill adds the overkill on top.
/// <see cref="Creature"/> runs it after <c>OnDied</c> for any mob that did not (unless it has its own full burst,
/// <c>OwnGore</c>), so a new mob gets it without asking. Size 1 is about a crab; the burst scales with it.
/// </summary>
public static class MobBurst
{
	/// <summary> Bursts so far (tests). </summary>
	public static int Count;

	/// <summary> How near (m) a player gets goo on the visor, and how near the view shakes. </summary>
	public const float SplatterRange = 3.2f, ShakeRange = 6f;

	public static void Explode( Vector3 at, Vector3 direction, GibRecipe gibs, Color goo, float size = 1f, bool overkill = false )
	{
		Count++;
		var gore = GoreSystem.Get();
		direction = direction == Vector3.Zero ? Vector3.Up : direction.Normalized();
		size = MathX.Clamp( size, 0.3f, 2.5f );
		var drops = (int)MathF.Round( 12f + 8f * size );
		if ( gore is not null )
		{
			gore.GooBurst( at, (direction + Vector3.Up).SafeNormal(), goo, drops, 320f, 1.3f * size );
			gore.GooBurst( at, (direction + Rng.InSphere( 1f ) * 0.8f).SafeNormal(), goo, drops, 280f, 1.1f * size );
			gore.GooSpray( at, direction, (int)MathF.Round( 4f + 4f * size ), goo, 260f, 0.7f, 1.5f * size );
			gore.GooSpray( at, Vector3.Down, (int)MathF.Round( 3f + 3f * size ), goo, 200f, 0.8f, 1.4f * size );
			gore.Squelch( at, MathF.Min( 1.4f, 0.8f + 0.3f * size ), Rng.Float( 0.8f, 1f ) );
		}
		GibKit.Burst( gibs, at, direction, 0.2f * size, (int)MathF.Round( 6f + 5f * size ), 0.8f );
		if ( overkill ) CreatureGore.Overkill( at, direction, goo, goo, size, gibs );
		else
			foreach ( var player in PlayerSurvivor.All )
			{
				if ( player?.Controller is not { } c || !GodotObject.IsInstanceValid( c ) ) continue;
				var distance = (c.GlobalPosition + Vector3.Up * 1.5f).DistanceTo( at );
				if ( distance > ShakeRange ) continue;
				player.Juice?.Shake( 0.12f * size );
				if ( distance < SplatterRange ) player.Afflictions?.Splattered( goo, distance < 1.8f ? 5 : 3 );
			}
	}
}
