using Godot;

/// <summary>
/// The playable robots. Each has its own weapons and its own mouse 4 move; both swing the axe. Rocket-Bot (id rambot)
/// has the rifle, shotgun and Rocket Launcher and the charged surge. Vac-Bot carries the Gore Vac and the Bubble Cannon
/// and blinks with a reverse-thrust burst instead. Hook-Bot harpoons enemies in to its hook hand, lures them to a lantern
/// and grapples about; Eel-Bot charges them up with a chaining beam and cashes it in; Chef-Bot fries them Well Done and
/// mallets them; Pinball-Bot bounces steel balls and flips them. Picked at the dock before the dive (ClassPicker),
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
	/// <summary> Mouse 4 turns you into a bolt along the aim, through enemies (Eel-Bot, `JetpackDash.cs`). </summary>
	public bool Ride;
	/// <summary> Mouse 4 charges along the ground on a serving cart (Chef-Bot, `JetpackDash.cs`). </summary>
	public bool Truck;
	/// <summary> Mouse 4 curls you into a ball that bowls enemies over (Pinball-Bot). </summary>
	public bool Roll;
	/// <summary> Kraken-Bot: mouse 4 is a tentacle vault (JetpackKraken.cs). </summary>
	public bool Vault;
	/// <summary> Captain-Bot: mouse 4 drops anchor, a plunge to the floor that slams (JetpackCaptain.cs). </summary>
	public bool DropAnchor;
	/// <summary> Mouse 4 is a tap move of its own, not the charged surge. </summary>
	public bool OwnMove => Blink || Grapple || Ride || Truck || Roll || Vault || DropAnchor;
	public Func<PlayerWeapon[]> Kit;

	public static readonly RobotClass RamBot = new()
	{
		Id = "rambot", Name = "Rocket-Bot" /* was Ram-Bot; the id stays for saves (user's ask 12/4) */, Tagline = "Blast off.",
		Weapons = "Rifle, Shotgun, Rocket Launcher", Movement = "Charged surge: hold mouse 4, let go to ram through enemies. Rocket jump: a rocket at your feet throws you",
		Tint = new Color( 0.3f, 0.85f, 1f ), BaseHealth = 175f /* user's ask */, Paint = "Rocket" /* matches the Aviator look, 12/11 */,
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
		Melee = "Trident thrust (2x axe reach), shield blocks " + (int)(PlayerWeapon.BlockShare * 100f) + "% (right click)",
		Tint = new Color( 0.12f, 0.75f, 0.72f ), BaseHealth = 230f /* user's ask */, Paint = "Trident",
		Kit = () => new[] { PlayerWeapon.Trident( 1 ), PlayerWeapon.TridentSpear( 2 ) },
	};

	public static readonly RobotClass HookBot = new()
	{
		Id = "hookbot", Name = "Hook-Bot", Tagline = "Reel 'em in.",
		Weapons = "4 Barrel Harpoon & Hook Hand, Lantern Lure", Movement = "Grapple zip: tap mouse 4 to cast a line and zip to where it bites (an enemy gets a boot)",
		Melee = "A pirate hook for a left hand: left click slashes; keep clicking to slash, backhand, then hook one in and yank it to you. Right click fires a harpoon that reels them in",
		Tint = new Color( 1f, 0.58f, 0.2f ), BaseHealth = 250f, Paint = "Hook", Grapple = true,
		Kit = () => new[] { PlayerWeapon.HarpoonShotgun( 1 ), PlayerWeapon.LanternLure( 2 ) },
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
		Weapons = "Pinball Launcher, Pop Bumper", Movement = "Roll: tap mouse 4 to curl into a ball and bowl enemies over",
		Tint = new Color( 1f, 0.35f, 0.88f ), BaseHealth = 175f, Paint = "Pinball", Roll = true,
		Kit = () => new[] { PlayerWeapon.PinballLauncher( 1 ), PlayerWeapon.PopBumpers( 2 ) },
	};

	public static readonly RobotClass KrakenBot = new()
	{
		Id = "krakenbot", Name = "Kraken-Bot", Tagline = "Release me.",
		Weapons = "Octopus Gun, Siphon Gun", Movement = "Tentacle Vault: tap mouse 4 to fling yourself forward off a tentacle",
		// 12/11 (user's ask): the Anchor Flail went to Captain-Bot, the Siphon Gun is slot 2, health a little lower (was 250).
		Tint = new Color( 0.62f, 0.16f, 0.24f ), BaseHealth = 225f, Paint = "Kraken", Vault = true,
		Kit = () => new[] { PlayerWeapon.OctopusGun( 1 ), PlayerWeapon.SiphonGun( 2 ) },
	};

	/// <summary> Captain-Bot (user's ask 12/11): the Chain Shot cannon and the Anchor Flail (from Kraken-Bot), drops anchor on mouse 4. </summary>
	public static readonly RobotClass CaptainBot = new()
	{
		Id = "captainbot", Name = "Captain-Bot", Tagline = "All hands on deck.",
		Weapons = "Chain Shot Cannon, Anchor Flail", Movement = "Drop Anchor: tap mouse 4 to hop and plunge, slamming down on whatever is below",
		Tint = new Color( 0.95f, 0.75f, 0.25f ), BaseHealth = 225f, Paint = "Captain", DropAnchor = true,
		Kit = () => new[] { PlayerWeapon.ChainCannon( 1 ), PlayerWeapon.AnchorFlail( 2 ) },
	};

	// An unknown saved pick (a cut robot) falls back to Rocket-Bot.
	public static readonly RobotClass[] All = { RamBot, VacBot, TridentBot, HookBot, PinballBot, EelBot, ChefBot, KrakenBot, CaptainBot };

	public static RobotClass Find( string id )
	{
		id = RobotLooks.RobotOf( id );   // a player sent online with its look ("rambot/Aviator")
		return string.Equals( id, "plungerbot", StringComparison.OrdinalIgnoreCase ) ? EelBot : All.FirstOrDefault( c => string.Equals( c.Id, id, StringComparison.OrdinalIgnoreCase ) || string.Equals( c.Name, id, StringComparison.OrdinalIgnoreCase ) ) ?? RamBot;
	}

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
