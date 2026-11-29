using Godot;

/// <summary>
/// --netgameover: online, everyone dies, the game is over, the joiner presses jump (it says "press jump to try again"
/// everywhere), and both machines reload into a new run together and see each other again. Run one copy `--host`,
/// one `--join 127.0.0.1`.
/// </summary>
public partial class AutoTest
{
	static int gameOverLoads;

	async Task NetGameOverTest()
	{
		gameOverLoads++;
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		var host = Net.IsHost;
		PlayerController other = null;
		for ( var t = 0f; t < 40f && other is null; t += 0.25f )
		{
			await Wait( 0.25f );
			foreach ( var id in Net.Peers ) other = Net.RemoteOf( id ) ?? other;
		}
		GD.Print( $"[autotest] netgameover: load {gameOverLoads}, {(host ? "hosting" : "joined")}, other robot {(other is null ? "missing" : other.Robot.Name)}, wave {WaveDirector.Current?.Wave}" );
		Check( other is not null, $"load {gameOverLoads}: the other robot never showed up" );
		if ( gameOverLoads > 1 )
		{
			Check( WaveDirector.Current is { State: not WaveState.GameOver }, "still game over after the restart" );
			await Wait( 2f );
			Finish();
			return;
		}
		if ( other is null ) { Finish(); return; }
		await Wait( 2f );
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Kill();
		for ( var t = 0f; t < 20f && WaveDirector.Current?.State != WaveState.GameOver; t += 0.25f ) await Wait( 0.25f );
		GD.Print( $"[autotest] netgameover: state {WaveDirector.Current?.State}" );
		Check( WaveDirector.Current?.State == WaveState.GameOver, "both robots dead but no game over" );
		if ( !host )
		{
			await Wait( 1.5f );
			Input.ActionPress( "jump" );
			await Wait( 0.1f );
			Input.ActionRelease( "jump" );
		}
		// The reload frees this test; the next load's test carries on. Give up after a while.
		await Wait( 30f );
		Check( false, "the joiner's jump never restarted the run" );
		Finish();
	}
}
