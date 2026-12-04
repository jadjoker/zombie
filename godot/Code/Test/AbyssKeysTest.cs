using Godot;

/// <summary>
/// The Abyss's keys and the hole under the statue (--abysskeys): five keys out in the maze, spread round it, clear of
/// the walls and mines and reachable round the corridors; walking into each takes it and lights a lamp on the statue;
/// before the last boss is down the hole stays shut; after wave 30 with every key the statue slides aside and walking
/// onto the hole goes to Atlantis. With --shots: a key in the dark, the lamps, the statue moving, the open hole.
/// </summary>
public partial class AutoTest
{
	async Task AbyssKeysTest()
	{
		DevFlags.FreezeEnemies = true;
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var director = WaveDirector.Current;
		director.SpawningPaused = true;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		var level = GetTree().CurrentScene as Node3D;
		AreaTwo.Go( level, player );
		AbyssArea.Go( level, player );
		await Wait( 1.5f );
		Check( AbyssKeys.Spots.Count == AbyssKeys.Count, $"{AbyssKeys.Spots.Count} keys laid, not {AbyssKeys.Count}" );
		var arrival = Abyss.Arrival;
		var spread = float.MaxValue;
		for ( var i = 0; i < AbyssKeys.Spots.Count; i++ )
		{
			var k = AbyssKeys.Spots[i];
			for ( var j = i + 1; j < AbyssKeys.Spots.Count; j++ ) spread = MathF.Min( spread, k.Flat().DistanceTo( AbyssKeys.Spots[j].Flat() ) );
			var route = ChaseMap.RouteLength( arrival, k );
			var mine = SeaMine.All.Count > 0 ? SeaMine.All.Min( m => m.GlobalPosition.DistanceTo( k ) ) : 99f;
			GD.Print( $"[autotest] abysskeys: key {i + 1} at r {k.Flat().Length():0} m, {route:0} m round the maze from the arrival, nearest mine {mine:0} m" );
			Check( !Abyss.InWall( k, 1.5f ), $"key {i + 1} is in a cave wall" );
			Check( route < 400f, $"key {i + 1} can't be reached round the maze" );
			Check( mine > 4f, $"a sea mine is {mine:0.0} m from key {i + 1}" );
		}
		GD.Print( $"[autotest] abysskeys: keys at least {spread:0} m apart" );
		Check( spread > 20f, $"two keys only {spread:0} m apart" );

		Camera3D cam = null;
		if ( shots is not null ) { cam = new Camera3D { Name = "Keys Camera", Fov = 70f }; AddChild( cam ); }
		async Task Film( string name, Vector3 eye, Vector3 look )
		{
			if ( cam is null ) return;
			cam.MakeCurrent();
			cam.GlobalPosition = eye;
			cam.LookAt( look, Vector3.Up );
			await Wait( 0.4f );
			await Shot( name );
			player.Camera?.MakeCurrent();
		}
		var first = AbyssKeys.Spots[0];
		var toHub = (-first).Flat().Normalized();
		await Film( "keys_key", first + toHub * 5f + Vector3.Up * 2.2f, first + Vector3.Up * 1.4f );
		// From the hub, the beams over the maze walls.
		var far = AbyssKeys.Spots[1];
		await Film( "keys_beacons", -far.Flat().Normalized() * 8f + Vector3.Up * 3f, far + Vector3.Up * 9f );

		// Walk into each key in turn.
		for ( var i = 0; i < AbyssKeys.Count; i++ )
		{
			var k = AbyssKeys.Spots[i];
			player.GlobalPosition = Nav.Closest( player, k + toHub * 4f ) + Vector3.Up * 0.1f;
			player.Velocity = Vector3.Zero;
			await Wait( 0.3f );
			Check( AbyssKeys.Found == i, $"key {i + 1} was taken before anyone reached it" );
			player.GlobalPosition = Nav.Closest( player, k ) + Vector3.Up * 0.1f;
			await Wait( 0.4f );
			Check( AbyssKeys.Found == i + 1, $"walking into key {i + 1} did not take it ({AbyssKeys.Found} found)" );
			if ( i == 0 ) await Film( "keys_taken", k + toHub * 5f + Vector3.Up * 2.2f, k + Vector3.Up * 1.4f );
		}
		await Wait( 2f );
		await Film( "keys_lamps", Abyss.Polar( 11f, 30f ) + Vector3.Up * 2.5f, Vector3.Up * 1f );

		// Not open until the last boss is down: mid wave 30 there is no hole yet.
		director.JumpToWave( 30 );
		await Wait( 0.5f );
		Check( Teleporter.Current is null && !AbyssStatue.Root.HasMeta( "slid" ), "the statue opened before wave 30 was over" );
		var statueFrom = AbyssStatue.Root.GlobalPosition;
		director.SkipWave();
		await Wait( 3.2f );
		await Film( "keys_sliding", Abyss.Polar( 16f, 146f ) + Vector3.Up * 4f, Vector3.Up * 1.5f );
		await Wait( AbyssStatue.SlideTime );
		var tp = Teleporter.Current;
		var moved = AbyssStatue.Root.GlobalPosition.Flat().DistanceTo( statueFrom.Flat() );
		GD.Print( $"[autotest] abysskeys: after wave 30 the statue slid {moved:0.0} m, hole {(tp is null ? "none" : $"at {tp.GlobalPosition}")}" );
		Check( tp is not null && tp.Hole, "no hole after wave 30 with every key found" );
		Check( moved > AbyssStatue.SlideDistance - 1f, $"the statue only slid {moved:0.0} m" );
		await Film( "keys_hole", Abyss.Polar( 9f, 146f ) + Vector3.Up * 5f, Vector3.Zero );
		if ( tp is null ) { Finish(); return; }
		player.GlobalPosition = tp.GlobalPosition + new Vector3( 0.4f, 0.1f, 0.2f );
		player.Velocity = Vector3.Zero;
		await Wait( 3.5f );
		Check( SeaTerrain.Area == SeaTerrain.Globe, "walking onto the hole did not go to Atlantis" );
		Finish();
	}
}
