using Godot;

/// <summary> The Chef-Bot's numbers (the base kit and what one skill point does). </summary>
public static class ChefFx
{
	// The Fish Fryer: a short spray of hot oil in a cone; everything in it cooks (Rare, Medium, Well Done).
	public const float TickTime = 0.1f, FryDamage = 8.5f, FryReach = 7.2f, FryCone = 12f, CookPerTick = 5f;
	public const float CookMax = 100f, RareAt = 30f, MediumAt = 65f, CookHold = 3f, CookDecay = 6f;
	public static readonly float[] StageBonus = { 0f, 0.10f, 0.20f, 0.35f };
	public const float HotOilPer = 0.1f, LongSpoutPer = 0.6f, QuickCookPer = 0.1f, BigTankPer = 0.2f, SeasonedPer = 0.05f, GreasePer = 5f, GreaseTime = 3f;
	public static float FlambeDamage( int n ) => 50f + 35f * n;
	public const float FlambeRadius = 3.5f, FlambeCook = 40f;
	// The Meat Tenderiser: left click smashes, right click flips them up with the spatula end.
	// 12/4 (user's ask): a giant mallet 6 times the old one, held one-handed at the end of its handle, coming down onto the
	// crosshair; the hit box is what is seen: out to the head (`MalletReach`), as wide as the head (`MalletRadius`,
	// `MalletArc`) and fanned up the way it comes down (`MalletPitchUp`, `MalletPitchDown`).
	public const float MalletHeadAt = 90f, MalletPitchUp = 36f, MalletPitchDown = 10f, MalletRest = 0.5f, MalletWound = 1.2f, MalletHit = -0.04f;
	// The handle runs through the fist like a gun grip (12/4: it was a fat rod over the hand): from the grip's middle, raked
	// `MalletRake` degrees forward off straight up in gun space, `MalletHandle` inches thick (about a gun grip).
	public const float MalletRake = 16f, MalletHandle = 1.05f;
	public static readonly Vector3 MalletGrip = new( -0.6f, 0f, -3.8f );
	/// <summary> Gun space: the handle's line (local +X, up through the fist) and the face's back (local +Z). </summary>
	public static Basis MalletAxes => new( new Vector3( 0f, 1f, 0f ), MathX.Rad( MalletRake ) - MathF.PI * 0.5f );
	/// <summary> How far the handle points above the gun's forward (radians); third person turns it down by this. </summary>
	public static float MalletTilt => MathF.PI * 0.5f - MathX.Rad( MalletRake );
	public const float MalletDamage = 93.5f, MalletReach = 3.2f, MalletRadius = 0.5f, MalletArc = 16f, MalletCooldown = 0.85f, MalletWindUp = 0.18f, MalletStun = 0.5f;
	public const float FlipDamage = 45f, FlipCooldown = 1.4f, FlipStun = 1.2f, FlipLift = 2.4f;
	public const float HeavyMalletPer = 0.1f, QuickHandsPer = 0.05f, PancakePer = 0.1f, WideSwingPer = 0.04f, TenderisePer = 10f, ShortOrderPer = 2f;
	public static float MealHeal( int n ) => 15f + 10f * n;
	public const float MealLife = 10f, MealReach = 1.6f;
	// The Food Truck (mouse 4): a charge along the ground on a serving cart.
	// 12/12 (user's ask): once per full bar (it cost 45 and could be used three times running), 2.8 s long, steered with
	// left and right at `TruckTurn` degrees a second.
	public const float TruckTurn = 100f;
	public const float TruckCost = 100f, TruckTime = 2.8f, TruckSpeed = 15f, TruckDamage = 70f, TruckWidth = 1.5f, TruckShove = 2.5f, TruckStun = 0.6f;
	public const float DriveThruPer = 0.1f, RushHourPer = 0.12f, RoadRagePer = 15f, TipJarPer = 3f;
	public static float GreaseTrailTime( int n ) => 2f + n;
	public static float GreaseTrailDps( int n ) => 15f + 10f * n;
	// The Fish Fryer's right click (12/12, user's ask): a hot oil "noob tube" jar for `OilBombCost` ammo (ChefOilBomb.cs).
	public const int OilBombCost = 40;
	public const float OilBombSpeed = 22f, OilBombLoft = 3f, OilBombGravity = 9f, OilBombFuse = 3f, OilBombCooldown = 0.8f;
	public const float OilBombDamage = 110f, OilBombRadius = 4f, OilBombCook = 50f, OilBombBurn = 15f, OilBombBurnTime = 4f;

	public static readonly Color Oil = new( 1f, 0.62f, 0.15f ), Flame = new( 1f, 0.38f, 0.08f ), Steel = new( 0.82f, 0.84f, 0.88f ), Apron = new( 0.95f, 0.95f, 0.92f ), Check = new( 0.8f, 0.12f, 0.14f ), Wood = new( 0.62f, 0.42f, 0.22f );

	/// <summary> Tests: how often each thing happened. </summary>
	public static int Ticks, Fried, WellDone, Flambes, Smashes, Flips, MalletHits, Meals, Eaten, Trucks, TruckHits, OilBombs, OilBlasts, OilBombHits;
}

/// <summary>
/// How cooked each enemy is (Chef-Bot): the fryer and Tenderise raise it to `CookMax`; it holds `CookHold` after the
/// last heat, then cools. Its stage (Rare, Medium, Well Done) makes the chef's own blows land harder. A Well Done
/// enemy the chef kills drops a meal with Chef's Kiss (sent to every machine, each robot eats its own).
/// </summary>
public partial class ChefCook : Node
{
	sealed class Entry { public float Amount; public PlayerController Owner; public double Heated; public bool Flambed; public float Steam; }
	static readonly Dictionary<Creature, Entry> cooks = new();
	static ChefCook driver;
	static double lastDing = -9;

	public static float Of( Creature c ) => c is not null && cooks.TryGetValue( c, out var e ) ? e.Amount : 0f;
	public static int Stage( Creature c ) => Of( c ) is var a && a >= ChefFx.CookMax ? 3 : a >= ChefFx.MediumAt ? 2 : a >= ChefFx.RareAt ? 1 : 0;
	public static string StageName( int s ) => s switch { 3 => "WELL DONE", 2 => "MEDIUM", 1 => "RARE", _ => "" };

	/// <summary> What the chef's blows on this enemy are multiplied by. </summary>
	public static float Scale( PlayerController chef, Creature c )
	{
		var s = Stage( c );
		return s == 0 ? 1f : 1f + ChefFx.StageBonus[s] + ChefFx.SeasonedPer * Skills.Rank( chef, SkillId.Seasoned ) * s;
	}

	/// <summary> Cooks an enemy. `ding`: ring the kitchen timer on a new stage (not under the fryer's sizzle, user's ask 12/4; Tenderise and Flambé still ring). </summary>
	public static void Heat( Creature c, float amount, PlayerController owner, bool ding = true )
	{
		if ( c is null || c.IsDead || amount <= 0f ) return;
		Ensure( owner );
		if ( !cooks.TryGetValue( c, out var e ) ) cooks[c] = e = new Entry();
		var before = Stage( c );
		e.Amount = MathF.Min( ChefFx.CookMax, e.Amount + amount * (1f + ChefFx.QuickCookPer * Skills.Rank( owner, SkillId.QuickCook )) );
		e.Owner = owner;
		e.Heated = Clock.Now;
		var after = Stage( c );
		if ( after > before )
		{
			PinballPopup.Show( SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up ) + Vector3.Up * 0.8f, StageName( after ), after == 3 ? ChefFx.Flame : ChefFx.Oil, 0.7f + 0.15f * after );
			if ( ding && (Clock.Now - lastDing > 0.12 || after == 3 && Clock.Now - lastDing > 0.05) )   // a crowd cooking at once would ring like a slot machine
			{
				lastDing = Clock.Now;
				Sfx.Play( "cook_ding", c.GlobalPosition, 0.35f + 0.15f * after, after == 3 ? 1.5f : after == 2 ? 1.19f : 1f );   // the kitchen timer climbs a stage at a time
			}
			if ( after == 3 ) ChefFx.WellDone++;
		}
		if ( after == 3 && !e.Flambed && Skills.Rank( owner, SkillId.Flambe ) is var fl && fl > 0 ) { e.Flambed = true; Callable.From( () => Flambe( c, owner, fl ) ).CallDeferred(); }
	}

	static void Flambe( Creature c, PlayerController owner, int n )
	{
		if ( !GodotObject.IsInstanceValid( c ) || c.IsDead || !GodotObject.IsInstanceValid( owner ) ) return;
		ChefFx.Flambes++;
		var at = SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up * 0.5f );
		var scale = ChefWeapon( owner )?.UpgradeScale ?? 1f;
		foreach ( var o in Creature.Everyone.ToList() )
		{
			if ( !GodotObject.IsInstanceValid( o ) || !o.IsEnemy || o.IsDead || o.GlobalPosition.DistanceTo( at ) > ChefFx.FlambeRadius && o != c ) continue;
			SkillFx.HitPart( o, ChefFx.FlambeDamage( n ) * scale * (o == c ? 1f : 0.6f), at, owner );
			if ( o != c && !o.IsDead ) Heat( o, ChefFx.FlambeCook, owner, ding: false );
		}
		for ( var i = 0; i < 26; i++ ) GooDroplet.Spawn( at, (Rng.OnSphere() + Vector3.Up).SafeNormal() * Rng.Float( 2f, 6f ), i % 2 == 0 ? ChefFx.Flame : ChefFx.Oil, Rng.Float( 0.6f, 1.2f ) );
		Shockwave.Spawn( (Engine.GetMainLoop() as SceneTree)?.CurrentScene, at, ChefFx.FlambeRadius, ChefFx.Flame );
		Sfx.Play( "flambe", at, 0.8f, Rng.Float( 0.95f, 1.08f ) );
		PinballPopup.Show( at + Vector3.Up, "FLAMBE!", ChefFx.Flame, 1.1f );
	}

	public static PlayerWeapon ChefWeapon( PlayerController owner ) => owner is not null && GodotObject.IsInstanceValid( owner ) ? owner.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => w.Fryer ) : null;

	static void Ensure( PlayerController owner )
	{
		if ( driver is not null && GodotObject.IsInstanceValid( driver ) && driver.IsInsideTree() ) return;
		driver = new ChefCook { Name = "ChefCook" };
		owner.GetTree().CurrentScene.AddChild( driver );
	}

	public override void _EnterTree() => Creature.AnyKilled += Died;
	public override void _ExitTree()
	{
		Creature.AnyKilled -= Died;
		if ( driver == this ) { driver = null; cooks.Clear(); }
	}

	/// <summary> Chef's Kiss: a Well Done enemy the local chef cooked drops a meal for the team. </summary>
	static void Died( Creature c )
	{
		if ( !cooks.TryGetValue( c, out var e ) ) return;
		cooks.Remove( c );
		if ( e.Amount < ChefFx.CookMax || e.Owner is not { IsRemote: false } chef || !GodotObject.IsInstanceValid( chef ) ) return;
		var kiss = Skills.Rank( chef, SkillId.ChefsKiss );
		if ( kiss <= 0 ) return;
		var at = c.GlobalPosition;
		var floor = Trace.Ray( chef, at + Vector3.Up * 1f, at + Vector3.Down * 20f, Layers.World, new Godot.Collections.Array<Rid> { chef.GetRid() } );
		if ( floor.Hit ) at = floor.HitPosition;
		var heal = ChefFx.MealHeal( kiss );
		ChefMeal.Drop( at, heal );
		if ( Net.Online ) Net.Instance?.SendMeal( at, heal );
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		foreach ( var (c, e) in cooks.ToList() )
		{
			if ( !GodotObject.IsInstanceValid( c ) ) { cooks.Remove( c ); continue; }
			if ( c.IsDead ) continue;   // kept for the Killed event (it can come a frame late)
			if ( Clock.Now - e.Heated > ChefFx.CookHold ) e.Amount -= ChefFx.CookDecay * dt;
			if ( e.Amount < ChefFx.MediumAt ) e.Flambed = false;
			if ( e.Amount <= 0f ) { cooks.Remove( c ); continue; }
			// Steam off a cooking enemy, smoke when well done.
			e.Steam -= dt * (0.6f + 3f * e.Amount / ChefFx.CookMax);
			if ( e.Steam <= 0f && WaterFeel.IsOn() )
			{
				e.Steam = 1f;
				WaterBubble.Create( SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up * 2f ) + Rng.InSphere( 0.3f ), Rng.Float( 0.5f, 1.2f ), 0f, Rng.Float( 0.5f, 1f ) );
			}
		}
	}
}

/// <summary>
/// The Chef-Bot's kit. The Fish Fryer (slot 1): hold left click for a short cone of hot oil that hurts and cooks every
/// enemy in it. The Meat Tenderiser (slot 2): left click brings the mallet down (a hard smash that stuns), right click
/// flips the enemies in front up with the spatula end. Cooked enemies take more from all three (the truck too).
/// </summary>
public partial class PlayerWeapon
{
	public bool Fryer, Mallet;
	float fryTick, malletSwing = 99f, flipSwing = 99f;
	bool malletStruck = true, flipStruck = true;
	ChefSpray spray;
	Node3D malletBody;
	/// <summary> The mallet or flip that is striking now (PlayerMelee asks). </summary>
	public bool Flipping { get; private set; }

	public static PlayerWeapon FishFryer( int slot = 1 ) => new()
	{
		Name = "FishFryer", DisplayName = "Fish Fryer", Slot = slot, ModelName = "fryer", Fryer = true,
		Damage = ChefFx.FryDamage, FireRate = 10f, Range = ChefFx.FryReach, SpreadDegrees = 0f, Recoil = 0f,
		MagazineSize = 80, StartingReserve = 640, ReloadTime = 2.2f, Automatic = true,
		MuzzleFlashScale = 0f, ShakePerShot = 0.015f, FovKickPerShot = 0f, ShootSound = "fry_sizzle",
	};

	public static PlayerWeapon MeatTenderiser( int slot = 2 ) => new()
	{
		Name = "MeatTenderiser", DisplayName = "Meat Tenderiser", Slot = slot, ModelName = "mallet", Mallet = true,
		Damage = ChefFx.MalletDamage, FireRate = 1f / ChefFx.MalletCooldown, Range = ChefFx.MalletReach, MagazineSize = 1, StartingReserve = 0, Automatic = false,
		MuzzleFlashScale = 0f,
	};

	public bool Frying { get; private set; }
	public bool TestFry;
	float FryReachNow => ChefFx.FryReach + ChefFx.LongSpoutPer * Skill( SkillId.LongSpout );

	void UpdateChef( float dt, bool free )
	{
		if ( Fryer ) { UpdateFryer( dt, free ); UpdateOilBomb( dt, free ); }
		else UpdateMallet( dt, free );
	}

	void UpdateFryer( float dt, bool free )
	{
		if ( controller.In.JustPressed( "reload" ) ) StartReload();
		var held = free && (controller.In.Pressed( "attack1" ) || TestFry) && !IsReloading;
		if ( held && Ammo <= 0 && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); held = false; }
		if ( held && !Frying ) Sfx.Play2D( "fry_start", 0.7f, Rng.Float( 0.95f, 1.05f ), Sfx.GunBus );   // the oil hits the pan
		Frying = held;
		spray ??= ChefSpray.Make( controller );
		spray.Run( held, SprayFrom(), Aim, FryReachNow, dt );
		if ( !held ) { fryTick = 0f; return; }
		fryTick -= dt;
		if ( fryTick > 0f ) return;
		fryTick += ChefFx.TickTime;
		if ( fryTick < 0f ) fryTick = 0f;
		if ( !InfiniteAmmo ) Ammo--;
		TimeSinceShot = 0f;
		ChefFx.Ticks++;
		if ( ChefFx.Ticks % 5 == 0 ) Sfx.Play2D( "fry_sizzle", 0.6f, Rng.Float( 0.92f, 1.08f ), Sfx.GunBus );
		juice?.Shake( ShakePerShot );
		var eye = Eye;
		var aim = Aim;
		var reach = FryReachNow;
		var cos = MathF.Cos( MathX.Rad( ChefFx.FryCone ) );
		var damage = CurrentDamage * (1f + ChefFx.HotOilPer * Skill( SkillId.HotOil ));
		var grease = Skill( SkillId.GreaseFire );
		var exclude = new Godot.Collections.Array<Rid> { controller.GetRid() };
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
			var part = SkillFx.NearestPart( c, eye + aim * reach * 0.5f );
			var to = part - eye;
			var d = to.Length();
			if ( d > reach + 0.5f || d < 0.01f || to.Dot( aim ) / d < cos ) continue;
			var wall = Trace.Ray( controller, eye, part, Layers.World, exclude );
			if ( wall.Hit && wall.Distance < d - 0.6f ) continue;
			ChefFx.Fried++;
			SkillFx.HitPart( c, damage * ChefCook.Scale( controller, c ), eye, controller );
			if ( c.IsDead ) { MarkKill(); continue; }
			MarkHit();
			ChefCook.Heat( c, ChefFx.CookPerTick, controller, ding: false );
			if ( grease > 0 && ChefCook.Stage( c ) == 3 ) Affliction.Apply( c, Affliction.Kind.Burn, ChefFx.GreasePer * grease * UpgradeScale, ChefFx.GreaseTime, controller );
		}
	}

	Vector3 SprayFrom()
	{
		if ( ViewModel is not null && ViewModel.Visible ) return ViewModel.Muzzle().Origin;
		if ( controller.SeenFromOutside && controller.GetNodeOrNull<PlayerRig>( "PlayerRig" )?.WorldMuzzle() is { } held ) return held.Origin;
		return Eye + Aim * 0.5f;
	}

	float MalletCooldownNow => ChefFx.MalletCooldown * MathF.Max( 0.5f, 1f - ChefFx.QuickHandsPer * Skill( SkillId.QuickHands ) );

	void UpdateMallet( float dt, bool free )
	{
		Ammo = MagazineSize;
		malletSwing += dt;
		flipSwing += dt;
		if ( free && controller.In.JustPressed( "attack1" ) && malletSwing >= MalletCooldownNow && flipSwing >= 0.4f ) TestSmash();
		if ( free && controller.In.JustPressed( "attack2" ) && flipSwing >= ChefFx.FlipCooldown && malletSwing >= 0.4f ) TestFlip();
		var melee = controller.GetNodeOrNull<PlayerMelee>( "PlayerMelee" );
		var reach = ChefFx.MalletReach * (1f + ChefFx.WideSwingPer * Skill( SkillId.WideSwing ));
		if ( !malletStruck && malletSwing >= ChefFx.MalletWindUp )
		{
			malletStruck = true;
			Flipping = false;
			melee?.StrikeWith( reach, ChefFx.MalletRadius, CurrentDamage * (1f + ChefFx.HeavyMalletPer * Skill( SkillId.HeavyMallet )), this, ChefFx.MalletArc, ChefFx.MalletPitchUp, ChefFx.MalletPitchDown );
			// A teammate under it is squashed flat for a second (#97, the tenderiser bonk), never hurt.
			TeamPlay.Mallet( controller, reach, ChefFx.MalletArc );
			juice?.Shake( 0.4f );
			juice?.KickFov( 4f );
			Controls.Rumble( 0.35f );
		}
		if ( !flipStruck && flipSwing >= 0.12f )
		{
			flipStruck = true;
			Flipping = true;
			melee?.StrikeWith( reach, ChefFx.MalletRadius * 1.3f, ChefFx.FlipDamage * ShotScale, this, ChefFx.MalletArc * 1.2f, ChefFx.MalletPitchUp * 0.5f, ChefFx.MalletPitchDown );
			Flipping = false;
			juice?.Shake( 0.2f );
		}
		MalletAngle = SwingAngle();
		PoseMallet();
	}

	/// <summary>
	/// How far the mallet is raised (radians; 0 is down on the crosshair): carried up over the shoulder, wound back a
	/// little further, brought down hard onto the crosshair as the blow lands, held a beat, then lifted back. The flip
	/// scoops down and flicks up. Both views pose from it (first person here, third person in PlayerRig).
	/// </summary>
	public float MalletAngle { get; private set; } = ChefFx.MalletRest;

	float SwingAngle()
	{
		var angle = ChefFx.MalletRest;
		var cool = MalletCooldownNow;
		var up = ChefFx.MalletWindUp;
		var t = malletSwing;
		if ( t < cool )
		{
			if ( t < up * 0.55f ) angle = MathX.Lerp( ChefFx.MalletRest, ChefFx.MalletWound, Mathf.SmoothStep( 0f, 1f, t / (up * 0.55f) ) );
			else if ( t < up ) { var k = (t - up * 0.55f) / (up * 0.45f); angle = MathX.Lerp( ChefFx.MalletWound, ChefFx.MalletHit, k * k ); }   // speeding up into the blow
			else if ( t < up + 0.12f ) angle = ChefFx.MalletHit;
			else angle = MathX.Lerp( ChefFx.MalletHit, ChefFx.MalletRest, Mathf.SmoothStep( 0f, 1f, (t - up - 0.12f) / MathF.Max( 0.05f, cool - up - 0.12f ) ) );
		}
		var f = flipSwing / 0.55f;
		if ( f < 1f )
			angle = f < 0.2f ? MathX.Lerp( ChefFx.MalletRest, -0.3f, Mathf.SmoothStep( 0f, 1f, f / 0.2f ) )
				: f < 0.45f ? MathX.Lerp( -0.3f, ChefFx.MalletWound + 0.2f, Mathf.SmoothStep( 0f, 1f, (f - 0.2f) / 0.25f ) )
				: MathX.Lerp( ChefFx.MalletWound + 0.2f, ChefFx.MalletRest, Mathf.SmoothStep( 0f, 1f, (f - 0.45f) / 0.55f ) );
		return angle;
	}

	/// <summary> Testing aids: a smash or a flip as if clicked. </summary>
	public void TestSmash() { malletSwing = 0f; malletStruck = false; ChefFx.Smashes++; Sfx.Play2D( "mallet_swing", 0.9f, Rng.Float( 0.94f, 1.06f ) ); }
	public void TestFlip() { flipSwing = 0f; flipStruck = false; ChefFx.Flips++; Sfx.Play2D( "spatula_flip", 0.8f, Rng.Float( 0.95f, 1.06f ) ); }

	/// <summary> PlayerMelee: one of the mallet's blows landed on an enemy. </summary>
	public void MalletHit( Creature c )
	{
		if ( c is null || !IsInstanceValid( c ) ) return;
		ChefFx.MalletHits++;
		var at = SkillFx.NearestPart( c, controller.GlobalPosition + Vector3.Up );
		var wellDone = ChefCook.Stage( c ) == 3;
		if ( Skill( SkillId.ShortOrder ) is var order && order > 0 ) controller.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.Health?.Heal( ChefFx.ShortOrderPer * order * (wellDone ? 1.5f : 1f) );
		if ( c.IsDead ) return;
		if ( Skill( SkillId.Tenderise ) is var tender && tender > 0 ) ChefCook.Heat( c, ChefFx.TenderisePer * tender, controller );
		if ( Flipping )
		{
			SkillFx.Shove( c, Vector3.Up * ChefFx.FlipLift + (c.GlobalPosition - controller.GlobalPosition).Flat().SafeNormal() * 0.8f );
			c.Stun( ChefFx.FlipStun );
			PinballPopup.Show( at + Vector3.Up * 0.6f, "FLIP!", ChefFx.Oil, 0.8f );
		}
		else
		{
			c.Stun( ChefFx.MalletStun + ChefFx.PancakePer * Skill( SkillId.Pancake ) );
			PinballPopup.Show( at + Vector3.Up * 0.6f, wellDone ? "TENDER!" : "SPLAT!", wellDone ? ChefFx.Flame : ChefFx.Apron, 0.8f );
			Sfx.Play( "mallet_smash", at, 0.75f, Rng.Float( 0.9f, 1.05f ) );
		}
	}

	/// <summary>
	/// The mallet in first person, one-handed (`OneHandGrip` hides the left arm): the whole rig, arm and all, is turned so
	/// the right fist sits on an arc round the shoulder and the mallet points along the swing; at `MalletHit` the head
	/// lies on the crosshair. Measured from where the rig's animation put the mallet this frame, so the arm stays on it.
	/// </summary>
	void PoseMallet()
	{
		if ( ViewModel is null || ViewModel.GetChildCount() == 0 || ViewModel.GetChild( 0 ) is not Node3D holder ) return;
		if ( malletBody is null || !IsInstanceValid( malletBody ) )
		{
			malletBody = ViewModel.FindChild( "Mallet Axis", true, false ) as Node3D;
			if ( malletBody is null ) return;
		}
		// The mallet in the holder's own space: its grip, the way the handle points and the way its back faces.
		var inHolder = holder.GlobalTransform.AffineInverse() * malletBody.GlobalTransform;
		var grip = inHolder.Origin;
		var dirNow = (inHolder.Basis * Vector3.Right).Normalized();
		var backNow = (inHolder.Basis * Vector3.Back).Normalized();   // gun +Z: the spatula side, away from the face
		// Where it should be (view space): at rest the fist stays where the guns are held (where the rig's animation puts
		// the grip; 12/4: it sat up and off to the right), raised a little; on the blow it reaches in and forward and the
		// head comes down onto the crosshair.
		var a = MalletAngle;
		var gunFist = grip;
		var fistAtHit = gunFist + new Vector3( -0.06f, 0.04f, -0.22f );
		var headAtHit = new Vector3( 0f, -0.08f, -(0.6f + ChefFx.MalletHeadAt * 0.0254f) );
		var dHit = (headAtHit - fistAtHit).Normalized();
		var axis = dHit.Cross( Vector3.Up ).Normalized();   // turning about it by + lifts the head
		var turn = new Basis( axis, a );
		var fist = fistAtHit + (gunFist - fistAtHit) * MathX.Clamp( a / ChefFx.MalletRest, 0f, 1.8f );
		var dir = (turn * dHit).Normalized();
		var back = (turn * axis.Cross( dHit )).Normalized();   // the face leads the blow down
		var want = Frame( dir, back );
		var have = Frame( dirNow, backNow );
		var basis = want * have.Transposed();
		holder.Transform = new Transform3D( basis, fist - basis * grip );
	}

	static Basis Frame( Vector3 x, Vector3 z )
	{
		var zz = (z - x * x.Dot( z )).Normalized();
		return new Basis( x, zz.Cross( x ), zz );
	}
}

/// <summary>
/// The fryer's spray: oil droplets flung along the cone, a hot glow at the nozzle, and the cone itself drawn as a faint
/// sheet of shimmering hot oil (`cone`) the size of what it hits (FryCone, the reach), so you can see what will cook.
/// </summary>
public partial class ChefSpray : Node3D
{
	OmniLight3D light;
	MeshInstance3D cone;
	ShaderMaterial coneMaterial;
	float drip, shown;

	public static ChefSpray Make( PlayerController owner )
	{
		var s = new ChefSpray { Name = "Fryer Spray", TopLevel = true };
		owner.AddChild( s );
		s.light = new OmniLight3D { LightColor = ChefFx.Oil, LightEnergy = 0f, OmniRange = 6f, ShadowEnabled = false };
		s.AddChild( s.light );
		// A unit cone (tip at +Y), stretched to the reach and opened to the fry cone each frame.
		s.coneMaterial = new ShaderMaterial { Shader = new Shader { Code = ConeCode } };
		s.coneMaterial.SetMeta( "no_caustics", true );
		s.cone = new MeshInstance3D
		{
			Name = "Fry Cone", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false, MaterialOverride = s.coneMaterial,
			Mesh = new CylinderMesh { TopRadius = 0.02f, BottomRadius = 1f, Height = 1f, RadialSegments = 32, Rings = 6, CapTop = false, CapBottom = false },
		};
		s.AddChild( s.cone );
		return s;
	}

	public void Run( bool on, Vector3 from, Vector3 aim, float reach, float dt )
	{
		light.LightEnergy = MathX.Lerp( light.LightEnergy, on ? 2.5f : 0f, 1f - MathF.Exp( -12f * dt ) );
		light.GlobalPosition = from + aim * 1.5f;
		shown = MathX.Approach( shown, on ? 1f : 0f, dt * (on ? 8f : 4f) );
		cone.Visible = shown > 0.01f && !DevFlags.HideWeapon && aim.LengthSquared() > 0.5f;
		if ( cone.Visible )
		{
			// Narrow end at the nozzle, opening along the aim (the mesh's +Y turned to point back at the nozzle).
			var radius = reach * MathF.Tan( MathX.Rad( ChefFx.FryCone ) );
			var basis = Shapes.LookAt( aim ) * new Basis( Vector3.Right, MathF.PI * 0.5f ) * Basis.FromScale( new Vector3( radius, reach, radius ) );
			cone.GlobalTransform = new Transform3D( basis, from + aim * reach * 0.5f );
			coneMaterial.SetShaderParameter( "strength", shown );
		}
		if ( !on ) return;
		drip -= dt;
		while ( drip <= 0f )
		{
			drip += 0.02f;
			var dir = (aim + Rng.InSphere( MathF.Tan( MathX.Rad( ChefFx.FryCone * 0.8f ) ) )).SafeNormal();
			GooDroplet.Spawn( from + dir * 0.1f, dir * reach * Rng.Float( 1.3f, 2f ), Rng.Float() < 0.4f ? ChefFx.Flame : ChefFx.Oil, Rng.Float( 0.25f, 0.5f ) );
		}
	}

	const string ConeCode = @"
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;
uniform float strength = 1.0;

float wave(float x) { return 0.5 + 0.5 * sin(x); }

void fragment() {
	// UV.x runs round the cone, UV.y from the nozzle (0) to the open end (1).
	float along = UV.y;
	float round = UV.x * 6.2832;
	// Ribbons of oil rushing out, wavering like heat, with flickering licks of flame.
	float rush = fract(along * 4.0 - TIME * 3.2 + 0.15 * sin(round * 3.0 + TIME * 5.0));
	float ribbons = smoothstep(0.0, 0.12, rush) * smoothstep(0.55, 0.15, rush);
	float licks = wave(round * 7.0 + along * 9.0 - TIME * 11.0) * wave(round * 3.0 - along * 5.0 + TIME * 7.0);
	float ends = smoothstep(0.0, 0.08, along) * smoothstep(1.0, 0.7, along);
	float edge = pow(1.0 - abs(dot(normalize(NORMAL), normalize(VIEW))), 1.5);
	float heat = 1.0 - along;
	vec3 hot = mix(vec3(1.0, 0.35, 0.05), vec3(1.0, 0.85, 0.35), heat * licks);
	float a = (ribbons * 0.6 + licks * 0.35) * ends * (0.35 + 0.65 * edge) * strength;
	ALBEDO = hot * clamp(a * 0.45, 0.0, 0.4);   // faint: the enemies cooking should show through it
}";
}

/// <summary>
/// A meal from Chef's Kiss: a plate with a steaming fish on it, sat where a Well Done enemy fell. Every machine gets one
/// (Net.SendMeal) and its own robot eats it by walking over it, healing `heal`. Gone after `MealLife`.
/// </summary>
public partial class ChefMeal : Node3D
{
	public static readonly List<ChefMeal> All = new();
	float heal, age;
	bool eaten;

	public static void Drop( Vector3 at, float heal )
	{
		var root = (Engine.GetMainLoop() as SceneTree)?.CurrentScene;
		if ( root is null ) return;
		ChefFx.Meals++;
		var m = new ChefMeal { Name = "Chef Meal", heal = heal };
		root.AddChild( m );
		m.GlobalPosition = at + Vector3.Up * 0.05f;
		ChefModels.Meal( m );
		All.Add( m );
		Sfx.Play( "meal_drop", at, 0.6f, Rng.Float( 0.95f, 1.05f ) );
		PinballPopup.Show( at + Vector3.Up * 1.4f, "CHEF'S KISS!", ChefFx.Oil, 0.9f );
	}

	public override void _ExitTree() => All.Remove( this );

	public override void _Process( double delta )
	{
		age += (float)delta;
		Rotation = new Vector3( 0f, age * 1.5f, 0f );
		Position += Vector3.Up * MathF.Sin( age * 3f ) * 0.002f;
		if ( age > ChefFx.MealLife ) { QueueFree(); return; }
		if ( eaten ) return;
		if ( PlayerSurvivor.Local is not { IsAlive: true } survivor || !IsInstanceValid( survivor ) ) return;
		if ( survivor.RealPosition.DistanceTo( GlobalPosition ) > ChefFx.MealReach ) return;
		eaten = true;
		ChefFx.Eaten++;
		survivor.Health?.Heal( heal );
		Sfx.Play2D( "meal_eat", 0.8f );
		Sfx.Play2D( "heal", 0.5f, 1.2f );
		QueueFree();
	}
}

/// <summary> The Chef-Bot's models: the fryer, the mallet (on the Blaster's rig), a meal and the food truck cart. </summary>
public static class ChefModels
{
	public static readonly Vector3 FryerMuzzle = new( 24f, 0f, 3.6f ), MalletMuzzle = ChefFx.MalletGrip + ChefFx.MalletAxes * new Vector3( ChefFx.MalletHeadAt, 0f, 0f );

	/// <summary>
	/// The Fish Fryer (weapon redesign, user's ask "go bolder"): a deep-fryer cannon. A square steel vat with a red and
	/// white checked band and glowing oil windows, a wire fry basket on top with a golden fish in it and its handle
	/// running back, a temperature dial for the player, and a fat flame bell of a nozzle with a blue pilot light.
	/// </summary>
	public static void Fryer( Node3D gun )
	{
		var steel = GunKit.Paint( ChefFx.Steel, 0.25f, 0.85f );
		var wood = GunKit.Paint( ChefFx.Wood, 0.7f );
		var oil = GunKit.Paint( ChefFx.Oil, 0.2f, 0f, 2f );
		var red = GunKit.Paint( ChefFx.Check, 0.5f );
		var white = GunKit.Paint( ChefFx.Apron, 0.4f );
		var dark = GunKit.Paint( new Color( 0.1f, 0.1f, 0.11f ), 0.55f );
		var fish = GunKit.Paint( new Color( 0.95f, 0.65f, 0.25f ), 0.5f, 0f, 0.5f );
		GunKit.Grip( gun, wood );
		// The vat: square shouldered, a rolled lip, a checked band round it, oil windows each side.
		GunKit.Hull( gun, new[] { (-2.4f, 2.0f, 2.2f, 3.3f), (-1.4f, 2.8f, 2.9f, 3.3f), (9.6f, 2.8f, 2.9f, 3.3f), (10.8f, 2.2f, 2.3f, 3.3f) }, steel, 5f, 36, "Vat" );
		GunKit.Hull( gun, new[] { (-1.6f, 3.0f, 0.3f, 6.1f), (9.8f, 3.0f, 0.3f, 6.1f) }, steel, 5f, 36, "Lip" );
		for ( var i = 0; i < 10; i++ )
		{
			var x = -0.4f + i * 1.05f;
			foreach ( var y in new[] { -1f, 1f } )
			{
				GunKit.Block( gun, new Vector3( x, y * 2.86f, 1.4f ), new Vector3( 1.05f, 0.16f, 0.9f ), i % 2 == 0 ? red : white, 0f, 0.04f );
				GunKit.Block( gun, new Vector3( x, y * 2.86f, 0.5f ), new Vector3( 1.05f, 0.16f, 0.9f ), i % 2 == 0 ? white : red, 0f, 0.04f );
			}
		}
		foreach ( var y in new[] { -1f, 1f } )
		{
			GunKit.Block( gun, new Vector3( 4.2f, y * 2.84f, 3.9f ), new Vector3( 7f, 0.2f, 2.6f ), dark, 0f, 0.08f );
			GunKit.Block( gun, new Vector3( 4.2f, y * 2.88f, 3.9f ), new Vector3( 6.2f, 0.16f, 1.9f ), oil, 0f, 0.06f );
			for ( var i = 0; i < 4; i++ ) GunKit.Block( gun, new Vector3( 2.0f + i * 1.45f, y * 2.95f, 3.9f ), new Vector3( 0.2f, 0.1f, 2.0f ), dark, 0f, 0.04f );
		}
		// The fry basket on top: a wire frame, a grid floor, a golden fish, and the handle running back to a red grip.
		var basket = new Node3D { Name = "Basket", Position = new Vector3( 4.2f, 0f, 6.4f ) };
		gun.AddChild( basket );
		var c = new[] { new Vector3( -3.4f, -2.1f, 0f ), new Vector3( 3.4f, -2.1f, 0f ), new Vector3( 3.4f, 2.1f, 0f ), new Vector3( -3.4f, 2.1f, 0f ) };
		for ( var i = 0; i < 4; i++ )
		{
			GunKit.Strut( basket, c[i], c[(i + 1) % 4], 0.16f, steel, 8 );
			GunKit.Strut( basket, c[i] + Vector3.Back * 2.0f, c[(i + 1) % 4] + Vector3.Back * 2.0f, 0.2f, steel, 8 );
			GunKit.Strut( basket, c[i], c[i] + Vector3.Back * 2.0f, 0.16f, steel, 8 );
		}
		for ( var i = 1; i < 6; i++ ) GunKit.Strut( basket, new Vector3( -3.4f + i * 1.13f, -2.1f, 0.05f ), new Vector3( -3.4f + i * 1.13f, 2.1f, 0.05f ), 0.1f, steel, 6 );
		Sculpt.Blob( basket, new Vector3( 0.3f, 0f, 1.0f ), new Vector3( 2.4f, 1.1f, 0.9f ), fish, null, "Fish" );
		Sculpt.Cone( basket, new Vector3( -2.0f, 0f, 1.0f ), new Vector3( -3.2f, 0f, 1.3f ), 0.9f, fish, 8, "Tail" );
		GunKit.Pipe( gun, new[] { new Vector3( 0.8f, 0f, 8.4f ), new Vector3( -1.2f, 0f, 8.8f ), new Vector3( -3.4f, 0f, 8.8f ) }, 0.24f, steel );
		GunKit.Strut( gun, new Vector3( -2.2f, 0f, 8.8f ), new Vector3( -4.6f, 0f, 8.8f ), 0.48f, red, 14 );
		// The temperature dial facing the player and the gas knob.
		GunKit.Dial( gun, new Vector3( -2.45f, 0f, 3.6f ), new Vector3( -1f, 0f, 0f ), 1.25f, steel, 50f );
		GunKit.Strut( gun, new Vector3( -2.4f, 1.6f, 1.4f ), new Vector3( -3.3f, 1.6f, 1.4f ), 0.6f, red, 14 );
		// The nozzle: a fat steel neck into a flame bell, dark rings, a blue pilot under the mouth and oil at its lip.
		GunKit.Barrel( gun, new Vector3( 13.4f, 0f, 3.6f ), 1.5f, 5.4f, steel, 1.4f, 20 );
		foreach ( var x in new[] { 11.6f, 14.8f } ) GunKit.Band( gun, new Vector3( x, 0f, 3.6f ), 1.62f, 0.6f, dark );
		GunKit.Barrel( gun, new Vector3( 19.4f, 0f, 3.6f ), 1.4f, 6.6f, steel, 3.2f, 28 );
		GunKit.Band( gun, new Vector3( 22.5f, 0f, 3.6f ), 3.25f, 0.6f, red );
		GunKit.Cap( gun, new Vector3( 22.2f, 0f, 3.6f ), Vector3.Right, 2.7f, 0.1f, oil, 24 );
		GunKit.Strut( gun, new Vector3( 18f, 0f, 1.6f ), new Vector3( 22f, 0f, 0.6f ), 0.22f, dark, 10 );
		GunKit.Ball( gun, new Vector3( 22.3f, 0f, 0.6f ), 0.4f, GunKit.Paint( new Color( 0.35f, 0.6f, 1f ), 0.3f, 0f, 3f ) );
	}

	/// <summary>
	/// A giant meat tenderiser (12/4, user's ask: 6 times the old one, growing out from the fist so it is still held at
	/// the end): a long wooden handle, a steel head at `MalletHeadAt` with a waffled face on gun -Z (it leads the blow
	/// down) and a spatula blade on its back. Gun space, inches; the grip at the origin.
	/// </summary>
	public static void MalletHead( Node3D gun )
	{
		var steel = GunKit.Paint( ChefFx.Steel, 0.3f, 0.85f );
		var wood = GunKit.Paint( ChefFx.Wood, 0.7f );
		var red = GunKit.Paint( ChefFx.Check, 0.5f );
		var h = ChefFx.MalletHeadAt;
		// Everything along the handle's own line, which runs up through the fist (`MalletAxes`).
		var m = new Node3D { Name = "Mallet Axis", Transform = new Transform3D( ChefFx.MalletAxes, ChefFx.MalletGrip ) };
		gun.AddChild( m );
		var r = ChefFx.MalletHandle;
		GunKit.AlongX( m, new Vector3( (h - 5f) * 0.5f, 0f, 0f ), r, h + 5f, wood, r * 1.25f, 12 );
		GunKit.Ball( m, new Vector3( -5.4f, 0f, 0f ), r * 1.5f, red );   // the pommel just under the fist
		foreach ( var x in new[] { 14f, 42f, 70f } ) GunKit.AlongX( m, new Vector3( x, 0f, 0f ), r * 1.2f + x * 0.003f, 2f, red, -1f, 12 );
		GunKit.Box( m, new Vector3( h, 0f, 0f ), new Vector3( 24f, 25f, 34f ), steel );
		for ( var y = -1; y <= 1; y++ )
			for ( var x = -2; x <= 2; x++ )
				GunKit.Spike( m, new Vector3( h + x * 4.4f, y * 7.5f, -17f ), new Vector3( h + x * 4.4f, y * 7.5f, -23f ), 2.1f, steel, 4 );
		GunKit.Box( m, new Vector3( h, 0f, 20f ), new Vector3( 10f, 10f, 6f ), steel );
		GunKit.Box( m, new Vector3( h, 0f, 24f ), new Vector3( 30f, 26f, 1.6f ), steel );
	}

	/// <summary> A white plate with a golden fried fish on it, steam over it. </summary>
	public static void Meal( Node3D parent )
	{
		var plate = GunKit.Paint( ChefFx.Apron, 0.2f );
		var fish = GunKit.Paint( new Color( 0.95f, 0.65f, 0.25f ), 0.5f, 0f, 0.6f );
		var green = GunKit.Paint( new Color( 0.3f, 0.75f, 0.3f ), 0.5f );
		Sculpt.Blob( parent, new Vector3( 0f, 0.04f, 0f ), new Vector3( 0.7f, 0.05f, 0.7f ), plate, null, "Plate" );
		Sculpt.Blob( parent, new Vector3( 0f, 0.13f, 0f ), new Vector3( 0.42f, 0.13f, 0.2f ), fish, null, "Fish" );
		Sculpt.Cone( parent, new Vector3( 0.22f, 0.13f, 0f ), new Vector3( 0.38f, 0.13f, 0f ), 0.12f, fish, 6, "Tail" );
		Sculpt.Blob( parent, new Vector3( -0.15f, 0.1f, 0.22f ), new Vector3( 0.12f, 0.06f, 0.12f ), green, null, "Parsley" );
		var light = new OmniLight3D { LightColor = ChefFx.Oil, LightEnergy = 1.5f, OmniRange = 3f, ShadowEnabled = false, Position = Vector3.Up * 0.5f };
		parent.AddChild( light );
	}

	/// <summary>
	/// The Food Truck the robot drives on its charge (12/12, user's ask: a real retro food truck, chef themed): a rounded
	/// two-tone step van, cherry red below a chrome belt line and cream above, a round-nosed hood with a chrome grille,
	/// round headlights and a bumper, whitewall wheels, an open cab (the robot is the driver, seen through the windscreen),
	/// a kitchen box behind with a serving hatch, its striped awning propped up, a counter and a menu board, a chimney, a
	/// giant cheesesteak sign on the roof, a chef's toque over the cab and cheesesteak badges on both sides. Metres, the
	/// robot's feet at the origin, facing -Z. Roof, sign and awning are named so first person can hide them.
	/// </summary>
	public static Node3D Cart( Node3D parent )
	{
		var n = new Node3D { Name = "Food Truck" };
		parent.AddChild( n );
		var red = GunKit.Paint( new Color( 0.78f, 0.1f, 0.12f ), 0.35f );
		var cream = GunKit.Paint( new Color( 0.97f, 0.92f, 0.78f ), 0.45f );
		var chrome = GunKit.Paint( new Color( 0.9f, 0.92f, 0.95f ), 0.15f, 0.95f );
		var white = GunKit.Paint( ChefFx.Apron, 0.6f );
		var tyre = GunKit.Paint( new Color( 0.08f, 0.08f, 0.09f ), 0.85f );
		var dark = GunKit.Paint( new Color( 0.12f, 0.1f, 0.1f ), 0.7f );
		var board = GunKit.Paint( new Color( 0.1f, 0.16f, 0.12f ), 0.8f );
		var glass = new StandardMaterial3D { AlbedoColor = new Color( 0.75f, 0.9f, 1f, 0.12f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		MeshInstance3D Box( string name, Vector3 at, Vector3 size, Material m, float bevel = -1f, Basis? turn = null )
		{
			var b = GunKit.Part( n, GunKit.RoundBox( size, bevel < 0f ? MathF.Min( MathF.Min( size.X, size.Y ), size.Z ) * 0.17f : bevel ), m, at, turn, name );
			return b;
		}
		// The lower body, red, the whole length; the kitchen box above it, cream, from just behind the driver.
		Box( "Body", new Vector3( 0f, 0.78f, 0.45f ), new Vector3( 2.1f, 0.9f, 3.9f ), red, 0.22f );
		Box( "Kitchen", new Vector3( 0f, 1.8f, 1.42f ), new Vector3( 2.1f, 1.2f, 1.96f ), cream, 0.25f );
		// The round nose: a hood sloping down to the grille.
		Box( "Hood", new Vector3( 0f, 1.02f, -1.38f ), new Vector3( 1.94f, 0.5f, 0.75f ), red, 0.24f, new Basis( Vector3.Right, MathX.Rad( -10f ) ) );
		// The chrome belt line all round, and a cream stripe sweeping down the side.
		foreach ( var s in new[] { 1f, -1f } )
		{
			Box( "Trim", new Vector3( s * 1.06f, 1.22f, 0.45f ), new Vector3( 0.04f, 0.07f, 3.8f ), chrome, 0.02f );
			Box( "Stripe", new Vector3( s * 1.055f, 0.7f, 0.6f ), new Vector3( 0.03f, 0.12f, 3f ), cream, 0.02f );
		}
		// The open cab: corner pillars, the roof over the driver, a faint windscreen, a dashboard and a big steering wheel.
		foreach ( var s in new[] { 1f, -1f } )
		{
			GunKit.Rod( n, new Vector3( s * 0.98f, 1.2f, -0.95f ), new Vector3( s * 0.95f, 2.3f, -0.62f ), 0.05f, cream, 8 );
			GunKit.Rod( n, new Vector3( s * 0.98f, 1.2f, 0.42f ), new Vector3( s * 0.98f, 2.3f, 0.42f ), 0.05f, cream, 8 );
		}
		Box( "Roof", new Vector3( 0f, 2.36f, -0.12f ), new Vector3( 2.1f, 0.12f, 1.2f ), cream, 0.05f );
		GunKit.Part( n, new BoxMesh { Size = new Vector3( 1.9f, 1f, 0.02f ) }, glass, new Vector3( 0f, 1.78f, -0.8f ), new Basis( Vector3.Right, MathX.Rad( -18f ) ), "Windscreen" );
		Box( "Dash", new Vector3( 0f, 1.25f, -0.88f ), new Vector3( 1.9f, 0.14f, 0.2f ), dark, 0.05f );
		Box( "Dash", new Vector3( 0f, 1.12f, -0.8f ), new Vector3( 1.9f, 0.2f, 0.12f ), cream, 0.04f );
		// Round gauges facing the driver, and the steering wheel on its column: `Steer` turns about its own axis
		// (JetpackDash turns it with the steering), the driver's hands ride on it in first person.
		foreach ( var x in new[] { -0.32f, 0.32f } ) GunKit.Dial( n, new Vector3( x, 1.3f, -0.77f ), Vector3.Back, 0.09f, chrome, x < 0f ? 20f : -40f );
		GunKit.Rod( n, new Vector3( 0f, 1.05f, -0.86f ), new Vector3( 0f, 1.3f, -0.6f ), 0.035f, dark, 8 );
		var column = new Node3D { Name = "Wheel Column", Position = new Vector3( 0f, 1.32f, -0.58f ), Basis = new Basis( Vector3.Right, MathX.Rad( 55f ) ) };
		n.AddChild( column );
		var steer = new Node3D { Name = "Steer" };
		column.AddChild( steer );
		GunKit.Part( steer, new TorusMesh { InnerRadius = 0.17f, OuterRadius = 0.21f, Rings = 24, RingSegments = 8 }, dark, Vector3.Zero, null, "Wheel" );
		GunKit.Ball( steer, Vector3.Zero, 0.05f, chrome );
		foreach ( var a in new[] { 90f, 210f, 330f } )
			GunKit.Rod( steer, Vector3.Zero, new Vector3( MathF.Cos( MathX.Rad( a ) ) * 0.18f, 0f, MathF.Sin( MathX.Rad( a ) ) * 0.18f ), 0.018f, chrome, 6 );
		// The grille: chrome bars in a rounded chrome surround; round headlights in chrome rings; a fat bumper.
		Box( "Grille", new Vector3( 0f, 0.92f, -1.78f ), new Vector3( 0.9f, 0.42f, 0.06f ), chrome, 0.06f );
		for ( var i = -3; i <= 3; i++ ) Box( "Bar", new Vector3( i * 0.11f, 0.92f, -1.81f ), new Vector3( 0.03f, 0.36f, 0.03f ), dark, 0.01f );
		foreach ( var s in new[] { 1f, -1f } )
		{
			GunKit.Cap( n, new Vector3( s * 0.7f, 0.98f, -1.74f ), Vector3.Forward, 0.17f, 0.05f, chrome );
			GunKit.Lamp( n, new Vector3( s * 0.7f, 0.98f, -1.78f ), Vector3.Forward, 0.13f, new Color( 1f, 0.95f, 0.7f ) );
			// Tail lights round the back.
			GunKit.Lamp( n, new Vector3( s * 0.85f, 0.9f, 2.41f ), Vector3.Back, 0.09f, new Color( 1f, 0.15f, 0.1f ) );
		}
		GunKit.Rod( n, new Vector3( -1.05f, 0.45f, -1.86f ), new Vector3( 1.05f, 0.45f, -1.86f ), 0.08f, chrome, 12 );
		GunKit.Rod( n, new Vector3( -1.05f, 0.45f, 2.48f ), new Vector3( 1.05f, 0.45f, 2.48f ), 0.07f, chrome, 12 );
		// The back doors: a seam and chrome handles.
		Box( "Door", new Vector3( 0f, 1.5f, 2.41f ), new Vector3( 0.03f, 1.6f, 0.02f ), dark, 0.01f );
		foreach ( var s in new[] { 1f, -1f } ) Box( "Handle", new Vector3( s * 0.12f, 1.5f, 2.44f ), new Vector3( 0.04f, 0.2f, 0.04f ), chrome, 0.015f );
		// Whitewall wheels under rounded dark arches.
		foreach ( var (x, z) in new[] { (-1f, -1.0f), (1f, -1.0f), (-1f, 1.75f), (1f, 1.75f) } )
		{
			GunKit.Part( n, new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.42f, Height = 0.06f, RadialSegments = 20 }, dark, new Vector3( x * 1.02f, 0.4f, z ), new Basis( Vector3.Back, MathF.PI * 0.5f ), "Arch" );
			GunKit.AlongX( n, new Vector3( x * 1.0f, 0.36f, z ), 0.36f, 0.26f, tyre, -1f, 20 );
			GunKit.AlongX( n, new Vector3( x * 1.0f, 0.36f, z ), 0.24f, 0.28f, white, -1f, 20 );
			GunKit.AlongX( n, new Vector3( x * 1.0f, 0.36f, z ), 0.14f, 0.3f, chrome, -1f, 16 );
		}
		// The serving hatch on the right: a dark opening, a steel counter, the striped awning propped up over it on struts.
		Box( "Hatch", new Vector3( 1.06f, 1.82f, 1.4f ), new Vector3( 0.03f, 0.62f, 1.3f ), dark, 0.02f );
		Box( "Counter", new Vector3( 1.2f, 1.47f, 1.4f ), new Vector3( 0.3f, 0.05f, 1.36f ), chrome, 0.02f );
		var tilt = new Basis( Vector3.Back, MathX.Rad( -22f ) );
		for ( var i = 0; i < 6; i++ )
			Box( "Awning", new Vector3( 1.36f, 2.25f, 0.82f + i * 0.232f ), new Vector3( 0.62f, 0.03f, 0.232f ), i % 2 == 0 ? red : white, 0.01f, tilt );
		foreach ( var z in new[] { 0.78f, 2.02f } ) GunKit.Rod( n, new Vector3( 1.06f, 1.6f, z ), new Vector3( 1.62f, 2.14f, z ), 0.02f, chrome, 6 );
		// The menu board by the hatch: chalk lines.
		Box( "Menu", new Vector3( 1.07f, 1.78f, 0.62f ), new Vector3( 0.03f, 0.56f, 0.36f ), board, 0.02f );
		for ( var k = 0; k < 4; k++ ) Box( "Chalk", new Vector3( 1.09f, 1.95f - k * 0.11f, 0.62f ), new Vector3( 0.01f, 0.025f, 0.26f - (k % 2) * 0.08f ), white, 0.005f );
		// Cheesesteak badges on both sides of the kitchen, the big sign on the roof, and the chef's toque over the cab.
		Badge( n, new Vector3( -1.07f, 1.82f, 1.42f ), -1f, red, cream );
		Badge( n, new Vector3( 1.07f, 0.8f, 0.5f ), 1f, red, cream );
		var sign = new Node3D { Name = "Roof Sign", Position = new Vector3( 0f, 2.72f, 1.42f ), Scale = Vector3.One * 2.6f };
		n.AddChild( sign );
		GunKit.Rod( n, new Vector3( 0f, 2.4f, 1.42f ), new Vector3( 0f, 2.6f, 1.42f ), 0.04f, chrome, 6 );
		Cheesesteak( sign );
		var toque = new Node3D { Name = "Roof Toque", Position = new Vector3( 0f, 2.42f, -0.2f ) };
		n.AddChild( toque );
		GunKit.Part( toque, new CylinderMesh { TopRadius = 0.32f, BottomRadius = 0.3f, Height = 0.26f, RadialSegments = 20 }, white, new Vector3( 0f, 0.13f, 0f ) );
		foreach ( var (x, z) in new[] { (0f, 0f), (0.18f, 0.1f), (-0.18f, 0.1f), (0.12f, -0.16f), (-0.12f, -0.16f) } )
			GunKit.Ball( toque, new Vector3( x, 0.42f, z ), 0.24f, white );
		// The chimney off the kitchen with a chrome cap.
		GunKit.Rod( n, new Vector3( -0.6f, 2.35f, 2.1f ), new Vector3( -0.6f, 2.75f, 2.1f ), 0.07f, chrome, 10 );
		GunKit.Cap( n, new Vector3( -0.6f, 2.75f, 2.1f ), Vector3.Up, 0.12f, 0.04f, chrome );
		return n;
	}

	/// <summary> The driver's robot hands on the wheel (first person), in the robot's paint: at ten and two, turning with it. </summary>
	public static void DriverHands( Node3D truck, string paint )
	{
		if ( truck.FindChild( "Steer", true, false ) is not Node3D steer ) return;
		var c = PlayerRig.PaintColours( paint ) ?? new[] { new Color( 0.07f, 0.075f, 0.08f ), new Color( 0.72f, 0.75f, 0.78f ), new Color( 0.95f, 0.5f, 0.12f ), new Color( 0.7f, 0.7f, 0.7f ) };
		var plate = GunKit.Paint( c[1], 0.5f, 0.25f );
		var joint = GunKit.Paint( c[0], 0.6f, 0.1f );
		var trim = GunKit.Paint( c[2], 0.5f, 0.3f );
		foreach ( var s in new[] { 1f, -1f } )
		{
			var a = MathX.Rad( s > 0f ? -30f : 210f );   // ten and two
			var on = new Vector3( MathF.Cos( a ) * 0.19f, 0.02f, MathF.Sin( a ) * 0.19f );
			var hand = new Node3D { Name = "Driver Hand", Position = on };
			steer.AddChild( hand );
			PlayerRig.Ellipsoid( hand, new Vector3( 0f, 0.03f, 0f ), 0.06f, new Vector3( 1f, 0.8f, 1.2f ), plate );   // the fist round the rim
			for ( var k = 0; k < 3; k++ ) GunKit.Ball( hand, new Vector3( (k - 1) * 0.035f, -0.03f, 0.03f ), 0.022f, joint );   // finger links under it
			GunKit.Rod( hand, new Vector3( 0f, 0.06f, 0f ), new Vector3( s * 0.12f, 0.45f, 0.15f ), 0.032f, plate, 10 );   // the forearm back toward the driver
			GunKit.Band( hand, new Vector3( 0f, 0.07f, 0f ), 0.04f, 0.03f, trim );
		}
	}

	/// <summary> A round cheesesteak badge on the truck's side (`side` +1 right, -1 left): cream disc, red rim, the sandwich. </summary>
	static void Badge( Node3D n, Vector3 at, float side, Material rim, Material face )
	{
		var normal = new Vector3( side, 0f, 0f );
		GunKit.Cap( n, at, normal, 0.42f, 0.03f, rim );
		GunKit.Cap( n, at + normal * 0.02f, normal, 0.36f, 0.03f, face );
		var b = new Node3D { Name = "Badge", Position = at + normal * 0.07f, Basis = new Basis( Vector3.Back, side * MathF.PI * 0.5f ), Scale = Vector3.One * 1.1f };
		n.AddChild( b );
		Cheesesteak( b );
	}

	/// <summary> A cheesesteak along Z, about 0.6 long: a split roll, chopped steak piled in it, melted cheese running over. </summary>
	public static void Cheesesteak( Node3D at )
	{
		var roll = GunKit.Paint( new Color( 0.85f, 0.6f, 0.3f ), 0.6f );
		var crumb = GunKit.Paint( new Color( 0.97f, 0.9f, 0.72f ), 0.8f );
		var steak = GunKit.Paint( new Color( 0.42f, 0.2f, 0.1f ), 0.7f );
		var cheese = GunKit.Paint( new Color( 1f, 0.8f, 0.15f ), 0.35f, 0f, 0.3f );
		var onion = GunKit.Paint( new Color( 0.95f, 0.88f, 0.6f ), 0.5f );
		PlayerRig.Ellipsoid( at, new Vector3( 0f, -0.02f, 0f ), 0.1f, new Vector3( 1.1f, 0.65f, 3.2f ), roll );
		PlayerRig.Ellipsoid( at, new Vector3( 0f, 0.02f, 0f ), 0.09f, new Vector3( 0.8f, 0.35f, 3f ), crumb );
		for ( var i = 0; i < 6; i++ )
			PlayerRig.Ellipsoid( at, new Vector3( (i % 2 == 0 ? 0.03f : -0.03f), 0.07f, -0.22f + i * 0.088f ), 0.06f, new Vector3( 1.2f, 0.7f, 1f ), steak );
		PlayerRig.Ellipsoid( at, new Vector3( 0f, 0.1f, 0f ), 0.08f, new Vector3( 1.15f, 0.35f, 3.2f ), cheese );
		foreach ( var (x, z) in new[] { (0.08f, -0.15f), (-0.08f, 0.02f), (0.08f, 0.17f) } )
			GunKit.Ball( at, new Vector3( x, 0.03f, z ), 0.035f, cheese );   // drips over the edge
		foreach ( var z in new[] { -0.1f, 0.08f } ) PlayerRig.Ellipsoid( at, new Vector3( 0.02f, 0.13f, z ), 0.03f, new Vector3( 1.5f, 0.5f, 0.6f ), onion );
	}
}

/// <summary>
/// The mallet is swung one-handed: after the animation, the rig's left arm is shrunk to nothing so only the right arm
/// and fist show on the handle (first person; third person draws its own arms).
/// </summary>
public partial class OneHandGrip : SkeletonModifier3D
{
	int upper = -1, upperR = -1, lowerR = -1;
	const float Tiny = 0.001f;

	public override void _ProcessModificationWithDelta( double delta )
	{
		var skeleton = GetSkeleton();
		if ( skeleton is null ) return;
		if ( upper < 0 ) { upper = skeleton.FindBone( "upper_L" ); upperR = skeleton.FindBone( "upper_R" ); lowerR = skeleton.FindBone( "lower_R" ); }
		if ( upper >= 0 ) skeleton.SetBonePoseScale( upper, Vector3.One * Tiny );
		// The right upper arm and shoulder too (user's ask: no shoulder in view after a smash): the forearm is scaled and
		// moved back so the elbow, fist and handle stay exactly where they were; only the upper arm goes.
		if ( upperR >= 0 && lowerR >= 0 )
		{
			var elbow = skeleton.GetBonePosePosition( lowerR );
			skeleton.SetBonePoseScale( upperR, Vector3.One * Tiny );
			skeleton.SetBonePoseScale( lowerR, Vector3.One / Tiny );
			skeleton.SetBonePosePosition( lowerR, elbow / Tiny );
		}
	}
}
