using Godot;

/// <summary>
/// Port of the s&box DevMenu (opened from the pause menu): tabs (Enemies, Player, Look, World) and a search box that pulls matching controls
/// from every tab. Chips toggle dev flags and run actions: wave spawning, spawning or placing enemies, allies,
/// enemy debug, the MC61 moves, cheats, skins, water feel, noclip, sun, camera tools, waves, time scale, travel and
/// a stats overlay. Debug builds only. The stylize looks and creature skin shaders come with step 7c.
/// </summary>
public partial class DevMenu : CanvasLayer
{
	bool open;
	public bool Open => open;
	string search = "";
	string tab = "Enemies";
	int sectionsShown;
	static readonly string[] Tabs = { "Enemies", "Player", "Look", "World" };

	Control root, window;
	LineEdit searchEntry;
	HBoxContainer tabRow;
	VBoxContainer body;
	Label stats, hintText, hintLabel;
	ScrollContainer scroll;
	int lastHash;
	TimeSince rebuilt;
	string shownState = "";

	/// <summary> Everything the chips show that can change by itself (flags, time scale, skin, waves, look). </summary>
	static string StateKey()
	{
		var sb = new System.Text.StringBuilder();
		foreach ( var f in typeof( DevFlags ).GetFields( System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static ) )
			if ( f.FieldType == typeof( bool ) || f.FieldType == typeof( float ) || f.FieldType == typeof( int ) ) sb.Append( f.GetValue( null ) ).Append( '|' );
		sb.Append( Engine.TimeScale ).Append( '|' ).Append( CharacterSkins.Current ).Append( '|' ).Append( RifleModels.Current ).Append( '|' ).Append( GameSettings.RobotClass ).Append( '|' ).Append( Kraken.FightRadius ).Append( '|' );
		if ( WaveDirector.Current is { } d ) sb.Append( d.Wave ).Append( d.State ).Append( d.SpawningPaused ).Append( d.Sandbox ).Append( d.KrakenChanceNext ).Append( d.SpawnKrakenWaves ).Append( '|' );
		sb.Append( GlobalStylize.Current?.Style ).Append( '|' ).Append( Level.Current?.LevelName );
		return sb.ToString();
	}
	Vector2 freeLook;
	(Vector3 Position, Angles Angles)? savedSpot;
	WaveDirector.EnemyKind placeKind;
	bool noclipApplied, hudHidden;
	MeshInstance3D placeMarker;
	string sunPreset = "Default";
	Basis? sunBasis;
	Color sunColor;

	const float NoclipSpeed = 450f;
	const float FreeCamSpeed = 350f;

	static WaveDirector Director => WaveDirector.Current;
	static PlayerSurvivor Player => PlayerSurvivor.Local;
	static PlayerController Controller => Player?.Controller;

	public override void _Ready()
	{
		Name = "DevMenu";
		Layer = 50;
		ProcessMode = ProcessModeEnum.Always;
		DevFlags.Reset();
		Engine.TimeScale = 1f;
		Controls.Changed += OnSchemeChanged;

		root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		root.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		AddChild( root );

		stats = new Label();
		stats.AddThemeFontSizeOverride( "font_size", 16 );
		stats.AddThemeColorOverride( "font_outline_color", Colors.Black );
		stats.AddThemeConstantOverride( "outline_size", 4 );
		stats.Position = new Vector2( 12, 8 );
		root.AddChild( stats );

		hintText = new Label { HorizontalAlignment = HorizontalAlignment.Center };
		hintText.AddThemeFontSizeOverride( "font_size", 18 );
		hintText.AddThemeColorOverride( "font_outline_color", Colors.Black );
		hintText.AddThemeConstantOverride( "outline_size", 5 );
		hintText.SetAnchorsPreset( Control.LayoutPreset.CenterBottom );
		hintText.OffsetTop = hintText.OffsetBottom = -150; hintText.GrowHorizontal = Control.GrowDirection.Both;
		root.AddChild( hintText );

		window = new Control { Visible = false };
		window.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		root.AddChild( window );
		var backdrop = new ColorRect { Color = new Color( 0, 0, 0, 0.45f ) };
		backdrop.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		window.AddChild( backdrop );

		var panel = new PanelContainer();
		panel.AddThemeStyleboxOverride( "panel", new StyleBoxFlat { BgColor = new Color( "10141c" ) with { A = 0.96f }, BorderColor = new Color( "5fffe0" ) with { A = 0.5f }, BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10, CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, ContentMarginLeft = 20, ContentMarginRight = 20, ContentMarginTop = 16, ContentMarginBottom = 16 } );
		panel.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		panel.AnchorLeft = 0.2f; panel.AnchorRight = 0.8f; panel.AnchorTop = 0.08f; panel.AnchorBottom = 0.92f;
		window.AddChild( panel );
		var column = new VBoxContainer();
		column.AddThemeConstantOverride( "separation", 12 );
		panel.AddChild( column );

		var header = new HBoxContainer();
		header.AddThemeConstantOverride( "separation", 16 );
		column.AddChild( header );
		var title = new Label { Text = "DEV MENU" };
		title.AddThemeFontSizeOverride( "font_size", 26 );
		title.AddThemeColorOverride( "font_color", new Color( "5fffe0" ) );
		header.AddChild( title );
		// Clicked into with a mouse; a pad has no keyboard to type with, so the stick never lands in it.
		searchEntry = new LineEdit { PlaceholderText = "Search... (god, boss, skin, time)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClearButtonEnabled = true, FocusMode = Control.FocusModeEnum.Click };
		searchEntry.AddThemeFontSizeOverride( "font_size", 18 );
		searchEntry.TextChanged += t => { search = t; Rebuild(); };
		header.AddChild( searchEntry );
		hintLabel = new Label { Text = "Esc to close" };
		hintLabel.AddThemeColorOverride( "font_color", new Color( 1, 1, 1, 0.5f ) );
		header.AddChild( hintLabel );
		header.AddChild( Button( "X", false, () => SetOpen( false ) ) );

		tabRow = new HBoxContainer();
		tabRow.AddThemeConstantOverride( "separation", 6 );
		column.AddChild( tabRow );

		scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
		column.AddChild( scroll );
		body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		body.AddThemeConstantOverride( "separation", 14 );
		scroll.AddChild( body );
	}

	/// <summary>
	/// Debug builds always have it; release builds too while playtesting (project setting game/dev_menu_in_builds,
	/// turn off to ship). It is opened from the pause menu (Esc), which only shows its button when this is true.
	/// </summary>
	public static bool Allowed => OS.IsDebugBuild() || (bool)ProjectSettings.GetSetting( "game/dev_menu_in_builds", false );

	public override void _ExitTree()
	{
		Controls.Changed -= OnSchemeChanged;
		if ( IsOpen ) GetTree().Paused = false;
		IsOpen = false;
		DevFlags.Reset();
		Engine.TimeScale = 1f;
		if ( placeMarker is not null && IsInstanceValid( placeMarker ) ) placeMarker.QueueFree();
	}

	void UpdateHint()
	{
		if ( hintLabel is null ) return;
		hintLabel.Text = Controls.IsController ? $"{Controls.Label( "pause" )} or B to close   LB RB: tabs   right stick: scroll" : "Esc to close";
	}

	void OnSchemeChanged( Scheme scheme )
	{
		UpdateHint();
		if ( open ) Input.MouseMode = Controls.MenuMouse;
		if ( open && scheme == Scheme.Controller && GetViewport().GuiGetFocusOwner() is not Godot.Button ) FocusFirst();
	}

	public override void _Input( InputEvent e )
	{
		if ( Controls.IsMirror( e ) ) { GetViewport().SetInputAsHandled(); return; }   // a doubled pad (Steam Deck)
		if ( IsOpen && Controls.PadMouse( e ) ) { GetViewport().SetInputAsHandled(); return; }   // a pad's menu ignores the trackpad mouse
		// The bumpers flip between the tabs.
		if ( !open || e is not InputEventJoypadButton { Pressed: true } pad ) return;
		var step = pad.ButtonIndex == JoyButton.RightShoulder ? 1 : pad.ButtonIndex == JoyButton.LeftShoulder ? -1 : 0;
		if ( step == 0 ) return;
		GetViewport().SetInputAsHandled();
		var index = Math.Max( 0, Array.IndexOf( Tabs, tab ) );
		tab = Tabs[(index + step + Tabs.Length) % Tabs.Length];
		search = "";
		searchEntry.Text = "";
		Rebuild();
		CallDeferred( MethodName.FocusFirst );
	}

	public override void _UnhandledInput( InputEvent e )
	{
		if ( e is InputEventMouseMotion motion && DevFlags.FreeCam && !open && Input.MouseMode == Input.MouseModeEnum.Captured ) freeLook += motion.Relative;
		// Not the click that pressed Spawn: that same press reaches here once the menu has closed.
		if ( DevFlags.Placing && !open && Engine.GetProcessFrames() > placeStarted + 1 )
		{
			// Left click or the right trigger places it; right click or B cancels.
			if ( e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } || e.IsActionPressed( "ui_cancel" ) ) DevFlags.Placing = false;
			else if ( e.IsActionPressed( "attack1" ) ) PlaceAtCrosshair();
		}
	}

	float scrollCarry;

	public override void _Process( double delta )
	{
		if ( !Allowed ) return;
		var dt = (float)(delta / MathF.Max( 0.0001f, (float)Engine.TimeScale ));
		// The right stick scrolls the menu.
		// Real time (the menu slows the game), with the fraction of a pixel carried so a slow frame still moves it.
		if ( open && Controls.IsController && Input.GetAxis( "look_up", "look_down" ) is var scrolling && MathF.Abs( scrolling ) > 0.05f )
		{
			scrollCarry += scrolling * 1100f * dt;
			var whole = (int)scrollCarry;
			scrollCarry -= whole;
			scroll.ScrollVertical += whole;
		}
		else scrollCarry = 0f;
		UpdateNoclip( dt );
		UpdateFreeCam( dt );
		UpdatePlacing();
		UpdateHideHud();
		GetTree().DebugCollisionsHint = DevFlags.ShowHitboxes;

		stats.Visible = DevFlags.ShowStats;
		if ( DevFlags.ShowStats )
		{
			var p = Controller?.GlobalPosition ?? Vector3.Zero;
			var s = new Vector3( -p.Z, -p.X, p.Y ) / U.In;   // s&box units, x forward, z up
			stats.Text = $"{Engine.GetFramesPerSecond()} fps ({1000.0 / Math.Max( 1, Engine.GetFramesPerSecond() ):0.0} ms)   enemies {CreatureRegistry.Alive().Count()}   time {Engine.TimeScale}x   {s.X:0} {s.Y:0} {s.Z:0}";
		}
		hintText.Text = !open && DevFlags.Placing ? $"Placing {placeKind}: {(Controls.IsController ? "right trigger" : "left click")} to place it where you are aiming, {(Controls.IsController ? "B" : "right click")} to cancel"
			: !open && DevFlags.FreeCam && !DevFlags.HideHud ? "Free camera: WASD, Space up, Ctrl down, Shift fast (turn it off in the menu)" : "";

		// While open, redraw only when something it shows changed (checked four times a second). Rebuilding
		// every 0.1 s recreated the buttons under the mouse: hover flickered and clicks were lost.
		if ( open && rebuilt > 0.25f && !Input.IsMouseButtonPressed( MouseButton.Left ) )
		{
			rebuilt = 0f;
			var now = StateKey();
			if ( now != shownState ) Rebuild();
		}
	}

	/// <summary> Testing aid: open on a tab, or with a search typed in. </summary>
	public void TestShow( string tabName, string searchText = "" )
	{
		SetOpen( true );
		tab = tabName;
		search = searchText;
		searchEntry.Text = searchText;
		Rebuild();
	}

	/// <summary> Testing aid: press the first chip whose text starts with this. </summary>
	public bool TestPress( string text )
	{
		var button = body.FindChildren( "*", "Button", true, false ).OfType<Button>().FirstOrDefault( b => b.Text.StartsWith( text ) );
		button?.EmitSignal( BaseButton.SignalName.Pressed );
		return button is not null;
	}

	/// <summary> True while the menu is up: clicks belong to it, not the gun. </summary>
	public static bool IsOpen { get; private set; }

	public void SetOpen( bool value )
	{
		if ( open == value ) return;
		open = value;
		IsOpen = value;
		window.Visible = open;
		// The game stays stopped while the menu is up (it is reached from the pause menu) and runs again when it closes.
		GetTree().Paused = open && !Net.Online;
		Input.MouseMode = open ? Controls.MenuMouse : Input.MouseModeEnum.Captured;
		var controller = Controller;
		if ( controller is not null )
		{
			if ( open ) { controller.UseInputControls = false; controller.UseLookControls = false; }
			else if ( Player.IsAlive )
			{
				controller.UseInputControls = !DevFlags.Noclip && !DevFlags.FreeCam;
				controller.UseLookControls = !DevFlags.FreeCam;
			}
		}
		if ( open ) { Rebuild(); UpdateHint(); if ( Controls.IsController ) CallDeferred( MethodName.FocusFirst ); }
		else searchEntry.ReleaseFocus();
	}

	// ---- building the chips ----

	bool Searching => !string.IsNullOrWhiteSpace( search );
	bool Has( string text ) => text.Contains( search.Trim(), StringComparison.OrdinalIgnoreCase );
	bool Sec( string tabName, string section, string keywords )
	{
		var show = Searching ? Has( section ) || Has( keywords ) : tab == tabName;
		if ( show ) sectionsShown++;
		return show;
	}
	bool Show( string section, string keywords ) => !Searching || Has( section ) || Has( keywords );

	internal static Button Button( string text, bool? on, Action click )
	{
		var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.All, ActionMode = BaseButton.ActionModeEnum.Press };
		b.Pressed += () => Sfx.Play2D( "ui_click", 0.5f );
		b.AddThemeFontSizeOverride( "font_size", 16 );
		var bg = on switch { true => new Color( "1f8f7a" ), false => new Color( "2a2f3a" ), null => new Color( "343b4a" ) };
		foreach ( var state in new[] { "normal", "hover", "pressed" } )
			b.AddThemeStyleboxOverride( state, new StyleBoxFlat { BgColor = state == "hover" ? bg.Lightened( 0.15f ) : bg, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 6, ContentMarginBottom = 6 } );
		// The button the pad is on: a bright outline.
		b.AddThemeStyleboxOverride( "focus", new StyleBoxFlat { BgColor = bg.Lightened( 0.1f ), BorderColor = new Color( "5fffe0" ), BorderWidthBottom = 3, BorderWidthTop = 3, BorderWidthLeft = 3, BorderWidthRight = 3, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 6, ContentMarginBottom = 6 } );
		b.AddThemeColorOverride( "font_color", on == false ? new Color( 1, 1, 1, 0.6f ) : Colors.White );
		b.Pressed += () => click();
		return b;
	}

	VBoxContainer section;
	HFlowContainer row;

	void Section( string heading )
	{
		section = new VBoxContainer();
		section.AddThemeConstantOverride( "separation", 6 );
		body.AddChild( section );
		var label = new Label { Text = heading.ToUpper() };
		label.AddThemeFontSizeOverride( "font_size", 15 );
		label.AddThemeColorOverride( "font_color", new Color( "5fffe0" ) );
		section.AddChild( label );
		row = null;
	}

	void Row( string label = null )
	{
		row = new HFlowContainer();
		row.AddThemeConstantOverride( "h_separation", 6 );
		row.AddThemeConstantOverride( "v_separation", 6 );
		section.AddChild( row );
		if ( label is not null )
		{
			var l = new Label { Text = label, CustomMinimumSize = new Vector2( 130, 0 ), VerticalAlignment = VerticalAlignment.Center };
			l.AddThemeColorOverride( "font_color", new Color( 1, 1, 1, 0.7f ) );
			row.AddChild( l );
		}
	}

	void Chip( string text, bool on, Action click ) { if ( row is null ) Row(); row.AddChild( Button( text, on, () => { click(); Rebuild(); } ) ); }
	void Action( string text, Action click ) { if ( row is null ) Row(); row.AddChild( Button( text, null, () => { click(); Rebuild(); } ) ); }
	void Pick( string text, bool on, Action click ) { if ( row is null ) Row(); row.AddChild( Button( text, on ? true : null, () => { click(); Rebuild(); } ) ); }
	void Info( string text )
	{
		var l = new Label { Text = text };
		l.AddThemeColorOverride( "font_color", new Color( 1, 1, 1, 0.75f ) );
		section.AddChild( l );
	}

	/// <summary> How many times the chips were rebuilt (tests check it stays still while hovering). </summary>
	public int Rebuilds { get; private set; }

	/// <summary> Testing aid: the first chip whose text starts with this. </summary>
	public Button FindChip( string text ) => body.FindChildren( "*", "Button", true, false ).OfType<Button>().FirstOrDefault( b => b.Text.StartsWith( text ) );

	IEnumerable<Button> Focusables() => tabRow.GetChildren().OfType<Button>().Concat( body.FindChildren( "*", "Button", true, false ).OfType<Button>() ).Where( b => !b.IsQueuedForDeletion() );

	/// <summary> Which button the pad is on (it comes back to the same one when the chips are rebuilt). </summary>
	public string FocusedChip => GetViewport().GuiGetFocusOwner() is Godot.Button b && (tabRow.IsAncestorOf( b ) || body.IsAncestorOf( b )) ? b.Text : null;
	public string Tab => tab;
	/// <summary> For tests: how far down the menu is scrolled. </summary>
	public int ScrollPosition => scroll.ScrollVertical;
	/// <summary> The tab is longer than the view (a tall window can show it all, with nothing to scroll). </summary>
	public bool CanScroll => scroll.GetVScrollBar().MaxValue > scroll.GetVScrollBar().Page + 1;

	void Rebuild()
	{
		string rememberedText = null;
		var rememberedIndex = -1;
		if ( open && GetViewport().GuiGetFocusOwner() is Godot.Button focused && (tabRow.IsAncestorOf( focused ) || body.IsAncestorOf( focused )) )
		{
			rememberedText = focused.Text;
			rememberedIndex = Focusables().ToList().IndexOf( focused );
		}
		RebuildChips();
		if ( rememberedText is not null ) CallDeferred( MethodName.RestoreFocus, rememberedText, rememberedIndex );
	}

	void RestoreFocus( string text, int index )
	{
		var all = Focusables().ToList();
		var same = all.Where( b => b.Text == text ).ToList();
		var pick = same.Count == 0 ? (all.Count == 0 ? null : all[Math.Clamp( index, 0, all.Count - 1 )]) : (index >= 0 && index < all.Count && all[index].Text == text ? all[index] : same[0]);
		pick?.GrabFocus();
	}

	/// <summary> A pad opened the menu: start on the first chip so the stick has somewhere to be. </summary>
	void FocusFirst()
	{
		if ( !open ) return;
		var first = body.FindChildren( "*", "Button", true, false ).OfType<Button>().FirstOrDefault( b => !b.IsQueuedForDeletion() ) ?? Focusables().FirstOrDefault();
		first?.GrabFocus();
		// If the menu was rebuilt in that same moment the grab can be lost: look again a moment later.
		GetTree().CreateTimer( 0.12, true, false, true ).Timeout += () => { if ( open && FocusedChip is null ) FocusFirst(); };
	}

	void RebuildChips()
	{
		Rebuilds++;
		shownState = StateKey();
		rebuilt = 0f;
		foreach ( var c in tabRow.GetChildren() ) c.QueueFree();
		foreach ( var t in Tabs )
		{
			var name = t;
			tabRow.AddChild( Button( t, tab == t && !Searching ? true : false, () => { tab = name; search = ""; searchEntry.Text = ""; Rebuild(); } ) );
		}
		if ( Searching ) tabRow.AddChild( new Label { Text = "Showing matches from every tab", Modulate = new Color( 1, 1, 1, 0.6f ) } );

		foreach ( var c in body.GetChildren() ) { body.RemoveChild( c ); c.QueueFree(); }
		sectionsShown = 0;
		var d = Director;

		// ======== ENEMIES
		if ( Sec( "Enemies", "Wave spawning", "spawning pause zombies bloobers squiliens junk crabs sea spiders rocky sharks boss waves kill all enemies skip wave" ) )
		{
			Section( "Wave spawning" );
			Row();
			if ( Show( "Wave spawning", "spawning pause" ) ) Chip( $"Spawning: {(Paused ? "PAUSED" : "ON")}", !Paused, () => { if ( d is not null ) d.SpawningPaused = !d.SpawningPaused; } );
			if ( Show( "Wave spawning", "zombies" ) ) Chip( "Zombies", d is null || d.SpawnZombies, () => { if ( d is not null ) d.SpawnZombies = !d.SpawnZombies; } );
			if ( Show( "Wave spawning", "bloobers" ) ) Chip( "Bloobers", d is null || d.SpawnBloobers, () => { if ( d is not null ) d.SpawnBloobers = !d.SpawnBloobers; } );
			if ( Show( "Wave spawning", "squiliens" ) ) Chip( "Squiliens", d is null || d.SpawnSquiliens, () => { if ( d is not null ) d.SpawnSquiliens = !d.SpawnSquiliens; } );
			if ( Show( "Wave spawning", "junk crabs" ) ) Chip( "Junk Crabs", d is null || d.SpawnCrabs, () => { if ( d is not null ) d.SpawnCrabs = !d.SpawnCrabs; } );
			if ( Show( "Wave spawning", "sea spiders" ) ) Chip( "Sea Spiders", d is null || d.SpawnSpiders, () => { if ( d is not null ) d.SpawnSpiders = !d.SpawnSpiders; } );
			if ( Show( "Wave spawning", "rocky sharks" ) ) Chip( "Rocky Sharks", d is null || d.SpawnSharks, () => { if ( d is not null ) d.SpawnSharks = !d.SpawnSharks; } );
			if ( Show( "Wave spawning", "boss waves mc61" ) ) Chip( "Boss waves", d is null || d.SpawnBossWaves, () => { if ( d is not null ) d.SpawnBossWaves = !d.SpawnBossWaves; } );
			if ( Show( "Wave spawning", "kraken waves event" ) ) Chip( "Kraken waves", d is null || d.SpawnKrakenWaves, () => { if ( d is not null ) d.SpawnKrakenWaves = !d.SpawnKrakenWaves; } );
			Row();
			if ( Show( "Wave spawning", "kill all enemies clear" ) ) Action( "Kill all enemies", () => d?.ClearEnemies() );
			if ( Show( "Wave spawning", "skip wave" ) ) Action( "Skip wave", () => d?.SkipWave() );
		}

		if ( Sec( "Enemies", "Model viewer", "model viewer models look art review orbit camera animations attacks robots props" ) )
		{
			Section( "Model viewer" );
			Info( "Every enemy, boss, robot and prop on a clear stage, with an orbit camera and their moves." );
			Action( "Open the model viewer", () => { SetOpen( false ); ModelViewer.Show( Controller ); } );
		}

		if ( Sec( "Enemies", "Spawn an enemy", string.Join( " ", EnemyKinds.Select( k => k.Name ) ) + " spawn place crosshair" ) )
		{
			Section( "Spawn an enemy" );
			foreach ( var k in EnemyKinds )
			{
				if ( !Show( "Spawn an enemy", k.Name + " spawn place crosshair" ) ) continue;
				Row( k.Name );
				var kind = k.Kind;
				// One way to spawn: the menu closes and the next left click puts it where the crosshair points.
				Action( "Spawn", () => StartPlacing( kind ) );
			}
		}

		if ( Sec( "Enemies", "Bulk spawn", "bulk spawn many horde count number all at once " + string.Join( " ", EnemyKinds.Select( k => k.Name ) ) ) )
		{
			Section( "Bulk spawn" );
			if ( Net.IsClient ) Info( "Only the host spawns enemies online." );
			else
			{
				Info( "Type how many of each (or use - and +), then Spawn all: they come in round you on the navmesh." );
				Row();
				Action( $"Spawn all ({BulkTotal})", () => { if ( BulkTotal > 0 ) { SetOpen( false ); _ = SpawnMany( new Dictionary<WaveDirector.EnemyKind, int>( bulkCounts ) ); } } );
				Action( "Clear counts", () => bulkCounts.Clear() );
				foreach ( var k in EnemyKinds )
				{
					if ( !Show( "Bulk spawn", k.Name + " bulk spawn" ) ) continue;
					Row( k.Name );
					var kind = k.Kind;
					Action( "-", () => SetBulk( kind, BulkCount( kind ) - 1 ) );
					var field = new LineEdit { Text = BulkCount( kind ).ToString(), CustomMinimumSize = new Vector2( 64, 0 ), Alignment = HorizontalAlignment.Center, FocusMode = Control.FocusModeEnum.Click, MaxLength = 3, SelectAllOnFocus = true };
					field.TextChanged += t => SetBulk( kind, int.TryParse( t, out var n ) ? n : 0 );
					row.AddChild( field );
					Action( "+", () => SetBulk( kind, BulkCount( kind ) + 1 ) );
					Action( "+5", () => SetBulk( kind, BulkCount( kind ) + 5 ) );
				}
			}
		}

		if ( Sec( "Enemies", "Allies", "ally spider spawn despawn allies friendly" ) )
		{
			Section( "Allies" );
			Action( "Spawn ally spider", SpawnAlly );
			Action( "Despawn allies", DespawnAllies );
		}

		if ( Sec( "Enemies", "Garden eels", "garden eel eels bed scenery holes bite" ) )
		{
			Section( "Garden eels" );
			Action( "A bed of eels ahead", () =>
			{
				if ( Controller is not { } c || c.GetTree().CurrentScene is not Node3D level ) return;
				var at = c.GlobalPosition + new Angles( 0f, c.EyeAngles.Yaw, 0f ).Forward * 4f;
				var g = Sculpt.GroundAt( at );
				EelBed.Make( level, at with { Y = g == float.MinValue ? Sculpt.FloorBelow( c, at + Vector3.Up, 10f ) : g }, Rng.Int( EelBed.EelsMin, EelBed.EelsMax ) );
			} );
			Action( "Lay this area's beds again", () => { if ( Controller?.GetTree().CurrentScene is Node3D level ) EelBed.Lay( level ); } );
			Info( $"{EelBed.All.Count} beds, {GardenEel.All.Count} eels (from the wreck site on)" );
		}

		if ( Sec( "Enemies", "Mimic octopus", "mimic octopus disguise mine bulb grab tentacle cut melee" ) )
		{
			Section( "Mimic octopus" );
			void Mimic( MimicOctopus.Disguise look )
			{
				if ( Controller is not { } c || c.GetTree().CurrentScene is not Node3D level ) return;
				var at = c.GlobalPosition + new Angles( 0f, c.EyeAngles.Yaw, 0f ).Forward * 7f;
				MimicOctopus.Disguised( level, at with { Y = Sculpt.FloorBelow( c, at + Vector3.Up * 2f, 10f ) }, look, look == MimicOctopus.Disguise.Mine ? 2f : 1.4f );
			}
			Action( "Hiding as a sea mine, ahead", () => Mimic( MimicOctopus.Disguise.Mine ) );
			Action( "Hiding as a glow bulb, ahead", () => Mimic( MimicOctopus.Disguise.Bulb ) );
			Info( $"{MimicOctopus.All.Count} about; each mine or bulb laid is one {MimicOctopus.Chance:0.0%} of the time" );
		}

		if ( Sec( "Enemies", "Enemy debug", "freeze enemies one-shot kills show hitboxes" ) )
		{
			Section( "Enemy debug" );
			if ( Show( "Enemy debug", "freeze enemies" ) ) Chip( "Freeze enemies", DevFlags.FreezeEnemies, () => DevFlags.FreezeEnemies = !DevFlags.FreezeEnemies );
			if ( Show( "Enemy debug", "one-shot kills" ) ) Chip( "One-shot kills", DevFlags.OneShot, () => DevFlags.OneShot = !DevFlags.OneShot );
			if ( Show( "Enemy debug", "show hitboxes" ) ) Chip( "Show hitboxes", DevFlags.ShowHitboxes, () => DevFlags.ShowHitboxes = !DevFlags.ShowHitboxes );
		}

		if ( Sec( "Enemies", "Morris the Magnificent (MC-51)", "boss morris magnificent mc61 mc51 mc-51 float charge beam missiles dance 10% hp teleport" ) )
		{
			Section( "Morris the Magnificent (MC-51)" );
			Row( "Force move" );
			foreach ( var mode in Enum.GetValues<MC61.Mode>() )
			{
				var m = mode;
				Action( m.ToString(), () => { foreach ( var b in MC61.All ) if ( !b.IsDead ) b.ForceState( m ); } );
			}
			Row();
			Action( "Boss to 10% HP", () => { foreach ( var b in MC61.All ) if ( !b.IsDead && b.Health is { } h ) h.Current = h.MaxHealth * 0.1f; } );
			Action( "Teleport to Morris", TeleportToBoss );
		}

		if ( Sec( "Enemies", "Kraken", "kraken boss dome helmet brain tentacle 10% hp slam ink spit davey poseidon king raymond sting ray" ) )
		{
			Section( "Kraken" );
			Row();
			Action( "Slam now", () => { foreach ( var k in Kraken.All ) k.ForceSlam(); } );
			Action( "Ink now", () => { foreach ( var k in Kraken.All ) k.ForceInk(); } );
			Action( "Shatter the dome", () => { foreach ( var k in Kraken.All ) if ( !k.IsDead ) k.BreakHelmet(); } );
			Action( "Teleport to Kraken", () => { if ( Kraken.All.FirstOrDefault( k => !k.IsDead ) is { } k && Controller is { } c ) { c.GlobalPosition = Nav.Closest( c, k.GlobalPosition - k.GlobalBasis.Z * 18f ) + Vector3.Up * 0.1f; c.Velocity = Vector3.Zero; } } );
			foreach ( var attack in new[] { "vanish", "cannons", "sink" } )
				Action( $"Davey: {attack}", () => { foreach ( var davey in DaveyJones.All ) davey.ForceAttack( attack ); } );
			Action( "Davey to half (his locker)", () => { foreach ( var davey in DaveyJones.All ) if ( !davey.IsDead && davey.Health is { } h ) h.OnDamage( new DamageInfo { Damage = h.MaxHealth } ); } );
			foreach ( var attack in LighthouseHermit.Attacks )
				Action( $"Lighthouse Hermit: {attack}", () => { foreach ( var h in LighthouseHermit.All ) if ( !h.IsDead ) h.Force( attack ); } );
			Action( "Lighthouse Hermit: break the tower", () => { foreach ( var h in LighthouseHermit.All ) h.BreakTower(); } );
			foreach ( var attack in DeepDiver.Attacks )
				Action( $"Deep Diver: {attack}", () => { foreach ( var g in DeepDiver.All ) if ( !g.IsDead ) g.Force( attack ); } );
			Action( "Deep Diver: cut both hoses", () => { foreach ( var g in DeepDiver.All ) if ( !g.IsDead ) g.CutBoth(); } );
			Action( "Deep Diver: to phase 2", () => { foreach ( var g in DeepDiver.All ) g.SkipToPhase( 2 ); } );
			Action( "Deep Diver: to phase 3", () => { foreach ( var g in DeepDiver.All ) g.SkipToPhase( 3 ); } );
			Action( "Deep Diver: cut the air line", () => { foreach ( var g in DeepDiver.All ) g.CutAirLine(); } );
			Action( "Deep Diver: crack the panel", () => { foreach ( var g in DeepDiver.All ) g.CrackPanel(); } );
			foreach ( var attack in Stingray.KingAttacks )
				Action( $"King R. Rockefeller IV: {attack}", () => { foreach ( var k in KingRaymond.All ) if ( !k.IsDead ) k.ForceAttack( attack ); } );
			Action( "King R. Rockefeller IV: to phase 2 (Crude Awakening)", () => { foreach ( var k in KingRaymond.All ) if ( !k.IsDead ) k.ForceBreak(); } );
			foreach ( var move in new[] { CaveWarden.Act.Charge, CaveWarden.Act.Clap, CaveWarden.Act.Flick, CaveWarden.Act.ShellUp } )
				Action( $"Warden: {move}", () => { foreach ( var w in CaveWarden.All ) if ( !w.IsDead ) w.Force( move, PlayerSurvivor.Local?.RealPosition ); } );
			foreach ( var move in new[] { PistolShrimp.Act.Draw, PistolShrimp.Act.Fan, PistolShrimp.Act.Charge, PistolShrimp.Act.Overheat, PistolShrimp.Act.Blast } )
				Action( $"Pistol shrimp: {move}", () => { foreach ( var s in PistolShrimp.All ) if ( !s.IsDead ) s.Force( move ); } );
			foreach ( var move in new[] { MantisShrimp.Act.Combo, MantisShrimp.Act.Haymaker, MantisShrimp.Act.Guard, MantisShrimp.Act.Taunt, MantisShrimp.Act.Burrowed } )
				Action( $"Glass Knuckle: {move}", () => { foreach ( var m in MantisShrimp.All ) if ( !m.IsDead ) m.Force( move ); } );
			foreach ( var move in new[] { Charioteer.Act.LineUp, Charioteer.Act.Whip, Charioteer.Act.Victory } )
				Action( $"Charioteer: {move}", () => { foreach ( var c in Charioteer.All ) if ( !c.IsDead ) c.Force( move ); } );
			foreach ( var move in new[] { PhilosopherSquid.Act.Question, PhilosopherSquid.Act.Scrolls, PhilosopherSquid.Act.Eureka } )
				Action( $"Philosopher Squid: {move}", () => { foreach ( var q in PhilosopherSquid.All ) if ( !q.IsDead ) q.Force( move ); } );
			foreach ( var move in new[] { OlympianTurtle.Act.Discus, OlympianTurtle.Act.Torch, OlympianTurtle.Act.ShotPut } )
				Action( $"Olympian Turtle: {move}", () => { foreach ( var t in OlympianTurtle.All ) if ( !t.IsDead ) t.Force( move ); } );
			foreach ( var move in new[] { LanternMother.Act.LightsOut, LanternMother.Act.Lure, LanternMother.Act.Lunge, LanternMother.Act.Breath, LanternMother.Act.Snap, LanternMother.Act.Brood, LanternMother.Act.Hooks, LanternMother.Act.Unveil } )
				Action( $"Lantern Mother: {move}", () => { foreach ( var m in LanternMother.All ) if ( !m.IsDead ) m.Force( move ); } );
			foreach ( var move in new[] { Leviathan.Act.Dive, Leviathan.Act.Sweep, Leviathan.Act.Song, Leviathan.Act.Swallow, Leviathan.Act.Brood } )
				Action( $"Leviathan: {move}", () => { foreach ( var l in Leviathan.All ) if ( !l.IsDead ) l.Force( move ); } );
			foreach ( var attack in new[] { "trident", "whirlpool", "seahorses", "vanish" } )
				Action( $"Poseidon: {attack}", () => { foreach ( var p in Poseidon.All ) p.ForceAttack( attack ); } );
			foreach ( var attack in MermaidQueen.Attacks.Append( "dash" ).Append( "ascend" ) )
				Action( $"Mermaid Queen: {attack}", () => { foreach ( var q in MermaidQueen.All ) if ( !q.IsDead ) q.Force( attack ); } );
			Action( "Kraken to 10% HP", () => { foreach ( var k in Kraken.All ) if ( !k.IsDead && k.Health is { } h ) h.Current = h.MaxHealth * 0.1f; } );
			Row( "Fight radius" );
			foreach ( var r in new[] { 18f, 26f, 34f } ) { var radius = r; Pick( $"{r:0} m", Kraken.FightRadius == radius, () => Kraken.FightRadius = radius ); }
		}

		// ======== PLAYER
		var player = Player;
		var weapons = Controller?.GetChildren().OfType<PlayerWeapon>().ToList() ?? new();
		if ( Sec( "Player", "Cheats", "god mode infinite ammo heal refill ammo points money +1000 +10000 test kit freeze give gore vac vacuum trident weapon" ) )
		{
			Section( "Cheats" );
			var god = player?.Health?.Invulnerable ?? false;
			var infinite = weapons.Any( w => w.InfiniteAmmo );
			if ( Show( "Cheats", "god mode invulnerable" ) ) Chip( "God mode", god, () => { if ( player?.Health is { } h ) h.Invulnerable = !h.Invulnerable; } );
			if ( Show( "Cheats", "infinite ammo" ) ) Chip( "Infinite ammo", infinite, () => { foreach ( var w in weapons ) w.InfiniteAmmo = !infinite; } );
			if ( Show( "Cheats", "heal health" ) ) Action( "Heal", () => { if ( player?.Health is { } h ) h.Heal( h.MaxHealth ); } );
			if ( Show( "Cheats", "refill ammo" ) ) Action( "Refill ammo", () => { foreach ( var w in weapons ) w.RefillAmmo(); } );
			if ( Show( "Cheats", "+1000 points money" ) ) Action( "+1000 points", () => player?.AddPoints( 1000 ) );
			if ( Show( "Cheats", "+10000 points money" ) ) Action( "+10000 points", () => player?.AddPoints( 10000 ) );
			if ( Show( "Cheats", "test kit god infinite ammo freeze" ) ) Action( "Test kit (god, infinite ammo, frozen enemies)", () =>
			{
				if ( player?.Health is { } h ) h.Invulnerable = true;
				foreach ( var w in weapons ) w.InfiniteAmmo = true;
				DevFlags.FreezeEnemies = true;
			} );
			if ( Show( "Cheats", "give gore vac weapon vacuum" ) ) Action( "Give Gore Vac", () => { if ( player?.Controller?.GetNodeOrNull<WeaponInventory>( "WeaponInventory" ) is { } inv && !inv.Has( "GoreVac" ) ) inv.Add( PlayerWeapon.GoreVac() ); } );
			if ( Show( "Cheats", "give trident weapon" ) ) Action( "Give Trident", () => { if ( player?.Controller?.GetNodeOrNull<WeaponInventory>( "WeaponInventory" ) is { } inv && !inv.Has( "Trident" ) ) inv.Add( PlayerWeapon.Trident() ); } );
		}

		if ( Sec( "Player", "Pickups", "pickups perks drops give " + string.Join( " ", PlayerPerks.Table.Select( e => e.Name ) ) ) )
		{
			Section( "Pickups" );
			foreach ( var entry in PlayerPerks.Table )
			{
				var kind = entry.Kind;
				if ( Show( "Pickups", entry.Name ) ) Action( $"Give {entry.Name} ({PlayerPerks.Of( Controller )?.Count( kind ) ?? 0})", () => PlayerPerks.Of( Controller )?.Give( kind ) );
			}
			if ( Show( "Pickups", "clear all" ) ) Action( "Clear all pickups", () => PlayerPerks.Of( Controller )?.Clear() );
			if ( Show( "Pickups", "drop chance x20" ) ) Chip( "Drop chances x20", PerkPickup.ChanceScale > 1f, () => PerkPickup.ChanceScale = PerkPickup.ChanceScale > 1f ? 1f : 20f );
		}

		if ( Sec( "Player", "Skill trees", "skill tree tokens points upgrades" ) )
		{
			Section( "Skill trees" );
			var skills = PlayerSkills.Of( Controller );
			if ( Show( "Skill trees", "give 5 tokens" ) ) Action( $"Give 5 tokens ({skills?.Tokens ?? 0} now)", () => skills?.Grant( 5 ) );
			if ( Show( "Skill trees", "max all skills" ) ) Action( "Max this robot's skills", () => MaxTrees( skills, RobotClass.Current.Id, -1, true ) );
			if ( Show( "Skill trees", "max every robot all robots" ) ) Action( "Max every robot's skills", () => { foreach ( var r in RobotClass.All ) MaxTrees( skills, r.Id, -1, true ); } );
			if ( Show( "Skill trees", "clear reset" ) ) Action( "Clear skills and tokens", () => skills?.Clear() );
			var robotId = RobotClass.Current.Id;
			for ( var t = 0; t < 3; t++ )
			{
				var tree = t;
				var name = Skills.TreeName( robotId, tree );
				if ( !Show( "Skill trees", $"section max reset {name} {Skills.TreeKitName( robotId, tree )}" ) ) continue;
				Row( $"{name} ({skills?.TreePoints( robotId, tree ) ?? 0})" );
				Action( $"Max {name}", () => MaxTrees( skills, robotId, tree, true ) );
				Action( $"Reset {name}", () => MaxTrees( skills, robotId, tree, false ) );
			}
		}

		if ( Sec( "Player", "Robot class", "class robot character ram-bot vac-bot rambot vacbot loadout kit" ) )
		{
			Section( "Robot class" );
			Row( "Robot" );
			foreach ( var robot in RobotClass.All ) { var r = robot; Pick( r.Name, RobotClass.Current == r, () => RobotClass.Pick( r, Controller ) ); }
		}

		if ( Sec( "Player", "Appearance", "robot paint outfit skin gun skin weapon rifle model design " + string.Join( " ", CharacterSkins.Names ) + " " + string.Join( " ", WeaponSkins.Names ) + " " + string.Join( " ", RifleModels.Names ) ) )
		{
			Section( "Appearance" );
			if ( Show( "Appearance", "rifle model design gun weapon " + string.Join( " ", RifleModels.Names ) ) )
			{
				Row( "Rifle" );
				foreach ( var rifle in RifleModels.Names ) { var r = rifle; Pick( r, RifleModels.Current == r, () => RifleModels.Current = r ); }
			}
			if ( Show( "Appearance", "robot paint outfit " + string.Join( " ", CharacterSkins.Names ) ) )
			{
				Row( "Robot paint" );
				foreach ( var outfit in CharacterSkins.Names ) { var o = outfit; Pick( o, CharacterSkins.Current == o, () => CharacterSkins.Current = o ); }
			}
			if ( Show( "Appearance", "gun skin weapon " + string.Join( " ", WeaponSkins.Names ) ) )
			{
				Row( "Gun skin" );
				foreach ( var skin in WeaponSkins.Names ) { var s = skin; Pick( s, WeaponSkins.Current == s, () => WeaponSkins.Current = s ); }
			}
		}

		if ( Sec( "Player", "Movement", "water feel swim underwater noclip fly" ) )
		{
			Section( "Movement" );
			if ( Show( "Movement", "water feel swim underwater" ) )
			{
				Row( "Water feel" );
				Pick( "Auto", WaterFeel.Force == null, () => WaterFeel.Force = null );
				Pick( "On", WaterFeel.Force == true, () => WaterFeel.Force = true );
				Pick( "Off", WaterFeel.Force == false, () => WaterFeel.Force = false );
			}
			if ( Show( "Movement", "noclip fly" ) ) { Row(); Chip( "Noclip", DevFlags.Noclip, () => DevFlags.Noclip = !DevFlags.Noclip ); }
		}

		// ======== LOOK
		var stylize = GlobalStylize.Current;
		var lookNames = string.Join( " ", Enum.GetValues<GlobalStylize.Look>().Select( LookName ) );
		if ( Sec( "Look", "Style", "look style shader post toon flat bands ink outline " + lookNames ) )
		{
			Section( "Style" );
			if ( Show( "Style", "look style shader post toon flat " + lookNames ) )
			{
				Row( "Look" );
				foreach ( var look in Enum.GetValues<GlobalStylize.Look>() ) { var l = look; Pick( LookName( l ), stylize?.Style == l, () => { if ( stylize is not null ) stylize.Style = l; } ); }
			}
			if ( Show( "Style", "bands ink outline" ) )
			{
				Row( "Bands" );
				foreach ( var n in BandCounts ) { var v = n; Pick( $"{v}", stylize is not null && stylize.Bands == v, () => { if ( stylize is not null ) stylize.Bands = v; } ); }
				Row( "Ink" );
				foreach ( var o in InkLevels ) { var v = o; Pick( v == 0f ? "None" : $"{v}", stylize is not null && MathF.Abs( stylize.Outline - v ) < 0.01f, () => { if ( stylize is not null ) stylize.Outline = v; } ); }
			}
		}

		// Community toon and cel shaders, to try out (ShaderTrial). Best judged with the Look set to Off.
		var trialNames = string.Join( " ", ShaderTrial.All.Select( e => e.Name ) );
		if ( Sec( "Look", "Community shaders", "community shader toon cel outline hatching manga comic trial " + trialNames ) )
		{
			Section( "Community shaders" );
			Row( "Shader" );
			Pick( "Off", ShaderTrial.Current < 0, () => ShaderTrial.Use( GetTree(), -1 ) );
			for ( var i = 0; i < ShaderTrial.All.Length; i++ )
			{
				var k = i;
				var e = ShaderTrial.All[i];
				Pick( e.Kind == ShaderTrial.Kind.Screen ? e.Name + " (screen)" : e.Name, ShaderTrial.Current == k, () => ShaderTrial.Use( GetTree(), k ) );
			}
			if ( ShaderTrial.Current >= 0 && ShaderTrial.All[ShaderTrial.Current] is { } now )
			{
				Row( "From" );
				Pick( $"{now.Licence}: {now.Source}" + (now.Note is null ? "" : $" ({now.Note})"), false, () => { } );
			}
		}

		var hudThemes = string.Join( " ", HudTheme.All.Select( t => t.Name ) );
		if ( Sec( "Look", "HUD theme", "hud theme ui interface look skin style " + hudThemes ) )
		{
			Section( "HUD theme" );
			Row( "HUD" );
			foreach ( var theme in HudTheme.All ) { var t = theme; Pick( t.Label, UiStyle.Theme == t, () => { UiStyle.Theme = t; GameSettings.Save(); } ); }
		}

		if ( Sec( "Look", "Lighting and effects", "sun lighting time of day morning noon dusk night skin effect dissolve ghost holo iridescent" ) )
		{
			Section( "Lighting and effects" );
			if ( Show( "Lighting and effects", "sun lighting time of day " + string.Join( " ", SunPresets ) ) )
			{
				Row( "Sun" );
				foreach ( var preset in SunPresets ) { var p = preset; Pick( p, sunPreset == p, () => SetSun( p ) ); }
			}
			if ( Show( "Lighting and effects", "skin effect creature " + string.Join( " ", SkinFx ) ) )
			{
				Row( "Creature skin" );
				foreach ( var fx in SkinFx ) { var v = fx; Pick( v, skinFx == v, () => SetSkinFx( v ) ); }
			}
		}

		if ( Sec( "Look", "Camera and screenshots", "camera fov free camera hide hud hide weapon screenshot" ) )
		{
			Section( "Camera and screenshots" );
			if ( Show( "Camera and screenshots", "fov field of view" ) )
			{
				Row( "FOV" );
				foreach ( var f in Fovs ) { var v = f; Pick( v == 0f ? "Game" : $"{v}", DevFlags.Fov == v, () => DevFlags.Fov = v ); }
			}
			Row();
			if ( Show( "Camera and screenshots", "free camera" ) ) Chip( "Free camera", DevFlags.FreeCam, () => SetFreeCam( !DevFlags.FreeCam ) );
			if ( Show( "Camera and screenshots", "hide hud" ) ) Chip( "Hide HUD", DevFlags.HideHud, () => DevFlags.HideHud = !DevFlags.HideHud );
			if ( Show( "Camera and screenshots", "hide weapon gun" ) ) Chip( "Hide weapon", DevFlags.HideWeapon, () => DevFlags.HideWeapon = !DevFlags.HideWeapon );
		}

		// ======== WORLD
		if ( Sec( "World", "Waves", "wave next +5 go to boss wave state kills enemies left phase teleport wreck abyss atlantis stage 2 3 level 21" ) )
		{
			Section( "Waves" );
			var wave = d?.Wave ?? 0;
			Action( "Next wave", () => d?.JumpToWave( wave + 1 ) );
			Action( "+5 waves", () => d?.JumpToWave( wave + 5 ) );
			if ( d is { NextBossWave: > 0 } ) Action( $"Boss wave ({d.NextBossWave})", () => d.JumpToWave( d.NextBossWave ) );
			if ( d is { OpenWorld: false } ) Action( $"Kraken next wave (now {d.KrakenChanceNext * 100f:0}%)", () => d.ForceKrakenNextWave() );
			if ( d is { OpenWorld: false } ) Action( "Wave 7 (first Kraken roll)", () => d.JumpToWave( 7 ) );
			if ( d is { OpenWorld: false } && SeaTerrain.Area == SeaTerrain.Shore ) Action( $"Lighthouse Hermit wave ({d.LighthouseWave})", () => { d.SetBoss( d.LighthouseWave, WaveDirector.EnemyKind.Lighthouse ); d.JumpToWave( d.LighthouseWave ); } );
			if ( d is { OpenWorld: false } && SeaTerrain.Area <= SeaTerrain.Wreck ) Action( $"Deep Diver wave ({d.DiverWave})", () => { d.SetBoss( d.DiverWave, WaveDirector.EnemyKind.Diver ); d.JumpToWave( d.DiverWave ); } );
			if ( d is { OpenWorld: false } ) Action( $"King R. Rockefeller IV wave ({d.KingRaymondWave})", () => { d.SetBoss( d.KingRaymondWave, WaveDirector.EnemyKind.KingRaymond ); d.JumpToWave( d.KingRaymondWave ); } );
			if ( d is { OpenWorld: false } ) Action( $"Davey wave ({d.DaveyWave})", () => { d.SetBoss( d.DaveyWave, WaveDirector.EnemyKind.Davey ); d.JumpToWave( d.DaveyWave ); } );
			if ( d is { OpenWorld: false } ) Action( $"Lantern Mother wave ({d.LanternWave})", () => { d.SetBoss( d.LanternWave, WaveDirector.EnemyKind.LanternMother ); d.JumpToWave( d.LanternWave ); } );
			if ( d is { OpenWorld: false } && SeaTerrain.Area == SeaTerrain.Caves ) Action( $"Leviathan wave ({d.LeviathanWave})", () => { d.SetBoss( d.LeviathanWave, WaveDirector.EnemyKind.Leviathan ); d.JumpToWave( d.LeviathanWave ); } );
			if ( d is { OpenWorld: false } )
			{
				Chip( WaveDirector.RandomBosses ? "Boss pool: random" : "Boss pool: fixed order", WaveDirector.RandomBosses, () => { WaveDirector.RandomBosses = !WaveDirector.RandomBosses; d.DrawBosses(); } );
				Info( "Bosses this run: " + (d.BossPicks.Count == 0 ? "fixed order" : string.Join( ", ", d.BossPicks.OrderBy( kv => kv.Key ).Select( kv => $"{kv.Key} {kv.Value}" ) )) );
			}
			if ( d is { OpenWorld: false } ) Action( $"Mermaid Queen wave ({d.QueenWave})", () => d.JumpToWave( d.QueenWave ) );
			if ( d is { OpenWorld: false } ) Action( $"Poseidon wave ({d.PoseidonWave})", () => d.JumpToWave( d.PoseidonWave ) );
			if ( d is { OpenWorld: false, NextTeleportWave: > 0 } && SeaTerrain.Active ) Action( $"Clear wave {d.NextTeleportWave} (teleporter)", () => { d.JumpToWave( d.NextTeleportWave ); d.GetTree().CreateTimer( 0.5 ).Timeout += d.SkipWave; } );
			if ( d is { OpenWorld: false } )
			{
				Row( "Go to wave" );
				var waveField = new LineEdit { Text = goWave.ToString(), CustomMinimumSize = new Vector2( 80, 0 ), Alignment = HorizontalAlignment.Center, FocusMode = Control.FocusModeEnum.Click, MaxLength = 3, SelectAllOnFocus = true };
				waveField.TextChanged += t => goWave = int.TryParse( t, out var n ) ? Math.Clamp( n, 1, 999 ) : goWave;
				row.AddChild( waveField );
				Action( "-5", () => goWave = Math.Max( 1, goWave - 5 ) );
				Action( "+5", () => goWave = Math.Min( 999, goWave + 5 ) );
				Action( $"Go to wave {goWave}", () => d.JumpToWave( goWave ) );
				Row();
			}
			if ( d is { OpenWorld: false } && SeaTerrain.Active && SeaTerrain.Area < SeaTerrain.Wreck ) Action( "Teleport to the wreck site (stage 2, wave 11)", () => d.DevGoToArea( Controller, SeaTerrain.Wreck ) );
			if ( d is { OpenWorld: false } && SeaTerrain.Active && SeaTerrain.Area < SeaTerrain.Caves ) Action( "Teleport to the Abyss (stage 3, wave 21)", () => d.DevGoToArea( Controller, SeaTerrain.Caves ) );
			if ( d is { OpenWorld: false } && SeaTerrain.Active && SeaTerrain.Area < SeaTerrain.Globe ) Action( "Teleport to Atlantis (stage 4, wave 31)", () => d.DevGoToArea( Controller, SeaTerrain.Globe ) );
			Info( $"Wave {wave}    Kills {d?.Kills ?? 0}    Enemies left {d?.ZombiesRemaining ?? 0}    Phase {d?.State.ToString() ?? "-"}" );
		}

		if ( Sec( "World", "Time", "time scale slow motion stop pause speed" ) )
		{
			Section( "Time" );
			foreach ( var t in TimeScales ) { var v = t; Pick( v == 0f ? "Stop" : $"{v}x", MathF.Abs( (float)Engine.TimeScale - v ) < 0.01f, () => Engine.TimeScale = MathF.Max( v, 0.0001f ) ); }
		}

		if ( Sec( "World", "Dev room", "dev room test room flat arena empty sandbox" ) )
		{
			Section( "Dev room" );
			Info( DevRoom.Active ? "In the dev room: flat floor, no waves, god mode on. Spawn from Enemies (Bulk spawn)." : "A flat, empty room with no waves and god mode on (also on the main menu)." );
			if ( DevRoom.Active && d is not null ) Chip( d.Sandbox ? "Waves: OFF (nothing happens on its own)" : "Waves: ON", !d.Sandbox, () => { d.Sandbox = !d.Sandbox; d.SpawningPaused = d.Sandbox; } );
			if ( DevRoom.Active ) Action( "Leave the dev room (main menu)", () => { SetOpen( false ); MainMenu.Return( GetTree() ); } );
			else if ( !Net.Online ) Action( "Go to the dev room", () => { SetOpen( false ); MainMenu.Find( GetTree() )?.GoDevRoom(); } );
		}

		if ( Sec( "World", "Travel", "travel teleport spawn point save spot go to saved scene level indoor forest water test range" ) )
		{
			Section( "Travel" );
			if ( Show( "Travel", "teleport spawn point save spot go to saved" ) )
			{
				Row();
				Action( "To a spawn point", TeleportToSpawnPoint );
				Action( "Save spot", () => { if ( Controller is { } c ) savedSpot = (c.GlobalPosition, c.EyeAngles); } );
				if ( savedSpot is not null ) Action( "Go to saved spot", () => MovePlayer( savedSpot.Value.Position, savedSpot.Value.Angles ) );
			}
			if ( Show( "Travel", "scene level load indoor forest water test range" ) )
			{
				Row( "Scene" );
				Action( "Indoor", () => LoadScene( "res://scenes/indoor.tscn" ) );
				Action( "Forest", () => LoadScene( "res://scenes/forest.tscn" ) );
				Action( "Water level", () => LoadScene( "res://scenes/water_level.tscn" ) );
				Action( "Test range", () => LoadScene( "res://scenes/test_range.tscn" ) );
			}
		}

		if ( Sec( "World", "Debug", "stats overlay fps performance" ) )
		{
			Section( "Debug" );
			Chip( "Stats overlay (fps)", DevFlags.ShowStats, () => DevFlags.ShowStats = !DevFlags.ShowStats );
		}

		if ( Searching && sectionsShown == 0 )
		{
			var none = new Label { Text = $"Nothing matches \"{search}\"" };
			none.AddThemeColorOverride( "font_color", new Color( 1, 1, 1, 0.6f ) );
			body.AddChild( none );
		}
	}

	bool Paused => Director is { SpawningPaused: true };

	readonly record struct EnemyEntry( string Name, WaveDirector.EnemyKind Kind );
	static readonly EnemyEntry[] EnemyKinds =
	{
		new( "Zombie", WaveDirector.EnemyKind.Zombie ),
		new( "Six-pack eels", WaveDirector.EnemyKind.Bloober ),
		new( "Squilien", WaveDirector.EnemyKind.Squilien ),
		new( "Junk Crab", WaveDirector.EnemyKind.Crab ),
		new( "Sea Spider", WaveDirector.EnemyKind.Spider ),
		new( "Rocky Shark", WaveDirector.EnemyKind.RockyShark ),
		new( "Morris the Magnificent (MC-51)", WaveDirector.EnemyKind.Boss ),
		new( "Kraken", WaveDirector.EnemyKind.Kraken ),
		new( "The Lighthouse Hermit (shore boss)", WaveDirector.EnemyKind.Lighthouse ),
		new( "The Deep Diver (wave 20)", WaveDirector.EnemyKind.Diver ),
		new( "Seahorse", WaveDirector.EnemyKind.Seahorse ),
		new( "Poseidon", WaveDirector.EnemyKind.Poseidon ),
		new( "The Mermaid Queen (Atlantis boss)", WaveDirector.EnemyKind.Queen ),
		new( "Davey (ghost pirate, out of runs)", WaveDirector.EnemyKind.Davey ),
		new( "Mermaid", WaveDirector.EnemyKind.Mermaid ),
		new( "Angler (deep sea)", WaveDirector.EnemyKind.Angler ),
		new( "Sting ray", WaveDirector.EnemyKind.Stingray ),
		new( "King R. Rockefeller IV (oil ray boss)", WaveDirector.EnemyKind.KingRaymond ),
		new( "Cave Warden (Abyss)", WaveDirector.EnemyKind.Warden ),
		new( "The Lantern Mother (Abyss boss)", WaveDirector.EnemyKind.LanternMother ),
		new( "The Leviathan (Abyss boss, in the Abyss)", WaveDirector.EnemyKind.Leviathan ),
		new( "Fish swarm", WaveDirector.EnemyKind.FishSwarm ),
		new( "Puffer bomber", WaveDirector.EnemyKind.Puffer ),
		new( "Bag jelly (plastic bag)", WaveDirector.EnemyKind.BagJelly ),
		new( "Pistol shrimp (cowboy)", WaveDirector.EnemyKind.Shrimp ),
		new( "Glass Knuckle (mantis shrimp)", WaveDirector.EnemyKind.Mantis ),
		new( "The Charioteer (Atlantis)", WaveDirector.EnemyKind.Charioteer ),
		new( "The Philosopher Squid (Atlantis)", WaveDirector.EnemyKind.Philosopher ),
		new( "The Olympian Turtle (Atlantis)", WaveDirector.EnemyKind.Turtle ),
		new( "Hermit crab (random shell)", WaveDirector.EnemyKind.HermitCrab ),
		new( "Cleaner wrasse (healer)", WaveDirector.EnemyKind.Cleaner ),
	};
	static readonly float[] TimeScales = { 0f, 0.1f, 0.25f, 0.5f, 1f };
	static readonly float[] Fovs = { 0f, 50f, 75f, 90f, 110f };
	static readonly string[] SunPresets = { "Default", "Morning", "Noon", "Dusk", "Night" };
	static readonly float[] BandCounts = { 2f, 3f, 4f, 6f };
	static readonly float[] InkLevels = { 0f, 0.5f, 0.9f };
	static readonly string[] SkinFx = { "Off", "Dissolve", "Ghost", "Holo", "Iridescent" };
	string skinFx = "Off";
	readonly Dictionary<MeshInstance3D, Material> skinOriginals = new();

	static string LookName( GlobalStylize.Look look ) => look switch
	{
		GlobalStylize.Look.InkOutlines => "Ink",
		GlobalStylize.Look.Painterly => "Paint",
		GlobalStylize.Look.Storybook => "Book",
		GlobalStylize.Look.Watercolor => "Water",
		_ => look.ToString(),
	};

	/// <summary> Creature skin shaders (experiment): swaps the creature body skins, puts them back on Off. </summary>
	void SetSkinFx( string fx )
	{
		skinFx = fx;
		foreach ( var (r, original) in skinOriginals ) if ( IsInstanceValid( r ) ) r.MaterialOverride = original;
		skinOriginals.Clear();
		if ( fx == "Off" ) return;
		foreach ( var part in CreaturePart.All )
			foreach ( var r in part.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
			{
				// Only the body skins (textured creature materials), so eyes and props keep their look.
				if ( skinOriginals.ContainsKey( r ) || r.MaterialOverride is not StandardMaterial3D { AlbedoTexture: not null } current ) continue;
				skinOriginals[r] = current;
				r.MaterialOverride = FxMaterials.ByName( fx, current.AlbedoColor );
			}
	}

	// ---- actions ----

	int goWave = 10;
	static readonly Dictionary<WaveDirector.EnemyKind, int> bulkCounts = new();
	public const int BulkMax = 99;
	static int BulkCount( WaveDirector.EnemyKind kind ) => bulkCounts.TryGetValue( kind, out var n ) ? n : 0;
	static int BulkTotal => bulkCounts.Values.Sum();
	/// <summary> How many of a kind Spawn all makes (dev menu and tests). </summary>
	public static void SetBulk( WaveDirector.EnemyKind kind, int count )
	{
		count = Math.Clamp( count, 0, BulkMax );
		if ( count == 0 ) bulkCounts.Remove( kind ); else bulkCounts[kind] = count;
	}

	/// <summary>
	/// Bulk spawn: every count at once, in a spiral round the player on the navmesh (bosses further out), a few a frame
	/// so a big batch doesn't stall. Host or offline only (joiners get the host's as puppets). Returns how many came.
	/// </summary>
	public static async Task<int> SpawnMany( IReadOnlyDictionary<WaveDirector.EnemyKind, int> counts )
	{
		if ( Net.IsClient || Director is not { } d || Controller is not { } c ) return 0;
		var made = 0;
		var i = 0;
		foreach ( var (kind, count) in counts )
			for ( var n = 0; n < count; n++, i++ )
			{
				if ( !IsInstanceValid( d ) || !IsInstanceValid( c ) ) return made;
				var centre = c.GlobalPosition;
				var angle = i * 2.39996f;   // the golden angle: an even spread however many there are
				var radius = (WaveDirector.IsBossKind( kind ) ? 14f : 5f) + 1.1f * MathF.Sqrt( i );
				var want = centre + new Vector3( MathF.Cos( angle ), 0f, MathF.Sin( angle ) ) * radius;
				var at = Nav.Closest( c, want );
				if ( at == Vector3.Zero ) at = want;
				if ( d.SpawnAt( kind, at + Vector3.Up * 0.05f, centre ) is not null ) made++;
				if ( i % 3 == 2 ) await d.ToSignal( d.GetTree(), SceneTree.SignalName.ProcessFrame );
			}
		GD.Print( $"[devmenu] bulk spawn: {made} of {counts.Values.Sum()}" );
		return made;
	}

	/// <summary> Skill trees: one section (tree 0 to 2) or all three (-1) of a robot to the top, or back to nothing. </summary>
	public static void MaxTrees( PlayerSkills skills, string robot, int tree, bool max )
	{
		if ( skills is null ) return;
		foreach ( var def in Skills.Of( robot ) )
			if ( tree < 0 || def.Tree == tree ) skills.Set( def.Id, max ? def.Max : 0 );
	}

	void SpawnAlly()
	{
		AllyCommander.KeepAlly = true;
		if ( AllyCommander.Of( Controller ) is { } commander ) commander.Unlocked = true;
		foreach ( var a in SeaSpider.All.Where( s => s.IsAlly ).ToList() ) a.QueueFree();
		if ( Controller is { } c ) SeaSpider.SpawnAlly( c );
	}

	void DespawnAllies()
	{
		AllyCommander.KeepAlly = false;
		foreach ( var a in SeaSpider.All.Where( s => s.IsAlly ).ToList() ) a.QueueFree();
	}

	ulong placeStarted;

	void StartPlacing( WaveDirector.EnemyKind kind )
	{
		placeKind = kind;
		placeStarted = Engine.GetProcessFrames();
		DevFlags.Placing = true;
		SetOpen( false );
	}

	(Vector3 Position, Vector3 Normal)? CrosshairHit()
	{
		var cam = GetViewport().GetCamera3D();
		if ( cam is null || Controller is null ) return null;
		var from = cam.GlobalPosition;
		var tr = Trace.Ray( Controller, from, from + -cam.GlobalBasis.Z * 8000f * U.In, Layers.World, new Godot.Collections.Array<Rid> { Controller.GetRid() } );
		return tr.Hit ? (tr.HitPosition, tr.Normal) : null;
	}

	void UpdatePlacing()
	{
		var showMarker = DevFlags.Placing && !open && CrosshairHit() is not null;
		if ( showMarker && placeMarker is null )
		{
			placeMarker = new MeshInstance3D { Mesh = Shapes.Sphere, MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.Cyan, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }, Scale = Vector3.One * 20f * U.In };
			GetTree().CurrentScene.AddChild( placeMarker );
		}
		if ( placeMarker is not null )
		{
			placeMarker.Visible = showMarker;
			if ( showMarker ) placeMarker.GlobalPosition = CrosshairHit()!.Value.Position;
		}
	}

	void PlaceAtCrosshair()
	{
		if ( CrosshairHit() is not { } hit ) return;
		Director?.SpawnAt( placeKind, hit.Position + hit.Normal * 2f * U.In, GetViewport().GetCamera3D().GlobalPosition );
		DevFlags.Placing = false;   // one click, one enemy: Spawn again for another
	}

	void UpdateNoclip( float dt )
	{
		var controller = Controller;
		if ( controller is null ) return;
		if ( DevFlags.Noclip != noclipApplied )
		{
			noclipApplied = DevFlags.Noclip;
			controller.Scripted = noclipApplied;   // no gravity, no collision: we move it by hand
			controller.Velocity = Vector3.Zero;
			if ( !open ) controller.UseInputControls = !noclipApplied && !DevFlags.FreeCam;
		}
		if ( !noclipApplied || open || DevFlags.FreeCam ) return;
		var view = controller.EyeAngles.ToBasis();
		var move = Input.GetVector( "left", "right", "backward", "forward" );
		var wish = -view.Z * move.Y + view.X * move.X;
		if ( Input.IsActionPressed( "jump" ) ) wish += Vector3.Up;
		if ( Input.IsActionPressed( "duck" ) ) wish += Vector3.Down;
		if ( wish.IsNearlyZero() ) return;
		var speed = NoclipSpeed * (Input.IsActionPressed( "run" ) ? 3f : 1f);
		controller.GlobalPosition += wish.Normalized() * speed * U.In * dt;
	}

	void SetFreeCam( bool on )
	{
		var controller = Controller;
		if ( on )
		{
			var cam = GetViewport().GetCamera3D();
			DevFlags.FreeCamPosition = cam?.GlobalPosition ?? (controller?.GlobalPosition ?? Vector3.Zero) + Vector3.Up * 64f * U.In;
			DevFlags.FreeCamAngles = controller?.EyeAngles ?? new Angles( 0, 0, 0 );
			freeLook = Vector2.Zero;
		}
		DevFlags.FreeCam = on;
		if ( controller is not null && !open )
		{
			controller.UseInputControls = !on && !DevFlags.Noclip;
			controller.UseLookControls = !on;
		}
	}

	void UpdateFreeCam( float dt )
	{
		if ( !DevFlags.FreeCam || open ) { freeLook = Vector2.Zero; return; }
		var sensitivity = Controller?.LookSensitivity ?? 0.12f;
		var angles = DevFlags.FreeCamAngles;
		angles.Yaw -= freeLook.X * sensitivity;
		angles.Pitch = MathX.Clamp( angles.Pitch + freeLook.Y * sensitivity, -89f, 89f );
		angles.Roll = 0f;
		freeLook = Vector2.Zero;
		DevFlags.FreeCamAngles = angles;
		var view = angles.ToBasis();
		var move = Input.GetVector( "left", "right", "backward", "forward" );
		var wish = -view.Z * move.Y + view.X * move.X;
		if ( Input.IsActionPressed( "jump" ) ) wish += Vector3.Up;
		if ( Input.IsActionPressed( "duck" ) ) wish += Vector3.Down;
		if ( wish.IsNearlyZero() ) return;
		var speed = FreeCamSpeed * (Input.IsActionPressed( "run" ) ? 3f : 1f);
		DevFlags.FreeCamPosition += wish.Normalized() * speed * U.In * dt;
	}

	void UpdateHideHud()
	{
		if ( DevFlags.HideHud == hudHidden ) return;
		hudHidden = DevFlags.HideHud;
		foreach ( var layer in GetTree().Root.FindChildren( "*", "CanvasLayer", true, false ).OfType<CanvasLayer>() )
			if ( layer != this ) layer.Visible = !hudHidden;
	}

	void SetSun( string preset )
	{
		var sun = GetTree().Root.FindChildren( "*", "DirectionalLight3D", true, false ).OfType<DirectionalLight3D>().FirstOrDefault();
		if ( sun is null ) return;
		if ( sunBasis is null ) { sunBasis = sun.GlobalBasis; sunColor = sun.LightColor; }
		sunPreset = preset;
		var forward = -sunBasis.Value.Z;
		var yaw = MathX.Deg( MathF.Atan2( -forward.X, -forward.Z ) );
		(Basis basis, Color color) = preset switch
		{
			"Morning" => (new Angles( 18f, yaw, 0f ).ToBasis(), new Color( 1f, 0.82f, 0.62f )),
			"Noon" => (new Angles( 78f, yaw, 0f ).ToBasis(), new Color( 1f, 0.97f, 0.92f )),
			"Dusk" => (new Angles( 6f, yaw + 40f, 0f ).ToBasis(), new Color( 1f, 0.5f, 0.28f )),
			"Night" => (new Angles( 45f, yaw, 0f ).ToBasis(), new Color( 0.35f, 0.45f, 0.8f )),
			_ => (sunBasis.Value, sunColor),
		};
		sun.GlobalBasis = basis;
		sun.LightColor = color;
		sun.LightEnergy = preset switch { "Morning" => 2.2f, "Noon" => 3f, "Dusk" => 1.8f, "Night" => 0.5f, _ => sun.LightEnergy };
	}

	void MovePlayer( Vector3 position, Angles? angles = null )
	{
		var controller = Controller;
		if ( controller is null ) return;
		controller.GlobalPosition = position;
		if ( angles is { } a ) controller.EyeAngles = a;
		controller.Velocity = Vector3.Zero;
		if ( DevFlags.FreeCam ) SetFreeCam( true );
	}

	Vector3 Ground( Vector3 near )
	{
		var tr = Trace.Ray( Controller, near + Vector3.Up * 50f * U.In, near + Vector3.Down * 3000f * U.In, Layers.World );
		return tr.Hit ? tr.HitPosition : near;
	}

	void TeleportToBoss()
	{
		var boss = MC61.All.FirstOrDefault( b => !b.IsDead );
		if ( boss is null ) return;
		var forward = (-boss.GlobalBasis.Z).Flat().SafeNormal();
		var spot = Ground( boss.GlobalPosition + forward * 260f * U.In );
		var dir = boss.GlobalPosition - (spot + Vector3.Up * 64f * U.In);
		var yaw = MathX.Deg( MathF.Atan2( -dir.X, -dir.Z ) );
		var pitch = -MathX.Deg( MathF.Atan2( dir.Y, dir.Flat().Length() ) );
		MovePlayer( spot, new Angles( pitch, yaw, 0f ) );
	}

	void TeleportToSpawnPoint()
	{
		var points = GetTree().GetNodesInGroup( "spawn_point" ).OfType<Node3D>().ToList();
		if ( points.Count == 0 ) return;
		MovePlayer( points[Rng.Int( 0, points.Count - 1 )].GlobalPosition + Vector3.Up * 4f * U.In );
	}

	void LoadScene( string path )
	{
		SetOpen( false );
		Engine.TimeScale = 1f;
		GetTree().ChangeSceneToFile( path );
	}
}

/// <summary>
/// Port of s&box CharacterSkins: paint jobs for the third-person robot. The robot model itself comes with step 7b,
/// which applies these.
/// </summary>
public static class CharacterSkins
{
	public static string[] Names => new[] { "Default", "Rust", "Stealth", "Hazard", "Frost", "Gold" };
	public static string[] Slots => new[] { "body", "frame", "metal", "accent", "glow" };
	public static string Current { get; set; } = "Default";

	/// <summary> Colour of the lights (eye, chest, wrists, antenna) for each paint job. </summary>
	public static Color GlowOf( string skin ) => skin switch
	{
		"Rust" => new Color( 1f, 0.6f, 0.15f ),
		"Stealth" => new Color( 1f, 0.1f, 0.12f ),
		"Hazard" => new Color( 1f, 0.45f, 0.1f ),
		"Frost" => new Color( 0.4f, 0.7f, 1f ),
		"Gold" => new Color( 1f, 0.9f, 0.4f ),
		"Hook" => new Color( 0.55f, 1f, 0.45f ),   // the lantern's green
		"Eel" => new Color( 0.45f, 0.85f, 1f ),    // electric blue
		"Chef" => new Color( 1f, 0.55f, 0.15f ),   // the fryer's flame
		"Pinball" => new Color( 1f, 0.3f, 0.85f ), // neon pink
		"Kraken" => new Color( 0.86f, 0.66f, 0.3f ), // brass
		_ => new Color( 0.3f, 1f, 0.9f ),
	};
}
