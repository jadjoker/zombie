using Godot;

/// <summary>
/// The Abyss's big creatures. --lanternmother: wave 25 brings the Lantern Mother; Lights Out puts the moss lamps out and
/// a shot lure relights them, the Hypnotic Lure draws a player in until the lure is shot, the Swallow Lunge marks its
/// path, makes her mouth a weak spot and swallows the player, who shoots out of her throat, the Brood Call brings capped
/// anglers while the lure takes more, a Hook Volley hook reels a player in until its line is shot (or to a bite), she
/// unveils at half with a second lure, and dead she relights the lamps and bursts. --warden: the Cave Warden mob comes in the Abyss's wave mix (at most MaxWardens) at half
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

	/// <summary> The moss lamps' light now against their full light (0 dark, 1 lit). </summary>
	static float LampShare()
	{
		float now = 0f, full = 0f;
		foreach ( var (light, energy) in AbyssProps.MossLamps ) if ( IsInstanceValid( light ) ) { now += light.LightEnergy; full += energy; }
		return full > 0f ? now / full : 1f;
	}

	async Task LanternMotherTest()
	{
		if ( !await ToAbyss() ) { Done(); return; }
		var d = WaveDirector.Current;
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		var m = await BossWave( 25, () => LanternMother.All.FirstOrDefault(), "mother" );
		if ( m is null ) { Done(); return; }
		m.OnlyWhenTold = true;
		Check( GameHud.BossArrives( WaveDirector.EnemyKind.LanternMother ).Contains( "LANTERN MOTHER" ), "wave 25's banner doesn't name the Lantern Mother" );
		Check( MathF.Abs( m.Health.MaxHealth - d.LanternHealth ) < 1f, $"the Lantern Mother's health is {m.Health.MaxHealth:0}" );
		await Wait( 3f );
		GD.Print( $"[autotest] mother: came in {m.GlobalPosition.Flat().Length():0.0} m from the middle, {m.GlobalPosition.Y - SeaTerrain.HeightAt( m.GlobalPosition.X, m.GlobalPosition.Z ):0.0} m up, doing {m.Doing}, lamps {AbyssProps.MossLamps.Count}" );
		Check( m.GlobalPosition.Flat().Length() < Abyss.HubRadius, "the Lantern Mother is not in the hub" );
		Face( m.GlobalPosition );
		await Shot( "mother_arrive" );

		// Lights Out: the lamps go out one after another; shooting the lure relights them.
		var lit = LampShare();
		m.Force( LanternMother.Act.LightsOut );
		await Wait( 3.6f );
		var dark = LampShare();
		GD.Print( $"[autotest] mother: lights out, lamps {lit:0.00} -> {dark:0.00}, snuffed {LanternMother.Snuffed:0.00}, dark {LanternMother.Dark}" );
		Check( LanternMother.Snuffs > 0 && LanternMother.Dark && dark < lit * 0.5f, "Lights Out did not put the moss lamps out" );
		Face( m.LureAt );
		await Shot( "mother_dark" );
		var relights = LanternMother.Relights;
		m.ReceiveShot( 4, m.Health.MaxHealth * m.RelightShare / m.LureMultiplier + 50f, Vector3.Forward, m.LureAt, player.GlobalPosition, null, false );
		await Wait( 2.2f );
		GD.Print( $"[autotest] mother: lure shot in the dark, relights {LanternMother.Relights - relights}, lamps {LampShare():0.00}, doing {m.Doing}" );
		Check( LanternMother.Relights > relights && !LanternMother.Dark && LampShare() > 0.5f, "shooting the lure did not relight the lamps" );
		await Wait( 1f );

		// Hypnotic Lure: a player looking at it is drawn in (and told to look away); shooting the lure breaks it.
		var spot = m.GlobalPosition + m.Forward.Flat().SafeNormal() * 16f;
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		if ( !Abyss.InWall( spot, 2f ) ) StandAt( spot, m.GlobalPosition );
		Face( m.LureAt );
		await Wait( 0.2f );
		var before = player.GlobalPosition.DistanceTo( m.MouthAt );
		m.Force( LanternMother.Act.Lure );
		await Wait( m.LureWindUp + 1.5f );
		var after = player.GlobalPosition.DistanceTo( m.MouthAt );
		GD.Print( $"[autotest] mother: the lure, charmed {LanternMother.LocalCharmed}, {before:0.0} -> {after:0.0} m from her mouth" );
		Check( LanternMother.LocalCharmed || LanternMother.LureBites > 0, "the lure did not take hold of a player looking at it" );
		Check( after < before - 1f || LanternMother.LureBites > 0, "the lure did not draw the player in" );
		await Shot( "mother_lure" );
		var breaks = LanternMother.LureBreaks;
		if ( m.Doing == LanternMother.Act.Lure ) m.ReceiveShot( 4, m.Health.MaxHealth * m.LureBreakShare / m.LureMultiplier + 50f, Vector3.Forward, m.LureAt, player.GlobalPosition, null, false );
		await Wait( 0.3f );
		Check( LanternMother.LureBreaks > breaks || LanternMother.LureBites > 0, "shooting the lure did not break its hold" );
		Check( m.Doing != LanternMother.Act.Lure, "the lure kept going after it was broken" );
		await Wait( 1.5f );

		// Gaping Lunge: the path is marked, her mouth takes triple, she bites and throws whoever she runs down; her belly
		// never goes into the floor (playtest 12/2).
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		var front = m.GlobalPosition + (player.GlobalPosition - m.GlobalPosition).Flat().SafeNormal() * 12f;
		if ( !Abyss.InWall( front, 2f ) ) StandAt( front, m.GlobalPosition );
		Face( m.GlobalPosition );
		await Wait( 0.2f );
		var hShut = m.Health.Current;
		m.ReceiveShot( 6, 100f, Vector3.Forward, m.MouthAt, player.GlobalPosition, null, false );
		var shut = hShut - m.Health.Current;
		var lungeHits = LanternMother.LungeHits;
		var hp = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Current;
		m.Force( LanternMother.Act.Lunge );
		await Wait( 0.6f );
		var marked = m.GetNodeOrNull<Node3D>( "Lunge Path" )?.Visible ?? false;
		var hOpen = m.Health.Current;
		m.ReceiveShot( 6, 100f, Vector3.Forward, m.MouthAt, player.GlobalPosition, null, false );
		var open = hOpen - m.Health.Current;
		await Shot( "mother_lunge" );
		var lowest = 99f;
		for ( var t = 0f; t < 3f && m.Doing == LanternMother.Act.Lunge; t += 0.05f )
		{
			lowest = MathF.Min( lowest, m.GlobalPosition.Y - SeaTerrain.HeightAt( m.GlobalPosition.X, m.GlobalPosition.Z ) - m.Belly );
			await Wait( 0.05f );
		}
		GD.Print( $"[autotest] mother: the lunge, path shown {marked}, mouth shut took {shut:0} and open {open:0}, bites {LanternMother.LungeHits - lungeHits}, player {hp:0} -> {player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Current:0}, held {player.Scripted}; belly {m.Belly:0.0} m deep, lowest {lowest:0.00} m over the floor" );
		Check( marked, "the lunge's path was not marked on the floor" );
		Check( open > shut * 3f, "her mouth was not a weak spot while she lunged" );
		Check( LanternMother.LungeHits > lungeHits && !player.Scripted, "the lunge did not bite the player (or held them)" );
		Check( lowest > -0.05f, $"her belly went {-lowest:0.00} m into the floor in the lunge" );
		await Wait( 1f );

		// Snuffing Breath: she swells, then blows; the player's lantern goes out and so does the skylight's beam.
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		front = m.GlobalPosition + (player.GlobalPosition - m.GlobalPosition).Flat().SafeNormal() * 12f;
		if ( !Abyss.InWall( front, 2f ) ) StandAt( front, m.GlobalPosition );
		Face( m.GlobalPosition );
		await Wait( 0.3f );
		var breaths = LanternMother.Breaths;
		var lanternsOut = LanternMother.LanternsOut;
		m.Force( LanternMother.Act.Breath );
		await Wait( LanternMother.BreathWindUp * 0.7f );
		await Shot( "mother_breath_swell" );
		await Wait( LanternMother.BreathWindUp * 0.3f + 0.3f );
		await Shot( "mother_breath" );
		var lantern = player.GetNodeOrNull<HipLantern>( HipLantern.NodeName );
		var beamOut = !(AbyssStatue.Light?.Visible ?? true) && !(AbyssStatue.Beam?.Visible ?? true);
		GD.Print( $"[autotest] mother: the breath, breaths {LanternMother.Breaths - breaths}, lanterns out {LanternMother.LanternsOut - lanternsOut}, mine out {lantern?.Out}, skylight out {LanternMother.SkylightOut} (light and beam hidden {beamOut})" );
		Check( LanternMother.Breaths > breaths, "the Snuffing Breath never blew" );
		Check( LanternMother.LanternsOut > lanternsOut && (lantern is null || lantern.Out), "the breath did not blow the player's lantern out" );
		Check( LanternMother.SkylightOut && beamOut, "the breath did not put the skylight's beam out" );
		for ( var t = 0f; t < m.SkylightOutTime + 1f && LanternMother.SkylightOut; t += 0.1f ) await Wait( 0.1f );
		Check( (AbyssStatue.Light?.Visible ?? true) && (AbyssStatue.Beam?.Visible ?? true), "the skylight's beam did not come back" );

		// Too close: she snaps.
		var snapHits = LanternMother.SnapHits;
		var mouthFlat = m.MouthAt + (player.GlobalPosition - m.MouthAt).Flat().SafeNormal() * 2.5f;
		StandAt( mouthFlat with { Y = SeaTerrain.HeightAt( mouthFlat.X, mouthFlat.Z ) }, m.GlobalPosition );
		m.Force( LanternMother.Act.Snap );
		await Wait( m.SnapWindUp + 0.3f );
		GD.Print( $"[autotest] mother: the snap, hits {LanternMother.SnapHits - snapHits}, {(player.GlobalPosition + Vector3.Up).DistanceTo( m.MouthAt ):0.0} m from her mouth" );
		Check( LanternMother.SnapHits > snapHits, "she did not snap at a player at her mouth" );
		await Wait( 1.5f );

		// Brood Call: young anglers come, capped; the lure hangs low and takes more.
		foreach ( var a in Angler.All.ToList() ) a.QueueFree();
		await Wait( 0.2f );
		m.Force( LanternMother.Act.Brood );
		await Wait( 0.5f );
		var hl = m.Health.Current;
		m.ReceiveShot( 4, 100f, Vector3.Forward, m.LureAt, player.GlobalPosition, null, false );
		var broodLure = hl - m.Health.Current;
		await Wait( 1.2f );
		var anglers = Angler.All.Count( a => !a.IsDead );
		m.Force( LanternMother.Act.Brood );
		await Wait( 1.5f );
		var capped = Angler.All.Count( a => !a.IsDead );
		GD.Print( $"[autotest] mother: brood, anglers {anglers} then {capped} (max {m.MaxBrood}), lure took {broodLure:0} of 100" );
		Check( anglers > 0 && capped <= m.MaxBrood, "the brood call brought no anglers, or too many" );
		Check( broodLure > 300f, "her lure was not easier to hurt during the brood call" );
		await Shot( "mother_brood" );
		foreach ( var a in Angler.All.ToList() ) a.QueueFree();
		await Wait( 2f );

		// Hook Volley: a hook reels the player in; shooting the line snaps it; left alone it reels them to a bite.
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		front = m.GlobalPosition + (player.GlobalPosition - m.GlobalPosition).Flat().SafeNormal() * 11f;
		if ( !Abyss.InWall( front, 2f ) ) StandAt( front, m.GlobalPosition );
		Face( m.GlobalPosition );
		var catches = LanternMother.HookCatches;
		m.Force( LanternMother.Act.Hooks );
		for ( var t = 0f; t < 3f && LanternMother.HookCatches == catches; t += 0.05f ) await Wait( 0.05f );
		GD.Print( $"[autotest] mother: hook volley, out {m.HooksOut}, catches {LanternMother.HookCatches - catches}, held {player.Scripted}" );
		Check( LanternMother.HookCatches > catches && player.Scripted, "the hook volley did not hook the player" );
		await Shot( "mother_hooks" );
		var snaps = LanternMother.HookSnaps;
		var reeling = m.Hooks.FirstOrDefault( h => IsInstanceValid( h ) && h.Reeling );
		if ( reeling is not null ) m.ReceiveShot( 9, 100f, Vector3.Forward, reeling.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.2f );
		Check( LanternMother.HookSnaps > snaps && !player.Scripted, "shooting the hook line did not free the player" );
		await Wait( 3f );
		StandAt( front, m.GlobalPosition );
		Face( m.GlobalPosition );
		var bites = LanternMother.HookBites;
		m.Force( LanternMother.Act.Hooks );
		for ( var t = 0f; t < 9f && LanternMother.HookBites == bites; t += 0.05f ) await Wait( 0.05f );
		GD.Print( $"[autotest] mother: left alone, hook bites {LanternMother.HookBites - bites}, held {player.Scripted}" );
		Check( LanternMother.HookBites > bites, "a hook never reeled the player to her mouth" );
		await Wait( 2f );
		Check( !player.Scripted, "the player is still held after the hook's bite" );

		// Unveiled at half: the veils come off and a second lure grows.
		m.Health.OnDamage( new DamageInfo { Damage = m.Health.Current - m.Health.MaxHealth * 0.49f } );
		for ( var t = 0f; t < 8f && !(m.Unveiled && m.SecondLure); t += 0.1f ) await Wait( 0.1f );
		GD.Print( $"[autotest] mother: at {m.Health.Fraction:0.00}, unveiled {m.Unveiled}, second lure {m.SecondLure}" );
		Check( m.Unveiled && LanternMother.Unveils > 0 && m.SecondLure, "the Lantern Mother did not unveil at half health" );
		Face( m.GlobalPosition );
		await Shot( "mother_unveiled" );

		// ---- Phase 3 (user's ask 12/8): the Drowned Sun at a quarter ----
		var me = player.GetNode<PlayerSurvivor>( "PlayerSurvivor" );
		me.Health.ResetTo( 5000f );
		foreach ( var a in Angler.All.ToList() ) a.QueueFree();
		m.Health.Current = m.Health.MaxHealth * 0.26f;
		await Wait( 0.6f );
		Check( !m.Sun && m.Phase == 2, "the Drowned Sun rose above a quarter of her health" );
		for ( var t = 0f; t < 4f && m.Doing != LanternMother.Act.Swim; t += 0.1f ) await Wait( 0.1f );
		m.Health.Current = m.Health.MaxHealth * 0.245f;
		await Wait( 0.3f );
		Check( m.Doing == LanternMother.Act.Sunrise, $"the Drowned Sun did not rise at a quarter of her health ({m.Doing})" );
		await Wait( LanternMother.RiseAt + 0.3f );
		Face( m.LureAt );
		await Shot( "mother_sunrise" );
		for ( var t = 0f; t < 4f && m.Doing == LanternMother.Act.Sunrise; t += 0.1f ) await Wait( 0.1f );
		await Wait( 3f );
		var relightsSun = LanternMother.Relights;
		m.ReceiveShot( 4, m.Health.MaxHealth * m.RelightShare / m.LureMultiplier + 50f, Vector3.Forward, m.LureAt, player.GlobalPosition, null, false );
		await Wait( 0.5f );
		GD.Print( $"[autotest] mother sun: sun {m.Sun}, phase {m.Phase}, boss phase {HudOverlays.BossPhase}, dark {LanternMother.Dark}, lamps {LampShare():0.00}, relit by a shot {LanternMother.Relights - relightsSun}" );
		Check( m.Sun && m.Phase == 3 && HudOverlays.BossPhase == 3 && LanternMother.Sunrises == 1, "she did not become the Drowned Sun (phase 3)" );
		Check( LanternMother.Dark && LampShare() < 0.3f && LanternMother.Relights == relightsSun, "the Abyss did not stay dark under the Drowned Sun" );

		// Will-o'-Wisps: eight false lures; a shot one pops; left alone they find the player.
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		Face( m.GlobalPosition );
		me.Health.ResetTo( 5000f );
		var wispHits = LanternMother.WispHits;
		m.Force( LanternMother.Act.Wisps );
		await Wait( 1.4f );
		var wispsUp = m.WispsUp;
		var popped = LanternMother.WispsPopped;
		var mh = m.Health.Current;
		if ( m.Wisp( 0 ) is { } w0 ) m.ReceiveShot( LanternMother.WispIndex, 500f, Vector3.Forward, w0.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.1f );
		var poppedNow = LanternMother.WispsPopped - popped;
		Face( m.GlobalPosition );
		await Shot( "mother_wisps" );
		var highest = 0f;
		var inRock = 0;
		for ( var t = 0f; t < m.WispLife + 2f && m.Doing == LanternMother.Act.Wisps; t += 0.1f )
		{
			for ( var i = 0; i < LanternMother.WispCount; i++ )
				if ( m.Wisp( i ) is { } w )
				{
					highest = MathF.Max( highest, w.GlobalPosition.Y );
					if ( Abyss.InWall( w.GlobalPosition, -0.5f ) ) inRock++;
				}
			await Wait( 0.1f );
		}
		var wispsLeft = GetTree().CurrentScene.FindChildren( "Mother Wisp*", "", false, false ).Count;
		GD.Print( $"[autotest] mother wisps: {wispsUp} up, shot one popped {poppedNow} (her health {mh:0} to {m.Health.Current:0}), hits on the player {LanternMother.WispHits - wispHits}, highest {highest:0.0} m, in rock {inRock}, left after {wispsLeft}" );
		Check( wispsUp == LanternMother.WispCount && poppedNow == 1 && m.Health.Current >= mh - 0.01f, "the wisps did not come out, or a shot one did not pop (or hurt her)" );
		Check( LanternMother.WispHits > wispHits, "no wisp found the player" );
		Check( inRock == 0 && highest < Abyss.SwimCeiling, "a wisp went into the rock or over the roof" );
		Check( wispsLeft == 0, "wisps were left after the move" );
		await Wait( 1f );

		// Abyssal Gulp: a player in front is dragged in; her open mouth takes triple; then the spit.
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		var gulpFront = m.GlobalPosition + m.Forward.Flat().SafeNormal() * 14f;
		if ( !Abyss.InWall( gulpFront, 2f ) ) StandAt( gulpFront, m.GlobalPosition );
		Face( m.GlobalPosition );
		me.Health.ResetTo( 5000f );
		await Wait( 0.2f );
		var gulpBites = LanternMother.GulpBites;
		var spitHits = LanternMother.SpitHits;
		var gap = player.GlobalPosition.Flat().DistanceTo( m.GlobalPosition.Flat() );
		m.Force( LanternMother.Act.Gulp );
		// Her mouth just after it opens (a quick bite ends the inhale early), then how far she has drawn the player.
		await Wait( LanternMother.GulpWindUp + 0.2f );
		var hm = m.Health.Current;
		m.ReceiveShot( 6, 100f, Vector3.Forward, m.MouthAt, player.GlobalPosition, null, false );
		var gulpMouth = hm - m.Health.Current;
		await Wait( 1f );
		var gapAfter = player.GlobalPosition.Flat().DistanceTo( m.GlobalPosition.Flat() );
		Face( m.MouthAt );
		await Shot( "mother_gulp" );
		for ( var t = 0f; t < 6f && m.Doing == LanternMother.Act.Gulp; t += 0.1f ) await Wait( 0.1f );
		GD.Print( $"[autotest] mother gulp: {gap:0.0} to {gapAfter:0.0} m, mouth took {gulpMouth:0} of 100, bites {LanternMother.GulpBites - gulpBites}, spit hits {LanternMother.SpitHits - spitHits}" );
		Check( (gapAfter < gap - 1f || LanternMother.GulpBites > gulpBites) && gulpMouth > 250f, "the gulp did not drag the player in, or her mouth was not a weak spot" );
		Check( LanternMother.GulpBites > gulpBites || LanternMother.SpitHits > spitHits, "the gulp neither bit nor spat on the player" );
		await Wait( 1f );

		// Spore Fall: rings mark the floor round the player, only under open water; the spores land on a player who stays.
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		me.Health.ResetTo( 5000f );
		var sporeHits = LanternMother.SporeHits;
		m.Force( LanternMother.Act.Spores );
		await Wait( LanternMother.SporeCast + 0.3f );
		var spots = m.SporeSpots.ToList();
		var covered = 0;
		foreach ( var sp in spots ) if ( Trace.Ray( player, sp + Vector3.Up * 0.3f, sp + Vector3.Up * LanternMother.SporeHeight, Layers.World ).Hit || Abyss.InWall( sp, 0.5f ) ) covered++;
		var onMe = spots.Count( sp => sp.Flat().DistanceTo( player.GlobalPosition.Flat() ) < m.SporeRadius );
		Face( player.GlobalPosition + Vector3.Down * 3f + (m.GlobalPosition - player.GlobalPosition).Flat().SafeNormal() * 4f );
		await Shot( "mother_spores" );
		for ( var t = 0f; t < 4f && m.Doing == LanternMother.Act.Spores; t += 0.1f ) await Wait( 0.1f );
		await Wait( 0.5f );
		GD.Print( $"[autotest] mother spores: {spots.Count} spots, {onMe} on the player, {covered} under rock, hits {LanternMother.SporeHits - sporeHits}, drops left {GetTree().CurrentScene.FindChildren( "Spore Drop*", "", false, false ).Count}" );
		Check( spots.Count >= LanternMother.SporesPerPlayer && onMe > 0 && covered == 0, "the spores were not marked round the player, or one fell under rock" );
		Check( LanternMother.SporeHits > sporeHits, "the spores did not land on a player who stayed put" );

		// Dark Hunt: she goes dark and strikes from behind; the robot's lantern gutters when she is near.
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		me.Health.ResetTo( 5000f );
		var huntHits = LanternMother.HuntHits;
		var flick = 0f;
		m.Force( LanternMother.Act.Hunt );
		for ( var t = 0f; t < 10f && m.Doing == LanternMother.Act.Hunt; t += 0.05f )
		{
			flick = MathF.Max( flick, LanternMother.LanternFlicker );
			if ( t is > 2.4f and < 2.46f ) await Shot( "mother_hunt" );
			await Wait( 0.05f );
		}
		GD.Print( $"[autotest] mother hunt: strikes that hit {LanternMother.HuntHits - huntHits}, lantern flicker {flick:0.00}, hunts {LanternMother.Hunts}" );
		Check( LanternMother.HuntHits > huntHits && flick > 0.3f && LanternMother.Hunts > 0, "the Dark Hunt did not strike the player (or the lantern never guttered)" );
		await Wait( 1f );

		// The Last Light at 10%: shot into her lure it breaks and she is stunned; left alone it blasts a player who can see it.
		StandAt( Hub( 14f, 200f ), Vector3.Zero );
		me.Health.ResetTo( 5000f );
		for ( var t = 0f; t < 4f && m.Doing != LanternMother.Act.Swim; t += 0.1f ) await Wait( 0.1f );
		m.Health.Current = m.Health.MaxHealth * 0.105f;
		await Wait( 0.5f );
		Check( !m.InLastLight, "the Last Light began above 10%" );
		m.Health.Current = m.Health.MaxHealth * 0.095f;
		for ( var t = 0f; t < 3f && !m.InLastLight; t += 0.1f ) await Wait( 0.1f );
		Check( m.InLastLight, "the Last Light did not begin at 10%" );
		await Wait( 2.5f );
		Face( m.LureAt );
		await Shot( "mother_last_light" );
		var stuns = LanternMother.Stuns;
		m.ReceiveShot( 4, m.Health.MaxHealth * m.LastLightShare / m.LureMultiplier + 50f, Vector3.Forward, m.LureAt, player.GlobalPosition, null, false );
		await Wait( 0.2f );
		var hs = m.Health.Current;
		m.ReceiveShot( 1, 100f, Vector3.Forward, m.GlobalPosition, player.GlobalPosition, null, false );
		GD.Print( $"[autotest] mother last light broken: stuns {LanternMother.Stuns - stuns}, doing {m.Doing}, body took {hs - m.Health.Current:0} of 100, dead {m.IsDead}" );
		Check( LanternMother.Stuns > stuns && m.Doing == LanternMother.Act.Stunned && !m.IsDead, "shooting the Last Light's lure did not stun her" );
		Check( hs - m.Health.Current > 140f, "she did not take more while stunned" );
		for ( var t = 0f; t < LanternMother.StunTime + 2f && m.Doing == LanternMother.Act.Stunned; t += 0.1f ) await Wait( 0.1f );
		Check( m.Doing != LanternMother.Act.Stunned, "she stayed stunned" );
		var blastHits = LanternMother.LastLightHits;
		var hp3 = me.Health.Current;
		m.Force( LanternMother.Act.LastLight );
		for ( var t = 0f; t < LanternMother.LastLightTime + 2f && m.Doing == LanternMother.Act.LastLight; t += 0.1f ) { Face( m.LureAt ); await Wait( 0.1f ); }
		GD.Print( $"[autotest] mother last light: blasts {LanternMother.LastLightBlasts}, hits {LanternMother.LastLightHits - blastHits}, player {hp3:0} to {me.Health.Current:0}" );
		Check( LanternMother.LastLightHits > blastHits, "the Last Light did not blast a player who could see it" );
		me.Health.ResetTo( 5000f );
		await Wait( 1f );

		// Dead in the dark: the lamps all come back on and she bursts.
		m.Force( LanternMother.Act.LightsOut );
		await Wait( 3f );
		var bursts = BossBurst.Bursts;
		m.ReceiveShot( 1, m.Health.MaxHealth * 10f, Vector3.Forward, m.GlobalPosition, player.GlobalPosition, null, false );
		await Wait( 0.4f );
		var relit = LampShare();
		await Wait( BossBurst.SwellSeconds + 0.5f );
		GD.Print( $"[autotest] mother: dead, lamps {relit:0.00} just after, bursts {BossBurst.Bursts - bursts}" );
		Check( !LanternMother.Dark && relit > 0.9f, "the lamps did not come back on when she died" );
		Check( LanternMother.All.Count == 0 && BossBurst.Bursts > bursts, "the Lantern Mother did not burst like the other bosses" );
		Check( GetTree().CurrentScene.FindChildren( "Mother Wisp*", "", false, false ).Count == 0 && GetTree().CurrentScene.FindChildren( "Spore Drop*", "", false, false ).Count == 0, "her wisps or spores outlived her" );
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

		// Its second phase at half health (user's ask): it rages, rocks fall on the player between moves, rams send two rings.
		l.Health.OnDamage( new DamageInfo { Damage = l.Health.Current - l.Health.MaxHealth * (Leviathan.Phase2At - 0.02f) } );
		await Wait( 0.3f );
		Check( l.Phase == 2 && Leviathan.Rages == 1, "the Leviathan did not rage at half health" );
		var falls = Leviathan.Rockfalls;
		var fallHits = Leviathan.FallingHits;
		l.Force( Leviathan.Act.Wait );
		await Wait( 4f );
		GD.Print( $"[autotest] leviathan: enraged, {Leviathan.Rockfalls - falls} rocks shaken down onto the player, {Leviathan.FallingHits - fallHits} hit" );
		Check( Leviathan.Rockfalls > falls && Leviathan.FallingHits > fallHits, "the enraged Leviathan's rockfall did not come down on a player standing still" );
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Heal( 999f );
		l.Force( Leviathan.Act.Dive );
		var mostRings = 0;
		for ( var t = 0f; t < 3.5f; t += 0.05f ) { mostRings = Math.Max( mostRings, ShockRing.All.Count ); await Wait( 0.05f ); }
		GD.Print( $"[autotest] leviathan: enraged ram, {mostRings} shock rings out at once" );
		Check( mostRings >= 2, "the enraged Leviathan's ram did not send two shock rings" );
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Heal( 999f );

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
