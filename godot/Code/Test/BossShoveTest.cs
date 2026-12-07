using Godot;

/// <summary>
/// The bosses' "get off me" (--bossshove): a robot that stays right by MC-51's body for a while makes it wind up and
/// blast, throwing the robot back; not before `BossShove.CloseFor` seconds close.
/// </summary>
public partial class AutoTest
{
	async Task BossShoveTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		await WaitForNav();
		var (open, yaw) = OpenLane( 16f );
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		player.EyeAngles = new Angles( 0f, yaw, 0f );
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		var boss = MC61.Spawn( GetTree().CurrentScene, open + ahead * 4f + Vector3.Up * 2.6f, 50000f );
		await Wait( 3f );   // past the hologram scan-in
		Check( BossShove.Enabled, "the boss shove is off under --bossshove" );
		var blasts = BossShove.Blasts;
		// Stand in its face: kept right by its body until it blasts.
		var began = Clock.Now;
		double blastAt = -1;
		while ( Clock.Now - began < BossShove.CloseFor + BossShove.WindUp + 3f && IsInstanceValid( boss ) )
		{
			var body = SkillFx.NearestPart( boss, player.GlobalPosition + Vector3.Up );
			var spot = body - (body - player.GlobalPosition).Flat().SafeNormal() * 2f;
			player.GlobalPosition = spot with { Y = Sculpt.GroundAt( spot ) + 0.1f };
			player.Velocity = Vector3.Zero;
			await Wait( 0.05f );
			if ( BossShove.Blasts > blasts ) { blastAt = Clock.Now - began; break; }
		}
		var from = IsInstanceValid( boss ) ? SkillFx.NearestPart( boss, player.GlobalPosition + Vector3.Up ) : player.GlobalPosition;
		var startGap = (player.GlobalPosition - from).Flat().Length();
		await Wait( 0.6f );
		var gap = (player.GlobalPosition - from).Flat().Length();
		GD.Print( $"[autotest] bossshove: blasted after {blastAt:0.0} s close, thrown {BossShove.Thrown}, the robot went from {startGap:0.0} to {gap:0.0} m off its body" );
		Check( blastAt > 0, "MC-51 never blasted a robot that stood in its face" );
		Check( blastAt < 0 || blastAt >= BossShove.CloseFor + BossShove.WindUp - 0.2f, $"MC-51 blasted too soon ({blastAt:0.0} s)" );
		Check( BossShove.Thrown >= 1 && gap > startGap + 6f, "the blast did not throw the robot well back (12/6: was 2.5 m, now about 11)" );
		if ( IsInstanceValid( boss ) ) boss.QueueFree();
		Done();
	}
}
