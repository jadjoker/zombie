using Godot;

/// <summary>
/// The Abyss's big creatures. --warden: the Cave Warden mob comes in the Abyss's wave mix (at most MaxWardens) at half
/// the old boss's size; it hunts a still player and charges once it sees them, runs them down, crashes into the statue
/// and is dazed with its gills open, its weak spots and shell take the right damage, it claps a stunning ring at a
/// player in front, flicks rubble at one behind, shells up under heavy fire (front shots bounce, the brain from behind
/// still lands) and dies into pieces. --leviathan: wave 30 brings the Leviathan down through the skylight; its mark
/// follows the player then locks, the ram lands there (a shock ring, stalactites, a crack in the roof), it rests with
/// its eyes and blowholes open, its coil sweep stays low enough to jump and hits a player in its way, its song throws
/// back and slows, its swallow takes the player to its stomach, where shooting the ulcers hurts it and it spits them
/// out, its brood brings puffers and an angler, and dead it lies across the hub. With --shots (a window), pictures.
/// </summary>
public partial class AutoTest
{
	async Task<bool> ToAbyss()
	{
		DockHouse.Current?.SkipDive();
		await Wait( 0.5f );
		var d = WaveDirector.Current;
		d.SpawningPaused = true;
		AllyCommander.KeepAlly = false;
		foreach ( var ally in SeaSpider.All.Where( s => !s.IsEnemy ).ToList() ) ally.QueueFree();
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		AbyssArea.Go( GetTree().CurrentScene as Node3D, player );
		await Wait( 1f );
		await WaitForNav();
		Check( SeaTerrain.Area == SeaTerrain.Caves, "did not get to the Abyss" );
		return SeaTerrain.Area == SeaTerrain.Caves;
	}

	/// <summary> Stands the player on the floor at a point, looking at another. </summary>
	void StandAt( Vector3 at, Vector3 look )
	{
		player.GlobalPosition = at with { Y = SeaTerrain.HeightAt( at.X, at.Z ) + 0.1f };
		player.Velocity = Vector3.Zero;
		var dir = (look - at).Flat().SafeNormal();
		player.EyeAngles = new Angles( -6f, MathX.Deg( MathF.Atan2( -dir.X, -dir.Z ) ), 0f );
	}

	/// <summary> Turns the view to look at a point (for the pictures). </summary>
	void Face( Vector3 at )
	{
		var eye = player.GlobalPosition + Vector3.Up * 1.6f;
		var d = at - eye;
		player.EyeAngles = new Angles( -MathX.Deg( MathF.Atan2( d.Y, d.Flat().Length() ) ), MathX.Deg( MathF.Atan2( -d.X, -d.Z ) ), 0f );
	}

	static Vector3 Hub( float r, float degrees ) => Abyss.Polar( r, degrees ) with { Y = 0f };

	async Task<T> BossWave<T>( int wave, Func<T> find, string name ) where T : Creature
	{
		var d = WaveDirector.Current;
		d.JumpToWave( wave );
		d.SpawningPaused = false;
		T boss = null;
		for ( var t = 0f; t < 10f && (boss = find()) is null; t += 0.1f ) await Wait( 0.1f );
		var banner = GameHud.BossArrives( d.BossKind );
		GD.Print( $"[autotest] {name}: wave {d.Wave} banner \"{banner}\", MC-51s {MC61.All.Count}, health {boss?.Health?.MaxHealth ?? 0:0}" );
		Check( boss is not null, $"no {name} came on wave {wave}" );
		Check( d.BossWave && MC61.All.Count == 0, $"wave {wave} is not a boss wave, or MC-51 came too" );
		d.SpawningPaused = true;
		foreach ( var c in Creature.Everyone.Where( c => c != boss && c.IsEnemy ).ToList() ) c.QueueFree();
		await Wait( 0.3f );
		return boss;
	}

	/// <summary> --statue: the Abyss's statue from round the hub, close and low, to see how it sits on the floor (needs a window). </summary>
	async Task StatueShots()
	{
		if ( !await ToAbyss() ) { Done(); return; }
		var root = AbyssStatue.Root;
		Check( root is not null, "no statue in the Abyss" );
		if ( root is not null )
		{
			var floor = SeaTerrain.HeightAt( 0f, 0f );
			GD.Print( $"[autotest] statue: base at y {root.GlobalPosition.Y:0.00}, floor under it {floor:0.00}, floor at the base's edge {SeaTerrain.HeightAt( 5.6f, 0f ):0.00}" );
		}
		foreach ( var (r, a, h) in new[] { (9f, 146.25f, 1.2f), (9f, 236f, 1.2f), (16f, 326f, 4f), (7f, 56f, 0.6f) } )
		{
			StandAt( Hub( r, a ), Vector3.Zero );
			Face( new Vector3( 0f, h, 0f ) );
			await Wait( 0.4f );
			await Shot( $"statue_{(int)a}" );
		}
		Done();
	}

	/// <summary> Places a Cave Warden at a spot on the hub floor facing a point. </summary>
	void PutWarden( CaveWarden w, Vector3 at, Vector3 look )
	{
		w.GlobalPosition = at with { Y = SeaTerrain.HeightAt( at.X, at.Z ) };
		w.GlobalBasis = Shapes.LookAt( (look - at).Flat().Normalized() );
	}

	async Task WardenTest()
	{
		if ( !await ToAbyss() ) { Done(); return; }
		var d = WaveDirector.Current;
		var was = d.Wave;
		d.Wave = 25; var on25 = d.BossKind;
		d.Wave = was;
		Check( on25 != WaveDirector.EnemyKind.Warden, "wave 25 still brings the Warden as its boss" );

		// The wave mix: the Abyss rolls Cave Wardens, at most MaxWardens at once.
		var keepChance = d.WardenChance;
		d.WardenChance = 1f;
		d.JumpToWave( 24 );
		d.SpawningPaused = false;
		for ( var t = 0f; t < 12f && CaveWarden.All.Count < d.MaxWardens; t += 0.2f ) await Wait( 0.2f );
		await Wait( 2f );
		d.SpawningPaused = true;
		d.WardenChance = keepChance;
		var count = CaveWarden.All.Count( w => !w.IsDead );
		GD.Print( $"[autotest] warden: the wave mix brought {count} (max {d.MaxWardens}), health {CaveWarden.All.FirstOrDefault()?.Health?.MaxHealth ?? 0:0}" );
		Check( count > 0 && count <= d.MaxWardens, $"the Abyss's wave brought {count} Cave Wardens" );
		var w = CaveWarden.All.FirstOrDefault();
		if ( w is null ) { Done(); return; }
		foreach ( var c in Creature.Everyone.Where( c => c != w && c.IsEnemy ).ToList() ) c.QueueFree();
		await Wait( 0.3f );
		Check( MathF.Abs( w.Health.MaxHealth - (d.WardenBaseHealth + d.WardenHealthPerWave * (d.Wave - 1)) ) < 1f, $"the Warden's health is {w.Health.MaxHealth:0}" );
		var wardenHeight = w.GetNode<Node3D>( "Rig" ).Scale.X;
		Check( MathF.Abs( wardenHeight - CaveWarden.Size ) < 0.01f, $"the Warden is drawn at {wardenHeight:0.00}, not {CaveWarden.Size}" );

		// It hunts a player standing still (no hearing any more) and charges once it sees them.
		var home = Hub( 15f, 290f );
		PutWarden( w, home, Vector3.Zero );
		var spot = Hub( 15f, 200f );
		StandAt( spot, w.GlobalPosition );
		var start = w.GlobalPosition;
		var hits = CaveWarden.ChargeHits;
		var charges = CaveWarden.Charges;
		for ( var t = 0f; t < 8f && CaveWarden.ChargeHits == hits; t += 0.05f ) await Wait( 0.05f );
		GD.Print( $"[autotest] warden: a still player {spot.DistanceTo( start ):0} m off, it moved {start.DistanceTo( w.GlobalPosition ):0.0} m, charges {CaveWarden.Charges - charges}, hits {CaveWarden.ChargeHits - hits}" );
		Check( CaveWarden.Charges > charges, "the Warden did not charge a player it could see" );
		Check( CaveWarden.ChargeHits > hits, "the Warden's charge did not run the player down" );
		if ( !string.IsNullOrEmpty( shots ) ) { StandAt( w.GlobalPosition + (spot - w.GlobalPosition).Flat().SafeNormal() * 6f, w.GlobalPosition ); Face( w.GlobalPosition + Vector3.Up * 0.8f ); await Wait( 0.2f ); await Shot( "warden_mob" ); }
		await Wait( 2f );

		// Weak spots: the eyes and the open gills take more, the shell less.
		w.Force( CaveWarden.Act.Daze );
		await Wait( 0.8f );
		float Took( int part ) { var h0 = w.Health.Current; w.ReceiveShot( part, 20f, Vector3.Forward, w.GlobalPosition, w.GlobalPosition - Vector3.Forward * 5f, null, false ); return h0 - w.Health.Current; }
		var gills = Took( 2 ); var eyes = Took( 7 ); var shell = Took( 1 );
		GD.Print( $"[autotest] warden: 20 on the open gills took {gills:0}, the eyes {eyes:0}, the shell {shell:0}" );
		Check( gills > 50f && eyes > 35f && shell < 15f, "the Warden's weak spots and shell take the wrong damage" );
		await Wait( 3f );

		// A charge into the statue: it crashes and is dazed, gills wide.
		var crashes = CaveWarden.Crashes;
		var side = Hub( 14f, 250f );
		PutWarden( w, side, Vector3.Zero );
		StandAt( Hub( 18f, 160f ), w.GlobalPosition );
		w.Force( CaveWarden.Act.Charge, Vector3.Zero );
		for ( var t = 0f; t < 3f && CaveWarden.Crashes == crashes; t += 0.05f ) await Wait( 0.05f );
		await Wait( 0.6f );
		GD.Print( $"[autotest] warden: charged at the statue, crashes {CaveWarden.Crashes - crashes}, doing {w.Doing}, gills {w.GillsOpen:0.00}, {w.GlobalPosition.Flat().Length():0.0} m from the middle" );
		Check( CaveWarden.Crashes > crashes && w.Doing == CaveWarden.Act.Daze, "the Warden did not crash into the statue and get dazed" );
		Check( w.GillsOpen > 0.9f, "the dazed Warden's gills are not wide open" );
		Face( w.GlobalPosition + Vector3.Up * 0.8f );
		await Shot( "warden_dazed" );
		await Wait( 3f );

		// The claw clap: a shock ring that stuns a player in front.
		PutWarden( w, home, Vector3.Zero );
		var ahead = -w.GlobalBasis.Z.Flat().Normalized();
		StandAt( home + ahead * 2.6f, home );
		var rings = Stingray.RingHits;
		var claps = CaveWarden.Claps;
		w.Force( CaveWarden.Act.Clap );
		await Wait( 0.65f );
		await Shot( "warden_clap" );
		await Wait( 0.8f );
		GD.Print( $"[autotest] warden: a clap, rings that hit {Stingray.RingHits - rings}" );
		Check( CaveWarden.Claps > claps && Stingray.RingHits > rings, "the Warden's claw clap did not hit a player in front" );
		await Wait( 1f );

		// The tail flick: rubble at a player behind.
		PutWarden( w, home, Vector3.Zero );
		StandAt( home - ahead * 4f, home );
		var rubble = CaveWarden.RubbleHits;
		w.Force( CaveWarden.Act.Flick );
		for ( var t = 0f; t < 3f && CaveWarden.RubbleHits == rubble; t += 0.05f ) await Wait( 0.05f );
		GD.Print( $"[autotest] warden: a tail flick, rubble that hit {CaveWarden.RubbleHits - rubble}" );
		Check( CaveWarden.RubbleHits > rubble, "the Warden's tail flick did not hit a player behind it" );
		await Wait( 1.5f );

		// Shell Up: heavy fire makes it tuck in; shots from in front bounce, the brain from behind still lands.
		PutWarden( w, home, Vector3.Zero );
		StandAt( home + ahead * 8f, home );
		var shellUps = CaveWarden.ShellUps;
		var front = w.GlobalPosition + ahead * 8f;
		for ( var i = 0; i < 6 && w.Doing != CaveWarden.Act.ShellUp; i++ )
			w.ReceiveShot( 1, w.Health.MaxHealth * 0.06f, -ahead, w.GlobalPosition, front, null, false );
		Check( CaveWarden.ShellUps > shellUps && w.Doing == CaveWarden.Act.ShellUp, "heavy fire did not make the Warden shell up" );
		var bounced = CaveWarden.Bounced;
		var hf = w.Health.Current;
		w.ReceiveShot( 7, 50f, -ahead, w.GlobalPosition, front, null, false );
		var fromFront = hf - w.Health.Current;
		hf = w.Health.Current;
		w.ReceiveShot( 8, 50f, ahead, w.GlobalPosition, w.GlobalPosition - ahead * 8f, null, false );
		var fromBack = hf - w.Health.Current;
		GD.Print( $"[autotest] warden: shell up, 50 on the eyes from in front took {fromFront:0} (bounced {CaveWarden.Bounced - bounced}), on the brain from behind {fromBack:0}" );
		Check( fromFront < 10f && CaveWarden.Bounced > bounced, "shots from the front did not bounce off the Warden's shell" );
		Check( fromBack > 60f, "the Warden's brain was not open from behind with its shell up" );
		Face( w.GlobalPosition + Vector3.Up * 0.8f );
		await Shot( "warden_shellup" );
		await Wait( w.ShellUpTime + 0.3f );
		Check( w.Doing != CaveWarden.Act.ShellUp, "the Warden kept its shell up" );

		// It dies into pieces, no boss burst.
		var bursts = BossBurst.Bursts;
		w.ReceiveShot( 2, w.Health.MaxHealth * 10f, Vector3.Forward, w.GlobalPosition, w.GlobalPosition, null, false );
		await Wait( 0.5f );
		Check( CaveWarden.All.Count == 0, "the Warden is still there after it died" );
		Check( BossBurst.Bursts == bursts, "the Cave Warden burst like a boss" );
		Done();
	}

	async Task LeviathanTest()
	{
		if ( !await ToAbyss() ) { Done(); return; }
		var d = WaveDirector.Current;
		var floor = SeaTerrain.HeightAt( 0f, 0f );
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		var l = await BossWave( 30, () => Leviathan.All.FirstOrDefault(), "leviathan" );
		if ( l is null ) { Done(); return; }
		Check( GameHud.BossArrives( WaveDirector.EnemyKind.Leviathan ).Contains( "LEVIATHAN" ), "wave 30's banner doesn't name the Leviathan" );
		Check( MathF.Abs( l.Health.MaxHealth - d.LeviathanHealth ) < 1f, $"the Leviathan's health is {l.Health.MaxHealth:0}" );
		Check( l.GlobalPosition.Y > Abyss.RoofAt( 0f, 0f ), "the Leviathan did not come in above the roof" );

		// The mark follows the player, then locks.
		await Wait( 0.6f );
		var moved = Hub( 14f, 250f );
		StandAt( moved, Vector3.Zero );
		await Wait( 0.8f );
		var follow = l.Spot.Flat().DistanceTo( moved.Flat() );
		for ( var t = 0f; t < 4f && !l.Locked; t += 0.05f ) await Wait( 0.05f );
		var lockedAt = l.Spot;
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		var rings = Stingray.RingHits;
		var rams = Leviathan.Rams;
		var cracks = Leviathan.Cracks;
		for ( var t = 0f; t < 4f && Leviathan.Rams == rams; t += 0.05f ) { if ( l.Doing == Leviathan.Act.Dive && t > 0.5f ) { } await Wait( 0.05f ); }
		await Wait( 0.1f );
		var headToSpot = l.GlobalPosition.DistanceTo( lockedAt );
		GD.Print( $"[autotest] leviathan: the mark followed to {follow:0.0} m from the player, locked, stayed {l.Spot.DistanceTo( lockedAt ):0.0} m; rammed {Leviathan.Rams - rams}, head {headToSpot:0.0} m from the mark, cracks {Leviathan.Cracks - cracks}" );
		Check( follow < 3f, "the Leviathan's mark did not follow the player" );
		Check( l.Spot.DistanceTo( lockedAt ) < 0.1f, "the Leviathan's mark moved after it locked" );
		Check( Leviathan.Rams > rams && headToSpot < 3f, "the Leviathan's ram did not land on its mark" );
		Check( Leviathan.Cracks > cracks, "the ram did not crack the roof" );
		await Wait( 1.2f );
		GD.Print( $"[autotest] leviathan: the shock ring hit {Stingray.RingHits - rings}; doing {l.Doing}, open {l.Open}" );
		Check( Stingray.RingHits > rings, "the ram's shock ring did not hit a player on the floor" );
		Check( l.Doing == Leviathan.Act.Rest && l.Open, "the Leviathan does not rest open after a ram" );
		var skylit = Enumerable.Range( 0, Leviathan.Segments ).Count( i => l.SegmentAt( i ).Y > Abyss.RoofAt( 0f, 0f ) - 2f );
		Check( skylit > 2, "the Leviathan's body does not hang down through the skylight" );
		if ( !string.IsNullOrEmpty( shots ) ) { StandAt( l.GlobalPosition + (l.GlobalPosition.Flat().Length() > 1f ? -l.GlobalPosition.Flat().Normalized() : Vector3.Forward) * 13f + Vector3.Right * 3f, l.GlobalPosition ); Face( l.GlobalPosition + Vector3.Up * 4f ); await Wait( 0.2f ); await Shot( "leviathan_resting" );
			var nose = -l.GlobalBasis.Z.Flat().SafeNormal();
			var keepAt = player.GlobalPosition;
			StandAt( l.GlobalPosition + nose * 9f + nose.Cross( Vector3.Up ) * 3f, l.GlobalPosition ); Face( l.GlobalPosition ); await Wait( 0.2f ); await Shot( "leviathan_face" );
			// Close-ups of the eyes: from the side and from above, the head's own frame.
			foreach ( var (name, offset) in new[] { ("leviathan_eyes_side", new Vector3( 7f, 1.5f, -1.5f )), ("leviathan_eyes_top", new Vector3( 2.5f, 7f, -2f )), ("leviathan_eyes_front", new Vector3( 1.5f, 2.5f, -8f )) } )
			{
				var h = l.HeadNode.GlobalTransform;
				var centre = h * new Vector3( 0f, 0.8f, -1.4f );
				var camAt = h * offset;
				player.CameraOverride = _ => new Transform3D( Shapes.LookAt( centre - camAt ), camAt );
				await Wait( 0.15f ); await Shot( name );
			}
			player.CameraOverride = null;
			StandAt( keepAt, l.GlobalPosition ); await Wait( 0.2f ); }

		// Open, the eyes take triple; the hide half.
		var h0 = l.Health.Current;
		l.ReceiveShot( 2, 100f, Vector3.Forward, l.GlobalPosition, l.GlobalPosition, null, false );
		var eye = h0 - l.Health.Current;
		h0 = l.Health.Current;
		l.ReceiveShot( 1, 100f, Vector3.Forward, l.GlobalPosition, l.GlobalPosition, null, false );
		var hide = h0 - l.Health.Current;
		GD.Print( $"[autotest] leviathan: 100 on an open eye took {eye:0}, on the hide {hide:0}" );
		Check( eye > 250f && hide < 60f, "the Leviathan's weak spots take the wrong damage" );

		// The coil sweep: low enough to jump, it hits a player standing on the ring.
		var ringAt = Hub( l.SweepRadius, MathX.Deg( MathF.Atan2( l.GlobalPosition.Z, l.GlobalPosition.X ) ) + 180f );
		StandAt( ringAt, Vector3.Zero );
		var sweeps = Leviathan.SweepHits;
		var entry = l.GlobalPosition.Flat();
		l.Force( Leviathan.Act.Sweep );
		var tallest = 0f;
		for ( var t = 0f; t < 10f && l.Doing == Leviathan.Act.Sweep; t += 0.05f )
		{
			for ( var i = 0; i < Leviathan.Segments; i++ )
			{
				var c = l.SegmentAt( i );
				// Round the ring, away from where the body comes down into the sand.
				if ( MathF.Abs( c.Flat().Length() - l.SweepRadius ) < 1.5f && c.Flat().DistanceTo( entry ) > 9f ) tallest = MathF.Max( tallest, c.Y + l.SegmentRadius( i ) * 0.95f - floor );
			}
			if ( t > 2.5f && t < 2.56f ) { Face( l.GlobalPosition ); await Shot( "leviathan_sweep" ); }
			await Wait( 0.05f );
		}
		GD.Print( $"[autotest] leviathan: the sweep hit {Leviathan.SweepHits - sweeps}, its back at most {tallest:0.00} m over the floor" );
		Check( Leviathan.SweepHits > sweeps, "the coil sweep did not hit a player on the ring" );
		Check( tallest > 0.2f && tallest < 1.3f, "the coil sweep's back is not low enough to jump" );

		// The song: thrown back and slowed.
		var at = l.GlobalPosition.Flat();
		var toward = (at.Length() > 1f ? -at.Normalized() : Vector3.Forward);
		StandAt( at + toward * 10f, at );
		await Wait( 0.2f );
		var songs = Leviathan.SongHits;
		l.Force( Leviathan.Act.Song );
		await Wait( 1.45f );
		Face( l.GlobalPosition );
		await Shot( "leviathan_song" );
		await Wait( 0.6f );
		var slowed = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Afflictions?.SlowLeft ?? 0f;
		GD.Print( $"[autotest] leviathan: the song hit {Leviathan.SongHits - songs}, slowed {slowed:0.0} s" );
		Check( Leviathan.SongHits > songs && slowed > 0f, "the whale song did not hit and slow a player in front" );
		await Wait( 1.5f );

		// The swallow: pulled in, held in its stomach; the ulcers hurt it; it spits the player out.
		at = l.GlobalPosition.Flat();
		toward = (at.Length() > 1f ? -at.Normalized() : Vector3.Forward);
		StandAt( at + toward * 8f, at );
		await Wait( 0.2f );
		l.Force( Leviathan.Act.Swallow );
		for ( var t = 0f; t < 5f && l.SwallowedCount == 0; t += 0.05f ) await Wait( 0.05f );
		await Wait( 0.3f );
		GD.Print( $"[autotest] leviathan: swallowed {Leviathan.Swallows}, the player at y {player.GlobalPosition.Y:0}, in the stomach {Leviathan.SwallowedLocal}" );
		Check( Leviathan.SwallowedLocal, "the swallow did not take the player into its stomach" );
		player.EyeAngles = new Angles( 8f, 30f, 0f );
		await Wait( 0.1f );
		await Shot( "leviathan_stomach" );
		h0 = l.Health.Current;
		l.ReceiveShot( 8, 100f, Vector3.Forward, player.GlobalPosition, player.GlobalPosition, null, false );
		var ulcer = h0 - l.Health.Current;
		var stomachRay = Trace.Ray( player, player.GlobalPosition + Vector3.Up, player.GlobalPosition + Vector3.Up + Vector3.Right * 20f, Layers.Creature );
		GD.Print( $"[autotest] leviathan: 100 on an ulcer took {ulcer:0}; a shot across the stomach hits {stomachRay.Node?.Name}" );
		Check( ulcer > 350f, "the stomach's ulcers don't take extra damage" );
		Check( stomachRay.Hit && stomachRay.Node is CreaturePart { Index: 7 or 8 }, "a shot inside the stomach does not hit its wall" );
		l.ReceiveShot( 7, l.Health.MaxHealth * 0.05f, Vector3.Forward, player.GlobalPosition, player.GlobalPosition, null, false );
		for ( var t = 0f; t < 9f && Leviathan.SwallowedLocal; t += 0.1f ) await Wait( 0.1f );
		GD.Print( $"[autotest] leviathan: spat out {Leviathan.Spits}, the player at y {player.GlobalPosition.Y:0.0}, held {player.Scripted}" );
		Check( !Leviathan.SwallowedLocal && Leviathan.Spits > 0 && !player.Scripted, "the Leviathan did not spit the player back out" );
		await Wait( 0.5f );

		// The brood: puffers and an angler.
		var enemies = Creature.Everyone.Count( c => c is PufferBomber or Angler );
		l.Force( Leviathan.Act.Brood );
		await Wait( 2.6f );
		var brood = Creature.Everyone.Count( c => c is PufferBomber or Angler ) - enemies;
		GD.Print( $"[autotest] leviathan: the brood brought {brood} enemies" );
		Check( brood >= 3, "the Leviathan's brood brought too few enemies" );
		foreach ( var c in Creature.Everyone.Where( c => c is PufferBomber or Angler ).ToList() ) c.QueueFree();

		// Dead, it lies across the hub.
		l.ReceiveShot( 1, l.Health.MaxHealth * 10f, Vector3.Forward, l.GlobalPosition, l.GlobalPosition, null, false );
		var bursts = BossBurst.Bursts;
		await Wait( 4f + BossBurst.SwellSeconds );
		Check( BossBurst.Bursts > bursts, "the Leviathan did not burst like the Kraken" );
		var carcass = GetTree().Root.FindChildren( "Leviathan Body", "", true, false ).OfType<Node3D>().FirstOrDefault();
		var lying = carcass?.GetChildren().OfType<Node3D>().Where( n => n.Name.ToString().StartsWith( "Segment" ) ).ToList() ?? new();
		var high = lying.Count > 0 ? lying.Max( n => n.GlobalPosition.Y - floor ) : 99f;
		var inStatue = lying.Count( n => n.GlobalPosition.Flat().Length() < 5f );
		GD.Print( $"[autotest] leviathan: dead, {Leviathan.All.Count} left, carcass {LeviathanCarcass.Laid}, {lying.Count} segments lying, highest {high:0.0} m, in the statue {inStatue}" );
		Check( Leviathan.All.Count == 0 && LeviathanCarcass.Laid > 0, "the Leviathan left no carcass" );
		Check( lying.Count == Leviathan.Segments && high < 3f, "the Leviathan's carcass is not lying on the floor" );
		Check( inStatue == 0, "the Leviathan's carcass lies through the statue" );
		if ( lying.Count > 0 ) { var mid = lying[lying.Count / 2].GlobalPosition; StandAt( (mid.Flat().Length() > 1f ? mid.Flat().Normalized() : Vector3.Forward) * 6.8f + mid.Flat().Normalized().Cross( Vector3.Up ) * 4f, mid ); Face( mid ); }
		await Wait( 0.3f );
		await Shot( "leviathan_carcass" );
		Done();
	}

}
