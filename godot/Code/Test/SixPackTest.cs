using Godot;

/// <summary>
/// The six-pack eels (--sixpack, issue #63): the wave's Bloober spawn is a six-pack of six small eels sharing the
/// Bloober's health, held in their loops as the pack swims and bites; a hit on an eel shows in the pack's health; shooting
/// the ring snaps it and the six pop out and hunt on their own; the pack dies (one wave kill) with its last eel, and a
/// kill on the pack itself takes its eels too. With --shots (a window), pictures of the pack and of the snap.
/// </summary>
public partial class AutoTest
{
	async Task SixPackTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var d = WaveDirector.Current;
		d.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		await WaitForNav();
		var (open, yaw) = OpenLane( 14f );
		player.GlobalPosition = open + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		player.EyeAngles = new Angles( 0f, yaw, 0f );
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		void Hold() => player.GlobalPosition = player.GlobalPosition with { X = open.X, Z = open.Z };

		// A pack holds 3 to 6 eels (user's ask), the ring always six loops, a sixth of the full pack's health each.
		var rolls = Enumerable.Range( 0, 400 ).Select( _ => SixPack.RollEels() ).ToList();
		GD.Print( $"[autotest] sixpack: eels per pack over 400 rolls {rolls.Min()} to {rolls.Max()}, {rolls.Distinct().Count()} sizes" );
		Check( rolls.Min() == SixPack.FewestEels && rolls.Max() == SixPack.Count && rolls.Distinct().Count() == SixPack.Count - SixPack.FewestEels + 1, "packs do not hold 3 to 6 eels" );
		SixPack.TestEels = 3;
		var small = d.SpawnAt( WaveDirector.EnemyKind.Bloober, open + ahead * 9f, open ) as SixPack;
		await Wait( 0.4f );
		var loopsShown = small?.GetNodeOrNull( "Ring" )?.GetChildCount() ?? 0;
		GD.Print( $"[autotest] sixpack: a 3-eel pack: eels {small?.Eels.Count ?? 0}, packed {small?.Held ?? 0}, loops {loopsShown}, health {small?.Health.Current ?? 0f:0} of {small?.Health.MaxHealth ?? 0f:0}" );
		Check( small is { Held: 3 } && small.Eels.Count == 3 && loopsShown == SixPack.Count, "a 3-eel pack did not hold 3 eels in a six-loop ring" );
		Check( small is not null && small.Eels.All( e => MathF.Abs( e.Health.MaxHealth * 3f - small.Health.MaxHealth ) < 0.5f ), "a 3-eel pack's health is not its eels' total" );
		// One ammo box per pack at most (user's ask 12/10): every eel and the ring roll a sure ammo drop, one lands.
		if ( small is not null )
		{
			int Boxes() => GetTree().CurrentScene.GetChildren().Count( n => n is AmmoPickup );
			var boxesBefore = Boxes();
			var chance = AmmoPickup.DropChance;
			AmmoPickup.DropChance = 1f;
			foreach ( var e in small.Eels ) PerkPickup.MaybeDrop( e );
			PerkPickup.MaybeDrop( small );
			AmmoPickup.DropChance = chance;
			var boxes = Boxes() - boxesBefore;
			GD.Print( $"[autotest] sixpack: ammo boxes from one pack with every roll ammo {boxes}" );
			Check( boxes == 1, $"a six-pack dropped {boxes} ammo boxes (one at most)" );
			foreach ( var n in GetTree().CurrentScene.GetChildren() ) if ( n is AmmoPickup ) n.QueueFree();
		}
		if ( small is not null ) { foreach ( var e in small.Eels ) if ( IsInstanceValid( e ) ) e.QueueFree(); small.QueueFree(); }
		await Wait( 0.2f );
		SixPack.TestEels = SixPack.Count;

		// The wave's Bloober is a six-pack now.
		var kills = d.Kills;
		var node = d.SpawnAt( WaveDirector.EnemyKind.Bloober, open + ahead * 9f, open );
		var pack = node as SixPack;
		await Wait( 0.4f );
		var total = pack?.Health?.MaxHealth ?? 0f;
		GD.Print( $"[autotest] sixpack: spawned {node?.GetType().Name}, eels {pack?.Eels.Count ?? 0}, packed {pack?.Held ?? 0}, health {total:0}" );
		Check( pack is not null, $"the wave's Bloober spawn made a {node?.GetType().Name ?? "nothing"}, not a six-pack" );
		if ( pack is null ) { GD.Print( "[autotest] done" ); GetTree().Quit(); return; }
		Check( pack.Eels.Count == SixPack.Count && pack.Held == SixPack.Count, $"the six-pack holds {pack.Held} of {pack.Eels.Count} eels" );
		Check( pack.Eels.All( e => e.Small && MathF.Abs( e.Health.MaxHealth - total / SixPack.Count ) < 0.5f ), "the eels are not small or don't share the pack's health six ways" );
		Check( !pack.IsEnemy && pack.Eels.All( e => e.IsEnemy ), "the pack itself is a target (skills would hit twice)" );

		// It swims in holding its eels in their loops, and bites.
		var bites = SixPack.Bites;
		var spread = 0f;
		for ( var t = 0f; t < 10f && SixPack.Bites == bites; t += 0.05f )
		{
			Hold();
			foreach ( var e in pack.Eels ) spread = MathF.Max( spread, e.GlobalPosition.DistanceTo( pack.GlobalPosition ) );
			await Wait( 0.05f );
		}
		GD.Print( $"[autotest] sixpack: bites {SixPack.Bites - bites}, eels at most {spread:0.00} m from the ring" );
		Check( SixPack.Bites > bites, "the six-pack never bit the player" );
		Check( spread < SixPack.Gap * 1.6f + SixPack.HeadOut, $"an eel left its loop while packed ({spread:0.00} m)" );
		if ( shots is not null )
		{
			DevFlags.FreezeEnemies = true;
			var eye = pack.GlobalPosition + pack.GlobalBasis * new Vector3( 1.2f, 0.6f, -2.2f );
			Transform3D? view = new Transform3D( Shapes.LookAt( pack.GlobalPosition - eye ), eye );
			player.CameraOverride = _ => view;
			player.ThirdPerson = true;
			await Wait( 0.2f );
			await Shot( "sixpack" );
			player.CameraOverride = null;
			player.ThirdPerson = false;
			DevFlags.FreezeEnemies = false;
		}

		// The first hit on a packed eel: no damage, the plastic snaps and the six hunt on their own (playtest).
		var first = pack.Eels[0];
		var before = pack.Health.Current;
		var freed = SixPack.Freed;
		var surrounded = Bloober.Surrounded;
		var head = CreaturePart.All.FirstOrDefault( p => p.Creature == first && p.Index == 0 );
		head?.ReceiveShot( 40f, head, Vector3.Forward, head.GlobalPosition, player.GlobalPosition, player, false );
		await Wait( 0.1f );
		var living = pack.Eels.Count( e => IsInstanceValid( e ) && !e.IsDead );
		GD.Print( $"[autotest] sixpack: first hit on a packed eel, the pack went {before:0} to {pack.Health.Current:0}, ring broken {pack.Broken}, freed {SixPack.Freed - freed} of {living}" );
		Check( MathF.Abs( pack.Health.Current - before ) < 0.5f, "the first hit on the wrapped pack did damage" );
		Check( pack.Broken && SixPack.Freed - freed == living && pack.Held == 0, "the first hit did not snap the plastic and free the eels" );
		Check( !pack.IsDead && living == SixPack.Count, "snapping the ring killed the pack or its eels" );
		// Out of the plastic (after the snap's grace) a hit lands, and shows in the pack's health.
		await Wait( SixPack.SnapGrace );
		before = pack.Health.Current;
		head?.ReceiveShot( 6f, head, Vector3.Forward, head.GlobalPosition, player.GlobalPosition, player, false );
		await Wait( 0.1f );
		GD.Print( $"[autotest] sixpack: a freed eel shot, the pack went {before:0} to {pack.Health.Current:0}" );
		Check( pack.Health.Current < before - 1f, "a hit on a freed eel did not show in the pack's health" );
		if ( shots is not null )
		{
			await Wait( 0.25f );
			var eye = pack.GlobalPosition + Vector3.Up * 1.5f - ahead * 2.5f + new Vector3( -ahead.Z, 0f, ahead.X ) * 2f;
			Transform3D? view = new Transform3D( Shapes.LookAt( pack.GlobalPosition - eye ), eye );
			player.CameraOverride = _ => view;
			player.ThirdPerson = true;
			await Shot( "sixpack_snap" );
			player.CameraOverride = null;
			player.ThirdPerson = false;
		}
		var biting = false;
		var apart = 0f;
		var ringAt = -1f;
		var since = 0f;
		for ( ; since < 8f && !biting; since += 0.05f )
		{
			Hold();
			foreach ( var e in pack.Eels )
			{
				if ( !IsInstanceValid( e ) || e.IsDead ) continue;
				biting |= e.Biting;
				foreach ( var o in pack.Eels ) if ( IsInstanceValid( o ) && o != e ) apart = MathF.Max( apart, e.GlobalPosition.DistanceTo( o.GlobalPosition ) );
			}
			if ( ringAt < 0f && Bloober.Surrounded > surrounded ) ringAt = since;
			await Wait( 0.05f );
		}
		for ( ; since < Bloober.SurroundTime; since += 0.05f ) { Hold(); await Wait( 0.05f ); }
		var ringed = Bloober.Surrounded - surrounded;
		GD.Print( $"[autotest] sixpack: freed eels spread {apart:0.0} m apart, one biting {biting}; {ringed} of {SixPack.Count} reached their spot round the player in {Bloober.SurroundTime} s, the first after {ringAt:0.00} s" );
		Check( ringed >= SixPack.Count / 2, "the freed eels did not race to their spots round the player" );
		Check( apart > SixPack.Gap * 4f, "the freed eels did not go their own ways" );
		Check( biting, "no freed eel went for the player" );

		// The last eel's death is the pack's (one kill for the wave).
		foreach ( var e in pack.Eels.ToList() ) if ( IsInstanceValid( e ) && !e.IsDead ) e.Health.OnDamage( new DamageInfo { Damage = 1_000_000f, Attacker = player } );
		await Wait( 0.3f );
		GD.Print( $"[autotest] sixpack: eels dead, pack dead {pack.IsDead}, wave kills +{d.Kills - kills}" );
		Check( pack.IsDead && d.Kills - kills == 1, $"the pack did not die as one wave kill with its eels (+{d.Kills - kills})" );

		// A blast on a wrapped pack (not a shot) only snaps the plastic too; then a kill on the pack itself takes its eels.
		var second = d.SpawnAt( WaveDirector.EnemyKind.Bloober, open + ahead * 10f, open ) as SixPack;
		await Wait( 0.4f );
		var eels = second?.Eels.ToList() ?? new List<Bloober>();
		var full = second?.Health.Current ?? 0f;
		// One blow on all six at once (an anchor swing, user's ask): it only snaps the plastic, every eel lives.
		foreach ( var e in eels ) e.Health.OnDamage( new DamageInfo { Damage = 400f, Attacker = player, Position = e.GlobalPosition, Origin = player.GlobalPosition } );
		await Wait( 0.1f );
		var survived = eels.Count( e => IsInstanceValid( e ) && !e.IsDead );
		GD.Print( $"[autotest] sixpack: one blow on all {eels.Count} wrapped eels, {survived} still alive" );
		Check( eels.Count == SixPack.Count && survived == SixPack.Count, "one blow on all the wrapped eels killed some (it should only snap the plastic)" );
		GD.Print( $"[autotest] sixpack: a blast on a wrapped eel: broken {second?.Broken}, health {full:0} to {second?.Health.Current ?? 0f:0}, eel health x{SixPack.HealthScale}" );
		Check( second is { Broken: true } && MathF.Abs( second.Health.Current - full ) < 0.5f, "a blast on the wrapped pack did damage or left the plastic on" );
		second?.Health.OnDamage( new DamageInfo { Damage = 1_000_000f, Attacker = player } );
		await Wait( 0.3f );
		GD.Print( $"[autotest] sixpack: the pack killed outright: {eels.Count( e => IsInstanceValid( e ) && !e.IsDead )} of {eels.Count} eels left" );
		Check( eels.Count == SixPack.Count && eels.All( e => !IsInstanceValid( e ) || e.IsDead ), "killing the pack left eels alive" );
		await Wait( 2f );
		GD.Print( $"[autotest] sixpack: left {SixPack.All.Count} packs, {Bloober.All.Count} eels, {GetTree().CurrentScene.FindChildren( "Ring Bit", "", true, false ).Count} ring bits" );
		Check( SixPack.All.Count == 0 && Bloober.All.Count == 0, "packs or eels were left after they died" );

		// Far from every player an eel's body is posed every other frame (host performance); near, every frame.
		var me = player.GlobalPosition;
		var near = Bloober.Spawn( GetTree().CurrentScene, Nav.Closest( player, me + ahead * 6f ) + Vector3.Up * 0.5f, 500f );
		var far = Bloober.Spawn( GetTree().CurrentScene, Nav.Closest( player, me + ahead * (Bloober.FarAway + 15f) ) + Vector3.Up * 0.5f, 500f );
		DevFlags.FreezeEnemies = true;
		await Wait( 0.5f );
		var (n0, f0) = (near.Poses, far.Poses);
		await Wait( 1f );
		var (nearPoses, farPoses) = (near.Poses - n0, far.Poses - f0);
		DevFlags.FreezeEnemies = false;
		var farGap = far.GlobalPosition.DistanceTo( me );
		GD.Print( $"[autotest] sixpack: body poses in a second: near {nearPoses}, far {farPoses} ({farGap:0} m away)" );
		Check( farGap < Bloober.FarAway || (nearPoses > 10 && farPoses < nearPoses * 0.7f && farPoses > nearPoses * 0.3f), "a far eel's body was not posed every other frame" );
		near.QueueFree(); far.QueueFree();

		GD.Print( "[autotest] done" );
		GetTree().Quit();
	}
}
