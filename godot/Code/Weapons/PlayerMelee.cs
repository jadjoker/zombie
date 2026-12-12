using Godot;

/// <summary>
/// Port of s&box PlayerMelee: press Melee (mouse 5) to swing the fire axe. Works with any gun in hand, hides the gun
/// during the swing and cleaves everything in front of you with a fan of sphere sweeps. Swings alternate right and
/// left, each playing the rigged axe model's own animation.
/// </summary>
public partial class PlayerMelee : Node
{
	public float Damage = 70f;
	public float Reach = 110f * U.In;
	public float Radius = 16f * U.In;
	public float ArcDegrees = 38f;
	public float Impulse = 320f * U.In;
	public float Cooldown = 0.55f;
	public float WindUp = 0.24f;

	public bool IsSwinging => Swing < Cooldown;
	/// <summary> Seconds since the swing started, and which way it goes (for the third-person body). </summary>
	public float SwingTime => Swing;
	public bool LeftSwing => leftSwing;
	TimeSince Swing = 999f;
	bool struck;
	bool leftSwing;
	ViewModelAxe axe;
	readonly HashSet<object> hitThisSwing = new();

	PlayerController controller;
	WeaponInventory inventory;
	PlayerWeapon Weapon => inventory?.Current;

	public override void _Ready()
	{
		Name = "PlayerMelee";
		controller = GetParent<PlayerController>();
		inventory = controller.GetNodeOrNull<WeaponInventory>( "WeaponInventory" );
		CallDeferred( MethodName.HookWeapons );
	}

	void HookWeapons()
	{
		foreach ( var w in controller.GetChildren().OfType<PlayerWeapon>() ) w.MeleeActive = () => IsSwinging;
	}

	public override void _Process( double delta )
	{
		using var remoteSounds = Sfx.Remote( controller );   // online: another player's robot is heard where it is
		if ( !controller.Downed && !controller.HandsFull && !controller.Driving && controller.In.JustPressed( "melee" ) && !(PlayerPerks.Of( GetParent() )?.BlastPressed ?? false) && Swing >= Cooldown && (controller.IsRemote || (!PlayerSurvivor.LocalDead && !PlayerSurvivor.LocalDowned && !DevFlags.Placing && !DevFlags.FreeCam && !DockHouse.WeaponsHeld && !DevMenu.IsOpen && !PlayerWeapon.MouseFree)) ) TestSwing();
		if ( !struck && Swing >= WindUp && Swing < Cooldown )
		{
			struck = true;
			Strike();
		}
		UpdateView();
	}

	/// <summary> Swings as if the button was pressed (also the testing hook). </summary>
	public void TestSwing()
	{
		Swing = 0f;
		Sfx.Play2D( "axe_swing" );
		struck = false;
		leftSwing = !leftSwing;
		hitThisSwing.Clear();
		axe?.Play( leftSwing );
	}

	/// <summary> A strike from another weapon (the Trident-Bot's spear, the Hook-Bot's hook hand): its own reach, width, damage and fan, hits marked on it. </summary>
	public void StrikeWith( float reach, float radius, float damage, PlayerWeapon weapon, float arcDegrees = -1f, float pitchUp = 0f, float pitchDown = 0f )
	{
		var (oldReach, oldRadius, oldDamage, oldArc) = (Reach, Radius, Damage, ArcDegrees);
		(Reach, Radius, Damage) = (reach, radius, damage);
		if ( arcDegrees >= 0f ) ArcDegrees = arcDegrees;
		(this.pitchUp, this.pitchDown) = (pitchUp, pitchDown);
		hitThisSwing.Clear();
		struckThis.Clear();
		strikeWeapon = weapon;
		Strike();
		strikeWeapon = null;
		(this.pitchUp, this.pitchDown) = (0f, 0f);
		(Reach, Radius, Damage, ArcDegrees) = (oldReach, oldRadius, oldDamage, oldArc);
	}

	/// <summary> A strike that also fans up and down (the Chef-Bot's mallet comes down from above through the crosshair). </summary>
	float pitchUp, pitchDown;

	PlayerWeapon strikeWeapon;
	readonly List<Creature> struckThis = new();
	/// <summary> The enemies the last `StrikeWith` hit, the crosshair's first (the Hook-Bot's yank takes that one). </summary>
	public IReadOnlyList<Creature> Struck => struckThis;

	/// <summary>
	/// Every melee strike, by any robot's melee weapon (the axe swing, the spear's thrust, anything added later that
	/// strikes through here): the mimic octopus's grabbed player cuts the tentacle holding them with it.
	/// </summary>
	public static event Action<PlayerController> Swung;

	static readonly int[] FanYaw = { 0, -1, 1, -2, 2 };
	static readonly float[] FanPitch = { 0f, -1f, 1f / 3f, 2f / 3f, 1f };

	void Strike()
	{
		Swung?.Invoke( controller );
		var camera = controller.Camera;
		// From the eye, along the aim: in third person the camera sits well behind the robot (CameraOffset, 6.5 m), so a
		// strike measured from it ended behind the robot's own back. The camera is straight behind the eye, so the
		// eye's line is the crosshair's.
		var start = controller.ThirdPerson ? controller.EyeTransform.Origin : camera.GlobalPosition;
		var basis = camera.GlobalBasis;
		var anyHit = false;
		var exclude = new Godot.Collections.Array<Rid> { controller.GetRid() };
		// The crosshair's own trace first, then outwards: a mob hit by several traces takes its one blow (the mallet's)
		// where it was aimed at, not on whichever leg the edge of the fan found first.
		var rows = pitchUp > 0f || pitchDown > 0f ? 5 : 1;
		for ( var j = 0; j < rows; j++ )
		{
			var pitch = rows == 1 ? 0f : FanPitch[j] < 0f ? FanPitch[j] * pitchDown : FanPitch[j] * pitchUp;
			for ( var n = 0; n < 5; n++ )
			{
				var i = FanYaw[n];
				var direction = -(basis * Basis.FromEuler( new Vector3( MathX.Rad( pitch ), MathX.Rad( i * ArcDegrees * 0.5f ), 0f ) )).Z;
				var tr = Trace.Sphere( controller, Radius, start, start + direction * Reach, Layers.World | Layers.Creature | Layers.Gib, exclude );
				if ( tr.Hit && Hit( tr, start, direction ) ) anyHit = true;
			}
		}
		var juice = controller.GetNodeOrNull<CameraJuice>( "CameraJuice" );
		juice?.Shake( anyHit ? 0.45f : 0.12f );
		juice?.KickFov( anyHit ? 2.5f : 0.8f );
		if ( anyHit ) (strikeWeapon ?? Weapon)?.MarkHit();
	}

	bool Hit( TraceResult tr, Vector3 start, Vector3 direction )
	{
		if ( tr.Node is null ) return false;
		var shootable = Shootables.Find( tr.Node );
		// A junk pile wears down, and the blow lands like one on the sea floor.
		if ( shootable is JunkPile pile ) { if ( hitThisSwing.Add( pile ) ) pile.ReceiveShot( Damage, tr.Node, direction, tr.HitPosition, start, controller, true ); shootable = null; }
		if ( shootable is not null && shootable.ShotOwner is not null )
		{
			if ( shootable.IsDead || !hitThisSwing.Add( tr.Node ) ) return false;
			var wasAlive = !shootable.IsDead;
			Fx.ImpactFlesh( tr.HitPosition, -direction, new Color( 0.9f, 0.3f, 0.2f ) );
			if ( strikeWeapon is not { Mallet: true } ) Sfx.Play( "axe_hit", tr.HitPosition, 0.9f, Rng.Float( 0.9f, 1.1f ) );   // the mallet has its own smash (MalletHit)
			// The axe's own tree (Lumberjack) and the spear's (Barbed Tip).
			var axe = strikeWeapon is null;
			var victim = SkillFx.EnemyOf( tr.Node );
			var firstOnIt = hitThisSwing.Add( shootable.ShotOwner );
			if ( victim is not null && !struckThis.Contains( victim ) ) struckThis.Add( victim );
			if ( !firstOnIt && strikeWeapon is { Mallet: true } ) return true;   // its fan of traces can find several parts of one mob: one blow each
			var tender = strikeWeapon is { HarpoonGun: true } ? HookFx.SwordScale( controller, victim ) : strikeWeapon is { Mallet: true } ? ChefCook.Scale( controller, victim ) : 1f;   // Barbed Hooks: reeled enemies; cooked ones take more from the mallet
			shootable.ReceiveShot( Damage * tender * (axe ? 1f + SkillFx.AxePer * Skills.Rank( controller, SkillId.Lumberjack ) : 1f), tr.Node, direction, tr.HitPosition, start, controller, firstOnIt );
			if ( firstOnIt && axe && Skills.Rank( controller, SkillId.Lumberjack ) is var lumber && lumber > 0 )
				controller.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.Health?.Heal( SkillFx.AxeHealPer * lumber );
			if ( firstOnIt && strikeWeapon is { Spear: true } && victim is not null && Skills.Rank( controller, SkillId.BarbedTip ) is var barbs && barbs > 0 )
				Affliction.Apply( victim, Affliction.Kind.Bleed, SkillFx.BleedPer * barbs, SkillFx.BleedTime, controller );
			if ( firstOnIt && strikeWeapon is { Mallet: true } && victim is not null ) strikeWeapon.MalletHit( victim );
			if ( wasAlive && shootable.IsDead ) Weapon?.MarkKill();
			return true;
		}
		if ( tr.Node is Gib gib )
		{
			if ( !hitThisSwing.Add( gib ) ) return false;
			gib.TakeHit( tr.HitPosition, direction, Damage, Impulse * 0.5f / U.In );
			Sfx.Play( "axe_hit", tr.HitPosition, 0.6f, 1.15f );
			return true;
		}
		if ( tr.Node is RigidBody3D body && !body.Freeze && hitThisSwing.Add( body ) )
			body.ApplyImpulse( direction * Impulse * body.Mass * 0.3f, tr.HitPosition - body.GlobalPosition );
		return false;
	}

	void UpdateView()
	{
		var show = !controller.SeenFromOutside && !DevFlags.HideWeapon && !DevFlags.FreeCam && Swing < Cooldown;
		if ( !show ) { if ( axe is not null ) axe.Visible = false; return; }
		if ( axe is null )
		{
			axe = new ViewModelAxe();
			controller.Camera.AddChild( axe );
			axe.Play( leftSwing );
		}
		axe.Visible = true;
	}
}

/// <summary> The rigged first-person axe (gloved hands and all), playing its swing animations. </summary>
public partial class ViewModelAxe : Node3D
{
	AnimationPlayer player;
	Node3D model;
	string skin;

	public override void _Ready()
	{
		Name = "Melee Axe";
		var (root, anim, _) = WeaponModels.Create( "axe" );
		model = root;
		player = anim;
		AddChild( root );
	}

	public void Play( bool left )
	{
		if ( player is null ) return;
		var name = left ? "swing_l" : "swing_r";
		player.Stop();
		player.Play( name, 0f, 1f );
	}

	public override void _Process( double delta )
	{
		if ( skin != WeaponSkins.Current ) { skin = WeaponSkins.Current; WeaponSkins.Apply( model, skin ); }
	}
}
