using Godot;

/// <summary>
/// `--pickershots` (needs a window, with --shots): the robot picker's tanks, each robot in front dancing, and a strip
/// of a few dances (a frame every 0.12 s), for passes on the picker.
/// </summary>
public partial class AutoTest
{
	async Task PickerShots()
	{
		var picker = ClassPicker.Find( GetTree() );
		Check( picker is not null, "there is no robot picker" );
		if ( picker is null ) { Finish(); return; }
		picker.SetOpen( true );
		await Wait( 1.5f );
		for ( var i = 0; i < RobotClass.All.Length; i++ )
		{
			picker.TurnTo( i );
			await Wait( 1.6f );
			if ( shots is not null ) await Shot( $"picker_{RobotClass.All[i].Id}" );
		}
		if ( shots is not null )
			foreach ( var id in DanceList().Split( ',' ) )
			{
				var index = Array.FindIndex( RobotClass.All, r => r.Id == id );
				if ( index < 0 ) continue;
				picker.TurnTo( index );
				await Wait( 1.6f );
				for ( var f = 0; f < 12; f++ ) { await Shot( $"dance_{id}_{f:00}" ); await Wait( 0.12f ); }
			}
		picker.Choose( RobotClass.RamBot );
		await Wait( 0.2f );
		Check( !ClassPicker.IsOpen && !GetTree().Root.Disable3D && !GetTree().Paused, "picking left the picker open, the level hidden or the game paused" );
		Finish();
	}

	static string DanceList()
	{
		var args = OS.GetCmdlineUserArgs();
		var i = Array.IndexOf( args, "--dances" );
		return i >= 0 && i + 1 < args.Length ? args[i + 1] : "rambot,vacbot,hookbot";
	}
}
