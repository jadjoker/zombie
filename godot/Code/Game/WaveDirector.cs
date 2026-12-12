using Godot;

public enum WaveState { Intermission, Fighting, GameOver }

/// <summary>
/// Port of the s&box WaveDirector: the survival loop. A short break, then a wave of enemies, each wave bigger and
/// tougher; boss waves every few; "suit malfunction" float rounds; an open-world mode where danger climbs with time or
/// exploration; dev tools (spawn a kind, jump waves, clear). Enemy kinds are spawned through <see cref="Spawners"/>,
/// (a kind with no spawner, the zombie, just doesn't come). Numbers are the s&box ones. Enemies appear at the level's
/// spawn points, or failing that on the ground in a ring around the player.
/// </summary>
public partial class WaveDirector : Node3D
{
	public float FirstWaveDelay = 5f;
	public float IntermissionSeconds = 10f;
	public int WaveClearBonus = 50;
	public int BaseZombies = 6;
	public int ZombiesPerWave = 4;
	public int MaxAlive = 24;
	/// <summary> How much of a wave's growth comes, and how many are alive at once, by players in the game (issue 47: it was the same for one as for four). </summary>
	public static float CrowdShare( int players ) => players switch { <= 1 => 0.75f, 2 => 1f, 3 => 1.2f, _ => 1.4f };
	static float Crowd => CrowdShare( Net.Peers.Count() + 1 );
	public int WaveSize( int wave ) => BaseZombies + (int)MathF.Round( ZombiesPerWave * (wave - 1) * Crowd );
	int AliveCap => (int)MathF.Round( MaxAlive * Math.Min( 1.2f, Crowd ) );
	public float SpawnInterval = 1.0f;
	public float MinSpawnDistance = 700f;
	public float MaxSpawnDistance = 1600f;

	public float BlooberChance = 0.4f;
	public int BlooberFromWave = 1;
	public float BlooberBaseHealth = 160f;
	public float BlooberHealthPerWave = 25f;
	public float BlooberSpawnHeight = 90f;

	public float SquilienChance = 0.25f;
	public int SquilienFromWave = 1;
	public float SquilienBaseHealth = 130f;
	public float SquilienHealthPerWave = 20f;
	public float SquilienSpawnHeight = 170f;

	public float CrabChance = 0.3f;
	public int CrabFromWave = 1;
	public float CrabBaseHealth = 130f;
	public float CrabHealthPerWave = 15f;

	public float SpiderChance = 0.2f;
	public int SpiderFromWave = 2;
	public float SpiderBaseHealth = 110f;
	public float SpiderHealthPerWave = 12f;

	public float SharkChance = 0.18f;
	public int SharkFromWave = 2;
	public float SharkBaseHealth = 240f;
	public float SharkHealthPerWave = 35f;
	public float SharkSpawnHeight = 120f;

	public int BossEvery = 5;
	/// <summary> 3500 on his first visit (2500, +10%, then about +25%, user's asks). The level files set it too (levels/*.json wave_director). </summary>
	public float BossBaseHealth = 3500f;
	public float BossHealthPerVisit = 1650f;
	/// <summary> Each time MC-51 comes back he also has this much more health than the last time (playtest 11/12: +20%). </summary>
	public float BossHealthGrowth = 1.2f;
	public float BossSpawnHeight = 160f;
	public float KrakenBaseHealth = 11000f;
	/// <summary> Its dome (shield) at the first visit, and how much tougher each return is (playtest 11/11; 1.5x a return, user's ask). </summary>
	public float KrakenDomeHealth = 1950f, KrakenReturnScale = 1.5f;
	float KrakenScale => MathF.Pow( KrakenReturnScale, Math.Max( 0, KrakenVisits - 1 ) );

	// ---- The Kraken event (issue #30, stage 5): it turns up on waves of its own choosing ----
	/// <summary> Dev menu: lets the Kraken event happen. </summary>
	public bool SpawnKrakenWaves = true;
	/// <summary> The first wave it can come on, and its chance on that wave. </summary>
	public int KrakenFirstWave = 7;
	public float KrakenFirstChance = 0.10f;
	/// <summary>
	/// Its chance by how many rounds it is since it last came: none the round after, then 5%, 15%, 25%, 45%, 75%,
	/// and certain by the seventh. Before its first visit, the wave after the first one counts as three rounds.
	/// </summary>
	static readonly float[] KrakenOdds = { 0f, 0f, 0.05f, 0.15f, 0.25f, 0.45f, 0.75f, 1f };
	/// <summary> Is the Kraken part of this wave, and how many times it has come this game. </summary>
	public bool KrakenWave { get; private set; }
	public int KrakenVisits { get; private set; }
	int krakenRoundsSince;
	bool krakenPending, krakenForced;

	/// <summary> The chance the Kraken comes on the next wave (0 to 1). </summary>
	public float KrakenChanceNext
	{
		get
		{
			var next = Wave + 1;
			if ( krakenForced ) return 1f;
			if ( !SpawnKrakenWaves || OpenWorld || next < KrakenFirstWave ) return 0f;
			if ( SeaTerrain.Area == SeaTerrain.Wreck && AreaTwo.ShipLevel ) return 0f;   // issue #77: indoors
			if ( BossEvery > 0 && next % BossEvery == 0 ) return 0f;   // never on an MC61 wave: held over
			if ( KrakenVisits == 0 && next == KrakenFirstWave ) return KrakenFirstChance;
			var rounds = KrakenVisits == 0 && krakenRoundsSince == 0 ? 3 : krakenRoundsSince + 1;
			return KrakenOdds[Math.Min( rounds, KrakenOdds.Length - 1 )];
		}
	}

	/// <summary> Dev menu: the Kraken comes on the next wave whatever the odds. </summary>
	public void ForceKrakenNextWave() => krakenForced = true;

	/// <summary> Rolls for the Kraken at the start of a wave. </summary>
	void RollKraken()
	{
		KrakenWave = false;
		if ( OpenWorld || (!krakenForced && (!SpawnKrakenWaves || Wave < KrakenFirstWave)) ) return;
		// Not in the Abyss: its fight ring and whirlpool need open ground, and the caves are a maze.
		if ( SeaTerrain.Area == SeaTerrain.Caves && !krakenForced ) return;
		// Nor in the ship when it is the whole stage (issue #77): no open water indoors.
		if ( SeaTerrain.Area == SeaTerrain.Wreck && AreaTwo.ShipLevel && !krakenForced ) return;
		float chance;
		if ( KrakenVisits == 0 && Wave == KrakenFirstWave )
		{
			chance = KrakenFirstChance;
			krakenRoundsSince = 2;   // so the next wave counts as three rounds after
		}
		else
		{
			if ( KrakenVisits == 0 && krakenRoundsSince == 0 ) krakenRoundsSince = 2;   // joined late (a dev wave jump)
			krakenRoundsSince++;
			chance = KrakenOdds[Math.Min( krakenRoundsSince, KrakenOdds.Length - 1 )];
		}
		// Not on top of MC61: the roll is held over and the odds keep climbing.
		if ( !krakenForced && (BossWave || Rng.Float() >= chance) ) return;
		krakenForced = false;
		KrakenWave = true;
		krakenPending = true;
		krakenRoundsSince = 0;
		KrakenVisits++;
		toSpawn /= 2;   // it brings fewer friends
	}

	/// <summary>
	/// Where the Kraken comes up: on the sea bed near the middle of the map, as far as it can get from the buy
	/// stations and from where the players are standing.
	/// </summary>
	Vector3 KrakenSpot()
	{
		var players = PlayerSurvivor.All.Where( p => p.IsAlive ).Select( p => p.RealPosition ).ToList();
		var height = players.Count > 0 ? players[0].Y : GlobalPosition.Y;
		var avoid = GetTree().Root.FindChildren( "*", "", true, false ).OfType<BuyStation>().Select( s => s.GetParent() ).OfType<Node3D>().Select( n => n.GlobalPosition ).ToList();
		// Atlantis (area 3) keeps an open plaza for it on the west avenue; elsewhere it is the map's middle.
		var centre = SeaTerrain.Area == SeaTerrain.Globe ? Atlantis.KrakenCentre.Flat() : Vector3.Zero;
		var best = Nav.Closest( this, centre with { Y = height } );
		var bestScore = float.MinValue;
		foreach ( var radius in new[] { 0f, 5f, 9f, 13f } )
		{
			for ( var i = 0; i < (radius == 0f ? 1 : 10); i++ )
			{
				var angle = i / 10f * MathF.Tau;
				var spot = Nav.Closest( this, centre + new Vector3( MathF.Cos( angle ) * radius, height, MathF.Sin( angle ) * radius ) );
				var clear = avoid.Count > 0 ? avoid.Min( a => a.DistanceTo( spot ) ) : 20f;
				var room = players.Count > 0 ? players.Min( a => a.DistanceTo( spot ) ) : 20f;
				// Clear of the stations matters most, then not under a player, then nearer the middle.
				var score = MathF.Min( clear, 10f ) * 2f + MathF.Min( room, 12f ) - (spot - centre).Flat().Length() * 0.4f;
				if ( score > bestScore ) { bestScore = score; best = spot; }
			}
		}
		return best;
	}

	/// <summary> Every this many rounds the suit malfunctions: no walking, you float (playtest 11/11, was the anchor snap). </summary>
	public int SuitMalfunctionEvery = 4;
	public bool FloatRound;
	/// <summary> The round that just ended was a suit malfunction (the banner then says the suit is back). </summary>
	public bool MalfunctionJustEnded { get; private set; }

	// Open world
	public bool OpenWorld;
	public enum DangerSource { Time, Exploration }
	public DangerSource DangerBy = DangerSource.Time;
	public float SecondsPerLevel = 90f;
	public float SurvivalSeconds;
	public float CellSize = 500f;
	public float DistancePerLevel = 1500f;
	public int CellsPerLevel = 5;
	public int BaseAlive = 4;
	public float AlivePerLevel = 1.5f;
	public float AmbushChance = 0.35f;
	public float DespawnDistance = 3200f;
	public float TeammateRespawnSeconds = 20f;
	public int CellsExplored;
	public float FarthestDistance;

	public bool BossWave;
	public WaveState State = WaveState.Intermission;
	/// <summary> After this wave the teleporter zaps in, and the next wave waits until the player takes it (issue #35). </summary>
	public int TeleportAfterWave = 10;
	/// <summary> After this wave, on the wreck site, the teleporter to the Abyss (area 3) zaps in the same way. </summary>
	public int SecondTeleportAfterWave = 20;
	/// <summary> After this wave, in the Abyss, the teleporter to Atlantis (area 4). </summary>
	public int ThirdTeleportAfterWave = 30;
	/// <summary> The wave after which the teleporter out of the current area comes (0: none, Atlantis is the last). </summary>
	public int NextTeleportWave => SeaTerrain.Area switch { SeaTerrain.Shore => TeleportAfterWave, SeaTerrain.Wreck => SecondTeleportAfterWave, SeaTerrain.Caves => ThirdTeleportAfterWave, _ => 0 };
	/// <summary> The player has gone through the teleporter to the wreck site. </summary>
	public bool Teleported;
	/// <summary> Waiting for the player to take the teleporter (the HUD says so instead of counting down). </summary>
	public bool WaitingForTeleport { get; private set; }

	/// <summary> Called on the far side of the teleporter: the next wave starts shortly. </summary>
	public void TeleportDone()
	{
		Teleported = true;
		WaitingForTeleport = false;
		if ( State == WaveState.Intermission ) nextWaveAt = 5f;
	}
	public int Wave;
	public int Kills;
	public int ZombiesRemaining;
	public float SecondsUntilNextWave;
	public TimeSince TimeSinceWaveStarted { get; private set; } = 999f;
	public TimeSince TimeSinceWaveCleared { get; private set; } = 999f;
	public int AliveCount => alive.Count;

	// Dev toggles
	public bool SpawningPaused;
	public bool SpawnZombies;
	public bool SpawnBloobers = true;
	public bool SpawnSquiliens = true;
	public bool SpawnCrabs = true;
	public bool SpawnSpiders;
	public bool SpawnSharks = true;
	public bool SpawnBossWaves = true;

	/// <summary>
	/// Issue #74: on the wreck site, walkers (the kinds that walk the navmesh) can come out in the ship's rooms instead
	/// of the sand: `ShipSpawnChance` of them while everyone is outside, `ShipSpawnInsideChance` while anyone is in it.
	/// Never closer than `ShipSpawnAway` metres to a living player.
	/// </summary>
	public bool ShipSpawns = true;
	public float ShipSpawnChance = 0.2f;
	public float ShipSpawnInsideChance = 0.6f;
	public float ShipSpawnAway = 14f;
	public int ShipSpawnNearest = 5;
	/// <summary> When the ship is the whole stage (issue #77) these come out in the dining saloon, the biggest room. </summary>
	static readonly HashSet<EnemyKind> ShipBigKinds = new() { EnemyKind.Boss, EnemyKind.KingRaymond, EnemyKind.Lighthouse, EnemyKind.Leviathan, EnemyKind.Queen, EnemyKind.Poseidon, EnemyKind.LanternMother, EnemyKind.Davey };
	public int ShipSpawned;
	static readonly HashSet<EnemyKind> ShipWalkers = new() { EnemyKind.Crew, EnemyKind.Zombie, EnemyKind.Crab, EnemyKind.HermitCrab, EnemyKind.Spider, EnemyKind.Shrimp };

	public enum EnemyKind { Zombie, Bloober, Squilien, Crab, Boss, Spider, Kraken, RockyShark, Seahorse, Poseidon, Mermaid, Davey, Angler, FishSwarm, Stingray, KingRaymond, Puffer, HermitCrab, Cleaner, Warden, Leviathan, Queen, Lighthouse, LanternMother, Shrimp, Mantis, Charioteer, Philosopher, Turtle, Diver, BagJelly, Crew }

	/// <summary> Mermaids: only in Atlantis (area 3), half of the mix there. Health about 30% over a Bloober's. </summary>
	public bool SpawnMermaids = true;
	public float MermaidChance = 0.5f;
	public float MermaidBaseHealth = 208f;
	public float MermaidHealthPerWave = 32.5f;

	/// <summary> Deep sea anglers: from the Abyss on (user's ask), a share of each wave. Health a little over a Rocky Shark's. </summary>
	public bool SpawnAnglers = true;
	public float AnglerChance = 0.14f;
	public int MaxAnglers = 3;             // never more than this many anglers alive at once
	public float AnglerBaseHealth = 370f;
	public float AnglerHealthPerWave = 38f;

	/// <summary> Sting rays (user's design): from wave `StingrayFromWave` (15) on, at most `MaxStingrays` alive. Health as the angler's. </summary>
	public bool SpawnStingrays = true;
	public float StingrayChance = 0.13f;
	public int StingrayFromWave = 15;     // user's ask (was the whole wreck site)
	public int StingrayToWave = 30;       // user's ask: none after the Abyss
	public int MaxStingrays = 4;
	public float StingrayBaseHealth = 370f;
	public float StingrayHealthPerWave = 38f;

	/// <summary>
	/// The drowned crew (issue #77, user's ask): skeletons of the liner's crew, only when the ship is the whole second
	/// stage, `CrewChance` of what comes out there. Six ranks (<see cref="DrownedCrew.Rank"/>), health by rank.
	/// </summary>
	public bool SpawnCrew = true;
	public float CrewChance = 0.6f;
	public float CrewBaseHealth = 150f;
	public float CrewHealthPerWave = 20f;

	/// <summary> Pistol shrimps (user's design; reworked as a trash-evolved battery snapper, issue #56): waves `ShrimpFromWave` to `ShrimpToWave` (the wreck site and the Abyss), at most `MaxShrimp` alive. Between a crab and an angler. </summary>
	public bool SpawnShrimp = true;
	public float ShrimpChance = 0.12f;
	public int ShrimpFromWave = 11, ShrimpToWave = 30;
	public int MaxShrimp = 3;
	public float ShrimpBaseHealth = 230f;
	public float ShrimpHealthPerWave = 25f;

	/// <summary> The Glass Knuckle, the mantis shrimp (user's pick; reworked as trash-evolved, issue #57): from wave `MantisFromWave` (11) on, one or two at a time (`MaxMantis`). </summary>
	public bool SpawnMantis = true;
	public float MantisChance = 0.1f;
	public int MantisFromWave = 11;
	public int MaxMantis = 2;
	public float MantisBaseHealth = 320f;
	public float MantisHealthPerWave = 32f;

	/// <summary>
	/// Atlantis's own mobs (user's design, waves 31 to 40, scaled for the late game like the mermaids): the Charioteer
	/// (`MaxCharioteer` 1), the Philosopher Squid (`MaxPhilosopher` 1) and the Olympian Turtle (`MaxTurtle` 2).
	/// </summary>
	public bool SpawnAtlanteans = true;
	public float CharioteerChance = 0.06f, PhilosopherChance = 0.07f, TurtleChance = 0.09f;
	public int MaxCharioteer = 1, MaxPhilosopher = 1, MaxTurtle = 2;
	public float CharioteerBaseHealth = 700f, CharioteerHealthPerWave = 75f;
	public float PhilosopherBaseHealth = 450f, PhilosopherHealthPerWave = 45f;
	public float TurtleBaseHealth = 550f, TurtleHealthPerWave = 55f;

	/// <summary> Cave Wardens (user's ask: the old wave 25 boss as a mob at half size): the Abyss only, at most `MaxWardens` alive. About three anglers' health; the shell turns some of every shot. </summary>
	public bool SpawnWardens = true;
	public float WardenChance = 0.1f;
	public int MaxWardens = 2;
	public float WardenBaseHealth = 600f;
	public float WardenHealthPerWave = 60f;

	/// <summary> Fish swarms (user's ask: a regular enemy, not set about the map): a share of each wave from `FishFromWave`, at most `MaxFish` alive. One swarm is one enemy. </summary>
	public bool SpawnFish = true;
	public float FishChance = 0.12f;
	public int FishFromWave = 2;
	public int MaxFish = 3;
	public float FishBaseHealth = 110f;
	public float FishHealthPerWave = 14f;

	/// <summary> Bag jellies (issue #62): a share of each wave on the shore and the wreck (stages 1 and 2) from `BagFromWave`, one alive at a time. </summary>
	public bool SpawnBags = true;
	public float BagChance = 0.07f;
	public int BagFromWave = 2;
	public int MaxBags = 1;
	public float BagBaseHealth = 40f;
	public float BagHealthPerWave = 6f;

	/// <summary> Puffer bombers (user's pick): a share of each wave from `PufferFromWave`, anywhere, at most `MaxPuffers` alive. Weak on purpose: shoot them early. </summary>
	public bool SpawnPuffers = true;
	public float PufferChance = 0.1f;
	public int PufferFromWave = 3;
	public int MaxPuffers = 4;
	public float PufferBaseHealth = 60f;
	public float PufferHealthPerWave = 8f;

	/// <summary>
	/// Cleaner wrasses (user's design): healers, a share of each wave from `CleanerFromWave` (6), at most `MaxCleaners` (2)
	/// alive. Weak (two or three rifle shots); their patients' shield is `CleanerShield`, growing with the wave.
	/// </summary>
	public bool SpawnCleaners = true;
	public float CleanerChance = 0.08f;
	public int CleanerFromWave = 6;
	public int MaxCleaners = 2;
	public float CleanerBaseHealth = 50f;
	public float CleanerHealthPerWave = 6f;
	public float CleanerShieldBase = 100f;
	public float CleanerShieldPerWave = 15f;
	/// <summary> The shield a wrasse gives this wave: 100 on its first wave, more each wave after. </summary>
	public float CleanerShield => CleanerShieldBase + CleanerShieldPerWave * Math.Max( 0, Wave - CleanerFromWave );

	/// <summary> Hermit crab squatters (user's pick): this share of the crabs, from `HermitFromWave`, wear a shell of junk. Crab health. </summary>
	public bool SpawnHermits = true;
	public float HermitShare = 0.3f;
	public int HermitFromWave = 2;

	/// <summary> The boss wave the Lighthouse Hermit (user's pick) takes from MC-51: the last on the shore. </summary>
	public int LighthouseWave = 10;
	/// <summary> Between MC-51 (2500 on wave 5) and King Raymond (10000 on wave 15). </summary>
	public float LighthouseHealth = 7000f;

	/// <summary> The boss wave King Raymond IV (the sting ray king, user's design) takes from MC61: the middle of the wreck site. </summary>
	public int KingRaymondWave = 15;
	/// <summary> 10000 (user's choice), a little under Davey (11000). </summary>
	public float KingRaymondHealth = 20000f;

	/// <summary> The boss wave Davey (the alien ghost pirate) takes from MC61: the last on the wreck site. </summary>
	public int DaveyWave = 20;
	/// <summary>
	/// His health against the MC-51 he replaces (6500 on wave 20): 11000 on wave 20 (user's choice), a little over a
	/// first Kraken's 8000. Half of it is fought topside with the wave still coming, half alone in his locker.
	/// </summary>
	public float DaveyHealth = 15000f;

	/// <summary> The Abyss's bosses (user's picks): the Lantern Mother in the middle (wave 25, in place of the Blind Warden), the Leviathan last (wave 30). </summary>
	// Every boss has 10% more health than before (user's ask, Nov 2026): MC-51, the Kraken and each named boss below.
	// Then about 25% more, rounded to the nearest 1000 (playtest 11/30, issue #46; MC-51 to 3500, since 3000 would be +9%).
	public int LanternWave = 25;
	public float LanternHealth = 40000f;
	public int LeviathanWave = 30;
	public float LeviathanHealth = 60000f;   // (user's ask with its second phase, was 52000)

	/// <summary> The Mermaid Queen (user's pick): the middle of Atlantis, the wave MC-51 had between the Leviathan and Poseidon. </summary>
	public int QueenWave = 35;
	/// <summary> Between the Leviathan (24000 on wave 30) and Poseidon (37500 on wave 40). </summary>
	public float QueenHealth = 62000f;

	/// <summary> The boss wave Poseidon takes from MC61: the last in Atlantis (Atlantis is waves 31 to 40 since the Abyss came in at 21 to 30). </summary>
	public int PoseidonWave = 40;
	/// <summary> 25% more than his first 30000 (user's ask, with the move to wave 40). </summary>
	public float PoseidonHealth = 90000f;   // (user's ask with his second phase, was 75000)
	/// <summary> Seahorses (Poseidon's summons): weak, so a hit or two kills one. </summary>
	public float SeahorseBaseHealth = 20f;
	public float SeahorseHealthPerWave = 0.5f;

	/// <summary> How each kind is made, given a spot on the ground, its health and a facing. Null: not ported yet. </summary>
	public static readonly Dictionary<EnemyKind, Func<WaveDirector, Vector3, float, Node3D>> Spawners = new()
	{
		[EnemyKind.Bloober] = ( d, at, health ) =>
		{
			// A six-pack of small spotted eels (issue #63), sharing the Bloober's health; one wave enemy.
			var b = SixPack.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * d.BlooberSpawnHeight * U.In, health );
			b.RotationDegrees = new Vector3( 0f, Rng.Float( 0f, 360f ), 0f );
			b.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return b;
		},
		[EnemyKind.Squilien] = ( d, at, health ) =>
		{
			var q = Squilien.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * d.SquilienSpawnHeight * U.In, health );
			q.Hue = Squilien.TestHue >= 0f ? Squilien.TestHue : Rng.Float();
			q.RotationDegrees = new Vector3( 0f, Rng.Float( 0f, 360f ), 0f );
			q.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return q;
		},
		[EnemyKind.Crab] = ( d, at, health ) =>
		{
			var c = JunkCrab.Spawn( d.GetTree().CurrentScene, at, health );
			c.Hue = JunkCrab.TestHue >= 0f ? JunkCrab.TestHue : Rng.Float();
			c.Size = JunkCrab.TestHue >= 0f ? 1f : Rng.Float( 0.9f, 1.15f );
			c.RotationDegrees = new Vector3( 0f, Rng.Float( 0f, 360f ), 0f );
			c.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return c;
		},
		[EnemyKind.Boss] = ( d, at, health ) =>
		{
			var m = MC61.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * d.BossSpawnHeight * U.In, health );
			m.RotationDegrees = new Vector3( 0f, Rng.Float( 0f, 360f ), 0f );
			m.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return m;
		},
		[EnemyKind.Kraken] = ( d, at, health ) =>
		{
			var k = Kraken.Spawn( d.GetTree().CurrentScene, at, health );
			k.HelmetHealth = d.KrakenDomeHealth * d.KrakenScale * BossPlayerScale( PlayerSurvivor.All.Count );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) k.GlobalBasis = Shapes.LookAt( toPlayer );
			k.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return k;
		},
		[EnemyKind.Angler] = ( d, at, health ) =>
		{
			var a = Angler.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 1.6f, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) a.GlobalBasis = Shapes.LookAt( toPlayer );
			a.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return a;
		},
		[EnemyKind.Stingray] = ( d, at, health ) =>
		{
			var r = Stingray.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 0.5f, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) r.GlobalBasis = Shapes.LookAt( toPlayer );
			r.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return r;
		},
		[EnemyKind.KingRaymond] = ( d, at, health ) =>
		{
			var r = KingRaymond.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 1.2f, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) r.GlobalBasis = Shapes.LookAt( toPlayer );
			r.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return r;
		},
		[EnemyKind.Diver] = ( d, at, health ) =>
		{
			var g = DeepDiver.Spawn( d.GetTree().CurrentScene, at, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) g.GlobalBasis = Shapes.LookAt( toPlayer );
			g.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return g;
		},
		[EnemyKind.Lighthouse] = ( d, at, health ) =>
		{
			var h = LighthouseHermit.Spawn( d.GetTree().CurrentScene, at, health );
			h.CrabHealth = d.CrabBaseHealth + d.CrabHealthPerWave * (d.Wave - 1);
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) h.GlobalBasis = Shapes.LookAt( toPlayer );
			h.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return h;
		},
		[EnemyKind.Warden] = ( d, at, health ) =>
		{
			var w = CaveWarden.Spawn( d.GetTree().CurrentScene, at, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) w.GlobalBasis = Shapes.LookAt( toPlayer );
			w.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return w;
		},
		[EnemyKind.LanternMother] = ( d, at, health ) =>
		{
			// In the Abyss she comes in over the hub across from the players (a dev menu placement stays where it is put).
			if ( d.forcedSpawn is null && SeaTerrain.Area == SeaTerrain.Caves ) at = LanternMother.HubEntry( PlayerSurvivor.FindNearestAlive( at )?.RealPosition ?? at );
			var m = LanternMother.Spawn( d.GetTree().CurrentScene, at, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) m.GlobalBasis = Shapes.LookAt( toPlayer );
			m.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return m;
		},
		[EnemyKind.Leviathan] = ( d, at, health ) =>
		{
			var l = Leviathan.Spawn( d.GetTree().CurrentScene, Leviathan.EntryPoint, health );
			l.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return l;
		},
		[EnemyKind.Crew] = ( d, at, health ) =>
		{
			var rank = DrownedCrew.NextRank ?? DrownedCrew.PickRank();
			DrownedCrew.NextRank = null;
			var c = DrownedCrew.Spawn( d.GetTree().CurrentScene, at, health * DrownedCrew.HealthScale( rank ), rank, Rng.Int( 0, 1_000_000 ) );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) c.GlobalBasis = Shapes.LookAt( toPlayer );
			c.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return c;
		},
		[EnemyKind.Shrimp] = ( d, at, health ) =>
		{
			var s = PistolShrimp.Spawn( d.GetTree().CurrentScene, at, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) s.GlobalBasis = Shapes.LookAt( toPlayer );
			s.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return s;
		},
		[EnemyKind.Charioteer] = ( d, at, health ) =>
		{
			var c = Charioteer.Spawn( d.GetTree().CurrentScene, at, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) c.GlobalBasis = Shapes.LookAt( toPlayer );
			c.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return c;
		},
		[EnemyKind.Philosopher] = ( d, at, health ) =>
		{
			var q = PhilosopherSquid.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 4f, health );
			q.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return q;
		},
		[EnemyKind.Turtle] = ( d, at, health ) =>
		{
			var t = OlympianTurtle.Spawn( d.GetTree().CurrentScene, at, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) t.GlobalBasis = Shapes.LookAt( toPlayer );
			t.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return t;
		},
		[EnemyKind.Mantis] = ( d, at, health ) =>
		{
			var m = MantisShrimp.Spawn( d.GetTree().CurrentScene, at, health );
			if ( d.forcedSpawn is null ) m.MaybeArriveDug();   // the wave's own, not one placed by hand
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) m.GlobalBasis = Shapes.LookAt( toPlayer );
			m.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return m;
		},
		[EnemyKind.Puffer] = ( d, at, health ) =>
		{
			var f = PufferBomber.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 1.6f, health );
			f.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return f;
		},
		[EnemyKind.BagJelly] = ( d, at, health ) =>
		{
			var b = BagJelly.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 1.8f, health );
			b.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return b;
		},
		[EnemyKind.Cleaner] = ( d, at, health ) =>
		{
			var w = CleanerWrasse.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 1.5f, health );
			w.ShieldMax = d.CleanerShield;
			w.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return w;
		},
		[EnemyKind.HermitCrab] = ( d, at, health ) =>
		{
			var c = HermitCrab.Spawn( d.GetTree().CurrentScene, at, health );
			c.Hue = JunkCrab.TestHue >= 0f ? JunkCrab.TestHue : Rng.Float();
			c.Size = Rng.Float( 0.95f, 1.15f );
			c.RotationDegrees = new Vector3( 0f, Rng.Float( 0f, 360f ), 0f );
			c.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return c;
		},
		[EnemyKind.FishSwarm] = ( d, at, health ) =>
		{
			var colour = FishLooks.Colours[Rng.Int( 0, FishLooks.Colours.Length - 1 )];
			var f = FishSwarm.SpawnHunter( d.GetTree().CurrentScene, at + Vector3.Up * 2.2f, colour, Rng.Int( 40, 60 ), health, FishLooks.RandomTheme() );
			f.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return f;
		},
		[EnemyKind.Seahorse] = ( d, at, health ) =>
		{
			var s = Seahorse.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 1.4f, health );
			s.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return s;
		},
		[EnemyKind.Mermaid] = ( d, at, health ) =>
		{
			var m = Mermaid.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 1.3f, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) m.GlobalBasis = Shapes.LookAt( toPlayer );
			m.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return m;
		},
		[EnemyKind.Poseidon] = ( d, at, health ) =>
		{
			var p = Poseidon.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 4.5f, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) p.GlobalBasis = Shapes.LookAt( toPlayer );
			p.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return p;
		},
		[EnemyKind.Queen] = ( d, at, health ) =>
		{
			var q = MermaidQueen.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 4.4f, health );
			q.GuardHealth = d.MermaidBaseHealth + d.MermaidHealthPerWave * (d.Wave - 1);
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) q.GlobalBasis = Shapes.LookAt( toPlayer );
			q.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return q;
		},
		[EnemyKind.Davey] = ( d, at, health ) =>
		{
			var g = DaveyJones.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * 2.1f, health );
			var toPlayer = ((PlayerSurvivor.FindNearestAlive( at )?.WorldPosition ?? at + Vector3.Forward) - at).Flat();
			if ( !toPlayer.IsNearlyZero() ) g.GlobalBasis = Shapes.LookAt( toPlayer );
			g.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return g;
		},
		[EnemyKind.Spider] = ( d, at, health ) =>
		{
			var s = SeaSpider.Spawn( d.GetTree().CurrentScene, at, health );
			s.RotationDegrees = new Vector3( 0f, Rng.Float( 0f, 360f ), 0f );
			s.Size = Rng.Float( 0.9f, 1.1f );
			s.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return s;
		},
		[EnemyKind.RockyShark] = ( d, at, health ) =>
		{
			var s = RockyShark.Spawn( d.GetTree().CurrentScene, at + Vector3.Up * d.SharkSpawnHeight * U.In, health );
			s.Hue = Rng.Float();
			s.Size = Rng.Float( 0.9f, 1.12f );
			s.RotationDegrees = new Vector3( 0f, Rng.Float( 0f, 360f ), 0f );
			s.Killed += x => { d.alive.Remove( x ); d.Kills++; };
			return s;
		},
	};

	public static WaveDirector Current { get; private set; }

	readonly List<Node3D> alive = new();
	readonly HashSet<(int, int)> visitedCells = new();
	int toSpawn;
	bool bossPending;
	TimeUntil nextWaveAt;
	TimeSince timeSinceSpawn;
	TimeSince deadTimer;
	Vector3? forcedSpawn;
	bool originSet;
	Vector3 origin;
	int lastDanger;

	/// <summary> MC-51's health on a boss wave: the base, a flat amount a visit, and 20% more each visit on top. </summary>
	public float BossHealthAt( int wave )
	{
		var visits = Math.Max( 0, wave / Math.Max( 1, BossEvery ) - 1 );
		return (BossBaseHealth + BossHealthPerVisit * visits) * MathF.Pow( BossHealthGrowth, visits );
	}

	public int NextBossWave => BossEvery > 0 ? (Wave / BossEvery + 1) * BossEvery : 0;

	/// <summary> The Deep Diver (user's design): a giant brass diving suit, in the shore's and the wreck's pools. Health on wave 15; other waves scale it (`PoolHealth`). </summary>
	public float DiverHealth = 32000f;
	public const int DiverHomeWave = 15;
	/// <summary> The Deep Diver's wave: the last on the wreck site, in Davey's place (user's ask; Davey is out of runs for now). </summary>
	public int DiverWave = 20;

	/// <summary>
	/// The boss pool (user's ask): each run every area's boss waves draw their bosses at random, without repeats, from the bosses
	/// that fit that area: the shore (waves 5, 10) from MC-51, the Lighthouse Hermit and the Deep Diver; the wreck site (15, 20)
	/// from King Raymond, Davey and the Deep Diver (it comes once a run at most); the Abyss (25, 30) the Lantern Mother and the
	/// Leviathan in either order. Atlantis keeps the Mermaid Queen (35) and Poseidon (40, the finale). Off: the old fixed order
	/// (tests, unless `--randombosses`; dev menu, World, Waves). The host draws; joiners get the boss with the wave.
	/// </summary>
	public static bool RandomBosses = !AutoTest.Requested || OS.GetCmdlineUserArgs().Contains( "--randombosses" );
	readonly Dictionary<int, EnemyKind> bossPicks = new();
	EnemyKind? netBoss;
	public IReadOnlyDictionary<int, EnemyKind> BossPicks => bossPicks;

	/// <summary> Draws this run's bosses (the host or offline, once at the start of a run). </summary>
	public void DrawBosses()
	{
		bossPicks.Clear();
		if ( !RandomBosses ) return;
		var used = new HashSet<EnemyKind>();
		void Area( int[] waves, EnemyKind[] pool )
		{
			var left = pool.Where( k => !used.Contains( k ) ).OrderBy( _ => Rng.Float() ).ToList();
			for ( var i = 0; i < waves.Length && i < left.Count; i++ ) { bossPicks[waves[i]] = left[i]; used.Add( left[i] ); }
		}
		// Fixed up to wave 20 (user's ask): Morris the Magnificent (MC-51) on 5, the Lighthouse Hermit on 10, King Raymond
		// on 15, the Deep Diver on 20 (Davey is out for now). Only the Abyss's two are drawn.
		bossPicks[BossEvery] = EnemyKind.Boss;
		bossPicks[LighthouseWave] = EnemyKind.Lighthouse;
		bossPicks[KingRaymondWave] = EnemyKind.KingRaymond;
		bossPicks[DiverWave] = EnemyKind.Diver;
		Area( new[] { LanternWave, LeviathanWave }, new[] { EnemyKind.LanternMother, EnemyKind.Leviathan } );
		GD.Print( $"[waves] bosses this run: {string.Join( ", ", bossPicks.OrderBy( kv => kv.Key ).Select( kv => $"{kv.Key} {kv.Value}" ) )}" );
	}

	/// <summary> Testing aid and dev menu: this boss on that wave. </summary>
	public void SetBoss( int wave, EnemyKind kind ) => bossPicks[wave] = kind;

	/// <summary> The wave each pool boss was made for (its health there is its listed health). </summary>
	int HomeWave( EnemyKind kind ) => kind switch
	{
		EnemyKind.Lighthouse => LighthouseWave, EnemyKind.KingRaymond => KingRaymondWave, EnemyKind.Davey => DaveyWave,
		EnemyKind.LanternMother => LanternWave, EnemyKind.Leviathan => LeviathanWave, EnemyKind.Diver => DiverHomeWave, _ => Wave,
	};

	/// <summary> A pool boss off its own wave: its health scaled by how MC-51's grows between the two waves. </summary>
	float PoolHealth( EnemyKind kind, float home ) => home * BossHealthAt( Math.Max( BossEvery, Wave ) ) / BossHealthAt( HomeWave( kind ) );

	/// <summary> Who comes on this boss wave: this run's draw (`DrawBosses`), else the fixed order below. </summary>
	public EnemyKind BossKind => netBoss is { } n && Net.IsClient ? n : bossPicks.TryGetValue( Wave, out var picked ) ? picked : FixedBossKind;

	/// <summary> Who comes on this boss wave: King Raymond IV on 15, the Deep Diver on 20, the Lantern Mother on 25, the Leviathan on 30 (in the Abyss), Poseidon on 40, MC-51 on the rest. </summary>
	public EnemyKind FixedBossKind => Wave == QueenWave ? EnemyKind.Queen : Wave == LanternWave ? EnemyKind.LanternMother : SeaTerrain.Area == SeaTerrain.Caves && Wave == LeviathanWave ? EnemyKind.Leviathan : Wave == PoseidonWave ? EnemyKind.Poseidon : Wave == DiverWave ? EnemyKind.Diver : Wave == KingRaymondWave ? EnemyKind.KingRaymond : SeaTerrain.Area == SeaTerrain.Shore && Wave == LighthouseWave ? EnemyKind.Lighthouse : EnemyKind.Boss;

	public float DangerProgress => DangerBy == DangerSource.Time
		? (SurvivalSeconds % MathF.Max( 1f, SecondsPerLevel )) / MathF.Max( 1f, SecondsPerLevel )
		: MathX.Clamp( ((FarthestDistance % MathF.Max( 1f, DistancePerLevel )) / MathF.Max( 1f, DistancePerLevel ) + ((CellsExplored - 1) % Math.Max( 1, CellsPerLevel )) / (float)Math.Max( 1, CellsPerLevel )) * 0.5f, 0f, 1f );

	public override void _Ready()
	{
		Name = "WaveDirector";
		Current = this;
		RunAwards.Reset();
		VoiceChat.Ensure( this );
		nextWaveAt = FirstWaveDelay;
		if ( !Net.IsClient ) CallDeferred( MethodName.DrawBosses );   // (after the level's settings are applied)
		RebuildStation.Ensure( this );   // shown online only (#98)
	}

	public override void _ExitTree()
	{
		if ( Current == this ) Current = null;
	}

	public override void _Process( double delta )
	{
		EnemyVoices.Step();
		AreaLife.Step( this, (float)delta );
		if ( !Net.IsClient ) BossShove.Step( (float)delta );   // bosses throw off players who stay in their face
		// Online, a joiner's director only shows the host's run (ApplyNet); the host's spawns and counts.
		if ( Net.IsClient )
		{
			alive.RemoveAll( n => !IsInstanceValid( n ) );
			// The game over says "press jump to try again" on every machine: a joiner's press asks the host.
			if ( State == WaveState.GameOver && Input.IsActionJustPressed( "jump" ) ) Net.Instance?.RequestRestart();
			return;
		}
		if ( State == WaveState.GameOver && Input.IsActionJustPressed( "jump" ) ) Restart();

		alive.RemoveAll( n => !IsInstanceValid( n ) || (n is ICreature c && c.IsDead) );
		ZombiesRemaining = toSpawn + alive.Count;
		SecondsUntilNextWave = MathF.Max( 0f, nextWaveAt );
		LastOnePanics();
		if ( State == WaveState.GameOver ) return;

		if ( PlayerSurvivor.All.Count > 0 && PlayerSurvivor.FindNearestAlive( GlobalPosition ) is null )
		{
			State = WaveState.GameOver;
			return;
		}

		if ( OpenWorld ) { UpdateOpenWorld( (float)delta ); return; }

		if ( State == WaveState.Intermission )
		{
			if ( DockHouse.HoldWaves && Wave == 0 ) { nextWaveAt = MathF.Max( (float)nextWaveAt, FirstWaveDelay ); return; }
			// After wave 10 the teleporter zaps in near the landing spot, and wave 11 waits for the player to take it;
			// after wave 20 on the wreck site, the same for Atlantis.
			if ( NextTeleportWave > 0 && Wave == NextTeleportWave && SeaTerrain.Active )
			{
				WaitingForTeleport = true;
				// In the Abyss the way on is the hole under the statue, once every key is found (user's design); on the
				// wreck it is in the cargo hold, once every captain's key has opened its doors (issue #73).
				var caves = SeaTerrain.Area == SeaTerrain.Caves;
				var hold = SeaTerrain.Area == SeaTerrain.Wreck && AbyssKeys.OnShip;
				var breach = SeaTerrain.Area == SeaTerrain.Shore && AreaTwo.ShipLevel;   // issue #77: the liner's hull, not a pad
				if ( Teleporter.Current is null && TimeSinceWaveCleared > 2.5f && (!(caves || hold) || AbyssKeys.AllFound) && GetTree().CurrentScene is Node3D level )
					Teleporter.Spawn( level, breach ? AreaTwo.ShoreBreachSpot( level ) : TeleporterNear(), exact: caves || hold || breach );
				nextWaveAt = MathF.Max( (float)nextWaveAt, 1f );
				return;
			}
			WaitingForTeleport = false;
			if ( nextWaveAt <= 0f ) StartWave();
			return;
		}

		if ( bossPending )
		{
			if ( !SpawnBossWaves ) bossPending = false;
			// Wave 15 is King Raymond's, wave 20 Davey's and wave 30 Poseidon's instead of MC61's.
			else if ( !SpawningPaused && Spawn( BossKind ) ) bossPending = false;
		}

		if ( krakenPending && !SpawningPaused && !DaveyJones.InLocker )
		{
			var spot = KrakenSpot();
			var toward = PlayerSurvivor.FindNearestAlive( spot )?.WorldPosition ?? spot + Vector3.Forward;
			if ( SpawnAt( EnemyKind.Kraken, spot, toward ) is not null ) krakenPending = false;
		}

		if ( toSpawn > 0 && alive.Count < AliveCap && timeSinceSpawn >= SpawnInterval )
		{
			if ( !SpawningPaused && !DaveyJones.InLocker )
			{
				noSpotLastTry = false;
				if ( TrySpawnEnemy() ) { toSpawn--; failedSpawns = 0; }
				// No free spot is usually brief (players standing by every spawn point): keep trying far longer than
				// when nothing at all can spawn (every kind for this round switched off).
				else if ( ++failedSpawns >= (noSpotLastTry ? MaxFailedSpotTries : MaxFailedSpawns) )
				{
					// Nothing can spawn (every kind that fits this round is off, or no spot was found): end the
					// wave's spawning instead of waiting forever.
					GD.PushWarning( $"WaveDirector: wave {Wave} gave up on {toSpawn} spawns after {failedSpawns} failed tries" );
					toSpawn = 0;
					failedSpawns = 0;
				}
			}
			timeSinceSpawn = 0f;
		}

		if ( toSpawn <= 0 && !bossPending && !krakenPending && alive.Count == 0 )
		{
			var wasMalfunction = FloatRound;
			State = WaveState.Intermission;
			nextWaveAt = IntermissionSeconds;
			FloatRound = false;
			TimeSinceWaveCleared = 0f;
			MalfunctionJustEnded = wasMalfunction;
			Sfx.Play2D( wasMalfunction ? "suit_restore" : "wave_cleared" );
			var index = 0;
			foreach ( var survivor in PlayerSurvivor.All.ToList() )
			{
				if ( survivor.IsAlive ) survivor.RewardPoints( WaveClearBonus * Wave );
				else if ( survivor.Downed ) survivor.Revive( 1f );   // a cleared wave gets the downed up where they lie
				else survivor.Respawn( RespawnPosition( index ), fullReset: false );
				// A skill tree token for every wave cleared (up to 50 a run), spent from the pause menu.
				if ( PlayerSkills.Of( survivor.Controller ) is { } skills && skills.Earned < Skills.MaxTokens )
				{
					skills.Award();
					GameHud.Announce( $"+1 skill token  ({Controls.Label( "pause" )})", UiStyle.Gold );
				}
				index++;
			}
		}
	}

	(int, int) CellOf( Vector3 p ) => ((int)MathF.Floor( p.X / (CellSize * U.In) ), (int)MathF.Floor( p.Z / (CellSize * U.In) ));

	void UpdateOpenWorld( float dt )
	{
		State = WaveState.Fighting;
		FloatRound = false;
		BossWave = false;
		bossPending = false;
		toSpawn = 0;
		var players = PlayerSurvivor.All.Where( p => p.IsAlive ).ToList();
		if ( !originSet && players.Count > 0 )
		{
			originSet = true;
			origin = players[0].RealPosition;
			visitedCells.Clear();
			visitedCells.Add( CellOf( origin ) );
			lastDanger = 0;
			Wave = 1;
			timeSinceSpawn = SpawnInterval;
		}
		if ( !originSet ) return;

		var ambush = 0;
		foreach ( var p in players )
		{
			if ( visitedCells.Add( CellOf( p.RealPosition ) ) && Rng.Float() < AmbushChance ) ambush += Rng.Int( 1, 2 );
			FarthestDistance = MathF.Max( FarthestDistance, (p.RealPosition - origin).Flat().Length() / U.In );
		}
		CellsExplored = visitedCells.Count;
		SurvivalSeconds += dt;
		Wave = DangerBy == DangerSource.Time
			? 1 + (int)(SurvivalSeconds / MathF.Max( 1f, SecondsPerLevel ))
			: 1 + (int)(FarthestDistance / MathF.Max( 1f, DistancePerLevel )) + (CellsExplored - 1) / Math.Max( 1, CellsPerLevel );
		if ( Wave > lastDanger )
		{
			if ( lastDanger > 0 ) TimeSinceWaveStarted = 0f;
			lastDanger = Wave;
		}

		if ( players.Count > 0 )
		{
			foreach ( var node in alive.ToList() )
			{
				if ( !IsInstanceValid( node ) ) continue;
				var nearest = players.Min( p => p.RealPosition.DistanceTo( node.GlobalPosition ) ) / U.In;
				if ( nearest > DespawnDistance ) { alive.Remove( node ); node.QueueFree(); }
			}
		}

		var target = Math.Min( MaxAlive, BaseAlive + (int)(AlivePerLevel * (Wave - 1)) );
		if ( !SpawningPaused )
		{
			for ( var i = 0; i < ambush && alive.Count < MaxAlive; i++ ) TrySpawnEnemy();
			if ( alive.Count < target && timeSinceSpawn >= SpawnInterval )
			{
				TrySpawnEnemy();
				timeSinceSpawn = 0f;
			}
		}

		var allPlayers = PlayerSurvivor.All.ToList();
		if ( !allPlayers.Any( p => p.IsDead ) ) deadTimer = 0f;   // (the downed wait for a teammate instead)
		else if ( players.Count > 0 && deadTimer >= TeammateRespawnSeconds )
		{
			var index = 0;
			// Beside a teammate who is out in the open: not one swallowed into the Leviathan's stomach far under the map
			// (a robot put there with nothing holding it fell forever) or held by something.
			var buddy = players.FirstOrDefault( q => q.Controller is { Scripted: false } && q.RealPosition.Y > Leviathan.StomachAt.Y + 30f );
			foreach ( var p in allPlayers.Where( q => q.IsDead ) )
				p.Respawn( buddy is not null ? buddy.RealPosition + Vector3.Right * (60f + 40f * index++) * U.In : RespawnPosition( index++ ), fullReset: false );
			deadTimer = 0f;
		}
	}

	/// <summary> An enemy that joined the wave on its own (a summoned seahorse): it counts toward clearing the wave. </summary>
	public void Adopt( Creature creature )
	{
		if ( creature is null || alive.Contains( creature ) ) return;
		alive.Add( creature );
		creature.Killed += x => { alive.Remove( x ); Kills++; };
	}

	int credited;
	/// <summary> Spawn tries in a row that failed; after <see cref="MaxFailedSpawns"/> the wave stops spawning. </summary>
	int failedSpawns;
	const int MaxFailedSpawns = 10;
	/// <summary> Tries in a row with no free spawn spot before the wave stops spawning (about two minutes). </summary>
	const int MaxFailedSpotTries = 120;
	bool noSpotLastTry;

	/// <summary> A kill outside the wave's own spawns (the dive's Bloobers): counts toward the current or first wave. </summary>
	public void CreditKill()
	{
		Kills++;
		if ( State == WaveState.Fighting && toSpawn > 0 ) toSpawn--;
		else if ( State != WaveState.Fighting ) credited++;
	}

	void StartWave()
	{
		Wave++;
		toSpawn = Math.Max( 0, WaveSize( Wave ) - credited );
		credited = 0;
		failedSpawns = 0;
		BossWave = BossEvery > 0 && Wave % BossEvery == 0;
		FloatRound = SuitMalfunctionEvery > 0 && Wave % SuitMalfunctionEvery == 0;
		bossPending = BossWave;
		RollKraken();
		State = WaveState.Fighting;
		timeSinceSpawn = SpawnInterval;
		TimeSinceWaveStarted = 0f;
		MalfunctionJustEnded = false;
		Sfx.Play2D( FloatRound ? "suit_alarm" : "wave_start" );
	}

	// ---- Dev tools ----

	public bool Spawn( EnemyKind kind )
	{
		if ( !Spawners.TryGetValue( kind, out var make ) || make is null ) return false;
		if ( !TryFindSpawnPosition( kind, out var position ) ) { noSpotLastTry = true; return false; }
		noSpotLastTry = false;
		var health = kind switch
		{
			EnemyKind.Bloober => BlooberBaseHealth + BlooberHealthPerWave * (Wave - 1),
			EnemyKind.Squilien => SquilienBaseHealth + SquilienHealthPerWave * (Wave - 1),
			EnemyKind.Crab or EnemyKind.HermitCrab => CrabBaseHealth + CrabHealthPerWave * (Wave - 1),
			EnemyKind.BagJelly => BagBaseHealth + BagHealthPerWave * (Wave - 1),
			EnemyKind.Puffer => PufferBaseHealth + PufferHealthPerWave * (Wave - 1),
			EnemyKind.Cleaner => CleanerBaseHealth + CleanerHealthPerWave * (Wave - 1),
			EnemyKind.Spider => SpiderBaseHealth + SpiderHealthPerWave * (Wave - 1),
			EnemyKind.RockyShark => SharkBaseHealth + SharkHealthPerWave * (Wave - 1),
			EnemyKind.Kraken => KrakenBaseHealth * KrakenScale,
			EnemyKind.Seahorse => SeahorseBaseHealth + SeahorseHealthPerWave * Wave,
			EnemyKind.Mermaid => MermaidBaseHealth + MermaidHealthPerWave * (Wave - 1),
			EnemyKind.FishSwarm => FishBaseHealth + FishHealthPerWave * (Wave - 1),
			EnemyKind.Angler => AnglerBaseHealth + AnglerHealthPerWave * (Wave - 1),
			EnemyKind.Stingray => StingrayBaseHealth + StingrayHealthPerWave * (Wave - 1),
			EnemyKind.Poseidon => PoseidonHealth,
			EnemyKind.Davey => PoolHealth( kind, DaveyHealth ),
			EnemyKind.KingRaymond => PoolHealth( kind, KingRaymondHealth ),
			EnemyKind.Lighthouse => PoolHealth( kind, LighthouseHealth ),
			EnemyKind.Diver => PoolHealth( kind, DiverHealth ),
			EnemyKind.Shrimp => ShrimpBaseHealth + ShrimpHealthPerWave * (Wave - 1),
			EnemyKind.Crew => CrewBaseHealth + CrewHealthPerWave * (Wave - 1),
			EnemyKind.Mantis => MantisBaseHealth + MantisHealthPerWave * (Wave - 1),
			EnemyKind.Charioteer => CharioteerBaseHealth + CharioteerHealthPerWave * (Wave - 1),
			EnemyKind.Philosopher => PhilosopherBaseHealth + PhilosopherHealthPerWave * (Wave - 1),
			EnemyKind.Turtle => TurtleBaseHealth + TurtleHealthPerWave * (Wave - 1),
			EnemyKind.Warden => WardenBaseHealth + WardenHealthPerWave * (Wave - 1),
			EnemyKind.Leviathan => PoolHealth( kind, LeviathanHealth ),
			EnemyKind.LanternMother => PoolHealth( kind, LanternHealth ),
			EnemyKind.Queen => QueenHealth,
			EnemyKind.Boss => BossHealthAt( Wave ),
			_ => 100f,
		};
		if ( IsBossKind( kind ) ) health *= BossPlayerScale( PlayerSurvivor.All.Count );
		var node = make( this, position, health );
		if ( node is null ) return false;
		alive.Add( node );
		return true;
	}

	/// <summary> Bosses get more health per player online (user's ask): 2 players 1.8x, 3 2.6x, 4 3.4x. </summary>
	public static float BossPlayerScale( int players ) => 1f + BossHealthPerExtraPlayer * Math.Max( 0, players - 1 );
	public const float BossHealthPerExtraPlayer = 0.8f;
	public static bool IsBossKind( EnemyKind kind ) => kind is EnemyKind.Boss or EnemyKind.Kraken or EnemyKind.Poseidon or EnemyKind.Davey
		or EnemyKind.KingRaymond or EnemyKind.Lighthouse or EnemyKind.Leviathan or EnemyKind.LanternMother or EnemyKind.Queen or EnemyKind.Diver;

	public Node3D SpawnAt( EnemyKind kind, Vector3 position, Vector3 faceToward )
	{
		forcedSpawn = position;
		var count = alive.Count;
		try { if ( !Spawn( kind ) ) return null; }
		finally { forcedSpawn = null; }
		var node = alive.Count > count ? alive[^1] : null;
		var look = (faceToward - position).Flat();
		if ( node is not null && look != Vector3.Zero ) node.GlobalBasis = Shapes.LookAt( look );
		return node;
	}

	/// <summary>
	/// A loot room's guard: spawned like the wave's own (health by the wave) where asked, but not one of the round's
	/// (the wave neither waits for it nor counts it).
	/// </summary>
	public Node3D SpawnGuard( EnemyKind kind, Vector3 position, Vector3 faceToward )
	{
		var node = SpawnAt( kind, position, faceToward );
		if ( node is not null ) alive.Remove( node );
		return node;
	}

	public void ClearEnemies()
	{
		foreach ( var node in alive.ToList() )
		{
			if ( !IsInstanceValid( node ) ) continue;
			var health = node.GetNodeOrNull<Health>( "Health" );
			if ( health is not null ) health.OnDamage( new DamageInfo { Damage = 1_000_000f } );
			else node.QueueFree();
		}
	}

	public void SkipWave()
	{
		toSpawn = 0;
		bossPending = false;
		krakenPending = false;
		ClearEnemies();
	}

	/// <summary>
	/// Dev menu: straight to an area (the Abyss or Atlantis) from wherever the run is, as if the teleporters had been
	/// taken: the wave is cleared, the areas before it are passed through, and its first wave starts there.
	/// </summary>
	public void DevGoToArea( PlayerController controller, int area )
	{
		if ( OpenWorld || SeaTerrain.Area >= area || !SeaTerrain.Active || GetTree().CurrentScene is not Node3D level ) return;
		SkipWave();
		if ( Teleporter.Current is { } pad && IsInstanceValid( pad ) ) { pad.GetParent()?.RemoveChild( pad ); pad.QueueFree(); }
		Wave = area == SeaTerrain.Globe ? ThirdTeleportAfterWave : SecondTeleportAfterWave;
		State = WaveState.Intermission;
		WaitingForTeleport = false;
		while ( SeaTerrain.Area < area ) Areas.Next( level, controller );
	}

	public void JumpToWave( int wave )
	{
		if ( OpenWorld ) return;
		SkipWave();
		Wave = Math.Max( 0, wave - 1 );
		State = WaveState.Intermission;
		nextWaveAt = 0.1f;
	}

	/// <summary>
	/// A new game after a game over: the level is built afresh, back on the dock, in every area. (Area 1 used to be reset
	/// in place, and things were missed: pickups still lying about were taken in the new run, station prices and
	/// purchase counts carried over.)
	/// </summary>
	public void Restart()
	{
		if ( State != WaveState.GameOver || restarting ) return;
		restarting = true;
		Net.Instance?.SendReload();   // online: everyone starts the new run together
		GameSettings.Save();
		GetTree().ReloadCurrentScene();
	}

	bool restarting;

	/// <summary> The last enemy of a wave loses its nerve for a moment (once a wave), then comes back fighting. </summary>
	public const float LastPanicTime = 2.5f;
	int panickedWave = -1;
	public static int LastPanics;
	void LastOnePanics()
	{
		if ( State != WaveState.Fighting || toSpawn > 0 || alive.Count != 1 || panickedWave == Wave || BossWave ) return;
		if ( alive[0] is not Creature last || !last.CanScare || TimeSinceWaveStarted < 8f ) return;
		panickedWave = Wave;
		last.Scare( LastPanicTime );
		LastPanics++;
	}

	/// <summary> Online, a joiner: the host's wave state. The banners and sounds follow its changes. </summary>
	public void ApplyNet( int wave, WaveState state, float nextIn, int remaining, int kills, bool boss, bool floatRound, bool waitingTeleport, bool kraken, int bossKind = -1 )
	{
		if ( bossKind >= 0 ) netBoss = (EnemyKind)bossKind;
		if ( state != State )
		{
			if ( state == WaveState.Fighting ) { TimeSinceWaveStarted = 0f; MalfunctionJustEnded = false; Sfx.Play2D( floatRound ? "suit_alarm" : "wave_start" ); }
			else if ( state == WaveState.Intermission && State == WaveState.Fighting ) { TimeSinceWaveCleared = 0f; MalfunctionJustEnded = FloatRound; Sfx.Play2D( FloatRound ? "suit_restore" : "wave_cleared" ); }
		}
		Wave = wave;
		State = state;
		nextWaveAt = nextIn;
		SecondsUntilNextWave = nextIn;
		ZombiesRemaining = remaining;
		Kills = kills;
		BossWave = boss;
		FloatRound = floatRound;
		WaitingForTeleport = waitingTeleport;
		KrakenWave = kraken;
	}

	/// <summary> Where the Nth survivor comes back: around the director's spot, 90 units apart. </summary>
	Vector3 RespawnPosition( int index ) => RespawnBase() + new Vector3( (index % 4) * 90f, 0f, (index / 4) * 90f ) * U.In;

	/// <summary> Where this area's respawns gather (the rebuild station stands beside it). </summary>
	public Vector3 RespawnBase() =>
		SeaTerrain.Area == SeaTerrain.Globe ? Atlantis.Arrival : SeaTerrain.Area == SeaTerrain.Caves ? Abyss.Arrival : GlobalPosition;   // the map's middle is the temple there

	/// <summary> Where the teleporter out of this area zaps in: by the dive's landing spot, or on the wreck site's old basin. </summary>
	Vector3 TeleporterNear()
	{
		if ( SeaTerrain.Area == SeaTerrain.Wreck && AbyssKeys.OnShip ) return ShipKeys.HoldCentre;
		if ( SeaTerrain.Area == SeaTerrain.Wreck ) return AreaTwo.TeleporterNear with { Y = SeaTerrain.HeightAt( AreaTwo.TeleporterNear ) };
		if ( SeaTerrain.Area == SeaTerrain.Caves ) return AbyssStatue.HoleAt;
		return DockHouse.Current?.BoardTip is { } tip ? tip with { Y = SeaTerrain.HeightAt( tip ) } : Vector3.Zero;
	}

	int AnglersAlive()
	{
		var n = 0;
		foreach ( var e in alive )
			if ( e is Angler a && IsInstanceValid( a ) && !a.IsDead ) n++;
		return n;
	}

	int ShrimpAlive()
	{
		var n = 0;
		foreach ( var e in alive )
			if ( e is PistolShrimp s && IsInstanceValid( s ) && !s.IsDead ) n++;
		return n;
	}

	int AliveOf<T>() where T : Creature
	{
		var n = 0;
		foreach ( var e in alive )
			if ( e is T c && IsInstanceValid( c ) && !c.IsDead ) n++;
		return n;
	}

	int MantisAlive()
	{
		var n = 0;
		foreach ( var e in alive )
			if ( e is MantisShrimp m && IsInstanceValid( m ) && !m.IsDead ) n++;
		return n;
	}

	int WardensAlive()
	{
		var n = 0;
		foreach ( var e in alive )
			if ( e is CaveWarden w && IsInstanceValid( w ) && !w.IsDead ) n++;
		return n;
	}

	int StingraysAlive()
	{
		var n = 0;
		foreach ( var e in alive )
			if ( e is Stingray r and not KingRaymond && IsInstanceValid( r ) && !r.IsDead ) n++;
		return n;
	}

	int PuffersAlive()
	{
		var n = 0;
		foreach ( var e in alive )
			if ( e is PufferBomber p && IsInstanceValid( p ) && !p.IsDead ) n++;
		return n;
	}

	int CleanersAlive()
	{
		var n = 0;
		foreach ( var e in alive )
			if ( e is CleanerWrasse w && IsInstanceValid( w ) && !w.IsDead ) n++;
		return n;
	}

	int FishAlive()
	{
		var n = 0;
		foreach ( var e in alive )
			if ( e is FishSwarm f && IsInstanceValid( f ) && !f.IsDead ) n++;
		return n;
	}

	/// <summary> Tests: one pick from the wave's mix, spawned now. </summary>
	public bool SpawnOneForTest() => TrySpawnEnemy();

	bool TrySpawnEnemy()
	{
		var roll = Rng.Float();
		var has = ( EnemyKind k ) => Spawners.TryGetValue( k, out var f ) && f is not null;
		// The ship as the whole stage (issue #77): most of what comes out is its drowned crew.
		if ( SpawnCrew && SeaTerrain.Area == SeaTerrain.Wreck && AreaTwo.ShipLevel && has( EnemyKind.Crew ) && !FloatRound )
		{
			if ( roll < CrewChance ) return Spawn( EnemyKind.Crew );
			roll = (roll - CrewChance) / (1f - CrewChance);
		}
		// Atlantis: a share of every wave are mermaids, the rest the usual mix.
		if ( SpawnMermaids && SeaTerrain.Area == SeaTerrain.Globe && has( EnemyKind.Mermaid ) )
		{
			if ( roll < MermaidChance ) return Spawn( EnemyKind.Mermaid );
			roll = (roll - MermaidChance) / (1f - MermaidChance);
		}
		// Atlantis's own mobs: the Charioteer, the Philosopher Squid, the Olympian Turtle.
		if ( SpawnAtlanteans && SeaTerrain.Area == SeaTerrain.Globe )
		{
			if ( has( EnemyKind.Charioteer ) && AliveOf<Charioteer>() < MaxCharioteer )
			{
				if ( roll < CharioteerChance ) return Spawn( EnemyKind.Charioteer );
				roll = (roll - CharioteerChance) / (1f - CharioteerChance);
			}
			if ( has( EnemyKind.Philosopher ) && AliveOf<PhilosopherSquid>() < MaxPhilosopher )
			{
				if ( roll < PhilosopherChance ) return Spawn( EnemyKind.Philosopher );
				roll = (roll - PhilosopherChance) / (1f - PhilosopherChance);
			}
			if ( has( EnemyKind.Turtle ) && AliveOf<OlympianTurtle>() < MaxTurtle )
			{
				if ( roll < TurtleChance ) return Spawn( EnemyKind.Turtle );
				roll = (roll - TurtleChance) / (1f - TurtleChance);
			}
		}
		// The wreck site and Atlantis: a share are deep sea anglers.
		// At most MaxAnglers alive at once: past that, the roll goes to the usual mix.
		if ( SpawnAnglers && SeaTerrain.Area >= SeaTerrain.Caves && has( EnemyKind.Angler ) && AnglersAlive() < MaxAnglers )
		{
			if ( roll < AnglerChance ) return Spawn( EnemyKind.Angler );
			roll = (roll - AnglerChance) / (1f - AnglerChance);
		}
		// Sting rays: waves StingrayFromWave to StingrayToWave, at most MaxStingrays alive.
		if ( SpawnStingrays && Wave >= StingrayFromWave && Wave <= StingrayToWave && has( EnemyKind.Stingray ) && StingraysAlive() < MaxStingrays )
		{
			if ( roll < StingrayChance ) return Spawn( EnemyKind.Stingray );
			roll = (roll - StingrayChance) / (1f - StingrayChance);
		}
		// Pistol shrimps: waves ShrimpFromWave to ShrimpToWave, at most MaxShrimp alive.
		if ( SpawnShrimp && Wave >= ShrimpFromWave && Wave <= ShrimpToWave && has( EnemyKind.Shrimp ) && ShrimpAlive() < MaxShrimp )
		{
			if ( roll < ShrimpChance ) return Spawn( EnemyKind.Shrimp );
			roll = (roll - ShrimpChance) / (1f - ShrimpChance);
		}
		// The Glass Knuckle: from wave MantisFromWave on, at most MaxMantis alive.
		if ( SpawnMantis && Wave >= MantisFromWave && has( EnemyKind.Mantis ) && MantisAlive() < MaxMantis )
		{
			if ( roll < MantisChance ) return Spawn( EnemyKind.Mantis );
			roll = (roll - MantisChance) / (1f - MantisChance);
		}
		// Cave Wardens: the Abyss only, at most MaxWardens alive.
		if ( SpawnWardens && SeaTerrain.Area == SeaTerrain.Caves && has( EnemyKind.Warden ) && WardensAlive() < MaxWardens )
		{
			if ( roll < WardenChance ) return Spawn( EnemyKind.Warden );
			roll = (roll - WardenChance) / (1f - WardenChance);
		}
		// Fish swarms: a share of every wave from FishFromWave, at most MaxFish alive.
		if ( SpawnFish && Wave >= FishFromWave && has( EnemyKind.FishSwarm ) && FishAlive() < MaxFish )
		{
			if ( roll < FishChance ) return Spawn( EnemyKind.FishSwarm );
			roll = (roll - FishChance) / (1f - FishChance);
		}
		// Bag jellies: the shore and the wreck, from BagFromWave, at most MaxBags alive.
		if ( SpawnBags && SeaTerrain.Area <= SeaTerrain.Wreck && Wave >= BagFromWave && has( EnemyKind.BagJelly ) && AliveOf<BagJelly>() < MaxBags )
		{
			if ( roll < BagChance ) return Spawn( EnemyKind.BagJelly );
			roll = (roll - BagChance) / (1f - BagChance);
		}
		// Puffer bombers: a share of every wave from PufferFromWave, at most MaxPuffers alive.
		if ( SpawnPuffers && Wave >= PufferFromWave && has( EnemyKind.Puffer ) && PuffersAlive() < MaxPuffers )
		{
			if ( roll < PufferChance ) return Spawn( EnemyKind.Puffer );
			roll = (roll - PufferChance) / (1f - PufferChance);
		}
		// Cleaner wrasses: a share of every wave from CleanerFromWave, at most MaxCleaners alive.
		if ( SpawnCleaners && Wave >= CleanerFromWave && has( EnemyKind.Cleaner ) && CleanersAlive() < MaxCleaners )
		{
			if ( roll < CleanerChance ) return Spawn( EnemyKind.Cleaner );
			roll = (roll - CleanerChance) / (1f - CleanerChance);
		}
		var squilien = SpawnSquiliens && has( EnemyKind.Squilien ) && Wave >= SquilienFromWave ? SquilienChance : 0f;
		var bloober = SpawnBloobers && has( EnemyKind.Bloober ) && Wave >= BlooberFromWave ? BlooberChance : 0f;
		var shark = SpawnSharks && has( EnemyKind.RockyShark ) && Wave >= SharkFromWave ? SharkChance : 0f;
		if ( FloatRound )
		{
			var total = MathF.Max( 0.01f, squilien + bloober + shark );
			if ( squilien + bloober + shark <= 0.01f ) return false;
			squilien /= total;
			bloober /= total;
			shark /= total;
		}
		var crab = SpawnCrabs && has( EnemyKind.Crab ) && Wave >= CrabFromWave && !FloatRound ? CrabChance : 0f;
		var spider = SpawnSpiders && has( EnemyKind.Spider ) && Wave >= SpiderFromWave && !FloatRound ? SpiderChance : 0f;
		if ( !SpawnZombies || !has( EnemyKind.Zombie ) )
		{
			if ( squilien + bloober + shark + crab + spider <= 0.01f )
			{
				squilien = SpawnSquiliens && has( EnemyKind.Squilien ) ? 1f : 0f;
				bloober = SpawnBloobers && has( EnemyKind.Bloober ) ? 1f : 0f;
				shark = SpawnSharks && has( EnemyKind.RockyShark ) ? 1f : 0f;
				crab = SpawnCrabs && has( EnemyKind.Crab ) && !FloatRound ? 1f : 0f;
				spider = SpawnSpiders && has( EnemyKind.Spider ) && !FloatRound ? 1f : 0f;
			}
			var sum = squilien + bloober + shark + crab + spider;
			if ( sum <= 0.01f ) return false;
			squilien /= sum; bloober /= sum; shark /= sum; crab /= sum; spider /= sum;
		}
		if ( roll < squilien ) return Spawn( EnemyKind.Squilien );
		if ( roll < squilien + bloober ) return Spawn( EnemyKind.Bloober );
		if ( roll < squilien + bloober + shark ) return Spawn( EnemyKind.RockyShark );
		if ( roll < squilien + bloober + shark + crab )
			return Spawn( SpawnHermits && Wave >= HermitFromWave && has( EnemyKind.HermitCrab ) && Rng.Float() < HermitShare ? EnemyKind.HermitCrab : EnemyKind.Crab );
		if ( roll < squilien + bloober + shark + crab + spider ) return Spawn( EnemyKind.Spider );
		return SpawnZombies && Spawn( EnemyKind.Zombie );
	}

	bool TryFindSpawnPosition( EnemyKind kind, out Vector3 position )
	{
		if ( forcedSpawn is { } forced ) { position = forced; return true; }
		var player = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		var center = player?.RealPosition ?? GlobalPosition;

		// The ship as the whole stage (issue #77): everything comes out inside. The big ones (bosses) in the dining
		// saloon, the biggest room; the rest in the rooms nearest the players, swimmers a little off the floor.
		if ( SeaTerrain.Area == SeaTerrain.Wreck && AreaTwo.ShipLevel && ShipWreck.Placed )
		{
			if ( kind == EnemyKind.Diver ) { position = ShipWreck.ArenaSpot; return true; }
			if ( ShipBigKinds.Contains( kind ) && ShipWreck.SpawnSpot( this, "dining" ) is { } big ) { position = big; ShipSpawned++; return true; }
			var inside = ShipWreck.SpawnSpots( this, ShipSpawnAway )
				.OrderBy( s => PlayerSurvivor.All.Where( p => p.IsAlive ).Select( p => p.RealPosition.DistanceTo( s ) ).DefaultIfEmpty( 0f ).Min() )
				.Take( ShipSpawnNearest ).ToList();
			if ( inside.Count == 0 ) inside = ShipWreck.SpawnSpots( this, 0f );
			if ( inside.Count > 0 )
			{
				position = inside[Rng.Int( 0, inside.Count - 1 )] + (ShipWalkers.Contains( kind ) ? Vector3.Zero : Vector3.Up * 1.5f);
				ShipSpawned++;
				return true;
			}
			// No room on the navmesh yet (the ship's navmesh still baking): wait, never fall back to the sea outside.
			position = default;
			return false;
		}
		// The wreck site: a share of the walkers come out inside the ship, more while someone is in it (issue #74).
		if ( ShipSpawns && SeaTerrain.Area == SeaTerrain.Wreck && ShipWreck.Placed && ShipWalkers.Contains( kind ) )
		{
			var anyoneIn = PlayerSurvivor.All.Any( p => p.IsAlive && ShipWreck.Inside( p.RealPosition ) );
			if ( Rng.Float() < (anyoneIn ? ShipSpawnInsideChance : ShipSpawnChance) )
			{
				// The rooms nearest the players (past `ShipSpawnAway`): the ship is long, and a far room is minutes away on foot.
				var spots = ShipWreck.SpawnSpots( this, ShipSpawnAway )
					.OrderBy( s => PlayerSurvivor.All.Where( p => p.IsAlive ).Select( p => p.RealPosition.DistanceTo( s ) ).DefaultIfEmpty( 0f ).Min() )
					.Take( ShipSpawnNearest ).ToList();
				if ( spots.Count > 0 ) { position = spots[Rng.Int( 0, spots.Count - 1 )]; ShipSpawned++; return true; }
			}
		}

		// Hand-placed spawn points first (nodes in the "spawn_point" group), away from the player.
		var points = GetTree().GetNodesInGroup( "spawn_point" ).OfType<Node3D>()
			.Where( p => p.GlobalPosition.DistanceTo( center ) / U.In >= MinSpawnDistance && (!OpenWorld || p.GlobalPosition.DistanceTo( center ) / U.In <= MaxSpawnDistance) )
			.ToList();
		if ( points.Count > 0 ) { position = points[Rng.Int( 0, points.Count - 1 )].GlobalPosition; return true; }

		// Otherwise a spot on the ground in a ring around the player.
		for ( var i = 0; i < 12; i++ )
		{
			var angle = Rng.Float( 0f, MathF.Tau );
			var distance = Rng.Float( MinSpawnDistance, MaxSpawnDistance ) * U.In;
			var at = center + new Vector3( MathF.Cos( angle ), 0f, MathF.Sin( angle ) ) * distance;
			var down = Trace.Ray( this, at + Vector3.Up * 600f * U.In, at + Vector3.Down * 1200f * U.In, Layers.World );
			// Not on the wreck for walkers: its roofs and outer decks are cut off from the navmesh (they would stand there,
			// every path search failing); walkers come out in its rooms instead (above).
			if ( down.Hit && ShipWalkers.Contains( kind ) && ShipWreck.Root is { } ship && GodotObject.IsInstanceValid( ship ) && down.Node is { } hit && ship.IsAncestorOf( hit ) ) continue;
			if ( down.Hit && down.Normal.Y > 0.6f ) { position = down.HitPosition; return true; }
		}
		position = default;
		return false;
	}
}
