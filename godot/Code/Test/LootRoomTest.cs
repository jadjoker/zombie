using Godot;

/// <summary>
/// Loot rooms and relics (--lootrooms): four cabins in the wreck have shut doors (two rare), still on the navmesh behind
/// them; walking up opens one and guards burst up that are not part of the round; the chest stays locked until they are
/// dead, then pays (a common room: points, ammo, health) or gives a relic (a rare room); a third relic swaps for one
/// held. Then each relic's effect on its own. With --shots (a window): a rare door, a cabin with its guards, the relic
/// over a chest, the HUD with the swap question.
/// </summary>
public partial class AutoTest
{
	async Task LootRoomTest()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var d = WaveDirector.Current;
		d.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		var survivor = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		survivor.Health.Invulnerable = true;
		Relics.Clear();
		var level = GetTree().CurrentScene as Node3D;
		AreaTwo.Go( level, player );
		await Wait( 1f );
		await WaitForNav();
		Check( SeaTerrain.Area == 2 && ShipWreck.Placed, "did not get to the wreck site" );
		var rooms = LootRoom.All.ToList();
		GD.Print( $"[autotest] loot: {rooms.Count} rooms, {rooms.Count( r => r.Rare )} rare" );
		Check( rooms.Count == LootRoom.Picks.Length && rooms.Count( r => r.Rare ) == 2, "the wreck does not have its four loot rooms, two rare" );
		foreach ( var r in rooms )
		{
			var inside = ShipWreck.World( r.InsideLocal );
			var nav = Nav.Closest( player, inside );
			Check( !r.DoorOpen && nav.DistanceTo( inside ) < 1.5f, $"{r.Name}: open at the start, or its cabin is off the navmesh ({nav.DistanceTo( inside ):0.0} m)" );
		}
		var up = ShipWreck.Frame.Basis.Y.Normalized();
		Vector3 Hall( LootRoom r, float across ) => ShipWreck.World( new Vector3( r.X + 2.5f, ShipWreck.FloorB + 0.4f, -r.Side * across ) );
		void StandAt( Vector3 at ) { player.GlobalPosition = Nav.Closest( player, at ) + Vector3.Up * 0.1f; player.Velocity = Vector3.Zero; }
		void Look( Vector3 from, Vector3 to ) { var view = new Transform3D( Basis.LookingAt( (to - from).Normalized(), up ), from ); player.CameraOverride = _ => view; }
		async Task KillGuards( LootRoom r )
		{
			foreach ( var g in r.Guards.Where( g => IsInstanceValid( g ) && !g.IsDead ).ToList() )
				g.Health.OnDamage( new DamageInfo { Damage = 1_000_000f, Attacker = survivor, Position = g.GlobalPosition } );
			await Wait( LootRoom.GuardGrace + 0.6f );
		}

		var rare = rooms.First( r => r.Rare );
		if ( shots is not null )
		{
			HideHud();
			Look( Hall( rare, 0.9f ) + up * 1.3f, ShipWreck.World( rare.DoorLocal ) + up * 1.2f );
			StandAt( Hall( rare, 3f ) );   // far enough that it stays shut
			await Wait( 0.4f );
			await Shot( "loot_door_rare" );
			player.CameraOverride = null;
			ShowHud();
		}

		// A common room: the door opens as you come, guards burst up outside the round, the chest waits for them.
		var common = rooms.First( r => !r.Rare );
		var aliveBefore = d.AliveCount;
		var spawned = LootRoom.GuardsSpawned;
		StandAt( Hall( common, -0.6f ) );
		await Wait( 0.8f );
		GD.Print( $"[autotest] loot: {common.Name} open {common.DoorOpen}, guards {common.Guards.Count} (asked {common.GuardCount}), wave alive {aliveBefore} -> {d.AliveCount}" );
		Check( common.DoorOpen, "walking up to a loot room's door did not open it" );
		Check( LootRoom.GuardsSpawned - spawned == common.GuardCount && common.Guards.Count == common.GuardCount, "the loot room's guards did not come" );
		Check( d.AliveCount == aliveBefore, "the loot room's guards count toward the round" );
		if ( shots is not null )
		{
			DevFlags.FreezeEnemies = true;
			HideHud();
			Look( ShipWreck.World( common.DoorLocal + new Vector3( 0f, 1.7f, -common.Side * 0.2f ) ), ShipWreck.World( common.ChestLocal + new Vector3( -1f, 0.3f, 0f ) ) );
			await Wait( 0.3f );
			await Shot( "loot_room_guards" );
			player.CameraOverride = null;
			ShowHud();
			DevFlags.FreezeEnemies = false;
		}
		StandAt( common.ChestWorld );
		await Wait( 0.5f );
		Check( !common.Claimed, "the chest opened with its guards alive" );
		var points = survivor.Points;
		foreach ( var w in player.GetChildren().OfType<PlayerWeapon>() ) w.SetNetAmmo( 0 );
		await KillGuards( common );
		StandAt( common.ChestWorld );
		await Wait( 0.5f );
		var full = player.GetChildren().OfType<PlayerWeapon>().All( w => w.Ammo > 0 || w.MagazineSize <= 0 );
		GD.Print( $"[autotest] loot: cleared {common.Cleared}, claimed {common.Claimed}, points +{survivor.Points - points}, ammo back {full}" );
		Check( common.Cleared && common.Claimed && survivor.Points - points >= LootRoom.CommonPoints && full, "a cleared common room's chest did not pay points and ammo" );

		// The rare rooms: a relic each; a third swaps for one held.
		var rares = rooms.Where( r => r.Rare ).ToList();
		foreach ( var r in rares )
		{
			StandAt( Hall( r, -0.6f ) );
			await Wait( 0.8f );
			await KillGuards( r );
			StandAt( r.ChestWorld );
			await Wait( 0.6f );
		}
		GD.Print( $"[autotest] loot: rare rooms claimed {rares.Count( r => r.Claimed )}, relics {string.Join( ", ", Relics.Held.Select( x => Relics.Of( x ).Name ) )}" );
		Check( rares.All( r => r.Claimed ) && Relics.Held.Count == 2, "the rare rooms did not each give a relic" );
		Check( Relics.Held.All( x => !Relics.Of( x ).OnlineOnly ), "an online only relic came out of a chest offline" );
		Check( Relics.All.All( d => Relics.Icon( d.Id ) is not null ), $"relics with no HUD icon: {string.Join( ", ", Relics.All.Where( d => Relics.Icon( d.Id ) is null ).Select( d => d.Name ) )}" );
		await Wait( 0.2f );
		Check( HudOverlays.RelicIconsShown == 2, $"the HUD shows {HudOverlays.RelicIconsShown} relic icons with two held" );
		var last = rares[^1];
		var heldBefore = Relics.Held.ToList();
		var third = Relics.Pool().First();
		last.TestOffer( third );
		StandAt( last.ChestWorld );
		await Wait( 0.3f );
		if ( shots is not null )
		{
			await Shot( "loot_swap_hud" );
			HideHud();
			Look( last.ChestWorld + up * 1.6f + (ShipWreck.World( last.DoorLocal ) - last.ChestWorld).Normalized() * 2.2f, last.ChestWorld + up * 1.1f );
			await Wait( 0.3f );
			await Shot( "loot_relic" );
			player.CameraOverride = null;
			ShowHud();
		}
		Check( Relics.Held.Count == 2 && last.Offer == third, "a third relic was taken with two held" );
		last.SwapTo( 1 );
		GD.Print( $"[autotest] loot: swapped, held {string.Join( ", ", Relics.Held.Select( x => Relics.Of( x ).Name ) )}, on the chest {(last.Offer is { } o ? Relics.Of( o ).Name : "nothing")}" );
		Check( Relics.Held[1] == third && last.Offer == heldBefore[1] && Relics.Held[0] == heldBefore[0], "swapping a relic did not trade it for the one on the chest" );

		await RelicEffects( survivor );
		Done();
	}

	async Task RelicEffects( PlayerSurvivor survivor )
	{
		var d = WaveDirector.Current;
		var health = survivor.Health;
		var open = player.GlobalPosition;
		var (lane, yaw) = OpenLane( 10f );
		player.GlobalPosition = lane + Vector3.Up * 0.1f;
		player.Velocity = Vector3.Zero;
		var ahead = new Angles( 0f, yaw, 0f ).Forward;
		Creature Crab( Vector3 at, float hp )
		{
			var c = d.SpawnGuard( WaveDirector.EnemyKind.Crab, Nav.Closest( player, at ), player.GlobalPosition ) as Creature;
			c.Health.MaxHealth = c.Health.Current = hp;
			return c;
		}
		DevFlags.FreezeEnemies = true;

		Relics.Clear();
		Check( Relics.Take( RelicId.SirensPearl ) && Relics.Take( RelicId.DrownedDoubloon ) && !Relics.Take( RelicId.SharkTooth ), "a robot could carry more than two relics" );
		Check( !Relics.Pool().Contains( RelicId.Lifebuoy ) && !Relics.Pool().Contains( RelicId.LighthouseLens ), "the team relics roll offline" );
		// The Drowned Doubloon.
		var p0 = survivor.Points;
		survivor.AddPoints( 100 );
		Check( survivor.Points - p0 == 115, $"the Drowned Doubloon gave {survivor.Points - p0} for 100" );
		// Siren's Pearl.
		health.Current = 50f;
		var prey = Crab( player.GlobalPosition + ahead * 4f, 50f );
		await Wait( 0.3f );
		prey.ReceiveShot( 1, 99999f, ahead, prey.GlobalPosition, player.GlobalPosition, survivor, true );
		await Wait( 0.2f );
		GD.Print( $"[autotest] relics: pearl health 50 -> {health.Current:0}, doubloon +{survivor.Points - p0 - 115 >= 0}" );
		Check( health.Current >= 54.9f && Relics.Heals > 0, "Siren's Pearl did not heal 5 on a kill" );
		health.Current = health.MaxHealth;

		// The Shark Tooth Necklace: +25% on enemies under 30%.
		Relics.Clear();
		var crab = Crab( player.GlobalPosition + ahead * 4f, 1000f );
		await Wait( 0.3f );
		crab.Health.Current = 200f;
		PlayerPerks.Hurt( crab, 10f, crab.GlobalPosition, player.GlobalPosition, player );
		var plain = 200f - crab.Health.Current;
		Relics.Take( RelicId.SharkTooth );
		crab.Health.Current = 200f;
		PlayerPerks.Hurt( crab, 10f, crab.GlobalPosition, player.GlobalPosition, player );
		var toothed = 200f - crab.Health.Current;
		crab.Health.Current = 900f;
		PlayerPerks.Hurt( crab, 10f, crab.GlobalPosition, player.GlobalPosition, player );
		var healthy = 900f - crab.Health.Current;
		GD.Print( $"[autotest] relics: shark tooth, 10 on a crab under 30% took {plain:0.0} plain, {toothed:0.0} with it, {healthy:0.0} on a healthy one" );
		Check( MathF.Abs( toothed - plain * 1.25f ) < 0.2f && MathF.Abs( healthy - plain ) < 0.2f, "the Shark Tooth Necklace does not add 25% under 30% health" );

		// Eel's Spark: every 10th shot zaps two near by.
		Relics.Clear();
		Relics.Take( RelicId.EelsSpark );
		crab.Health.Current = 1000f;
		var side1 = Crab( crab.GlobalPosition + Vector3.Right * 2f, 1000f );
		var side2 = Crab( crab.GlobalPosition + Vector3.Left * 2f, 1000f );
		await Wait( 0.3f );
		var sparks = Relics.Sparks;
		for ( var i = 0; i < 10; i++ ) crab.ReceiveShot( 1, 1f, ahead, crab.GlobalPosition, player.GlobalPosition, survivor, true );
		await Wait( 0.1f );
		GD.Print( $"[autotest] relics: eel's spark, sparks {Relics.Sparks - sparks}, the others took {1000f - side1.Health.Current:0} and {1000f - side2.Health.Current:0}" );
		Check( Relics.Sparks - sparks == 1 && side1.Health.Current < 1000f && side2.Health.Current < 1000f, "Eel's Spark did not zap two enemies on the 10th hit" );

		// Hits taken: the Hermit's Shell, the Pufferfish Spine, the Kraken Ink Sac.
		health.Invulnerable = false;
		Relics.Clear();
		Relics.Take( RelicId.HermitsShell );
		Relics.Take( RelicId.PufferfishSpine );
		health.Current = health.MaxHealth;
		for ( var t = 0f; t < 1.5f; t += 0.05f ) { player.Velocity = Vector3.Zero; await Wait( 0.05f ); }
		var shellUp = Relics.ShellUp( player );
		var before = health.Current;
		health.OnDamage( new DamageInfo { Damage = 10f, Attacker = crab, Position = player.GlobalPosition + Vector3.Up } );
		var shelled = before - health.Current;
		side1.GlobalPosition = player.GlobalPosition + ahead * 1.5f;
		var spines = Relics.Spines;
		var sideBefore = side1.Health.Current;
		health.OnDamage( new DamageInfo { Damage = 10f, Attacker = side1, Position = player.GlobalPosition + Vector3.Up } );
		GD.Print( $"[autotest] relics: shell up {shellUp}, 10 took {shelled:0.0}; spine hits {Relics.Spines - spines}, the biter took {sideBefore - side1.Health.Current:0}" );
		Check( shellUp && MathF.Abs( shelled - 7f ) < 0.1f, "the Hermit's Shell did not take 30% off standing still" );
		Check( Relics.Spines > spines && sideBefore - side1.Health.Current >= Relics.SpineDamage - 0.1f, "the Pufferfish Spine did not hurt an enemy that hit up close" );
		Relics.Clear();
		Relics.Take( RelicId.KrakenInkSac );
		await Wait( 0.1f );
		health.Current = health.MaxHealth * 0.3f;
		await Wait( 0.1f );
		var inks = Relics.Inks;
		health.OnDamage( new DamageInfo { Damage = health.MaxHealth * 0.1f, Attacker = crab, Position = player.GlobalPosition + Vector3.Up } );
		await Wait( 0.1f );
		GD.Print( $"[autotest] relics: ink sac, inks {Relics.Inks - inks}, decoy {survivor.Decoy?.GetType().Name}" );
		Check( Relics.Inks > inks && survivor.Decoy is InkCloud, "the Kraken Ink Sac did not burst under 25% health" );
		health.Current = health.MaxHealth;
		health.Invulnerable = true;

		// The Angler's Lantern: a hip lantern out of the Abyss, twice as far.
		Relics.Clear();
		Relics.Take( RelicId.AnglersLantern );
		await Wait( 0.2f );
		var lantern = player.GetNodeOrNull<HipLantern>( HipLantern.NodeName );
		GD.Print( $"[autotest] relics: angler's lantern {(lantern is null ? "none" : $"{lantern.Light.OmniRange:0} m")}" );
		Check( lantern is not null && lantern.Light.OmniRange >= HipLantern.Range * 2f - 0.1f, "the Angler's Lantern gave no lantern twice as far" );
		Relics.Clear();
		await Wait( 0.2f );
		Check( player.GetNodeOrNull<HipLantern>( HipLantern.NodeName ) is null, "the lantern stayed on the wreck after the relic went" );
		DevFlags.FreezeEnemies = false;
		foreach ( var c in new[] { crab, side1, side2 } ) if ( IsInstanceValid( c ) ) c.QueueFree();
	}
}
