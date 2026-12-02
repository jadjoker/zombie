using Godot;

/// <summary>
/// Flanking (--flank): eight crabs set down in a bunch on one side of the player spread out round them as they close in,
/// instead of coming in along one line.
/// </summary>
public partial class AutoTest
{
	async Task FlankTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		await WaitForNav();
		var (open, yaw) = OpenLane( 20f );
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		void Stand() { player.GlobalPosition = open + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; }
		Stand();
		var crabs = new List<JunkCrab>();
		var side = ahead.Cross( Vector3.Up ).SafeNormal();
		for ( var i = 0; i < 8; i++ )
			crabs.Add( JunkCrab.Spawn( GetTree().CurrentScene, Nav.Closest( player, open + ahead * 16f + side * ((i % 4) - 1.5f) * 1.2f + ahead * (i / 4) * 1.2f ), 99999f ) );
		float Spread()
		{
			// The widest gap between bearings round the player: a tight bunch leaves a gap near 360 degrees.
			var at = player.GlobalPosition;
			var b = crabs.Where( c => IsInstanceValid( c ) ).Select( c => { var f = (c.GlobalPosition - at).Flat(); return MathF.Atan2( f.Z, f.X ); } ).OrderBy( x => x ).ToList();
			var gap = 0f;
			for ( var i = 0; i < b.Count; i++ ) gap = MathF.Max( gap, Mathf.Wrap( b[(i + 1) % b.Count] - b[i], 0f, MathF.Tau ) );
			if ( b.Count < 2 ) return 0f;
			return MathF.Tau - gap;
		}
		var start = Spread();
		var best = start;
		var spreads = Flank.Spread;
		for ( var t = 0f; t < 8f; t += 0.1f )
		{
			Stand();
			await Wait( 0.1f );
			var close = crabs.Count( c => IsInstanceValid( c ) && (c.GlobalPosition - player.GlobalPosition).Flat().Length() < 7f );
			if ( close >= 5 ) best = MathF.Max( best, Spread() );
		}
		GD.Print( $"[autotest] flank: spread at the start {Mathf.RadToDeg( start ):0} deg, closing in {Mathf.RadToDeg( best ):0} deg, sent round {Flank.Spread - spreads}" );
		Check( Flank.Spread > spreads, "no crab was sent round to a flank" );
		Check( best > start + 1.5f && best > MathF.PI, $"the crabs came in bunched ({Mathf.RadToDeg( best ):0} degrees round the player)" );
		foreach ( var c in crabs ) if ( IsInstanceValid( c ) ) c.QueueFree();
		Done();
	}
}
