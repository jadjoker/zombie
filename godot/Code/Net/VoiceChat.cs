using Godot;

/// <summary>
/// Proximity voice chat (friendslop, user's ask, issues #78 and #101), Godot only, no packages: the mic
/// (`AudioStreamMicrophone` on a muted `VoiceMic` bus with an `AudioEffectCapture`) is cut to <see cref="Rate"/> Hz
/// mono, squeezed to 8-bit mu-law and sent in <see cref="PacketSeconds"/> packets (`Net.SendVoice`, unreliable). Each
/// teammate's voice plays from their robot's head (an `AudioStreamPlayer3D` fed by an `AudioStreamGenerator`), heard
/// out to <see cref="Hear"/> m and through the `Voice` bus's radio filter (300 to 3400 Hz, a touch of crunch), so it
/// sounds like a diving helmet radio; underwater the Master muffle covers it too. `GameSettings.VoiceMode`: 0 off,
/// 1 push to talk (hold B, the default), 2 open mic (a noise gate, <see cref="Gate"/>). Online only.
/// Needs `audio/driver/enable_input` (project.godot).
/// </summary>
public partial class VoiceChat : Node
{
	public const int Rate = 12000;
	public const float Hear = 30f, FullUntil = 4f, Gate = 0.02f, GateHold = 0.4f, PacketSeconds = 0.04f;
	public static VoiceChat Current { get; private set; }
	/// <summary> Tests: packets sent, packets heard, voice frames pushed to a speaker. </summary>
	public static int Sent, Received, FramesPlayed;
	/// <summary> Tests: talk a tone instead of the mic. </summary>
	public static bool TestTalk;
	/// <summary> Is the local player sending right now (HUD). </summary>
	public static bool Talking { get; private set; }

	static readonly Dictionary<long, double> talkingUntil = new();
	readonly Dictionary<long, (AudioStreamPlayer3D Player, AudioStreamGeneratorPlayback Playback)> voices = new();
	readonly List<byte> pending = new( 1024 );
	AudioEffectCapture capture;
	AudioStreamPlayer mic;
	float bucket, gateLeft, toneTime;
	int bucketCount;

	public static bool IsTalking( long peer ) => talkingUntil.TryGetValue( peer, out var until ) && Clock.Real < until;

	public static void Ensure( Node parent )
	{
		if ( Current is not null && IsInstanceValid( Current ) ) return;
		Current = new VoiceChat { Name = "VoiceChat" };
		parent.AddChild( Current );
	}

	public override void _ExitTree() { if ( Current == this ) Current = null; }

	public override void _Ready()
	{
		// The radio: a band-pass and a little crunch on every teammate's voice.
		var voice = Bus( "Voice" );
		if ( AudioServer.GetBusEffectCount( voice ) == 0 )
		{
			AudioServer.AddBusEffect( voice, new AudioEffectHighPassFilter { CutoffHz = 300f } );
			AudioServer.AddBusEffect( voice, new AudioEffectLowPassFilter { CutoffHz = 3400f } );
			AudioServer.AddBusEffect( voice, new AudioEffectDistortion { Mode = AudioEffectDistortion.ModeEnum.Clip, Drive = 0.25f, PreGain = 4f, PostGain = -3f } );
		}
	}

	static int Bus( string name )
	{
		var i = AudioServer.GetBusIndex( name );
		if ( i >= 0 ) return i;
		AudioServer.AddBus();
		i = AudioServer.BusCount - 1;
		AudioServer.SetBusName( i, name );
		AudioServer.SetBusSend( i, "Master" );
		return i;
	}

	void StartMic()
	{
		if ( mic is not null ) return;
		var bus = Bus( "VoiceMic" );
		AudioServer.SetBusMute( bus, true );   // heard only by the capture, never played back to yourself
		capture = new AudioEffectCapture { BufferLength = 0.5f };
		AudioServer.AddBusEffect( bus, capture );
		mic = new AudioStreamPlayer { Name = "Mic", Stream = new AudioStreamMicrophone(), Bus = "VoiceMic" };
		AddChild( mic );
		mic.Play();
	}

	void StopMic()
	{
		if ( mic is null ) return;
		mic.Stop();
		mic.QueueFree();
		mic = null;
		var bus = AudioServer.GetBusIndex( "VoiceMic" );
		if ( bus >= 0 ) for ( var i = AudioServer.GetBusEffectCount( bus ) - 1; i >= 0; i-- ) AudioServer.RemoveBusEffect( bus, i );
		capture = null;
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		Talking = false;
		if ( !Net.Online ) { StopMic(); return; }
		var mode = GameSettings.VoiceMode;
		if ( mode == 0 && !TestTalk ) { StopMic(); return; }
		if ( !TestTalk ) StartMic();
		var menus = PauseMenu.IsOpen || DevMenu.IsOpen;
		var want = TestTalk || (mode == 1 ? Input.IsActionPressed( "voice" ) && !menus : mode == 2);
		if ( TestTalk )
		{
			// A warbling tone, as if someone were talking.
			var n = (int)(Rate * dt);
			for ( var i = 0; i < n; i++ )
			{
				toneTime += 1f / Rate;
				Add( 0.3f * MathF.Sin( 2f * MathF.PI * (220f + 60f * MathF.Sin( toneTime * 5f )) * toneTime ), true );
			}
			Talking = true;
		}
		else if ( capture is not null && capture.GetFramesAvailable() is var count and > 0 )
		{
			// Box-filtered down to `Rate` (each sample the mean of the mix-rate frames it covers).
			var frames = capture.GetBuffer( count );
			var step = AudioServer.GetMixRate() / Rate;
			var loud = 0f;
			foreach ( var f in frames )
			{
				var v = (f.X + f.Y) * 0.5f;
				loud = MathF.Max( loud, MathF.Abs( v ) );
				bucket += v;
				if ( ++bucketCount < step ) continue;
				var sample = bucket / bucketCount;
				bucket = 0f; bucketCount = 0;
				if ( want && (mode == 1 || gateLeft > 0f) ) Add( sample, true );
			}
			// Open mic: talking opens the gate, and it stays open a moment after.
			gateLeft = loud > Gate ? GateHold : gateLeft - dt;
			Talking = want && (mode == 1 || gateLeft > 0f);
		}
		if ( !Talking && pending.Count > 0 ) Flush();
	}

	void Add( float sample, bool send )
	{
		if ( !send ) return;
		pending.Add( MuLaw( sample ) );
		if ( pending.Count >= (int)(Rate * PacketSeconds) ) Flush();
	}

	void Flush()
	{
		if ( pending.Count == 0 ) return;
		Net.Instance?.SendVoice( pending.ToArray() );
		pending.Clear();
		Sent++;
	}

	/// <summary> A packet of a teammate's voice arrives: play it from their robot. </summary>
	public static void Heard( long peer, byte[] data )
	{
		Received++;
		talkingUntil[peer] = Clock.Real + 0.3;
		if ( Current is not { } me || data is null || data.Length == 0 ) return;
		var speaker = me.Speaker( peer );
		if ( speaker is not { } s ) return;
		s.Player.VolumeDb = Mathf.LinearToDb( MathF.Max( 0.001f, GameSettings.VoiceVolume * 1.6f ) );
		var free = s.Playback.GetFramesAvailable();
		var n = Math.Min( free, data.Length );
		for ( var i = 0; i < n; i++ )
		{
			var v = Unlaw( data[i] );
			s.Playback.PushFrame( new Vector2( v, v ) );
		}
		FramesPlayed += n;
	}

	(AudioStreamPlayer3D Player, AudioStreamGeneratorPlayback Playback)? Speaker( long peer )
	{
		if ( voices.TryGetValue( peer, out var v ) && IsInstanceValid( v.Player ) && v.Player.Playing && v.Playback is not null ) return v;
		if ( Net.RemoteOf( peer ) is not { } robot ) return null;
		if ( voices.TryGetValue( peer, out var old ) && IsInstanceValid( old.Player ) ) old.Player.QueueFree();
		var player = new AudioStreamPlayer3D
		{
			Name = "Voice",
			Stream = new AudioStreamGenerator { MixRate = Rate, BufferLength = 0.4f },
			Bus = "Voice",
			MaxDistance = Hear,
			UnitSize = FullUntil,
			AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
			Position = Vector3.Up * 1.6f,
		};
		robot.AddChild( player );
		player.Play();
		if ( player.GetStreamPlayback() is not AudioStreamGeneratorPlayback playback ) return null;
		voices[peer] = (player, playback);
		return voices[peer];
	}

	// ---- mu-law: 8 bits a sample, loud and quiet both kept ----

	static byte MuLaw( float x )
	{
		var s = (int)(Math.Clamp( x, -1f, 1f ) * 32635f);
		var sign = s < 0 ? 0x80 : 0;
		if ( s < 0 ) s = -s;
		s += 0x84;
		var exponent = 7;
		for ( var mask = 0x4000; (s & mask) == 0 && exponent > 0; mask >>= 1 ) exponent--;
		var mantissa = (s >> (exponent + 3)) & 0x0F;
		return (byte)~(sign | (exponent << 4) | mantissa);
	}

	static float Unlaw( byte b )
	{
		var u = ~b & 0xFF;
		var sign = u & 0x80;
		var exponent = (u >> 4) & 0x07;
		var mantissa = u & 0x0F;
		var s = (((mantissa << 3) + 0x84) << exponent) - 0x84;
		return (sign != 0 ? -s : s) / 32635f;
	}
}
