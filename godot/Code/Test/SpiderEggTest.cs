using Godot;

/// <summary>
/// The ally spider's egg (--egg): no spider at the start, an egg is hidden out past the middle where the robot can walk
/// to it, walking up hatches it (cracks, burst, the spider grows to full size) and the spider then follows; no second
/// egg once every robot has one; a robot without one gets a new egg in the wreck site and in the Abyss. With --shots
/// pictures of the nest and the hatching (needs a window).
/// </summary>
public partial class AutoTest
{
	async Task SpiderEggTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		await WaitForNav();
		await Wait( 2.5f );
		SeaSpider Mine() => SeaSpider.All.FirstOrDefault( s => s.IsAlly && !s.IsDead && s.OwnerPlayer == player );
		Check( Mine() is null, "the robot has a spider before finding the egg" );

		for ( var t = 0f; t < 15f && SpiderEgg.Where is null; t += 0.25f ) await Wait( 0.25f );
		Check( SpiderEgg.Where is not null, "no spider egg was hidden" );
		if ( SpiderEgg.Where is not { } egg ) return;
		var start = Nav.Closest( player, new Vector3( 0f, SeaTerrain.HeightAt( 0f, 0f ), 0f ) );
		var path = Nav.Path( player, start, egg );
		var walk = 0f;
		for ( var i = 1; i < path.Length; i++ ) walk += path[i - 1].DistanceTo( path[i] );
		var (hidden, openYaw) = SpiderEgg.Hidden( player, egg );
		GD.Print( $"[autotest] egg: {egg.Flat().Length():0} m out, a {walk:0} m walk, hidden {hidden:0.0} (of 19), number {SpiderEgg.Number}" );
		Check( egg.Flat().Length() >= SpiderEgg.MinFromMiddle - 1f, "the egg is in the open middle" );
		Check( path.Length > 0 && path[^1].DistanceTo( egg ) < 1.5f, "no way to walk to the egg" );
		Check( hidden >= 2f, $"the egg is out in the open (hidden {hidden:0.0})" );

		var open = new Vector3( MathF.Sin( openYaw ), 0f, MathF.Cos( openYaw ) );
		var side = open.Cross( Vector3.Up );
		Camera3D cam = null;
		void Look( float back, float up, Vector3 at )
		{
			if ( cam is null ) return;
			cam.GlobalPosition = egg + open * back + side * back * 0.35f + Vector3.Up * up;
			cam.LookAt( at, Vector3.Up );
		}
		if ( shots is not null )
		{
			cam = new Camera3D { Name = "Egg Camera", Fov = 55f };
			AddChild( cam );
			cam.MakeCurrent();
			// Kept away while the pictures of the nest are taken.
			player.GlobalPosition = Nav.Closest( player, egg + open * 8f ) + Vector3.Up * 0.1f;
			Look( 9f, 4f, egg + Vector3.Up * 0.4f );
			await Wait( 1.2f );
			await Shot( "egg_area" );
			Look( 1.6f, 0.7f, egg + Vector3.Up * 0.35f );
			await Wait( 0.8f );
			await Shot( "egg_nest" );
		}

		// Walk up to it.
		var stand = Nav.Closest( player, egg + open * 1.2f );
		player.GlobalPosition = stand + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		var t0 = Clock.Now;
		for ( var t = 0f; t < 2f && SpiderEgg.State == 1; t += 1f / 30f ) await Wait( 1f / 30f );
		Check( SpiderEgg.State >= 2, "walking up to the egg didn't wake it" );
		player.GlobalPosition = Nav.Closest( player, egg + open * 3.5f - side * 1.5f ) + Vector3.Up * 0.1f;
		async Task At( float s, string name )
		{
			while ( Clock.Now - t0 < s ) await Wait( 1f / 60f );
			if ( shots is not null ) await Shot( name );
		}
		Look( 1.7f, 0.6f, egg + Vector3.Up * 0.35f );
		await At( 1.3f, "egg_cracking" );
		await At( 2.0f, "egg_cracked" );
		await At( 2.5f, "egg_burst" );
		await At( 3.0f, "egg_curled" );
		var hatchling = Mine();
		Check( hatchling is not null && hatchling.Hatching, "no spider came out of the egg" );
		var small = hatchling?.Size ?? 0f;
		Look( 2.6f, 1.1f, egg + Vector3.Up * 0.4f );
		await At( 4.0f, "egg_standing" );
		Look( 4f, 2f, egg + Vector3.Up * 0.8f );
		await At( 7.5f, "egg_grown" );
		hatchling = Mine();
		GD.Print( $"[autotest] egg hatch: spider out at {small:0.00} size, now {hatchling?.Size ?? 0f:0.00} (full 1.15), hatching {hatchling?.Hatching}, unlocked {AllyCommander.Of( player )?.Unlocked}" );
		Check( hatchling is not null && !hatchling.Hatching && MathF.Abs( hatchling.Size - 1.15f ) < 0.01f, "the spider didn't grow to full size" );
		Check( small < 0.7f, "the spider came out full size" );
		Check( AllyCommander.Of( player ) is { Unlocked: true }, "the robot's spider isn't kept" );
		if ( cam is not null ) { cam.QueueFree(); cam = null; player.Camera?.MakeCurrent(); }

		// It follows, and it's kept: lost, it comes back.
		player.GlobalPosition = Nav.Closest( player, egg + open * 10f ) + Vector3.Up * 0.1f;
		var away = Mine() is { } m0 ? m0.GlobalPosition.DistanceTo( player.GlobalPosition ) : 999f;
		await Wait( 6f );
		var follow = Mine() is { } m ? m.GlobalPosition.DistanceTo( player.GlobalPosition ) : 999f;
		GD.Print( $"[autotest] egg follow: {away:0.0} m from the robot, {follow:0.0} m after 6 s, at {Mine()?.GlobalPosition}, robot {player.GlobalPosition}" );
		Check( follow < 7f || follow < away - 5f, "the hatched spider doesn't follow" );
		Mine()?.QueueFree();
		await Wait( 3f );
		Check( Mine() is not null, "a lost spider doesn't come back" );
		var number = SpiderEgg.Number;
		await Wait( 8f );
		Check( SpiderEgg.Number == number, "a second egg was hidden with every robot holding a spider" );

		if ( OS.GetCmdlineUserArgs().Contains( "--quick" ) ) return;
		// A robot without a spider: a new egg in each new area.
		var level = GetTree().CurrentScene as Node3D;
		foreach ( var (name, go) in new (string, Action)[] { ("wreck", () => AreaTwo.Go( level, player )), ("Abyss", () => AbyssArea.Go( level, player )) } )
		{
			AllyCommander.Of( player ).Unlocked = false;
			foreach ( var s in SeaSpider.All.Where( s => s.IsAlly ).ToList() ) s.QueueFree();
			var before = SpiderEgg.Number;
			go();
			await Wait( 1f );
			await WaitForNav();
			for ( var t = 0f; t < 20f && SpiderEgg.Number == before; t += 0.25f ) await Wait( 0.25f );
			var at = SpiderEgg.Where;
			var from = Nav.Closest( player, SpiderEgg.Middle );
			var mine = Nav.Closest( player, player.GlobalPosition );
			GD.Print( $"[autotest] egg {name}: robot at {player.GlobalPosition}, on the middle's navmesh {Nav.SameIsland( from, mine )}" );
			var way = at is { } a ? Nav.Path( player, from, a ) : System.Array.Empty<Vector3>();
			var score = at is { } b ? SpiderEgg.Hidden( player, b ).Score : 0f;
			GD.Print( $"[autotest] egg {name}: number {SpiderEgg.Number}, at {at}, hidden {score:0.0}, path {way.Length} points, ends {(at is { } e && way.Length > 0 ? way[^1].DistanceTo( e ) : -1f):0.0} m off" );
			Check( SpiderEgg.Number > before && at is not null, $"no egg hidden in the {name}" );
			Check( at is { } c && way.Length > 0 && way[^1].DistanceTo( c ) < 1.5f, $"no way to walk to the egg in the {name}" );
		}
		// Hatch the Abyss one too.
		if ( SpiderEgg.Where is { } last )
		{
			player.GlobalPosition = Nav.Closest( player, last ) + Vector3.Up * 0.1f;
			await Wait( 8f );
			Check( Mine() is { Hatching: false }, "the Abyss egg didn't hatch a spider" );
		}
	}
}
