using Godot;

/// <summary>
/// Cosmetics you swap to (user's ask 12/11: the hats and outfits are looks to pick, the base robots stay as they were).
/// Every robot has its Classic look (its paint and the model's head antenna, nothing worn) and one costume: its hat
/// (RobotHats.cs), for Rocket, Hook and Trident an outfit (RobotOutfits.cs), and the antennas moved to the ear pods so
/// they clear the hat (RobotAntenna.cs). Rocket, Hook and Trident were repainted to match their costumes for good (user's
/// ask 12/11), so the paint never changes with the look. Captain-Bot's uniform is its base, so it has no costume.
/// Picked per robot in the robot picker (up and down, or the Look button), saved, and sent online with the robot as
/// "robotid/Look" so every machine dresses each player the same (Net.cs).
/// </summary>
public static class RobotLooks
{
	public const string Classic = "Classic";

	/// <summary> Each robot's costume. </summary>
	static readonly Dictionary<string, string> Costumes = new()
	{
		["rambot"] = "Aviator", ["vacbot"] = "Trucker Cap", ["tridentbot"] = "Hoplite", ["hookbot"] = "Pirate",
		["eelbot"] = "Hard Hat", ["chefbot"] = "Toque", ["pinballbot"] = "Propeller Beanie", ["krakenbot"] = "Octopus Hat",
	};

	static readonly string[] ClassicOnly = { Classic };
	static readonly Dictionary<string, string[]> names = new();
	static Dictionary<string, string> chosen;

	/// <summary> Fires when the local player picks a look. </summary>
	public static event Action Changed;

	/// <summary> The looks this robot can wear, Classic first. </summary>
	public static string[] Names( string robot )
	{
		if ( !Costumes.TryGetValue( robot, out var c ) ) return ClassicOnly;
		if ( !names.TryGetValue( robot, out var list ) ) names[robot] = list = new[] { Classic, c };
		return list;
	}

	/// <summary> The look picked for this robot on this machine (Classic until one is picked). </summary>
	public static string Chosen( string robot )
	{
		chosen ??= Parse( GameSettings.RobotLooks );
		return chosen.TryGetValue( robot, out var look ) ? look : Classic;
	}

	/// <summary> Picks this robot's look, saves it and tells the others. </summary>
	public static void Choose( string robot, string look )
	{
		if ( Array.IndexOf( Names( robot ), look ) < 0 ) look = Classic;
		if ( Chosen( robot ) == look ) return;
		chosen[robot] = look;
		GameSettings.RobotLooks = string.Join( ";", chosen.Select( p => p.Key + "=" + p.Value ) );
		GameSettings.Save();
		Changed?.Invoke();
	}

	/// <summary> Whether this look is the robot's costume (its hat on). </summary>
	public static bool Dressed( string robot, string look ) => look != Classic && Costumes.TryGetValue( robot, out var c ) && c == look;

	/// <summary> Whether the antennas sit on the ear pods: under a hat, and under the Captain's cap. </summary>
	public static bool EarAntennas( string robot, string look ) => Dressed( robot, look ) || robot == RobotClass.CaptainBot.Id;

	/// <summary> The local robot and its look, as sent online ("rambot" or "rambot/Aviator"). </summary>
	public static string Tag( string robot ) => Chosen( robot ) is var look && look != Classic ? robot + "/" + look : robot;

	/// <summary> The robot id in a sent tag. </summary>
	public static string RobotOf( string tag ) => tag is not null && tag.IndexOf( '/' ) is var i and >= 0 ? tag[..i] : tag;

	/// <summary> The look in a sent tag. </summary>
	public static string LookOf( string tag ) => tag is not null && tag.IndexOf( '/' ) is var i and >= 0 ? tag[(i + 1)..] : Classic;

	static Dictionary<string, string> Parse( string saved )
	{
		var map = new Dictionary<string, string>();
		foreach ( var pair in (saved ?? "").Split( ';', StringSplitOptions.RemoveEmptyEntries ) )
			if ( pair.Split( '=' ) is { Length: 2 } kv ) map[kv[0]] = kv[1];
		return map;
	}

	/// <summary> Tests: forget the picks (everyone back to Classic, nothing saved). </summary>
	public static void Reset() { chosen = new(); Changed?.Invoke(); }
}
