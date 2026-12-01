using Godot;

/// <summary> The rest every boss takes between the end of one attack and the start of the next (user's ask). </summary>
public static class BossPace
{
	public const float Min = 4f, Max = 5.5f;
	public static float Next() => Rng.Float( Min, Max );
}
