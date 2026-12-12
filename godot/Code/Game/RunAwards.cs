using Godot;

/// <summary>
/// End-of-run awards (friendslop, user's ask 12/11, #100): online, the game over screen hands out funny awards. Each
/// machine counts its own robot's run (<see cref="Mine"/>: downs, teammates carried in to the rebuild station, throws
/// and pranks on teammates, drone beeps, high fives, times left hanging; kills from `PlayerSurvivor.RunKills`) and
/// sends it when the run ends (`Net.SendRunStats`); every machine picks the winners from what it has.
/// </summary>
public static class RunAwards
{
	public sealed class Stats
	{
		public int Kills, Downs, Rebuilds, Throws, Pranks, Beeps, HighFives, LeftHanging;
		public int[] Pack() => new[] { Kills, Downs, Rebuilds, Throws, Pranks, Beeps, HighFives, LeftHanging };
		public static Stats Unpack( int[] v )
		{
			int At( int i ) => v is not null && i < v.Length ? v[i] : 0;
			return new Stats { Kills = At( 0 ), Downs = At( 1 ), Rebuilds = At( 2 ), Throws = At( 3 ), Pranks = At( 4 ), Beeps = At( 5 ), HighFives = At( 6 ), LeftHanging = At( 7 ) };
		}
	}

	/// <summary> This machine's robot, this run. </summary>
	public static Stats Mine = new();
	static readonly Dictionary<long, Stats> all = new();
	static bool announced;
	static string text = "";

	/// <summary> A new run (`WaveDirector._Ready`). </summary>
	public static void Reset() { Mine = new Stats(); all.Clear(); announced = false; text = ""; }

	/// <summary> The run is over here: count it and tell the others (once). </summary>
	public static void Announce()
	{
		if ( announced ) return;
		announced = true;
		Mine.Kills = PlayerSurvivor.Local?.RunKills ?? 0;
		all[Net.Me] = Mine;
		Net.Instance?.SendRunStats( Mine.Pack() );
		Build();
	}

	/// <summary> A teammate's run arrives. </summary>
	public static void Got( long peer, int[] stats )
	{
		all[peer] = Stats.Unpack( stats );
		Build();
	}

	/// <summary> Tests: runs counted (this machine's and the teammates' that arrived). </summary>
	public static int Count => all.Count;

	/// <summary> The awards, a line each (empty offline or before the end). </summary>
	public static string Text => Net.Online ? text : "";

	static string Times( int n, string one, string many ) => $"{n} {(n == 1 ? one : many)}";

	static readonly (string Title, Func<Stats, int> Count, Func<int, string> What)[] Awards =
	{
		("TOP GUN", s => s.Kills, n => Times( n, "kill", "kills" )),
		("AMBULANCE", s => s.Rebuilds, n => $"carried {Times( n, "teammate", "teammates" )} to the rebuild station"),
		("CHIEF TROLL", s => s.Pranks + s.Throws, n => Times( n, "prank", "pranks" ) + " on teammates"),
		("PROFESSIONAL NAPPER", s => s.Downs, n => $"went down {(n == 1 ? "once" : $"{n} times")}"),
		("CHATTY GHOST", s => s.Beeps, n => Times( n, "drone beep", "drone beeps" )),
		("BEST BUDS", s => s.HighFives, n => Times( n, "high five or fist bump", "high fives and fist bumps" )),
		("LEFT HANGING", s => s.LeftHanging, n => $"{(n == 1 ? "once" : $"{n} times")}, ouch"),
	};

	static void Build()
	{
		var lines = new List<string>();
		foreach ( var (title, count, what) in Awards )
		{
			long winner = 0;
			var best = 0;
			foreach ( var (peer, s) in all )
			{
				var n = count( s );
				if ( n > best || (n == best && n > 0 && peer < winner) ) { best = n; winner = peer; }
			}
			if ( best <= 0 ) continue;
			var name = winner == Net.Me ? GameSettings.PlayerNameOrDefault : Net.PlayerName( winner );
			lines.Add( $"{title}   {name}   ({what( best )})" );
			if ( lines.Count >= 6 ) break;
		}
		text = lines.Count > 0 ? "AWARDS\n" + string.Join( "\n", lines ) : "";
		if ( AutoTest.Requested ) GD.Print( $"[autotest] awards: {string.Join( " | ", lines )}" );
	}
}
