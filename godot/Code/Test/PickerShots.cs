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
		// Every dance fits in its tank: nothing reaches through the glass or up into the lid.
		foreach ( var tank in picker.FindChildren( "*", "", true, false ).OfType<PickerTank>() )
		{
			var reach = 0f; var top = 0f; var worst = "";
			for ( var t = 0f; t < 16f; t += 0.04f )
			{
				var (r, h) = tank.Clearance( t );
				if ( r > reach ) { worst = $"bone {tank.WidestBone} at {t:0.00} s"; }
				reach = MathF.Max( reach, r );
				top = MathF.Max( top, h );
			}
			GD.Print( $"[autotest] picker: {tank.Robot.Id} reaches {reach:0.00} m out (glass {PickerTank.GlassRadius}), {top:0.00} m up (lid {PickerTank.LidBottom}), widest {worst}" );
			Check( reach < PickerTank.GlassRadius - 0.03f && top < PickerTank.LidBottom - 0.05f, $"{tank.Robot.Name}'s dance clips its tank ({reach:0.00} m out, {top:0.00} m up)" );
		}
		for ( var i = 0; i < RobotClass.All.Length; i++ )
		{
			picker.TurnTo( i );
			await Wait( 1.6f );
			if ( shots is not null ) await Shot( $"picker_{RobotClass.All[i].Id}" );
			// The costume look (RobotLooks), swapped on the tank, then back to Classic.
			if ( RobotLooks.Names( RobotClass.All[i].Id ).Length < 2 ) continue;
			picker.CycleLook( 1 );
			await Wait( 0.4f );
			Check( RobotLooks.Chosen( RobotClass.All[i].Id ) != RobotLooks.Classic, $"{RobotClass.All[i].Name}'s look didn't swap in the picker" );
			if ( shots is not null ) await Shot( $"picker_{RobotClass.All[i].Id}_costume" );
			picker.CycleLook( 1 );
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
