using Godot;

/// <summary>
/// The pause menu (Esc): stops the game and opens on the skill trees (SkillTreePage); the arrow on the right (or a
/// bumper on a pad) goes to the menu page with Resume, the settings (mouse sensitivity, volume, field of view,
/// fullscreen), Restart, the dev menu (where builds allow it) and Quit. Settings take effect as they are changed and are saved when the menu closes.
/// </summary>
public partial class PauseMenu : CanvasLayer
{
	public static bool IsOpen { get; private set; }

	Label hint;
	Control window;
	Button resume;
	PanelContainer panel;
	Label title;
	Button changeRobot, restart, mainMenu, devMenu;
	SkillTreePage skillPage;
	CenterContainer menuPage;
	Button backArrow;
	ScrollContainer menuScroll;
	VBoxContainer menuColumn;
	static readonly Color Accent = new( "5fffe0" );
	/// <summary> The skill trees are showing (false: the menu page). </summary>
	public bool OnSkills => skillPage?.Visible ?? false;

	public override void _Ready()
	{
		Name = "PauseMenu";
		Layer = 60;
		ProcessMode = ProcessModeEnum.Always;   // it has to work while everything else is stopped

		Controls.Changed += OnSchemeChanged;
		UiStyle.Changed += Restyle;
		window = new Control { Visible = false, Theme = UiStyle.Menu };
		window.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		AddChild( window );
		var backdrop = new ColorRect { Color = new Color( 0f, 0.02f, 0.05f, 0.6f ) };
		backdrop.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		window.AddChild( backdrop );

		// The skill trees come first; the menu is a page to the right of them.
		skillPage = new SkillTreePage { Resume = () => SetOpen( false ), ShowMenu = () => ShowPage( false ) };
		window.AddChild( skillPage );

		var center = new CenterContainer();
		center.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		window.AddChild( center );
		menuPage = center;
		backArrow = new Button { Name = "Skills", Text = "‹\nSKILLS", CustomMinimumSize = new Vector2( 112, 160 ) };
		backArrow.AddThemeFontSizeOverride( "font_size", 30 );
		backArrow.SetAnchorsPreset( Control.LayoutPreset.CenterLeft );
		backArrow.OffsetLeft = 16; backArrow.OffsetRight = 128; backArrow.OffsetTop = -80; backArrow.OffsetBottom = 80;
		backArrow.Pressed += () => ShowPage( true );
		window.AddChild( backArrow );
		panel = new PanelContainer { CustomMinimumSize = new Vector2( 560, 0 ) };
		center.AddChild( panel );
		// The settings list is taller than a small or 16:10 screen (a Steam Deck): it scrolls, following the pad's focus.
		menuScroll = new ScrollContainer { Name = "MenuScroll", FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		panel.AddChild( menuScroll );
		var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		column.AddThemeConstantOverride( "separation", 14 );
		menuScroll.AddChild( column );
		menuColumn = column;
		GetViewport().SizeChanged += FitMenu;

		title = UiStyle.Big( column, 52, UiStyle.Gold );
		title.Text = "PAUSED";

		resume = MenuButton( "Resume", () => SetOpen( false ) );
		column.AddChild( resume );
		// Before the dive the robot can still be changed.
		changeRobot = MenuButton( "Change robot", () => { SetOpen( false ); ClassPicker.Find( GetTree() )?.SetOpen( true ); } );
		column.AddChild( changeRobot );
		column.AddChild( new HSeparator() );

		column.AddChild( Slider( "Mouse sensitivity", GameSettings.MinSensitivity, GameSettings.MaxSensitivity, 0.05f, () => GameSettings.Sensitivity, v => GameSettings.Sensitivity = v, v => $"{v:0.00}x" ) );
		column.AddChild( Slider( "Stick sensitivity", GameSettings.MinStick, GameSettings.MaxStick, 0.05f, () => GameSettings.StickSensitivity, v => GameSettings.StickSensitivity = v, v => $"{v:0.00}x" ) );
		var vibration = new Button { ToggleMode = true, ButtonPressed = GameSettings.Vibration, Name = "Vibration", CustomMinimumSize = new Vector2( 0, 40 ) };
		vibration.AddThemeFontSizeOverride( "font_size", 20 );
		vibration.Text = GameSettings.Vibration ? "Controller vibration: On" : "Controller vibration: Off";
		vibration.Toggled += on => { GameSettings.Vibration = on; vibration.Text = on ? "Controller vibration: On" : "Controller vibration: Off"; if ( on ) Controls.Rumble( 0.5f ); };
		column.AddChild( vibration );
		column.AddChild( Slider( "Aim assist", 0f, 1f, 0.05f, () => GameSettings.AimAssist, v => GameSettings.AimAssist = v, v => v <= 0f ? "Off" : $"{v * 100f:0}%" ) );
		// Gyro aiming (Steam Controller, DualSense, Switch Pro...): off, always, or only on the sights; its speed; a recalibration.
		string GyroText() => $"Gyro aiming: {(GameSettings.GyroMode switch { 0 => "Off", 1 => "On", _ => "While aiming" })}{(Controls.HasGyro ? "" : "  (no gyro found)")}";
		var gyroMode = new Button { Name = "Gyro", CustomMinimumSize = new Vector2( 0, 40 ), Text = GyroText() };
		gyroMode.AddThemeFontSizeOverride( "font_size", 20 );
		gyroMode.Pressed += () => { GameSettings.GyroMode = (GameSettings.GyroMode + 1) % 3; GameSettings.Save(); gyroMode.Text = GyroText(); };
		column.AddChild( gyroMode );
		column.AddChild( Slider( "Gyro sensitivity", GameSettings.MinGyro, GameSettings.MaxGyro, 0.1f, () => GameSettings.GyroSensitivity, v => GameSettings.GyroSensitivity = v, v => $"{v:0.0}x" ) );
		var calibrate = new Button { Name = "Calibrate Gyro", CustomMinimumSize = new Vector2( 0, 40 ), Text = "Calibrate gyro (put the controller down first)" };
		calibrate.AddThemeFontSizeOverride( "font_size", 20 );
		calibrate.Pressed += () => { Controls.CalibrateGyro(); calibrate.Text = "Calibrating... keep it still"; GetTree().CreateTimer( 1.4, true, false, true ).Timeout += () => calibrate.Text = "Calibrate gyro (put the controller down first)"; };
		column.AddChild( calibrate );
		// Proximity voice (#101): off, push to talk, or open mic, and how loud teammates are.
		string VoiceText() => $"Voice chat: {(GameSettings.VoiceMode switch { 0 => "Off", 1 => "Push to talk (B)", _ => "Open mic" })}";
		var voiceMode = new Button { Name = "Voice", CustomMinimumSize = new Vector2( 0, 40 ), Text = VoiceText() };
		voiceMode.AddThemeFontSizeOverride( "font_size", 20 );
		voiceMode.Pressed += () => { GameSettings.VoiceMode = (GameSettings.VoiceMode + 1) % 3; GameSettings.Save(); voiceMode.Text = VoiceText(); };
		column.AddChild( voiceMode );
		column.AddChild( Slider( "Voice volume", 0f, 2f, 0.05f, () => GameSettings.VoiceVolume, v => GameSettings.VoiceVolume = v, v => $"{v * 100f:0}%" ) );
		column.AddChild( Slider( "Music volume", 0f, GameSettings.MusicMax, 0.05f, () => GameSettings.MusicVolume, v => GameSettings.MusicVolume = MathF.Min( v, GameSettings.MusicMax ), v => $"{v * 100f:0}%" ) );
		column.AddChild( Slider( "Volume", 0f, 1f, 0.05f, () => GameSettings.Volume, v => GameSettings.Volume = v, v => $"{v * 100f:0}%" ) );
		column.AddChild( Slider( "Field of view", GameSettings.MinFov, GameSettings.MaxFov, 1f, () => GameSettings.Fov, v => GameSettings.Fov = v, v => $"{v:0}" ) );
		column.AddChild( Slider( "Gun up and down", GameSettings.MinGunHeight, GameSettings.MaxGunHeight, 0.5f, () => GameSettings.GunHeight, v => GameSettings.GunHeight = v, v => v == 0f ? "Default" : $"{v:+0.0;-0.0}" ) );
		column.AddChild( Slider( "Gun toward and away", GameSettings.MinGunDistance, GameSettings.MaxGunDistance, 0.5f, () => GameSettings.GunDistance, v => GameSettings.GunDistance = v, v => v == 0f ? "Default" : $"{v:+0.0;-0.0}" ) );
		var full = new Button { ToggleMode = true, ButtonPressed = GameSettings.Fullscreen, Name = "Fullscreen", CustomMinimumSize = new Vector2( 0, 40 ) };
		full.AddThemeFontSizeOverride( "font_size", 20 );
		full.Text = GameSettings.Fullscreen ? "Fullscreen: On" : "Fullscreen: Off";
		full.Toggled += on => { GameSettings.Fullscreen = on; full.Text = on ? "Fullscreen: On" : "Fullscreen: Off"; GameSettings.Apply(); };
		column.AddChild( full );
		string GraphicsText() => GameSettings.FullGraphics ? "Graphics: Full" : "Graphics: Light (Steam Deck)";
		var graphics = new Button { Name = "Graphics", CustomMinimumSize = new Vector2( 0, 40 ), Text = GraphicsText() };
		graphics.AddThemeFontSizeOverride( "font_size", 20 );
		graphics.Pressed += () => { GameSettings.FullGraphics = !GameSettings.FullGraphics; GameSettings.ApplyGraphics(); graphics.Text = GraphicsText(); };
		column.AddChild( graphics );
		// Screen look: Flat (colour bands), Flat + detail (the bands with the textures kept), Clean (as rendered, soft ink).
		GlobalStylize.Look[] looks = { GlobalStylize.Look.Flat, GlobalStylize.Look.FlatDetail, GlobalStylize.Look.Clean };
		static string LookText( GlobalStylize.Look l ) => "Screen look: " + l switch { GlobalStylize.Look.FlatDetail => "Flat + detail", GlobalStylize.Look.Clean => "Clean", _ => "Flat" };
		var look = new Button { Name = "Look", CustomMinimumSize = new Vector2( 0, 40 ), Text = LookText( GlobalStylize.Current?.Style ?? GlobalStylize.Look.Flat ) };
		look.AddThemeFontSizeOverride( "font_size", 20 );
		look.Pressed += () =>
		{
			var now = GlobalStylize.Current?.Style ?? GlobalStylize.Look.Flat;
			var next = looks[( Array.IndexOf( looks, now ) + 1 ) % looks.Length];
			if ( GlobalStylize.Current is { } g ) g.Style = next;
			GameSettings.Look = next.ToString();
			GameSettings.Save();
			look.Text = LookText( next );
		};
		column.AddChild( look );

		column.AddChild( new HSeparator() );
		restart = MenuButton( "Restart", Restart );
		column.AddChild( restart );
		mainMenu = MenuButton( "Main menu", () => { SetOpen( false ); MainMenu.Return( GetTree() ); } );
		column.AddChild( mainMenu );
		devMenu = MenuButton( "Dev menu", OpenDevMenu );
		if ( DevMenu.Allowed ) column.AddChild( devMenu ); else devMenu.QueueFree();
		column.AddChild( MenuButton( "Quit to desktop", () => { GameSettings.Save(); GetTree().Quit(); } ) );

		hint = new Label { Text = "Esc to resume", HorizontalAlignment = HorizontalAlignment.Center };
		hint.AddThemeColorOverride( "font_color", UiStyle.Readout with { A = 0.7f } );
		hint.AddThemeFontOverride( "font", UiStyle.MonoWide );
		column.AddChild( hint );
		Restyle();
	}

	/// <summary> The HUD theme changed: the menu's buttons, panel and title follow it. </summary>
	void Restyle()
	{
		window.Theme = UiStyle.Menu;
		var frame = UiStyle.Frame( 1.6f, UiStyle.PanelDeep, 22 );
		if ( UiStyle.Theme.Frame is HudTheme.FrameLook.Suit or HudTheme.FrameLook.Brackets or HudTheme.FrameLook.None ) frame.BorderColor = UiStyle.Teal with { A = 0.75f };
		if ( UiStyle.Theme.Frame == HudTheme.FrameLook.None ) frame.SetBorderWidthAll( 2 );
		panel.AddThemeStyleboxOverride( "panel", frame );
		UiStyle.StyleBig( title, 52, UiStyle.Theme.LightPanel ? UiStyle.Theme.PanelNumber : UiStyle.Theme.Wave );
	}

	/// <summary> With a pad the cursor is hidden (the buttons are picked with the stick and A); with a mouse it shows. </summary>
	static Input.MouseModeEnum MenuMouse() => Controls.MenuMouse;

	void UpdateHint() { if ( hint is not null ) hint.Text = $"{Controls.Label( "pause" )} to resume"; }

	void OnSchemeChanged( Scheme scheme )
	{
		UpdateHint();
		if ( IsOpen ) Input.MouseMode = MenuMouse();
	}

	public override void _ExitTree()
	{
		Controls.Changed -= OnSchemeChanged;
		if ( GetViewport() is { } v ) v.SizeChanged -= FitMenu;
		UiStyle.Changed -= Restyle;
		// Never leave the game stopped behind us (a level change while paused).
		if ( IsOpen ) { IsOpen = false; GetTree().Paused = false; }
	}

	static Button MenuButton( string text, Action pressed )
	{
		var b = new Button { Text = text, CustomMinimumSize = new Vector2( 0, 46 ), Name = text };
		b.AddThemeFontSizeOverride( "font_size", 22 );
		b.Pressed += pressed;
		return b;
	}

	/// <summary> A labelled slider row: name, slider, the value in words. Changes apply at once. </summary>
	static Control Slider( string name, float min, float max, float step, Func<float> get, Action<float> set, Func<float, string> show )
	{
		var row = new HBoxContainer { Name = name };
		row.AddThemeConstantOverride( "separation", 14 );
		var label = new Label { Text = name, CustomMinimumSize = new Vector2( 190, 0 ) };
		label.AddThemeFontSizeOverride( "font_size", 20 );
		row.AddChild( label );
		var slider = new HSlider { MinValue = min, MaxValue = max, Step = step, Value = get(), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, Name = "Slider" };
		row.AddChild( slider );
		var value = new Label { Text = show( get() ), CustomMinimumSize = new Vector2( 70, 0 ), HorizontalAlignment = HorizontalAlignment.Right };
		value.AddThemeFontSizeOverride( "font_size", 20 );
		row.AddChild( value );
		slider.ValueChanged += v =>
		{
			set( (float)v );
			value.Text = show( (float)v );
			GameSettings.Apply();
		};
		return row;
	}

	/// <summary> The settings list as tall as it is, or as the screen has room for (then it scrolls). </summary>
	public void FitMenu()
	{
		if ( menuScroll is null || !IsInstanceValid( menuScroll ) ) return;
		var room = GetViewport().GetVisibleRect().Size;
		var want = menuColumn.GetCombinedMinimumSize();
		menuScroll.CustomMinimumSize = new Vector2( want.X + 12f, MathF.Min( want.Y, room.Y - 110f ) );
	}

	/// <summary> The HUD hides behind the full-screen skill trees (it shows behind the menu page as before). </summary>
	void ShowHud( bool show )
	{
		if ( GetTree().Root.FindChild( "Hud", true, false ) is CanvasLayer hud ) hud.Visible = show;
	}

	/// <summary> Shows the skill trees (true) or the menu page (false). </summary>
	public void ShowPage( bool skills )
	{
		if ( MainMenu.IsOpen ) skills = false;   // only the settings, from there
		skillPage.Visible = skills;
		menuPage.Visible = !skills;
		backArrow.Visible = !skills && !MainMenu.IsOpen;
		ShowHud( !skills );
		if ( skills ) { skillPage.Open(); skillPage.ResumeButton.GrabFocus(); }
		else { FitMenu(); menuScroll.ScrollVertical = 0; resume.GrabFocus(); }
		Sfx.Play2D( "ui_click", 0.5f );
	}

	public override void _Input( InputEvent e )
	{
		if ( Controls.IsMirror( e ) ) { GetViewport().SetInputAsHandled(); return; }   // a doubled pad (Steam Deck)
		if ( IsOpen && Controls.PadMouse( e ) ) { GetViewport().SetInputAsHandled(); return; }   // a pad's menu ignores the trackpad mouse
		// A bumper flips between the skill trees and the menu.
		if ( IsOpen && e is InputEventJoypadButton { Pressed: true } pad && pad.ButtonIndex is JoyButton.LeftShoulder or JoyButton.RightShoulder )
		{
			GetViewport().SetInputAsHandled();
			ShowPage( pad.ButtonIndex == JoyButton.LeftShoulder );
			return;
		}
		// Esc or the pad's Start pauses and resumes; the pad's B (cancel) also closes it.
		if ( !(e.IsActionPressed( "pause" ) || ((IsOpen || DevMenu.IsOpen || ModelViewer.IsOpen) && e.IsActionPressed( "ui_cancel" ))) ) return;
		GetViewport().SetInputAsHandled();
		// One toggle per press, however many copies of it come in (a doubled pad, a key and a pad mapped together).
		if ( Time.GetTicksMsec() - lastToggle < 200 ) return;
		lastToggle = Time.GetTicksMsec();
		// Esc backs out of the dev menu first.
		if ( DevMenu.IsOpen && !IsOpen ) { (GetTree().Root.FindChild( "DevMenu", true, false ) as DevMenu)?.SetOpen( false ); return; }
		// Then out of the model viewer.
		if ( ModelViewer.IsOpen && !IsOpen ) { ModelViewer.Instance.Close(); return; }
		SetOpen( !IsOpen );
	}

	ulong lastToggle;

	/// <summary>
	/// The window lost focus (the Steam button or quick menu on a Deck, alt-tab): playing alone, the game pauses
	/// rather than carrying on behind the overlay. Back in focus, the mouse is taken again (or freed for the menu).
	/// </summary>
	public override void _Notification( int what )
	{
		if ( what == NotificationApplicationFocusOut )
		{
			if ( !AutoTest.Requested && !IsOpen && !DevMenu.IsOpen && !ClassPicker.IsOpen && !Net.Online && Clock.Real > 3.0 && GetTree().CurrentScene is not null && PlayerSurvivor.Local is not null )
			{
				SetOpen( true );
				ShowPage( false );
			}
		}
		else if ( what == NotificationApplicationFocusIn )
		{
			if ( IsOpen ) Input.MouseMode = MenuMouse();
			else if ( !DevMenu.IsOpen && !ModelViewer.IsOpen && !ClassPicker.IsOpen && !EmoteWheel.IsOpen && PlayerSurvivor.Local is not null ) Input.MouseMode = Input.MouseModeEnum.Captured;
		}
	}

	public void SetOpen( bool open )
	{
		if ( IsOpen == open ) return;
		IsOpen = open;
		window.Visible = open;
		GetTree().Paused = open && !Net.Online;   // online the game runs on behind it
		Input.MouseMode = open ? MenuMouse() : Input.MouseModeEnum.Captured;
		UpdateHint();
		changeRobot.Visible = DockHouse.Current is not null && DockHouse.WeaponsHeld && !MainMenu.IsOpen;
		if ( IsInstanceValid( devMenu ) ) devMenu.Visible = !MainMenu.IsOpen;
		restart.Visible = mainMenu.Visible = !MainMenu.IsOpen;
		title.Text = MainMenu.IsOpen ? "SETTINGS" : "PAUSED";
		resume.Text = MainMenu.IsOpen ? "Back" : "Resume";
		if ( open ) { skillPage.Visible = true; menuPage.Visible = false; backArrow.Visible = false; skillPage.Open(); skillPage.ResumeButton.GrabFocus(); }
		else GameSettings.Save();
		ShowHud( !open );
	}

	/// <summary> Hands over to the dev menu: the game stays paused behind it, and Esc closes it back to the game. </summary>
	void OpenDevMenu()
	{
		SetOpen( false );
		(GetTree().Root.FindChild( "DevMenu", true, false ) as DevMenu)?.SetOpen( true );
	}

	void Restart()
	{
		GameSettings.Save();
		SetOpen( false );
		GetTree().ReloadCurrentScene();
	}
}
