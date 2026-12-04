using Godot;

/// <summary> Every skill in the robots' skill trees. </summary>
public enum SkillId
{
	// Ram-Bot: rifle
	FireRate, FasterReload, ElectricBullets, DeepMag, ExplosiveRound, Headhunter, Overclock,
	// Ram-Bot: shotgun
	WideLoad, PointBlank, ShellShuffle, Kickback, DragonsBreath, LimbRipper, FullChoke,
	// Ram-Bot: core
	MovementBuff, ThickPlating, HeavyHitter, QuickCharge, BidenBlast, Lumberjack, Unstoppable,
	// Trident-Bot: trident shooter
	QuickDraw, TridentPierce, TridentReach, Riptide, TridentSwarm, TidalBurst, PoseidonsFork,
	// Trident-Bot: spear and shield
	ShieldBulwark, LongSpear, BarbedTip, ShieldBash, Riposte, MirrorShield, Spartan,
	// Trident-Bot: core
	TridentShield, SeaLegs, LongLunge, VioletEdge, Undertow, PlecoPals, KrakensBlessing,
	// Vac-Bot: Gore Vac
	BigBelly, IndustrialSuction, Gourmet, Shredder, BiggerBooms, Clusterfunk, BlackHole,
	// Vac-Bot: Bubble Cannon
	LongLasting, Bouncy, BigGulp, HighLift, ChainReaction, Fizz, BubblePrison,
	// Vac-Bot: core
	VacShield, LightFrame, EfficientJets, Afterburner, ToxicTrail, Slipstream, PhaseShift,
	// Hook-Bot: Harpoon Reel
	HeavyHands, LongArm, StrongArm, Crusher, Bowling, DeepQuiver, Whiplash,
	// Hook-Bot: Lantern Lure
	BrighterBulb, LongGlow, ShockLantern, DeepPockets, ChumBucket, BaitAndSwitch, AbyssalBloom,
	// Hook-Bot: core
	ThickLine, LongCast, Momentum, BootStomp, ReelRecharge, SeaDog, LeviathanPull,
	// Coral-Bot: Spine Gun
	SharpSpines, FastGrowth, BrittleBurst, HeavyClusters, ToxicPolyps, Ricochet, Bleach,
	// Coral-Bot: Reef Seeds
	ToughPolyps, QuickSeed, Barrage, HealingReef, SpikedWalls, Anemone, LivingReef,
	// Coral-Bot: core
	ShellPlating, DeepDig, Upheaval, Sandstorm, Calcify, Regrowth, GreatBarrier,
	// Goo-Bot: Goo Gun
	ThickGoo, SlowSet, TarPit, Splatter, HeavyGoo, Feedback, BigBallEnergy,
	// Goo-Bot: Golem Launcher
	ExtraHop, LongHop, Jiggle, StickySplit, FatJelly, VolatileJelly, MotherJelly,
	// Goo-Bot: core
	GelArmour, Slick, SuperBounce, SoftLanding, GooeyShell, Puddle, Gooquake,
	// Pinball-Bot: Pinball Launcher
	HeavySteel, SuperSpring, ExtraBall, Bumper, Jackpot, Rebound, Multiball,
	// Pinball-Bot: Flipper Arms
	PowerFlip, WideFlipper, QuickFlip, SweetSpot, LaunchPad, BallReturn, Ramp,
	// Pinball-Bot: core
	ChromePlating, BumperGuard, SpinUp, LongRoll, Strike, TiltBonus, HighScore,
	// Eel-Bot: Arc Lance
	Amperage, LongLead, ForkedBolt, StaticBuild, BigBattery, Grounded, ShockAndAwe,
	// Eel-Bot: Capacitor Mine
	Capacitance, WideField, QuickPulse, SpareCells, Magnetic, Siphon, Thunderhead,
	// Eel-Bot: core
	Insulation, Slippery, FastCurrent, LongCurrent, Galvanic, Rewire, StormTrail,
	// Chef-Bot: Fish Fryer
	HotOil, LongSpout, QuickCook, BigTank, Seasoned, GreaseFire, Flambe,
	// Chef-Bot: Meat Tenderiser
	HeavyMallet, QuickHands, Pancake, WideSwing, Tenderise, ShortOrder, ChefsKiss,
	// Chef-Bot: core
	Apron, OvenMitts, DriveThru, RushHour, RoadRage, TipJar, GreaseTrail,
	// Kraken-Bot: Octopus Gun
	HeavyArm, LongReach, BowlingAlley, DeepRoots, HeavyStakes, Aftershock, Squeezin,
	// Kraken-Bot: Anchor Flail
	IronWeight, LongChain, Broadside, QuickHaul, BarnacleCrust, AnchorUndertow, SunkenShip,
	// Kraken-Bot: core
	LongLeap, QuickRecoil, CrashLanding, ThickHide, DoubleJump, Anchored, CallOfTheDeep,
}

/// <summary> One skill: where it sits, how far it goes, and what each point does. </summary>
public sealed class SkillDef
{
	public SkillId Id;
	public string Robot;
	/// <summary> 0 the primary weapon, 1 the secondary, 2 the core (the robot's move and survival). </summary>
	public int Tree;
	/// <summary> 0 to 2 are the skill rows; 3 is the capstone. </summary>
	public int Row;
	public string Name, Icon;
	public int Max = 5;
	public Color Colour;
	/// <summary> The old pickup this skill now gives (its effect code reads `PlayerPerks.Count`). </summary>
	public PerkKind? Perk;
	/// <summary> What it does at a rank (1 up to Max). </summary>
	public Func<int, string> Says;
	public bool Capstone => Row == Skills.Rows;
}

/// <summary>
/// The skill trees (Borderlands style): each robot has three, its primary weapon, its secondary and its core. Each
/// tree has three rows of two skills and a capstone. A skill takes up to five points (three for the strongest), and
/// `UnlockPoints` points in a row open the next. Clearing a wave earns a token, up to `MaxTokens` a run; the pause
/// menu spends them (`SkillTreePage`). A new run clears them (no refunds, user's choice).
/// The skills that were pickups (fire rate, the shield, the trident perks and so on) keep their code in PlayerPerks:
/// `PlayerPerks.Count` adds their points.
/// </summary>
public static class Skills
{
	public const int Rows = 3, UnlockPoints = 3, MaxTokens = 50;

	public static readonly string[][] TreeNames =
	{
		new[] { "Trigger Happy", "Buckshot Brawler", "Battering Ram" },
		new[] { "Wrath of the Deep", "Phalanx", "Tidal Surge" },
		new[] { "Gross Domestic Product", "Bath Time", "Reverse Thrust" },
		new[] { "Catch of the Day", "Bright Ideas", "Old Salt" },
		new[] { "Prickly", "Gardener", "Bedrock" },
		new[] { "Gunk", "Wobble", "Goo Body" },
		new[] { "High Voltage", "Power Grid", "Live Wire" },
		new[] { "Silver Ball", "Flippin' Out", "Tilt" },
		new[] { "Deep Fried", "Butcher's Block", "Meals on Wheels" },
		new[] { "Brawler", "Anchor", "Abyss" },
	};
	public static readonly string[][] TreeKit =
	{
		new[] { "Rifle", "Shotgun", "Surge, axe, survival" },
		new[] { "Trident Shooter", "Spear and Shield", "Surge, survival" },
		new[] { "Gore Vac", "Bubble Cannon", "Blink, survival" },
		new[] { "Harpoon & Cutlass", "Lantern Lure", "Grapple, survival" },
		new[] { "Spine Gun", "Reef Seeds", "Burrow, survival" },
		new[] { "Goo Gun", "Golem Launcher", "Splat jump, survival" },
		new[] { "Arc Lance", "Capacitor Mine", "Ride the Current, survival" },
		new[] { "Pinball Launcher", "Flipper Arms", "Roll, survival" },
		new[] { "Fish Fryer", "Meat Tenderiser", "Food Truck, survival" },
		new[] { "Octopus Gun", "Anchor Flail", "Tentacle Vault, survival" },
	};

	static int RobotIndex( string robot ) => robot == RobotClass.TridentBot.Id ? 1 : robot == RobotClass.VacBot.Id ? 2
		: robot == RobotClass.HookBot.Id ? 3 : robot == RobotClass.CoralBot.Id ? 4 : robot == RobotClass.GooBot.Id ? 5
		: robot == RobotClass.EelBot.Id ? 6 : robot == RobotClass.PinballBot.Id ? 7 : robot == RobotClass.ChefBot.Id ? 8
		: robot == RobotClass.KrakenBot.Id ? 9 : 0;

	/// <summary> The skills that add max health (bought: more health at once). </summary>
	public static bool AddsHealth( SkillId id ) => id is SkillId.ThickPlating or SkillId.ThickLine or SkillId.ShellPlating
		or SkillId.GelArmour or SkillId.Insulation or SkillId.Apron or SkillId.ChromePlating or SkillId.ThickHide;
	public static string TreeName( string robot, int tree ) => TreeNames[RobotIndex( robot )][tree];
	public static string TreeKitName( string robot, int tree ) => TreeKit[RobotIndex( robot )][tree];

	static string Pct( float v ) => $"{v * 100f:0}%";

	static readonly Color Orange = new( 1f, 0.55f, 0.16f ), Blue = new( 0.27f, 0.59f, 1f ), Violet = new( 0.59f, 0.31f, 1f ),
		Red = new( 0.9f, 0.24f, 0.2f ), Green = new( 0.24f, 0.78f, 0.43f ), Gold = new( 1f, 0.8f, 0.24f ), Teal = new( 0.12f, 0.75f, 0.72f ),
		Sky = new( 0.16f, 0.75f, 1f ), Pink = new( 1f, 0.42f, 0.55f ), Lime = new( 0.55f, 1f, 0.25f ), Steel = new( 0.6f, 0.68f, 0.78f ), Ink = new( 0.35f, 0.2f, 0.6f );

	static SkillDef S( SkillId id, string robot, int tree, int row, string name, string icon, Color colour, Func<int, string> says, int max = 5, PerkKind? perk = null )
		=> new() { Id = id, Robot = robot, Tree = tree, Row = row, Name = name, Icon = icon, Colour = colour, Says = says, Max = max, Perk = perk };

	public static readonly SkillDef[] All = Build();

	static SkillDef[] Build()
	{
		var ram = RobotClass.RamBot.Id;
		var tri = RobotClass.TridentBot.Id;
		var vac = RobotClass.VacBot.Id;
		var hook = RobotClass.HookBot.Id;
		var coral = RobotClass.CoralBot.Id;
		var goo = RobotClass.GooBot.Id;
		var eel = RobotClass.EelBot.Id;
		var chef = RobotClass.ChefBot.Id;
		var kraken = RobotClass.KrakenBot.Id;
		var pin = RobotClass.PinballBot.Id;
		var Magenta = new Color( 1f, 0.3f, 0.85f );
		return new[]
		{
			// ---- Ram-Bot: rifle ----
			S( SkillId.FireRate, ram, 0, 0, "Fire Rate", "firerate", Orange, n => $"+{Pct( PlayerPerks.FireRatePerStack * n )} rifle fire rate", perk: PerkKind.FireRate ),
			S( SkillId.FasterReload, ram, 0, 0, "Faster Reload", "reload", Blue, n => $"-{Pct( PlayerPerks.ReloadPerStack * n )} rifle reload time", perk: PerkKind.Reload ),
			S( SkillId.ElectricBullets, ram, 0, 1, "Electric Bullets", "electric", Violet, n => $"{Pct( PlayerPerks.ShockChance + PlayerPerks.ShockChancePerStack * (n - 1) )} chance a rifle hit shocks for {PlayerPerks.ShockDamage + PlayerPerks.ShockDamagePerStack * (n - 1):0}, jumping to enemies near by", perk: PerkKind.Electric ),
			S( SkillId.DeepMag, ram, 0, 1, "Deep Mag", "deepmag", Steel, n => $"+{Pct( SkillFx.DeepMagPer * n )} rifle magazine" ),
			S( SkillId.ExplosiveRound, ram, 0, 2, "Explosive Round", "explosive", Red, n => $"An emptied magazine is thrown, seeks an enemy and blows for {PlayerPerks.ClipDamage + PlayerPerks.ClipDamagePerStack * (n - 1):0} within {PlayerPerks.ClipRadius + PlayerPerks.ClipRadiusPerStack * (n - 1):0.#} m", perk: PerkKind.Explosive ),
			S( SkillId.Headhunter, ram, 0, 2, "Headhunter", "headhunter", Gold, n => $"+{Pct( SkillFx.HeadhunterPer * n )} rifle damage to weak spots" ),
			S( SkillId.Overclock, ram, 0, 3, "Overclock", "overclock", Orange, n => $"After a reload the next {SkillFx.OverclockShots( n )} rifle shots fire {Pct( SkillFx.OverclockRate )} faster and always shock", max: 3 ),
			// ---- Ram-Bot: shotgun ----
			S( SkillId.WideLoad, ram, 1, 0, "Wide Load", "wideload", Orange, n => $"+{n} shotgun pellet{(n == 1 ? "" : "s")}" ),
			S( SkillId.PointBlank, ram, 1, 0, "Point Blank", "pointblank", Red, n => $"+{Pct( SkillFx.PointBlankPer * n )} shotgun damage within {SkillFx.PointBlankRange:0} m" ),
			S( SkillId.ShellShuffle, ram, 1, 1, "Shell Shuffle", "shellshuffle", Blue, n => $"-{Pct( SkillFx.ShellShufflePer * n )} shotgun reload time" ),
			S( SkillId.Kickback, ram, 1, 1, "Kickback", "kickback", Sky, n => $"A shotgun blast shoves enemies {SkillFx.KickbackPer * n:0.0} m back" ),
			S( SkillId.DragonsBreath, ram, 1, 2, "Dragon's Breath", "dragon", Orange, n => $"Shotgun hits set enemies alight: {SkillFx.BurnPer * n:0} damage a second for {SkillFx.BurnTime:0} s" ),
			S( SkillId.LimbRipper, ram, 1, 2, "Limb Ripper", "limbripper", Pink, n => $"+{Pct( SkillFx.LimbPer * n )} shotgun damage to limbs" ),
			S( SkillId.FullChoke, ram, 1, 3, "Full Choke", "fullchoke", Gold, n => $"Every {SkillFx.ChokeEvery}th shot is a slug through every enemy in a line, {SkillFx.ChokeScale( n ):0}x a pellet's damage", max: 3 ),
			// ---- Ram-Bot: core ----
			S( SkillId.MovementBuff, ram, 2, 0, "Movement Buff", "move", Green, n => $"+{PlayerPerks.MoveSpeedPerStack * n:0.0} m/s and +{Pct( PlayerPerks.StaminaPerStack * n )} stamina", perk: PerkKind.Move ),
			S( SkillId.ThickPlating, ram, 2, 0, "Thick Plating", "plating", Steel, n => $"+{SkillFx.PlatingPer * n:0} max health" ),
			S( SkillId.HeavyHitter, ram, 2, 1, "Heavy Hitter", "heavyhitter", Red, n => $"+{Pct( SkillFx.RamDamagePer * n )} surge damage" ),
			S( SkillId.QuickCharge, ram, 2, 1, "Quick Charge", "quickcharge", Sky, n => $"+{Pct( SkillFx.RechargePer * n )} surge power recharge" ),
			S( SkillId.BidenBlast, ram, 2, 2, "Biden Blast", "blast", new Color( 0.16f, 0.35f, 0.9f ), n => $"{n} blue blast{(n == 1 ? "" : "s")} a wave on {Controls.Label( "blast" )}: {PlayerPerks.BlastBase:0} (+{PlayerPerks.BlastPerUpgrade:P0} a damage upgrade) to every enemy within {PlayerPerks.BlastRadius:0} m", max: 3, perk: PerkKind.Blast ),
			S( SkillId.Lumberjack, ram, 2, 2, "Lumberjack", "lumberjack", Green, n => $"+{Pct( SkillFx.AxePer * n )} axe damage, and each axe hit heals {SkillFx.AxeHealPer * n:0}" ),
			S( SkillId.Unstoppable, ram, 2, 3, "Unstoppable", "unstoppable", Red, n => $"The surge doesn't slow ramming through enemies, and each kill in it gives back {SkillFx.UnstoppableRefund( n ):0} power", max: 3 ),
			// ---- Trident-Bot: trident shooter ----
			S( SkillId.QuickDraw, tri, 0, 0, "Quick Draw", "quickdraw", Teal, n => $"-{Pct( SkillFx.QuickDrawPer * n )} charge time" ),
			S( SkillId.TridentPierce, tri, 0, 0, "Trident Pierce", "pierce", Teal, n => $"Tridents seek {n} more enem{(n == 1 ? "y" : "ies")}", perk: PerkKind.Pierce ),
			S( SkillId.TridentReach, tri, 0, 1, "Trident Reach", "reach", Violet, n => $"+{PlayerPerks.ReachPerStack * n:0} m seeking range", perk: PerkKind.Reach ),
			S( SkillId.Riptide, tri, 0, 1, "Riptide", "riptide", Sky, n => $"+{Pct( SkillFx.RiptidePer * n )} seeking speed" ),
			S( SkillId.TridentSwarm, tri, 0, 2, "Trident Swarm", "swarm", Gold, n => n switch { 1 => "30% chance of a small trident off the first hit", 2 => "50% chance of one small trident, 30% of two", _ => "70% chance of one small trident, 50% of two, 30% of three" }, max: 3, perk: PerkKind.Swarm ),
			S( SkillId.TidalBurst, tri, 0, 2, "Tidal Burst", "tidalburst", Sky, n => $"A full charge bursts where it lands: {SkillFx.TidalPer * n:0} to enemies within {SkillFx.TidalRadius:0} m" ),
			S( SkillId.PoseidonsFork, tri, 0, 3, "Poseidon's Fork", "fork", Gold, n => $"A full charge throws two more tridents in a fan at {Pct( SkillFx.ForkShare( n ) )} damage", max: 3 ),
			// ---- Trident-Bot: spear and shield ----
			S( SkillId.ShieldBulwark, tri, 1, 0, "Shield Bulwark", "bulwark", new Color( 0.35f, 0.85f, 1f ), n => $"The raised shield takes {Pct( PlayerWeapon.BlockShare + PlayerPerks.BulwarkPerStack * n )} of each hit", perk: PerkKind.Bulwark ),
			S( SkillId.LongSpear, tri, 1, 0, "Long Spear", "longspear", Teal, n => $"+{Pct( SkillFx.LongSpearPer * n )} thrust reach" ),
			S( SkillId.BarbedTip, tri, 1, 1, "Barbed Tip", "barbed", Red, n => $"Thrusts make enemies bleed {SkillFx.BleedPer * n:0} a second for {SkillFx.BleedTime:0} s" ),
			S( SkillId.ShieldBash, tri, 1, 1, "Shield Bash", "bash", Sky, n => $"Raising the shield shoves enemies in front back and hits for {SkillFx.BashPer * n:0}" ),
			S( SkillId.Riposte, tri, 1, 2, "Riposte", "riposte", Gold, n => $"A blocked hit makes the next thrust deal +{Pct( SkillFx.RipostePer * n )}" ),
			S( SkillId.MirrorShield, tri, 1, 2, "Mirror Shield", "mirror", Violet, n => $"{Pct( SkillFx.MirrorPer * n )} chance a blocked hit flashes back at the attacker for double" ),
			S( SkillId.Spartan, tri, 1, 3, "Spartan", "spartan", Red, n => $"Thrust with the shield up, and enemies touching it take {SkillFx.SpartanDps( n ):0} a second", max: 3 ),
			// ---- Trident-Bot: core ----
			S( SkillId.TridentShield, tri, 2, 0, "Shield", "shield", Sky, n => $"A {PlayerPerks.ShieldFirst + PlayerPerks.ShieldPerStack * (n - 1):0} point energy shield soaks hits before health", perk: PerkKind.Shield ),
			S( SkillId.SeaLegs, tri, 2, 0, "Sea Legs", "sealegs", Green, n => $"+{SkillFx.SeaLegsPer * n:0.0} m/s move speed" ),
			S( SkillId.LongLunge, tri, 2, 1, "Long Lunge", "longlunge", Teal, n => $"+{Pct( SkillFx.LungePer * n )} surge distance" ),
			S( SkillId.VioletEdge, tri, 2, 1, "Violet Edge", "violetedge", Violet, n => $"+{Pct( SkillFx.RamDamagePer * n )} surge stab damage" ),
			S( SkillId.Undertow, tri, 2, 2, "Undertow", "undertow", Sky, n => $"The surge drags enemies within {SkillFx.UndertowReach( n ):0.0} m along behind you" ),
			S( SkillId.PlecoPals, tri, 2, 2, "Pleco Pals", "plecos", Green, n => $"+{Pct( SkillFx.PlecoPer * n )} healing" ),
			S( SkillId.KrakensBlessing, tri, 2, 3, "Kraken's Blessing", "kraken", Violet, n => $"The surge leaves a whirlpool that holds enemies for {SkillFx.WhirlTime( n ):0} s, {SkillFx.WhirlDps:0} damage a second", max: 3 ),
			// ---- Vac-Bot: Gore Vac ----
			S( SkillId.BigBelly, vac, 0, 0, "Big Belly", "belly", Lime, n => $"+{SkillFx.BellyPer * n} tank size" ),
			S( SkillId.IndustrialSuction, vac, 0, 0, "Industrial Suction", "suction", Sky, n => $"+{Pct( SkillFx.SuctionPer * n )} pull strength" ),
			S( SkillId.Gourmet, vac, 0, 1, "Gourmet", "gourmet", Pink, n => $"+{Pct( SkillFx.Gourmet( n ) )} gunk from each piece" ),
			S( SkillId.Shredder, vac, 0, 1, "Shredder", "shredder", Red, n => $"Rips limbs off at {Pct( PlayerWeapon.RipBelow + SkillFx.ShredderPer * n )} health" ),
			S( SkillId.BiggerBooms, vac, 0, 2, "Bigger Booms", "explosive", Orange, n => $"+{Pct( SkillFx.Booms( n ) )} shot blast radius" ),
			S( SkillId.Clusterfunk, vac, 0, 2, "Clusterfunk", "cluster", Gold, n => $"The huge shot throws {SkillFx.Bomblets( n )} bomblets", max: 3 ),
			S( SkillId.BlackHole, vac, 0, 3, "Black Hole", "blackhole", Ink, n => $"The huge shot opens a black hole for {BlackHole.Life( n ):0.0} s, dragging enemies within {BlackHole.Reach( n ):0} m into one spot, then blows at {Pct( BlackHole.DamageScale( n ) * BlackHole.DamageCut )} of the shot", max: 3 ),
			// ---- Vac-Bot: Bubble Cannon ----
			S( SkillId.LongLasting, vac, 1, 0, "Long Lasting", "lasting", Sky, n => $"+{SkillFx.LastingPer * n:0} s before a trapped enemy's bubble pops" ),
			S( SkillId.Bouncy, vac, 1, 0, "Bouncy", "bouncy", Pink, n => $"+{n} bounce{(n == 1 ? "" : "s")} off the world" ),
			S( SkillId.BigGulp, vac, 1, 1, "Big Gulp", "biggulp", Teal, n => $"A Mega Bubble wraps up {BubbleShot.MegaCatches + n} enemies" ),
			S( SkillId.HighLift, vac, 1, 1, "High Lift", "highlift", Sky, n => $"Bubbles rise {Pct( SkillFx.LiftPer * n )} higher (a harder landing)" ),
			S( SkillId.ChainReaction, vac, 1, 2, "Chain Reaction", "chain", Orange, n => $"Each link of a pop chain is {Pct( BubbleTrap.ChainBonus + SkillFx.ChainPer * n )} harder" ),
			S( SkillId.Fizz, vac, 1, 2, "Fizz", "electric", Violet, n => $"A pop shocks {n} enem{(n == 1 ? "y" : "ies")} near it for {SkillFx.FizzDamage( n ):0}" ),
			S( SkillId.BubblePrison, vac, 1, 3, "Bubble Prison", "prison", Pink, n => $"Bubbled enemies take {Pct( SkillFx.PrisonScale( n ) - 1f )} more damage from everything", max: 3 ),
			// ---- Vac-Bot: core ----
			S( SkillId.VacShield, vac, 2, 0, "Shield", "shield", Sky, n => $"A {PlayerPerks.ShieldFirst + PlayerPerks.ShieldPerStack * (n - 1):0} point energy shield soaks hits before health", perk: PerkKind.Shield ),
			S( SkillId.LightFrame, vac, 2, 0, "Light Frame", "move", Green, n => $"+{PlayerPerks.MoveSpeedPerStack * n:0.0} m/s and +{Pct( PlayerPerks.StaminaPerStack * n )} stamina", perk: PerkKind.Move ),
			S( SkillId.EfficientJets, vac, 2, 1, "Efficient Jets", "jets", Sky, n => $"-{Pct( SkillFx.JetsPer * n )} blink cost" ),
			S( SkillId.Afterburner, vac, 2, 1, "Afterburner", "afterburner", Orange, n => $"Burning gunk carries a blink {Pct( SkillFx.AfterburnerPer * n )} farther" ),
			S( SkillId.ToxicTrail, vac, 2, 2, "Toxic Trail", "toxic", Lime, n => $"A blink leaves goo that hurts enemies {SkillFx.ToxicDps( n ):0} a second (double with gunk)" ),
			S( SkillId.Slipstream, vac, 2, 2, "Slipstream", "slipstream", Teal, n => $"+{Pct( SkillFx.SlipPer * n )} speed for {SkillFx.SlipTime:0} s after a blink" ),
			// ---- Hook-Bot: 4 Barrel Harpoon & Cutlass ----
			S( SkillId.HeavyHands, hook, 0, 0, "Heavy Hands", "heavyhitter", Red, n => $"+{Pct( HookFx.HeavyHandsPer * n )} harpoon and cutlass damage" ),
			S( SkillId.LongArm, hook, 0, 0, "Long Line", "reel", Sky, n => $"+{HookFx.LongArmPer * n:0} m harpoon range" ),
			S( SkillId.StrongArm, hook, 0, 1, "Strong Arm", "trawler", Orange, n => $"+{Pct( HookFx.StrongArm( n ) )} reel speed (Whiplash whips that much faster)" ),
			S( SkillId.Crusher, hook, 0, 1, "Barbed Hooks", "gutting", Pink, n => $"A hooked enemy takes {HookFx.CrusherPer * n:0} a second on the line, and +{Pct( HookFx.TenderPer * n )} cutlass damage on it and for {HookFx.TenderTime:0} s after (Whiplash's hooks too)" ),
			S( SkillId.Bowling, hook, 0, 2, "Bowling", "towline", Gold, n => $"+{Pct( HookFx.BowlingPer * n )} damage to enemies a reeled one hits (Whiplash flings them {Pct( HookFx.WhipBowlPer * n )} further)" ),
			S( SkillId.DeepQuiver, hook, 0, 2, "Quick Break", "deepmag", Steel, n => $"-{Pct( HookFx.QuickBreakPer * n )} reload time" ),
			S( SkillId.Whiplash, hook, 0, 3, "Whiplash", "cluster", Lime, n => $"With all 4 loaded, right click fires every harpoon: they seek up to 4 enemies in front and whip them into each other, a shockwave of {HookFx.WhipDamage( n ):0} within {HookFx.WhipRadius:0} m that flings them back out (one alone is slammed into the floor)", max: 3 ),
			// ---- Hook-Bot: Lantern Lure ----
			S( SkillId.BrighterBulb, hook, 1, 0, "Brighter Bulb", "bulb", Gold, n => $"+{Pct( HookFx.BrighterPer * n )} lure zap and burst radius" ),
			S( SkillId.LongGlow, hook, 1, 0, "Long Glow", "lasting", Sky, n => $"The lure glows {HookFx.LongGlowPer * n:0.0} s longer" ),
			S( SkillId.ShockLantern, hook, 1, 1, "Shock Lantern", "electric", Violet, n => $"+{HookFx.ShockPer * n:0} lure zap damage" ),
			S( SkillId.DeepPockets, hook, 1, 1, "Deep Pockets", "pockets", Steel, n => $"Carry {n} more lure{(n == 1 ? "" : "s")}" ),
			S( SkillId.ChumBucket, hook, 1, 2, "Chum Bucket", "gourmet", Pink, n => $"+{Pct( HookFx.ChumPer * n )} lure burst damage, and it sprays chum" ),
			S( SkillId.BaitAndSwitch, hook, 1, 2, "Bait and Switch", "plecos", Green, n => $"Heal {HookFx.BaitHealPer * n:0} for each enemy a lure burst hits" ),
			S( SkillId.AbyssalBloom, hook, 1, 3, "Abyssal Bloom", "bloom", Lime, n => $"The lure's burst is a giant angler jaw from the sand: {HookFx.BloomDamage( n ):0} to everything within {HookFx.BloomRadius:0.0} m, dragged in first", max: 3 ),
			// ---- Hook-Bot: core ----
			S( SkillId.ThickLine, hook, 2, 0, "Thick Line", "plating", Steel, n => $"+{SkillFx.PlatingPer * n:0} max health" ),
			S( SkillId.LongCast, hook, 2, 0, "Long Cast", "reach", Teal, n => $"+{HookFx.LongCastPer * n:0} m grapple range" ),
			S( SkillId.Momentum, hook, 2, 1, "Momentum", "slipstream", Green, n => $"+{HookFx.MomentumPer * n:0.0} m/s for {HookFx.MomentumTime:0} s after a zip" ),
			S( SkillId.BootStomp, hook, 2, 1, "Boot Stomp", "kickback", Orange, n => $"+{HookFx.StompPer * n:0} damage when a zip ends in an enemy" ),
			S( SkillId.ReelRecharge, hook, 2, 2, "Reel Recharge", "quickcharge", Sky, n => $"-{Pct( HookFx.RechargePer * n )} grapple cost" ),
			S( SkillId.SeaDog, hook, 2, 2, "Sea Dog", "seadog", Gold, n => $"A kill within {HookFx.SeaDogTime:0} s of a zip heals {HookFx.SeaDogPer * n:0}" ),
			S( SkillId.LeviathanPull, hook, 2, 3, "Leviathan Pull", "leviathan", Ink, n => $"A zip into an enemy ends in a slam: {HookFx.LeviathanDamage( n ):0} to it, and enemies within {HookFx.LeviathanRadius:0} m are dragged in for half", max: 3 ),
			// ---- Coral-Bot: Spine Gun ----
			S( SkillId.SharpSpines, coral, 0, 0, "Sharp Spines", "spines", Red, n => $"+{Pct( CoralFx.SharpPer * n )} spine damage" ),
			S( SkillId.FastGrowth, coral, 0, 0, "Fast Growth", "growth", Green, n => $"Coral shatters at {CoralFx.ShatterAt( n )} spines (from {CoralFx.ShatterAt( 0 )})" ),
			S( SkillId.BrittleBurst, coral, 0, 1, "Brittle Burst", "explosive", Orange, n => $"+{Pct( CoralFx.BrittlePer * n )} shatter damage and reach" ),
			S( SkillId.HeavyClusters, coral, 0, 1, "Heavy Clusters", "clusters", Steel, n => $"Coral slows enemies up to {Pct( CoralFx.MaxSlow( n ) )}" ),
			S( SkillId.ToxicPolyps, coral, 0, 2, "Toxic Polyps", "toxic", Lime, n => $"A shatter poisons: {CoralFx.ToxicPer * n:0} a second for {CoralFx.ToxicTime:0} s" ),
			S( SkillId.Ricochet, coral, 0, 2, "Ricochet", "ricochet", Sky, n => $"{Pct( CoralFx.RicochetPer * n )} chance a spine bounces on to another enemy" ),
			S( SkillId.Bleach, coral, 0, 3, "Bleach", "bleach", new Color( 0.92f, 0.9f, 0.84f ), n => $"A shatter turns an enemy at or under {Pct( CoralFx.BleachBelow( n ) )} health to stone and breaks it", max: 3 ),
			// ---- Coral-Bot: Reef Seeds ----
			S( SkillId.ToughPolyps, coral, 1, 0, "Tough Polyps", "lasting", Sky, n => $"Turrets last {CoralFx.ToughPer * n:0} s longer" ),
			S( SkillId.QuickSeed, coral, 1, 0, "Quick Seed", "reload", Blue, n => $"-{Pct( CoralFx.QuickSeedPer * n )} seed reload time" ),
			S( SkillId.Barrage, coral, 1, 1, "Barrage", "firerate", Orange, n => $"+{Pct( CoralFx.BarragePer * n )} turret fire rate" ),
			S( SkillId.HealingReef, coral, 1, 1, "Healing Reef", "heal", Green, n => $"Heal {CoralFx.HealingPer * n:0.0} a second within {CoralFx.HealingReach:0} m of your coral" ),
			S( SkillId.SpikedWalls, coral, 1, 2, "Spiked Walls", "spikedwall", Red, n => $"Walls hurt enemies touching them {CoralFx.SpikedPer * n:0} a second and grow coral on them" ),
			S( SkillId.Anemone, coral, 1, 2, "Anemone", "anemone", Pink, n => $"+{Pct( CoralFx.AnemonePer * n )} turret damage" ),
			S( SkillId.LivingReef, coral, 1, 3, "Living Reef", "livingreef", Violet, n => $"Coral within {CoralFx.LinkReach:0} m links up: glowing veins hurt enemies crossing them {CoralFx.VeinDps( n ):0} a second, linked turrets fire {Pct( CoralFx.LinkRate( n ) - 1f )} faster", max: 3 ),
			// ---- Coral-Bot: core ----
			S( SkillId.ShellPlating, coral, 2, 0, "Shell Plating", "plating", Steel, n => $"+{SkillFx.PlatingPer * n:0} max health" ),
			S( SkillId.DeepDig, coral, 2, 0, "Deep Dig", "dig", new Color( 0.85f, 0.7f, 0.45f ), n => $"Burrow {CoralFx.DeepDigPer * n:0.00} s longer" ),
			S( SkillId.Upheaval, coral, 2, 1, "Upheaval", "upheaval", Orange, n => $"+{Pct( CoralFx.UpheavalPer * n )} eruption damage and reach" ),
			S( SkillId.Sandstorm, coral, 2, 1, "Sandstorm", "jets", Gold, n => $"-{Pct( CoralFx.SandstormPer * n )} burrow cost" ),
			S( SkillId.Calcify, coral, 2, 2, "Calcify", "calcify", new Color( 0.92f, 0.9f, 0.84f ), n => $"Standing still for {CoralFx.CalcifyAfter:0} s: take {Pct( CoralFx.CalcifyPer * n )} less damage" ),
			S( SkillId.Regrowth, coral, 2, 2, "Regrowth", "heal", Green, n => $"Erupting heals {CoralFx.RegrowthPer * n:0}" ),
			S( SkillId.GreatBarrier, coral, 2, 3, "Great Barrier", "barrier", Pink, n => $"An eruption throws up a ring of coral walls for {CoralFx.BarrierTime( n ):0} s and spears enemies inside it for {CoralFx.BarrierDamage( n ):0}", max: 3 ),
			// ---- Goo-Bot: Goo Gun ----
			S( SkillId.ThickGoo, goo, 0, 0, "Thick Goo", "thickgoo", Violet, n => $"+{Pct( GooFx.ThickPer * n )} goo blob damage" ),
			S( SkillId.SlowSet, goo, 0, 0, "Slow Set", "slowset", Sky, n => $"Goo on enemies and on the ground lasts {GooFx.SlowSetPer * n:0.0} s longer before it goes off by itself or dries" ),
			S( SkillId.TarPit, goo, 0, 1, "Tar Pit", "tarpit", Ink, n => $"Each blob slows its enemy {Pct( GooFx.SlowPerBlob + GooFx.TarPitPer * n )} (from {Pct( GooFx.SlowPerBlob )}, at most {Pct( GooFx.MaxSlow )})" ),
			S( SkillId.Splatter, goo, 0, 1, "Splatter", "splatter", Magenta, n => $"A pop throws a blob onto the {n} nearest enem{(n == 1 ? "y" : "ies")} near it" ),
			S( SkillId.HeavyGoo, goo, 0, 2, "Heavy Goo", "heavygoo", Steel, n => $"+{Pct( GooFx.HeavyPer * n )} pop damage and size" ),
			S( SkillId.Feedback, goo, 0, 2, "Feedback", "feedback", Gold, n => $"Each blob in a pop has a {Pct( GooFx.FeedbackPer * n )} chance to put a shot back in the magazine" ),
			S( SkillId.BigBallEnergy, goo, 0, 3, "Big Ball Energy", "bigball", Pink, n => $"A full ball (6 blobs) breaks off as a goo boulder that rolls through enemies for {GooFx.BoulderDamage( n ):0} each, gooing them, for {GooFx.BoulderTime( n ):0.0} s", max: 3 ),
			// ---- Goo-Bot: Golem Launcher (the ids are the old Jelly Cannon's, so saved points carry over) ----
			S( SkillId.ExtraHop, goo, 1, 0, "Big Family", "jellyhop", Magenta, n => $"{GooFx.GolemMax + n} golems out at once (from {GooFx.GolemMax})" ),
			S( SkillId.LongHop, goo, 1, 0, "Long Legs", "longhop", Sky, n => $"Golems hop {Pct( GooFx.LegsPer * n )} faster and spot enemies {Pct( GooFx.LegsPer * n )} further off" ),
			S( SkillId.Jiggle, goo, 1, 1, "Tight Hug", "jiggle", Pink, n => $"Golems hold on {GooFx.HugPer * n:0.0} s longer" ),
			S( SkillId.StickySplit, goo, 1, 1, "Leaky", "sticky", Violet, n => $"Golems leave sticky goo as they hop ({Pct( GooFx.TrailSlow + 0.05f * n )} slower)" ),
			S( SkillId.FatJelly, goo, 1, 2, "Thick Gloop", "fatjelly", Orange, n => $"+{Pct( GooFx.GloopPer * n )} golem damage and hold, and they swallow bigger enemies" ),
			S( SkillId.VolatileJelly, goo, 1, 2, "Pop Goes the Golem", "volatile", Red, n => $"+{GooFx.PopPer * n:0} damage when a golem pops" ),
			S( SkillId.MotherJelly, goo, 1, 3, "Mother Gloop", "motherjelly", Gold, n => $"A popped golem splits into {GooFx.Splits( n )} little golems that carry on", max: 3 ),
			// ---- Goo-Bot: core ----
			S( SkillId.GelArmour, goo, 2, 0, "Gel Armour", "plating", Steel, n => $"+{SkillFx.PlatingPer * n:0} max health" ),
			S( SkillId.Slick, goo, 2, 0, "Slick", "move", Green, n => $"+{PlayerPerks.MoveSpeedPerStack * n:0.0} m/s and +{Pct( PlayerPerks.StaminaPerStack * n )} stamina", perk: PerkKind.Move ),
			S( SkillId.SuperBounce, goo, 2, 1, "Super Bounce", "superbounce", Sky, n => $"+{Pct( GooFx.BouncePer * n )} splat jump height, splat reach and damage" ),
			S( SkillId.SoftLanding, goo, 2, 1, "Soft Landing", "softlanding", Pink, n => $"Take {Pct( GooFx.SoftPer * n )} less damage for {GooFx.SoftTime:0} s after a splat" ),
			S( SkillId.GooeyShell, goo, 2, 2, "Gooey Shell", "gooshell", Violet, n => $"{Pct( GooFx.ShellPer * n )} chance an enemy that hits you gets a blob of goo" ),
			S( SkillId.Puddle, goo, 2, 2, "Puddle", "puddle", Ink, n => $"The splat leaves a sticky puddle for {GooFx.PuddleTime( n ):0} s: {Pct( GooFx.PuddleSlow + GooFx.PuddleSlowPer * n )} slower, {GooFx.PuddleDps * n:0} a second" ),
			S( SkillId.Gooquake, goo, 2, 3, "Gooquake", "gooquake", Magenta, n => $"A beat after the splat a jelly ripple runs through the floor, flinging enemies within {GooFx.QuakeReach( n ):0} m up for {GooFx.QuakeDamage( n ):0}", max: 3 ),
			// ---- Pinball-Bot: Pinball Launcher ----
			S( SkillId.HeavySteel, pin, 0, 0, "Heavy Steel", "heavymetal", Steel, n => $"+{Pct( PinballFx.HeavySteelPer * n )} ball damage" ),
			S( SkillId.Rebound, pin, 0, 0, "Rebound", "ricochet", Red, n => $"Balls chain to {PinballFx.MaxEnemyHits + PinballFx.ReboundPer * n} enemies (from {PinballFx.MaxEnemyHits}) and aim harder at the next one" ),
			S( SkillId.ExtraBall, pin, 0, 1, "Extra Ball", "deepmag", Steel, n => $"+{n} ball{(n == 1 ? "" : "s")} a load" ),
			S( SkillId.Bumper, pin, 0, 1, "Bumper", "bumper", Magenta, n => $"Balls are kicked off each enemy {Pct( PinballFx.BumperGain - 1f + PinballFx.BumperPer * n )} faster (from {Pct( PinballFx.BumperGain - 1f )})" ),
			S( SkillId.Jackpot, pin, 0, 2, "Jackpot", "jackpot", Gold, n => $"+{Pct( PinballFx.JackpotPer * n )} damage for each enemy a ball already hit" ),
			S( SkillId.SuperSpring, pin, 0, 2, "Super Spring", "spring", Gold, n => $"+{Pct( PinballFx.SpringPer * n )} launch speed" ),
			S( SkillId.Multiball, pin, 0, 3, "Multiball", "multiball", Magenta, n => $"A ball splits into {PinballFx.MultiballSplit( n ) + 1} off the first enemy it hits (the new ones at 60%)", max: 3 ),
			// ---- Pinball-Bot: Flipper Arms ----
			S( SkillId.PowerFlip, pin, 1, 0, "Power Flip", "flipper", Orange, n => $"+{Pct( PinballFx.PowerFlipPer * n )} flipper damage" ),
			S( SkillId.WideFlipper, pin, 1, 0, "Wide Flipper", "reach", Teal, n => $"+{Pct( PinballFx.WidePer * n )} flipper reach" ),
			S( SkillId.QuickFlip, pin, 1, 1, "Quick Flip", "reload", Blue, n => $"-{Pct( PinballFx.QuickFlipPer * n )} flipper cooldown" ),
			S( SkillId.SweetSpot, pin, 1, 1, "Sweet Spot", "combo", Gold, n => $"PERFECT tip hits from {Pct( 1f - MathF.Max( 0.3f, PinballFx.SweetFrom - PinballFx.SweetSpotPer * n ) )} of the reach (from {Pct( 1f - PinballFx.SweetFrom )}), x{PinballFx.SweetBonus + PinballFx.SweetBonusPer * n:0.00} damage" ),
			S( SkillId.LaunchPad, pin, 1, 2, "Launch Pad", "kickback", Sky, n => $"Human pinballs fly {Pct( PinballFx.LaunchPadPer * n )} faster and hit {Pct( PinballFx.LaunchPadPer * n )} harder" ),
			S( SkillId.BallReturn, pin, 1, 2, "Ball Return", "riposte", Magenta, n => $"Flipped pinballs and skill shots hit {Pct( PinballFx.BallReturnPer * n )} harder (stacking each flip)" ),
			S( SkillId.Ramp, pin, 1, 3, "Ramp", "ramp", Violet, n => $"Human pinballs come down in a crash for {PinballFx.RampDamage( n ):0}, half to enemies they land near", max: 3 ),
			// ---- Pinball-Bot: core ----
			S( SkillId.ChromePlating, pin, 2, 0, "Chrome Plating", "plating", Steel, n => $"+{SkillFx.PlatingPer * n:0} max health" ),
			S( SkillId.BumperGuard, pin, 2, 0, "Bumper Guard", "shield", Sky, n => $"A {PlayerPerks.ShieldFirst + PlayerPerks.ShieldPerStack * (n - 1):0} point energy shield soaks hits before health", perk: PerkKind.Shield ),
			S( SkillId.SpinUp, pin, 2, 1, "Spin Up", "slipstream", Green, n => $"+{Pct( PinballFx.SpinUpPer * n )} roll speed" ),
			S( SkillId.LongRoll, pin, 2, 1, "Long Roll", "lasting", Sky, n => $"Roll {PinballFx.LongRollPer * n:0.0} s longer" ),
			S( SkillId.Strike, pin, 2, 2, "Strike", "heavyhitter", Red, n => $"+{Pct( PinballFx.StrikePer * n )} roll damage" ),
			S( SkillId.TiltBonus, pin, 2, 2, "Tilt Bonus", "quickcharge", Gold, n => $"Each enemy bowled over gives back {PinballFx.TiltPer * n:0} power" ),
			S( SkillId.HighScore, pin, 2, 3, "High Score", "highscore", Gold, n => $"Bowling {PinballFx.HighScoreNeeds}+ enemies in one roll ends it in a {PinballFx.HighScoreDamage( n ):0} blast and three pinballs", max: 3 ),
			// ---- Eel-Bot: Arc Lance ----
			S( SkillId.Amperage, eel, 0, 0, "Amperage", "electric", Sky, n => $"+{Pct( EelFx.AmperagePer * n )} beam damage" ),
			S( SkillId.LongLead, eel, 0, 0, "Long Lead", "reach", Teal, n => $"+{EelFx.LongLeadPer * n:0.0} m beam reach (from {EelFx.BeamReach:0} m)" ),
			S( SkillId.ForkedBolt, eel, 0, 1, "Forked Bolt", "chain", Violet, n => $"The beam arcs on to {EelFx.Chains + EelFx.MoreChains( n )} more enemies (from {EelFx.Chains})" ),
			S( SkillId.StaticBuild, eel, 0, 1, "Static Build", "quickcharge", Gold, n => $"+{Pct( EelFx.StaticPer * n )} charge built on enemies" ),
			S( SkillId.BigBattery, eel, 0, 2, "Big Battery", "deepmag", Steel, n => $"+{Pct( EelFx.BatteryPer * n )} lance battery" ),
			S( SkillId.Grounded, eel, 0, 2, "Grounded", "arcweld", Orange, n => $"+{Pct( EelFx.GroundedPer * n )} discharge damage (right click)" ),
			S( SkillId.ShockAndAwe, eel, 0, 3, "Shock and Awe", "overload", Sky, n => $"A fully charged enemy overloads: {EelFx.OverloadDamage( n ):0} to it, half to enemies within {EelFx.OverloadRadius:0} m, and they are charged {EelFx.OverloadSpread:0}", max: 3 ),
			// ---- Eel-Bot: Capacitor Mine ----
			S( SkillId.Capacitance, eel, 1, 0, "Capacitance", "explosive", Red, n => $"+{Pct( EelFx.CapacitancePer * n )} mine blast damage" ),
			S( SkillId.WideField, eel, 1, 0, "Wide Field", "magnetar", Violet, n => $"+{EelFx.FieldPer * n:0.0} m mine reach (from {EelFx.MineRadius:0} m)" ),
			S( SkillId.QuickPulse, eel, 1, 1, "Quick Pulse", "reload", Blue, n => $"Mines zap {Pct( EelFx.QuickPulsePer * n )} more often" ),
			S( SkillId.SpareCells, eel, 1, 1, "Spare Cells", "pockets", Steel, n => $"Carry {n} more mine{(n == 1 ? "" : "s")}" ),
			S( SkillId.Magnetic, eel, 1, 2, "Magnetic", "junkmagnet", Pink, n => $"Mines pull enemies in at {EelFx.MagneticPer * n:0.0} m/s" ),
			S( SkillId.Siphon, eel, 1, 2, "Siphon", "heal", Green, n => $"A mine blast heals {EelFx.SiphonPer * n:0} for each enemy it hits" ),
			S( SkillId.Thunderhead, eel, 1, 3, "Thunderhead", "thunderhead", Gold, n => $"A mine blast calls {EelFx.ThunderBolts( n )} bolts down on enemies within {EelFx.ThunderReach:0} m for {EelFx.ThunderDamage( n ):0} each", max: 3 ),
			// ---- Eel-Bot: core ----
			S( SkillId.Insulation, eel, 2, 0, "Insulation", "plating", Steel, n => $"+{SkillFx.PlatingPer * n:0} max health" ),
			S( SkillId.Slippery, eel, 2, 0, "Slippery", "move", Green, n => $"+{PlayerPerks.MoveSpeedPerStack * n:0.0} m/s and +{Pct( PlayerPerks.StaminaPerStack * n )} stamina", perk: PerkKind.Move ),
			S( SkillId.FastCurrent, eel, 2, 1, "Fast Current", "jets", Sky, n => $"-{Pct( EelFx.FastCurrentPer * n )} ride cost" ),
			S( SkillId.LongCurrent, eel, 2, 1, "Long Current", "longlunge", Teal, n => $"+{EelFx.LongCurrentPer * n:0} m ride range (from {EelFx.RideRange:0} m)" ),
			S( SkillId.Galvanic, eel, 2, 2, "Galvanic", "polereversal", Violet, n => $"+{Pct( EelFx.GalvanicPer * n )} ride damage, and +{EelFx.GalvanicChargePer * n:0} charge on each enemy it goes through" ),
			S( SkillId.Rewire, eel, 2, 2, "Rewire", "slipstream", Gold, n => $"Each enemy the ride goes through gives back {EelFx.RechargeBackPer * n:0} power" ),
			S( SkillId.StormTrail, eel, 2, 3, "Storm Trail", "stormtrail", Sky, n => $"The ride leaves a crackling trail for {EelFx.StormTime( n ):0} s: {EelFx.StormDps( n ):0} a second to enemies in it", max: 3 ),
			// ---- Chef-Bot: Fish Fryer ----
			S( SkillId.HotOil, chef, 0, 0, "Hot Oil", "dragon", Orange, n => $"+{Pct( ChefFx.HotOilPer * n )} fryer damage" ),
			S( SkillId.LongSpout, chef, 0, 0, "Long Spout", "reach", Teal, n => $"+{ChefFx.LongSpoutPer * n:0.0} m fryer reach (from {ChefFx.FryReach:0} m)" ),
			S( SkillId.QuickCook, chef, 0, 1, "Quick Cook", "firerate", Red, n => $"Enemies cook {Pct( ChefFx.QuickCookPer * n )} faster" ),
			S( SkillId.BigTank, chef, 0, 1, "Big Tank", "deepmag", Steel, n => $"+{Pct( ChefFx.BigTankPer * n )} fryer oil" ),
			S( SkillId.Seasoned, chef, 0, 2, "Seasoned", "gourmet", Pink, n => $"Each cook stage adds {Pct( ChefFx.SeasonedPer * n )} more to your blows (Well Done: +{Pct( ChefFx.StageBonus[3] + 3 * ChefFx.SeasonedPer * n )})" ),
			S( SkillId.GreaseFire, chef, 0, 2, "Grease Fire", "afterburner", Orange, n => $"The fryer sets Well Done enemies alight: {ChefFx.GreasePer * n:0} a second for {ChefFx.GreaseTime:0} s" ),
			S( SkillId.Flambe, chef, 0, 3, "Flambé", "flambe", Red, n => $"An enemy that turns Well Done bursts into flame: {ChefFx.FlambeDamage( n ):0} to it, 60% to enemies within {ChefFx.FlambeRadius:0.0} m, cooking them", max: 3 ),
			// ---- Chef-Bot: Meat Tenderiser ----
			S( SkillId.HeavyMallet, chef, 1, 0, "Heavy Mallet", "smash", Steel, n => $"+{Pct( ChefFx.HeavyMalletPer * n )} mallet damage" ),
			S( SkillId.QuickHands, chef, 1, 0, "Quick Hands", "reload", Blue, n => $"-{Pct( ChefFx.QuickHandsPer * n )} time between smashes" ),
			S( SkillId.Pancake, chef, 1, 1, "Pancake", "jiggle", Gold, n => $"A smash stuns {ChefFx.PancakePer * n:0.0} s longer (from {ChefFx.MalletStun:0.0} s)" ),
			S( SkillId.WideSwing, chef, 1, 1, "Wide Swing", "wideload", Orange, n => $"+{Pct( ChefFx.WideSwingPer * n )} mallet reach" ),
			S( SkillId.Tenderise, chef, 1, 2, "Tenderise", "limbripper", Pink, n => $"Mallet hits cook an enemy {ChefFx.TenderisePer * n:0}" ),
			S( SkillId.ShortOrder, chef, 1, 2, "Short Order", "heal", Green, n => $"Each mallet hit heals {ChefFx.ShortOrderPer * n:0} (half again on Well Done)" ),
			S( SkillId.ChefsKiss, chef, 1, 3, "Chef's Kiss", "chefskiss", Gold, n => $"A Well Done enemy you kill drops a meal the whole team can eat: {ChefFx.MealHeal( n ):0} health each", max: 3 ),
			// ---- Chef-Bot: core ----
			S( SkillId.Apron, chef, 2, 0, "Apron", "plating", Steel, n => $"+{SkillFx.PlatingPer * n:0} max health" ),
			S( SkillId.OvenMitts, chef, 2, 0, "Oven Mitts", "shield", Sky, n => $"A {PlayerPerks.ShieldFirst + PlayerPerks.ShieldPerStack * (n - 1):0} point energy shield soaks hits before health", perk: PerkKind.Shield ),
			S( SkillId.DriveThru, chef, 2, 1, "Drive Thru", "jets", Sky, n => $"-{Pct( ChefFx.DriveThruPer * n )} food truck cost" ),
			S( SkillId.RushHour, chef, 2, 1, "Rush Hour", "slipstream", Green, n => $"+{Pct( ChefFx.RushHourPer * n )} food truck distance" ),
			S( SkillId.RoadRage, chef, 2, 2, "Road Rage", "heavyhitter", Red, n => $"+{ChefFx.RoadRagePer * n:0} food truck damage (from {ChefFx.TruckDamage:0})" ),
			S( SkillId.TipJar, chef, 2, 2, "Tip Jar", "jackpot", Gold, n => $"Each enemy the truck hits gives back {ChefFx.TipJarPer * n:0} power" ),
			S( SkillId.GreaseTrail, chef, 2, 3, "Grease Trail", "greasetrail", Orange, n => $"The truck leaves burning oil for {ChefFx.GreaseTrailTime( n ):0} s: {ChefFx.GreaseTrailDps( n ):0} a second to enemies in it", max: 3 ),
			// ---- Kraken-Bot: Octopus Gun (Brawler) ----
			S( SkillId.HeavyArm, kraken, 0, 0, "Heavy Arm", "smash", Red, n => $"+{Pct( KrakenFx.HeavyArmPer * n )} swat damage" ),
			S( SkillId.LongReach, kraken, 0, 0, "Long Reach", "reach", Teal, n => $"+{KrakenFx.LongReachPer * n:0.0} m swat reach and +{KrakenFx.LongReachArcPer * n:0} degrees of arc" ),
			S( SkillId.BowlingAlley, kraken, 0, 1, "Bowling Alley", "wreckingball", Gold, n => $"Swatted mobs hit what they land on {Pct( KrakenFx.BowlingAlleyPer * n )} harder and fly {Pct( KrakenFx.BowlingKnockPer * n )} further" ),
			S( SkillId.DeepRoots, kraken, 0, 1, "Deep Roots", "geyser", Sky, n => $"+{KrakenFx.DeepRootsPer * n:0.0} m eruption radius (from {KrakenFx.EruptRadius:0} m)" ),
			S( SkillId.HeavyStakes, kraken, 0, 2, "Heavy Stakes", "heavyhitter", Pink, n => $"+{Pct( KrakenFx.HeavyStakesPer * n )} eruption damage" ),
			S( SkillId.Aftershock, kraken, 0, 2, "Aftershock", "upheaval", Orange, n => $"Each eruption bursts again {KrakenFx.AftershockDelay:0.0} s later for {Pct( KrakenFx.AftershockShare + KrakenFx.AftershockPer * n )} damage" ),
			S( SkillId.Squeezin, kraken, 0, 3, "Squeezin'", "towline", Ink, n => $"Eruption tentacles wrap every mob in the circle that can be thrown, hold it still and crush it for {KrakenFx.SqueezeHold + KrakenFx.SqueezeHoldPer * (n - 1):0.#} s ({KrakenFx.CrushMin:0} to {KrakenFx.CrushMax * (1f + KrakenFx.CrushPer * (n - 1)):0} a second), then erupt; a crush kill pops it, one that lives is thrown", max: 3 ),
			// ---- Kraken-Bot: Anchor Flail ----
			S( SkillId.IronWeight, kraken, 1, 0, "Iron Weight", "cannonball", Steel, n => $"+{Pct( KrakenFx.IronWeightPer * n )} anchor damage" ),
			S( SkillId.LongChain, kraken, 1, 0, "Long Chain", "chain", Teal, n => $"+{KrakenFx.LongChainPer * n:0} m cast range (from {KrakenFx.CastRange:0} m), a longer swing and a {Pct( KrakenFx.SwingBoxBase - 1f + KrakenFx.LongChainSwingPer * n )} bigger anchor hit box (from {Pct( KrakenFx.SwingBoxBase - 1f )})" ),
			S( SkillId.Broadside, kraken, 1, 1, "Broadside", "heavyhitter", Orange, n => $"+{KrakenFx.BroadsidePer * n:0} degrees of swing and {Pct( KrakenFx.BroadsideKnockPer * n )} more knockback" ),
			S( SkillId.QuickHaul, kraken, 1, 1, "Quick Haul", "quickcharge", Blue, n => $"-{Pct( KrakenFx.QuickHaulPer * n )} swing and cast time, the anchor hauls back faster" ),
			S( SkillId.BarnacleCrust, kraken, 1, 2, "Barnacle Crust", "barbed", Lime, n => $"Anchor hits bleed {KrakenFx.BarnaclePer * n:0} a second for {KrakenFx.BarnacleTime:0} s" ),
			S( SkillId.AnchorUndertow, kraken, 1, 2, "Undertow", "undertow", Sky, n => $"Mobs the cast hits on the way out are dragged back in with it ({Pct( 0.35f + 0.2f * n )} of its pull)" ),
			S( SkillId.SunkenShip, kraken, 1, 3, "Sunken Ship", "leviathan", Gold, n => $"Replaces Cast Anchor on right click: the anchor arcs onto where you aim, {KrakenFx.SinkDamage( n ):0} to everything within {KrakenFx.SinkRadius:0} m ({KrakenFx.SinkCooldown:0} s cooldown)", max: 3 ),
			// ---- Kraken-Bot: core (Abyss) ----
			S( SkillId.LongLeap, kraken, 2, 0, "Long Leap", "spring", Green, n => $"+{Pct( KrakenFx.LongLeapPer * n )} vault distance" ),
			S( SkillId.QuickRecoil, kraken, 2, 0, "Quick Recoil", "jets", Sky, n => $"-{Pct( KrakenFx.QuickRecoilPer * n )} vault cost" ),
			S( SkillId.CrashLanding, kraken, 2, 1, "Crash Landing", "softlanding", Orange, n => $"Landing a vault slams for {KrakenFx.CrashDamage( n ):0} within {KrakenFx.CrashRadius:0.0} m and throws small mobs" ),
			S( SkillId.ThickHide, kraken, 2, 1, "Thick Hide", "plating", Steel, n => $"+{SkillFx.PlatingPer * n:0} max health" ),
			S( SkillId.DoubleJump, kraken, 2, 2, "Double Jump", "sealegs", Teal, n => $"Vault again in the air {n} time{(n == 1 ? "" : "s")}, {Pct( KrakenFx.AirVaultDiscount )} cheaper", max: 3 ),
			S( SkillId.Anchored, kraken, 2, 2, "Anchored", "shield", Blue, n => $"While swinging, {Pct( KrakenFx.AnchoredPer * n )} of each hit is turned away" ),
			S( SkillId.CallOfTheDeep, kraken, 2, 3, "Call of the Deep", "kraken", Violet, n => $"A vault calls a giant tentacle that rises behind you and crashes down where you land for {KrakenFx.CallDamage( n ):0} within {KrakenFx.CallRadius:0.0} m ({KrakenFx.CallCooldown:0} s cooldown)", max: 3 ),
			S( SkillId.PhaseShift, vac, 2, 3, "Phase Shift", "phase", Violet, n => $"A blink makes you untouchable for {SkillFx.PhaseTime( n ):0.0} s and leaves a decoy enemies chase for {SkillFx.DecoyTime( n ):0.0} s", max: 3 ),
		};
	}

	static readonly Dictionary<SkillId, SkillDef> byId = All.ToDictionary( d => d.Id );
	public static SkillDef Def( SkillId id ) => byId[id];
	public static IEnumerable<SkillDef> Tree( string robot, int tree ) => All.Where( d => d.Robot == robot && d.Tree == tree );
	public static IEnumerable<SkillDef> Of( string robot ) => All.Where( d => d.Robot == robot );

	/// <summary> The local player's points in a skill (0 when it is another robot's). Cheap: read in hot paths. </summary>
	public static int Rank( SkillId id ) => PlayerSkills.Local?.Rank( id ) ?? 0;
	public static int Rank( Node controller, SkillId id ) => PlayerSkills.Of( controller )?.Rank( id ) ?? 0;
}

/// <summary>
/// A player's skill points and tokens this run (a child of the PlayerController named PlayerSkills). Clearing a wave
/// earns a token (up to `Skills.MaxTokens` a run); a token buys a point in a skill that is open (its row unlocked by
/// `Skills.UnlockPoints` points in the row above) and not full. A new run clears it all.
/// </summary>
public partial class PlayerSkills : Node
{
	readonly int[] ranks = new int[Enum.GetValues<SkillId>().Length];
	public int Tokens { get; private set; }
	/// <summary> Tokens earned this run (they stop at `Skills.MaxTokens`). </summary>
	public int Earned { get; private set; }
	/// <summary> Bumped on every change, so weapons can reapply their stats. </summary>
	public static int Version { get; private set; }
	public event Action Changed;
	PlayerController controller;

	public static PlayerSkills Local { get; private set; }
	public static PlayerSkills Of( Node controller ) => controller is not null && IsInstanceValid( controller ) ? controller.GetNodeOrNull<PlayerSkills>( "PlayerSkills" ) : null;   // the player may have left (online)

	public override void _Ready()
	{
		Name = "PlayerSkills";
		controller = GetParent<PlayerController>();
		if ( !controller.IsRemote ) Local ??= this;
		RobotClass.Changed += OnRobotChanged;
	}

	public override void _ExitTree()
	{
		RobotClass.Changed -= OnRobotChanged;
		if ( Local == this ) Local = null;
	}

	void OnRobotChanged() { Version++; Changed?.Invoke(); }
	/// <summary> A remote player picked another robot (Net). </summary>
	public void RobotChanged() => OnRobotChanged();

	/// <summary> Points in a skill, counted only while playing the robot it belongs to. </summary>
	public int Rank( SkillId id )
	{
		var r = ranks[(int)id];
		return r == 0 || Skills.Def( id ).Robot != (controller?.Robot ?? RobotClass.Current).Id ? 0 : r;
	}
	/// <summary> Points held, whichever robot is being played (the tree page shows them all). </summary>
	public int Held( SkillId id ) => ranks[(int)id];

	public int RowPoints( string robot, int tree, int row )
	{
		var n = 0;
		foreach ( var d in Skills.All ) if ( d.Robot == robot && d.Tree == tree && d.Row == row ) n += ranks[(int)d.Id];
		return n;
	}
	public int TreePoints( string robot, int tree )
	{
		var n = 0;
		foreach ( var d in Skills.All ) if ( d.Robot == robot && d.Tree == tree ) n += ranks[(int)d.Id];
		return n;
	}
	public bool Unlocked( SkillDef d ) => d.Row == 0 || RowPoints( d.Robot, d.Tree, d.Row - 1 ) >= Skills.UnlockPoints;
	public bool CanBuy( SkillDef d ) => Tokens > 0 && Unlocked( d ) && ranks[(int)d.Id] < d.Max && d.Robot == (controller?.Robot ?? RobotClass.Current).Id;

	/// <summary> Spends a token on a point in this skill. </summary>
	public bool Buy( SkillId id )
	{
		var d = Skills.Def( id );
		if ( !CanBuy( d ) ) return false;
		Tokens--;
		ranks[(int)id]++;
		Bought( d );
		Version++;
		Changed?.Invoke();
		return true;
	}

	/// <summary> Tests and the dev menu: sets a skill's points outright (no token, no row rule). </summary>
	public void Set( SkillId id, int rank )
	{
		var d = Skills.Def( id );
		rank = Math.Clamp( rank, 0, d.Max );
		var was = ranks[(int)id];
		ranks[(int)id] = rank;
		if ( Skills.AddsHealth( id ) && Survivor?.Health is { } h ) { h.MaxHealth += (rank - was) * SkillFx.PlatingPer; h.Current = MathF.Min( h.MaxHealth, h.Current + MathF.Max( 0f, rank - was ) * SkillFx.PlatingPer ); }
		if ( d.Perk == PerkKind.Shield ) PlayerPerks.Of( controller )?.RefillShield();
		Version++;
		Changed?.Invoke();
	}

	PlayerSurvivor Survivor => controller?.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" );

	/// <summary> What a point does the moment it is bought (more health, a full shield). </summary>
	void Bought( SkillDef d )
	{
		if ( Skills.AddsHealth( d.Id ) && Survivor?.Health is { } h ) { h.MaxHealth += SkillFx.PlatingPer; h.Heal( SkillFx.PlatingPer ); }
		if ( d.Perk == PerkKind.Shield ) PlayerPerks.Of( controller )?.RefillShield();
	}

	/// <summary> A wave was cleared: a token, while the run has some left to give. </summary>
	public void Award( int count = 1 )
	{
		if ( NetWorld.ForwardToken( this, controller, count ) ) return;   // online: another player's tokens are theirs
		var give = Math.Min( count, Skills.MaxTokens - Earned );
		if ( give <= 0 ) return;
		Earned += give;
		Tokens += give;
		Version++;
		Changed?.Invoke();
	}

	/// <summary> Online: the points another player has spent (their skills work on their robot here). </summary>
	public int[] Ranks => (int[])ranks.Clone();
	public void SetRanks( int[] incoming )
	{
		if ( incoming is null ) return;
		var changed = false;
		for ( var i = 0; i < ranks.Length && i < incoming.Length; i++ ) if ( ranks[i] != incoming[i] ) { ranks[i] = incoming[i]; changed = true; }
		if ( !changed ) return;
		Version++;
		Changed?.Invoke();
	}

	/// <summary> Dev menu: tokens on top of the run's (they still count toward the 50). </summary>
	public void Grant( int count ) => Award( count );

	/// <summary> A new run: no points, no tokens. </summary>
	public void Clear()
	{
		Array.Clear( ranks );
		Tokens = Earned = 0;
		Version++;
		Changed?.Invoke();
	}
}
