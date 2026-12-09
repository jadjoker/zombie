using Godot;

/// <summary>
/// The boss song (--bossmusic, the user's 12/7 ask): a boss fight fades the radio out and the boss song in, looping;
/// when the boss dies the boss song fades out and the radio fades back in where it left off; dying cuts it; each boss
/// phase past the first plays it 10% faster.
/// </summary>
public partial class AutoTest
{
	async Task BossMusicTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		await WaitForNav();
		var (open, yaw) = OpenLane( 16f );
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		var radio = Radio.Instance;
		Check( ResourceLoader.Exists( Radio.BossSongPath ), "the boss song is not in the game" );
		Check( GD.Load<AudioStream>( Radio.BossSongPath ) is AudioStreamMP3 { Loop: true }, "the boss song does not loop" );
		radio.Start();
		await Wait( 1f );
		Check( radio.Playing && !radio.BossSongPlaying && radio.RadioMix > 0.99f, "the radio is not playing on its own before the fight" );

		var boss = MC61.Spawn( GetTree().CurrentScene, open + ahead * 8f + Vector3.Up * 2.6f, 50000f );
		await Wait( 2.5f );
		GD.Print( $"[autotest] bossmusic: in the fight boss song {radio.BossSongPlaying} at {radio.BossMix:0.00}, radio at {radio.RadioMix:0.00}" );
		Check( radio.BossSongPlaying && radio.BossMix > 0.99f && radio.RadioMix < 0.01f, "a boss fight did not swap the radio for the boss song" );

		boss.Health.Kill();
		await Wait( 1.5f );
		var mid = radio.BossMix;
		GD.Print( $"[autotest] bossmusic: 1.5 s after the kill boss song at {mid:0.00}, radio at {radio.RadioMix:0.00}" );
		Check( radio.BossSongPlaying && mid > 0.2f && mid < 0.8f && radio.RadioMix < 0.01f, "the boss song did not fade out before the radio came back" );
		await Wait( Radio.BossOut + Radio.RadioIn );
		GD.Print( $"[autotest] bossmusic: after the fades boss song {radio.BossSongPlaying}, radio at {radio.RadioMix:0.00}, playing {radio.Playing}" );
		Check( !radio.BossSongPlaying && radio.RadioMix > 0.99f && radio.Playing, "the radio did not fade back in after the boss died" );

		// Dying in a fight cuts the boss song with the radio; it comes back with the respawn while the boss lives.
		boss = MC61.Spawn( GetTree().CurrentScene, open + ahead * 8f + Vector3.Up * 2.6f, 50000f );
		await Wait( 2.5f );
		Check( radio.BossSongPlaying, "the second boss did not start the boss song" );
		survivor.Health.Invulnerable = false;
		survivor.Health.Kill();
		await Wait( 0.6f );
		Check( !radio.BossSongPlaying && !radio.Playing, "the music kept playing after the player died in a boss fight" );
		survivor.Respawn( open + Vector3.Up * 0.1f, true );
		survivor.Health.Invulnerable = true;
		await Wait( 2.5f );
		Check( radio.BossSongPlaying && radio.BossMix > 0.99f, "the boss song did not come back with the respawn" );
		boss.Health.Kill();

		// Phases: King Raymond's second phase plays it 10% faster (and so higher), blended in.
		await Wait( Radio.BossOut + 0.5f );
		var king = KingRaymond.Spawn( GetTree().CurrentScene, open + ahead * 10f + Vector3.Up * 1.5f, 50000f );
		await Wait( 2.5f );
		var before = radio.BossPitch;
		king.ForceBreak();
		await Wait( 0.5f );
		var blending = radio.BossPitch;
		await Wait( Radio.PitchBlend + 0.5f );
		var after = radio.BossPitch;
		GD.Print( $"[autotest] bossmusic: king phase {king.KingPhase}, speed {before:0.00} then {blending:0.00} half a second in, {after:0.00}" );
		Check( MathF.Abs( before - 1f ) < 0.01f && blending > 1.005f && blending < 1.095f && MathF.Abs( after - 1.1f ) < 0.01f, "the boss song did not speed up 10% in the second phase" );
		king.Health.Kill();
		await Wait( Radio.BossOut + 0.5f );
		Check( MathF.Abs( radio.BossPitch - 1f ) < 0.01f, "the boss song did not go back to normal speed after the fight" );
		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
