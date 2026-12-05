using Godot;

/// <summary> Damage dealt to something (s&box DamageInfo). </summary>
public struct DamageInfo
{
	public float Damage;
	public Node Attacker;
	public Vector3 Position;
	public Vector3 Origin;
	/// <summary> Goes through shields and armour (the mantis shrimp's shell cracker, issue #57): no perk shield, Guard, spear block or Hermit's Shell. </summary>
	public bool Pierce;
}

/// <summary> Port of s&box Health: hit points for players and enemies. Damage just calls OnDamage. </summary>
public partial class Health : Node
{
	public float MaxHealth = 100f;
	public float Current;
	public bool IsDead;
	/// <summary> Dev tool: ignore all damage while set. </summary>
	public bool Invulnerable;
	public float Fraction => MaxHealth > 0f ? Current / MaxHealth : 0f;
	public TimeSince TimeSinceDamaged { get; private set; } = 999f;

	/// <summary> Something in front of this health (the player's shield): given a hit, returns the damage that gets through. </summary>
	public Func<DamageInfo, float> Absorb;
	public event Action<DamageInfo> Damaged;
	public event Action Died;

	public override void _Ready()
	{
		Name = "Health";
		if ( Current <= 0f && !IsDead ) Current = MaxHealth;
	}

	public void OnDamage( DamageInfo damage )
	{
		if ( IsDead || damage.Damage <= 0f || Invulnerable ) return;
		// Online: another player's robot is hurt on its owner's machine, not here (its health comes over the network).
		if ( GetParent() is PlayerController { IsRemote: true } remote ) { NetHits.PlayerHurt( remote, damage ); return; }
		// Online: the host's creatures take every hit there and send it; a joiner's copy only takes what was sent.
		if ( GetParent() is Creature creature && NetCreatures.InterceptHealth( creature, ref damage ) ) return;
		if ( DockHouse.Diving && GetParent() is PlayerController or PlayerSurvivor ) return;   // can't be hurt on the way down
		// Downed (co-op): nothing more lands; it waits for a teammate or bleeds out.
		var downable = GetParent() is PlayerController ? GetParent().GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" ) : null;
		if ( downable is { Downed: true } ) return;
		if ( DevFlags.OneShot && GetParent() is not PlayerController ) damage.Damage = MathF.Max( damage.Damage, Current );
		if ( Absorb is not null ) { damage.Damage = Absorb( damage ); if ( damage.Damage <= 0f ) return; }
		// Bubble Prison (Vac-Bot's skill): an enemy in a bubble takes more from everything.
		if ( GetParent() is Creature { Bubbled: true } ) damage.Damage *= SkillFx.PrisonScale( Skills.Rank( SkillId.BubblePrison ) );
		Current = MathF.Max( 0f, Current - damage.Damage );
		TimeSinceDamaged = 0f;
		Damaged?.Invoke( damage );
		if ( Current <= 0f && !IsDead )
		{
			if ( downable is not null && downable.TryGoDown() ) return;   // online with a teammate up: down, not dead
			IsDead = true;
			Died?.Invoke();
			if ( GetParent() is Node3D body && body is not PlayerController )
			{
				Sfx.Play( "creature_death", body.GlobalPosition, 0.9f, Rng.Float( 0.9f, 1.1f ) );
				if ( !DockHouse.Diving ) PerkPickup.MaybeDrop( body );   // none mid-dive: they'd land far away
			}
		}
	}

	/// <summary> Dead now, without a hit (online: another player's robot died on its owner's machine). </summary>
	public void Kill()
	{
		if ( IsDead ) return;
		Current = 0f;
		IsDead = true;
		Died?.Invoke();
	}

	public void Heal( float amount )
	{
		if ( IsDead ) return;
		Current = MathF.Min( MaxHealth, Current + amount );
	}

	public void IncreaseMax( float amount )
	{
		MaxHealth += amount;
		Current = MaxHealth;
	}

	public void ResetTo( float maxHealth )
	{
		MaxHealth = maxHealth;
		Current = maxHealth;
		IsDead = false;
		TimeSinceDamaged = 999f;
	}
}

/// <summary> Port of s&box DevFlags: switches the dev menu flips. </summary>
public static class DevFlags
{
	/// <summary> Any hit on an enemy kills it. </summary>
	public static bool OneShot;
	/// <summary> Enemies stop thinking; projectiles hang in the air. </summary>
	public static bool FreezeEnemies;
	/// <summary> Fly through walls (the dev menu drives the player). </summary>
	public static bool Noclip;
	public static bool HideHud;
	public static bool HideWeapon;
	/// <summary> Camera detached from the player and flown separately. </summary>
	public static bool FreeCam;
	public static Vector3 FreeCamPosition;
	public static Angles FreeCamAngles;
	/// <summary> Placing enemies: left click spawns at the crosshair, so the gun doesn't fire. </summary>
	public static bool Placing;
	/// <summary> Field of view override; 0 = the game's own. </summary>
	public static float Fov;
	public static bool ShowHitboxes;
	public static bool ShowStats;

	public static void Reset()
	{
		FreezeEnemies = Noclip = Placing = HideHud = HideWeapon = FreeCam = OneShot = ShowHitboxes = ShowStats = false;
		Fov = 0f;
	}
}
