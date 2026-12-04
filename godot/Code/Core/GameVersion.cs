/// <summary>
/// The game's version (user's ask: official build numbers that count up without anyone thinking about it). The last
/// number is the commit count, stamped on every build (<see cref="BuildStamp"/>), so each update to main is one higher
/// and both players see the same number. Bump <see cref="Major"/>/<see cref="Minor"/> and <see cref="Stage"/> by hand
/// for milestones. CI uploads to itch.io under the same <see cref="Number"/>.
/// </summary>
public static class GameVersion
{
	public const string Stage = "Alpha";
	public const int Major = 0, Minor = 1;
	public static string Number { get; } = Pretend() ?? $"{Major}.{Minor}.{BuildStamp.Count}";

	/// <summary> Tests only: -- --asversion 0.0.1 plays as another build (the co-op version check). </summary>
	static string Pretend()
	{
		var args = Godot.OS.GetCmdlineUserArgs();
		var i = System.Array.IndexOf( args, "--asversion" );
		return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
	}
	/// <summary> As shown on the main menu: "ALPHA v0.1.560". </summary>
	public static string Text => $"{Stage.ToUpperInvariant()} v{Number}";
	/// <summary> For logs and bug reports: the number and the commit. </summary>
	public static string Full => $"{Stage} v{Number} ({BuildStamp.Hash})";
}
