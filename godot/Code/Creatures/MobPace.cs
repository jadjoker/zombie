using Godot;
using System.Reflection;

/// <summary>
/// Every mob a little faster (playtest: +6%): once built, a mob's own movement speeds (the public float fields named in
/// `Moves`, whatever class declares them) are scaled by `Scale`. Bosses keep their own pacing (`BossPace`), allies and
/// scenery are left alone. Worked out once per class.
/// </summary>
public static class MobPace
{
	public const float Scale = 1.06f;
	static readonly HashSet<string> Moves = new() { "Speed", "MoveSpeed", "WalkSpeed", "SwimSpeed", "RunSpeed", "CruiseSpeed", "LungeSpeed", "DashSpeed", "ChargeSpeed", "DiveSpeed", "BuriedSpeed" };
	static readonly Dictionary<Type, FieldInfo[]> fields = new();

	/// <summary> Tests: mobs sped up. </summary>
	public static int Applied;

	public static bool Applies( Creature c ) => !HookFx.IsBoss( c ) && (c.IsEnemy || c is SixPack);

	public static void Apply( Creature c )
	{
		if ( !Applies( c ) ) return;
		var type = c.GetType();
		if ( !fields.TryGetValue( type, out var list ) )
			fields[type] = list = type.GetFields( BindingFlags.Public | BindingFlags.Instance ).Where( f => f.FieldType == typeof( float ) && Moves.Contains( f.Name ) ).ToArray();
		if ( list.Length == 0 ) return;
		foreach ( var f in list ) f.SetValue( c, (float)f.GetValue( c ) * Scale );
		Applied++;
	}
}
