using Godot;

/// <summary>
/// `--philoshots` (needs a window, with --shots): the Philosopher Squid held still in open water, portraits from the
/// front, side, back and below, one per move, and an idle strip side on (a frame every 0.1 s), for model passes.
/// </summary>
public partial class AutoTest
{
	async Task PhilosopherShots()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		await WaitForNav();
		var (open, yaw) = OpenLane( 14f );
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		var squid = PhilosopherSquid.Spawn( GetTree().CurrentScene, open + ahead * 7f + Vector3.Up * 3f, 5000f );
		await Wait( 0.3f );
		DevFlags.FreezeEnemies = true;
		squid.GlobalBasis = Shapes.LookAt( -ahead );
		Transform3D? view = null;
		foreach ( var n in GetTree().Root.FindChildren( "*", "", true, false ) )
			if ( n is CanvasLayer cl ) cl.Visible = false;
			else if ( n is ViewModel or ViewModelAxe && n is Node3D vm ) vm.Visible = false;
		player.CameraOverride = _ => view;
		player.ThirdPerson = true;
		await Wait( 0.5f );
		var face = -squid.GlobalBasis.Z.Flat().SafeNormal();
		var right = face.Cross( Vector3.Up ).Normalized();
		var centre = squid.GlobalPosition + Vector3.Up * 1.2f;
		async Task From( string name, Vector3 dir, float dist = 3.1f )
		{
			dir = dir.Normalized();
			view = new Transform3D( Shapes.LookAt( -dir ), centre + dir * dist );
			foreach ( var child in player.Camera.GetChildren() ) if ( child is Node3D held ) held.Visible = false;
			await Wait( 0.05f );
			await Shot( $"philo_{name}" );
		}
		await From( "front", face + right * 0.6f + Vector3.Up * 0.15f );
		await From( "face", face + Vector3.Up * 0.05f, 1.9f );
		await From( "side", right + Vector3.Up * 0.1f );
		await From( "back", -face - right * 0.5f + Vector3.Up * 0.2f );
		await From( "below", face * 0.5f + Vector3.Down );
		foreach ( var act in new[] { PhilosopherSquid.Act.Question, PhilosopherSquid.Act.Scrolls, PhilosopherSquid.Act.Eureka, PhilosopherSquid.Act.Stunned, PhilosopherSquid.Act.Jet } )
		{
			squid.Force( act );
			await Wait( 0.45f );
			await From( $"act_{act.ToString().ToLowerInvariant()}", face + right * 0.6f + Vector3.Up * 0.15f );
		}
		squid.Force( PhilosopherSquid.Act.Drift );
		await Wait( 0.5f );
		for ( var i = 0; i < 12; i++ )
		{
			await From( $"idle_{i:00}", right + Vector3.Up * 0.1f );
			await Wait( 0.1f );
		}
		DevFlags.FreezeEnemies = false;
		Done();
	}
}
