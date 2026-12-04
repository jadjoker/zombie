using Godot;

/// <summary>
/// The ally spider's brain (--allyai): follows a walking and a running robot (how far behind, how long in the line of
/// fire, stuck, teleports), keeps lively when the robot stands still, and fights a pack of crabs around the robot (how
/// soon it engages, how often it flips target, damage, laser shots). Prints numbers; checks the ones that must hold.
/// With --shots films it (needs a window).
/// </summary>
public partial class AutoTest
{
	async Task AllyAiTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		await WaitForNav();
		var (open, yaw) = OpenLane( 18f );
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		AllyCommander.KeepAlly = false;
		foreach ( var s in SeaSpider.All.Where( s => s.IsAlly ).ToList() ) s.QueueFree();
		await Wait( 0.2f );
		var ally = SeaSpider.SpawnAlly( player );
		await Wait( 1.5f );
		Check( ally is not null && IsInstanceValid( ally ), "no ally spider" );
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		var origin = player.GlobalPosition;
		// Filmed from up and behind the robot's right shoulder.
		Camera3D cam = null;
		if ( shots is not null ) { cam = new Camera3D { Name = "Ally Camera", Fov = 65f }; AddChild( cam ); cam.MakeCurrent(); }
		async Task Film( string name )
		{
			if ( cam is null ) return;
			var at = player.GlobalPosition;
			var side = ahead.Cross( Vector3.Up ).Normalized();
			cam.GlobalPosition = at - ahead * 7f + side * 4f + Vector3.Up * 6f;
			cam.LookAt( at + ahead * 2f, Vector3.Up );
			await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
			await Shot( $"ally_{name}" );
		}

		// Follow: out and back along the lane, walking then running, looking where it goes.
		foreach ( var (name, speed) in new[] { ("walk", player.WalkSpeed), ("run", player.RunSpeed) } )
		{
			float sum = 0f, worst = 0f, inSights = 0f, stuck = 0f, time = 0f;
			var teleports = 0;
			var last = ally.GlobalPosition;
			var at = 0f;
			var dir = 1f;
			var stuckFor = 0f;
			for ( var t = 0f; t < 9f; t += 1f / 60f )
			{
				at += dir * speed / 60f;
				if ( at > 17f ) { at = 17f; dir = -1f; }
				if ( at < 0f ) { at = 0f; dir = 1f; }
				var p = Nav.Closest( player, origin + ahead * at );
				player.GlobalPosition = p + Vector3.Up * 0.1f;
				player.EyeAngles = new Angles( 0f, dir > 0f ? yaw : yaw + 180f, 0f );
				await ToSignal( GetTree(), SceneTree.SignalName.PhysicsFrame );
				var d = (ally.GlobalPosition - p).Flat().Length();
				sum += d; worst = MathF.Max( worst, d ); time++;
				var look = player.EyeAngles.Forward;
				var to = (ally.GlobalPosition + Vector3.Up * 0.5f - (p + Vector3.Up * 1.6f));
				if ( to.Length() < 12f && to.Normalized().Dot( look ) > MathF.Cos( MathX.Rad( 10f ) ) ) inSights += 1f / 60f;
				var moved = (ally.GlobalPosition - last).Length();
				if ( moved > 2.5f ) teleports++;
				if ( MathF.Abs( t - 4f ) < 0.5f / 60f ) await Film( name );
				stuckFor = d > 4f && moved < 0.3f / 60f ? stuckFor + 1f / 60f : 0f;
				if ( stuckFor > 0.5f ) stuck += 1f / 60f;
				last = ally.GlobalPosition;
			}
			Check( sum / time < 5f, $"the ally spider trails too far behind a {name}ing robot ({sum / time:0.0} m)" );
			Check( stuck < 0.5f, $"the ally spider stood still while left behind ({stuck:0.0} s, {name})" );
			Check( inSights < 0.5f, $"the ally spider got in the line of fire ({inSights:0.0} s, {name})" );
			GD.Print( $"[autotest] allyai {name}: behind {sum / time:0.0} m on average, {worst:0.0} at worst, {inSights:0.0} s in the sights, {stuck:0.0} s stuck, {teleports} teleports" );
		}

		// Idle: the robot stands still; the ally shouldn't freeze or wander off.
		var still = player.GlobalPosition;
		player.EyeAngles = new Angles( 0f, yaw, 0f );
		float idleMoved = 0f, idleFar = 0f, idleSights = 0f;
		var prev = ally.GlobalPosition;
		for ( var t = 0f; t < 10f; t += 1f / 60f )
		{
			await ToSignal( GetTree(), SceneTree.SignalName.PhysicsFrame );
			idleMoved += (ally.GlobalPosition - prev).Length();
			if ( MathF.Abs( t - 6f ) < 0.5f / 60f ) await Film( "idle" );
			prev = ally.GlobalPosition;
			idleFar = MathF.Max( idleFar, (ally.GlobalPosition - still).Flat().Length() );
			var to = ally.GlobalPosition + Vector3.Up * 0.5f - (still + Vector3.Up * 1.6f);
			if ( to.Length() < 12f && to.Normalized().Dot( player.EyeAngles.Forward ) > MathF.Cos( MathX.Rad( 10f ) ) ) idleSights += 1f / 60f;
		}
		Check( idleMoved > 1f && idleFar < 7f, "the ally spider froze or wandered off while the robot stood still" );
		GD.Print( $"[autotest] allyai idle: moved {idleMoved:0.0} m in 10 s, at most {idleFar:0.0} m away, {idleSights:0.0} s in the sights" );

		// Fight: four crabs around the robot.
		var crabs = new List<JunkCrab>();
		for ( var i = 0; i < 4; i++ )
		{
			var a = MathX.Rad( yaw + 45f + i * 90f );
			var spot = Nav.Closest( player, still + new Vector3( MathF.Sin( a ), 0f, MathF.Cos( a ) ) * (5f + i * 1.5f) );
			crabs.Add( JunkCrab.Spawn( GetTree().CurrentScene, spot, 400f ) );
		}
		await Wait( 0.1f );
		var healths = crabs.Select( c => c.Health.Current ).ToArray();
		float firstHit = -1f;
		var switches = 0;
		var lasers = 0;
		Node3D lastTarget = null;
		var lastLaser = 999f;
		for ( var t = 0f; t < 12f; t += 1f / 60f )
		{
			player.GlobalPosition = still;
			await ToSignal( GetTree(), SceneTree.SignalName.PhysicsFrame );
			if ( !IsInstanceValid( ally ) ) break;
			var target = ally.AllyTarget;
			if ( target is not null && lastTarget is not null && target != lastTarget && IsInstanceValid( lastTarget ) && !((ICreature)lastTarget).IsDead ) switches++;
			if ( target is not null ) lastTarget = target;
			if ( ally.LaserTime < lastLaser - 0.05f ) lasers++;
			if ( MathF.Abs( t - 1.5f ) < 0.5f / 60f || MathF.Abs( t - 5f ) < 0.5f / 60f ) await Film( $"fight{(t < 3f ? 1 : 2)}" );
			lastLaser = ally.LaserTime;
			if ( firstHit < 0f && crabs.Where( ( c, i ) => !IsInstanceValid( c ) || c.Health.Current < healths[i] ).Any() ) firstHit = t;
		}
		var dealt = crabs.Select( ( c, i ) => IsInstanceValid( c ) ? healths[i] - c.Health.Current : healths[i] ).Sum();
		var killed = crabs.Count( c => !IsInstanceValid( c ) || c.IsDead );
		GD.Print( $"[autotest] allyai fight: first hit at {firstHit:0.0} s, {dealt:0} damage, {killed} of 4 killed, {switches} target flips, {lasers} lasers, {ally.Teleports} teleports" );
		Check( firstHit >= 0f && firstHit < 4f, "the ally spider took too long to engage" );
		Check( switches <= 3, $"the ally spider kept switching targets ({switches})" );
		foreach ( var c in crabs ) if ( IsInstanceValid( c ) ) c.QueueFree();
		await Wait( 2.5f );

		// Ranged: a lone crab 10 m off, held still: the laser goes first.
		var lone = JunkCrab.Spawn( GetTree().CurrentScene, Nav.Closest( player, still + ahead * 10f ), 5000f );
		var firedAt = -1f;
		var before = ally.LaserTime;
		for ( var t = 0f; t < SeaSpider.AllyLaserCooldown + 1.5f && firedAt < 0f; t += 1f / 60f )   // the ally waits 6.5 s between lasers (12/4)
		{
			lone.StunnedUntil = Clock.Now + 1.0;
			await ToSignal( GetTree(), SceneTree.SignalName.PhysicsFrame );
			if ( ally.LaserTime < before - 0.05f ) firedAt = t;
			if ( firedAt < 0f && ally.LaserTime > 0.4f && ally.LaserTime < 0.5f ) await Film( "ranged" );
			before = ally.LaserTime;
		}
		GD.Print( $"[autotest] allyai ranged: laser at {firedAt:0.0} s" );
		Check( firedAt >= 0f, "the ally spider didn't laser a crab 10 m off" );
		lone.QueueFree();

		// --maze: the Abyss, walking from the arrival out to two key spots through the corridors.
		if ( OS.GetCmdlineUserArgs().Contains( "--maze" ) )
		{
			AbyssArea.Go( GetTree().CurrentScene as Node3D, player );
			await Wait( 2f );
			await WaitForNav();
			ally = SeaSpider.All.FirstOrDefault( s => s.IsAlly && IsInstanceValid( s ) ) ?? SeaSpider.SpawnAlly( player );
			await Wait( 1f );
			var route = new List<Vector3>();
			var from = player.GlobalPosition;
			foreach ( var spot in AbyssKeys.Spots.Take( 2 ) )
			{
				var path = Nav.Path( player, from, Nav.Closest( player, spot ) );
				for ( var i = 1; i < path.Length; i++ )
				{
					var n = Mathf.CeilToInt( path[i - 1].DistanceTo( path[i] ) / (player.WalkSpeed / 60f) );
					for ( var k = 1; k <= n; k++ ) route.Add( path[i - 1].Lerp( path[i], k / (float)n ) );
				}
				from = route.Count > 0 ? route[^1] : from;
			}
			float sum = 0f, worst = 0f, stuck = 0f, stuckFor = 0f;
			var last = ally.GlobalPosition;
			var startPops = ally.Teleports;
			for ( var i = 0; i < route.Count; i++ )
			{
				var p = route[i];
				var next = route[Math.Min( i + 1, route.Count - 1 )];
				player.GlobalPosition = p + Vector3.Up * 0.1f;
				if ( (next - p).Flat().Length() > 0.01f ) player.EyeAngles = new Angles( 0f, MathX.Deg( MathF.Atan2( -(next - p).X, -(next - p).Z ) ), 0f );
				await ToSignal( GetTree(), SceneTree.SignalName.PhysicsFrame );
				var d = (ally.GlobalPosition - p).Flat().Length();
				sum += d; worst = MathF.Max( worst, d );
				var moved = (ally.GlobalPosition - last).Length();
				stuckFor = d > 4f && moved < 0.3f / 60f ? stuckFor + 1f / 60f : 0f;
				if ( stuckFor > 0.5f ) stuck += 1f / 60f;
				last = ally.GlobalPosition;
				if ( i == route.Count / 2 ) await Film( "maze" );
			}
			GD.Print( $"[autotest] allyai maze: {route.Count / 60f:0} s of walking, behind {sum / Math.Max( 1, route.Count ):0.0} m on average, {worst:0.0} at worst, {stuck:0.0} s stuck, {ally.Teleports - startPops} pops back" );
			Check( route.Count > 120, "no route through the Abyss" );
			Check( sum / Math.Max( 1, route.Count ) < 7f, "the ally spider fell behind in the Abyss" );
		}
		ally.QueueFree();
		Finish();
	}
}
