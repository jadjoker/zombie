using Godot;

/// <summary>
/// Atlantis's own mobs (user's design): `--charioteer`, `--philosopher`, `--turtle`. Each checks the wave director has it
/// (Atlantis only, its cap), then each move: the Charioteer's charge runs a player down and knocks them back, it crashes
/// into a wall, the whip lands, the head is weak and the chariot armour, cutting both seahorses loose leaves it on foot;
/// the Philosopher Squid hovers, jets off, its Question hurts when ignored and pops when looked at, the scrolls land,
/// Eureka heals a hurt enemy and a shot bulb stuns it; the Olympian Turtle's discus hits and leaves it soft, the torch run
/// hits and leaves fire, the shot put's ring and blast, the slap, the armoured shell and weak head. Each one dies.
/// </summary>
public partial class AutoTest
{
	/// <summary> The common start: dive skipped, spawning paused, the player invulnerable on an open lane. </summary>
	async Task<(Vector3 Open, Vector3 Ahead, Action Stand)> AtlanteanStart()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		await WaitForNav();
		var (open, yaw) = OpenLane( 16f );
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		void Stand() { player.GlobalPosition = open + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; player.EyeAngles = new Angles( -8f, yaw, 0f ); }
		Stand();
		return (open, ahead, Stand);
	}

	/// <summary> Eye angles that look from the player's eye at a point. </summary>
	static Angles LookAtFrom( Vector3 eye, Vector3 at )
	{
		var dir = (at - eye).Normalized();
		return new Angles( -MathX.Deg( MathF.Asin( Math.Clamp( dir.Y, -1f, 1f ) ) ), MathX.Deg( MathF.Atan2( -dir.X, -dir.Z ) ), 0f );
	}

	void CheckAtlantean( WaveDirector.EnemyKind kind, int max, int wanted, string name )
	{
		var d = WaveDirector.Current;
		Check( WaveDirector.Spawners.ContainsKey( kind ), $"the wave director cannot spawn the {name}" );
		Check( max == wanted && d.SpawnAtlanteans, $"the {name} is not capped at {wanted}" );
	}

	async Task CharioteerTest()
	{
		var (open, ahead, Stand) = await AtlanteanStart();
		var d = WaveDirector.Current;
		CheckAtlantean( WaveDirector.EnemyKind.Charioteer, d.MaxCharioteer, 1, "Charioteer" );
		Check( d.StingrayToWave == 30, "sting rays still come after the Abyss" );

		Charioteer Make( Vector3 at )
		{
			var c = Charioteer.Spawn( GetTree().CurrentScene, Nav.Closest( player, at ), 3000f );
			c.GlobalBasis = Shapes.LookAt( -ahead );
			return c;
		}
		var car = Make( open + ahead * 9f );
		await Wait( 0.4f );

		// A wall in the charge line: it crashes and is dazed.
		var wall = new StaticBody3D { Name = "Test Wall", CollisionLayer = Layers.World, CollisionMask = 0 };
		wall.AddChild( new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3( 6f, 4f, 0.6f ) } } );
		GetTree().CurrentScene.AddChild( wall );
		wall.GlobalTransform = new Transform3D( Shapes.LookAt( ahead ), open + ahead * 4.5f + Vector3.Up * 2f );
		Stand();
		var crashes = Charioteer.Crashes;
		car.Force( Charioteer.Act.LineUp );
		var dazed = false;
		for ( var t = 0f; t < car.LineUpTime + 1.5f; t += 0.05f ) { Stand(); dazed |= car.Doing == Charioteer.Act.Dazed; await Wait( 0.05f ); }
		GD.Print( $"[autotest] charioteer: into a wall, crashes {Charioteer.Crashes - crashes}, dazed {dazed}" );
		Check( Charioteer.Crashes > crashes && dazed, "the Charioteer did not crash into a wall in its charge line" );
		wall.QueueFree();
		await Wait( car.DazedTime + 0.3f );

		// The charge runs the player down and knocks them back.
		car.GlobalPosition = Nav.Closest( player, open + ahead * 9f );
		car.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		var hits = Charioteer.ChargeHits;
		car.Force( Charioteer.Act.LineUp );
		for ( var t = 0f; t < car.LineUpTime; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		var before = player.GlobalPosition;
		var thrown = 0f;
		for ( var t = 0f; t < 1.6f; t += 0.05f ) { thrown = MathF.Max( thrown, (player.GlobalPosition - before).Flat().Length() ); await Wait( 0.05f ); }
		GD.Print( $"[autotest] charioteer: charge, hits {Charioteer.ChargeHits - hits}, thrown {thrown:0.0} m" );
		Check( Charioteer.ChargeHits > hits, "the Charioteer's charge did not hit a player in its line" );
		Check( thrown > 1.5f, "the Charioteer's charge did not knock the player back" );
		await Wait( 2.5f );

		// The whip lands on a player in reach.
		car.Force( Charioteer.Act.Drive );
		car.GlobalPosition = Nav.Closest( player, open + ahead * 4f );
		car.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		var whips = Charioteer.WhipHits;
		car.Force( Charioteer.Act.Whip );
		for ( var t = 0f; t < 1f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] charioteer: whip hits {Charioteer.WhipHits - whips}" );
		Check( Charioteer.WhipHits > whips, "the Charioteer's whip did not land" );

		// The head is weak, the chariot armour.
		DevFlags.FreezeEnemies = true;
		car.Force( Charioteer.Act.Drive );
		float Took( int part ) { var h0 = car.Health.Current; car.ReceiveShot( part, 20f, -ahead, car.GlobalPosition + Vector3.Up, player.GlobalPosition, null, false ); return h0 - car.Health.Current; }
		var plain = Took( 1 );
		var head = Took( 0 );
		var armour = Took( 4 );
		GD.Print( $"[autotest] charioteer: plain {plain:0.0}, head {head:0.0}, chariot {armour:0.0}" );
		Check( head > plain * 1.5f, "the Charioteer's head is not a weak spot" );
		Check( armour < plain * 0.6f && armour > 0f, "the chariot is not armour" );

		// Both seahorses cut loose: it crashes and fights on foot.
		var cut = car.Health.MaxHealth * car.HorseShare * 1.2f;
		car.ReceiveShot( 2, cut, -ahead, car.HorseAt( 0 ), player.GlobalPosition, null, false );
		car.ReceiveShot( 3, cut, -ahead, car.HorseAt( 1 ), player.GlobalPosition, null, false );
		DevFlags.FreezeEnemies = false;
		await Wait( car.CrashTime + 0.4f );
		GD.Print( $"[autotest] charioteer: horses lost {Charioteer.HorsesLost}, on foot {car.OnFoot}, doing {car.Doing}" );
		Check( car.OnFoot && !car.IsDead, "cutting both seahorses loose did not leave the Charioteer on foot" );
		Check( car.Doing is Charioteer.Act.OnFoot or Charioteer.Act.Pinch or Charioteer.Act.Whip, "the Charioteer did not fight on foot after its crash" );

		car.ReceiveShot( 1, 99999f, ahead, car.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.3f );
		Check( Charioteer.All.Count == 0, "the Charioteer is still there after it died" );
		Done();
	}

	async Task PhilosopherTest()
	{
		var (open, ahead, Stand) = await AtlanteanStart();
		var d = WaveDirector.Current;
		CheckAtlantean( WaveDirector.EnemyKind.Philosopher, d.MaxPhilosopher, 1, "Philosopher Squid" );
		var squid = PhilosopherSquid.Spawn( GetTree().CurrentScene, open + ahead * 12f + Vector3.Up * 4f, 2000f );
		for ( var t = 0f; t < 2f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }

		// It hovers over the ground.
		var over = squid.GlobalPosition.Y - Sculpt.FloorBelow( squid, squid.GlobalPosition, 30f );
		GD.Print( $"[autotest] philosopher: hovering {over:0.0} m up, {(squid.GlobalPosition - open).Flat().Length():0.0} m off" );
		Check( over > 1.8f && over < 7f, "the Philosopher Squid does not hover 3 to 5 m up" );

		// Too close: it jets away.
		var jets = PhilosopherSquid.Jets;
		var volleys = PhilosopherSquid.ScrollsThrown;
		squid.GlobalPosition = open + ahead * 3f + Vector3.Up * 4f;
		for ( var t = 0f; t < 1.3f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		var off = (squid.GlobalPosition - open).Flat().Length();
		var up = squid.GlobalPosition.Y - Sculpt.FloorBelow( squid, squid.GlobalPosition, 30f );
		GD.Print( $"[autotest] philosopher: jets {PhilosopherSquid.Jets - jets}, now {off:0.0} m off and {up:0.0} m up, {squid.Doing}, scrolls {PhilosopherSquid.ScrollsThrown - volleys}" );
		Check( PhilosopherSquid.Jets > jets && off > 5f, "the Philosopher Squid did not jet away from a close player" );
		// Playtest 12/2: it goes up as well as back, and counters with a volley rather than only backing off.
		Check( up > 6f, $"the Philosopher Squid did not rise on its jet ({up:0.0} m up)" );
		Check( squid.Doing == PhilosopherSquid.Act.Scrolls || PhilosopherSquid.ScrollsThrown > volleys, "the Philosopher Squid did not counter with a volley after its jet" );
		squid.GlobalPosition = open + ahead * 12f + Vector3.Up * 4f;
		await Wait( 0.5f );

		// The Question ignored: it hurts.
		var unanswered = PhilosopherSquid.Unanswered;
		squid.Force( PhilosopherSquid.Act.Question );
		await Wait( 0.2f );
		var mark = squid.GetNodeOrNull<Label3D>( "Question Mark" );
		var shown = mark is { Visible: true } && mark.Text == "?";
		var side = MathX.Deg( MathF.Acos( Math.Clamp( (squid.QuestionAt - player.GlobalPosition).Flat().SafeNormal().Dot( ahead ), -1f, 1f ) ) );
		for ( var t = 0f; t < squid.QuestionTime + 0.5f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] philosopher: question shown {shown}, {side:0} degrees off the view, unanswered {PhilosopherSquid.Unanswered - unanswered}" );
		Check( shown, "no \"?\" showed for the Question" );
		Check( side > 35f && side < 85f, "the \"?\" was not off to the side of the view" );
		Check( PhilosopherSquid.Unanswered > unanswered, "an ignored Question did not hurt" );
		await Wait( 0.5f );

		// The Question looked at: it pops.
		var answered = PhilosopherSquid.Answered;
		unanswered = PhilosopherSquid.Unanswered;
		squid.Force( PhilosopherSquid.Act.Question );
		for ( var t = 0f; t < squid.QuestionTime; t += 0.05f )
		{
			Stand();
			player.EyeAngles = LookAtFrom( player.GlobalPosition + Vector3.Up * 1.6f, squid.QuestionAt );
			await Wait( 0.05f );
			if ( squid.Doing != PhilosopherSquid.Act.Question ) break;
		}
		GD.Print( $"[autotest] philosopher: looked at, answered {PhilosopherSquid.Answered - answered}, unanswered {PhilosopherSquid.Unanswered - unanswered}" );
		Check( PhilosopherSquid.Answered > answered && PhilosopherSquid.Unanswered == unanswered, "looking at the \"?\" did not answer the Question" );
		Stand();
		await Wait( 0.5f );

		// Scroll Volley: three scrolls, they land.
		squid.GlobalPosition = open + ahead * 10f + Vector3.Up * 4f;
		var thrown = PhilosopherSquid.ScrollsThrown;
		var scrollHits = PhilosopherSquid.ScrollHits;
		squid.Force( PhilosopherSquid.Act.Scrolls );
		for ( var t = 0f; t < 3f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] philosopher: scrolls {PhilosopherSquid.ScrollsThrown - thrown}, hits {PhilosopherSquid.ScrollHits - scrollHits}" );
		Check( PhilosopherSquid.ScrollsThrown - thrown >= PhilosopherSquid.ScrollCount, "the Philosopher Squid did not throw three scrolls" );
		Check( PhilosopherSquid.ScrollHits > scrollHits, "no scroll landed on the player" );

		// Eureka heals a hurt enemy near it.
		var patient = MantisShrimp.Spawn( GetTree().CurrentScene, Nav.Closest( player, squid.GlobalPosition ), 1000f );
		await Wait( 0.3f );
		patient.ReceiveShot( 1, 500f, ahead, patient.GlobalPosition + Vector3.Up, player.GlobalPosition, null, false );
		var hurt = patient.Health.Current;
		var heals = PhilosopherSquid.EurekaHeals;
		squid.Force( PhilosopherSquid.Act.Eureka );
		await Wait( squid.EurekaTime + 0.3f );
		GD.Print( $"[autotest] philosopher: eureka heals {PhilosopherSquid.EurekaHeals - heals}, patient {hurt:0} to {patient.Health.Current:0}" );
		Check( PhilosopherSquid.EurekaHeals > heals && patient.Health.Current > hurt + 100f, "Eureka did not heal a hurt enemy" );
		patient.ReceiveShot( 1, 99999f, ahead, patient.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.5f );

		// Shooting the bulb stuns it, and it takes more.
		DevFlags.FreezeEnemies = true;
		float Took( int part ) { var h0 = squid.Health.Current; squid.ReceiveShot( part, 20f, ahead, squid.GlobalPosition + Vector3.Up, player.GlobalPosition, null, false ); return h0 - squid.Health.Current; }
		squid.Force( PhilosopherSquid.Act.Drift );
		var plain = Took( 1 );
		var eyes = Took( 2 );
		DevFlags.FreezeEnemies = false;
		var pops = PhilosopherSquid.EurekaPops;
		heals = PhilosopherSquid.EurekaHeals;
		squid.Force( PhilosopherSquid.Act.Eureka );
		await Wait( 0.3f );
		squid.ReceiveShot( 3, squid.Health.MaxHealth * squid.EurekaShare * 1.3f, ahead, squid.BulbAt, player.GlobalPosition, null, false );
		await Wait( 0.1f );
		var stunned = Took( 1 );
		GD.Print( $"[autotest] philosopher: plain {plain:0.0}, eyes {eyes:0.0}, bulb pops {PhilosopherSquid.EurekaPops - pops}, stunned {stunned:0.0}" );
		Check( eyes > plain * 1.5f, "the Philosopher Squid's eyes are not a weak spot" );
		Check( PhilosopherSquid.EurekaPops > pops && squid.Doing == PhilosopherSquid.Act.Stunned, "shooting the bulb did not stop Eureka" );
		Check( stunned > plain * 1.3f, "the Philosopher Squid did not take more while stunned" );
		await Wait( squid.EurekaTime );
		Check( PhilosopherSquid.EurekaHeals == heals, "a popped Eureka still healed" );

		squid.ReceiveShot( 1, 99999f, ahead, squid.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.3f );
		Check( PhilosopherSquid.All.Count == 0, "the Philosopher Squid is still there after it died" );
		Done();
	}

	async Task TurtleTest()
	{
		var (open, ahead, Stand) = await AtlanteanStart();
		var d = WaveDirector.Current;
		CheckAtlantean( WaveDirector.EnemyKind.Turtle, d.MaxTurtle, 2, "Olympian Turtle" );

		OlympianTurtle Make( Vector3 at )
		{
			var t = OlympianTurtle.Spawn( GetTree().CurrentScene, Nav.Closest( player, at ), 3000f );
			t.GlobalBasis = Shapes.LookAt( -ahead );
			return t;
		}
		var turtle = Make( open + ahead * 8f );
		await Wait( 0.4f );
		float Took( int part ) { var h0 = turtle.Health.Current; turtle.ReceiveShot( part, 20f, -ahead, turtle.GlobalPosition + Vector3.Up, player.GlobalPosition, null, false ); return h0 - turtle.Health.Current; }

		// Shell on: armour; the head is weak.
		DevFlags.FreezeEnemies = true;
		var plain = Took( 2 );
		var shellOn = Took( 1 );
		var head = Took( 0 );
		DevFlags.FreezeEnemies = false;

		// The discus: out through the player and back; with its shell off it takes more.
		Stand();
		var discusHits = OlympianTurtle.DiscusHits;
		var catches = OlympianTurtle.Catches;
		turtle.Force( OlympianTurtle.Act.Discus );
		for ( var t = 0f; t < turtle.DiscusWindup; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		var soft = 0f;
		for ( var t = 0f; t < turtle.DiscusFlight + 0.4f; t += 0.05f )
		{
			if ( soft == 0f && t > 0.5f && turtle.ShellOff ) soft = Took( 2 );
			await Wait( 0.05f );
		}
		GD.Print( $"[autotest] turtle: discus hits {OlympianTurtle.DiscusHits - discusHits}, caught {OlympianTurtle.Catches - catches}, plain {plain:0.0}, shell {shellOn:0.0}, head {head:0.0}, shell off {soft:0.0}" );
		Check( OlympianTurtle.DiscusHits > discusHits, "the discus did not hit the player" );
		Check( OlympianTurtle.Catches > catches, "the discus did not come back" );
		Check( shellOn < plain * 0.5f && shellOn > 0f, "the Olympian Turtle's shell is not armour" );
		Check( head > plain * 1.5f, "the Olympian Turtle's head is not a weak spot" );
		Check( soft > plain * 1.3f, "the Olympian Turtle did not take more with its shell off" );
		await Wait( 1f );

		// The torch run: it hits the player and leaves Greek fire.
		turtle.GlobalPosition = Nav.Closest( player, open + ahead * 8f );
		turtle.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		var torchHits = OlympianTurtle.TorchHits;
		turtle.Force( OlympianTurtle.Act.Torch );
		for ( var t = 0f; t < turtle.TorchWindup; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		await Wait( turtle.TorchTime );
		var fires = GetTree().CurrentScene.GetChildren().OfType<GreekFire>().Count();
		GD.Print( $"[autotest] turtle: torch hits {OlympianTurtle.TorchHits - torchHits}, fires {fires}" );
		Check( OlympianTurtle.TorchHits > torchHits, "the torch run did not hit the player" );
		Check( fires >= 3, "the torch run left no trail of fire" );
		await Wait( 1f );

		// The shot put: a ring marks the landing, then it lands on the player.
		turtle.GlobalPosition = Nav.Closest( player, open + ahead * 10f );
		turtle.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		var putHits = OlympianTurtle.ShotPutHits;
		turtle.Force( OlympianTurtle.Act.ShotPut );
		await Wait( 0.3f );
		var ring = turtle.GetNodeOrNull<MeshInstance3D>( "Shot Put Ring" ) is { Visible: true };
		for ( var t = 0f; t < turtle.ShotPutWindup + turtle.ShotPutFlight + 0.3f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		GD.Print( $"[autotest] turtle: shot put ring {ring}, hits {OlympianTurtle.ShotPutHits - putHits}" );
		Check( ring, "no ring marked where the shot put would land" );
		Check( OlympianTurtle.ShotPutHits > putHits, "the shot put did not land on the player" );
		await Wait( 0.8f );

		// The slap close up.
		turtle.GlobalPosition = Nav.Closest( player, open + ahead * 1.8f );
		turtle.GlobalBasis = Shapes.LookAt( -ahead );
		Stand();
		var slaps = OlympianTurtle.Slaps;
		turtle.Force( OlympianTurtle.Act.Slap );
		for ( var t = 0f; t < 0.9f; t += 0.05f ) { Stand(); await Wait( 0.05f ); }
		Check( OlympianTurtle.Slaps > slaps, "the Olympian Turtle's slap did not land" );

		turtle.ReceiveShot( 2, 99999f, ahead, turtle.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.3f );
		Check( OlympianTurtle.All.Count == 0, "the Olympian Turtle is still there after it died" );
		Done();
	}
}
