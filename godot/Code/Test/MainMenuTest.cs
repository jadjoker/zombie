using Godot;

/// <summary> --mainmenu (headless works; --shots in a window): the main menu's pages, settings, hosting, a join that fails, and on to the robots. </summary>
public partial class AutoTest
{
	async Task MainMenuTest()
	{
		await Wait( 1f );
		var menu = MainMenu.Find( GetTree() );
		var picker = ClassPicker.Find( GetTree() );
		Check( menu is not null && picker is not null, "no main menu or picker" );
		if ( menu is null ) { Finish(); return; }
		async Task Frames( int n ) { for ( var i = 0; i < n; i++ ) await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame ); }
		void Press( Node under, string name ) { var b = under.FindChild( name, true, false ) as Button; Check( b is not null && b.IsVisibleInTree(), $"no {name} button in view" ); b?.EmitSignal( BaseButton.SignalName.Pressed ); }
		menu.SetOpen( true );
		await Frames( 20 );
		Check( GetTree().Paused && MainMenu.IsOpen && ClassPicker.IsOpen && !menu.OnOnline, "the main menu did not open" );
		Check( (GetViewport().GuiGetFocusOwner() as Button)?.Name == "Single player", "Single player is not the first choice" );
		Check( !(menu.FindChild( "Host a game", true, false ) as Button).IsVisibleInTree(), "hosting shows on the first page" );
		if ( shots is not null ) await Shot( "menu_front" );
		Press( menu, "Settings" );
		await Frames( 3 );
		Check( PauseMenu.IsOpen && menu.OnSettings, "Settings did not open" );
		if ( shots is not null ) await Shot( "menu_settings" );
		(GetTree().Root.FindChild( "PauseMenu", true, false ) as PauseMenu).SetOpen( false );
		await Frames( 3 );
		Check( GetTree().Paused && MainMenu.IsOpen && !menu.OnSettings, "closing Settings did not come back to the menu" );
		Press( menu, "Multiplayer" );
		await Frames( 3 );
		Check( menu.OnOnline, "Multiplayer did not open its page" );
		if ( shots is not null ) await Shot( "menu_online" );
		Press( menu, "Back" );
		await Frames( 2 );
		Check( !menu.OnOnline, "Back did not go back" );
		// Single player: the robots, nothing about online.
		Press( menu, "Single player" );
		await Frames( 4 );
		Check( !MainMenu.IsOpen && ClassPicker.IsOpen && GetTree().Paused && !Net.Online, "Single player did not go to the robots" );
		Check( picker.FindChild( "Host", true, false ) is null && picker.FindChild( "Address", true, false ) is null, "single player still offers hosting" );
		if ( shots is not null ) { await Frames( 10 ); await Shot( "menu_picker" ); }
		Press( picker, "Back" );
		await Frames( 3 );
		Check( MainMenu.IsOpen && GetTree().Paused, "the picker's Back did not open the menu" );
		// Hosting goes to the robots too, with the game running on behind.
		Press( menu, "Multiplayer" );
		Press( menu, "Host a game" );
		await Frames( 4 );
		Check( !MainMenu.IsOpen && ClassPicker.IsOpen && Net.IsHost && !GetTree().Paused, "hosting did not start" );
		picker.SetOpen( false );
		Net.Instance.Leave();
		await Frames( 4 );
		// A join with nobody there says so and stays on the page.
		menu.SetOpen( true );
		Press( menu, "Multiplayer" );
		(menu.FindChild( "Address", true, false ) as LineEdit).Text = "";
		Press( menu, "Join" );
		await Frames( 3 );
		Check( MainMenu.IsOpen && menu.OnOnline && !Net.Online && (menu.FindChild( "Status", true, false ) as Label).Text.Length > 0, "joining with no address did not say so" );
		menu.SetOpen( false );
		await Frames( 2 );
		Check( !GetTree().Paused && !ClassPicker.IsOpen, "closing the menu left the game paused" );
		Finish();
	}
}
