using Godot;

/// <summary>
/// The model viewer (dev menu, Enemies, Model viewer): every model in the game (ModelCatalogue) put on a clear lane
/// of sand in front of the robot, in the game's own light and shaders, and a panel to pick the model, its variant and its
/// moves. The camera is a free noclip fly cam by default (user's ask: drag to look, WASD to fly, Q/E or Ctrl/Space down and
/// up, Shift fast, wheel sets the speed), with the old orbit camera a button away; creatures start held still (user's ask),
/// a move frees them for its length. Waves stop and the robot can't be hurt while it is open; Esc or Close puts everything back.
/// </summary>
public partial class ModelViewer : CanvasLayer
{
	public static ModelViewer Instance { get; private set; }
	public static bool IsOpen => Instance is not null && IsInstanceValid( Instance );

	PlayerController player;
	ModelCatalogue.Stage stage;
	ModelCatalogue.Entry entry;
	int variant;
	Node3D subject;
	bool owned;
	ModelCatalogue.Group group = ModelCatalogue.Group.Enemy;
	string message = "";

	// What opening changed, put back on close.
	(Vector3 Position, Angles Angles) savedSpot;
	bool savedPaused, savedInvulnerable, savedThird, savedInput, savedLook, savedFreeze, savedHideWeapon, savedKeepAlly, hadAlly;
	RobotClass savedRobot;
	readonly List<CanvasLayer> hidden = new();
	HashSet<Node> before;

	// The orbit camera.
	float yaw = 0.6f, pitch = 0.25f, distance = 6f;
	// The free camera (the default): where it is, where it looks, how fast it flies.
	bool orbit, looking;
	Vector3 flyAt;
	float flyYaw, flyPitch, flySpeed = 8f;
	Vector3 target, pan;
	bool turntable, follow = true, dragging, panning, touched;
	double reframeAt;
	int reframes;
	double boundsAt;
	Vector3 boundsCentre;
	float boundsRadius = 1f;

	VBoxContainer list, detail;
	HFlowContainer groupRow;
	Label hint;

	public static void Show( PlayerController controller )
	{
		if ( IsOpen || controller is null || controller.GetTree().CurrentScene is not Node3D level ) return;
		var viewer = new ModelViewer { player = controller };
		level.AddChild( viewer );
	}

	public override void _Ready()
	{
		Instance = this;
		Name = "ModelViewer";
		Layer = 45;
		ProcessMode = ProcessModeEnum.Always;
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		savedSpot = (player.GlobalPosition, player.EyeAngles);
		savedPaused = WaveDirector.Current?.SpawningPaused ?? true;
		savedInvulnerable = survivor.Health.Invulnerable;
		savedThird = player.ThirdPerson;
		savedInput = player.UseInputControls;
		savedLook = player.UseLookControls;
		savedFreeze = DevFlags.FreezeEnemies;
		savedHideWeapon = DevFlags.HideWeapon;
		DevFlags.HideWeapon = true;   // the first person gun would sit in front of the orbit camera
		savedRobot = RobotClass.Current;
		// The ally spider follows the robot into every shot: sent away while the viewer is open.
		savedKeepAlly = AllyCommander.KeepAlly;
		hadAlly = SeaSpider.All.Any( a => a.IsAlly );
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( a => a.IsAlly ).ToList() ) ally.QueueFree();
		before = new HashSet<Node>( Creature.Everyone );
		if ( WaveDirector.Current is { } d ) d.SpawningPaused = true;
		survivor.Health.Invulnerable = true;
		player.UseInputControls = false;
		player.UseLookControls = false;
		DevFlags.FreezeEnemies = false;
		Input.MouseMode = Input.MouseModeEnum.Visible;
		foreach ( var layer in GetTree().Root.FindChildren( "*", "CanvasLayer", true, false ).OfType<CanvasLayer>() )
			if ( layer != this && layer.Name != "DevMenu" && layer.Visible ) { layer.Visible = false; hidden.Add( layer ); }

		var (spot, lane) = OpenLane( player, 16f );
		var ahead = new Vector3( -MathF.Sin( MathX.Rad( lane ) ), 0f, -MathF.Cos( MathX.Rad( lane ) ) );
		stage = new ModelCatalogue.Stage { Level = GetTree().CurrentScene as Node3D, Player = player, Spot = spot, Ahead = ahead, Right = ahead.Cross( Vector3.Up ) };
		PlacePlayer();
		player.CameraOverride = _ => CameraTransform();
		BuildUi();
		Select( ModelCatalogue.All.First( e => e.Group == group ), 0 );
	}

	/// <summary> Puts everything back: the models it made go, the robot returns where it was. </summary>
	public void Close()
	{
		if ( !IsInstanceValid( this ) || IsQueuedForDeletion() ) return;
		ClearStage();
		Engine.TimeScale = 1f;
		DevFlags.FreezeEnemies = savedFreeze;
		DevFlags.HideWeapon = savedHideWeapon;
		if ( RobotClass.Current != savedRobot ) RobotClass.Pick( savedRobot, player );
		if ( IsInstanceValid( player ) )
		{
			player.CameraOverride = null;
			player.ThirdPerson = savedThird;
			player.UseInputControls = savedInput;
			player.UseLookControls = savedLook;
			player.GlobalPosition = savedSpot.Position;
			player.Velocity = Vector3.Zero;
			player.EyeAngles = savedSpot.Angles;
			player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = savedInvulnerable;
		}
		if ( WaveDirector.Current is { } d ) d.SpawningPaused = savedPaused;
		AllyCommander.KeepAlly = savedKeepAlly;
		if ( hadAlly && IsInstanceValid( player ) ) SeaSpider.SpawnAlly( player );
		foreach ( var layer in hidden ) if ( IsInstanceValid( layer ) ) layer.Visible = true;
		Input.MouseMode = Input.MouseModeEnum.Captured;
		Instance = null;
		QueueFree();
	}

	public override void _ExitTree()
	{
		if ( Instance == this ) Instance = null;
	}

	void PlacePlayer()
	{
		player.GlobalPosition = stage.Spot + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		player.EyeAngles = new Angles( 0f, MathX.Deg( MathF.Atan2( -stage.Ahead.X, -stage.Ahead.Z ) ), 0f );
	}

	/// <summary> A navmesh spot near the area's middle with nothing solid for `length` metres ahead (as the tests use). </summary>
	public static (Vector3 Spot, float Yaw) OpenLane( PlayerController player, float length )
	{
		var space = player.GetWorld3D().DirectSpaceState;
		foreach ( var r in new[] { 2f, 6f, 10f, 14f } )
			for ( var i = 0; i < 12; i++ )
			{
				var a = i / 12f * MathF.Tau;
				var want = new Vector3( MathF.Cos( a ) * r, 0f, MathF.Sin( a ) * r );
				var spot = Nav.Closest( player, want );
				// No navmesh here (the ship stage bakes only round the liner): the sand itself.
				if ( spot.Flat().DistanceTo( want ) > 3f ) spot = want with { Y = SeaTerrain.HeightAt( want ) };
				for ( var k = 0; k < 16; k++ )
				{
					var yaw = k * 22.5f;
					var dir = new Vector3( -MathF.Sin( MathX.Rad( yaw ) ), 0f, -MathF.Cos( MathX.Rad( yaw ) ) );
					var side = new Vector3( -dir.Z, 0f, dir.X ) * 0.5f;
					var clear = true;
					foreach ( var o in new[] { Vector3.Zero, side, -side } )
						foreach ( var h in new[] { 0.4f, 1.2f } )
						{
							var from = spot + o + Vector3.Up * h;
							var q = PhysicsRayQueryParameters3D.Create( from, from + dir * length, Layers.World | Layers.Plant );
							if ( space.IntersectRay( q ).Count > 0 ) clear = false;
						}
					if ( clear ) return (spot, yaw);
				}
			}
		return (Nav.Closest( player, Vector3.Zero ), 0f);
	}

	/// <summary> The box round a model's visible meshes, the far tenth left out (beams and warning marks hang off some). </summary>
	public static (Vector3 Centre, float Radius) BoundsOf( Node3D root )
	{
		var boxes = new List<(Aabb Box, float Reach)>();
		foreach ( var n in root.FindChildren( "*", "MeshInstance3D", true, false ).Prepend( root ) )
		{
			if ( n is not MeshInstance3D g || !g.IsVisibleInTree() ) continue;
			var b = g.GlobalTransform * g.GetAabb();
			if ( b.Size.Length() > 120f || b.Size.Length() < 0.001f ) continue;
			boxes.Add( (b, (b.GetCenter() - root.GlobalPosition).Length() + b.Size.Length() * 0.5f) );
		}
		if ( boxes.Count == 0 ) return (root.GlobalPosition, 1.2f);
		var cut = boxes.Select( x => x.Reach ).OrderBy( r => r ).ElementAt( (int)((boxes.Count - 1) * 0.9f) );
		Aabb? box = null;
		foreach ( var (b, reach) in boxes ) if ( reach <= cut + 0.01f ) box = box is { } a ? a.Merge( b ) : b;
		var bb = box.Value;
		return (bb.GetCenter(), MathF.Max( 0.35f, bb.Size.Length() * 0.5f ));
	}

	// ---- the stage ----

	/// <summary> Everything the viewer put out since it opened goes: creatures, eel beds, its own props. </summary>
	void ClearStage()
	{
		DevFlags.FreezeEnemies = false;
		if ( owned && subject is not null && IsInstanceValid( subject ) && subject is not Creature ) { subject.GetParent()?.RemoveChild( subject ); subject.QueueFree(); }
		foreach ( var c in Creature.Everyone.ToList() )
			if ( IsInstanceValid( c ) && !before.Contains( c ) && !(c is SeaSpider s && s.IsAlly) ) { c.GetParent()?.RemoveChild( c ); c.QueueFree(); }
		foreach ( var bed in EelBed.All.ToList() ) if ( IsInstanceValid( bed ) ) bed.QueueFree();
		subject = null;
		owned = false;
	}

	void Select( ModelCatalogue.Entry e, int v )
	{
		ClearStage();
		entry = e;
		variant = v;
		message = "";
		if ( group != e.Group && groupRow is not null ) { group = e.Group; RestyleGroups( groupRow ); }
		if ( e.Robot is not null )
		{
			RobotClass.Pick( e.Robot, player );
			PlacePlayer();
			player.ThirdPerson = true;
			subject = player.FindChild( "Survivor Rig", true, false ) as Node3D;
		}
		else
		{
			if ( RobotClass.Current != savedRobot ) RobotClass.Pick( savedRobot, player );
			player.ThirdPerson = showRobot;
			PlacePlayer();
			if ( e.Area >= 0 && SeaTerrain.Area != e.Area )
				message = "Only in the Abyss: its hub and roof are part of the fight. Dev menu, World, Waves, Teleport to the Abyss, then open the viewer there.";
			else if ( e.Variants.Length > 0 )
			{
				var pick = e.Variants[Math.Clamp( v, 0, e.Variants.Length - 1 )];
				subject = pick.Spawn( stage );
				owned = pick.Owned;
				if ( subject is null ) message = "None of these in this area.";
			}
			// Held still to look at (user's ask); a move or Free lets it go.
			if ( e.Group != ModelCatalogue.Group.Prop ) DevFlags.FreezeEnemies = true;
		}
		boundsAt = 0;
		ResetCamera();
		reframeAt = Clock.Real + 1.5;
		reframes = 0;   // some arrive (a whirlpool, rising from the sand): frame them again once they are in
		touched = false;
		BuildDetail();
		BuildList();
	}

	void Respawn() => Select( entry, variant );

	// Testing aids.
	public void TestSelect( ModelCatalogue.Entry e, int v ) => Select( e, v );
	public void TestMove( ModelCatalogue.Move m ) => RunMove( m );
	public Node3D TestSubject => subject;
	public string TestMessage => message;
	public bool TestOrbit => orbit;
	public Transform3D TestCamera => CameraTransform();
	public void TestFly( Vector3 by ) { flyAt += by; touched = true; }

	// ---- the camera ----

	void ResetCamera()
	{
		pan = Vector3.Zero;
		if ( subject is not null && IsInstanceValid( subject ) ) (boundsCentre, boundsRadius) = BoundsOf( subject );
		else (boundsCentre, boundsRadius) = (stage.Spot + stage.Ahead * 6f + Vector3.Up, 1.5f);
		target = boundsCentre;
		var fov = MathX.Rad( player.Camera?.Fov ?? 75f );
		distance = MathF.Max( entry?.MinDistance ?? 1.1f, boundsRadius / MathF.Sin( fov * 0.35f ) * 1.1f );
		// Three-quarter on, from the side the model faces.
		var face = subject is not null && IsInstanceValid( subject ) ? -subject.GlobalBasis.Z : -stage.Ahead;
		yaw = MathF.Atan2( face.X, face.Z ) + 0.7f;
		pitch = 0.22f;
		// The free camera starts where the orbit one would frame it.
		var start = OrbitTransform();
		var look = -start.Basis.Z;
		flyAt = start.Origin;
		flyYaw = MathF.Atan2( -look.X, -look.Z );
		flyPitch = MathF.Asin( Math.Clamp( look.Y, -1f, 1f ) );
		flySpeed = Math.Clamp( boundsRadius * 2f, 3f, 60f );
	}

	Basis FlyBasis => new Basis( Vector3.Up, flyYaw ) * new Basis( Vector3.Right, flyPitch );

	Transform3D CameraTransform() => orbit ? OrbitTransform() : new Transform3D( FlyBasis, flyAt );

	Transform3D OrbitTransform()
	{
		var dir = new Vector3( MathF.Sin( yaw ) * MathF.Cos( pitch ), MathF.Sin( pitch ), MathF.Cos( yaw ) * MathF.Cos( pitch ) );
		var at = target + pan;
		var from = at + dir * distance;
		return new Transform3D( Basis.LookingAt( (at - from).Normalized(), Vector3.Up ), from );
	}

	public override void _Process( double delta )
	{
		var dt = (float)(delta / MathF.Max( 0.0001f, (float)Engine.TimeScale ));   // real time: the camera ignores the speed setting
		if ( !IsInstanceValid( player ) ) { Close(); return; }
		if ( Input.MouseMode != Input.MouseModeEnum.Visible && !robotMove && !looking ) Input.MouseMode = Input.MouseModeEnum.Visible;
		if ( !orbit ) Fly( dt );
		if ( turntable ) yaw += dt * 0.45f;
		// Framed again 1.5 and 4 s in (some rise from the sand or come through a whirlpool), unless the camera was moved.
		if ( reframeAt > 0 && Clock.Real > reframeAt )
		{
			reframeAt = reframes++ == 0 ? Clock.Real + 2.5 : 0;
			if ( !touched ) { var keep = (yaw, pitch); ResetCamera(); (yaw, pitch) = keep; }
		}
		if ( follow && subject is not null && IsInstanceValid( subject ) )
		{
			if ( Clock.Real - boundsAt > 0.2 ) { boundsAt = Clock.Real; boundsCentre = BoundsOf( subject ).Centre; }
			target = target.Lerp( boundsCentre, 1f - MathF.Exp( -dt * 4f ) );
		}
		hint.Text = message != "" ? message : orbit ? "Drag to turn · wheel to zoom · right drag to pan · Esc to close"
			: "Drag to look · WASD to fly · Q/E down, up · Shift fast · wheel sets speed · Esc to close";
	}

	/// <summary> The free camera: flies where it looks, straight through anything (noclip). </summary>
	void Fly( float dt )
	{
		if ( robotMove ) return;
		var move = Vector3.Zero;
		if ( Input.IsPhysicalKeyPressed( Key.W ) ) move += Vector3.Forward;
		if ( Input.IsPhysicalKeyPressed( Key.S ) ) move += Vector3.Back;
		if ( Input.IsPhysicalKeyPressed( Key.A ) ) move += Vector3.Left;
		if ( Input.IsPhysicalKeyPressed( Key.D ) ) move += Vector3.Right;
		var up = 0f;
		if ( Input.IsPhysicalKeyPressed( Key.E ) || Input.IsPhysicalKeyPressed( Key.Space ) ) up += 1f;
		if ( Input.IsPhysicalKeyPressed( Key.Q ) || Input.IsPhysicalKeyPressed( Key.Ctrl ) ) up -= 1f;
		if ( move == Vector3.Zero && up == 0f ) return;
		var speed = flySpeed * (Input.IsPhysicalKeyPressed( Key.Shift ) ? 3.5f : 1f) * dt;
		flyAt += (FlyBasis * move.SafeNormal() + Vector3.Up * up) * speed;
		touched = true;
	}

	public override void _UnhandledInput( InputEvent e )
	{
		if ( e is InputEventMouseButton mb )
		{
			if ( !orbit )
			{
				// Free camera: any button held looks around (the mouse is hidden while it does).
				if ( mb.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle )
				{
					looking = mb.Pressed;
					Input.MouseMode = looking ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
				}
				else if ( mb.Pressed && mb.ButtonIndex == MouseButton.WheelUp ) flySpeed = MathF.Min( 200f, flySpeed * 1.2f );
				else if ( mb.Pressed && mb.ButtonIndex == MouseButton.WheelDown ) flySpeed = MathF.Max( 0.5f, flySpeed / 1.2f );
				GetViewport().SetInputAsHandled();
				return;
			}
			if ( mb.ButtonIndex == MouseButton.Left ) dragging = mb.Pressed;
			else if ( mb.ButtonIndex is MouseButton.Right or MouseButton.Middle ) panning = mb.Pressed;
			else if ( mb.Pressed && mb.ButtonIndex == MouseButton.WheelUp ) { distance = MathF.Max( 0.3f, distance * 0.9f ); touched = true; }
			else if ( mb.Pressed && mb.ButtonIndex == MouseButton.WheelDown ) { distance = MathF.Min( 400f, distance * 1.1f ); touched = true; }
			GetViewport().SetInputAsHandled();
		}
		else if ( e is InputEventMouseMotion look && looking && !orbit )
		{
			touched = true;
			flyYaw -= look.Relative.X * 0.004f;
			flyPitch = Math.Clamp( flyPitch - look.Relative.Y * 0.004f, -1.55f, 1.55f );
			GetViewport().SetInputAsHandled();
		}
		else if ( e is InputEventMouseMotion mm && (dragging || panning) )
		{
			touched = true;
			if ( dragging )
			{
				yaw -= mm.Relative.X * 0.008f;
				pitch = Math.Clamp( pitch + mm.Relative.Y * 0.006f, -1.2f, 1.45f );
			}
			else
			{
				var cam = OrbitTransform().Basis;
				pan += (-cam.X * mm.Relative.X + cam.Y * mm.Relative.Y) * distance * 0.0015f;
				follow = false;
				BuildDetail();
			}
			GetViewport().SetInputAsHandled();
		}
	}

	// ---- moves ----

	bool showRobot, robotMove;

	async void RunMove( ModelCatalogue.Move move )
	{
		if ( subject is null || !IsInstanceValid( subject ) ) return;
		var held = DevFlags.FreezeEnemies;
		DevFlags.FreezeEnemies = false;
		BuildDetail();
		move.Go( subject, stage );
		message = move.Label;
		await ToSignal( GetTree().CreateTimer( move.Seconds, processAlways: true ), SceneTreeTimer.SignalName.Timeout );
		if ( !IsInstanceValid( this ) || message != move.Label ) return;
		message = "";
		// Held still again once the move has played, if it was before.
		if ( held && subject is Creature c && IsInstanceValid( c ) && !c.IsDead ) { DevFlags.FreezeEnemies = true; BuildDetail(); }
	}

	/// <summary> A robot's own buttons, pressed for it: the weapons only work with the mouse taken, so it is for the move. </summary>
	async void RobotInput( string action, float hold, bool forward = false )
	{
		if ( robotMove ) return;
		robotMove = true;
		player.UseInputControls = true;
		Input.MouseMode = Input.MouseModeEnum.Captured;
		if ( forward ) Input.ActionPress( "forward" );
		if ( action is not null ) Input.ActionPress( action );
		await ToSignal( GetTree().CreateTimer( hold, processAlways: true ), SceneTreeTimer.SignalName.Timeout );
		if ( action is not null ) Input.ActionRelease( action );
		if ( forward ) Input.ActionRelease( "forward" );
		await ToSignal( GetTree().CreateTimer( 0.6f, processAlways: true ), SceneTreeTimer.SignalName.Timeout );
		if ( !IsInstanceValid( this ) ) return;
		player.UseInputControls = false;
		robotMove = false;
		Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	void Kill()
	{
		if ( subject is not Creature c || c.Health is not { } h || h.IsDead ) return;
		DevFlags.FreezeEnemies = false;
		h.Invulnerable = false;
		h.OnDamage( new DamageInfo { Damage = h.MaxHealth * 20f + 1e6f, Position = c.GlobalPosition, Origin = player.GlobalPosition } );
	}

	// ---- the panel ----

	static Label Text( string text, int size, Color colour )
	{
		var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		l.AddThemeFontSizeOverride( "font_size", size );
		l.AddThemeColorOverride( "font_color", colour );
		return l;
	}

	static PanelContainer Panel()
	{
		var p = new PanelContainer();
		p.AddThemeStyleboxOverride( "panel", new StyleBoxFlat { BgColor = new Color( "10141c" ) with { A = 0.9f }, BorderColor = new Color( "5fffe0" ) with { A = 0.45f }, BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10, CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 12, ContentMarginBottom = 12 } );
		return p;
	}

	void BuildUi()
	{
		var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		root.SetAnchorsPreset( Control.LayoutPreset.FullRect );
		AddChild( root );

		// The model list down the left.
		var side = Panel();
		side.AnchorLeft = 0f; side.AnchorRight = 0f; side.AnchorTop = 0f; side.AnchorBottom = 1f;
		side.OffsetLeft = 12; side.OffsetRight = 282; side.OffsetTop = 12; side.OffsetBottom = -12;
		root.AddChild( side );
		var column = new VBoxContainer();
		column.AddThemeConstantOverride( "separation", 8 );
		side.AddChild( column );
		var head = new HBoxContainer();
		column.AddChild( head );
		var title = Text( "MODEL VIEWER", 22, new Color( "5fffe0" ) );
		title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		head.AddChild( title );
		head.AddChild( DevMenu.Button( "Close", false, Close ) );
		var flow = new HFlowContainer();
		flow.AddThemeConstantOverride( "h_separation", 4 );
		flow.AddThemeConstantOverride( "v_separation", 4 );
		column.AddChild( flow );
		groupRow = flow;
		RestyleGroups( flow );
		var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		column.AddChild( scroll );
		list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		list.AddThemeConstantOverride( "separation", 4 );
		scroll.AddChild( list );
		BuildList();

		// The chosen model's name, variants and moves along the bottom.
		var bottom = Panel();
		bottom.AnchorLeft = 0f; bottom.AnchorRight = 1f; bottom.AnchorTop = 1f; bottom.AnchorBottom = 1f;
		bottom.OffsetLeft = 294; bottom.OffsetRight = -12; bottom.OffsetBottom = -12; bottom.OffsetTop = -12;
		bottom.GrowVertical = Control.GrowDirection.Begin;
		root.AddChild( bottom );
		detail = new VBoxContainer();
		detail.AddThemeConstantOverride( "separation", 8 );
		bottom.AddChild( detail );

		hint = Text( "", 15, new Color( 1, 1, 1, 0.75f ) );
		hint.AutowrapMode = TextServer.AutowrapMode.Off;
		hint.SetAnchorsPreset( Control.LayoutPreset.CenterTop );
		hint.OffsetTop = 14;
		hint.GrowHorizontal = Control.GrowDirection.Both;
		hint.AddThemeColorOverride( "font_outline_color", Colors.Black );
		hint.AddThemeConstantOverride( "outline_size", 5 );
		root.AddChild( hint );
	}

	/// <summary> The group tabs, the chosen one lit. </summary>
	void RestyleGroups( HFlowContainer flow )
	{
		foreach ( var c in flow.GetChildren() ) c.QueueFree();
		foreach ( var g in Enum.GetValues<ModelCatalogue.Group>() )
		{
			var gg = g;
			flow.AddChild( DevMenu.Button( g switch { ModelCatalogue.Group.Enemy => "Enemies", ModelCatalogue.Group.Boss => "Bosses", ModelCatalogue.Group.Robot => "Robots", ModelCatalogue.Group.Scenery => "Scenery", _ => "Props" },
				g == group, () => { group = gg; BuildList(); RestyleGroups( flow ); } ) );
		}
	}

	void BuildList()
	{
		foreach ( var c in list.GetChildren() ) c.QueueFree();
		foreach ( var e in ModelCatalogue.All.Where( e => e.Group == group ) )
		{
			var ee = e;
			var b = DevMenu.Button( e.Name, e == entry ? true : null, () => Select( ee, 0 ) );
			b.Alignment = HorizontalAlignment.Left;
			b.SetMeta( "id", e.Id );
			list.AddChild( b );
		}
	}

	void Row( Container parent, string label, Action<HFlowContainer> fill )
	{
		var row = new HBoxContainer();
		row.AddThemeConstantOverride( "separation", 8 );
		parent.AddChild( row );
		var l = Text( label, 14, new Color( 1, 1, 1, 0.55f ) );
		l.AutowrapMode = TextServer.AutowrapMode.Off;
		l.CustomMinimumSize = new Vector2( 70, 0 );
		row.AddChild( l );
		var flow = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		flow.AddThemeConstantOverride( "h_separation", 6 );
		flow.AddThemeConstantOverride( "v_separation", 6 );
		row.AddChild( flow );
		fill( flow );
	}

	void BuildDetail()
	{
		if ( detail is null ) return;
		foreach ( var c in detail.GetChildren() ) c.QueueFree();
		if ( entry is null ) return;
		var head = new HBoxContainer();
		head.AddThemeConstantOverride( "separation", 12 );
		detail.AddChild( head );
		var name = Text( entry.Name, 24, new Color( "ffc93c" ) );
		name.AutowrapMode = TextServer.AutowrapMode.Off;
		head.AddChild( name );
		var where = Text( entry.Where.ToUpperInvariant(), 13, new Color( 1, 1, 1, 0.6f ) );
		where.AutowrapMode = TextServer.AutowrapMode.Off;
		where.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
		head.AddChild( where );
		detail.AddChild( Text( entry.About, 15, new Color( 1, 1, 1, 0.85f ) ) );

		if ( entry.Variants.Length > 1 )
			Row( detail, "Variant", flow =>
			{
				for ( var i = 0; i < entry.Variants.Length; i++ )
				{
					var k = i;
					flow.AddChild( DevMenu.Button( entry.Variants[i].Label, i == variant, () => Select( entry, k ) ) );
				}
			} );

		if ( entry.Robot is not null )
			Row( detail, "Moves", flow =>
			{
				flow.AddChild( DevMenu.Button( "Walk", null, () => RobotInput( null, 2.2f, forward: true ) ) );
				flow.AddChild( DevMenu.Button( "Fire", null, () => RobotInput( "attack1", 2f ) ) );
				flow.AddChild( DevMenu.Button( "Right click", null, () => RobotInput( "attack2", 1.6f ) ) );
				flow.AddChild( DevMenu.Button( "Mouse 4 move", null, () => RobotInput( "surge", 0.1f ) ) );
				flow.AddChild( DevMenu.Button( "Axe", null, () => player.GetNode<PlayerMelee>( "PlayerMelee" ).TestSwing() ) );
				flow.AddChild( DevMenu.Button( "Next weapon", null, () =>
				{
					var inv = player.GetNode<WeaponInventory>( "WeaponInventory" );
					var i = inv.Weapons.ToList().IndexOf( inv.Current );
					inv.Select( inv.Weapons[(i + 1) % inv.Weapons.Count], force: true );
				} ) );
				flow.AddChild( DevMenu.Button( "Back to the stage", null, PlacePlayer ) );
			} );
		else
			Row( detail, "Moves", flow =>
			{
				foreach ( var m in entry.Moves ) { var mm = m; flow.AddChild( DevMenu.Button( m.Label, null, () => RunMove( mm ) ) ); }
				if ( entry.Group == ModelCatalogue.Group.Prop ) return;
				flow.AddChild( DevMenu.Button( "Free", !DevFlags.FreezeEnemies, () => { DevFlags.FreezeEnemies = false; BuildDetail(); } ) );
				flow.AddChild( DevMenu.Button( "Hold still", DevFlags.FreezeEnemies, () => { DevFlags.FreezeEnemies = true; BuildDetail(); } ) );
				flow.AddChild( DevMenu.Button( "Death", null, Kill ) );
			} );

		Row( detail, "View", flow =>
		{
			flow.AddChild( DevMenu.Button( "Respawn", null, Respawn ) );
			foreach ( var s in new[] { 0.1f, 0.25f, 0.5f, 1f } )
			{
				var speed = s;
				flow.AddChild( DevMenu.Button( $"{s:0.##}x", MathF.Abs( (float)Engine.TimeScale - s ) < 0.01f, () => { Engine.TimeScale = speed; BuildDetail(); } ) );
			}
			flow.AddChild( DevMenu.Button( "Free cam", !orbit, () => { orbit = false; turntable = false; ResetCamera(); BuildDetail(); } ) );
			flow.AddChild( DevMenu.Button( "Orbit", orbit, () => { orbit = true; ResetCamera(); BuildDetail(); } ) );
			flow.AddChild( DevMenu.Button( "Turntable", turntable, () => { turntable = !turntable; if ( turntable ) orbit = true; BuildDetail(); } ) );
			flow.AddChild( DevMenu.Button( "Follow", follow, () => { follow = !follow; if ( follow ) { pan = Vector3.Zero; orbit = true; } BuildDetail(); } ) );
			if ( entry.Robot is null )
				flow.AddChild( DevMenu.Button( "Show the robot", showRobot, () => { showRobot = !showRobot; player.ThirdPerson = showRobot; BuildDetail(); } ) );
			flow.AddChild( DevMenu.Button( "Reset camera", null, () => { ResetCamera(); follow = true; BuildDetail(); } ) );
		} );
	}
}
