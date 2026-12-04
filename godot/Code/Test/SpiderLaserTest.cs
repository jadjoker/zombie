using Godot;

/// <summary>
/// The ally spider's lure laser (--spiderlaser): it charges, fires, hurts a Bloober held up and ahead of it, and the effect
/// cleans itself up. With --shots, films the charge, the shot and the impact from the side (needs a window).
/// </summary>
public partial class AutoTest
{
	async Task SpiderLaserTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		await WaitForNav();
		var (open, yaw) = OpenLane( 12f );
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		AllyCommander.KeepAlly = false;
		foreach ( var s in SeaSpider.All.Where( s => s.IsAlly ).ToList() ) s.QueueFree();
		await Wait( 0.2f );
		var ally = SeaSpider.SpawnAlly( player );
		await Wait( 1.5f );
		Check( ally is not null && IsInstanceValid( ally ), "no ally spider" );
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		var side = ahead.Cross( Vector3.Up ).Normalized();
		Vector3 Hold() => ally.GlobalPosition + ahead * 5f + Vector3.Up * 2.5f;
		var swimmer = Bloober.Spawn( GetTree().CurrentScene, Hold(), 5000f );
		await Wait( 0.2f );
		var full = swimmer.Health.Current;

		Camera3D cam = null;
		if ( shots is not null )
		{
			cam = new Camera3D { Name = "Laser Camera", Fov = 60f };
			AddChild( cam );
			cam.MakeCurrent();
		}
		var frames = new (float At, string Name)[] { (0.15f, "charge_early"), (0.45f, "charge_late"), (0.6f, "fire"), (0.75f, "fire_late"), (1.0f, "recover") };
		var next = 0;
		var shot = false;
		for ( var t = 0f; t < 4f; t += 1f / 60f )
		{
			swimmer.StunnedUntil = Clock.Now + 1.0;
			swimmer.GlobalPosition = Hold();
			if ( !shot && t > 0.3f ) { shot = true; ally.TestLaser( swimmer ); }
			// Filmed in slow motion, so each frame lands in its phase.
			if ( cam is not null ) Engine.TimeScale = shot && ally.LaserTime < 1.2f ? 0.08f : 1f;
			if ( cam is not null )
			{
				var mid = ally.GlobalPosition.Lerp( Hold(), 0.5f );
				cam.GlobalPosition = mid + side * 5.5f + Vector3.Up * 1.2f - ahead * 0.5f;
				cam.LookAt( mid, Vector3.Up );
			}
			if ( shot && next < frames.Length && ally.LaserTime >= frames[next].At && ally.LaserTime < 5f )
			{
				if ( cam is not null ) await Shot( $"laser_{frames[next].Name}" );
				next++;
			}
			await ToSignal( GetTree(), SceneTree.SignalName.PhysicsFrame );
		}
		Engine.TimeScale = 1f;
		var dealt = full - swimmer.Health.Current;
		swimmer.QueueFree();
		await Wait( 1.5f );
		GD.Print( $"[autotest] spiderlaser: hit the Bloober for {dealt:0}, effect left over {ally.LaserFxAlive}, still firing {ally.LaserBusy}" );
		Check( dealt > 0f, "the ally spider's laser did no damage" );
		Check( !ally.LaserFxAlive, "the laser effect was not cleaned up" );
		Check( GetTree().Root.FindChildren( "Spider Laser*", "", true, false ).Count == 0, "laser pieces left in the scene" );
		ally.QueueFree();
		Finish();
	}
}
