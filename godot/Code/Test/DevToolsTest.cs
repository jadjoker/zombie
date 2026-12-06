using Godot;

/// <summary>
/// --devtools: the dev menu's testing tools. Bulk spawn (counts typed and stepped, Spawn all brings every one, round
/// the player), the skill tree sections (max one, reset one, max the robot, clear), Go to wave, and the test kit.
/// With --devroom it runs in the dev room and checks it first: flat floor, no mines, no dive, spawning off, god mode.
/// Headless.
/// </summary>
public partial class AutoTest
{
	async Task DevToolsTest()
	{
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		var director = WaveDirector.Current;
		var menu = GetTree().Root.FindChild( "DevMenu", true, false ) as DevMenu;
		Check( menu is not null && director is not null, "no dev menu or wave director" );
		if ( menu is null || director is null ) { GD.Print( "[autotest] done" ); GetTree().Quit(); return; }

		// ---- The dev room ----
		if ( DevRoom.Active )
		{
			for ( var waited = 0f; waited < 15f && !DevRoom.Ready; waited += 0.2f ) await Wait( 0.2f );
			await Wait( 0.5f );
			var onNav = Nav.Closest( player, player.GlobalPosition ).DistanceTo( player.GlobalPosition );
			GD.Print( $"[autotest] devtools: dev room ready {DevRoom.Ready}, terrain {SeaTerrain.Active}, mines {SeaMine.All.Count}, dived {!DockHouse.WeaponsHeld}, spawning paused {director.SpawningPaused}, god {survivor.Health.Invulnerable}, {onNav:0.00} m off the navmesh, enemies {CreatureRegistry.Alive().Count()}" );
			Check( DevRoom.Ready, "the dev room never got ready" );
			Check( !SeaTerrain.Active && SeaMine.All.Count == 0, "the dev room has terrain or mines" );
			Check( !DockHouse.WeaponsHeld, "the dev room still waits for the dive" );
			Check( director.SpawningPaused && survivor.Health.Invulnerable, "the dev room spawns waves or has no god mode" );
			Check( onNav < 1.5f, "the dev room left the player off the floor" );
			await Wait( 3f );
			var sounds = Sfx.Requested.Where( kv => kv.Value.Found ).Select( kv => kv.Key ).ToList();
			Check( sounds.Count == 0, "the dev room made sounds by itself: " + string.Join( ", ", sounds ) );
			GD.Print( "[autotest] devtools: sounds on arrival: " + string.Join( ", ", Sfx.Requested.Where( kv => kv.Value.Found ).Select( kv => $"{kv.Key} x{kv.Value.Count}" ) ) );
			Check( CreatureRegistry.Alive().Count() == 0, "something spawned in the dev room by itself" );
			menu.TestShow( "World" );
			Check( menu.FindChip( "Leave the dev room" ) is not null, "the dev menu has no way out of the dev room" );
			menu.SetOpen( false );
		}
		else
		{
			DockHouse.Current?.SkipDive();
			await WaitForNav();
			var (spot, yaw) = OpenLane( 12f );
			player.GlobalPosition = spot + Vector3.Up * 0.1f;
			player.EyeAngles = new Angles( 0f, yaw, 0f );
			survivor.Health.Invulnerable = true;
		}
		DevFlags.FreezeEnemies = true;
		await Wait( 0.5f );

		// ---- Bulk spawn ----
		var waveBefore = director.Wave;
		await Wait( 2f );
		if ( DevRoom.Active ) Check( director.Wave == waveBefore && director.Sandbox, $"the dev room ran waves by itself ({waveBefore} -> {director.Wave})" );
		menu.TestShow( "Enemies", "bulk" );
		await Wait( 0.1f );
		menu.TestPress( "Clear counts" );
		DevMenu.SetBulk( WaveDirector.EnemyKind.Crab, 4 );
		DevMenu.SetBulk( WaveDirector.EnemyKind.Squilien, 2 );
		menu.TestShow( "Enemies", "bulk" );
		// Typing a count into a kind's box, and the + button.
		var field = menu.FindChildren( "*", "LineEdit", true, false ).OfType<LineEdit>().FirstOrDefault( l => l.GetParent()?.GetChildren().OfType<Label>().Any( x => x.Text == "Puffer bomber" ) == true );
		Check( field is not null, "no count box for the puffer in Bulk spawn" );
		field?.EmitSignal( LineEdit.SignalName.TextChanged, "2" );
		var plus = field?.GetParent().GetChildren().OfType<Button>().FirstOrDefault( b => b.Text == "+" );
		plus?.EmitSignal( BaseButton.SignalName.Pressed );
		var before = CreatureRegistry.Alive().Count();
		var spawnAll = menu.FindChip( "Spawn all" );
		GD.Print( $"[autotest] devtools: {spawnAll?.Text}" );
		Check( spawnAll?.Text == "Spawn all (9)", $"Spawn all says {spawnAll?.Text}, not 9 (4 crabs, 2 squiliens, 3 puffers)" );
		menu.TestPress( "Spawn all" );
		Check( !DevMenu.IsOpen, "Spawn all did not close the menu" );
		await Wait( 1.5f );
		var all = CreatureRegistry.Alive().ToList();
		var crabs = all.Count( n => n is JunkCrab );
		var squiliens = Squilien.All.Count( s => !s.IsDead );
		var near = all.Count( n => n.GlobalPosition.DistanceTo( player.GlobalPosition ) < 30f );
		GD.Print( $"[autotest] devtools: bulk spawn {before} -> {all.Count} enemies ({crabs} crabs, {squiliens} squiliens), {near} within 30 m" );
		Check( all.Count - before >= 9, $"Spawn all made {all.Count - before}, not 9" );
		Check( crabs >= 4 && squiliens >= 2, "Spawn all missed a kind" );
		Check( near >= 9, "bulk spawned enemies are not round the player" );
		await Shot( "devtools_bulk" );
		director.ClearEnemies();
		DevMenu.SetBulk( WaveDirector.EnemyKind.Crab, 500 );
		menu.TestShow( "Enemies", "bulk" );
		Check( menu.FindChip( "Spawn all" )?.Text == $"Spawn all ({DevMenu.BulkMax + 5})", "a count went past the cap" );
		menu.TestPress( "Clear counts" );

		// ---- Skill tree sections ----
		var skills = PlayerSkills.Of( player );
		var robot = RobotClass.Current.Id;
		int Full( int tree ) => Skills.Tree( robot, tree ).Sum( d => d.Max );
		skills.Clear();
		var name0 = Skills.TreeName( robot, 0 );
		menu.TestShow( "Player", "skill" );
		Check( menu.TestPress( $"Max {name0}" ), $"no Max {name0} button" );
		GD.Print( $"[autotest] devtools: Max {name0}: {skills.TreePoints( robot, 0 )}/{Full( 0 )}, the other trees {skills.TreePoints( robot, 1 )} {skills.TreePoints( robot, 2 )}" );
		Check( skills.TreePoints( robot, 0 ) == Full( 0 ) && skills.TreePoints( robot, 1 ) == 0 && skills.TreePoints( robot, 2 ) == 0, "Max one section did not fill only that section" );
		var capstone = Skills.Tree( robot, 0 ).First( d => d.Capstone );
		Check( skills.Rank( capstone.Id ) == capstone.Max, "the maxed section's capstone does not count" );
		var name2 = Skills.TreeName( robot, 2 );
		Check( menu.TestPress( $"Max {name2}" ), $"no Max {name2} button" );
		Check( menu.TestPress( $"Reset {name0}" ), $"no Reset {name0} button" );
		Check( skills.TreePoints( robot, 0 ) == 0 && skills.TreePoints( robot, 2 ) == Full( 2 ), "Reset one section touched another" );
		menu.TestPress( "Max this robot's skills" );
		Check( Enumerable.Range( 0, 3 ).All( t => skills.TreePoints( robot, t ) == Full( t ) ), "Max this robot's skills left a section short" );
		menu.TestPress( "Max every robot's skills" );
		Check( RobotClass.All.All( r => Enumerable.Range( 0, 3 ).All( t => skills.TreePoints( r.Id, t ) == Skills.Tree( r.Id, t ).Sum( d => d.Max ) ) ), "Max every robot's skills left one short" );
		menu.TestPress( "Clear skills" );
		Check( RobotClass.All.All( r => Enumerable.Range( 0, 3 ).All( t => skills.TreePoints( r.Id, t ) == 0 ) ), "Clear skills left points" );

		// ---- The model viewer: a held click (looking round) doesn't fire the gun ----
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var gun = inventory.Current;
		gun?.RefillAmmo();
		var ammo = gun?.Ammo ?? 0;
		menu.TestShow( "Enemies", "model viewer" );
		Check( menu.TestPress( "Open the model viewer" ), "no Open the model viewer button" );
		await Wait( 0.3f );
		Input.MouseMode = Input.MouseModeEnum.Captured;   // as when a button is held to look round
		Input.ActionPress( "attack1" );
		await Wait( 0.8f );
		Input.ActionRelease( "attack1" );
		GD.Print( $"[autotest] devtools: model viewer open {ModelViewer.IsOpen}, {gun?.DisplayName} ammo {ammo} -> {gun?.Ammo} with fire held" );
		Check( ModelViewer.IsOpen && gun is not null && gun.Ammo == ammo, "the gun fired in the model viewer" );
		ModelViewer.Instance?.Close();
		await Wait( 0.3f );
		Input.ActionPress( "attack1" );
		await Wait( 0.5f );
		Input.ActionRelease( "attack1" );
		Check( gun is null || gun.Ammo < ammo, "the gun did not fire after the model viewer closed" );

		// ---- Test kit ----
		survivor.Health.Invulnerable = false;
		DevFlags.FreezeEnemies = false;
		menu.TestShow( "Player", "test kit" );
		Check( menu.TestPress( "Test kit" ), "no Test kit button" );
		var guns = player.GetChildren().OfType<PlayerWeapon>().ToList();
		Check( survivor.Health.Invulnerable && DevFlags.FreezeEnemies && guns.All( w => w.InfiniteAmmo ), "the test kit missed god mode, infinite ammo or frozen enemies" );
		var points = survivor.Points;
		menu.TestShow( "Player" );
		menu.TestPress( "+10000 points" );
		Check( survivor.Points >= points + 10000, "+10000 points gave less" );

		// ---- Go to wave ----
		menu.TestShow( "World", "wave" );
		var waveBox = menu.FindChildren( "*", "LineEdit", true, false ).OfType<LineEdit>().FirstOrDefault( l => l.GetParent()?.GetChildren().OfType<Label>().Any( x => x.Text == "Go to wave" ) == true );
		Check( waveBox is not null, "no wave box" );
		waveBox?.EmitSignal( LineEdit.SignalName.TextChanged, "17" );
		menu.TestShow( "World", "wave" );
		Check( menu.TestPress( "Go to wave 17" ), "no Go to wave 17 button" );
		menu.SetOpen( false );
		await Wait( 1f );
		GD.Print( $"[autotest] devtools: Go to wave 17: wave {director.Wave}, {director.State}" );
		Check( director.Wave is 16 or 17, $"Go to wave 17 left the wave at {director.Wave}" );

		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
