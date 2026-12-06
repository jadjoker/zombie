using Godot;

/// <summary>
/// The dev room (main menu, Dev room; debug builds and playtest builds with the dev menu): the water level on the old
/// flat floor with no terrain, reef, signs, junk or mines, no dive (you start on the sand), wave spawning off and god
/// mode on, and nothing happening on its own (`WaveDirector.Sandbox`: no waves, clears or tokens; the shader warmup is
/// silent). Everything else comes from the dev menu (Esc, Dev menu), which opens on its Enemies tab. The main menu's
/// Return (pause menu, Main menu) leaves it. Also `--devroom` on the command line.
/// </summary>
public partial class DevRoom : Node
{
	/// <summary> The level being built is the dev room. </summary>
	public static bool Active { get; set; } = OS.GetCmdlineUserArgs().Contains( "--devroom" );

	/// <summary> The player is on the sand and the room is ready (tests wait for it). </summary>
	public static bool Ready { get; private set; }

	public override void _Ready()
	{
		Name = "DevRoom";
		Ready = false;
		// Before the class picker looks (it opens while the guns are held on the dock).
		DockHouse.Current?.SkipDive();
		// Nothing runs on its own: no waves, clears or tokens (WaveDirector.Sandbox).
		if ( WaveDirector.Current is { } d ) { d.Sandbox = true; d.SpawningPaused = true; }
		Setup();
	}

	public override void _ExitTree() => Ready = false;

	async void Setup()
	{
		if ( Level.Current?.Player is not { } player ) return;
		// The navmesh takes a moment to sync after the bake.
		for ( var waited = 0f; waited < 10f && (NavigationServer3D.MapGetIterationId( Nav.Map( player ) ) == 0 || Nav.Closest( player, player.GlobalPosition ) == Vector3.Zero); waited += 0.1f )
			await ToSignal( GetTree().CreateTimer( 0.1, true, false, true ), SceneTreeTimer.SignalName.Timeout );
		if ( !IsInstanceValid( player ) ) return;
		var (spot, yaw) = ModelViewer.OpenLane( player, 12f );
		player.GlobalPosition = spot + Vector3.Up * 0.1f;
		player.EyeAngles = new Angles( 0f, yaw, 0f );
		player.Velocity = Vector3.Zero;
		if ( player.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.Health is { } h ) h.Invulnerable = true;
		Ready = true;
		GD.Print( $"[devroom] ready at {spot}" );
	}
}
