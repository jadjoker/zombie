using Godot;

/// <summary>
/// "Pick your robot": shown on the dock when a run starts (never under autotest), and from the pause menu while still
/// on the dock. One card per RobotClass with its weapons, mouse 4 move and melee; click a card's button, press 1 or 2,
/// or pick with the pad. The game waits behind it. The pick is saved and the player's weapons swapped (RobotClass.Pick).
/// </summary>
public partial class ClassPicker : CanvasLayer
{
	static bool open;
	/// <summary> The picker is up, or the main menu before it. </summary>
	public static bool IsOpen => open || MainMenu.IsOpen;
	/// <summary> Cards narrow down to fit the row on screen. </summary>
	static int CardWidth => RobotClass.All.Length > 8 ? 250 : RobotClass.All.Length > 5 ? 300 : RobotClass.All.Length > 3 ? 286 : 380;
	/// <summary> More than five robots: two rows of cards, with smaller text. </summary>
	static bool Grid => RobotClass.All.Length > 5;
	static float TextScale => Grid ? 0.7f : RobotClass.All.Length > 3 ? 0.82f : 1f;

	Control window;
	readonly List<Button> buttons = new();

	public static ClassPicker Find( SceneTree tree ) => tree.Root.FindChild( "ClassPicker", true, false ) as ClassPicker;

	public override void _Ready()
	{
		Name = "ClassPicker";
		Layer = 61;
		ProcessMode = ProcessModeEnum.Always;
		window = new Control { Visible = false, Theme = UiStyle.Menu };
		window.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		AddChild( window );
		var backdrop = new ColorRect { Color = new Color( 0f, 0.02f, 0.05f, 0.72f ) };
		backdrop.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		window.AddChild( backdrop );

		var center = new CenterContainer();
		center.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		window.AddChild( center );
		var column = new VBoxContainer();
		column.AddThemeConstantOverride( "separation", RobotClass.All.Length > 5 ? 12 : 22 );
		center.AddChild( column );
		var title = UiStyle.Big( column, Grid ? 44 : 56, UiStyle.Gold );
		title.Text = "PICK YOUR ROBOT";
		title.HorizontalAlignment = HorizontalAlignment.Center;

		Container row = Grid ? new GridContainer { Columns = (RobotClass.All.Length + 1) / 2 } : new HBoxContainer();
		row.AddThemeConstantOverride( "separation", RobotClass.All.Length > 3 ? 14 : 28 );
		row.AddThemeConstantOverride( "h_separation", 12 );
		row.AddThemeConstantOverride( "v_separation", 12 );
		column.AddChild( row );
		for ( var i = 0; i < RobotClass.All.Length; i++ ) row.AddChild( Card( RobotClass.All[i], i + 1 ) );

		var hint = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		Live( hint, () => Controls.IsController ? $"Move to a robot and press {(Controls.IsPlayStation ? "Cross" : "A")} to pick it" : (RobotClass.All.Length >= 10 ? "Press 1 to 9 or 0, or click a robot" : $"Press 1 to {RobotClass.All.Length}, or click a robot") );
		hint.AddThemeColorOverride( "font_color", UiStyle.Readout with { A = 0.7f } );
		hint.AddThemeFontOverride( "font", UiStyle.MonoWide );
		column.AddChild( hint );
		column.AddChild( BottomRow() );

		// A fresh run on the dock asks first (tests pick with --class instead).
		if ( !AutoTest.Requested ) CallDeferred( MethodName.OpenOnDock );
	}

	Label netStatus;

	/// <summary> Back to the main menu, and who is here when online (hosting and joining are on the main menu). </summary>
	Control BottomRow()
	{
		var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		row.AddThemeConstantOverride( "separation", 18 );
		var back = new Button { Text = "Back", CustomMinimumSize = new Vector2( 130, 40 ), Name = "Back" };
		back.Pressed += ToMenu;
		row.AddChild( back );
		netStatus = new Label { VerticalAlignment = VerticalAlignment.Center };
		netStatus.AddThemeColorOverride( "font_color", UiStyle.Readout );
		row.AddChild( netStatus );
		ShowNetStatus();
		Net.StatusChanged += ShowNetStatus;
		Controls.Changed += ButtonsChanged;
		return row;
	}

	/// <summary> Back to the main menu (an online game is left). </summary>
	void ToMenu()
	{
		if ( Net.Online ) { SetOpen( false ); MainMenu.Return( GetTree() ); return; }   // (the level may hold the host's enemies and wave)
		SetOpen( false );
		MainMenu.Find( GetTree() )?.SetOpen( true );
	}

	void ShowNetStatus()
	{
		if ( IsInstanceValid( netStatus ) ) netStatus.Text = Net.Online || Net.Status != "Offline" ? Net.Status : "";
	}

	void OpenOnDock()
	{
		if ( DockHouse.Current is not null && DockHouse.WeaponsHeld && !MainMenu.IsOpen ) SetOpen( true );
	}

	Control Card( RobotClass robot, int number )
	{
		var panel = new PanelContainer { CustomMinimumSize = new Vector2( CardWidth, 0 ), Name = robot.Name };
		var frame = UiStyle.Frame( 1.4f, UiStyle.PanelDeep, 20 );
		frame.BorderColor = robot.Tint;
		frame.SetBorderWidthAll( 3 );
		panel.AddThemeStyleboxOverride( "panel", frame );
		var column = new VBoxContainer();
		column.AddThemeConstantOverride( "separation", Grid ? 3 : 10 );
		panel.AddChild( column );

		rowAt = 0;
		var name = UiStyle.Big( column, Grid ? 26 : RobotClass.All.Length > 3 ? 32 : 44, robot.Tint );
		name.Text = $"{number % 10}  {robot.Name.ToUpperInvariant()}";
		Row( name );
		Line( column, robot.Tagline, 20, UiStyle.Readout );
		column.AddChild( new HSeparator() );
		Line( column, "WEAPONS", 16, UiStyle.Gold );
		Line( column, robot.Weapons, 20, Colors.White );
		Live( Line( column, "", 16, UiStyle.Gold ), () => Controls.Prompts( "MOUSE 4" ) );
		Live( Line( column, "", 18, Colors.White ), () => Controls.Prompts( robot.Movement ) );
		Live( Line( column, "", 16, UiStyle.Gold ), () => $"MELEE ({Controls.Label( "melee" ).ToUpperInvariant()})" );
		Live( Line( column, "", 20, Colors.White ), () => Controls.Prompts( robot.Melee ) );
		if ( Grid ) Line( column, $"HEALTH  {robot.BaseHealth:0}", 16, UiStyle.Gold );
		else
		{
			Line( column, "HEALTH", 16, UiStyle.Gold );
			Line( column, $"{robot.BaseHealth:0}", 20, Colors.White );
		}

		// Whatever height is left goes above the button, so every card's button sits on the same line at the bottom.
		column.AddChild( new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill } );
		var pick = new Button { Text = $"Play as {robot.Name}", CustomMinimumSize = new Vector2( 0, Grid ? 38 : 50 ), Name = "Pick" };
		pick.AddThemeFontSizeOverride( "font_size", Grid ? 18 : 22 );
		pick.Pressed += () => Choose( robot );
		column.AddChild( pick );
		buttons.Add( pick );
		return panel;
	}

	/// <summary> Each card's labels in order; the Nth of every card is one row, made as tall as its tallest (AlignRows). </summary>
	readonly List<List<Label>> rows = new();
	int rowAt;

	void Row( Label label )
	{
		if ( rows.Count <= rowAt ) rows.Add( new List<Label>() );
		rows[rowAt++].Add( label );
	}

	/// <summary>
	/// Lines the cards up: every row (tagline, weapons, mouse 4, ...) takes the height of its tallest card, so each
	/// heading starts at the same height on every card. Wrapped labels only know their height once laid out, so it
	/// measures a frame after the window shows.
	/// </summary>
	async void AlignRows()
	{
		foreach ( var row in rows ) foreach ( var label in row ) label.CustomMinimumSize = label.CustomMinimumSize with { Y = 0 };
		await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
		if ( !IsInstanceValid( this ) ) return;
		foreach ( var row in rows )
		{
			var tallest = 0f;
			foreach ( var label in row ) tallest = MathF.Max( tallest, label.GetMinimumSize().Y );
			foreach ( var label in row ) label.CustomMinimumSize = label.CustomMinimumSize with { Y = tallest };
		}
	}

	/// <summary> Labels whose words name buttons: set now and again whenever the device changes (keys, or a pad). </summary>
	readonly List<(Label Label, Func<string> Text)> live = new();
	void Live( Label label, Func<string> text ) { live.Add( (label, text) ); label.Text = text(); }
	void ButtonsChanged( Scheme scheme ) { if ( open ) Input.MouseMode = Controls.MenuMouse; foreach ( var (label, text) in live ) if ( IsInstanceValid( label ) ) label.Text = text(); }

	Label Line( Control parent, string text, int size, Color colour )
	{
		var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2( CardWidth - 20, 0 ) };
		label.AddThemeFontSizeOverride( "font_size", (int)(size * TextScale) );
		label.AddThemeColorOverride( "font_color", colour );
		parent.AddChild( label );
		Row( label );
		return label;
	}

	public void Choose( RobotClass robot )
	{
		var player = GetTree().Root.FindChild( "Player", true, false ) as PlayerController;
		RobotClass.Pick( robot, player );
		Sfx.Play2D( "buy", 0.6f );
		SetOpen( false );
	}

	public override void _Input( InputEvent e )
	{
		if ( Controls.IsMirror( e ) ) { GetViewport().SetInputAsHandled(); return; }   // a doubled pad (Steam Deck)
		if ( !open ) return;
		if ( Controls.PadMouse( e ) ) { GetViewport().SetInputAsHandled(); return; }   // a pad's menu ignores the trackpad mouse
		// 1 to 9 pick the first nine, 0 the tenth.
		if ( e is InputEventKey { Pressed: true, Echo: false } key && key.PhysicalKeycode >= Key.Key0 && key.PhysicalKeycode <= Key.Key9 )
		{
			var index = key.PhysicalKeycode == Key.Key0 ? 9 : (int)(key.PhysicalKeycode - Key.Key1);
			if ( index < RobotClass.All.Length )
			{
				GetViewport().SetInputAsHandled();
				Choose( RobotClass.All[index] );
				return;
			}
		}
		// Esc does nothing here: a robot has to be picked (the pause menu waits).
		if ( e.IsActionPressed( "pause" ) ) GetViewport().SetInputAsHandled();
	}

	public void SetOpen( bool show )
	{
		if ( open == show ) return;
		open = show;
		window.Visible = open;
		if ( open ) AlignRows();
		GetTree().Paused = open && !Net.Online;   // online the game runs on behind it
		Input.MouseMode = open ? Controls.MenuMouse : Input.MouseModeEnum.Captured;
		if ( open ) buttons[Math.Max( 0, Array.IndexOf( RobotClass.All, RobotClass.Current ) )].GrabFocus();
	}

	public override void _ExitTree()
	{
		Net.StatusChanged -= ShowNetStatus;
		Controls.Changed -= ButtonsChanged;
		if ( open ) { open = false; GetTree().Paused = false; }
	}
}
