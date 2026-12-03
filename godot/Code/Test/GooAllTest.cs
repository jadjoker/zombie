using Godot;

/// <summary>
/// --gooall (a window for --shots): the Goo Gun's stream held on every kind of enemy in turn; for each, where the goo ball
/// sat (off its nearest hit part, inside or outside), how many lumps, and a close picture. For finding goo that sticks wrong.
/// </summary>
public partial class AutoTest
{
	async Task GooAllTest()
	{
		var a = await ToyArena( RobotClass.GooBot, "goobot_portrait" );
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var goo = inventory.Weapons.First( w => w.Goo );
		inventory.Select( goo, force: true );
		goo.InfiniteAmmo = true;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		DevFlags.FreezeEnemies = true;
		var d = WaveDirector.Current;
		var kinds = new[]
		{
			WaveDirector.EnemyKind.Crab, WaveDirector.EnemyKind.HermitCrab, WaveDirector.EnemyKind.Bloober, WaveDirector.EnemyKind.Squilien, WaveDirector.EnemyKind.Spider,
			WaveDirector.EnemyKind.RockyShark, WaveDirector.EnemyKind.Angler, WaveDirector.EnemyKind.FishSwarm, WaveDirector.EnemyKind.Stingray, WaveDirector.EnemyKind.Puffer,
			WaveDirector.EnemyKind.Cleaner, WaveDirector.EnemyKind.Warden, WaveDirector.EnemyKind.Shrimp, WaveDirector.EnemyKind.Mantis, WaveDirector.EnemyKind.Charioteer,
			WaveDirector.EnemyKind.Philosopher, WaveDirector.EnemyKind.Turtle, WaveDirector.EnemyKind.Mermaid, WaveDirector.EnemyKind.Seahorse, WaveDirector.EnemyKind.Boss,
		};
		var only = OS.GetCmdlineUserArgs().Contains( "--only" ) ? OS.GetCmdlineUserArgs()[Array.IndexOf( OS.GetCmdlineUserArgs(), "--only" ) + 1].Split( ',' ) : null;
		foreach ( var kind in kinds )
		{
			if ( only is not null && !only.Contains( kind.ToString(), StringComparer.OrdinalIgnoreCase ) ) continue;
			Stand( a );
			var at = Nav.Closest( player, a.Spot + a.Ahead * 9f );
			var node = d.SpawnAt( kind, at, a.Spot );
			if ( node is not Creature c ) { GD.Print( $"[autotest] gooall {kind}: did not spawn" ); continue; }
			c.Health.ResetTo( 20000f );
			await Wait( 1.2f );
			if ( !IsInstanceValid( c ) ) continue;
			var target = SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up * 1.2f );
			for ( var t = 0f; t < 1.1f; t += 1f / 30f ) { AimAt( SkillFx.NearestPart( c, target ) ); goo.TestSpray( 1f / 30f ); await Wait( 1f / 30f ); }
			await Wait( 0.7f );
			if ( !IsInstanceValid( c ) ) { GD.Print( $"[autotest] gooall {kind}: gone" ); continue; }
			var ball = GooBall.Of( c );
			var hits = GooFx.BlobHits;
			var report = $"[autotest] gooall {kind}: ";
			if ( ball is null ) report += "no ball";
			else
			{
				var heart = ball.HeartAt ?? Vector3.Zero;
				var partD = CreaturePart.All.Where( p => p.Creature == c && IsInstanceValid( p ) ).Select( p => p.GlobalPosition.DistanceTo( heart ) ).DefaultIfEmpty( 99f ).Min();
				var far = ball.Lumps.Select( l => l.At.DistanceTo( heart ) ).DefaultIfEmpty( 0f ).Max();
				var sizes = ball.Lumps.Select( l => l.Size ).ToList();
				report += $"{ball.Blobs} blobs, {sizes.Count} lumps, heart {partD:0.00} m from its nearest part, furthest lump {far:0.00} m from the heart, lump size {sizes.DefaultIfEmpty( 0f ).Min():0.00}-{sizes.DefaultIfEmpty( 0f ).Max():0.00}, holders {string.Join( ",", ball.Lumps.Select( l => l.Holder?.Name.ToString() ).Distinct() )}";
				if ( shots is not null )
				{
					DevFlags.HideWeapon = true;
					var stand = heart + (player.GlobalPosition - heart).Flat().Normalized() * 3.2f;
					player.GlobalPosition = stand with { Y = Sculpt.FloorBelow( player, stand + Vector3.Up * 2f, 10f ) + 0.1f };
					player.Velocity = Vector3.Zero;
					await Wait( 0.1f );
					AimAt( heart );
					await Wait( 0.15f );
					AimAt( heart );
					await Shot( $"goo_{kind}" );
					DevFlags.HideWeapon = false;
				}
			}
			GD.Print( report );
			if ( IsInstanceValid( c ) ) c.QueueFree();
			foreach ( var b in GooBall.All.ToList() ) b.QueueFree();
			await Wait( 0.3f );
		}
		Done();
	}
}
