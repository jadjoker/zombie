using Godot;

/// <summary>
/// The main menu the game opens on (issue 49): the dock from out over the water, and single player or multiplayer.
/// Single player goes straight to the robots; multiplayer has the name, hosting and joining, then the robots. Shown once a
/// launch (a run started again goes to the robots), from the robot picker's Back, and from the pause menu's Main menu. Never under
/// autotest (unless the test opens it) or when launched with --host or --join.
/// </summary>
public partial class MainMenu : CanvasLayer
{
	public static bool IsOpen { get; private set; }
	/// <summary> Past the menu this launch. </summary>
	static bool passed;

	Control window, front, online;
	Button single, multi, settings, quit, host, join, back;
	LineEdit nameBox, address;
	Label status;
	readonly HashSet<Node3D> hidden = new();
	bool inSettings, joining;
	float time;

	public static MainMenu Find( SceneTree tree ) => tree.Root.FindChild( "MainMenu", true, false ) as MainMenu;
	/// <summary> The pages, for tests. </summary>
	public bool OnOnline => online.Visible;
	public bool OnSettings => inSettings;

	public override void _Ready()
	{
		Name = "MainMenu";
		Layer = 62;
		ProcessMode = ProcessModeEnum.Always;
		ProcessPriority = 1000;   // after the player has placed the camera
		window = new Control { Visible = false, Theme = UiStyle.Menu };
		window.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		AddChild( window );
		// Dark on the left, under the words, clearing to the view.
		var shade = new TextureRect { Texture = new GradientTexture2D { Gradient = new Gradient { Colors = new[] { new Color( 0f, 0.03f, 0.07f, 0.88f ), new Color( 0f, 0.03f, 0.07f, 0f ) }, Offsets = new[] { 0f, 1f } }, Width = 256, Height = 4 }, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale };
		shade.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		shade.AnchorRight = 0.75f;
		shade.MouseFilter = Control.MouseFilterEnum.Ignore;
		window.AddChild( shade );
		var margin = new MarginContainer();
		margin.SetAnchorsPreset( Control.LayoutPreset.LeftWide );
		margin.GrowHorizontal = Control.GrowDirection.End;
		margin.AddThemeConstantOverride( "margin_left", 90 );
		margin.AddThemeConstantOverride( "margin_top", 30 );
		margin.AddThemeConstantOverride( "margin_bottom", 30 );
		window.AddChild( margin );
		var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		column.AddThemeConstantOverride( "separation", 4 );
		margin.AddChild( column );
		UiStyle.Big( column, 62, Colors.White, HorizontalAlignment.Left ).Text = "RISK OF";
		UiStyle.Big( column, 92, UiStyle.Gold, HorizontalAlignment.Left ).Text = "COPYRIGHT";
		column.AddChild( new Control { CustomMinimumSize = new Vector2( 0, 34 ) } );

		front = Page( column );
		single = Item( front, "Single player", () => Go() );
		multi = Item( front, "Multiplayer", () => Show( true ) );
		settings = Item( front, "Settings", OpenSettings );
		quit = Item( front, "Quit to desktop", () => { GameSettings.Save(); GetTree().Quit(); } );

		online = Page( column );
		Caption( online, "YOUR NAME" );
		nameBox = new LineEdit { PlaceholderText = "Your name", Text = GameSettings.PlayerName, MaxLength = 16, CustomMinimumSize = new Vector2( 420, 48 ), Name = "PlayerName" };
		nameBox.TextChanged += t => GameSettings.PlayerName = t;
		nameBox.FocusExited += GameSettings.Save;
		online.AddChild( nameBox );
		host = Item( online, "Host a game", Host );
		Caption( online, "OR JOIN A FRIEND" );
		address = new LineEdit { PlaceholderText = "Host's address", Text = GameSettings.LastJoin, CustomMinimumSize = new Vector2( 420, 48 ), Name = "Address" };
		address.TextSubmitted += _ => Join();
		online.AddChild( address );
		join = Item( online, "Join", Join );
		status = new Label { Name = "Status", CustomMinimumSize = new Vector2( 420, 30 ) };
		status.AddThemeColorOverride( "font_color", UiStyle.Readout );
		online.AddChild( status );
		back = Item( online, "Back", () => Show( false ) );
		online.Visible = false;

		Net.StatusChanged += NetChanged;
		Controls.Changed += SchemeChanged;
		if ( !AutoTest.Requested ) CallDeferred( MethodName.OpenAtStart );
	}

	static VBoxContainer Page( Control parent )
	{
		var page = new VBoxContainer();
		page.AddThemeConstantOverride( "separation", 12 );
		parent.AddChild( page );
		return page;
	}

	static Button Item( Control parent, string text, Action pressed )
	{
		var b = new Button { Text = text, Name = text, CustomMinimumSize = new Vector2( 420, 60 ) };
		b.AddThemeFontSizeOverride( "font_size", 28 );
		b.Pressed += () => { Sfx.Play2D( "ui_click", 0.5f ); pressed(); };
		parent.AddChild( b );
		return b;
	}

	static void Caption( Control parent, string text )
	{
		var l = new Label { Text = text };
		l.AddThemeColorOverride( "font_color", UiStyle.Gold );
		parent.AddChild( l );
	}

	void OpenAtStart()
	{
		var args = OS.GetCmdlineUserArgs();
		if ( passed || Net.Online || args.Contains( "--host" ) || args.Contains( "--join" ) ) { passed = true; return; }
		if ( DockHouse.Current is not null && DockHouse.WeaponsHeld ) SetOpen( true );
	}

	/// <summary> Whether the robot picker should wait for this menu. </summary>
	public static bool Waiting => IsOpen;

	/// <summary> Out of the run and back here (pause menu): the level is built afresh. </summary>
	public static void Return( SceneTree tree )
	{
		GameSettings.Save();
		Net.Instance?.Leave();
		passed = false;
		tree.ReloadCurrentScene();
	}

	public void SetOpen( bool open )
	{
		if ( IsOpen == open ) return;
		IsOpen = open;
		window.Visible = open;
		if ( GetTree().Root.FindChild( "Hud", true, false ) is CanvasLayer hud ) hud.Visible = !open;
		if ( open ) HideGuns();
		else { foreach ( var g in hidden ) if ( IsInstanceValid( g ) ) g.Visible = true; hidden.Clear(); }
		GetTree().Paused = open && !Net.Online;
		Input.MouseMode = open ? Controls.MenuMouse : Input.MouseModeEnum.Captured;
		joining = false;
		if ( open ) Show( false );
	}

	/// <summary> Nothing in hand in the menu's view (whatever was out comes back when it closes). </summary>
	void HideGuns()
	{
		if ( Level.Current?.Player?.Camera is not { } camera || !IsInstanceValid( camera ) ) return;
		foreach ( var gun in camera.GetChildren() )
			if ( gun is Node3D { Visible: true } g ) { g.Visible = false; hidden.Add( g ); }
	}

	/// <summary> Multiplayer's page (true), or the first one. </summary>
	void Show( bool multiplayer )
	{
		if ( !multiplayer && joining ) { joining = false; Net.Instance?.Leave(); }
		front.Visible = !multiplayer;
		online.Visible = multiplayer;
		status.Text = "";
		if ( multiplayer ) host.GrabFocus(); else single.GrabFocus();
	}

	/// <summary> On to the robots. </summary>
	void Go()
	{
		passed = true;
		SetOpen( false );
		ClassPicker.Find( GetTree() )?.SetOpen( true );
	}

	void Host()
	{
		GameSettings.Save();
		Net.Instance?.HostGame( Net.DefaultPort );
		if ( Net.IsHost ) Go(); else status.Text = Net.Status;
	}

	void Join()
	{
		if ( string.IsNullOrWhiteSpace( address.Text ) ) { status.Text = "Type the host's address first"; address.GrabFocus(); return; }
		GameSettings.LastJoin = address.Text.Trim();
		GameSettings.Save();
		joining = true;
		Net.Instance?.JoinGame( address.Text, Net.DefaultPort );
	}

	void NetChanged()
	{
		if ( !IsOpen ) return;
		// A failed join ends on "Offline" right after saying why: the why stays up.
		if ( !(Net.Status == "Offline" && status.Text.Length > 0) ) status.Text = Net.Status;
	}

	void SchemeChanged( Scheme scheme ) { if ( IsOpen && !inSettings ) Input.MouseMode = Controls.MenuMouse; }

	void OpenSettings()
	{
		if ( GetTree().Root.FindChild( "PauseMenu", true, false ) is not PauseMenu menu ) return;
		inSettings = true;
		window.Visible = false;
		menu.SetOpen( true );
		menu.ShowPage( false );
	}

	public override void _Process( double delta )
	{
		if ( !IsOpen ) return;
		time += (float)delta;
		if ( inSettings && !PauseMenu.IsOpen )
		{
			inSettings = false;
			window.Visible = true;
			GetTree().Paused = !Net.Online;
			Input.MouseMode = Controls.MenuMouse;
			settings.GrabFocus();
		}
		if ( GetTree().Root.FindChild( "Hud", true, false ) is CanvasLayer { Visible: true } hud ) hud.Visible = false;
		if ( joining && Net.IsClient && Net.Connected ) { Go(); return; }
		if ( joining && !Net.Online ) joining = false;
		HideGuns();   // (closing the settings shows it again)
		// The view: drifting slowly out over the water, looking back at the dock.
		if ( DockHouse.Current is { } dock && Level.Current?.Player?.Camera is { } camera && IsInstanceValid( camera ) ) camera.GlobalTransform = dock.MenuView( time );
	}

	public override void _Input( InputEvent e )
	{
		if ( !IsOpen || inSettings || ShaderPrep.Active ) return;
		if ( Controls.IsMirror( e ) || Controls.PadMouse( e ) ) { GetViewport().SetInputAsHandled(); return; }
		if ( !(e.IsActionPressed( "pause" ) || e.IsActionPressed( "ui_cancel" )) ) return;
		GetViewport().SetInputAsHandled();
		if ( online.Visible ) Show( false );
	}

	public override void _ExitTree()
	{
		Net.StatusChanged -= NetChanged;
		Controls.Changed -= SchemeChanged;
		if ( IsOpen ) { IsOpen = false; GetTree().Paused = false; }
	}
}
