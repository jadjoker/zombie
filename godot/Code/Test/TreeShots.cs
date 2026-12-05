using Godot;

/// <summary>
/// `--treeshots`: every robot's skill tree page in the pause menu. For each robot: all 21 skills on screen, no caption
/// or detail line spilling out of its box, every skill (and Resume and the menu arrow) reachable with a pad's d-pad from
/// Resume, and every skill's text filled in for each rank. With --shots (a window): a shot of each page with a few
/// points spent, `tree_<robot id>.png`.
/// </summary>
public partial class AutoTest
{
	async Task TreeShots()
	{
		DevFlags.FreezeEnemies = true;
		if ( WaveDirector.Current is { } director ) director.SpawningPaused = true;
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var pause = GetTree().Root.FindChild( "PauseMenu", true, false ) as PauseMenu;
		Check( pause is not null, "there is no pause menu" );
		if ( pause is null ) { Finish(); return; }
		var view = GetViewport().GetVisibleRect();

		foreach ( var robot in RobotClass.All )
		{
			RobotClass.Pick( robot, player );
			await Wait( 0.3f );
			var skills = PlayerSkills.Of( player );
			skills.Clear();
			skills.Grant( 22 );
			// A page mid run: a full first row and some of the second in the primary, a capstone in the core, a little
			// in the secondary, so locked, open, buyable and full skills all show.
			foreach ( var d in Skills.Of( robot.Id ) )
			{
				var r = d.Tree switch
				{
					0 => d.Row == 0 ? d.Max : d.Row == 1 ? 2 : 0,
					1 => d.Row == 0 && d == Skills.Tree( robot.Id, 1 ).First() ? 2 : 0,
					_ => d.Row < 3 ? 2 : 1,
				};
				skills.Set( d.Id, r );
			}

			// Every rank's text is filled in, and says no stale robot's name.
			foreach ( var d in Skills.Of( robot.Id ) )
				for ( var n = 1; n <= d.Max; n++ )
				{
					var says = d.Says( n );
					if ( n == 1 || n == d.Max ) GD.Print( $"[autotest] treeshots: text {robot.Name} {Skills.TreeName( robot.Id, d.Tree )} r{d.Row} {d.Name} {n}/{d.Max}: {says}" );
					Check( !string.IsNullOrWhiteSpace( says ) && !says.Contains( "NaN" ) && !says.Contains( "Infinity" ), $"{robot.Name}'s {d.Name} at {n} says \"{says}\"" );
					Check( !says.Contains( "Ram-Bot" ) && !says.Contains( "Coral" ) && !says.Contains( "Goo-Bot" ), $"{robot.Name}'s {d.Name} names a cut or renamed robot" );
				}

			pause.SetOpen( true );
			await Wait( 0.4f );
			var page = pause.FindChild( "SkillTreePage", true, false ) as SkillTreePage;
			var nodes = page?.FindChildren( "*", "", true, false ).OfType<SkillNode>().Where( n => n.IsVisibleInTree() ).ToList() ?? new();
			Check( nodes.Count == 21 && nodes.All( n => n.Def.Robot == robot.Id ), $"{robot.Name}'s page shows {nodes.Count} skills, or another robot's" );

			// Layout: on screen, captions inside their cell, tree titles inside their panel.
			foreach ( var n in nodes )
			{
				Check( view.Encloses( n.GetGlobalRect() ), $"{robot.Name}'s {n.Def.Name} is off screen ({n.GetGlobalRect()})" );
				if ( n.Caption is { } c )
				{
					var cell = c.GetParent<Control>().GetGlobalRect();
					var need = c.GetMinimumSize().X;
					Check( c.GetGlobalRect().Size.X >= need - 0.5f && cell.Grow( 1f ).Encloses( c.GetGlobalRect() ), $"{robot.Name}'s caption \"{c.Text}\" spills out of its cell" );
				}
			}
			foreach ( var panel in page.FindChildren( "Tree *", "PanelContainer", true, false ).OfType<Control>() )
			{
				Check( view.Encloses( panel.GetGlobalRect() ), $"{robot.Name}'s {panel.Name} is off screen ({panel.GetGlobalRect()} in {view})" );
				foreach ( var l in panel.FindChildren( "*", "Label", true, false ).OfType<Label>() )
					Check( l.AutowrapMode != TextServer.AutowrapMode.Off || panel.GetGlobalRect().Grow( 1f ).Encloses( l.GetGlobalRect() ), $"{robot.Name}'s \"{l.Text}\" spills out of {panel.Name}" );
			}
			GD.Print( $"[autotest] treeshots: {robot.Name}: page {page.GetGlobalRect()}, trees {string.Join( " ", page.FindChildren( "Tree *", "PanelContainer", true, false ).OfType<Control>().Select( p => p.GetGlobalRect().Size.X.ToString( "0" ) ) )}" );

			// The pad: from Resume, the d-pad reaches every skill, Resume and the menu arrow.
			var start = page.ResumeButton;
			var seen = new HashSet<Control> { start };
			var queue = new Queue<Control>();
			queue.Enqueue( start );
			while ( queue.Count > 0 )
			{
				var at = queue.Dequeue();
				foreach ( var side in new[] { Side.Left, Side.Right, Side.Top, Side.Bottom } )
				{
					var next = at.FindValidFocusNeighbor( side );
					if ( next is not null && next.IsVisibleInTree() && seen.Add( next ) ) queue.Enqueue( next );
				}
			}
			var unreached = nodes.Where( n => !seen.Contains( n ) ).Select( n => n.Def.Name ).ToList();
			Check( unreached.Count == 0, $"{robot.Name}: the d-pad can't reach {string.Join( ", ", unreached )}" );
			Check( seen.Contains( page.MenuArrow ), $"{robot.Name}: the d-pad can't reach the menu arrow" );
			// Down from a capstone and up from a first row skill go somewhere on the page (no dead ends).
			foreach ( var n in nodes )
				foreach ( var side in new[] { Side.Left, Side.Right, Side.Top, Side.Bottom } )
					if ( n.FindValidFocusNeighbor( side ) is { } to && to is not SkillNode && to != page.ResumeButton && to != page.MenuArrow )
						Check( false, $"{robot.Name}: {side} from {n.Def.Name} goes to {to.Name}" );

			// The detail panel for every skill fits (the longest descriptions wrap, they don't push the page off).
			foreach ( var n in nodes )
			{
				n.GrabFocus();
				await Wait( 0.02f );
				var bottom = page.FindChildren( "*", "Button", true, false ).OfType<Button>().First( b => b == page.ResumeButton ).GetGlobalRect();
				Check( view.Encloses( bottom ), $"{robot.Name}'s {n.Def.Name} pushes Resume off screen ({bottom})" );
				var panels = page.FindChildren( "Tree *", "PanelContainer", true, false ).OfType<Control>();
				Check( panels.All( p => view.Encloses( p.GetGlobalRect() ) ), $"{robot.Name}'s {n.Def.Name} detail pushes the trees off screen" );
			}

			var focus = nodes.FirstOrDefault( n => n.Def.Tree == 0 && n.Def.Row == 1 ) ?? nodes[0];
			focus.GrabFocus();
			await Wait( 0.3f );
			if ( shots is not null ) await Shot( $"tree_{robot.Id}" );
			pause.SetOpen( false );
			await Wait( 0.2f );
		}
		Finish();
	}
}
