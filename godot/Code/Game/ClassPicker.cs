using Godot;

/// <summary>
/// "Pick your robot": shown on the dock when a run starts (never under autotest), and from the pause menu while still
/// on the dock. A turntable of charging tanks (PickerStage), one robot in each; the one in front wakes up and dances
/// (user's ask 12/3). Few words: its name, tagline and three chips (its weapons and move), arrows, a dot per robot and
/// Play. Left and right (arrows, keys, stick, wheel) turn the table; 1 to 9 and 0 turn to a robot, the same key again
/// picks it. The Customize panel in the bottom right (user's ask 12/11) picks the front robot's hat, costume and antenna
/// (RobotLooks): click its arrows, or up and down to pick a row and then left and right to change it (back off the end of
/// the rows and left and right turn the table again). The game waits behind it. The pick is saved and the player's weapons swapped (RobotClass.Pick).
/// </summary>
public partial class ClassPicker : CanvasLayer
{
	static bool open;
	/// <summary> The picker is up, or the main menu before it. </summary>
	public static bool IsOpen => open || MainMenu.IsOpen;

	Control window, info;
	PickerStage stage;
	Label nameLabel, tagline;
	HBoxContainer chips;
	Button play;
	PanelContainer customize;
	VBoxContainer slotRows;
	readonly List<(RobotLooks.Slot Slot, Label Name, Label Value)> rows = new();
	int row = -1;   // the Customize row up and down picked (-1: none, left and right turn the table)
	readonly List<Button> dots = new();
	readonly List<(StyleBoxFlat Off, StyleBoxFlat On)> dotLooks = new();

	public static ClassPicker Find( SceneTree tree ) => tree.Root.FindChild( "ClassPicker", true, false ) as ClassPicker;

	/// <summary> The robot in front. </summary>
	public RobotClass Showing => RobotClass.All[stage?.Selected ?? 0];

	public override void _Ready()
	{
		Name = "ClassPicker";
		Layer = 61;
		ProcessMode = ProcessModeEnum.Always;
		window = new Control { Visible = false, Theme = UiStyle.Menu };
		window.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		AddChild( window );
		stage = new PickerStage();
		window.AddChild( stage );
		stage.SetAnchorsAndOffsetsPreset( Control.LayoutPreset.FullRect );
		stage.SetLive( false );
		// A dark fade up from the bottom, under the words.
		var fade = new TextureRect
		{
			Texture = new GradientTexture2D { Gradient = new Gradient { Colors = new[] { new Color( 0f, 0.01f, 0.03f, 0f ), new Color( 0f, 0.01f, 0.03f, 0.85f ) } }, FillFrom = new Vector2( 0f, 0f ), FillTo = new Vector2( 0f, 1f ), Width = 4, Height = 64 },
			StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		fade.SetAnchorsPreset( Control.LayoutPreset.BottomWide );
		fade.OffsetTop = -380;
		window.AddChild( fade );

		// Arrows either side of the front tank.
		foreach ( var (text, step, preset) in new[] { ("<", -1, Control.LayoutPreset.CenterLeft), (">", 1, Control.LayoutPreset.CenterRight) } )
		{
			var arrow = new Button { Text = text, Name = step < 0 ? "Previous" : "Next", CustomMinimumSize = new Vector2( 78, 110 ), FocusMode = Control.FocusModeEnum.None };
			arrow.AddThemeFontOverride( "font", UiStyle.Display );
			arrow.AddThemeFontSizeOverride( "font_size", 64 );
			window.AddChild( arrow );
			arrow.SetAnchorsAndOffsetsPreset( preset, Control.LayoutPresetMode.KeepSize, 60 );
			arrow.Position += new Vector2( 0f, -70f );
			arrow.Pressed += () => Turn( step );
		}

		// The words, the dots and Play along the bottom.
		info = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
		info.AddThemeConstantOverride( "separation", 8 );
		info.SetAnchorsPreset( Control.LayoutPreset.BottomWide );
		info.OffsetTop = -330;
		info.OffsetBottom = -86;
		window.AddChild( info );
		nameLabel = UiStyle.Big( info, 72, Colors.White );
		tagline = UiStyle.Text( info, 26, UiStyle.Readout );
		chips = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		chips.AddThemeConstantOverride( "separation", 12 );
		info.AddChild( chips );
		var dotRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		dotRow.AddThemeConstantOverride( "separation", 12 );
		info.AddChild( dotRow );
		for ( var i = 0; i < RobotClass.All.Length; i++ )
		{
			var index = i;
			var robot = RobotClass.All[i];
			var dot = new Button { Name = $"Pick{i + 1}", CustomMinimumSize = new Vector2( 22, 22 ), FocusMode = Control.FocusModeEnum.None, TooltipText = $"{(i + 1) % 10}  {robot.Name}" };
			StyleBoxFlat Look( bool on )
			{
				var box = new StyleBoxFlat { BgColor = on ? robot.Tint : robot.Tint with { A = 0.25f }, BorderColor = on ? Colors.White : robot.Tint with { A = 0.7f }, AntiAliasing = true };
				box.SetCornerRadiusAll( 11 );
				box.SetBorderWidthAll( 2 );
				return box;
			}
			var looks = (Look( false ), Look( true ));
			dotLooks.Add( looks );
			foreach ( var state in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" } ) dot.AddThemeStyleboxOverride( state, looks.Item1 );
			dot.Pressed += () => { if ( stage.Selected == index ) Choose( robot ); else Show( index ); };
			dotRow.AddChild( dot );
			dots.Add( dot );
		}
		var playRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		info.AddChild( playRow );
		play = new Button { Text = "Play", Name = "Play", CustomMinimumSize = new Vector2( 280, 60 ) };
		play.AddThemeFontSizeOverride( "font_size", 30 );
		play.Pressed += () => Choose( Showing );
		playRow.AddChild( play );

		// The Customize panel (RobotLooks), bottom right.
		customize = new PanelContainer { Name = "Customize" };
		customize.AddThemeStyleboxOverride( "panel", UiStyle.Frame( 1f, new Color( 0.02f, 0.05f, 0.09f, 0.8f ) ) );
		customize.SetAnchorsPreset( Control.LayoutPreset.BottomRight );
		customize.GrowHorizontal = Control.GrowDirection.Begin;
		customize.GrowVertical = Control.GrowDirection.Begin;
		customize.OffsetLeft = customize.OffsetRight = -28;
		customize.OffsetTop = customize.OffsetBottom = -24;
		window.AddChild( customize );
		var box = new VBoxContainer();
		box.AddThemeConstantOverride( "separation", 6 );
		customize.AddChild( box );
		UiStyle.Tag( box, 20, UiStyle.Gold, HorizontalAlignment.Left ).Text = "Customize";
		slotRows = new VBoxContainer();
		slotRows.AddThemeConstantOverride( "separation", 4 );
		box.AddChild( slotRows );

		var bottom = BottomRow();
		bottom.SetAnchorsPreset( Control.LayoutPreset.BottomLeft );
		bottom.OffsetLeft = 28;
		bottom.OffsetTop = -68;
		bottom.OffsetBottom = -24;
		window.AddChild( bottom );
		play.FocusNeighborLeft = play.FocusNeighborRight = play.GetPath();
		play.FocusNeighborBottom = bottom.GetNode<Button>( "Back" ).GetPath();
		bottom.GetNode<Button>( "Back" ).FocusNeighborTop = play.GetPath();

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
		RobotLooks.Changed += LooksChanged;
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

	/// <summary> Tests: turn to this robot. </summary>
	public void TurnTo( int index ) => Show( index );

	/// <summary> One tank round (+1 the next to the right). </summary>
	void Turn( int step ) => Show( stage.Selected + step );

	/// <summary> Turns this robot's tank to the front and says who it is. </summary>
	void Show( int index, bool snap = false )
	{
		var n = RobotClass.All.Length;
		index = ((index % n) + n) % n;
		if ( !snap && index != stage.Selected ) Sfx.Play2D( "ui_click", 0.5f, 0.9f + 0.03f * index );
		stage.Select( index, snap );
		var robot = RobotClass.All[index];
		nameLabel.Text = robot.Name.ToUpperInvariant();
		nameLabel.AddThemeColorOverride( "font_color", robot.Tint );
		tagline.Text = robot.Tagline;
		foreach ( var c in chips.GetChildren() ) c.QueueFree();
		foreach ( var weapon in robot.Weapons.Split( ',' ) ) Chip( weapon.Trim(), robot.Tint );
		Chip( robot.Movement.Split( ':' )[0].Trim(), UiStyle.Gold );
		BuildRows();
		ShowLook();
		for ( var i = 0; i < dots.Count; i++ )
		{
			var look = i == index ? dotLooks[i].On : dotLooks[i].Off;
			foreach ( var state in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" } ) dots[i].AddThemeStyleboxOverride( state, look );
			dots[i].Scale = Vector2.One;
		}
		if ( !snap )
		{
			info.Modulate = new Color( 1f, 1f, 1f, 0.2f );
			CreateTween().TweenProperty( info, "modulate:a", 1f, 0.25f );
		}
	}

	/// <summary> Steps one of the front robot's Customize slots to its next (or last) option, saved for that robot. </summary>
	public void CycleSlot( RobotLooks.Slot slot, int step )
	{
		var robot = Showing;
		RobotLooks.Choose( robot.Id, RobotLooks.Step( robot.Id, RobotLooks.Chosen( robot.Id ), slot, step ) );
		Sfx.Play2D( "ui_click", 0.5f, 1.2f );
		ShowLook();
	}

	/// <summary> Builds the Customize rows for the front robot (its slots, a row each). </summary>
	void BuildRows()
	{
		foreach ( var c in slotRows.GetChildren() ) c.QueueFree();
		rows.Clear();
		row = -1;
		foreach ( var slot in RobotLooks.Slots( Showing.Id ) )
		{
			var s = slot;
			var line = new HBoxContainer { Name = $"Slot {slot}" };
			line.AddThemeConstantOverride( "separation", 6 );
			slotRows.AddChild( line );
			var name = UiStyle.Tag( line, 18, UiStyle.Readout, HorizontalAlignment.Left );
			name.Text = slot.ToString();
			name.CustomMinimumSize = new Vector2( 100, 0 );
			name.VerticalAlignment = VerticalAlignment.Center;
			Button Arrow( string text, int step )
			{
				var b = new Button { Text = text, Name = step < 0 ? "Prev" : "Next", CustomMinimumSize = new Vector2( 36, 36 ), FocusMode = Control.FocusModeEnum.None };
				b.Pressed += () => CycleSlot( s, step );
				line.AddChild( b );
				return b;
			}
			Arrow( "<", -1 );
			var value = UiStyle.Text( line, 20, Colors.White );
			value.CustomMinimumSize = new Vector2( 190, 0 );
			value.VerticalAlignment = VerticalAlignment.Center;
			Arrow( ">", 1 );
			rows.Add( (slot, name, value) );
		}
	}

	/// <summary> The Customize rows name the front robot's picks, the picked row lit, and its tank wears them. </summary>
	void ShowLook()
	{
		var robot = Showing;
		var look = RobotLooks.Chosen( robot.Id );
		for ( var i = 0; i < rows.Count; i++ )
		{
			rows[i].Value.Text = RobotLooks.Showing( robot.Id, look, rows[i].Slot );
			rows[i].Name.AddThemeColorOverride( "font_color", i == row ? UiStyle.Gold : UiStyle.Readout );
			rows[i].Value.AddThemeColorOverride( "font_color", i == row ? UiStyle.Gold : Colors.White );
		}
		stage.Tank( stage.Selected )?.Dress( look );
	}

	/// <summary> Up and down: the next (or last) Customize row, or none (left and right turn the table again). </summary>
	void PickRow( int step )
	{
		var n = rows.Count + 1;
		row = ((row + 1 + step) % n + n) % n - 1;
		Sfx.Play2D( "ui_click", 0.4f, 1.4f );
		ShowLook();
	}

	/// <summary> A small rounded tag with one of the robot's things on it. </summary>
	void Chip( string text, Color colour )
	{
		var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		var box = new StyleBoxFlat { BgColor = new Color( 0.02f, 0.05f, 0.09f, 0.8f ), BorderColor = colour, ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 6, ContentMarginBottom = 6, AntiAliasing = true };
		box.SetCornerRadiusAll( 16 );
		box.SetBorderWidthAll( 2 );
		panel.AddThemeStyleboxOverride( "panel", box );
		var label = UiStyle.Tag( panel, 18, Colors.White );
		label.Text = text;
		chips.AddChild( panel );
	}

	void LooksChanged() { if ( open ) ShowLook(); }

	void ButtonsChanged( Scheme scheme ) { if ( open ) Input.MouseMode = Controls.MenuMouse; }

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
		// 1 to 9 turn to the first nine, 0 the tenth; the same key again picks it.
		if ( e is InputEventKey { Pressed: true, Echo: false } key && key.PhysicalKeycode >= Key.Key0 && key.PhysicalKeycode <= Key.Key9 )
		{
			var index = key.PhysicalKeycode == Key.Key0 ? 9 : (int)(key.PhysicalKeycode - Key.Key1);
			if ( index < RobotClass.All.Length )
			{
				GetViewport().SetInputAsHandled();
				if ( index == stage.Selected ) Choose( RobotClass.All[index] ); else Show( index );
				return;
			}
		}
		// Left and right (keys, d-pad, stick) and the wheel turn the table.
		// With a Customize row picked, left and right change it.
		if ( row >= 0 && row < rows.Count && (e.IsActionPressed( "ui_left", true ) || e.IsActionPressed( "ui_right", true )) )
		{
			GetViewport().SetInputAsHandled();
			CycleSlot( rows[row].Slot, e.IsActionPressed( "ui_left", true ) ? -1 : 1 );
			return;
		}
		if ( e.IsActionPressed( "ui_left", true ) || e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } ) { GetViewport().SetInputAsHandled(); Turn( -1 ); return; }
		if ( e.IsActionPressed( "ui_right", true ) || e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } ) { GetViewport().SetInputAsHandled(); Turn( 1 ); return; }
		// Up and down pick a Customize row.
		if ( e.IsActionPressed( "ui_up", true ) ) { GetViewport().SetInputAsHandled(); PickRow( -1 ); return; }
		if ( e.IsActionPressed( "ui_down", true ) ) { GetViewport().SetInputAsHandled(); PickRow( 1 ); return; }
		// Esc does nothing here: a robot has to be picked (the pause menu waits).
		if ( e.IsActionPressed( "pause" ) ) GetViewport().SetInputAsHandled();
	}

	public void SetOpen( bool show )
	{
		if ( open == show ) return;
		open = show;
		window.Visible = open;
		stage.SetLive( open );
		// The level isn't drawn behind the tanks (they cover the screen).
		GetTree().Root.Disable3D = open;
		GetTree().Paused = open && !Net.Online;   // online the game runs on behind it
		Input.MouseMode = open ? Controls.MenuMouse : Input.MouseModeEnum.Captured;
		if ( !open ) return;
		Show( Math.Max( 0, Array.IndexOf( RobotClass.All, RobotClass.Current ) ), snap: true );
		play.GrabFocus();
	}

	public override void _ExitTree()
	{
		Net.StatusChanged -= ShowNetStatus;
		Controls.Changed -= ButtonsChanged;
		RobotLooks.Changed -= LooksChanged;
		if ( open ) { open = false; GetTree().Paused = false; GetTree().Root.Disable3D = false; }
	}
}
