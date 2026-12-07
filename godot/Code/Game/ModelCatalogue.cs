using Godot;

/// <summary>
/// Every model in the game for the model viewer (dev menu) and the --modelboard capture: where it appears, how to put
/// one on the stage (variants), and its moves (forced attacks). Robots are listed here but shown by the viewer itself
/// (they are the player's own rig).
/// </summary>
public static class ModelCatalogue
{
	public enum Group { Enemy, Boss, Robot, Scenery, Prop }

	/// <summary> Where models are put: a clear lane of sand in front of the player. </summary>
	public sealed class Stage
	{
		public Node3D Level;
		public PlayerController Player;
		public Vector3 Spot, Ahead, Right;
		public Vector3 Floor( float ahead, float side = 0f ) => Nav.Closest( Player, Spot + Ahead * ahead + Right * side );
	}

	public sealed record Move( string Id, string Label, Action<Node3D, Stage> Go, float Seconds = 4f );

	/// <summary> One way to show the model. `Owned` is false for props that belong to the level (shown, never freed). </summary>
	public sealed record Variant( string Id, string Label, Func<Stage, Node3D> Spawn, bool Owned = true );

	public sealed record Entry( string Id, string Name, Group Group, string Where, string About, Variant[] Variants, Move[] Moves )
	{
		/// <summary> Only works in this area (the Abyss bosses need its hub and roof). -1: anywhere. </summary>
		public int Area { get; init; } = -1;
		/// <summary> The robot this entry shows (robots only). </summary>
		public RobotClass Robot { get; init; }
		/// <summary> The camera keeps at least this far out (big bosses). </summary>
		public float MinDistance { get; init; } = 1.1f;
	}

	static Node3D Kind( Stage s, WaveDirector.EnemyKind kind, float ahead, float up, float health = 5000f )
	{
		var n = WaveDirector.Current?.SpawnAt( kind, s.Floor( ahead ) + Vector3.Up * up, s.Spot );
		if ( n?.GetNodeOrNull<Health>( "Health" ) is { } h && !WaveDirector.IsBossKind( kind ) ) { h.MaxHealth = MathF.Max( h.MaxHealth, health ); h.Current = h.MaxHealth; }
		return n;
	}

	static Variant One( WaveDirector.EnemyKind kind, float ahead = 7f, float up = 0.4f ) => new( "normal", "Normal", s => Kind( s, kind, ahead, up ) );

	static Move M<T>( string id, string label, Action<T> go, float seconds = 4f ) where T : class => new( id, label, ( n, _ ) => { if ( n is T t ) go( t ); }, seconds );

	static Entry Mob( string id, string name, string where, string about, WaveDirector.EnemyKind kind, float ahead = 7f, float up = 0.4f, params Move[] moves ) =>
		new( id, name, Group.Enemy, where, about, new[] { One( kind, ahead, up ) }, moves );

	static Entry Boss( string id, string name, string where, string about, WaveDirector.EnemyKind kind, float ahead, float up, float minDistance, params Move[] moves ) =>
		new( id, name, Group.Boss, where, about, new[] { new Variant( "normal", "Normal", s => Kind( s, kind, ahead, up ) ) }, moves ) { MinDistance = minDistance };

	static string Title( string s ) => char.ToUpperInvariant( s[0] ) + s[1..];
	static string Slug( string s ) => s.ToLowerInvariant().Replace( ' ', '_' ).Replace( "!", "" );

	static Entry[] all;
	public static Entry[] All => all ??= Build();
	public static Entry Find( string id ) => All.FirstOrDefault( e => e.Id == id );

	static Entry[] Build()
	{
		var list = new List<Entry>
		{
			Mob( "crab", "Junk Crab", "Every area, from wave 1", "Scrap-armoured crab with eyes on ant antennas.", WaveDirector.EnemyKind.Crab ),
			new( "hermit", "Hermit crab", Group.Enemy, "From wave 2; loot room guards", "A junk crab in one of eight shells built in code. Shells knock off piece by piece.",
				Enum.GetValues<HermitCrab.ShellKind>().Select( shell => new Variant( shell.ToString().ToLowerInvariant(), Words( shell.ToString() ), s =>
				{
					var h = HermitCrab.Spawn( s.Level, s.Floor( 6f ) + Vector3.Up * 0.3f, 5000f );
					h.Shell = shell;
					return h;
				} ) ).ToArray(),
				new[] { M<HermitCrab>( "shell_off", "Shell shot apart", h => { for ( var i = 0; i < 4; i++ ) h.ReceiveShot( 1, 400f, -h.GlobalBasis.Z, h.GlobalPosition + Vector3.Up * 0.5f, h.GlobalPosition + h.GlobalBasis.Z * 3f, null, false ); }, 3.5f ) } ),
			Mob( "spider", "Sea Spider", "Wave enemy; also the ally spider", "Long-legged spider that stabs and harpoons.", WaveDirector.EnemyKind.Spider ),
			Mob( "bloober", "Six-pack eels", "Shore on, from wave 1", "Six small spotted eels stuck through a six-pack ring. Shoot the ring and they swarm.", WaveDirector.EnemyKind.Bloober, up: 1.2f ),
			Mob( "squilien", "Squilien", "Shore on", "Jellyfish swimmer that spits ink.", WaveDirector.EnemyKind.Squilien, up: 1.5f ),
			Mob( "rockyshark", "Rocky Shark", "From wave 2", "Stone-plated serpent with green radiation holes.", WaveDirector.EnemyKind.RockyShark, 10f, 1.2f ),
			new( "fish", "Fish swarm", Group.Enemy, "From wave 2", "40 to 60 fish circling the robot. Three looks: plain, undead, alien.",
				Enum.GetValues<FishLooks.Kind>().Select( theme => new Variant( theme.ToString().ToLowerInvariant(), theme.ToString(), s =>
					FishSwarm.SpawnHunter( s.Level, s.Spot + s.Ahead * 8f + Vector3.Up * 1.5f, FishLooks.Colours[(int)theme % FishLooks.Colours.Length], 50, 5000f, theme ) ) ).ToArray(),
				Array.Empty<Move>() ),
			Mob( "puffer", "Puffer bomber", "From wave 3", "Spotted pufferfish that swells, lights a fuse and bursts into spines.", WaveDirector.EnemyKind.Puffer, 11f, 1.2f,
				M<PufferBomber>( "fuse", "Light the fuse", p => p.ForceFuse(), 3f ) ),
			Mob( "bagjelly", "Bag jelly", "Shore and wreck, from wave 2", "A plastic bag drifting like a jellyfish: wraps your head, fills with gas and floats you up until it is popped.", WaveDirector.EnemyKind.BagJelly, 6f, 1.6f,
				M<BagJelly>( "wrap", "Wrap the player's head", b => { if ( PlayerSurvivor.Local is { } p ) b.ForceWrap( p ); }, 4f ) ),
			Mob( "cleaner", "Cleaner wrasse", "From wave 6", "Healer fish: links to a patient with a beam and a teal ward.", WaveDirector.EnemyKind.Cleaner, 7f, 1.2f,
				new Move( "heal", "Heal a crab (brings one)", ( _, s ) => Kind( s, WaveDirector.EnemyKind.Crab, 9f, 0.4f ), 5f ) ),
			Mob( "seahorse", "Seahorse", "Poseidon's summons (Atlantis)", "Small mosaic seahorse.", WaveDirector.EnemyKind.Seahorse, up: 1.5f ),
			Mob( "stingray", "Oil slick sting ray", "Waves 15 to 30", "Oily black disc that leaves a slick, flicks fire off its flint tail and nose dives.", WaveDirector.EnemyKind.Stingray, 10f, 1f,
				M<Stingray>( "flick", "Flint Flick", r => r.ForceFlick(), 3f ), M<Stingray>( "dive", "Nose dive", r => r.ForceDive(), 5f ) ),
			Mob( "shrimp", "Pistol shrimp", "Waves 11 to 30", "Trash-evolved snapping shrimp: one huge claw grown round a battery; snaps bubbles, flashes, overheats.", WaveDirector.EnemyKind.Shrimp, 9f, 0.4f,
				M<PistolShrimp>( "draw", "Snap Shot", p => p.Force( PistolShrimp.Act.Draw ), 3f ), M<PistolShrimp>( "fan", "Rapid Snaps", p => p.Force( PistolShrimp.Act.Fan ), 3f ),
				M<PistolShrimp>( "flash", "Flash Bubble", p => p.Force( PistolShrimp.Act.Charge ), 3.5f ), M<PistolShrimp>( "overheat", "Overheat", p => p.Force( PistolShrimp.Act.Overheat ), 3.5f ),
				M<PistolShrimp>( "blast", "Snap Blast", p => p.Force( PistolShrimp.Act.Blast ), 2.5f ) ),
			Mob( "crew", "Drowned crew", "The ship stage (waves 11 to 20)", "Skeletons of the liner's crew: deckhand, cook, steward, stoker, officer, bandleader. Shot anywhere but the skull they fall into a heap and get back up once.", WaveDirector.EnemyKind.Crew, 6f, 0.9f,
				M<DrownedCrew>( "swipe", "Swipe", c => c.Force( DrownedCrew.Act.Swipe ), 2f ), M<DrownedCrew>( "throw", "Throw", c => c.Force( DrownedCrew.Act.Throw ), 2f ),
				M<DrownedCrew>( "collapse", "Fall to bones and get up", c => c.Force( DrownedCrew.Act.Collapsed ), 7.5f ) ),
			Mob( "mantis", "Glass Knuckle", "From wave 11", "Trash-evolved peacock mantis shrimp: sea glass knuckles, eyes that lock on, punches that hit twice.", WaveDirector.EnemyKind.Mantis, 7f, 0.4f,
				M<MantisShrimp>( "combo", "One-two", m => m.Force( MantisShrimp.Act.Combo ), 2.5f ), M<MantisShrimp>( "haymaker", "Haymaker", m => m.Force( MantisShrimp.Act.Haymaker ), 3f ),
				M<MantisShrimp>( "guard", "Tail Coil", m => m.Force( MantisShrimp.Act.Guard ), 3f ), M<MantisShrimp>( "taunt", "Meral Spread", m => m.Force( MantisShrimp.Act.Taunt ), 3f ),
				M<MantisShrimp>( "burrow", "Dig In", m => m.Force( MantisShrimp.Act.Burrowed ), 3.5f ) ),
			Mob( "angler", "Deep sea angler", "Abyss and Atlantis (wave 21 on)", "Underbite of needle teeth and a green lantern on a stalk.", WaveDirector.EnemyKind.Angler, 9f, 1.4f,
				M<Angler>( "swing", "Lantern swing", a => a.ForceSwing(), 2.5f ), M<Angler>( "chomp", "Chomp", a => a.ForceChomp(), 2.5f ), M<Angler>( "hook", "Hook and reel", a => a.ForceHook(), 4f ) ),
			new( "warden", "Cave Warden", Group.Enemy, "Abyss waves (21 to 30)", "The old Blind Warden boss shrunk to a mob, with glowing alien eyes.", new[] { One( WaveDirector.EnemyKind.Warden, 11f ) },
				new[]
				{
					new Move( "charge", "Charge", ( n, s ) => (n as CaveWarden)?.Force( CaveWarden.Act.Charge, s.Player.GlobalPosition ), 3.5f ),
					new Move( "clap", "Shock clap", ( n, s ) => (n as CaveWarden)?.Force( CaveWarden.Act.Clap, s.Player.GlobalPosition ), 3f ),
					new Move( "flick", "Rubble flick", ( n, s ) => (n as CaveWarden)?.Force( CaveWarden.Act.Flick, s.Player.GlobalPosition ), 3f ),
					new Move( "shellup", "Shell Up", ( n, s ) => (n as CaveWarden)?.Force( CaveWarden.Act.ShellUp, s.Player.GlobalPosition ), 3f ),
				} ),
			new( "mermaid", "Mermaids", Group.Enemy, "Atlantis (31 to 40); the Queen's guard", "Shell-masked mer-folk: trident and hex shield, or archer.",
				new (string Id, string Label, bool Male, bool Archer)[] { ("trident", "Trident and shield", false, false), ("archer", "Archer", false, true), ("merman", "Merman", true, false) }
					.Select( k => new Variant( k.Id, k.Label, s => Mermaid.Spawn( s.Level, s.Floor( 9f ) + Vector3.Up * 1.3f, 5000f, k.Male, k.Archer ) ) ).ToArray(),
				Array.Empty<Move>() ),
			Mob( "charioteer", "The Charioteer", "Atlantis (31 to 40)", "Red crab in a gold Greek helmet, chariot pulled by two seahorses.", WaveDirector.EnemyKind.Charioteer, 12f, 0.4f,
				M<Charioteer>( "charge", "Chariot Charge", c => c.Force( Charioteer.Act.LineUp ), 4.5f ), M<Charioteer>( "whip", "Whip Crack", c => c.Force( Charioteer.Act.Whip ), 3f ),
				M<Charioteer>( "victory", "Victory Lap", c => c.Force( Charioteer.Act.Victory ), 3f ) ),
			Mob( "philosopher", "The Philosopher Squid", "Atlantis (31 to 40)", "Purple squid in a toga, laurel and spectacles, with a scroll.", WaveDirector.EnemyKind.Philosopher, 12f, 3.5f,
				M<PhilosopherSquid>( "question", "The Question", p => p.Force( PhilosopherSquid.Act.Question ), 3f ), M<PhilosopherSquid>( "scrolls", "Scroll Volley", p => p.Force( PhilosopherSquid.Act.Scrolls ), 3f ),
				M<PhilosopherSquid>( "eureka", "Eureka!", p => p.Force( PhilosopherSquid.Act.Eureka ), 3f ) ),
			Mob( "turtle", "The Olympian Turtle", "Atlantis (31 to 40)", "Turtle athlete: laurel, gold medal, torch, throws its own shell.", WaveDirector.EnemyKind.Turtle, 10f, 0.4f,
				M<OlympianTurtle>( "discus", "Discus Throw", t => t.Force( OlympianTurtle.Act.Discus ), 4f ), M<OlympianTurtle>( "torch", "Torch Run", t => t.Force( OlympianTurtle.Act.Torch ), 3.5f ),
				M<OlympianTurtle>( "shotput", "Shot Put", t => t.Force( OlympianTurtle.Act.ShotPut ), 4f ) ),
			new( "eels", "Garden eels", Group.Scenery, "Wreck site on, beds in the sand", "Spotted eels that dig out and nip when you come close.",
				new[] { new Variant( "bed", "A bed of three", s => { var at = s.Floor( 2.5f ); EelBed.Make( s.Level, at, 3 ); return GardenEel.All.OrderBy( e => e.GlobalPosition.DistanceTo( at ) ).FirstOrDefault(); } ) },
				Array.Empty<Move>() ),
			new( "mimic", "Mimic octopus", Group.Scenery, "Rare: hides as a sea mine, glow bulb or Abyss chest", "Gives itself away, crawls in and grabs with an arm.",
				new[] { MimicOctopus.Disguise.Mine, MimicOctopus.Disguise.Bulb, MimicOctopus.Disguise.Chest }.Select( look => new Variant( look.ToString().ToLowerInvariant(), $"As a {Words( look.ToString() ).ToLowerInvariant()}", s =>
					(Node3D)MimicOctopus.Disguised( s.Level, s.Floor( 7f ), look, look == MimicOctopus.Disguise.Mine ? 2f : 1.4f ) ) ).ToArray(),
				new[] { M<MimicOctopus>( "reveal", "Give itself away", m => m.ForceReveal(), 5f ) } ),

			Boss( "mc51", "Morris the Magnificent", "Wave 5, shore", "Mosaic seahorse in a top hat. Beam, charge, homing missiles.", WaveDirector.EnemyKind.Boss, 16f, 2.5f, 1.1f,
				M<MC61>( "charge", "Charge", b => b.ForceState( MC61.Mode.Charge ) ), M<MC61>( "beam", "Beam", b => b.ForceState( MC61.Mode.Beam ) ),
				M<MC61>( "missiles", "Spin and missiles", b => b.ForceState( MC61.Mode.Cards ), 5f ), M<MC61>( "dance", "Dance", b => b.ForceState( MC61.Mode.Dance ) ) ),
			Boss( "lighthouse", "The Lighthouse Hermit", "Wave 10, shore", "Giant hermit crab wearing a lighthouse. The tower breaks first.", WaveDirector.EnemyKind.Lighthouse, 16f, 0.4f, 1.1f,
				LighthouseHermit.Attacks.Select( a => M<LighthouseHermit>( a, Title( a ), h => h.Force( a ), 4.5f ) )
					.Append( M<LighthouseHermit>( "tower", "Tower blown", h => h.BreakTower(), 4f ) ).ToArray() ),
			Boss( "diver", "The Deep Diver", "Wave 20, wreck site", "Giant brass diving suit, one porthole, a specimen net and jars.", WaveDirector.EnemyKind.Diver, 30f, 0f, 9f,
				DeepDiver.Attacks.Select( a => M<DeepDiver>( a, Title( a ), g => g.Force( a ), 5f ) )
					.Append( M<DeepDiver>( "hoses", "Hoses cut", g => g.CutBoth(), 4f ) )
					.Append( M<DeepDiver>( "phase2", "Break: tank splits", g => g.SkipToPhase( 2 ), 7f ) )
					.Append( M<DeepDiver>( "phase3", "Break: weights off", g => g.SkipToPhase( 3 ), 7f ) ).ToArray() ),
			Boss( "kingray", "King R. Rockefeller IV", "Wave 15, wreck site", "Oil slick sting ray at three times size with a jewelled crown dripping oil.", WaveDirector.EnemyKind.KingRaymond, 18f, 2f, 1.1f,
				Stingray.KingAttacks.Select( a => M<KingRaymond>( Slug( a ), a, k => k.ForceAttack( a ), 5f ) ).ToArray() ),
			Boss( "davey", "Davey", "Out of runs for now", "Alien ghost pirate with a bicorne, cutlass and hook.", WaveDirector.EnemyKind.Davey, 12f, 2f, 1.1f,
				new[] { "vanish", "cannons", "sink" }.Select( a => M<DaveyJones>( a, Title( a ), d => d.ForceAttack( a ), 5f ) ).ToArray() ),
			Boss( "kraken", "The Kraken", "Event boss from wave 7 (not in the caves)", "Glass-domed brain, mud-crack skin, slams and ink.", WaveDirector.EnemyKind.Kraken, 22f, 0f, 20f,
				M<Kraken>( "slam", "Tentacle slam", k => k.ForceSlam(), 5.5f ), M<Kraken>( "ink", "Bite and ink spit", k => k.ForceInk(), 4.5f ), M<Kraken>( "dome", "Dome shatters", k => k.BreakHelmet(), 3.5f ) ),
			Boss( "queen", "The Mermaid Queen", "Wave 35, Atlantis", "Pearl-hided alien queen with a crystal crown and sceptre.", WaveDirector.EnemyKind.Queen, 18f, 3f, 1.1f,
				MermaidQueen.Attacks.Append( "dash" ).Append( "ascend" ).Select( a => M<MermaidQueen>( a, Title( a ), q => q.Force( a ), 5f ) ).ToArray() ),
			Boss( "poseidon", "Poseidon", "Wave 40, Atlantis", "Sea god in gold armour: tridents, whirlpools, seahorses.", WaveDirector.EnemyKind.Poseidon, 16f, 4f, 1.1f,
				new[] { "trident", "whirlpool", "seahorses", "vanish" }.Select( a => M<Poseidon>( a, Title( a ), p => p.ForceAttack( a ), 5f ) ).ToArray() ),
			Boss( "lanternmother", "The Lantern Mother", "Wave 25, Abyss", "Giant angler queen with veil fins and a lure on a long stalk.", WaveDirector.EnemyKind.LanternMother, 14f, 4f, 14f,
				new[] { LanternMother.Act.LightsOut, LanternMother.Act.Lure, LanternMother.Act.Lunge, LanternMother.Act.Brood, LanternMother.Act.Hooks, LanternMother.Act.Unveil }
					.Select( a => M<LanternMother>( Slug( a.ToString() ), Words( a.ToString() ), m => m.Force( a ), 5f ) ).ToArray() ) with { Area = SeaTerrain.Caves },
			Boss( "leviathan", "The Leviathan", "Wave 30, Abyss", "Whale-jawed serpent that rams down through the skylight.", WaveDirector.EnemyKind.Leviathan, 0f, 0f, 30f,
				new[] { Leviathan.Act.Sweep, Leviathan.Act.Song, Leviathan.Act.Swallow, Leviathan.Act.Brood, Leviathan.Act.Dive }
					.Select( a => M<Leviathan>( Slug( a.ToString() ), a.ToString(), l => l.Force( a ), 6f ) ).ToArray() ) with { Area = SeaTerrain.Caves },
		};
		foreach ( var robot in RobotClass.All )
			list.Add( new Entry( robot.Id, robot.Name, Group.Robot, "Playable robot", $"{robot.Weapons}. {robot.Movement}.", Array.Empty<Variant>(), Array.Empty<Move>() ) { Robot = robot } );
		list.AddRange( new[]
		{
			new Entry( "stations", "Buy stations", Group.Prop, "Every area, near the arrival pad", "Ammo, health and damage stations.",
				new[] { BuyStationKind.Ammo, BuyStationKind.Health, BuyStationKind.Damage }.Select( kind => new Variant( kind.ToString().ToLowerInvariant(), kind.ToString(), s =>
					s.Level.FindChildren( "*", "", true, false ).OfType<BuyStation>().Where( b => b.Kind == kind ).Select( b => b.GetParent() as Node3D )
						.Where( b => b is not null ).OrderBy( b => b.GlobalPosition.DistanceTo( s.Spot ) ).FirstOrDefault(), Owned: false ) ).ToArray(),
				Array.Empty<Move>() ),
			new Entry( "seamine", "Sea mine", Group.Prop, "16 per area, on chains", "Drifting mine; touching one costs 45.",
				new[] { new Variant( "nearest", "The nearest one", s => SeaMine.All.OrderBy( m => m.GlobalPosition.DistanceTo( s.Spot ) ).FirstOrDefault(), Owned: false ) }, Array.Empty<Move>() ),
			new Entry( "glowbulb", "Glow bulb", Group.Prop, "Shore and Abyss, drifting schools", "Swells and bursts when you get close.",
				new[] { new Variant( "nearest", "The nearest one", s => s.Level.FindChildren( "*", "", true, false ).OfType<GlowBulb>().OrderBy( b => b.GlobalPosition.DistanceTo( s.Spot ) ).FirstOrDefault()?.GetParent<Node3D>(), Owned: false ) },
				Array.Empty<Move>() ),
			new Entry( "chest", "Treasure chest", Group.Prop, "Abyss tunnels", "Walk up and it opens: points and ammo.",
				new[] { new Variant( "chest", "Chest", s => TreasureChest.Place( s.Level, s.Floor( 4f ), MathX.Deg( MathF.Atan2( s.Ahead.X, s.Ahead.Z ) ) ) ) },
				new[] { new Move( "open", "Open", ( n, s ) => (n as TreasureChest)?.Open( s.Player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ) ), 3f ) } ),
			new Entry( "pirate_chest", "Pirate chest pickup", Group.Prop, "Rare drop (0.5%) from any kill", "Worth 2500 points.",
				new[] { new Variant( "pickup", "Pickup", s => PerkPickup.DropAt( s.Level, s.Player, s.Floor( 4f ) + Vector3.Up * 0.6f, PerkKind.Chest ) ) }, Array.Empty<Move>() ),
			new Entry( "teleporter", "Teleporter", Group.Prop, "After waves 10, 20 and 30", "Zaps in and takes you to the next area.",
				new[] { new Variant( "pad", "Pad (keep off it)", s => Teleporter.Spawn( s.Level, s.Floor( 10f, 5f ), exact: true ) ) }, Array.Empty<Move>() ),
		} );
		return list.ToArray();
	}

	/// <summary> "DivingHelmet" to "Diving helmet". </summary>
	public static string Words( string camel )
	{
		var sb = new System.Text.StringBuilder();
		for ( var i = 0; i < camel.Length; i++ )
		{
			if ( i > 0 && char.IsUpper( camel[i] ) && char.IsLower( camel[i - 1] ) ) sb.Append( ' ' ).Append( char.ToLowerInvariant( camel[i] ) );
			else sb.Append( camel[i] );
		}
		return sb.ToString();
	}
}
