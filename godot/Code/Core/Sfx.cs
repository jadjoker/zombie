using Godot;

/// <summary>
/// Sound hooks. The s&box sounds were Facepunch cloud assets (not ours), so every place that played one calls
/// <see cref="Play"/> with a name instead; drop a file named after it into res://assets/sounds (.ogg, .wav or .mp3)
/// and it plays. Missing files are silent. Names: see assets/sounds/README.md.
/// </summary>
public static class Sfx
{
	static readonly Dictionary<string, AudioStream> streams = new();
	static readonly Dictionary<string, string> loading = new();   // name -> path, loading on a worker thread

	/// <summary>
	/// Starts loading every sound in the background (game start). A sound used to load from disk the first time it
	/// played: a little freeze the first time anything was heard (a gulp, a splat, an explosion).
	/// </summary>
	public static void PreloadAll()
	{
		const string dir = "res://assets/sounds";
		foreach ( var file in DirAccess.GetFilesAt( dir ) )
		{
			// In an exported game the folder lists the .import (or .remap) files, not the sounds themselves.
			var f = file.EndsWith( ".import" ) ? file[..^7] : file.EndsWith( ".remap" ) ? file[..^6] : file;
			var dot = f.LastIndexOf( '.' );
			if ( dot < 0 || f[(dot + 1)..] is not ("wav" or "ogg" or "mp3") ) continue;
			var name = f[..dot];
			if ( streams.ContainsKey( name ) || loading.ContainsKey( name ) ) continue;
			var path = $"{dir}/{f}";
			if ( ResourceLoader.LoadThreadedRequest( path ) == Error.Ok ) loading[name] = path;
		}
	}

	/// <summary> Collects the sounds that finished loading (called every frame by the Clock). </summary>
	public static void CollectLoaded()
	{
		if ( loading.Count == 0 ) return;
		List<string> done = null;
		foreach ( var (name, path) in loading )
		{
			var status = ResourceLoader.LoadThreadedGetStatus( path );
			if ( status == ResourceLoader.ThreadLoadStatus.InProgress ) continue;
			if ( status == ResourceLoader.ThreadLoadStatus.Loaded && ResourceLoader.LoadThreadedGet( path ) is AudioStream s && !streams.ContainsKey( name ) ) streams[name] = s;
			(done ??= new()).Add( name );
		}
		if ( done is not null ) foreach ( var n in done ) loading.Remove( n );
	}

	/// <summary> How often each name was asked for this run, and whether it had a file (for tests). </summary>
	public static readonly Dictionary<string, (int Count, bool Found)> Requested = new();

	static AudioStream Track( string name )
	{
		var s = Find( name );
		Requested[name] = (Requested.GetValueOrDefault( name ).Count + 1, s is not null);
		return s;
	}

	static AudioStream Find( string name )
	{
		if ( streams.TryGetValue( name, out var s ) ) return s;
		foreach ( var ext in new[] { "ogg", "wav", "mp3" } )
		{
			var path = $"res://assets/sounds/{name}.{ext}";
			if ( ResourceLoader.Exists( path ) ) { s = GD.Load<AudioStream>( path ); break; }
		}
		streams[name] = s;
		return s;
	}

	static readonly Dictionary<string, int> variants = new();

	/// <summary>
	/// One of several recordings of the same sound: name_0, name_1, ... picked at random (footstep_dock_3). The plain
	/// name is used when there are no numbered ones, so a sound can start as one file and grow variations later.
	/// </summary>
	public static string Pick( string name )
	{
		if ( !variants.TryGetValue( name, out var count ) )
		{
			count = 0;
			while ( Find( $"{name}_{count}" ) is not null ) count++;
			variants[name] = count;
		}
		return count == 0 ? name : $"{name}_{Rng.Int( 0, count - 1 )}";
	}

	/// <summary> While true nothing plays (the shader warmup's effects are silent). </summary>
	public static bool Muted;

	/// <summary> A sound at a point in the world (volume 0-1, pitch 1 = normal). </summary>
	public static void Play( string name, Vector3 at, float volume = 1f, float pitch = 1f, string bus = null )
	{
		if ( Muted ) return;
		var stream = Track( name );
		var root = (Engine.GetMainLoop() as SceneTree)?.CurrentScene;
		if ( stream is null || root is null ) return;
		var player = new AudioStreamPlayer3D { Stream = stream, VolumeDb = Mathf.LinearToDb( MathF.Max( volume, 0.0001f ) ), PitchScale = pitch, UnitSize = 4f, Bus = bus ?? "Master" };
		root.AddChild( player );
		player.GlobalPosition = at;
		player.Finished += player.QueueFree;
		player.Play();
	}

	/// <summary>
	/// The bus the player's own gunfire plays on. Underwater it is filtered like being under the sea: the highs cut
	/// hard, the lows kept and a short wash of reverb (WaterFeel sets how much, with <see cref="SetUnderwater"/>).
	/// </summary>
	public static string GunBus
	{
		get
		{
			if ( AudioServer.GetBusIndex( "Gun" ) < 0 )
			{
				AudioServer.AddBus();
				var bus = AudioServer.BusCount - 1;
				AudioServer.SetBusName( bus, "Gun" );
				AudioServer.SetBusSend( bus, "Master" );
				AudioServer.AddBusEffect( bus, new AudioEffectLowPassFilter { CutoffHz = 20000f, Resonance = 0.9f } );
				AudioServer.AddBusEffect( bus, new AudioEffectReverb { RoomSize = 0.35f, Damping = 0.7f, Wet = 0f, Dry = 1f } );
				// A boom: the low end lifted a little, which is what water carries best.
				var eq = new AudioEffectEQ6();
				eq.SetBandGainDb( 0, 6f );
				eq.SetBandGainDb( 1, 4f );
				eq.SetBandGainDb( 4, -4f );
				eq.SetBandGainDb( 5, -8f );
				AudioServer.AddBusEffect( bus, eq );
				AudioServer.SetBusEffectEnabled( bus, 2, false );
			}
			return "Gun";
		}
	}

	/// <summary>
	/// The bus for anything heard through the sea (the footsteps on the sea floor): the highs and the lows both cut
	/// away, so it sounds muffled and thin, like sound carried by water (playtest 11/12).
	/// </summary>
	public static string UnderwaterBus
	{
		get
		{
			if ( AudioServer.GetBusIndex( "Underwater" ) < 0 )
			{
				AudioServer.AddBus();
				var bus = AudioServer.BusCount - 1;
				AudioServer.SetBusName( bus, "Underwater" );
				AudioServer.SetBusSend( bus, "Master" );
				// Soft and dull: a gentle low-pass with no resonant peak (the old one rang and grated).
				AudioServer.AddBusEffect( bus, new AudioEffectHighPassFilter { CutoffHz = 120f } );
				AudioServer.AddBusEffect( bus, new AudioEffectLowPassFilter { CutoffHz = 850f, Resonance = 0.4f } );
				AudioServer.AddBusEffect( bus, new AudioEffectReverb { RoomSize = 0.3f, Damping = 0.9f, Wet = 0.15f, Dry = 0.9f } );
			}
			return "Underwater";
		}
	}

	/// <summary> The bus for dock footsteps: the harsh highs of the wood recordings rolled off so they thud softly. </summary>
	public static string SoftStepBus
	{
		get
		{
			if ( AudioServer.GetBusIndex( "SoftSteps" ) < 0 )
			{
				AudioServer.AddBus();
				var bus = AudioServer.BusCount - 1;
				AudioServer.SetBusName( bus, "SoftSteps" );
				AudioServer.SetBusSend( bus, "Master" );
				AudioServer.AddBusEffect( bus, new AudioEffectHighPassFilter { CutoffHz = 90f } );
				AudioServer.AddBusEffect( bus, new AudioEffectLowPassFilter { CutoffHz = 1900f, Resonance = 0.3f } );
			}
			return "SoftSteps";
		}
	}

	/// <summary> How underwater the gun sounds (0 dry, 1 fully under). </summary>
	public static float GunUnderwater { get; private set; }

	public static void SetUnderwater( float amount )
	{
		GunUnderwater = amount;
		var bus = AudioServer.GetBusIndex( GunBus );
		if ( AudioServer.GetBusEffect( bus, 0 ) is AudioEffectLowPassFilter low ) low.CutoffHz = MathX.Lerp( 20000f, 520f, amount );
		if ( AudioServer.GetBusEffect( bus, 1 ) is AudioEffectReverb wash ) wash.Wet = 0.32f * amount;
		AudioServer.SetBusEffectEnabled( bus, 2, amount > 0.05f );
	}

	/// <summary>
	/// Online: while another player's robot runs its code (its gun, moves, axe), its "own" sounds play at the robot
	/// instead of in this player's ears, and the pad doesn't rumble. Set for the length of a method by <see cref="Remote"/>.
	/// </summary>
	public static Node3D RemoteSource { get; private set; }

	public readonly struct RemoteScope : IDisposable
	{
		readonly bool set;
		readonly Vector3 startVelocity;
		public RemoteScope( bool set, Vector3 startVelocity ) { this.set = set; this.startVelocity = startVelocity; }
		public void Dispose()
		{
			if ( !set ) return;
			// What the robot's own code did to its speed isn't a creature's shove (NetPlayer sends only those on).
			if ( RemoteSource is PlayerController c && GodotObject.IsInstanceValid( c ) ) c.GetNodeOrNull<NetPlayer>( "NetPlayer" )?.AbsorbOwnMotion( c.Velocity - startVelocity );
			RemoteSource = null;
		}
	}

	/// <summary> `using var _ = Sfx.Remote( controller );` at the top of a player method: see RemoteSource. </summary>
	public static RemoteScope Remote( PlayerController controller )
	{
		if ( controller is not { IsRemote: true } ) return default;
		RemoteSource = controller;
		return new RemoteScope( true, controller.Velocity );
	}

	/// <summary> A sound for the local player only (UI, own gun, wave banners). </summary>
	public static void Play2D( string name, float volume = 1f, float pitch = 1f, string bus = null )
	{
		if ( Muted ) return;
		if ( RemoteSource is { } source && GodotObject.IsInstanceValid( source ) ) { Play( name, source.GlobalPosition + Vector3.Up * 1.4f, volume, pitch, bus ); return; }
		var stream = Track( name );
		var root = (Engine.GetMainLoop() as SceneTree)?.CurrentScene;
		if ( stream is null || root is null ) return;
		var player = new AudioStreamPlayer { Stream = stream, VolumeDb = Mathf.LinearToDb( MathF.Max( volume, 0.0001f ) ), PitchScale = pitch, Bus = bus ?? "Master" };
		root.AddChild( player );
		player.Finished += player.QueueFree;
		player.Play();
	}
}
