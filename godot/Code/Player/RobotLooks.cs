using Godot;

/// <summary>
/// Cosmetics you swap to (user's asks 12/11: the base robots stay as they were; a Customize panel in the robot picker's
/// bottom right). Each robot has three slots, picked on their own: its Hat (RobotHats.cs, its own hat only, hats don't mix
/// across robots), its Costume (RobotOutfits.cs, no boots: the robots keep their own feet) and its Antenna: Top (the model's
/// own, on the head), One side or Both sides (on the ear pods, RobotAntenna.cs) or None. Top pokes through a hat, so with a
/// hat on (Captain-Bot's cap included) Top isn't offered and the antennas go to the ears.
/// Rocket, Hook and Trident were repainted to match their costumes for good (user's ask 12/11): the paint never changes.
/// Saved per robot as three characters (hat 0/1, costume 0/1, antenna 0-3), sent online with the robot as "robotid/112"
/// so every machine dresses each player the same (Net.cs).
/// </summary>
public static class RobotLooks
{
	public enum Antenna { Top, OneSide, BothSides, None }

	public readonly record struct Look( bool Hat, bool Costume, Antenna Antenna );

	/// <summary> The slots in the Customize panel. </summary>
	public enum Slot { Hat, Costume, Antenna }

	static readonly Dictionary<string, (string Hat, string Costume)> Names = new()
	{
		["rambot"] = ("Aviator Cap", "Flight Jacket"),
		["vacbot"] = ("Trucker Cap", "Work Vest"),
		["tridentbot"] = ("Hoplite Helmet", "Hoplite Armour"),
		["hookbot"] = ("Tricorn", "Pirate Coat"),
		["eelbot"] = ("Hard Hat", "Hi-Vis Vest"),
		["chefbot"] = ("Toque", "Apron"),
		["pinballbot"] = ("Propeller Beanie", "Suspenders"),
		["krakenbot"] = ("Octopus Hat", "Rain Slicker"),
		["captainbot"] = ("Captain's Cap", "Uniform"),
	};

	static Dictionary<string, Look> chosen;

	/// <summary> Fires when the local player changes a slot. </summary>
	public static event Action Changed;

	public static bool HasHat( string robot ) => Names.ContainsKey( robot );
	public static bool HasCostume( string robot ) => Names.ContainsKey( robot );
	public static string HatName( string robot ) => Names.TryGetValue( robot, out var n ) ? n.Hat : "";
	public static string CostumeName( string robot ) => Names.TryGetValue( robot, out var n ) ? n.Costume : "";

	/// <summary> Whether the model's own head antenna can be worn: not under a hat or the captain's cap. </summary>
	public static bool TopAllowed( string robot, Look look ) => !look.Hat;

	/// <summary> A robot's look before anything is picked: as it was built (Captain-Bot in its cap and uniform, antennas on its ears). </summary>
	public static Look Default( string robot ) => robot == RobotClass.CaptainBot.Id ? new( true, true, Antenna.BothSides ) : new( false, false, Antenna.Top );

	/// <summary> The look made wearable on this robot (no hat it hasn't got, no Top antenna under a hat). </summary>
	public static Look Fix( string robot, Look look )
	{
		look = look with { Hat = look.Hat && HasHat( robot ), Costume = look.Costume && HasCostume( robot ) };
		if ( look.Antenna == Antenna.Top && !TopAllowed( robot, look ) ) look = look with { Antenna = Antenna.BothSides };
		return look;
	}

	/// <summary> The look picked for this robot on this machine. </summary>
	public static Look Chosen( string robot )
	{
		chosen ??= Parse( GameSettings.RobotLooks );
		return chosen.TryGetValue( robot, out var look ) ? Fix( robot, look ) : Default( robot );
	}

	/// <summary> Picks this robot's look, saves it and tells the others. </summary>
	public static void Choose( string robot, Look look )
	{
		look = Fix( robot, look );
		if ( Chosen( robot ) == look ) return;
		chosen[robot] = look;
		GameSettings.RobotLooks = string.Join( ";", chosen.Select( p => p.Key + "=" + Encode( p.Value ) ) );
		GameSettings.Save();
		Changed?.Invoke();
	}

	/// <summary> The slots this robot can change, in panel order. </summary>
	public static IEnumerable<Slot> Slots( string robot )
	{
		if ( HasHat( robot ) ) yield return Slot.Hat;
		if ( HasCostume( robot ) ) yield return Slot.Costume;
		yield return Slot.Antenna;
	}

	/// <summary> What a slot shows ("Aviator Cap", "None", "Both sides"). </summary>
	public static string Showing( string robot, Look look, Slot slot ) => slot switch
	{
		Slot.Hat => look.Hat ? HatName( robot ) : "None",
		Slot.Costume => look.Costume ? CostumeName( robot ) : "None",
		_ => look.Antenna switch { Antenna.Top => "Top", Antenna.OneSide => "One side", Antenna.BothSides => "Both sides", _ => "None" },
	};

	/// <summary> The look with one slot stepped to its next (or last) option. </summary>
	public static Look Step( string robot, Look look, Slot slot, int step )
	{
		switch ( slot )
		{
			case Slot.Hat: return Fix( robot, look with { Hat = !look.Hat } );
			case Slot.Costume: return look with { Costume = !look.Costume };
		}
		var a = (int)look.Antenna;
		for ( var i = 0; i < 4; i++ )
		{
			a = (((a + step) % 4) + 4) % 4;
			if ( (Antenna)a != Antenna.Top || TopAllowed( robot, look ) ) break;
		}
		return look with { Antenna = (Antenna)a };
	}

	/// <summary> The local robot and its look, as sent online ("rambot/112"). </summary>
	public static string Tag( string robot ) => robot + "/" + Encode( Chosen( robot ) );

	/// <summary> The robot id in a sent tag. </summary>
	public static string RobotOf( string tag ) => tag is not null && tag.IndexOf( '/' ) is var i and >= 0 ? tag[..i] : tag;

	/// <summary> The look in a sent tag, for that robot (its default when the tag has none). </summary>
	public static Look LookOf( string tag )
	{
		var robot = RobotOf( tag );
		return tag is not null && tag.IndexOf( '/' ) is var i and >= 0 ? Fix( robot, Decode( robot, tag[(i + 1)..] ) ) : Default( robot );
	}

	static string Encode( Look l ) => $"{(l.Hat ? 1 : 0)}{(l.Costume ? 1 : 0)}{(int)l.Antenna}";

	static Look Decode( string robot, string code )
	{
		if ( code is { Length: 3 } && code[0] is '0' or '1' && code[1] is '0' or '1' && code[2] is >= '0' and <= '3' )
			return new Look( code[0] == '1', code[1] == '1', (Antenna)(code[2] - '0') );
		// Saved before the slots: "Classic", or the robot's costume name (its hat and outfit on, ear antennas).
		return Names.ContainsKey( robot ) && code is { Length: > 0 } && code != "Classic" ? new Look( true, true, Antenna.BothSides ) : Default( robot );
	}

	static Dictionary<string, Look> Parse( string saved )
	{
		var map = new Dictionary<string, Look>();
		foreach ( var pair in (saved ?? "").Split( ';', StringSplitOptions.RemoveEmptyEntries ) )
			if ( pair.Split( '=' ) is { Length: 2 } kv ) map[kv[0]] = Decode( kv[0], kv[1] );
		return map;
	}

	/// <summary> Tests: forget the picks (everyone back to their default, nothing saved). </summary>
	public static void Reset() { chosen = new(); Changed?.Invoke(); }
}
