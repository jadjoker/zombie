using Godot;

/// <summary>
/// --modelboard (needs a window, run with --fixed-fps 30 so each frame is a fixed step however slow the saving is):
/// every model in the game on open sand, one short loop per animation, for the art review board. Each loop is a run
/// of jpg frames under `--shots dir`/model/anim/ (every second frame, so 15 a second) and a line in manifest.tsv
/// (model, anim, label, frames). Enemies move freely and are forced through their attacks; the robot stands in third
/// person as their target, invulnerable. `--only a,b` captures just those model slugs. Tools/godot/modelboard.sh
/// runs it and turns the frames into animated webp loops.
/// </summary>
public partial class AutoTest
{
	Vector3 boardSpot, boardAhead, boardRight;
	string[] boardOnly;
	OmniLight3D boardLight;

	bool BoardWants( string slug ) => boardOnly is null || boardOnly.Contains( slug );

	async Task ModelBoardTest()
	{
		var args = OS.GetCmdlineUserArgs();
		var o = Array.IndexOf( args, "--only" );
		if ( o >= 0 && o + 1 < args.Length ) boardOnly = args[o + 1].Split( ',', StringSplitOptions.RemoveEmptyEntries );
		boardGlb = args.Contains( "--glb" );
		if ( string.IsNullOrEmpty( shots ) ) { GD.Print( "[autotest] modelboard needs --shots <dir>" ); GetTree().Quit(); return; }
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		DockHouse.Current?.SkipDive();
		WaveDirector.Current.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		await WaitForNav();
		await Wait( 0.8f );
		DevFlags.HideHud = true;
		HideCanvas();
		player.FieldOfView = 50f;
		boardLight = new OmniLight3D { LightEnergy = 1.1f, OmniRange = 12f, ShadowEnabled = false };
		GetTree().CurrentScene.AddChild( boardLight );
		SetStage();

		await BoardProps();
		await BoardShoreCreatures();
		await BoardRobots();
		await BoardAbyss();
		await WriteGlb();

		DevFlags.FreeCam = false;
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}

	void SetStage()
	{
		var (spot, yaw) = OpenLane( 16f );
		boardSpot = spot;
		boardAhead = new Vector3( -MathF.Sin( MathX.Rad( yaw ) ), 0f, -MathF.Cos( MathX.Rad( yaw ) ) );
		boardRight = boardAhead.Cross( Vector3.Up );
		PlacePlayer();
	}

	void PlacePlayer()
	{
		player.GlobalPosition = boardSpot + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		player.EyeAngles = new Angles( 0f, MathX.Deg( MathF.Atan2( -boardAhead.X, -boardAhead.Z ) ), 0f );
	}

	void HideCanvas()
	{
		foreach ( var cl in GetTree().Root.FindChildren( "*", "", true, false ).OfType<CanvasLayer>() ) cl.Visible = false;
	}

	/// <summary> Everything alive, the gore and the eel beds go, so the next model has a clean stage. </summary>
	async Task ClearStage()
	{
		await WriteGlb();
		foreach ( var c in Creature.Everyone.ToList() )
			if ( IsInstanceValid( c ) ) { c.GetParent()?.RemoveChild( c ); c.QueueFree(); }
		foreach ( var bed in EelBed.All.ToList() ) if ( IsInstanceValid( bed ) ) bed.QueueFree();
		if ( GoreSystem.Get( this ) is { } gore ) foreach ( var g in gore.Gibs.ToList() ) if ( IsInstanceValid( g ) ) g.QueueFree();
		player.Scripted = false;
		PlacePlayer();
		await Wait( 0.3f );
	}

	/// <summary> The box round a model's visible meshes: its middle and a radius that fits it on screen. </summary>
	static (Vector3 Centre, float Radius) BoundsOf( Node3D root ) => ModelViewer.BoundsOf( root );

	/// <summary>
	/// Records one loop: `seconds` of frames, every second one saved. The free camera keeps `subject` in view from
	/// `view` (a direction from it; default three-quarter on from its right), tracking it as it moves; `step` runs each
	/// frame with the time so far; `cam` overrides the camera (from, at) instead.
	/// </summary>
	async Task Rec( string model, string anim, string label, float seconds, Node3D subject, Action<float> step = null,
		Vector3? view = null, float zoom = 1f, Func<float, (Vector3 From, Vector3 At)> cam = null, float lift = 0.3f, float minDist = 1.1f )
	{
		if ( subject is not null && !IsInstanceValid( subject ) ) { GD.Print( $"[autotest] modelboard: {model}/{anim} lost its subject" ); return; }
		if ( boardGlb )
		{
			// 3D mode: only loops with a model to bake, never deaths (the model comes apart).
			subject ??= boardRig;
			if ( subject is null || anim == "death" || anim.StartsWith( "slot" ) || anim == "axe" ) return;
			await BakeFor( subject, model, anim, label, subject == boardRig );
		}
		var dir = System.IO.Path.Combine( shots, model, anim );
		System.IO.Directory.CreateDirectory( dir );
		foreach ( var old in System.IO.Directory.GetFiles( dir, "*.jpg" ) ) System.IO.File.Delete( old );
		HideCanvas();
		var (centre, radius) = subject is null ? (boardSpot, 1f) : BoundsOf( subject );
		var start = subject?.GlobalPosition ?? Vector3.Zero;
		var look = (view ?? (boardRight - boardAhead * 0.15f + Vector3.Up * lift)).Normalized();
		var vfov = MathF.Atan( MathF.Tan( MathX.Rad( player.FieldOfView ) * 0.5f ) * 9f / 16f );
		var dist = MathF.Max( minDist, radius / MathF.Sin( vfov ) * 1.05f / zoom );
		var focus = centre;
		var frames = 0;
		var total = (int)MathF.Round( seconds * 30f );
		for ( var f = 0; f < total; f++ )
		{
			var t = f / 30f;
			step?.Invoke( t );
			Vector3 from, at;
			if ( cam is not null ) (from, at) = cam( t );
			else
			{
				if ( subject is not null && IsInstanceValid( subject ) && subject.IsInsideTree() )
					focus = focus.Lerp( centre + (subject.GlobalPosition - start), f == 0 ? 1f : 0.25f );
				at = focus;
				from = focus + look * dist;
			}
			if ( cam is not null || DevFlags.FreeCam ) FreeView( from, at );
			boardLight.GlobalPosition = from + Vector3.Up * 1.5f;
			boardLight.OmniRange = MathF.Max( 8f, (from - at).Length() * 2.2f );
			await ToSignal( RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw );
			if ( f % 2 == 0 && boardGlb ) { if ( baker?.Subject == subject ) baker.Sample(); }
			else if ( f % 2 == 0 )
			{
				var image = GetViewport().GetTexture().GetImage();
				image.SaveJpg( System.IO.Path.Combine( dir, $"{frames:0000}.jpg" ), 0.88f );
				frames++;
			}
		}
		if ( !boardGlb ) System.IO.File.AppendAllText( System.IO.Path.Combine( shots, "manifest.tsv" ), $"{model}\t{anim}\t{label}\t{frames}\n" );
		GD.Print( $"[autotest] modelboard: {model}/{anim} {frames} frames" );
	}

	/// <summary> A slow turn round a still thing. </summary>
	Func<float, (Vector3, Vector3)> Orbit( Node3D thing, float seconds, float zoom = 1f, float lift = 0.35f )
	{
		var (centre, radius) = BoundsOf( thing );
		var vfov = MathF.Atan( MathF.Tan( MathX.Rad( player.FieldOfView ) * 0.5f ) * 9f / 16f );
		var dist = MathF.Max( 1.1f, radius / MathF.Sin( vfov ) * 1.05f / zoom );
		return t =>
		{
			var a = t / seconds * MathF.Tau;
			var d = (boardRight * MathF.Cos( a ) - boardAhead * MathF.Sin( a ) + Vector3.Up * lift).Normalized();
			return (centre + d * dist, centre);
		};
	}

	Node3D Spawn( WaveDirector.EnemyKind kind, float ahead, float up = 0.4f, float side = 0f, float health = 0f )
	{
		var at = Nav.Closest( player, boardSpot + boardAhead * ahead + boardRight * side ) + Vector3.Up * up;
		var n = WaveDirector.Current.SpawnAt( kind, at, boardSpot );
		if ( health > 0f && n?.GetNodeOrNull<Health>( "Health" ) is { } h ) { h.MaxHealth = health; h.Current = health; }
		return n;
	}

	void Kill( Node3D n )
	{
		if ( n is null || !IsInstanceValid( n ) || boardGlb ) return;
		var h = n.GetNodeOrNull<Health>( "Health" );
		if ( h is null || h.IsDead ) return;
		h.Invulnerable = false;
		h.OnDamage( new DamageInfo { Damage = h.MaxHealth * 20f + 1e6f, Position = n.GlobalPosition, Origin = player.GlobalPosition } );
	}

	/// <summary> The usual card for a mob: it comes in and attacks, its own forced moves, then it dies. </summary>
	async Task Mob( string slug, WaveDirector.EnemyKind kind, string move, float ahead = 7f, float up = 0.4f,
		(string Anim, string Label, Action<Node3D> Go, float Seconds)[] moves = null, float zoom = 1f, bool death = true )
	{
		if ( !BoardWants( slug ) ) return;
		await ClearStage();
		var c = Spawn( kind, ahead, up );
		if ( c is null ) { GD.Print( $"[autotest] modelboard: {slug} did not spawn" ); return; }
		if ( c.GetNodeOrNull<Health>( "Health" ) is { } h ) { h.MaxHealth = MathF.Max( h.MaxHealth, 5000f ); h.Current = h.MaxHealth; }
		await Wait( 0.6f );
		await Rec( slug, "move", move, 4f, c, zoom: zoom );
		foreach ( var (anim, label, go, seconds) in moves ?? Array.Empty<(string, string, Action<Node3D>, float)>() )
		{
			if ( !IsInstanceValid( c ) ) break;
			go( c );
			await Rec( slug, anim, label, seconds, c, zoom: zoom );
		}
		if ( death && IsInstanceValid( c ) )
		{
			Kill( c );
			await Rec( slug, "death", "Death", 3f, c, zoom: zoom * 0.55f );
		}
	}

	async Task BoardProps()
	{
		DevFlags.FreezeEnemies = true;
		boardKeep = true;
		var level = GetTree().CurrentScene as Node3D;
		if ( BoardWants( "stations" ) )
		{
			var seen = new HashSet<BuyStationKind>();
			foreach ( var st in level.FindChildren( "*", "", true, false ).OfType<BuyStation>() )
			{
				if ( st.GetParent() is not Node3D body || !seen.Add( st.Kind ) ) continue;
				await Rec( "stations", st.Kind.ToString().ToLowerInvariant(), $"{st.Kind} station", 4f, body, cam: Orbit( body, 4f ) );
			}
		}
		if ( BoardWants( "seamine" ) && SeaMine.All.FirstOrDefault() is { } mine )
			await Rec( "seamine", "idle", "Drifting on its chain", 4f, mine, cam: Orbit( mine, 4f, 1.6f ) );
		if ( BoardWants( "glowbulb" ) && level.FindChildren( "*", "", true, false ).OfType<GlowBulb>().OrderBy( b => b.GlobalPosition.DistanceTo( boardSpot ) ).FirstOrDefault() is { } bulb )
		{
			var at = bulb.GlobalPosition;
			await Rec( "glowbulb", "idle", "Drifting", 3f, boardGlb ? bulb.GetParent<Node3D>() : bulb, cam: Orbit( bulb, 6f, 0.5f ) );
			player.GlobalPosition = at + Vector3.Down * 1.2f;
			var (c, r) = BoundsOf( bulb );
			await Rec( "glowbulb", "burst", "Puffs up and bursts", 3f, null, cam: _ => (at + (boardRight - boardAhead * 0.4f).Normalized() * 6.5f, at) );
			PlacePlayer();
		}
		if ( BoardWants( "chest" ) )
		{
			var floor = Nav.Closest( player, boardSpot + boardAhead * 4f );
			var chest = TreasureChest.Place( level, floor, MathX.Deg( MathF.Atan2( boardAhead.X, boardAhead.Z ) ) );
			await Wait( 0.3f );
			var orbit = Orbit( chest, 4f, 0.9f );
			await Rec( "chest", "idle", "Treasure chest", 2f, chest, cam: t => orbit( t + 0.4f ) );
			chest.Open( player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ) );
			var (cc, cr) = BoundsOf( chest );
			await Rec( "chest", "open", "Opens", 3f, chest, cam: _ => (cc + (boardRight * 0.5f - boardAhead + Vector3.Up * 0.6f).Normalized() * cr * 4.5f, cc) );
			await WriteGlb();
			chest.QueueFree();
		}
		if ( BoardWants( "pirate_chest" ) )
		{
			var where = Nav.Closest( player, boardSpot + boardAhead * 4f ) + Vector3.Up * 0.6f;
			if ( PerkPickup.DropAt( level, player, where, PerkKind.Chest ) is { } drop )
			{
				await Wait( 0.3f );
				await Rec( "pirate_chest", "idle", "Pirate chest pickup", 3f, drop, cam: Orbit( drop, 6f, 0.8f ) );
				await WriteGlb();
				drop.QueueFree();
			}
		}
		if ( BoardWants( "teleporter" ) )
		{
			var near = Nav.Closest( player, boardSpot + boardAhead * 10f + boardRight * 5f );
			var pad = Teleporter.Spawn( level, near, exact: true );
			if ( pad is not null )
			{
				var view = near + Vector3.Up * 1.5f;
				await Rec( "teleporter", "arrive", "Zaps in", 4f, pad, cam: _ => (view + (boardRight * 0.4f - boardAhead).Normalized() * 9f + Vector3.Up * 1.5f, view) );
				await Rec( "teleporter", "idle", "Waiting", 4f, pad, cam: Orbit( pad, 4f ) );
				await WriteGlb();
				pad.GetParent()?.RemoveChild( pad );
				pad.QueueFree();
			}
		}
		await WriteGlb();
		boardKeep = false;
		DevFlags.FreezeEnemies = false;
	}

	async Task BoardShoreCreatures()
	{
		DevFlags.FreeCam = true;
		player.ThirdPerson = false;   // the robot hid the creatures it was fighting
		DevFlags.FreezeEnemies = false;
		await Mob( "crab", WaveDirector.EnemyKind.Crab, "Walk and pinch" );
		await Mob( "spider", WaveDirector.EnemyKind.Spider, "Walk and stab" );
		await Mob( "bloober", WaveDirector.EnemyKind.Bloober, "Swim and attack", up: 1.2f );
		await Mob( "squilien", WaveDirector.EnemyKind.Squilien, "Swim and ink", up: 1.5f );
		await Mob( "rockyshark", WaveDirector.EnemyKind.RockyShark, "Swim and bite", ahead: 10f, up: 1.2f );
		await Mob( "puffer", WaveDirector.EnemyKind.Puffer, "Swims in, lights its fuse, bursts", ahead: 11f, up: 1.2f, death: false );
		await Mob( "cleaner", WaveDirector.EnemyKind.Cleaner, "Swim", up: 1.2f, moves: new (string, string, Action<Node3D>, float)[]
			{ ("heal", "Heals a crab behind its ward", n => Spawn( WaveDirector.EnemyKind.Crab, 9f, 0.4f, 2f ), 5f) } );
		await Mob( "seahorse", WaveDirector.EnemyKind.Seahorse, "Swim and attack", up: 1.5f );
		await Mob( "stingray", WaveDirector.EnemyKind.Stingray, "Glide", ahead: 10f, up: 1f, moves: new (string, string, Action<Node3D>, float)[]
			{ ("flick", "Flint Flick", n => (n as Stingray)?.ForceFlick(), 3f), ("dive", "Nose dive", n => (n as Stingray)?.ForceDive(), 5f) } );
		await Mob( "angler", WaveDirector.EnemyKind.Angler, "Swim", ahead: 9f, up: 1.4f, moves: new (string, string, Action<Node3D>, float)[]
			{ ("swing", "Lantern swing", n => (n as Angler)?.ForceSwing(), 2.5f), ("chomp", "Chomp", n => (n as Angler)?.ForceChomp(), 2.5f), ("hook", "Hook and reel", n => (n as Angler)?.ForceHook(), 4f) } );
		await Mob( "shrimp", WaveDirector.EnemyKind.Shrimp, "Walk", ahead: 9f, moves: new (string, string, Action<Node3D>, float)[]
			{ ("draw", "Snap Shot", n => (n as PistolShrimp)?.Force( PistolShrimp.Act.Draw ), 3f), ("fan", "Rapid Snaps", n => (n as PistolShrimp)?.Force( PistolShrimp.Act.Fan ), 3f), ("flash", "Flash Bubble", n => (n as PistolShrimp)?.Force( PistolShrimp.Act.Charge ), 3.5f), ("overheat", "Overheat", n => (n as PistolShrimp)?.Force( PistolShrimp.Act.Overheat ), 3.5f), ("blast", "Snap Blast", n => (n as PistolShrimp)?.Force( PistolShrimp.Act.Blast ), 2.5f) } );
		await Mob( "mantis", WaveDirector.EnemyKind.Mantis, "Bounce in", moves: new (string, string, Action<Node3D>, float)[]
			{ ("combo", "One-two", n => (n as MantisShrimp)?.Force( MantisShrimp.Act.Combo ), 2.5f), ("haymaker", "Haymaker", n => (n as MantisShrimp)?.Force( MantisShrimp.Act.Haymaker ), 3f), ("guard", "Tail Coil", n => (n as MantisShrimp)?.Force( MantisShrimp.Act.Guard ), 3f), ("taunt", "Meral Spread", n => (n as MantisShrimp)?.Force( MantisShrimp.Act.Taunt ), 3f), ("burrow", "Dig In", n => (n as MantisShrimp)?.Force( MantisShrimp.Act.Burrowed ), 3.5f) } );
		await Mob( "charioteer", WaveDirector.EnemyKind.Charioteer, "Drive", ahead: 12f, moves: new (string, string, Action<Node3D>, float)[]
			{ ("charge", "Chariot Charge", n => (n as Charioteer)?.Force( Charioteer.Act.LineUp ), 4.5f), ("whip", "Whip Crack", n => (n as Charioteer)?.Force( Charioteer.Act.Whip ), 3f), ("victory", "Victory Lap", n => (n as Charioteer)?.Force( Charioteer.Act.Victory ), 3f) } );
		await Mob( "philosopher", WaveDirector.EnemyKind.Philosopher, "Hover", ahead: 12f, up: 3.5f, moves: new (string, string, Action<Node3D>, float)[]
			{ ("question", "The Question", n => (n as PhilosopherSquid)?.Force( PhilosopherSquid.Act.Question ), 3f), ("scrolls", "Scroll Volley", n => (n as PhilosopherSquid)?.Force( PhilosopherSquid.Act.Scrolls ), 3f), ("eureka", "Eureka!", n => (n as PhilosopherSquid)?.Force( PhilosopherSquid.Act.Eureka ), 3f) } );
		await Mob( "turtle", WaveDirector.EnemyKind.Turtle, "Walk", ahead: 10f, moves: new (string, string, Action<Node3D>, float)[]
			{ ("discus", "Discus Throw", n => (n as OlympianTurtle)?.Force( OlympianTurtle.Act.Discus ), 4f), ("torch", "Torch Run", n => (n as OlympianTurtle)?.Force( OlympianTurtle.Act.Torch ), 3.5f), ("shotput", "Shot Put", n => (n as OlympianTurtle)?.Force( OlympianTurtle.Act.ShotPut ), 4f) } );
		await Mob( "warden", WaveDirector.EnemyKind.Warden, "Stalk", ahead: 11f, moves: new (string, string, Action<Node3D>, float)[]
			{ ("charge", "Charge", n => (n as CaveWarden)?.Force( CaveWarden.Act.Charge, player.GlobalPosition ), 3.5f), ("clap", "Shock clap", n => (n as CaveWarden)?.Force( CaveWarden.Act.Clap, player.GlobalPosition ), 3f), ("flick", "Rubble flick", n => (n as CaveWarden)?.Force( CaveWarden.Act.Flick, player.GlobalPosition ), 3f), ("shellup", "Shell Up", n => (n as CaveWarden)?.Force( CaveWarden.Act.ShellUp, player.GlobalPosition ), 3f) } );

		// Variants: the four mermaids, the hermit crab's eight shells, the three fish swarm looks.
		if ( BoardWants( "mermaid" ) )
		{
			var kinds = new (bool Male, bool Archer, string Anim, string Label)[] { (false, false, "trident", "Trident and shield"), (false, true, "archer", "Archer"), (true, false, "merman", "Merman with trident") };
			foreach ( var (male, archer, anim, label) in kinds )
			{
				await ClearStage();
				var m = Mermaid.Spawn( GetTree().CurrentScene, Nav.Closest( player, boardSpot + boardAhead * 9f ) + Vector3.Up * 1.3f, 5000f, male, archer );
				await Wait( 0.6f );
				await Rec( "mermaid", anim, label, 4.5f, m );
			}
			if ( Mermaid.All.FirstOrDefault() is { } last ) { Kill( last ); await Rec( "mermaid", "death", "Death", 3f, last, zoom: 0.8f ); }
		}
		if ( BoardWants( "hermit" ) )
		{
			foreach ( var shell in Enum.GetValues<HermitCrab.ShellKind>() )
			{
				await ClearStage();
				var h = HermitCrab.Spawn( GetTree().CurrentScene, Nav.Closest( player, boardSpot + boardAhead * 6f ) + Vector3.Up * 0.3f, 5000f );
				h.Shell = shell;
				await Wait( 0.6f );
				await Rec( "hermit", shell.ToString().ToLowerInvariant(), $"{shell} shell", 3f, h );
			}
			if ( HermitCrab.All.OfType<HermitCrab>().FirstOrDefault() is { } hc && hc.GetNodeOrNull<Health>( "Health" ) is { } hh )
			{
				// The shell knocked off piece by piece, then the naked crab panics.
				for ( var i = 0; i < 4; i++ ) hc.ReceiveShot( 1, 400f, -boardAhead, hc.GlobalPosition + Vector3.Up * 0.5f, player.GlobalPosition, null, false );
				await Rec( "hermit", "shell_off", "Shell shot apart", 3.5f, hc );
			}
		}
		if ( BoardWants( "fish" ) )
		{
			foreach ( var theme in Enum.GetValues<FishLooks.Kind>() )
			{
				await ClearStage();
				var s = FishSwarm.SpawnHunter( GetTree().CurrentScene, boardSpot + boardAhead * 8f + Vector3.Up * 1.5f, FishLooks.Colours[(int)theme % FishLooks.Colours.Length], 50, 5000f, theme );
				await Wait( 1f );
				await Rec( "fish", theme.ToString().ToLowerInvariant(), $"{theme} swarm circling", 4f, s, view: (boardRight * 0.8f - boardAhead * 0.6f + Vector3.Up * 0.5f), zoom: 1.4f );
			}
		}
		if ( BoardWants( "eels" ) )
		{
			await ClearStage();
			var level = GetTree().CurrentScene as Node3D;
			var at = Nav.Closest( player, boardSpot + boardAhead * 2.5f );
			var bed = EelBed.Make( level, at, 3 );
			await Rec( "eels", "wake", "Dig out and sway", 4f, GardenEel.All.OrderBy( e => e.GlobalPosition.DistanceTo( at ) ).FirstOrDefault(), cam: _ => (at + (boardRight * 0.9f - boardAhead * 0.2f).Normalized() * 3.2f + Vector3.Up * 1f, at + Vector3.Up * 0.5f) );
			await Rec( "eels", "bite", "Nip at the robot", 3f, GardenEel.All.OrderBy( e => e.GlobalPosition.DistanceTo( at ) ).FirstOrDefault(), cam: _ => (at + (boardRight * 0.6f - boardAhead * 0.8f).Normalized() * 3.2f + Vector3.Up * 1f, at + Vector3.Up * 0.5f) );
		}
		if ( BoardWants( "mimic" ) )
		{
			foreach ( var look in new[] { MimicOctopus.Disguise.Mine, MimicOctopus.Disguise.Bulb, MimicOctopus.Disguise.Chest } )
			{
				await ClearStage();
				var level = GetTree().CurrentScene as Node3D;
				var floor = Nav.Closest( player, boardSpot + boardAhead * 7f );
				DevFlags.FreezeEnemies = true;
				var m = MimicOctopus.Disguised( level, floor, look, look == MimicOctopus.Disguise.Mine ? 2f : 1.4f );
				await Wait( 0.5f );
				var view = floor + Vector3.Up * 1.2f;
				(Vector3, Vector3) Cam( float t ) => (view + (boardRight * 0.9f - boardAhead * 0.5f).Normalized() * 5f + Vector3.Up * 0.8f, view);
				await Rec( "mimic", "disguise_" + look.ToString().ToLowerInvariant(), $"Hiding as a {look.ToString().ToLowerInvariant()}", 2f, m, cam: Cam );
				DevFlags.FreezeEnemies = false;
				if ( look == MimicOctopus.Disguise.Mine )
				{
					m.ForceReveal();
					await Rec( "mimic", "reveal", "Gives itself away", 3f, m, cam: Cam );
					await Rec( "mimic", "attack", "Crawls in and lashes", 5f, m, zoom: 0.7f );
				}
			}
		}

		// Bosses.
		await Boss( "mc51", WaveDirector.EnemyKind.Boss, "Float", 16f, 2.5f, new (string, string, Action<Node3D>, float)[]
		{
			("charge", "Charge", n => (n as MC61)?.ForceState( MC61.Mode.Charge ), 4f),
			("beam", "Beam", n => (n as MC61)?.ForceState( MC61.Mode.Beam ), 4f),
			("missiles", "Spin and missiles", n => (n as MC61)?.ForceState( MC61.Mode.Cards ), 5f),
			("dance", "Dance", n => (n as MC61)?.ForceState( MC61.Mode.Dance ), 4f),
		} );
		await Boss( "lighthouse", WaveDirector.EnemyKind.Lighthouse, "Scuttle", 16f, 0.4f, LighthouseHermit.Attacks.Select( a => (a, Title( a ), (Action<Node3D>)(n => (n as LighthouseHermit)?.Force( a )), 4.5f) )
			.Append( ("tower", "Tower blown", n => (n as LighthouseHermit)?.BreakTower(), 4f) ).ToArray() );
		await Boss( "kingray", WaveDirector.EnemyKind.KingRaymond, "Glide", 18f, 2f, Stingray.KingAttacks.Select( a => (Slug( a ), a, (Action<Node3D>)(n => (n as KingRaymond)?.ForceAttack( a )), 5f) ).ToArray() );
		await Boss( "davey", WaveDirector.EnemyKind.Davey, "Float", 12f, 2f, new[] { "vanish", "cannons", "sink" }.Select( a => (a, Title( a ), (Action<Node3D>)(n => (n as DaveyJones)?.ForceAttack( a )), 5f) ).ToArray(), death: false );
		await Boss( "kraken", WaveDirector.EnemyKind.Kraken, "Rise", 22f, 0f, new (string, string, Action<Node3D>, float)[]
		{
			("slam", "Tentacle slam", n => (n as Kraken)?.ForceSlam(), 5.5f),
			("ink", "Bite and ink spit", n => (n as Kraken)?.ForceInk(), 4.5f),
			("dome", "Dome shatters", n => (n as Kraken)?.BreakHelmet(), 3.5f),
		}, moveSeconds: 6f, minDist: 20f );
		await Boss( "queen", WaveDirector.EnemyKind.Queen, "Swim", 18f, 3f, MermaidQueen.Attacks.Append( "dash" ).Append( "ascend" ).Select( a => (a, Title( a ), (Action<Node3D>)(n => (n as MermaidQueen)?.Force( a )), 5f) ).ToArray() );
		await Boss( "poseidon", WaveDirector.EnemyKind.Poseidon, "Swim", 16f, 4f, new[] { "trident", "whirlpool", "seahorses", "vanish" }.Select( a => (a, Title( a ), (Action<Node3D>)(n => (n as Poseidon)?.ForceAttack( a )), 5f) ).ToArray() );
		player.ThirdPerson = false;
	}

	static string Title( string s ) => char.ToUpperInvariant( s[0] ) + s[1..];
	static string Slug( string s ) => s.ToLowerInvariant().Replace( ' ', '_' );

	async Task Boss( string slug, WaveDirector.EnemyKind kind, string move, float ahead, float up, (string Anim, string Label, Action<Node3D> Go, float Seconds)[] moves, bool death = true, float moveSeconds = 4f, float minDist = 1.1f )
	{
		if ( !BoardWants( slug ) ) return;
		await ClearStage();
		var b = Spawn( kind, ahead, up );
		if ( b is null ) { GD.Print( $"[autotest] modelboard: {slug} did not spawn" ); return; }
		await Wait( 0.8f );
		await Rec( slug, "move", move, moveSeconds, b, zoom: 0.85f, minDist: minDist );
		foreach ( var (anim, label, go, seconds) in moves )
		{
			if ( !IsInstanceValid( b ) || (b as Creature)?.IsDead == true ) break;
			PlacePlayer();
			go( b );
			await Rec( slug, anim, label, seconds, b, zoom: 0.75f, minDist: minDist );
			await Wait( 0.5f );
		}
		if ( death && IsInstanceValid( b ) )
		{
			Kill( b );
			await Rec( slug, "death", "Death burst", 5f, b, zoom: 0.6f, minDist: minDist * 1.2f );
		}
	}

	async Task BoardRobots()
	{
		DevFlags.FreeCam = false;
		DevFlags.FreezeEnemies = true;
		await ClearStage();
		foreach ( var robot in RobotClass.All )
		{
			if ( !BoardWants( robot.Id ) ) continue;
			RobotClass.Pick( robot, player );
			PlacePlayer();
			await Wait( 0.6f );
			HideCanvas();
			var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
			foreach ( var w in inventory.Weapons ) w.InfiniteAmmo = true;

			// Third person: a turn round the robot, walking, firing, its mouse 4 move.
			player.ThirdPerson = true;
			await Wait( 0.3f );
			if ( boardGlb ) boardRig = player.FindChild( "Survivor Rig", true, false ) as Node3D;
			Transform3D Around( float t, float seconds, float dist, float height )
			{
				var body = player.GlobalPosition + Vector3.Up * 1f;
				var a = 0.6f + t / seconds * MathF.Tau;
				var from = body + (boardRight * MathF.Cos( a ) - boardAhead * MathF.Sin( a )) * dist + Vector3.Up * height;
				return new Transform3D( Basis.LookingAt( (body - from).Normalized(), Vector3.Up ), from );
			}
			Transform3D Follow( float dist )
			{
				var body = player.GlobalPosition + Vector3.Up * 1f;
				var from = body + (boardRight * 0.8f + boardAhead * 0.6f).Normalized() * dist + Vector3.Up * 0.6f;
				return new Transform3D( Basis.LookingAt( (body - from).Normalized(), Vector3.Up ), from );
			}
			player.CameraOverride = t => Around( turnClock, 5f, 4.4f, 0.2f );
			await Rec( robot.Id, "turn", "Idle turnaround", 5f, null, step: t => turnClock = t );
			player.CameraOverride = _ => Follow( 4f );
			await Rec( robot.Id, "walk", "Walking", 2.5f, null, step: t => { if ( t == 0f ) Input.ActionPress( "forward" ); } );
			Input.ActionRelease( "forward" );
			PlacePlayer();
			var target = Spawn( WaveDirector.EnemyKind.Crab, 7f, 0.3f, 0f, 1_000_000f );
			await Wait( 0.4f );
			AimAt( target );
			await Rec( robot.Id, "fire3p", $"Firing the {inventory.Weapons[0].DisplayName}", 2.5f, null, step: t => { if ( t == 0f ) Input.ActionPress( "attack1" ); } );
			Input.ActionRelease( "attack1" );
			await Wait( 0.3f );
			PlacePlayer();
			AimAt( target );
			player.CameraOverride = _ => Follow( 6f );
			await Rec( robot.Id, "move4", "Mouse 4 move", 3f, null, step: t =>
			{
				if ( t == 0f ) Input.ActionPress( "surge" );
				else if ( MathF.Abs( t - 0.1f ) < 0.02f ) Input.ActionRelease( "surge" );
			} );
			Input.ActionRelease( "surge" );
			player.CameraOverride = null;
			if ( boardGlb ) { await WriteGlb(); boardRig = null; await ClearStage(); continue; }
			player.ThirdPerson = false;
			await Wait( 1.5f );
			PlacePlayer();

			// First person: each slot's main and alt fire, at the crab.
			for ( var s = 0; s < inventory.Weapons.Count; s++ )
			{
				var weapon = inventory.Weapons[s];
				inventory.Select( weapon, force: true );
				await Wait( 0.8f );
				if ( IsInstanceValid( target ) ) AimAt( target ); else target = Spawn( WaveDirector.EnemyKind.Crab, 7f, 0.3f, 0f, 1_000_000f );
				await Rec( robot.Id, $"slot{s + 1}_fire", $"{weapon.DisplayName}: left click", 2.5f, null, step: t => { if ( t == 0f ) Input.ActionPress( "attack1" ); else if ( MathF.Abs( t - 1.8f ) < 0.02f ) Input.ActionRelease( "attack1" ); } );
				Input.ActionRelease( "attack1" );
				await Wait( 0.4f );
				await Rec( robot.Id, $"slot{s + 1}_alt", $"{weapon.DisplayName}: right click", 2.5f, null, step: t => { if ( t == 0f ) Input.ActionPress( "attack2" ); else if ( MathF.Abs( t - 1.6f ) < 0.02f ) Input.ActionRelease( "attack2" ); } );
				Input.ActionRelease( "attack2" );
				await Wait( 0.6f );
			}
			if ( robot == RobotClass.RamBot )
			{
				player.GetNode<PlayerMelee>( "PlayerMelee" ).TestSwing();
				await Rec( robot.Id, "axe", "Axe swing", 1.5f, null );
			}
			await ClearStage();
		}
		RobotClass.Pick( RobotClass.RamBot, player );
		DevFlags.FreezeEnemies = false;
	}

	float turnClock;
	Node3D boardRig;   // in --glb runs, the robot's third person rig: the model its loops bake

	void AimAt( Node3D target )
	{
		if ( target is null || !IsInstanceValid( target ) ) return;
		var look = (target.GlobalPosition + Vector3.Up * 0.3f - player.Camera.GlobalPosition).Normalized();
		player.EyeAngles = new Angles( MathX.Deg( -MathF.Asin( look.Y ) ), MathX.Deg( MathF.Atan2( -look.X, -look.Z ) ), 0f );
	}

	/// <summary> The Abyss's own bosses need its hub and roof. </summary>
	async Task BoardAbyss()
	{
		if ( !BoardWants( "lanternmother" ) && !BoardWants( "leviathan" ) ) return;
		await ClearStage();
		if ( !await ToAbyss() ) return;
		HideCanvas();
		SetStage();
		boardLight.LightEnergy = 2.5f;
		DevFlags.FreeCam = true;
		player.ThirdPerson = false;
		await Boss( "lanternmother", WaveDirector.EnemyKind.LanternMother, "Comes in and circles", 14f, 4f, new[]
		{
			LanternMother.Act.LightsOut, LanternMother.Act.Lure, LanternMother.Act.Lunge, LanternMother.Act.Brood, LanternMother.Act.Hooks, LanternMother.Act.Unveil,
		}.Select( a => (Slug( a.ToString() ), a.ToString(), (Action<Node3D>)(n => (n as LanternMother)?.Force( a )), 5f) ).ToArray(), moveSeconds: 6f, minDist: 14f );
		await Boss( "leviathan", WaveDirector.EnemyKind.Leviathan, "Rams down through the skylight", 0f, 0f, new[]
		{
			Leviathan.Act.Sweep, Leviathan.Act.Song, Leviathan.Act.Swallow, Leviathan.Act.Brood, Leviathan.Act.Dive,
		}.Select( a => (Slug( a.ToString() ), a.ToString(), (Action<Node3D>)(n => (n as Leviathan)?.Force( a )), 6f) ).ToArray(), moveSeconds: 8f, minDist: 30f );
		player.ThirdPerson = false;
	}
}

/// <summary>
/// --modelviewer: the dev menu's model viewer. Opened through the menu's button, every model in the catalogue is
/// picked in turn (each enemy and boss must stand on the stage; the Abyss bosses say they need the Abyss), a move
/// runs on a few, the robots switch, and closing puts the robot, waves and camera back. With --shots, pictures.
/// </summary>
public partial class AutoTest
{
	async Task ModelViewerTest()
	{
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		await Wait( 0.6f );
		var before = player.GlobalPosition;
		var menu = GetTree().Root.FindChild( "DevMenu", true, false ) as DevMenu;
		menu.TestShow( "Enemies", "model viewer" );
		await Wait( 0.2f );
		Check( menu.TestPress( "Open the model viewer" ), "no Open the model viewer button in the dev menu" );
		await Wait( 0.5f );
		var viewer = ModelViewer.Instance;
		Check( viewer is not null, "the model viewer did not open" );
		if ( viewer is null ) { GetTree().Quit(); return; }
		Check( WaveDirector.Current.SpawningPaused, "waves were not paused in the model viewer" );
		var shown = 0;
		foreach ( var e in ModelCatalogue.All )
		{
			viewer.TestSelect( e, 0 );
			await Wait( 1.2f );
			var ok = viewer.TestSubject is not null && IsInstanceValid( viewer.TestSubject );
			if ( e.Area >= 0 && SeaTerrain.Area != e.Area ) Check( !ok && viewer.TestMessage.Contains( "Abyss" ), $"{e.Name} should say it needs the Abyss" );
			else Check( ok, $"the model viewer showed nothing for {e.Name}" );
			if ( ok ) shown++;
			if ( ok && e.Group is ModelCatalogue.Group.Enemy or ModelCatalogue.Group.Boss ) Check( DevFlags.FreezeEnemies, $"{e.Name} was not held still in the model viewer" );
			if ( e.Moves.Length > 0 && ok && e.Group == ModelCatalogue.Group.Boss )
			{
				viewer.TestMove( e.Moves[0] );
				await Wait( 1.5f );
			}
			await Shot( $"viewer_{e.Id}" );
		}
		GD.Print( $"[autotest] model viewer: {shown} of {ModelCatalogue.All.Length} models shown" );
		{
			// The free camera is the default and flies anywhere, through the sand too.
			Check( !viewer.TestOrbit, "the model viewer did not start in the free camera" );
			var from = viewer.TestCamera.Origin;
			viewer.TestFly( Vector3.Down * 40f );
			await Wait( 0.1f );
			Check( player.Camera.GlobalPosition.Y < from.Y - 39f, "the free camera did not fly" );
		}
		viewer.Close();
		await Wait( 0.4f );
		Check( !ModelViewer.IsOpen, "the model viewer did not close" );
		Check( player.GlobalPosition.DistanceTo( before ) < 0.5f, "closing the model viewer did not put the robot back" );
		Check( player.CameraOverride is null, "closing the model viewer left the camera taken" );
		Check( RobotClass.Current == RobotClass.RamBot, "closing the model viewer left another robot picked" );
		Check( !Creature.Everyone.Any( c => IsInstanceValid( c ) && !c.IsDead && c.IsEnemy ), "the model viewer left creatures behind" );

		// The Abyss bosses, in the Abyss.
		if ( await ToAbyss() )
		{
			ModelViewer.Show( player );
			await Wait( 0.5f );
			foreach ( var id in new[] { "lanternmother", "leviathan" } )
			{
				ModelViewer.Instance.TestSelect( ModelCatalogue.Find( id ), 0 );
				await Wait( 4.5f );
				Check( ModelViewer.Instance.TestSubject is { } boss && IsInstanceValid( boss ), $"the model viewer showed nothing for {id} in the Abyss" );
				await Shot( $"viewer_{id}" );
			}
			ModelViewer.Instance.Close();
			await Wait( 0.3f );
		}
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
