using Godot;

/// <summary>
/// The dock radio's music (issue #42). Plays the songs in assets/music in a shuffled order (no song twice running,
/// every song once before any repeats), starts when the dock is built and carries on after the dive, through
/// restarts and level changes, and while the game is paused. It has its own volume (GameSettings.MusicVolume, the
/// pause menu's Music volume slider) on the "Music" bus. Up on the dock it is quieter the further you are from the
/// radio; after the dive it is steady. Autoloaded through <see cref="Clock"/>.
/// </summary>
public partial class Radio : Node
{
	public static Radio Instance { get; private set; }
	/// <summary> The song playing now, as it is shown on screen. </summary>
	public static string NowPlaying { get; private set; }
	/// <summary> Seconds since the song last changed (the HUD shows the title for the first few). </summary>
	public static TimeSince SinceChange = 999f;
	/// <summary> Where the radio is on the dock (set by the dock), for the volume by distance. </summary>
	public static Vector3? Spot;
	/// <summary> How many songs have started this run. </summary>
	public static int Changes { get; private set; }
	/// <summary> How loud it is right now on top of the music volume (1 steady, lower away from the radio on the dock). </summary>
	public static float Gain => Instance?.gain ?? 1f;

	readonly List<(string Title, AudioStream Stream)> tracks = new();
	readonly List<int> bag = new();
	int last = -1;
	AudioStreamPlayer player;
	float gain = 1f;

	/// <summary> The boss song (assets/boss_music, the user's 12/7 ask): it loops while a boss is alive, then fades out and
	/// the radio fades back in where it left off. Dying cuts it like the radio. </summary>
	public const string BossSongPath = "res://assets/boss_music/boss_song.mp3";
	/// <summary> Seconds to fade the radio out as a fight starts, the boss song in, the boss song out at the end, the radio back in. </summary>
	public const float RadioOut = 1f, BossIn = 1.5f, BossOut = 3f, RadioIn = 2.5f;
	/// <summary> The wreck site's song (assets/area_music, the user's 12/9 ask): in area 2 it loops in place of the dock
	/// songs, like the dock song on the first stage; boss fights still swap in the boss song. </summary>
	public const string WreckSongPath = "res://assets/area_music/pirate_baning.mp3", WreckSongTitle = "Pirate Baning";
	AudioStream wreckSong;
	bool onWreck;
	/// <summary> The radio is playing the wreck site's song (tests). </summary>
	public bool WreckSongOn => onWreck && player.Stream == wreckSong;
	AudioStreamPlayer bossPlayer;
	float bossGain, radioMix = 1f;
	TimeSince sinceBossLook = 999f;
	bool bossUp;
	/// <summary> Each boss phase past the first plays the boss song this much faster (and so higher), blended in over
	/// `PitchBlend` seconds (12/7, user's pick: phase 2 10% faster, phase 3 20%). </summary>
	public const float PhaseSpeedUp = 0.1f, PitchBlend = 1.5f;
	int bossPhase = 1;
	float bossPitch = 1f;
	/// <summary> How fast the boss song plays now (1 normal). </summary>
	public float BossPitch => bossPitch;
	/// <summary> The boss song is playing (fading in, looping or fading out). </summary>
	public bool BossSongPlaying => bossPlayer is { Playing: true };
	/// <summary> How loud the boss song and the radio are now, 0 to 1 (tests). </summary>
	public float BossMix => bossGain;
	public float RadioMix => radioMix;

	public bool Playing => player is { Playing: true };
	public int TrackCount => tracks.Count;
	public IEnumerable<string> Titles => tracks.Select( t => t.Title );

	/// <summary> The bus all music plays on. Made on first use. </summary>
	public static string MusicBus
	{
		get
		{
			if ( AudioServer.GetBusIndex( "Music" ) < 0 )
			{
				AudioServer.AddBus();
				var bus = AudioServer.BusCount - 1;
				AudioServer.SetBusName( bus, "Music" );
				AudioServer.SetBusSend( bus, "Master" );
			}
			return "Music";
		}
	}

	public override void _Ready()
	{
		Name = "Radio";
		Instance = this;
		ProcessMode = ProcessModeEnum.Always;   // it plays on while the game is paused
		LoadTracks();
		player = new AudioStreamPlayer { Bus = MusicBus };
		AddChild( player );
		player.Finished += Next;
		if ( ResourceLoader.Exists( BossSongPath ) && GD.Load<AudioStream>( BossSongPath ) is { } song )
		{
			if ( song is AudioStreamMP3 mp3 ) mp3.Loop = true;
			else if ( song is AudioStreamOggVorbis ogg ) ogg.Loop = true;
			bossPlayer = new AudioStreamPlayer { Bus = MusicBus, Stream = song, VolumeDb = -80f };
			AddChild( bossPlayer );
		}
		if ( ResourceLoader.Exists( WreckSongPath ) && GD.Load<AudioStream>( WreckSongPath ) is { } wreck )
		{
			if ( wreck is AudioStreamMP3 mp3 ) mp3.Loop = true;
			wreckSong = wreck;
		}
		GameSettings.Apply();
	}

	static bool AtWreck => SeaTerrain.Active && SeaTerrain.Area == SeaTerrain.Wreck;

	/// <summary> Swaps to the wreck site's song on arriving in area 2 and back to the dock songs on leaving it. </summary>
	void WatchArea()
	{
		if ( wreckSong is null || AtWreck == onWreck ) return;
		onWreck = AtWreck;
		if ( Playing || player.StreamPaused ) { var paused = player.StreamPaused; Next(); player.StreamPaused = paused; }
	}

	public override void _ExitTree() { if ( Instance == this ) Instance = null; }

	void LoadTracks()
	{
		var seen = new HashSet<string>();
		foreach ( var file in DirAccess.GetFilesAt( "res://assets/music" ) )
		{
			// An exported game lists "song.mp3.import": the song is the name without it.
			var name = file.EndsWith( ".import" ) ? file[..^7] : file;
			if ( !(name.EndsWith( ".mp3" ) || name.EndsWith( ".ogg" ) || name.EndsWith( ".wav" )) || !seen.Add( name ) ) continue;
			if ( GD.Load<AudioStream>( $"res://assets/music/{name}" ) is not { } stream ) continue;
			var words = System.IO.Path.GetFileNameWithoutExtension( name ).Replace( '_', ' ' ).Split( ' ', StringSplitOptions.RemoveEmptyEntries );
			tracks.Add( (string.Join( ' ', words.Select( ( w, i ) => i > 0 && w is "the" or "on" or "of" or "a" ? w : char.ToUpperInvariant( w[0] ) + w[1..] ) ), stream) );
		}
		tracks.Sort( ( a, b ) => string.CompareOrdinal( a.Title, b.Title ) );
	}

	/// <summary> Starts the radio if it is not already playing (the dock calls this every time it is built). </summary>
	public void Start()
	{
		if ( (tracks.Count == 0 && wreckSong is null) || Playing ) return;
		Next();
	}

	/// <summary> The next song: a shuffled bag, so every song plays once before any repeats and none twice running. </summary>
	public void Next()
	{
		if ( onWreck && wreckSong is not null )
		{
			player.Stream = wreckSong;
			player.Play();
			NowPlaying = WreckSongTitle;
			SinceChange = 0f;
			Changes++;
			return;
		}
		if ( tracks.Count == 0 ) return;
		if ( bag.Count == 0 )
		{
			for ( var i = 0; i < tracks.Count; i++ ) bag.Add( i );
			for ( var i = bag.Count - 1; i > 0; i-- ) { var j = Rng.Int( 0, i ); (bag[i], bag[j]) = (bag[j], bag[i]); }
			// A new bag must not start with the song that just finished.
			if ( bag.Count > 1 && bag[^1] == last ) (bag[0], bag[^1]) = (bag[^1], bag[0]);
		}
		last = bag[^1];
		bag.RemoveAt( bag.Count - 1 );
		var (title, stream) = tracks[last];
		player.Stream = stream;
		player.Play();
		NowPlaying = title;
		SinceChange = 0f;
		Changes++;
	}

	bool wasDead, cutForDeath;
	/// <summary> Tests: womp womps played. </summary>
	public static int DeathSounds;

	/// <summary> Dying (playtest 11/12): a sad womp womp and the music cuts out; it comes back with the next run
	/// (space on the game over screen) or a respawn. </summary>
	void WatchDeath()
	{
		var dead = PlayerSurvivor.LocalDead;
		if ( dead == wasDead ) return;
		wasDead = dead;
		if ( dead )
		{
			Sfx.Play2D( "death_womp", 0.9f );
			DeathSounds++;
			if ( Playing || player.StreamPaused ) { player.StreamPaused = false; player.Stop(); cutForDeath = true; }
			bossPlayer?.Stop();
			bossGain = 0f;
			radioMix = 1f;
		}
		else if ( cutForDeath )
		{
			cutForDeath = false;
			Start();
		}
	}

	/// <summary> Boss fights: fade the radio out and the looping boss song in; when the boss dies, the boss song fades out,
	/// then the radio fades back in. </summary>
	void WatchBoss( float dt )
	{
		if ( bossPlayer is null ) return;
		if ( sinceBossLook > 0.25f )
		{
			sinceBossLook = 0f;
			bossUp = HudOverlays.BossUp && !PlayerSurvivor.LocalDead;
			if ( bossUp ) bossPhase = Math.Clamp( HudOverlays.BossPhase, 1, 3 );
		}
		if ( bossUp )
		{
			if ( !bossPlayer.Playing ) bossPlayer.Play();
			radioMix = MathX.Approach( radioMix, 0f, dt / RadioOut );
			bossGain = MathX.Approach( bossGain, 1f, dt / BossIn );
		}
		else if ( bossPlayer.Playing )
		{
			bossGain = MathX.Approach( bossGain, 0f, dt / BossOut );
			if ( bossGain <= 0f ) bossPlayer.Stop();
		}
		else radioMix = MathX.Approach( radioMix, 1f, dt / RadioIn );
		// The radio holds its place while it is silent and carries on from there.
		var hush = radioMix <= 0f && bossUp;
		if ( (player.Playing || player.StreamPaused) && player.StreamPaused != hush ) player.StreamPaused = hush;
		bossPlayer.VolumeDb = Mathf.LinearToDb( MathF.Max( bossGain, 0.0001f ) );
		// Faster in each phase; back to normal for the next fight once it has stopped.
		if ( !bossPlayer.Playing ) { bossPhase = 1; bossPitch = 1f; }
		else bossPitch = MathX.Approach( bossPitch, 1f + PhaseSpeedUp * (bossPhase - 1), dt * PhaseSpeedUp / PitchBlend );
		bossPlayer.PitchScale = bossPitch;
	}

	public override void _Process( double delta )
	{
		WatchArea();
		WatchDeath();
		WatchBoss( (float)delta );
		// Up on the dock it fades with distance from the radio; after the dive it is steady.
		var target = 1f;
		if ( DockHouse.WeaponsHeld && Spot is { } spot && PlayerSurvivor.Local is { } p )
			target = MathX.Lerp( 0.3f, 1f, 1f - MathX.Clamp( p.RealPosition.DistanceTo( spot ) / 16f, 0f, 1f ) );
		gain = MathX.Approach( gain, target, (float)delta * 1.5f );
		player.VolumeDb = Mathf.LinearToDb( MathF.Max( gain * radioMix, 0.0001f ) );
	}
}
