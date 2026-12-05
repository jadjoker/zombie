using Godot;

/// <summary>
/// The playable robots. Each has its own weapons and its own mouse 4 move; both swing the axe. Ram-Bot is the
/// original kit (rifle, shotgun, the charged surge that rams through enemies). Vac-Bot carries the Gore Vac and the
/// Bubble Cannon and blinks with a reverse-thrust burst instead. Hook-Bot harpoons enemies in to its cutlass, lures them to a lantern and grapples about; Coral-Bot
/// encrusts them in coral, plants turrets and walls, and burrows. Magnet-Bot balls up scrap and smashes tagged enemies
/// together; Eel-Bot charges them up with a chaining beam and cashes it in; Chef-Bot fries them Well Done and mallets them; Pinball-Bot bounces steel balls and flips them. Picked at the dock before the dive (ClassPicker),
/// or any time in the dev menu; saved with the settings (`game/robot_class`); `--class <name>` forces one.
/// Buy stations only sell what fits the robot (`Sells`): the trident and Gore Vac stations are for nobody now.
/// </summary>
public sealed class RobotClass
{
	public string Id, Name, Tagline, Weapons, Movement, Melee = "Axe";
	/// <summary> Health at the start of a run (upgrades add to it). </summary>
	public float BaseHealth = 100f;
	/// <summary> How fast its power (the mouse 4 bar) refills, as a share of the usual. </summary>
	public float RechargeScale = 1f;
	/// <summary> The paint job its body wears (PlayerRig), whatever skin is picked in the dev menu; null keeps that skin. </summary>
	public string Paint;
	public Color Tint;
	/// <summary> Mouse 4 is the quick reverse-thrust blink (Jetpack) instead of the charged surge. </summary>
	public bool Blink;
	/// <summary> Mouse 4 casts a grapple line and zips you along it (Hook-Bot, `JetpackMoves.cs`). </summary>
	public bool Grapple;
	/// <summary> Mouse 4 digs you into the sand and erupts (Coral-Bot, `JetpackMoves.cs`). </summary>
	public bool Burrow;
	/// <summary> Mouse 4 bounces you up as a blob of jelly to splat down on enemies (Goo-Bot, `JetpackGoo.cs`). </summary>
	public bool Splat;
	/// <summary> Mouse 4 turns you into a bolt along the aim, through enemies (Eel-Bot, `JetpackDash.cs`). </summary>
	public bool Ride;
	/// <summary> Mouse 4 charges along the ground on a serving cart (Chef-Bot, `JetpackDash.cs`). </summary>
	public bool Truck;
	/// <summary> Mouse 4 curls you into a ball that bowls enemies over (Pinball-Bot). </summary>
	public bool Roll;
	/// <summary> Mouse 4 is a tap move of its own, not the charged surge. </summary>
	/// <summary> Kraken-Bot: mouse 4 is a tentacle vault (JetpackKraken.cs). </summary>
	public bool Vault;
	public bool OwnMove => Blink || Grapple || Burrow || Splat || Ride || Truck || Roll || Vault;
	public Func<PlayerWeapon[]> Kit;

	public static readonly RobotClass RamBot = new()
	{
		Id = "rambot", Name = "Rocket-Bot" /* was Ram-Bot; the id stays for saves (user's ask 12/4) */, Tagline = "Blast off.",
		Weapons = "Rifle, Shotgun, Rocket Launcher", Movement = "Charged surge: hold mouse 4, let go to ram through enemies. Rocket jump: a rocket at your feet throws you",
		Tint = new Color( 0.3f, 0.85f, 1f ), BaseHealth = 175f /* user's ask */,
		// The rocket jump robot (user's ask 12/4): the rifle and shotgun stay, the Rocket Launcher is slot 3 (RocketBot.cs).
		Kit = () => new[] { PlayerWeapon.Rifle(), PlayerWeapon.Shotgun(), PlayerWeapon.RocketLauncher( 3 ) },
	};

	public static readonly RobotClass VacBot = new()
	{
		Id = "vacbot", Name = "Vac-Bot", Tagline = "Suck it up. Spit it back.",
		Weapons = "Gore Vac, Bubble Cannon", Movement = "Reverse-thrust blink: tap mouse 4 to burst the way you move (gunk goes further)",
		Tint = new Color( 0.55f, 1f, 0.25f ), Blink = true, Paint = "Vac", BaseHealth = 175f /* user's ask */,
		Kit = () => new[] { PlayerWeapon.GoreVac( 1 ), PlayerWeapon.BubbleCannon( 2 ) },
	};

	public static readonly RobotClass TridentBot = new()
	{
		Id = "tridentbot", Name = "Trident-Bot", Tagline = "Hold the line. Skewer what crosses it.",
		Weapons = "Trident Shooter, Trident & Shield", Movement = "Charged surge: hold mouse 4, let go to ram through enemies",
		Melee = "Trident thrust (2x axe reach), shield blocks 65% (right click)",
		Tint = new Color( 0.12f, 0.75f, 0.72f ), BaseHealth = 230f /* user's ask */, Paint = "Trident",
		Kit = () => new[] { PlayerWeapon.Trident( 1 ), PlayerWeapon.TridentSpear( 2 ) },
	};

	public static readonly RobotClass HookBot = new()
	{
		Id = "hookbot", Name = "Hook-Bot", Tagline = "Reel 'em in.",
		Weapons = "4 Barrel Harpoon & Cutlass, Lantern Lure", Movement = "Grapple zip: tap mouse 4 to cast a line and zip to where it bites (an enemy gets a boot)",
		Melee = "Cutlass in the left hand: left click swipes; keep clicking to swipe, swipe back, jab. Right click fires a harpoon that reels them in",
		Tint = new Color( 1f, 0.58f, 0.2f ), BaseHealth = 250f, Paint = "Hook", Grapple = true,
		Kit = () => new[] { PlayerWeapon.HarpoonShotgun( 1 ), PlayerWeapon.LanternLure( 2 ) },
	};

	public static readonly RobotClass CoralBot = new()
	{
		Id = "coralbot", Name = "Coral-Bot", Tagline = "Grow the reef. Hold the reef.",
		Weapons = "Spine Gun, Reef Seeds", Movement = "Burrow: tap mouse 4 on the ground to dig in (untouchable, fast), tap again or wait to erupt",
		Tint = new Color( 1f, 0.45f, 0.52f ), BaseHealth = 200f, Paint = "Coral", Burrow = true,
		Kit = () => new[] { PlayerWeapon.SpineGun( 1 ), PlayerWeapon.ReefSeeds( 2 ) },
	};

	public static readonly RobotClass GooBot = new()
	{
		Id = "goobot", Name = "Goo-Bot", Tagline = "Stick around. Then pop.",
		Weapons = "Goo Gun, Golem Launcher", Movement = "Splat jump: tap mouse 4 to bounce up, then slam down, taking swimmers down with you in a wave of goo",
		Melee = "Axe. Goo Gun: hold left click to spray goo, right click sets off all of it",
		Tint = new Color( 0.7f, 0.3f, 1f ), BaseHealth = 175f, Paint = "Goo", Splat = true, RechargeScale = 0.9f /* 10% slower, user's ask */,
		Kit = () => new[] { PlayerWeapon.GooGun( 1 ), PlayerWeapon.GolemLauncher( 2 ) },
	};

	public static readonly RobotClass EelBot = new()
	{
		Id = "eelbot", Name = "Eel-Bot", Tagline = "Charge them up. Cash them in.",
		Weapons = "Arc Lance, Capacitor Mine", Movement = "Ride the Current: tap mouse 4 to become a bolt and zip along your aim, through every enemy in the way",
		Melee = "Axe. Arc Lance: hold left click for a chaining beam, right click discharges every enemy you charged",
		Tint = new Color( 0.45f, 0.85f, 1f ), BaseHealth = 200f, Paint = "Eel", Ride = true,
		Kit = () => new[] { PlayerWeapon.ArcLance( 1 ), PlayerWeapon.CapacitorMines( 2 ) },
	};

	public static readonly RobotClass ChefBot = new()
	{
		Id = "chefbot", Name = "Chef-Bot", Tagline = "Order up.",
		Weapons = "Fish Fryer, Meat Tenderiser", Movement = "Food Truck: tap mouse 4 to charge along the ground on a serving cart, bowling enemies over",
		Melee = "Meat Tenderiser: left click smashes, right click flips them up",
		Tint = new Color( 1f, 0.62f, 0.15f ), BaseHealth = 225f, Paint = "Chef", Truck = true,
		Kit = () => new[] { PlayerWeapon.FishFryer( 1 ), PlayerWeapon.MeatTenderiser( 2 ) },
	};

	public static readonly RobotClass PinballBot = new()
	{
		Id = "pinballbot", Name = "Pinball-Bot", Tagline = "Tilt the odds.",
		Weapons = "Pinball Launcher, Flipper Arms", Movement = "Roll: tap mouse 4 to curl into a ball and bowl enemies over",
		Tint = new Color( 1f, 0.35f, 0.88f ), BaseHealth = 175f, Paint = "Pinball", Roll = true,
		Kit = () => new[] { PlayerWeapon.PinballLauncher( 1 ), PlayerWeapon.FlipperArms( 2 ) },
	};

	public static readonly RobotClass KrakenBot = new()
	{
		Id = "krakenbot", Name = "Kraken-Bot", Tagline = "Release me.",
		Weapons = "Octopus Gun, Anchor Flail", Movement = "Tentacle Vault: tap mouse 4 to fling yourself forward off a tentacle",
		Tint = new Color( 0.62f, 0.16f, 0.24f ), BaseHealth = 250f, Paint = "Kraken", Vault = true,
		Kit = () => new[] { PlayerWeapon.OctopusGun( 1 ), PlayerWeapon.AnchorFlail( 2 ) },
	};

	// Coral-Bot and Goo-Bot are cut from the roster (user's ask 12/4): their kits still build, for the old tests, but
	// nobody can pick them, and a saved pick of either falls back to Ram-Bot.
	public static readonly RobotClass[] All = { RamBot, VacBot, TridentBot, HookBot, PinballBot, EelBot, ChefBot, KrakenBot };

	public static RobotClass Find( string id ) => string.Equals( id, "plungerbot", StringComparison.OrdinalIgnoreCase ) ? EelBot : All.FirstOrDefault( c => string.Equals( c.Id, id, StringComparison.OrdinalIgnoreCase ) || string.Equals( c.Name, id, StringComparison.OrdinalIgnoreCase ) ) ?? RamBot;

	/// <summary> The robot being played. </summary>
	public static RobotClass Current => Find( GameSettings.RobotClass );

	/// <summary> Fires after a robot is picked and its kit handed out. </summary>
	public static event Action Changed;

	/// <summary> Whether a buy station is for this robot. Weapons come with the robot, so no robot buys a weapon. </summary>
	public static bool Sells( BuyStationKind kind ) => kind is not (BuyStationKind.Trident or BuyStationKind.GoreVac);

	/// <summary> Picks a robot and gives the player its weapons in place of the old ones (damage upgrades are kept). </summary>
	public static void Pick( RobotClass robot, PlayerController player = null )
	{
		GameSettings.RobotClass = robot.Id;
		GameSettings.Save();
		if ( player is not null && IsInstanceValid( player ) ) player.GetNodeOrNull<WeaponInventory>( "WeaponInventory" )?.Replace( robot.Kit() );
		Changed?.Invoke();
	}

	static bool IsInstanceValid( GodotObject o ) => GodotObject.IsInstanceValid( o );
}
