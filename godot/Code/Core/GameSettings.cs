using Godot;

/// <summary>
/// The settings the pause menu changes: mouse sensitivity, volume, field of view, fullscreen. Saved to
/// user://settings.cfg and loaded at start. Scripted tests neither load nor save, so they always run on the
/// defaults and never touch the saved file.
/// </summary>
public static class GameSettings
{
	const string Path = "user://settings.cfg";
	/// <summary> Degrees per mouse pixel at sensitivity 1 (the s&box feel). </summary>
	const float BaseLook = 0.12f;

	/// <summary> Mouse sensitivity multiplier (1 = default). </summary>
	public static float Sensitivity = 1f;
	/// <summary> Master volume, 0 to 1. </summary>
	public static float Volume = 1f;
	/// <summary> The radio's music, 0 to `MusicMax` (the slider's 50%; 100% was too loud, user's ask 12/4), on top of the master volume. </summary>
	public static float MusicVolume = 0.35f;
	/// <summary> Proximity voice (`VoiceChat`): 0 off, 1 push to talk (B), 2 open mic; and how loud teammates are. </summary>
	public static int VoiceMode = 1;
	public static float VoiceVolume = 1f;
	public const float MusicMax = 0.5f;
	/// <summary> Horizontal field of view in degrees. </summary>
	public static float Fov = 90f;
	public static bool Fullscreen;
	/// <summary> Graphics: false is the lighter look for a Steam Deck (the default there), true the full one. </summary>
	public static bool FullGraphics = true;
	/// <summary> Screen look picked in the pause menu (Flat, FlatDetail or Clean); empty keeps the level's own. </summary>
	public static string Look = "";
	/// <summary> Controller: right stick look speed (1 is the default), and whether the pad rumbles. </summary>
	public static float StickSensitivity = 1f;
	public static bool Vibration = true;
	/// <summary> How strong the controller's aim assist is, 0 (off) to 1. </summary>
	public static float AimAssist = 0.5f;
	/// <summary> Gyro aiming (a pad with motion sensors, e.g. a Steam Controller): 0 off, 1 always, 2 only while aiming. </summary>
	public static int GyroMode = 1;
	/// <summary> Gyro look speed: degrees turned per degree the pad turns. </summary>
	public static float GyroSensitivity = 1.6f;
	public const float MinGyro = 0.3f, MaxGyro = 5f;
	public const float MinStick = 0.3f, MaxStick = 3f;
	/// <summary> How far out from the body the gun is held in first person, in inches from the usual spot (issue #31). </summary>
	public static float GunDistance;
	public const float MinGunDistance = -4f, MaxGunDistance = 10f;
	/// <summary> How high the gun sits in first person, in inches from the usual spot: down takes it out of view. </summary>
	public static float GunHeight;
	public const float MinGunHeight = -16f, MaxGunHeight = 4f;
	/// <summary> Which rifle design is in hand (RifleModels). </summary>
	public static string Rifle = RifleArgument() ?? "Blaster";
	/// <summary> The HUD's look (HudTheme name), picked in the dev menu. `--hudtheme <name or letter>` overrides it. </summary>
	public static string HudTheme = Argument( "--hudtheme" ) ?? global::HudTheme.ArcadeDive.Name;

	/// <summary> The robot being played (RobotClass id), picked at the dock. `--class <name>` overrides it. </summary>
	public static string RobotClass = Argument( "--class" ) ?? global::RobotClass.RamBot.Id;
	/// <summary> The address last joined online (the picker's Join box remembers it). </summary>
	/// <summary> The look picked for each robot (RobotLooks), "rambot=Aviator;hookbot=Pirate". </summary>
	public static string RobotLooks = "";
	public static string LastJoin = "";
	/// <summary> The name other players see online (the picker's Name box). </summary>
	public static string PlayerName = "";
	public static string PlayerNameOrDefault => string.IsNullOrWhiteSpace( PlayerName ) ? "Player" : PlayerName.Trim();

	static string RifleArgument() => Argument( "--rifle" );

	static string Argument( string flag )
	{
		var args = OS.GetCmdlineUserArgs();
		var i = Array.IndexOf( args, flag );
		return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
	}

	public const float MinSensitivity = 0.2f, MaxSensitivity = 3f, MinFov = 70f, MaxFov = 110f;

	/// <summary> Degrees per mouse pixel right now (before any zoom slows it). </summary>
	public static float LookSensitivity => BaseLook * Sensitivity;

	public static void Load()
	{
		if ( AutoTest.Requested ) return;
		Fullscreen = Handheld;   // the first run, before any settings are saved
		FullGraphics = !Handheld;
		var file = new ConfigFile();
		if ( file.Load( Path ) != Error.Ok ) return;
		Sensitivity = MathX.Clamp( (float)file.GetValue( "controls", "sensitivity", 1f ), MinSensitivity, MaxSensitivity );
		Volume = MathX.Clamp( (float)file.GetValue( "audio", "volume", 1f ), 0f, 1f );
		MusicVolume = MathX.Clamp( (float)file.GetValue( "audio", "music", 0.35f ), 0f, MusicMax );
		VoiceMode = Math.Clamp( (int)file.GetValue( "audio", "voice_mode", 1 ), 0, 2 );
		VoiceVolume = MathX.Clamp( (float)file.GetValue( "audio", "voice_volume", 1f ), 0f, 2f );
		Fov = MathX.Clamp( (float)file.GetValue( "video", "fov", 90f ), MinFov, MaxFov );
		Fullscreen = (bool)file.GetValue( "video", "fullscreen", Handheld );
		FullGraphics = (bool)file.GetValue( "video", "full_graphics", !Handheld );
		Look = (string)file.GetValue( "video", "look", "" );
		StickSensitivity = MathX.Clamp( (float)file.GetValue( "controller", "stick_sensitivity", 1f ), MinStick, MaxStick );
		Vibration = (bool)file.GetValue( "controller", "vibration", true );
		// A new key: the assist was made gentler and everyone starts again from the new default.
		AimAssist = MathX.Clamp( (float)file.GetValue( "controller", "aim_assist_v2", 0.5f ), 0f, 1f );
		GyroMode = Math.Clamp( (int)file.GetValue( "controller", "gyro_mode", 1 ), 0, 2 );
		GyroSensitivity = MathX.Clamp( (float)file.GetValue( "controller", "gyro_sensitivity", 1.6f ), MinGyro, MaxGyro );
		GunDistance = MathX.Clamp( (float)file.GetValue( "video", "gun_distance", 0f ), MinGunDistance, MaxGunDistance );
		GunHeight = MathX.Clamp( (float)file.GetValue( "video", "gun_height", 0f ), MinGunHeight, MaxGunHeight );
		Rifle = RifleArgument() ?? (string)file.GetValue( "game", "rifle", Rifle );
		HudTheme = Argument( "--hudtheme" ) ?? (string)file.GetValue( "game", "hud_theme", HudTheme );
		UiStyle.Theme = global::HudTheme.Find( HudTheme );
		RobotClass = Argument( "--class" ) ?? (string)file.GetValue( "game", "robot_class", RobotClass );
		RobotLooks = (string)file.GetValue( "game", "robot_looks", RobotLooks );
		LastJoin = (string)file.GetValue( "net", "last_join", LastJoin );
		PlayerName = (string)file.GetValue( "net", "name", PlayerName );
	}

	public static void Save()
	{
		if ( AutoTest.Requested ) return;
		var file = new ConfigFile();
		file.SetValue( "controls", "sensitivity", Sensitivity );
		file.SetValue( "audio", "volume", Volume );
		file.SetValue( "audio", "music", MusicVolume );
		file.SetValue( "audio", "voice_mode", VoiceMode );
		file.SetValue( "audio", "voice_volume", VoiceVolume );
		file.SetValue( "video", "fov", Fov );
		file.SetValue( "video", "fullscreen", Fullscreen );
		file.SetValue( "video", "full_graphics", FullGraphics );
		file.SetValue( "video", "look", Look );
		file.SetValue( "controller", "stick_sensitivity", StickSensitivity );
		file.SetValue( "controller", "vibration", Vibration );
		file.SetValue( "controller", "aim_assist_v2", AimAssist );
		file.SetValue( "controller", "gyro_mode", GyroMode );
		file.SetValue( "controller", "gyro_sensitivity", GyroSensitivity );
		file.SetValue( "video", "gun_distance", GunDistance );
		file.SetValue( "video", "gun_height", GunHeight );
		file.SetValue( "game", "rifle", Rifle );
		file.SetValue( "game", "hud_theme", HudTheme );
		file.SetValue( "game", "robot_class", RobotClass );
		file.SetValue( "game", "robot_looks", RobotLooks );
		file.SetValue( "net", "last_join", LastJoin );
		file.SetValue( "net", "name", PlayerName );
		file.Save( Path );
	}

	/// <summary> Running under Steam's gamescope compositor (Steam Deck game mode, Steam Machine, Big Picture on Linux). </summary>
	public static bool Gamescope => !string.IsNullOrEmpty( OS.GetEnvironment( "GAMESCOPE_WAYLAND_DISPLAY" ) ) || OS.GetEnvironment( "XDG_CURRENT_DESKTOP" ).Contains( "gamescope", StringComparison.OrdinalIgnoreCase );
	/// <summary> A Steam Deck (or gamescope, or a screen no bigger than one): fullscreen by default. </summary>
	public static bool Handheld => OS.GetEnvironment( "SteamDeck" ) == "1" || Gamescope || DisplayServer.ScreenGetSize().Y <= 800;

	/// <summary> A window bigger than the screen (1600 x 900 on a 1280 x 800 Deck desktop) is shrunk to fit and centred. </summary>
	public static void FitWindow()
	{
		if ( DisplayServer.WindowGetMode() != DisplayServer.WindowMode.Windowed ) return;
		var screen = DisplayServer.ScreenGetUsableRect( DisplayServer.WindowGetCurrentScreen() );
		var size = DisplayServer.WindowGetSize();
		var room = (Vector2I)((Vector2)screen.Size * 0.92f);
		if ( size.X <= room.X && size.Y <= room.Y ) return;
		var scale = MathF.Min( room.X / (float)size.X, room.Y / (float)size.Y );
		var fitted = new Vector2I( (int)(size.X * scale), (int)(size.Y * scale) );
		DisplayServer.WindowSetSize( fitted );
		DisplayServer.WindowSetPosition( screen.Position + (screen.Size - fitted) / 2 );
	}

	/// <summary>
	/// Full or light graphics. The light look (Steam Deck: "massive lag spikes") drops the screen-space light bounce and
	/// contact shadows (SSIL, SSAO: the heaviest per-frame passes here), makes the underwater light shafts coarser, the
	/// shadow maps smaller, and draws the 3D at 80% with FSR sharpening it back up. Each level's environment remembers
	/// what it asked for, so Full puts it back.
	/// </summary>
	public static void ApplyGraphics()
	{
		if ( Engine.GetMainLoop() is not SceneTree tree ) return;
		var full = FullGraphics;
		var view = tree.Root;
		view.Scaling3DMode = full ? Viewport.Scaling3DModeEnum.Bilinear : Viewport.Scaling3DModeEnum.Fsr;
		view.Scaling3DScale = full ? 1f : 0.8f;
		view.PositionalShadowAtlasSize = full ? 4096 : 2048;
		RenderingServer.DirectionalShadowAtlasSetSize( full ? 4096 : 2048, true );
		RenderingServer.EnvironmentSetVolumetricFogVolumeSize( full ? 64 : 40, full ? 64 : 40 );
		RenderingServer.EnvironmentSetVolumetricFogFilterActive( full );
		foreach ( var node in tree.Root.FindChildren( "*", "WorldEnvironment", true, false ) )
		{
			if ( node is not WorldEnvironment { Environment: { } env } ) continue;
			if ( !env.HasMeta( "full_ssao" ) ) { env.SetMeta( "full_ssao", env.SsaoEnabled ); env.SetMeta( "full_ssil", env.SsilEnabled ); }
			env.SsaoEnabled = full && (bool)env.GetMeta( "full_ssao" );
			env.SsilEnabled = full && (bool)env.GetMeta( "full_ssil" );
		}
	}

	/// <summary> Puts the settings into effect (sound, window, every camera and look speed). </summary>
	public static void Apply()
	{
		var master = AudioServer.GetBusIndex( "Master" );
		AudioServer.SetBusVolumeDb( master, Mathf.LinearToDb( MathF.Max( Volume, 0.0001f ) ) );
		AudioServer.SetBusMute( master, Volume <= 0.001f );
		var music = AudioServer.GetBusIndex( Radio.MusicBus );
		AudioServer.SetBusVolumeDb( music, Mathf.LinearToDb( MathF.Max( MusicVolume, 0.0001f ) ) );
		AudioServer.SetBusMute( music, MusicVolume <= 0.001f );
		if ( !AutoTest.Requested )
		{
			// Under Steam's gamescope (a Steam Deck in game mode) the game is always the whole screen; a window there
			// only gets resized under it.
			var full = Fullscreen || Gamescope;
			var now = DisplayServer.WindowGetMode();
			var isFull = now is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
			if ( isFull != full )
			{
				DisplayServer.WindowSetMode( full ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed );
				if ( !full ) FitWindow();
			}
		}
		ApplyGraphics();
		foreach ( var player in PlayerSurvivor.All )
		{
			player.Controller.FieldOfView = Fov;
			player.Controller.LookSensitivity = LookSensitivity;
		}
	}
}
