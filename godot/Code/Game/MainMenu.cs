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

	Control window, front, online, face;
	NoDumpingSign sign;
	/// <summary> The menu's size before it is scaled onto the sign's face. </summary>
	static readonly Vector2 FaceSize = new( 480f, 720f );
	static readonly Color Paint = new( 0.13f, 0.15f, 0.2f ), PaintRed = new( 0.78f, 0.1f, 0.08f );
	Button single, multi, settings, quit, host, join, back;
	LineEdit nameBox, address;
	Label status;
	readonly HashSet<Node3D> hidden = new();
	bool inSettings, joining, planetFramed;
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
		// The words are painted on the NO DUMPING sign (user's ask): a box of FaceSize laid over the sign's face each frame.
		face = new Control { Name = "Sign Face", Size = FaceSize, PivotOffset = FaceSize * 0.5f, MouseFilter = Control.MouseFilterEnum.Ignore };
		window.AddChild( face );
		var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, Size = FaceSize };
		column.AddThemeConstantOverride( "separation", 4 );
		face.AddChild( column );
		// The version, small along the bottom of the sign (user's ask), so both players can see they're on the same build.
		var version = new Label { Name = "Version", Text = GameVersion.Text, HorizontalAlignment = HorizontalAlignment.Center, Position = new Vector2( 0f, FaceSize.Y - 46f ), Size = new Vector2( FaceSize.X, 40f ), MouseFilter = Control.MouseFilterEnum.Ignore };
		version.AddThemeFontOverride( "font", UiStyle.LabelBold );
		version.AddThemeFontSizeOverride( "font_size", 22 );
		version.AddThemeColorOverride( "font_color", Paint with { A = 0.6f } );
		face.AddChild( version );

		front = Page( column );
		single = Item( front, "Single player", () => Go() );
		multi = Item( front, "Multiplayer", () => Show( true ) );
		settings = Item( front, "Settings", OpenSettings );
		quit = Item( front, "Quit to desktop", () => { GameSettings.Save(); GetTree().Quit(); } );

		online = Page( column );
		Caption( online, "YOUR NAME" );
		nameBox = Field( online, "PlayerName", "Your name", GameSettings.PlayerName );
		nameBox.MaxLength = 16;
		nameBox.TextChanged += t => GameSettings.PlayerName = t;
		nameBox.FocusExited += GameSettings.Save;
		host = Item( online, "Host a game", Host );
		Caption( online, "OR JOIN A FRIEND" );
		address = Field( online, "Address", "Host's address", GameSettings.LastJoin );
		address.TextSubmitted += _ => Join();
		join = Item( online, "Join", Join );
		status = new Label { Name = "Status", CustomMinimumSize = new Vector2( 440, 30 ) };
		status.AddThemeFontSizeOverride( "font_size", 22 );
		status.AddThemeColorOverride( "font_color", Paint );
		status.HorizontalAlignment = HorizontalAlignment.Center;
		status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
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
		// Stencilled on the sign: dark paint, a red painted bar behind the one chosen.
		var b = new Button { Text = text.ToUpperInvariant(), Name = text, CustomMinimumSize = new Vector2( 440, 80 ), Alignment = HorizontalAlignment.Center };
		b.AddThemeFontOverride( "font", UiStyle.Display );
		b.AddThemeFontSizeOverride( "font_size", 52 );
		var none = new StyleBoxEmpty();
		var bar = new StyleBoxFlat { BgColor = PaintRed, CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, Skew = new Vector2( 0.08f, 0f ) };
		foreach ( var s in new[] { "normal", "disabled" } ) b.AddThemeStyleboxOverride( s, none );
		foreach ( var s in new[] { "hover", "focus", "pressed", "hover_pressed" } ) b.AddThemeStyleboxOverride( s, bar );
		b.AddThemeColorOverride( "font_color", Paint );
		foreach ( var s in new[] { "font_hover_color", "font_focus_color", "font_pressed_color", "font_hover_pressed_color" } ) b.AddThemeColorOverride( s, new Color( 0.96f, 0.93f, 0.84f ) );
		b.Pressed += () => { Sfx.Play2D( "ui_click", 0.5f ); pressed(); };
		parent.AddChild( b );
		return b;
	}

	/// <summary> A box to type in, painted on the sign: a pale panel with a dark painted edge. </summary>
	static LineEdit Field( Control parent, string name, string placeholder, string text )
	{
		var e = new LineEdit { PlaceholderText = placeholder, Text = text, Name = name, CustomMinimumSize = new Vector2( 440, 62 ), Alignment = HorizontalAlignment.Center };
		e.AddThemeFontOverride( "font", UiStyle.LabelBold );
		e.AddThemeFontSizeOverride( "font_size", 30 );
		e.AddThemeColorOverride( "font_color", Paint );
		e.AddThemeColorOverride( "font_placeholder_color", Paint with { A = 0.45f } );
		e.AddThemeColorOverride( "caret_color", PaintRed );
		var box = new StyleBoxFlat { BgColor = new Color( 1f, 1f, 1f, 0.35f ), BorderColor = Paint, ContentMarginLeft = 10, ContentMarginRight = 10 };
		box.SetBorderWidthAll( 3 );
		var on = (StyleBoxFlat)box.Duplicate();
		on.BorderColor = PaintRed;
		e.AddThemeStyleboxOverride( "normal", box );
		e.AddThemeStyleboxOverride( "focus", on );
		parent.AddChild( e );
		return e;
	}

	static void Caption( Control parent, string text )
	{
		var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
		l.AddThemeColorOverride( "font_color", PaintRed );
		l.AddThemeFontOverride( "font", UiStyle.Caption );
		l.AddThemeFontSizeOverride( "font_size", 26 );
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
		if ( open && (sign is null || !IsInstanceValid( sign )) && GetTree().CurrentScene is { } scene ) sign = NoDumpingSign.Make( scene );
		if ( !open && sign is not null && IsInstanceValid( sign ) ) { sign.QueueFree(); sign = null; }
		if ( open ) HideGuns();
		else { foreach ( var g in hidden ) if ( IsInstanceValid( g ) ) g.Visible = true; hidden.Clear(); }
		if ( !open && planetFramed ) { NightSky.Current?.Frame( null ); planetFramed = false; }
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
		// The view: out over the water looking back at the dock, turned so the dock sits right of the sign, which is held close on
		// the left with the menu painted on its face.
		if ( DockHouse.Current is { } dock && Level.Current?.Player?.Camera is { } camera && IsInstanceValid( camera ) )
		{
			var view = dock.MenuView( time * 0.5f );
			view.Basis = new Basis( Vector3.Up, ViewTurn ) * view.Basis;
			camera.GlobalTransform = view;
			// The dock's gas giant, framed in the open sky above the dock (it sits off the edge of this view otherwise).
			if ( !planetFramed && NightSky.Current is { } sky )
			{
				var screen = camera.GetViewport().GetVisibleRect().Size;
				sky.Frame( camera.ProjectRayNormal( new Vector2( screen.X * 0.66f, screen.Y * 0.2f ) ) );
				planetFramed = true;
			}
			if ( sign is not null && IsInstanceValid( sign ) )
			{
				sign.Hold( view, (float)delta );
				OnSign( camera );
			}
		}
	}

	/// <summary> How far the menu view turns left of the dock view (the dock then sits on the right). </summary>
	public static float ViewTurn = 0.22f;

	/// <summary> Lays the menu over the sign's face as the camera sees it (scaled to its height, centred on it). </summary>
	void OnSign( Camera3D camera )
	{
		var c = sign.FaceCorners();
		var tl = camera.UnprojectPosition( c[0] );
		var tr = camera.UnprojectPosition( c[1] );
		var br = camera.UnprojectPosition( c[2] );
		var bl = camera.UnprojectPosition( c[3] );
		var top = (tl.Y + tr.Y) * 0.5f;
		var bottom = (bl.Y + br.Y) * 0.5f;
		var left = (tl.X + bl.X) * 0.5f;
		var right = (tr.X + br.X) * 0.5f;
		var scale = MathF.Min( (bottom - top) / FaceSize.Y, (right - left) / FaceSize.X );
		if ( !(scale > 0.05f) ) return;
		// The viewport may be stretched to the window: the menu's units are the window's.
		var fit = window.GetViewportRect().Size / GetViewport().GetVisibleRect().Size;
		// (It scales and turns about its middle.)
		face.Scale = scale * fit;
		face.Position = new Vector2( (left + right) * 0.5f, (top + bottom) * 0.5f ) * fit - FaceSize * 0.5f;
		face.Rotation = MathF.Atan2( tr.Y - tl.Y, tr.X - tl.X );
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
