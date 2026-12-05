using Godot;

/// <summary>
/// The Hook-Bot's mouse 4 move. The grapple casts a line along your aim up to `GrappleRange`: where
/// it bites (rock, wreck or an enemy) you zip along it (the blink's surge, stopping short of what it meets), and a zip
/// into an enemy ends in a boot (Boot Stomp, Leviathan Pull).
/// </summary>
public partial class Jetpack
{
	bool zip;
	Creature zipTarget;
	Vector3 zipPoint;
	MeshInstance3D grappleLine;
	double zipEndedAt = -99;
	int killsAtZip;
	bool seaDogPaid = true;
	float stillFor;
	/// <summary> How long the player has stood still (the Hermit's Shell relic). </summary>
	public float StillFor => stillFor;
	public bool Zipping => zip && Surging;

	static StandardMaterial3D grappleRope;

	/// <summary> Testing aid: grapple as if mouse 4 were tapped. </summary>
	public void TestGrapple() => TryGrapple();

	void TryGrapple()
	{
		if ( Surging ) return;
		var cost = HookFx.GrappleCost * (1f - HookFx.RechargePer * Skill( SkillId.ReelRecharge ));
		if ( Power < cost ) { TimeSinceRefused = 0f; return; }
		var camera = controller.Camera;
		var eye = camera?.GlobalPosition ?? controller.EyeTransform.Origin;
		var forward = camera is not null ? -camera.GlobalBasis.Z : controller.EyeAngles.Forward;
		var range = HookFx.GrappleRange + HookFx.LongCastPer * Skill( SkillId.LongCast );
		var tr = Trace.Ray( controller, eye, eye + forward * range, Layers.World | Layers.Creature, new Godot.Collections.Array<Rid> { controller.GetRid() } );
		if ( !tr.Hit ) { TimeSinceRefused = 0f; Sfx.Play2D( "dry_fire", 0.6f, 0.7f ); return; }
		zipPoint = tr.HitPosition;
		zipTarget = SkillFx.EnemyOf( tr.Node );
		var from = controller.GlobalPosition + Vector3.Up * 1f;
		var to = zipPoint - from;
		var distance = to.Length();
		if ( distance < 1.5f ) return;
		HookFx.Zips++;
		Power -= cost;
		blink = true;
		zip = true;
		surgeWasBlink = true;
		rammed.Clear();
		SurgeStrength = 0.8f;
		surgeDirection = to / distance;
		surgeSpeed = HookFx.GrappleSpeed;
		surgeTotal = surgeLeft = MathX.Clamp( (distance - 1.1f) / (HookFx.GrappleSpeed * U.In), 0.08f, 1.4f );
		timeSinceThrust = 0f;
		controller.PreventGrounding( 0.15f );
		grappleLine ??= GunKit.Line( controller, grappleRope ??= new StandardMaterial3D { AlbedoColor = new Color( 0.86f, 0.74f, 0.5f ), Roughness = 0.8f }, 0.01f );
		Sfx.Play( "grapple_fire", controller.GlobalPosition, 0.9f );
		Sfx.Play( "surge", controller.GlobalPosition, 0.5f, 1.2f );
		Juice?.Shake( 0.15f );
		Juice?.KickFov( 10f );
	}

	/// <summary>
	/// The harpoon shotgun lodged in a boss (user's ask): the line pulls you to it, free and faster than the grapple,
	/// stopping short of it with the boot at the end.
	/// </summary>
	public bool HarpoonZip( Creature boss, Vector3 point )
	{
		if ( Surging || controller.Scripted || boss is null || boss.IsDead ) return false;
		var from = controller.GlobalPosition + Vector3.Up * 1f;
		var to = point - from;
		var distance = to.Length();
		if ( distance < HookFx.BossPullStop + 0.5f ) return false;
		HookFx.BossPulls++;
		zipPoint = point;
		zipTarget = boss;
		blink = true;
		zip = true;
		surgeWasBlink = true;
		rammed.Clear();
		SurgeStrength = 0.8f;
		surgeDirection = to / distance;
		// A boss reels you in 30% slower than a heavy mob (user's ask 12/3).
		surgeSpeed = HookFx.BossPullSpeed * (HookFx.IsBoss( boss ) ? HookFx.BossPullScale : 1f);
		surgeTotal = surgeLeft = MathX.Clamp( (distance - HookFx.BossPullStop) / (surgeSpeed * U.In), 0.06f, 1.2f / (HookFx.IsBoss( boss ) ? HookFx.BossPullScale : 1f) );
		timeSinceThrust = 0f;
		controller.PreventGrounding( 0.15f );
		grappleLine ??= GunKit.Line( controller, grappleRope ??= new StandardMaterial3D { AlbedoColor = new Color( 0.86f, 0.74f, 0.5f ), Roughness = 0.8f }, 0.01f );
		Sfx.Play( "surge", controller.GlobalPosition, 0.5f, 1.3f );
		Juice?.Shake( 0.2f );
		Juice?.KickFov( 12f );
		return true;
	}

	/// <summary> The zip is over: Momentum, and a boot (or Leviathan Pull's slam) into the enemy it was cast at. </summary>
	void ZipArrived( Node3D hitEnemy )
	{
		if ( !zip ) return;
		zip = false;
		zipEndedAt = Clock.Now;
		killsAtZip = controller.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.Kills ?? 0;
		seaDogPaid = false;
		if ( grappleLine is not null ) grappleLine.Visible = false;
		var momentum = Skill( SkillId.Momentum );
		if ( momentum > 0 && PlayerPerks.Of( controller ) is { } perks ) { perks.Boost = HookFx.MomentumPer * momentum; perks.BoostUntil = Clock.Now + HookFx.MomentumTime; }
		var target = zipTarget is { IsDead: false } t && IsInstanceValid( t ) && t.GlobalPosition.DistanceTo( controller.GlobalPosition ) < 4f ? t
			: hitEnemy is Creature { IsEnemy: true, IsDead: false } h ? h : null;
		zipTarget = null;
		if ( target is null ) return;
		HookFx.Kicks++;
		var at = controller.GlobalPosition + Vector3.Up;
		SkillFx.HitPart( target, HookFx.ZipKick + HookFx.StompPer * Skill( SkillId.BootStomp ), at, controller );
		SkillFx.Shove( target, surgeDirection.Flat().SafeNormal() * 1.6f );
		if ( !target.IsDead ) target.Stun( 0.3f );
		Sfx.Play( "axe_hit", at, 0.9f, 0.8f );
		Juice?.Shake( 0.35f );
		Controls.Rumble( 0.4f );
		var lev = Skill( SkillId.LeviathanPull );
		if ( lev <= 0 ) return;
		// Leviathan Pull: the boot becomes a slam that drags everything near into it.
		HookFx.Slams++;
		var centre = target.GlobalPosition;
		var damage = HookFx.LeviathanDamage( lev );
		SkillFx.HitPart( target, damage, at, controller );
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( c == target || !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
			var d = c.GlobalPosition.DistanceTo( centre );
			if ( d > HookFx.LeviathanRadius ) continue;
			if ( c.Pullable ) c.Pull( (centre - c.GlobalPosition) * 0.6f );
			SkillFx.HitPart( c, damage * 0.5f, centre, controller );
			if ( !c.IsDead ) c.Stun( 0.5f );
		}
		Shockwave.Spawn( GetTree().CurrentScene, centre + Vector3.Up * 0.5f, HookFx.LeviathanRadius, new Color( 0.35f, 0.25f, 0.75f ) );
		Jetpack.SlamBubbles( centre, Vector3.Up, 1f );
		Sfx.Play( "kraken_slam", centre, 0.9f, 1.2f );
		Juice?.Shake( 0.7f );
	}

	/// <summary> Each frame: the grapple's line, the eye height, stillness, Sea Dog's heal. </summary>
	void MoveSkills( float dt )
	{
		if ( zip && grappleLine is not null )
		{
			var hand = controller.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => w.Active )?.LinePoint() ?? controller.GlobalPosition + Vector3.Up;
			var end = zipTarget is { IsDead: false } t && IsInstanceValid( t ) ? SkillFx.NearestPart( t, hand ) : zipPoint;
			GunKit.Lay( grappleLine, hand, end );
		}
		if ( Rolling ) { }   // the roll keeps the view low (JetpackToys)
		else if ( controller.EyeDrop > 0.001f ) controller.EyeDrop = MathX.Lerp( controller.EyeDrop, 0f, 1f - MathF.Exp( -10f * dt ) );
		else controller.EyeDrop = 0f;
		stillFor = controller.Velocity.Length() < 0.4f && controller.IsOnGround ? stillFor + dt : 0f;
		var seaDog = Skill( SkillId.SeaDog );
		if ( !seaDogPaid && seaDog > 0 && Clock.Now - zipEndedAt < HookFx.SeaDogTime && controller.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" ) is { } s && s.Kills > killsAtZip )
		{
			seaDogPaid = true;
			HookFx.SeaDogHeals++;
			s.Health?.Heal( HookFx.SeaDogPer * seaDog );
		}
	}
}
