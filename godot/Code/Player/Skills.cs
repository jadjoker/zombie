using Godot;

/// <summary> Every skill in the robots' skill trees. </summary>
public enum SkillId
{
	// Rocket-Bot: rifle
	FireRate, FasterReload, ElectricBullets, DeepMag, ExplosiveRound, Headhunter, Overclock,
	// Rocket-Bot: shotgun
	WideLoad, PointBlank, ShellShuffle, Kickback, DragonsBreath, LimbRipper, FullChoke,
	// Rocket-Bot: core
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
	// Pinball-Bot: Pinball Launcher
	HeavySteel, SuperSpring, ExtraBall, Bumper, Jackpot, Rebound, Multiball,
	// Pinball-Bot: Pop Bumper
	HardKick, BigBumper, SpareBumper, BrightLights, Rally, SteelPost, BumperLane,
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
	// Captain-Bot: Anchor Flail (Kraken-Bot's until 12/11; the ids stay)
	IronWeight, LongChain, Broadside, QuickHaul, BarnacleCrust, AnchorUndertow, SunkenShip,
	// Kraken-Bot: core (Anchored went to Captain-Bot's core 12/11)
	LongLeap, QuickRecoil, CrashLanding, ThickHide, DoubleJump, Anchored, CallOfTheDeep,
	// Captain-Bot: Chain Shot
	HeavyShot, PowderMonkey, LongTether, HogTied, PowderKeg, SkipShot, Cannonade,
	// Captain-Bot: core (with Anchored)
	DeepDraft, BrassButtons, ManOverboard, QuickMoor, ShipsBell, FireAtWill,
	// Kraken-Bot: Siphon Gun
	DeepSuckers, BigDrum, Bloodthirst, BarbedSuckers, SpreadingSuckers, Yank, FeedingFrenzy,
	// Kraken-Bot: core (in Anchored's place)
	BottomFeeder,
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
	/// <summary> What it does, in a line (user's ask 12/4: short and punchy; "[blast]" becomes the button). </summary>
	public string What;
	/// <summary> Its numbers at a rank (1 up to Max), shown as now -> next. </summary>
	public Func<int, string> Num;
	/// <summary> The line and the numbers together (tests, logs). </summary>
	public string Says( int n ) => $"{What} ({Num( n )})";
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
		new[] { "High Voltage", "Power Grid", "Live Wire" },
		new[] { "Silver Ball", "Bumper Crop", "Tilt" },
		new[] { "Deep Fried", "Butcher's Block", "Meals on Wheels" },
		new[] { "Brawler", "Leech", "Abyss" },
		new[] { "Chain Shot", "Anchor", "Admiralty" },
	};
	public static readonly string[][] TreeKit =
	{
		new[] { "Rifle", "Shotgun", "Surge, axe, survival" },
		new[] { "Trident Shooter", "Spear and Shield", "Surge, survival" },
		new[] { "Gore Vac", "Bubble Cannon", "Blink, survival" },
		new[] { "Harpoon & Cutlass", "Lantern Lure", "Grapple, survival" },
		new[] { "Arc Lance", "Capacitor Mine", "Ride the Current, survival" },
		new[] { "Pinball Launcher", "Pop Bumper", "Roll, survival" },
		new[] { "Fish Fryer", "Meat Tenderiser", "Food Truck, survival" },
		new[] { "Octopus Gun", "Siphon Gun", "Tentacle Vault, survival" },
		new[] { "Chain Shot Cannon", "Anchor Flail", "Drop Anchor, survival" },
	};

	static int RobotIndex( string robot ) => robot == RobotClass.TridentBot.Id ? 1 : robot == RobotClass.VacBot.Id ? 2
		: robot == RobotClass.HookBot.Id ? 3 : robot == RobotClass.EelBot.Id ? 4 : robot == RobotClass.PinballBot.Id ? 5
		: robot == RobotClass.ChefBot.Id ? 6 : robot == RobotClass.KrakenBot.Id ? 7 : robot == RobotClass.CaptainBot.Id ? 8 : 0;

	/// <summary> The skills that add max health (bought: more health at once). </summary>
	public static bool AddsHealth( SkillId id ) => id is SkillId.ThickPlating or SkillId.ThickLine
		or SkillId.Insulation or SkillId.Apron or SkillId.ChromePlating or SkillId.ThickHide or SkillId.BrassButtons;
	public static string TreeName( string robot, int tree ) => TreeNames[RobotIndex( robot )][tree];
	public static string TreeKitName( string robot, int tree ) => TreeKit[RobotIndex( robot )][tree];

	static string Pct( float v ) => $"{v * 100f:0}%";

	static readonly Color Orange = new( 1f, 0.55f, 0.16f ), Blue = new( 0.27f, 0.59f, 1f ), Violet = new( 0.59f, 0.31f, 1f ),
		Red = new( 0.9f, 0.24f, 0.2f ), Green = new( 0.24f, 0.78f, 0.43f ), Gold = new( 1f, 0.8f, 0.24f ), Teal = new( 0.12f, 0.75f, 0.72f ),
		Sky = new( 0.16f, 0.75f, 1f ), Pink = new( 1f, 0.42f, 0.55f ), Lime = new( 0.55f, 1f, 0.25f ), Steel = new( 0.6f, 0.68f, 0.78f ), Ink = new( 0.35f, 0.2f, 0.6f );

	static SkillDef S( SkillId id, string robot, int tree, int row, string name, string icon, Color colour, string what, Func<int, string> num, int max = 5, PerkKind? perk = null )
		=> new() { Id = id, Robot = robot, Tree = tree, Row = row, Name = name, Icon = icon, Colour = colour, What = what, Num = num, Max = max, Perk = perk };

	public static readonly SkillDef[] All = Build();

	static SkillDef[] Build()
	{
		var ram = RobotClass.RamBot.Id;
		var tri = RobotClass.TridentBot.Id;
		var vac = RobotClass.VacBot.Id;
		var hook = RobotClass.HookBot.Id;
		var eel = RobotClass.EelBot.Id;
		var chef = RobotClass.ChefBot.Id;
		var kraken = RobotClass.KrakenBot.Id;
		var captain = RobotClass.CaptainBot.Id;
		var pin = RobotClass.PinballBot.Id;
		var Magenta = new Color( 1f, 0.3f, 0.85f );
		return new[]
		{
			// ---- Rocket-Bot: rifle ----
			S( SkillId.FireRate, ram, 0, 0, "Fire Rate", "firerate", Orange, "Faster rifle fire.", n => $"+{Pct( PlayerPerks.FireRatePerStack * n )}", perk: PerkKind.FireRate ),
			S( SkillId.FasterReload, ram, 0, 0, "Faster Reload", "reload", Blue, "Faster rifle reloads.", n => $"-{Pct( PlayerPerks.ReloadPerStack * n )}", perk: PerkKind.Reload ),
			S( SkillId.ElectricBullets, ram, 0, 1, "Electric Bullets", "electric", Violet, "Rifle hits can shock and chain to nearby enemies.", n => $"{Pct( PlayerPerks.ShockChance + PlayerPerks.ShockChancePerStack * (n - 1) )} for {PlayerPerks.ShockDamage + PlayerPerks.ShockDamagePerStack * (n - 1):0}", perk: PerkKind.Electric ),
			S( SkillId.DeepMag, ram, 0, 1, "Deep Mag", "deepmag", Steel, "Bigger rifle mag.", n => $"+{Pct( SkillFx.DeepMagPer * n )}" ),
			S( SkillId.ExplosiveRound, ram, 0, 2, "Explosive Round", "explosive", Red, "Empty mags fly at an enemy and explode.", n => $"{PlayerPerks.ClipDamage + PlayerPerks.ClipDamagePerStack * (n - 1):0} in {PlayerPerks.ClipRadius + PlayerPerks.ClipRadiusPerStack * (n - 1):0.#} m", perk: PerkKind.Explosive ),
			S( SkillId.Headhunter, ram, 0, 2, "Headhunter", "headhunter", Gold, "More rifle damage to weak spots.", n => $"+{Pct( SkillFx.HeadhunterPer * n )}" ),
			S( SkillId.Overclock, ram, 0, 3, "Overclock", "overclock", Orange, $"After a reload, rifle shots fire {Pct( SkillFx.OverclockRate )} faster and always shock.", n => $"{SkillFx.OverclockShots( n )} shots", max: 3 ),
			// ---- Rocket-Bot: shotgun ----
			S( SkillId.WideLoad, ram, 1, 0, "Wide Load", "wideload", Orange, "More shotgun pellets.", n => $"+{n}" ),
			S( SkillId.PointBlank, ram, 1, 0, "Point Blank", "pointblank", Red, $"More shotgun damage within {SkillFx.PointBlankRange:0} m.", n => $"+{Pct( SkillFx.PointBlankPer * n )}" ),
			S( SkillId.ShellShuffle, ram, 1, 1, "Shell Shuffle", "shellshuffle", Blue, "Faster shotgun reloads.", n => $"-{Pct( SkillFx.ShellShufflePer * n )}" ),
			S( SkillId.Kickback, ram, 1, 1, "Kickback", "kickback", Sky, "Shotgun blasts knock enemies back.", n => $"{SkillFx.KickbackPer * n:0.0} m" ),
			S( SkillId.DragonsBreath, ram, 1, 2, "Dragon's Breath", "dragon", Orange, $"Shotgun hits set enemies on fire for {SkillFx.BurnTime:0} s.", n => $"{SkillFx.BurnPer * n:0}/s" ),
			S( SkillId.LimbRipper, ram, 1, 2, "Limb Ripper", "limbripper", Pink, "More shotgun damage to limbs.", n => $"+{Pct( SkillFx.LimbPer * n )}" ),
			S( SkillId.FullChoke, ram, 1, 3, "Full Choke", "fullchoke", Gold, $"Every {SkillFx.ChokeEvery}th shot is a slug that pierces everything.", n => $"{SkillFx.ChokeScale( n ):0}x pellet damage", max: 3 ),
			// ---- Rocket-Bot: core ----
			S( SkillId.MovementBuff, ram, 2, 0, "Movement Buff", "move", Green, "Move faster, with more stamina.", n => $"+{PlayerPerks.MoveSpeedPerStack * n:0.0} m/s, +{Pct( PlayerPerks.StaminaPerStack * n )}", perk: PerkKind.Move ),
			S( SkillId.ThickPlating, ram, 2, 0, "Thick Plating", "plating", Steel, "More max health.", n => $"+{SkillFx.PlatingPer * n:0}" ),
			S( SkillId.HeavyHitter, ram, 2, 1, "Heavy Hitter", "heavyhitter", Red, "Harder surge.", n => $"+{Pct( SkillFx.RamDamagePer * n )}" ),
			S( SkillId.QuickCharge, ram, 2, 1, "Quick Charge", "quickcharge", Sky, "Surge power recharges faster.", n => $"+{Pct( SkillFx.RechargePer * n )}" ),
			S( SkillId.BidenBlast, ram, 2, 2, "Biden Blast", "blast", new Color( 0.16f, 0.35f, 0.9f ), $"[blast]: a blue blast hits every enemy within {PlayerPerks.BlastRadius:0} m for {PlayerPerks.BlastBase:0}.", n => $"{n} a wave", max: 3, perk: PerkKind.Blast ),
			S( SkillId.Lumberjack, ram, 2, 2, "Lumberjack", "lumberjack", Green, "Axe hits harder and heals you.", n => $"+{Pct( SkillFx.AxePer * n )}, heal {SkillFx.AxeHealPer * n:0}" ),
			S( SkillId.Unstoppable, ram, 2, 3, "Unstoppable", "unstoppable", Red, "The surge plows through enemies. Kills refund power.", n => $"{SkillFx.UnstoppableRefund( n ):0} a kill", max: 3 ),
			// ---- Trident-Bot: trident shooter ----
			S( SkillId.QuickDraw, tri, 0, 0, "Quick Draw", "quickdraw", Teal, "Faster trident charge.", n => $"-{Pct( SkillFx.QuickDrawPer * n )}" ),
			S( SkillId.TridentPierce, tri, 0, 0, "Trident Pierce", "pierce", Teal, "Tridents seek more enemies.", n => $"+{n}", perk: PerkKind.Pierce ),
			S( SkillId.TridentReach, tri, 0, 1, "Trident Reach", "reach", Violet, "Longer seeking range.", n => $"+{PlayerPerks.ReachPerStack * n:0} m", perk: PerkKind.Reach ),
			S( SkillId.Riptide, tri, 0, 1, "Riptide", "riptide", Sky, "Faster seeking.", n => $"+{Pct( SkillFx.RiptidePer * n )}" ),
			S( SkillId.TridentSwarm, tri, 0, 2, "Trident Swarm", "swarm", Gold, "Hits can spawn small tridents.", n => n switch { 1 => "30% for one", 2 => "50% one, 30% two", _ => "70% one, 50% two, 30% three" }, max: 3, perk: PerkKind.Swarm ),
			S( SkillId.TidalBurst, tri, 0, 2, "Tidal Burst", "tidalburst", Sky, $"Full charges burst on impact ({SkillFx.TidalRadius:0} m).", n => $"{SkillFx.TidalPer * n:0}" ),
			S( SkillId.PoseidonsFork, tri, 0, 3, "Poseidon's Fork", "fork", Gold, "Full charges throw two extra tridents.", n => $"{Pct( SkillFx.ForkShare( n ) )} damage", max: 3 ),
			// ---- Trident-Bot: spear and shield ----
			S( SkillId.ShieldBulwark, tri, 1, 0, "Shield Bulwark", "bulwark", new Color( 0.35f, 0.85f, 1f ), "The shield blocks more of each hit.", n => $"{Pct( PlayerWeapon.BlockShare + PlayerPerks.BulwarkPerStack * n )}", perk: PerkKind.Bulwark ),
			S( SkillId.LongSpear, tri, 1, 0, "Long Spear", "longspear", Teal, "Longer thrusts.", n => $"+{Pct( SkillFx.LongSpearPer * n )}" ),
			S( SkillId.BarbedTip, tri, 1, 1, "Barbed Tip", "barbed", Red, $"Thrusts make enemies bleed for {SkillFx.BleedTime:0} s.", n => $"{SkillFx.BleedPer * n:0}/s" ),
			S( SkillId.ShieldBash, tri, 1, 1, "Shield Bash", "bash", Sky, "Raising the shield shoves and hits.", n => $"{SkillFx.BashPer * n:0}" ),
			S( SkillId.Riposte, tri, 1, 2, "Riposte", "riposte", Gold, "After a block, your next thrust hits harder.", n => $"+{Pct( SkillFx.RipostePer * n )}" ),
			S( SkillId.MirrorShield, tri, 1, 2, "Mirror Shield", "mirror", Violet, "Blocked hits can bounce back for double.", n => $"{Pct( SkillFx.MirrorPer * n )} chance" ),
			S( SkillId.Spartan, tri, 1, 3, "Spartan", "spartan", Red, "Thrust with the shield up. It hurts whatever touches it.", n => $"{SkillFx.SpartanDps( n ):0}/s", max: 3 ),
			// ---- Trident-Bot: core ----
			S( SkillId.TridentShield, tri, 2, 0, "Shield", "shield", Sky, "An energy shield that soaks hits before your health.", n => $"{PlayerPerks.ShieldFirst + PlayerPerks.ShieldPerStack * (n - 1):0} shield", perk: PerkKind.Shield ),
			S( SkillId.SeaLegs, tri, 2, 0, "Sea Legs", "sealegs", Green, "Move faster.", n => $"+{SkillFx.SeaLegsPer * n:0.0} m/s" ),
			S( SkillId.LongLunge, tri, 2, 1, "Long Lunge", "longlunge", Teal, "Longer surge.", n => $"+{Pct( SkillFx.LungePer * n )}" ),
			S( SkillId.VioletEdge, tri, 2, 1, "Violet Edge", "violetedge", Violet, "Harder surge stab.", n => $"+{Pct( SkillFx.RamDamagePer * n )}" ),
			S( SkillId.Undertow, tri, 2, 2, "Undertow", "undertow", Sky, "The surge drags enemies along with you.", n => $"{SkillFx.UndertowReach( n ):0.0} m" ),
			S( SkillId.PlecoPals, tri, 2, 2, "Pleco Pals", "plecos", Green, "More healing.", n => $"+{Pct( SkillFx.PlecoPer * n )}" ),
			S( SkillId.KrakensBlessing, tri, 2, 3, "Kraken's Blessing", "kraken", Violet, $"The surge leaves a whirlpool that traps enemies ({SkillFx.WhirlDps:0}/s).", n => $"{SkillFx.WhirlTime( n ):0} s", max: 3 ),
			// ---- Vac-Bot: Gore Vac ----
			S( SkillId.BigBelly, vac, 0, 0, "Big Belly", "belly", Lime, "Bigger tank.", n => $"+{SkillFx.BellyPer * n}" ),
			S( SkillId.IndustrialSuction, vac, 0, 0, "Industrial Suction", "suction", Sky, "Stronger pull.", n => $"+{Pct( SkillFx.SuctionPer * n )}" ),
			S( SkillId.Gourmet, vac, 0, 1, "Gourmet", "gourmet", Pink, "More gunk from each piece.", n => $"+{Pct( SkillFx.Gourmet( n ) )}" ),
			S( SkillId.Shredder, vac, 0, 1, "Shredder", "shredder", Red, "Rip limbs off sooner.", n => $"at {Pct( PlayerWeapon.RipBelow + SkillFx.ShredderPer * n )} health" ),
			S( SkillId.BiggerBooms, vac, 0, 2, "Bigger Booms", "explosive", Orange, "Bigger shot blasts.", n => $"+{Pct( SkillFx.Booms( n ) )}" ),
			S( SkillId.Clusterfunk, vac, 0, 2, "Clusterfunk", "cluster", Gold, "The huge shot throws bomblets.", n => $"{SkillFx.Bomblets( n )} bomblets", max: 3 ),
			S( SkillId.BlackHole, vac, 0, 3, "Black Hole", "blackhole", Ink, "The huge shot opens a black hole. It pulls enemies in, then blows.", n => $"{BlackHole.Life( n ):0.0} s, {BlackHole.Reach( n ):0} m, {Pct( BlackHole.DamageScale( n ) * BlackHole.DamageCut )} damage", max: 3 ),
			// ---- Vac-Bot: Bubble Cannon ----
			S( SkillId.LongLasting, vac, 1, 0, "Long Lasting", "lasting", Sky, "Bubbles hold enemies longer.", n => $"+{SkillFx.LastingPer * n:0} s" ),
			S( SkillId.Bouncy, vac, 1, 0, "Bouncy", "bouncy", Pink, "Bubbles bounce off walls.", n => $"+{n}" ),
			S( SkillId.BigGulp, vac, 1, 1, "Big Gulp", "biggulp", Teal, "Mega Bubbles trap more enemies.", n => $"{BubbleShot.MegaCatches + n} enemies" ),
			S( SkillId.HighLift, vac, 1, 1, "High Lift", "highlift", Sky, "Bubbles float higher. Harder landings.", n => $"+{Pct( SkillFx.LiftPer * n )}" ),
			S( SkillId.ChainReaction, vac, 1, 2, "Chain Reaction", "chain", Orange, "Pop chains hit harder.", n => $"+{Pct( BubbleTrap.ChainBonus + SkillFx.ChainPer * n )} a link" ),
			S( SkillId.Fizz, vac, 1, 2, "Fizz", "electric", Violet, "Pops shock nearby enemies.", n => $"{n} for {SkillFx.FizzDamage( n ):0}" ),
			S( SkillId.BubblePrison, vac, 1, 3, "Bubble Prison", "prison", Pink, "Bubbled enemies take extra damage.", n => $"+{Pct( SkillFx.PrisonScale( n ) - 1f )}", max: 3 ),
			// ---- Vac-Bot: core ----
			S( SkillId.VacShield, vac, 2, 0, "Shield", "shield", Sky, "An energy shield that soaks hits before your health.", n => $"{PlayerPerks.ShieldFirst + PlayerPerks.ShieldPerStack * (n - 1):0} shield", perk: PerkKind.Shield ),
			S( SkillId.LightFrame, vac, 2, 0, "Light Frame", "move", Green, "Move faster, with more stamina.", n => $"+{PlayerPerks.MoveSpeedPerStack * n:0.0} m/s, +{Pct( PlayerPerks.StaminaPerStack * n )}", perk: PerkKind.Move ),
			S( SkillId.EfficientJets, vac, 2, 1, "Efficient Jets", "jets", Sky, "Cheaper blink.", n => $"-{Pct( SkillFx.JetsPer * n )}" ),
			S( SkillId.Afterburner, vac, 2, 1, "Afterburner", "afterburner", Orange, "Burning gunk makes blinks go farther.", n => $"+{Pct( SkillFx.AfterburnerPer * n )}" ),
			S( SkillId.ToxicTrail, vac, 2, 2, "Toxic Trail", "toxic", Lime, "Blinks leave toxic goo. Double with gunk.", n => $"{SkillFx.ToxicDps( n ):0}/s" ),
			S( SkillId.Slipstream, vac, 2, 2, "Slipstream", "slipstream", Teal, $"Speed boost for {SkillFx.SlipTime:0} s after a blink.", n => $"+{Pct( SkillFx.SlipPer * n )}" ),
			S( SkillId.PhaseShift, vac, 2, 3, "Phase Shift", "phase", Violet, "Blinks make you untouchable and leave a decoy.", n => $"{SkillFx.PhaseTime( n ):0.0} s, decoy {SkillFx.DecoyTime( n ):0.0} s", max: 3 ),
			// ---- Hook-Bot: 4 Barrel Harpoon & Cutlass ----
			S( SkillId.HeavyHands, hook, 0, 0, "Heavy Hands", "heavyhitter", Red, "Harpoon and cutlass hit harder.", n => $"+{Pct( HookFx.HeavyHandsPer * n )}" ),
			S( SkillId.LongArm, hook, 0, 0, "Long Line", "reel", Sky, "Longer harpoon range.", n => $"+{HookFx.LongArmPer * n:0} m" ),
			S( SkillId.StrongArm, hook, 0, 1, "Strong Arm", "trawler", Orange, "Faster reel. Whiplash too.", n => $"+{Pct( HookFx.StrongArm( n ) )}" ),
			S( SkillId.Crusher, hook, 0, 1, "Barbed Hooks", "gutting", Pink, $"Hooked enemies bleed and take more cutlass damage for {HookFx.TenderTime:0} s.", n => $"{HookFx.CrusherPer * n:0}/s, +{Pct( HookFx.TenderPer * n )}" ),
			S( SkillId.Bowling, hook, 0, 2, "Bowling", "towline", Gold, "Reeled enemies smash into others harder.", n => $"+{Pct( HookFx.BowlingPer * n )}" ),
			S( SkillId.DeepQuiver, hook, 0, 2, "Quick Break", "deepmag", Steel, "Faster harpoon reload.", n => $"-{Pct( HookFx.QuickBreakPer * n )}" ),
			S( SkillId.Whiplash, hook, 0, 3, "Whiplash", "cluster", Lime, "With all 4 loaded, right click fires them all. They yank enemies together into a shockwave.", n => $"{HookFx.WhipDamage( n ):0} in {HookFx.WhipRadius:0} m", max: 3 ),
			// ---- Hook-Bot: Lantern Lure ----
			S( SkillId.BrighterBulb, hook, 1, 0, "Brighter Bulb", "bulb", Gold, "Bigger lure zap and burst.", n => $"+{Pct( HookFx.BrighterPer * n )}" ),
			S( SkillId.LongGlow, hook, 1, 0, "Long Glow", "lasting", Sky, "The lure glows longer.", n => $"+{HookFx.LongGlowPer * n:0.0} s" ),
			S( SkillId.ShockLantern, hook, 1, 1, "Shock Lantern", "electric", Violet, "Stronger lure zap.", n => $"+{HookFx.ShockPer * n:0}" ),
			S( SkillId.DeepPockets, hook, 1, 1, "Deep Pockets", "pockets", Steel, "Carry more lures.", n => $"+{n}" ),
			S( SkillId.ChumBucket, hook, 1, 2, "Chum Bucket", "gourmet", Pink, "Bigger lure burst, and it sprays chum.", n => $"+{Pct( HookFx.ChumPer * n )}" ),
			S( SkillId.BaitAndSwitch, hook, 1, 2, "Bait and Switch", "plecos", Green, "Heal for each enemy a lure burst hits.", n => $"{HookFx.BaitHealPer * n:0} each" ),
			S( SkillId.AbyssalBloom, hook, 1, 3, "Abyssal Bloom", "bloom", Lime, "The lure burst becomes a giant angler jaw that drags enemies in.", n => $"{HookFx.BloomDamage( n ):0} in {HookFx.BloomRadius:0.0} m", max: 3 ),
			// ---- Hook-Bot: core ----
			S( SkillId.ThickLine, hook, 2, 0, "Thick Line", "plating", Steel, "More max health.", n => $"+{SkillFx.PlatingPer * n:0}" ),
			S( SkillId.LongCast, hook, 2, 0, "Long Cast", "reach", Teal, "Longer grapple.", n => $"+{HookFx.LongCastPer * n:0} m" ),
			S( SkillId.Momentum, hook, 2, 1, "Momentum", "slipstream", Green, $"Speed boost for {HookFx.MomentumTime:0} s after a zip.", n => $"+{HookFx.MomentumPer * n:0.0} m/s" ),
			S( SkillId.BootStomp, hook, 2, 1, "Boot Stomp", "kickback", Orange, "Zipping into an enemy hurts it.", n => $"+{HookFx.StompPer * n:0}" ),
			S( SkillId.ReelRecharge, hook, 2, 2, "Reel Recharge", "quickcharge", Sky, "Cheaper grapple.", n => $"-{Pct( HookFx.RechargePer * n )}" ),
			S( SkillId.SeaDog, hook, 2, 2, "Sea Dog", "seadog", Gold, $"Kills within {HookFx.SeaDogTime:0} s of a zip heal you.", n => $"{HookFx.SeaDogPer * n:0}" ),
			S( SkillId.LeviathanPull, hook, 2, 3, "Leviathan Pull", "leviathan", Ink, $"Zips into enemies end in a slam. Enemies within {HookFx.LeviathanRadius:0} m get dragged in for half.", n => $"{HookFx.LeviathanDamage( n ):0}", max: 3 ),
			// ---- Pinball-Bot: Pinball Launcher ----
			S( SkillId.HeavySteel, pin, 0, 0, "Heavy Steel", "heavymetal", Steel, "Balls hit harder.", n => $"+{Pct( PinballFx.HeavySteelPer * n )}" ),
			S( SkillId.Rebound, pin, 0, 0, "Rebound", "ricochet", Red, $"Balls chain to more enemies (from {PinballFx.MaxEnemyHits}) and aim better.", n => $"{PinballFx.MaxEnemyHits + PinballFx.ReboundPer * n} enemies" ),
			S( SkillId.ExtraBall, pin, 0, 1, "Extra Ball", "deepmag", Steel, "More balls per load.", n => $"+{n}" ),
			S( SkillId.Bumper, pin, 0, 1, "Kicker", "bumper", Magenta, "Balls speed up off each enemy.", n => $"+{Pct( PinballFx.BumperGain - 1f + PinballFx.BumperPer * n )}" ),
			S( SkillId.Jackpot, pin, 0, 2, "Jackpot", "jackpot", Gold, "Balls hit harder for each enemy they already hit.", n => $"+{Pct( PinballFx.JackpotPer * n )} a hit" ),
			S( SkillId.SuperSpring, pin, 0, 2, "Super Spring", "spring", Gold, "Faster launch.", n => $"+{Pct( PinballFx.SpringPer * n )}" ),
			S( SkillId.Multiball, pin, 0, 3, "Multiball", "multiball", Magenta, "Balls split on their first hit. New ones deal 60%.", n => $"into {PinballFx.MultiballSplit( n ) + 1}", max: 3 ),
			// ---- Pinball-Bot: Pop Bumper ----
			S( SkillId.HardKick, pin, 1, 0, "Hard Kick", "kickback", Orange, "Bumper pops hit harder.", n => $"+{Pct( PinballFx.HardKickPer * n )}" ),
			S( SkillId.BigBumper, pin, 1, 0, "Big Bumper", "wideload", Teal, "Bumpers pop from further away.", n => $"+{Pct( PinballFx.BigBumperPer * n )}" ),
			S( SkillId.BrightLights, pin, 1, 1, "Bright Lights", "bulb", Gold, "Bumpers lure enemies from further, faster.", n => $"+{Pct( PinballFx.BrightLightsPer * n )}" ),
			S( SkillId.SteelPost, pin, 1, 1, "Steel Post", "plating", Steel, "Bumpers last longer and take more ball hits.", n => $"+{PinballFx.SteelPostHits * n} hits, +{PinballFx.SteelPostLife * n:0} s" ),
			S( SkillId.Rally, pin, 1, 2, "Rally", "combo", Magenta, "Balls hit harder each time a bumper kicks them.", n => $"+{Pct( PinballFx.RallyBonus + PinballFx.RallyPer * n )} a kick" ),
			S( SkillId.SpareBumper, pin, 1, 2, "Spare Bumper", "pockets", Sky, "Keep more bumpers down at once.", n => $"{PinballFx.BumperMax + n} bumpers", max: 3 ),
			S( SkillId.BumperLane, pin, 1, 3, "Bumper Lane", "electric", Violet, "Two bumpers link with a beam that zaps what crosses it.", n => $"{PinballFx.LaneDamage( n ):0} a zap", max: 3 ),
			// ---- Pinball-Bot: core ----
			S( SkillId.ChromePlating, pin, 2, 0, "Chrome Plating", "plating", Steel, "More max health.", n => $"+{SkillFx.PlatingPer * n:0}" ),
			S( SkillId.BumperGuard, pin, 2, 0, "Bumper Guard", "shield", Sky, "An energy shield that soaks hits before your health.", n => $"{PlayerPerks.ShieldFirst + PlayerPerks.ShieldPerStack * (n - 1):0} shield", perk: PerkKind.Shield ),
			S( SkillId.SpinUp, pin, 2, 1, "Spin Up", "slipstream", Green, "Faster roll.", n => $"+{Pct( PinballFx.SpinUpPer * n )}" ),
			S( SkillId.LongRoll, pin, 2, 1, "Long Roll", "lasting", Sky, "Longer roll.", n => $"+{PinballFx.LongRollPer * n:0.0} s" ),
			S( SkillId.Strike, pin, 2, 2, "Strike", "heavyhitter", Red, "Roll hits harder.", n => $"+{Pct( PinballFx.StrikePer * n )}" ),
			S( SkillId.TiltBonus, pin, 2, 2, "Tilt Bonus", "quickcharge", Gold, "Bowling enemies over refunds power.", n => $"{PinballFx.TiltPer * n:0} each" ),
			S( SkillId.HighScore, pin, 2, 3, "High Score", "highscore", Gold, $"Bowl {PinballFx.HighScoreNeeds}+ enemies in one roll for a blast and three pinballs.", n => $"{PinballFx.HighScoreDamage( n ):0}", max: 3 ),
			// ---- Eel-Bot: Arc Lance ----
			S( SkillId.Amperage, eel, 0, 0, "Amperage", "electric", Sky, "Stronger beam.", n => $"+{Pct( EelFx.AmperagePer * n )}" ),
			S( SkillId.LongLead, eel, 0, 0, "Long Lead", "reach", Teal, "Longer beam.", n => $"+{EelFx.LongLeadPer * n:0.0} m" ),
			S( SkillId.ForkedBolt, eel, 0, 1, "Forked Bolt", "chain", Violet, $"The beam arcs to more enemies (from {EelFx.Chains}).", n => $"{EelFx.Chains + EelFx.MoreChains( n )} enemies" ),
			S( SkillId.StaticBuild, eel, 0, 1, "Static Build", "quickcharge", Gold, "Charge builds faster on enemies.", n => $"+{Pct( EelFx.StaticPer * n )}" ),
			S( SkillId.BigBattery, eel, 0, 2, "Big Battery", "deepmag", Steel, "Bigger lance battery.", n => $"+{Pct( EelFx.BatteryPer * n )}" ),
			S( SkillId.Grounded, eel, 0, 2, "Grounded", "arcweld", Orange, "Stronger discharge (right click).", n => $"+{Pct( EelFx.GroundedPer * n )}" ),
			S( SkillId.ShockAndAwe, eel, 0, 3, "Shock and Awe", "overload", Sky, $"Fully charged enemies overload. Half to enemies within {EelFx.OverloadRadius:0} m, and it charges them.", n => $"{EelFx.OverloadDamage( n ):0}", max: 3 ),
			// ---- Eel-Bot: Capacitor Mine ----
			S( SkillId.Capacitance, eel, 1, 0, "Capacitance", "explosive", Red, "Harder mine blasts.", n => $"+{Pct( EelFx.CapacitancePer * n )}" ),
			S( SkillId.WideField, eel, 1, 0, "Wide Field", "magnetar", Violet, "Wider mine reach.", n => $"+{EelFx.FieldPer * n:0.0} m" ),
			S( SkillId.QuickPulse, eel, 1, 1, "Quick Pulse", "reload", Blue, "Mines zap more often.", n => $"+{Pct( EelFx.QuickPulsePer * n )}" ),
			S( SkillId.SpareCells, eel, 1, 1, "Spare Cells", "pockets", Steel, "Carry more mines.", n => $"+{n}" ),
			S( SkillId.Magnetic, eel, 1, 2, "Magnetic", "junkmagnet", Pink, "Mines pull enemies in.", n => $"{EelFx.MagneticPer * n:0.0} m/s" ),
			S( SkillId.Siphon, eel, 1, 2, "Siphon", "heal", Green, "Heal for each enemy a mine blast hits.", n => $"{EelFx.SiphonPer * n:0} each" ),
			S( SkillId.Thunderhead, eel, 1, 3, "Thunderhead", "thunderhead", Gold, $"Mine blasts call lightning on enemies within {EelFx.ThunderReach:0} m.", n => $"{EelFx.ThunderBolts( n )} bolts for {EelFx.ThunderDamage( n ):0}", max: 3 ),
			// ---- Eel-Bot: core ----
			S( SkillId.Insulation, eel, 2, 0, "Insulation", "plating", Steel, "More max health.", n => $"+{SkillFx.PlatingPer * n:0}" ),
			S( SkillId.Slippery, eel, 2, 0, "Slippery", "move", Green, "Move faster, with more stamina.", n => $"+{PlayerPerks.MoveSpeedPerStack * n:0.0} m/s, +{Pct( PlayerPerks.StaminaPerStack * n )}", perk: PerkKind.Move ),
			S( SkillId.FastCurrent, eel, 2, 1, "Fast Current", "jets", Sky, "Cheaper ride.", n => $"-{Pct( EelFx.FastCurrentPer * n )}" ),
			S( SkillId.LongCurrent, eel, 2, 1, "Long Current", "longlunge", Teal, "Longer ride.", n => $"+{EelFx.LongCurrentPer * n:0} m" ),
			S( SkillId.Galvanic, eel, 2, 2, "Galvanic", "polereversal", Violet, "The ride hits harder and charges what it goes through.", n => $"+{Pct( EelFx.GalvanicPer * n )}, +{EelFx.GalvanicChargePer * n:0} charge" ),
			S( SkillId.Rewire, eel, 2, 2, "Rewire", "slipstream", Gold, "Riding through enemies refunds power.", n => $"{EelFx.RechargeBackPer * n:0} each" ),
			S( SkillId.StormTrail, eel, 2, 3, "Storm Trail", "stormtrail", Sky, "The ride leaves a crackling storm trail.", n => $"{EelFx.StormDps( n ):0}/s for {EelFx.StormTime( n ):0} s", max: 3 ),
			// ---- Chef-Bot: Fish Fryer ----
			S( SkillId.HotOil, chef, 0, 0, "Hot Oil", "dragon", Orange, "Hotter fryer.", n => $"+{Pct( ChefFx.HotOilPer * n )}" ),
			S( SkillId.LongSpout, chef, 0, 0, "Long Spout", "reach", Teal, "Longer fryer reach.", n => $"+{ChefFx.LongSpoutPer * n:0.0} m" ),
			S( SkillId.QuickCook, chef, 0, 1, "Quick Cook", "firerate", Red, "Enemies cook faster.", n => $"+{Pct( ChefFx.QuickCookPer * n )}" ),
			S( SkillId.BigTank, chef, 0, 1, "Big Tank", "deepmag", Steel, "More fryer oil.", n => $"+{Pct( ChefFx.BigTankPer * n )}" ),
			S( SkillId.Seasoned, chef, 0, 2, "Seasoned", "gourmet", Pink, "Each cook stage adds more damage.", n => $"+{Pct( ChefFx.SeasonedPer * n )} a stage" ),
			S( SkillId.GreaseFire, chef, 0, 2, "Grease Fire", "afterburner", Orange, $"The fryer sets Well Done enemies on fire for {ChefFx.GreaseTime:0} s.", n => $"{ChefFx.GreasePer * n:0}/s" ),
			S( SkillId.Flambe, chef, 0, 3, "Flambé", "flambe", Red, $"Enemies that turn Well Done burst into flame. 60% to enemies within {ChefFx.FlambeRadius:0.0} m.", n => $"{ChefFx.FlambeDamage( n ):0}", max: 3 ),
			// ---- Chef-Bot: Meat Tenderiser ----
			S( SkillId.HeavyMallet, chef, 1, 0, "Heavy Mallet", "smash", Steel, "Mallet hits harder.", n => $"+{Pct( ChefFx.HeavyMalletPer * n )}" ),
			S( SkillId.QuickHands, chef, 1, 0, "Quick Hands", "reload", Blue, "Faster smashes.", n => $"-{Pct( ChefFx.QuickHandsPer * n )}" ),
			S( SkillId.Pancake, chef, 1, 1, "Pancake", "jiggle", Gold, "Longer smash stun.", n => $"+{ChefFx.PancakePer * n:0.0} s" ),
			S( SkillId.WideSwing, chef, 1, 1, "Wide Swing", "wideload", Orange, "Wider mallet swing.", n => $"+{Pct( ChefFx.WideSwingPer * n )}" ),
			S( SkillId.Tenderise, chef, 1, 2, "Tenderise", "limbripper", Pink, "Mallet hits cook enemies.", n => $"+{ChefFx.TenderisePer * n:0} cook" ),
			S( SkillId.ShortOrder, chef, 1, 2, "Short Order", "heal", Green, "Mallet hits heal you. More on Well Done.", n => $"{ChefFx.ShortOrderPer * n:0}" ),
			S( SkillId.ChefsKiss, chef, 1, 3, "Chef's Kiss", "chefskiss", Gold, "Well Done kills drop a meal for the team.", n => $"{ChefFx.MealHeal( n ):0} health", max: 3 ),
			// ---- Chef-Bot: core ----
			S( SkillId.Apron, chef, 2, 0, "Apron", "plating", Steel, "More max health.", n => $"+{SkillFx.PlatingPer * n:0}" ),
			S( SkillId.OvenMitts, chef, 2, 0, "Oven Mitts", "shield", Sky, "An energy shield that soaks hits before your health.", n => $"{PlayerPerks.ShieldFirst + PlayerPerks.ShieldPerStack * (n - 1):0} shield", perk: PerkKind.Shield ),
			S( SkillId.DriveThru, chef, 2, 1, "Drive Thru", "jets", Sky, "Cheaper food truck.", n => $"-{Pct( ChefFx.DriveThruPer * n )}" ),
			S( SkillId.RushHour, chef, 2, 1, "Rush Hour", "slipstream", Green, "Longer truck run.", n => $"+{Pct( ChefFx.RushHourPer * n )}" ),
			S( SkillId.RoadRage, chef, 2, 2, "Road Rage", "heavyhitter", Red, "The truck hits harder.", n => $"+{ChefFx.RoadRagePer * n:0}" ),
			S( SkillId.TipJar, chef, 2, 2, "Tip Jar", "jackpot", Gold, "Truck hits refund power.", n => $"{ChefFx.TipJarPer * n:0} each" ),
			S( SkillId.GreaseTrail, chef, 2, 3, "Grease Trail", "greasetrail", Orange, "The truck leaves burning oil.", n => $"{ChefFx.GreaseTrailDps( n ):0}/s for {ChefFx.GreaseTrailTime( n ):0} s", max: 3 ),
			// ---- Kraken-Bot: Octopus Gun (Brawler) ----
			S( SkillId.HeavyArm, kraken, 0, 0, "Heavy Arm", "smash", Red, "Grip slams hit harder.", n => $"+{Pct( KrakenFx.HeavyArmPer * n )}" ),
			S( SkillId.LongReach, kraken, 0, 0, "Long Reach", "reach", Teal, "The grip reaches farther.", n => $"+{KrakenFx.LongReachPer * n:0.#} m (from {KrakenFx.GripRange:0} m)" ),
			S( SkillId.BowlingAlley, kraken, 0, 1, "Bowling Alley", "wreckingball", Gold, "Slammed enemies skid farther and bowl over others harder.", n => $"+{Pct( KrakenFx.BowlingAlleyPer * n )}, {Pct( KrakenFx.BowlingKnockPer * n )} farther" ),
			S( SkillId.DeepRoots, kraken, 0, 1, "Deep Roots", "geyser", Sky, "Bigger eruptions.", n => $"+{KrakenFx.DeepRootsPer * n:0.0} m" ),
			S( SkillId.HeavyStakes, kraken, 0, 2, "Heavy Stakes", "heavyhitter", Pink, "Stronger eruptions.", n => $"+{Pct( KrakenFx.HeavyStakesPer * n )}" ),
			S( SkillId.Aftershock, kraken, 0, 2, "Aftershock", "upheaval", Orange, $"Eruptions burst again {KrakenFx.AftershockDelay:0.0} s later.", n => $"{Pct( KrakenFx.AftershockShare + KrakenFx.AftershockPer * n )} damage" ),
			S( SkillId.Squeezin, kraken, 0, 3, "Squeezin'", "towline", Ink, "Eruption tentacles grab enemies and crush them, then erupt.", n => $"{KrakenFx.SqueezeHold + KrakenFx.SqueezeHoldPer * (n - 1):0.#} s, up to {KrakenFx.CrushMax * (1f + KrakenFx.CrushPer * (n - 1)):0}/s", max: 3 ),
			// ---- Kraken-Bot: Siphon Gun (Leech, 12/11) ----
			S( SkillId.DeepSuckers, kraken, 1, 0, "Deep Suckers", "sucker", Red, "Suckers drain faster.", n => $"+{Pct( SiphonFx.DeepSuckersPer * n )} (from {SiphonFx.Drain:0}/s)" ),
			S( SkillId.BigDrum, kraken, 1, 0, "Big Drum", "deepmag", Steel, "More darts a drum.", n => $"+{n} (from {SiphonFx.Drum})" ),
			S( SkillId.Bloodthirst, kraken, 1, 1, "Bloodthirst", "heal", Green, $"More of the drain heals you (up to {SiphonFx.HealCap:0} a second).", n => $"{Pct( SiphonFx.HealShare + SiphonFx.BloodthirstPer * n )} of it" ),
			S( SkillId.BarbedSuckers, kraken, 1, 1, "Barbed Suckers", "barbed", Pink, "Ripping suckers out hurts more.", n => $"+{Pct( SiphonFx.BarbedPer * n )} (from {SiphonFx.RipDamage:0} each)" ),
			S( SkillId.SpreadingSuckers, kraken, 1, 2, "Spreading Suckers", "suckerspread", Lime, "A sucker on a dying enemy jumps to the nearest one.", n => $"{SiphonFx.SpreadRange( n ):0} m", max: 3 ),
			S( SkillId.Yank, kraken, 1, 2, "Yank", "towline", Sky, "Ripping pulls enemies harder toward you.", n => $"+{Pct( SiphonFx.YankPer * n )}" ),
			S( SkillId.FeedingFrenzy, kraken, 1, 3, "Feeding Frenzy", "frenzy", Gold, $"Ripping {SiphonFx.FrenzyNeeds} or more suckers at once heals you to full.", n => $"{SiphonFx.FrenzyCooldown( n ):0} s cooldown", max: 3 ),
			// ---- Kraken-Bot: core (Abyss) ----
			S( SkillId.LongLeap, kraken, 2, 0, "Long Leap", "spring", Green, "Longer vault.", n => $"+{Pct( KrakenFx.LongLeapPer * n )}" ),
			S( SkillId.QuickRecoil, kraken, 2, 0, "Quick Recoil", "jets", Sky, "Cheaper vault.", n => $"-{Pct( KrakenFx.QuickRecoilPer * n )}" ),
			S( SkillId.CrashLanding, kraken, 2, 1, "Crash Landing", "softlanding", Orange, "Vault landings slam and toss small enemies.", n => $"{KrakenFx.CrashDamage( n ):0} in {KrakenFx.CrashRadius:0.0} m" ),
			S( SkillId.ThickHide, kraken, 2, 1, "Thick Hide", "plating", Steel, "More max health.", n => $"+{SkillFx.PlatingPer * n:0}" ),
			S( SkillId.DoubleJump, kraken, 2, 2, "Double Jump", "sealegs", Teal, $"Vault again in midair, {Pct( KrakenFx.AirVaultDiscount )} cheaper.", n => $"{n} extra", max: 3 ),
			S( SkillId.BottomFeeder, kraken, 2, 2, "Bottom Feeder", "bottomfeeder", Red, $"Vault landings stick a sucker on every enemy close by.", n => $"in {SiphonFx.FeederRadius( n ):0.0} m", max: 3 ),
			S( SkillId.CallOfTheDeep, kraken, 2, 3, "Call of the Deep", "kraken", Violet, $"Vaults call a giant tentacle that slams where you land ({KrakenFx.CallCooldown:0} s cooldown).", n => $"{KrakenFx.CallDamage( n ):0} in {KrakenFx.CallRadius:0.0} m", max: 3 ),
			// ---- Captain-Bot: Anchor Flail (Kraken-Bot's until 12/11, user's ask: every point moved over) ----
			S( SkillId.IronWeight, captain, 1, 0, "Iron Weight", "cannonball", Steel, "Anchor hits harder.", n => $"+{Pct( KrakenFx.IronWeightPer * n )}" ),
			S( SkillId.LongChain, captain, 1, 0, "Long Chain", "chain", Teal, "Longer cast, bigger anchor swing.", n => $"+{KrakenFx.LongChainPer * n:0} m, +{Pct( KrakenFx.SwingBoxBase - 1f + KrakenFx.LongChainSwingPer * n )} hit box" ),
			S( SkillId.Broadside, captain, 1, 1, "Broadside", "heavyhitter", Orange, "Wider swing, more knockback.", n => $"+{KrakenFx.BroadsidePer * n:0}°, +{Pct( KrakenFx.BroadsideKnockPer * n )}" ),
			S( SkillId.QuickHaul, captain, 1, 1, "Quick Haul", "quickcharge", Blue, "Faster swing and cast.", n => $"-{Pct( KrakenFx.QuickHaulPer * n )}" ),
			S( SkillId.BarnacleCrust, captain, 1, 2, "Tetanus Bleed", "barbed", Lime, $"Anchor hits give enemies a rusty bleed ({KrakenFx.BarnacleTime:0} s, +{KrakenFx.BarnacleTimePer:0.0} s a rank).", n => $"{KrakenFx.BarnaclePer * n:0}/s, {KrakenFx.BarnacleTimeAt( n ):0.0} s" ),
			S( SkillId.AnchorUndertow, captain, 1, 2, "Undertow", "undertow", Sky, "The cast drags what it hits back with it.", n => $"{Pct( KrakenFx.UndertowPull( n ) )} pull" ),
			S( SkillId.SunkenShip, captain, 1, 3, "Sunken Ship", "leviathan", Gold, $"Right click slams the anchor down where you aim ({KrakenFx.SinkCooldown:0} s cooldown).", n => $"{KrakenFx.SinkDamage( n ):0} in {KrakenFx.SinkRadius:0} m", max: 3 ),
			// ---- Captain-Bot: Chain Shot ----
			S( SkillId.HeavyShot, captain, 0, 0, "Heavy Shot", "cannonball", Steel, "Each ball hits harder.", n => $"+{Pct( CaptainFx.HeavyShotPer * n )}" ),
			S( SkillId.PowderMonkey, captain, 0, 0, "Powder Monkey", "reload", Blue, "Faster loading and reloads.", n => $"-{Pct( CaptainFx.PowderMonkeyPer * n )}" ),
			S( SkillId.LongTether, captain, 0, 1, "Long Tether", "chain", Teal, "The second ball reaches farther for its target.", n => $"{CaptainFx.TetherReach( n ):0.#} m (from {CaptainFx.TetherReach( 0 ):0} m)" ),
			S( SkillId.HogTied, captain, 0, 1, "Hog-Tied", "bola", Orange, "The chain ties up the enemies it joins.", n => $"held {CaptainFx.HogTiedTime( n ):0.00} s" ),
			S( SkillId.PowderKeg, captain, 0, 2, "Powder Keg", "explosive", Red, "Each ball explodes where it hits.", n => $"{CaptainFx.KegDamage( n ):0} in {CaptainFx.KegRadius:0.0} m" ),
			S( SkillId.SkipShot, captain, 0, 2, "Skip Shot", "ricochet", Sky, $"The pair skips on to more enemies ({Pct( CaptainFx.SkipShare )} damage a skip).", n => $"{n} more", max: 3 ),
			S( SkillId.Cannonade, captain, 0, 3, "Cannonade", "cannonade", Gold, "Every few shots fires a fan of three chain shots.", n => $"every {CaptainFx.CannonadeEvery( n )} shots", max: 3 ),
			// ---- Captain-Bot: core (Admiralty) ----
			S( SkillId.DeepDraft, captain, 2, 0, "Deep Draft", "anchordrop", Steel, "Drop Anchor slams harder.", n => $"+{Pct( CaptainFx.DeepDraftPer * n )}" ),
			S( SkillId.BrassButtons, captain, 2, 0, "Brass Buttons", "buttons", Gold, "More max health.", n => $"+{SkillFx.PlatingPer * n:0}" ),
			S( SkillId.ManOverboard, captain, 2, 1, "Man Overboard", "upheaval", Orange, "The slam throws enemies higher and they land dazed.", n => $"+{Pct( CaptainFx.OverboardPer * n )}, {CaptainFx.OverboardDaze( n ):0.0} s" ),
			S( SkillId.QuickMoor, captain, 2, 1, "Quick Moor", "quickcharge", Sky, "Drop Anchor costs less power.", n => $"-{Pct( CaptainFx.QuickMoorPer * n )}" ),
			S( SkillId.Anchored, captain, 2, 2, "Anchored", "shield", Blue, "Take less damage while swinging the anchor.", n => $"-{Pct( KrakenFx.AnchoredPer * n )}" ),
			S( SkillId.ShipsBell, captain, 2, 2, "Ship's Bell", "bell", Teal, "The plunge rings a bell that drags enemies to where you land.", n => $"from {CaptainFx.BellRange( n ):0} m" ),
			S( SkillId.FireAtWill, captain, 2, 3, "Fire at Will", "broadside", Red, "Each Drop Anchor fires chain shots at the nearest enemies.", n => $"{n} shot{(n > 1 ? "s" : "")}", max: 3 ),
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
