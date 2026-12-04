using Godot;

/// <summary>
/// Enemies keep their space (--crowd): a pack of crabs and a school of Bloobers close on a robot that stands still.
/// Measures how much they overlap each other (pairs closer than their bodies allow), how far round the robot they spread,
/// and what the spacing costs a frame. With --shots films the pack (needs a window).
/// </summary>
public partial class AutoTest
{
	async Task CrowdTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		AllyCommander.KeepAlly = false;
		foreach ( var s in SeaSpider.All.Where( s => s.IsAlly ).ToList() ) s.QueueFree();
		await WaitForNav();
		var (open, yaw) = OpenLane( 14f );
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		var still = player.GlobalPosition;
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		var mobs = new List<Creature>();
		// All from one side, bunched, so they have to sort themselves out.
		for ( var i = 0; i < 8; i++ )
			mobs.Add( JunkCrab.Spawn( GetTree().CurrentScene, Nav.Closest( player, still + ahead * (11f + i % 3) + ahead.Cross( Vector3.Up ) * (i - 4) * 0.7f ), 5000f ) );
		for ( var i = 0; i < 6; i++ )
			mobs.Add( Bloober.Spawn( GetTree().CurrentScene, still + ahead * 13f + Vector3.Up * (2f + i * 0.3f) + ahead.Cross( Vector3.Up ) * (i - 3) * 0.6f, 5000f ) );
		Camera3D cam = null;
		if ( shots is not null ) { cam = new Camera3D { Name = "Crowd Camera", Fov = 65f }; AddChild( cam ); cam.MakeCurrent(); cam.GlobalPosition = still - ahead * 6f + Vector3.Up * 7f; cam.LookAt( still + ahead * 3f, Vector3.Up ); }
		float overlapSum = 0f, frames = 0f, worst = 0f;
		var bins = new HashSet<int>();
		Perf.Enabled = true;
		Perf.Clear();
		for ( var t = 0f; t < 10f; t += 1f / 60f )
		{
			player.GlobalPosition = still;
			await ToSignal( GetTree(), SceneTree.SignalName.PhysicsFrame );
			if ( MathF.Abs( t - 6f ) < 0.5f / 60f && cam is not null ) await Shot( "crowd" );
			if ( t < 4f ) continue;
			var live = mobs.Where( m => IsInstanceValid( m ) && !m.IsDead ).ToList();
			var overlaps = 0;
			for ( var a = 0; a < live.Count; a++ )
				for ( var b = a + 1; b < live.Count; b++ )
				{
					var gap = Crowd.RadiusOf( live[a] ) + Crowd.RadiusOf( live[b] );
					var d = (live[a].GlobalPosition - live[b].GlobalPosition).Length();
					if ( d < gap * 0.7f ) overlaps++;
				}
			overlapSum += overlaps; frames++; worst = MathF.Max( worst, overlaps );
			if ( MathF.Abs( t - 8f ) < 0.5f / 60f )
				foreach ( var m in live )
				{
					var to = (m.GlobalPosition - still).Flat();
					if ( to.Length() < 12f ) bins.Add( (int)((MathF.Atan2( to.X, to.Z ) + MathF.PI) / MathF.Tau * 8f) % 8 );
				}
		}
		var cost = Perf.Totals.TryGetValue( "Crowd", out var spent ) ? spent.Ms / 600.0 : 0.0;
		Perf.Enabled = false;
		GD.Print( $"[autotest] crowd: radius crab {Crowd.RadiusOf( mobs[0] ):0.00} m, Bloober {Crowd.RadiusOf( mobs[^1] ):0.00} m, {(Perf.Totals.TryGetValue( "Crowd", out var calls ) ? calls.Calls / 600 : 0)} pushes a frame" );
		GD.Print( $"[autotest] crowd: {overlapSum / frames:0.0} overlapping pairs on average ({worst} at worst), spread round {bins.Count} of 8 sides, spacing {cost:0.000} ms a frame" );
		Check( overlapSum / frames < 2f, $"enemies pile into each other ({overlapSum / frames:0.0} overlapping pairs)" );
		Check( bins.Count >= 5, $"enemies bunch on one side ({bins.Count} of 8)" );
		Check( cost < 0.5, $"crowd spacing costs {cost:0.00} ms a frame" );
		foreach ( var m in mobs ) if ( IsInstanceValid( m ) ) m.QueueFree();
		Finish();
	}
}
