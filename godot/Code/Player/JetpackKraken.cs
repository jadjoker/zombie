using Godot;

/// <summary>
/// The Kraken-Bot's mouse 4 (issue #52): Tentacle Vault, a tentacle slapped down behind the robot flings it forward and
/// up. Double Jump (Abyss tree) lets it vault again in the air (cheaper); Crash Landing makes the landing a slam that hurts
/// and throws the small mobs round it. Call of the Deep (the Abyss capstone) comes with a vault when it is ready (user's
/// ask, #54): a giant tentacle rises behind the robot as it flies and crashes down where it lands.
/// </summary>
public partial class Jetpack
{
	bool vaulting;
	double vaultAt = -99, callAt = -99;
	int airVaults;
	float vaultArmLeft;
	Vector3 vaultFoot;
	KrakenTentacle vaultArm;
	KrakenCall pendingCall;
	/// <summary> Tests: vaults made and when the last one landed. </summary>
	public int Vaults { get; private set; }
	public double VaultLanded { get; private set; } = -99;
	public bool Vaulting => vaulting;
	public float CallCooldownLeft => MathF.Max( 0f, (float)(callAt + KrakenFx.CallCooldown - Clock.Now) );

	public void TestVault() => TryVault();

	void TryVault()
	{
		if ( Surging || dashing ) return;
		var air = !controller.IsOnGround && controller.TimeSinceGrounded > 0.15f;
		if ( air && airVaults >= Skill( SkillId.DoubleJump ) ) { TimeSinceRefused = 0f; return; }
		var cost = KrakenFx.VaultCost * MathF.Max( 0.4f, 1f - KrakenFx.QuickRecoilPer * Skill( SkillId.QuickRecoil ) ) * (air ? 1f - KrakenFx.AirVaultDiscount : 1f);
		if ( Power < cost ) { TimeSinceRefused = 0f; return; }
		Power -= cost;
		timeSinceThrust = 0f;
		if ( air ) airVaults++;
		var camera = controller.Camera;
		var forward = (camera is not null && !controller.IsRemote ? -camera.GlobalBasis.Z : controller.EyeAngles.Forward).Flat().SafeNormal();
		if ( forward == Vector3.Zero ) forward = Vector3.Forward;
		var leap = 1f + KrakenFx.LongLeapPer * Skill( SkillId.LongLeap );
		controller.Velocity = forward * KrakenFx.VaultForward * leap + Vector3.Up * KrakenFx.VaultUp * (1f + 0.5f * (leap - 1f));
		controller.PreventGrounding( 0.2f );
		TimeSinceSurgeEnded = 0f;   // lifts the walk speed cap for the flight
		vaulting = true;
		vaultAt = Clock.Now;
		Vaults++;
		KrakenFx.Vaults++;
		// The tentacle slaps down behind and pushes off (in the air it slaps at the water below).
		var feet = controller.GlobalPosition;
		vaultFoot = air ? feet - forward * 1.2f + Vector3.Down * 1.5f : KrakenFx.Ground( controller, feet - forward * 1.4f );
		vaultArmLeft = 0.35f;
		SeaStir.SiltRing( vaultFoot, air ? 0.2f : 0.4f );
		for ( var i = 0; i < 10; i++ ) WaterBubble.Create( vaultFoot + Rng.InSphere( 0.4f ), Rng.Float( 0.5f, 1.1f ), 0f, Rng.Float( 0.3f, 0.7f ) );
		Sfx.Play( "kraken_vault", feet, 0.85f, air ? 1.15f : Rng.Float( 0.95f, 1.05f ) );
		Juice?.Shake( 0.2f );
		Juice?.KickFov( 9f );
		Controls.Rumble( 0.3f );
		CallWithVault( forward );
	}

	/// <summary> Call of the Deep, if ready: the giant tentacle follows the vault and comes down where it lands. </summary>
	void CallWithVault( Vector3 forward )
	{
		var n = Skill( SkillId.CallOfTheDeep );
		if ( n <= 0 || Clock.Now - callAt < KrakenFx.CallCooldown ) return;
		if ( pendingCall is not null && GodotObject.IsInstanceValid( pendingCall ) && pendingCall.Waiting ) { pendingCall.Track( KrakenFx.Ground( controller, controller.GlobalPosition ), forward ); return; }   // a second (air) vault keeps the same one
		callAt = Clock.Now;
		var weapon = controller.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => w.OctoGun || w.Siphon );
		pendingCall = KrakenCall.Summon( controller, weapon, KrakenFx.Ground( controller, controller.GlobalPosition ), forward, KrakenFx.CallDamage( n ) * (weapon?.UpgradeScale ?? 1f), true );
	}

	/// <summary> Each frame: the vault's tentacle, its landing, and Call of the Deep's key. </summary>
	void KrakenSkills( float dt )
	{
		if ( controller.IsOnGround && Clock.Now - vaultAt > 0.25 ) airVaults = 0;
		if ( vaultArmLeft > 0f )
		{
			vaultArmLeft -= dt;
			vaultArm ??= KrakenTentacle.Make( controller, "Vault Arm" );
			var hip = controller.GlobalPosition + Vector3.Up * 0.9f;
			var t = 1f - MathX.Clamp( vaultArmLeft / 0.35f, 0f, 1f );
			var foot = vaultFoot + Vector3.Up * t * 0.4f;
			if ( vaultArmLeft <= 0f || DevFlags.HideWeapon ) vaultArm.Hide();
			else vaultArm.Curve( hip, hip.Lerp( foot, 0.5f ) + Vector3.Up * 0.5f, foot, 0.16f, 0.06f, 0.08f );
		}
		if ( vaulting && pendingCall is not null && GodotObject.IsInstanceValid( pendingCall ) && pendingCall.Waiting )
			pendingCall.Track( KrakenFx.Ground( controller, controller.GlobalPosition ), controller.Velocity.Flat().SafeNormal() );
		if ( vaulting && Clock.Now - vaultAt > 0.2 && (controller.IsOnGround || Clock.Now - vaultAt > 3.0) ) VaultLand();
	}

	/// <summary> Down: with Crash Landing a slam that hurts and throws the small mobs round it. </summary>
	void VaultLand()
	{
		vaulting = false;
		VaultLanded = Clock.Now;
		if ( pendingCall is not null && GodotObject.IsInstanceValid( pendingCall ) ) pendingCall.Land( KrakenFx.Ground( controller, controller.GlobalPosition ) );
		pendingCall = null;
		BottomFeeder();
		var n = Skill( SkillId.CrashLanding );
		if ( n <= 0 ) return;
		KrakenFx.Crashes++;
		var at = controller.GlobalPosition;
		var weapon = controller.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => w.OctoGun || w.Siphon );
		var scale = weapon?.UpgradeScale ?? 1f;
		foreach ( var c in KrakenFx.Near( at + Vector3.Up * 0.5f, KrakenFx.CrashRadius ) )
		{
			SkillFx.HitPart( c, KrakenFx.CrashDamage( n ) * scale, at, controller );
			if ( c.IsDead ) continue;
			var out_ = (c.GlobalPosition - at).Flat().SafeNormal();
			if ( KrakenFx.Launchable( c ) ) KrakenFlight.Launch( controller, weapon, c, Vector3.Up * 5f + out_ * 3f );
			else KrakenFx.Stagger( c, 0.4f );
		}
		Shockwave.Spawn( GetTree().CurrentScene, at + Vector3.Up * 0.15f, KrakenFx.CrashRadius, KrakenFx.Maroon );
		SeaStir.SiltRing( at, 0.6f );
		Sfx.Play( "anchor_slam", at, 0.8f, 0.8f );
		Juice?.Shake( 0.35f );
	}

	/// <summary> Bottom Feeder (Abyss tree): a vault landing sticks a Siphon sucker on every enemy close by. </summary>
	void BottomFeeder()
	{
		var n = Skill( SkillId.BottomFeeder );
		if ( n <= 0 ) return;
		var at = controller.GlobalPosition;
		foreach ( var c in KrakenFx.Near( at + Vector3.Up * 0.5f, SiphonFx.FeederRadius( n ) ) )
			if ( Sucker.StickNear( controller, c, at + Vector3.Up * 0.5f ) is not null ) SiphonFx.Fed++;
	}
}
