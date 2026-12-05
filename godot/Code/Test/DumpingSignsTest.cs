using Godot;

/// <summary>
/// The sunken NO DUMPING signs (--signs, issue #60): 1 or 2 in every area (the shore, the wreck site, the Abyss,
/// Atlantis), each half sunk at its ground, leaning, tagged and with trash round it, the last area's gone. With --shots
/// a picture of each area's signs (needs a window).
/// </summary>
public partial class AutoTest
{
	async Task DumpingSignsTest()
	{
		DevFlags.FreezeEnemies = true;
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		WaveDirector.Current.SpawningPaused = true;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		var level = GetTree().CurrentScene as Node3D;
		foreach ( var n in GetTree().Root.FindChildren( "*", "", true, false ) )
			if ( n is ViewModel or ViewModelAxe && n is Node3D vm ) vm.Visible = false;

		await Area( "shore", null );
		await Area( "wreck", () => AreaTwo.Go( level, player ) );
		await Area( "abyss", () => AbyssArea.Go( level, player ) );
		await Area( "atlantis", () => AtlantisArea.Go( level, player ) );

		GD.Print( "[autotest] done" );
		GetTree().Quit();

		async Task Area( string name, Action go )
		{
			go?.Invoke();
			await Wait( 1.5f );
			var signs = DumpingSigns.All.Where( IsInstanceValid ).ToList();
			var inTree = level.GetNodeOrNull( DumpingSigns.RootName )?.GetChildCount() ?? 0;
			Func<Vector3, float> ground = SeaTerrain.Area == SeaTerrain.Globe ? Atlantis.SurfaceAt : SeaTerrain.HeightAt;
			GD.Print( $"[autotest] signs: {name}: {signs.Count} signs ({inTree} in the level)" );
			Check( signs.Count is >= 1 and <= 2, $"{signs.Count} NO DUMPING signs in the {name}, not 1 or 2" );
			Check( inTree == signs.Count, $"the last area's signs are still in the {name}" );
			foreach ( var s in signs )
			{
				var foot = s.GlobalPosition;
				var off = foot.Y - ground( foot );
				var trash = s.GetChildren().Count( c => c.Name.ToString().StartsWith( "Trash" ) );
				var bottom = s.Board.ToGlobal( new Vector3( 0f, -NoDumpingSign.Height * 0.5f, 0f ) ).Y - foot.Y;
				GD.Print( $"[autotest] signs: {name}: at {foot.Flat()}, {off:0.00} m off the ground, leaning {Mathf.RadToDeg( s.Lean ):0} deg, board bottom {bottom:0.00} m, {trash} trash" );
				Check( s.Sunk, $"a sign in the {name} is not weathered" );
				Check( MathF.Abs( off ) < 0.1f, $"a sign in the {name} floats or is buried ({off:0.00} m)" );
				Check( s.Lean > 0.1f, $"a sign in the {name} stands straight up" );
				Check( bottom < 0f, $"a sign in the {name} is not sunk into the sand" );
				Check( trash >= 6, $"only {trash} trash round a sign in the {name}" );
				Check( foot.Flat().DistanceTo( player.GlobalPosition.Flat() ) < 40f, $"a sign in the {name} is out of sight of the arrival" );
			}
			if ( shots is null || signs.Count == 0 ) return;
			for ( var k = 0; k < signs.Count; k++ )
			{
				var s = signs[k];
				var front = s.GlobalBasis.Z.Flat().Normalized();
				var side = front.Cross( Vector3.Up );
				var at = s.GlobalPosition + Vector3.Up * 0.8f;
				Transform3D? view = new Transform3D( Shapes.LookAt( at - (s.GlobalPosition + front * 3.6f + side * 1.2f + Vector3.Up * 1.5f) ), s.GlobalPosition + front * 3.6f + side * 1.2f + Vector3.Up * 1.5f );
				player.CameraOverride = _ => view;
				player.ThirdPerson = true;
				await Wait( 0.3f );
				await Shot( $"signs_{name}_{k + 1}" );
			}
			// From where the player stands on arriving.
			player.CameraOverride = null;
			player.ThirdPerson = false;
			await Wait( 0.3f );
			await Shot( $"signs_{name}_view" );
		}
	}
}
