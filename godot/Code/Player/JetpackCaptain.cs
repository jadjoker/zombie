using Godot;

/// <summary>
/// Captain-Bot's mouse 4: Drop Anchor. A short hop, then the robot plunges straight down behind a hanging anchor and
/// slams the floor: it hurts everything round the landing, throws the small mobs up and staggers bosses. Admiralty tree:
/// Deep Draft (harder slam), Man Overboard (higher throw, dazed), Quick Moor (cheaper), Ship's Bell (drags enemies to the
/// landing spot on the way down), Fire at Will (chain shots at the nearest enemies on landing).
/// Every machine runs this for every robot (like the vault); hits go through `SkillFx.HitPart` and the throws through
/// `KrakenFlight.Launch`, which only really happen on the host's copy.
/// </summary>
public partial class Jetpack
{
	enum DropStage { None, Hop, Plunge }
	DropStage dropStage;
	double dropAt = -99, plungeAt = -99;
	KrakenFlail dropAnchor;
	/// <summary> Tests: Drop Anchors made and when the last one landed. </summary>
	public int Drops { get; private set; }
	public double DropLanded { get; private set; } = -99;
	public bool Dropping => dropStage != DropStage.None;

	public void TestDropAnchor() => TryDropAnchor();

	PlayerWeapon CaptainWeapon => controller.GetNodeOrNull<WeaponInventory>( "WeaponInventory" )?.Weapons.FirstOrDefault( w => w.ChainGun )
		?? controller.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => w.ChainGun || w.Anchor );

	public float DropCostNow => CaptainFx.DropCost * MathF.Max( 0.5f, 1f - CaptainFx.QuickMoorPer * Skill( SkillId.QuickMoor ) );

	void TryDropAnchor()
	{
		if ( Surging || dashing || Dropping ) return;
		var cost = DropCostNow;
		if ( Power < cost ) { TimeSinceRefused = 0f; return; }
		Power -= cost;
		timeSinceThrust = 0f;
		var air = !controller.IsOnGround && controller.TimeSinceGrounded > 0.15f;
		var v = controller.Velocity;
		controller.Velocity = new Vector3( v.X * 0.4f, air ? MathF.Max( v.Y, 2.5f ) : CaptainFx.DropHop, v.Z * 0.4f );
		controller.PreventGrounding( 0.2f );
		dropStage = DropStage.Hop;
		dropAt = Clock.Now;
		Drops++;
		CaptainFx.Drops++;
		Sfx.Play( "anchor_chain", controller.GlobalPosition, 0.8f, 1.1f );
		Juice?.KickFov( 5f );
		RingBell();
	}

	/// <summary> Each frame: the hop, the plunge and the landing. </summary>
	void CaptainSkills( float dt )
	{
		if ( dropStage == DropStage.None ) { dropAnchor?.Hide(); return; }
		var feet = controller.GlobalPosition;
		if ( dropStage == DropStage.Hop )
		{
			var hop = !controller.IsOnGround && controller.TimeSinceGrounded > 0.15f && Clock.Now - dropAt < 0.05 ? 0.12 : CaptainFx.DropHopTime;
			if ( Clock.Now - dropAt >= hop || (controller.Velocity.Y <= 0f && Clock.Now - dropAt > 0.08) ) StartPlunge();
		}
		if ( dropStage == DropStage.Plunge )
		{
			controller.Velocity = new Vector3( 0f, -CaptainFx.DropSpeed, 0f );
			// Down: on the floor, or (a remote copy, whose grounding lags) the floor right under the feet; 3 s at most.
			var floor = Trace.Ray( controller, feet + Vector3.Up * 0.3f, feet + Vector3.Down * 0.35f, Layers.World );
			if ( Clock.Now - plungeAt > 0.05 && (controller.IsOnGround || floor.Hit || Clock.Now - plungeAt > 3.0) ) { DropLand(); return; }
		}
		// The anchor hangs under the robot on its chain, crown down.
		if ( DevFlags.HideWeapon ) { dropAnchor?.Hide(); return; }
		dropAnchor ??= KrakenFlail.Make( controller );
		var hip = feet + Vector3.Up * 0.8f;
		var drop = dropStage == DropStage.Plunge ? 0.9f : 0.3f + 0.6f * MathX.Clamp( (float)(Clock.Now - dropAt) / CaptainFx.DropHopTime, 0f, 1f );
		dropAnchor.Place( hip, feet + Vector3.Down * drop, Vector3.Down );
	}

	void StartPlunge()
	{
		dropStage = DropStage.Plunge;
		plungeAt = Clock.Now;
		controller.Velocity = new Vector3( 0f, -CaptainFx.DropSpeed, 0f );
		Sfx.Play( "anchor_swing", controller.GlobalPosition, 0.8f, 0.8f );
	}

	/// <summary>
	/// Ship's Bell: as the hop starts the bell rings and drags the enemies round the landing spot in, timed to get there
	/// about when the anchor lands (the slam then throws them).
	/// </summary>
	void RingBell()
	{
		var n = Skill( SkillId.ShipsBell );
		if ( n <= 0 ) return;
		CaptainFx.Bells++;
		var spot = KrakenFx.Ground( controller, controller.GlobalPosition );
		Sfx.Play( "mantis_bell", spot, 0.9f, 0.9f );
		Shockwave.Spawn( GetTree().CurrentScene, spot + Vector3.Up * 0.2f, CaptainFx.BellRange( n ), CaptainFx.Gold );
		var weapon = CaptainWeapon;
		foreach ( var c in KrakenFx.Near( spot + Vector3.Up * 0.5f, CaptainFx.BellRange( n ) ) )
		{
			var to = (spot - c.GlobalPosition).Flat();
			var gap = to.Length() - 1.2f;   // to the robot's feet, not into it
			if ( gap < 0.5f ) continue;
			if ( KrakenFx.Launchable( c ) ) KrakenFlight.Launch( controller, weapon, c, to.SafeNormal() * MathF.Min( gap / CaptainFx.BellTime, CaptainFx.BellPull ) + Vector3.Up * 2.5f );
			else KrakenFx.Stagger( c, 0.3f );
		}
	}

	/// <summary> The slam: damage round the landing, the small mobs thrown up (Man Overboard: higher, dazed), bosses staggered. </summary>
	void DropLand()
	{
		dropStage = DropStage.None;
		dropAnchor?.Hide();
		DropLanded = Clock.Now;
		controller.Velocity = Vector3.Zero;
		var at = controller.GlobalPosition;
		var weapon = CaptainWeapon;
		var scale = weapon?.UpgradeScale ?? 1f;
		var damage = CaptainFx.DropDamage * (1f + CaptainFx.DeepDraftPer * Skill( SkillId.DeepDraft )) * scale;
		var overboard = Skill( SkillId.ManOverboard );
		foreach ( var c in KrakenFx.Near( at + Vector3.Up * 0.5f, CaptainFx.DropRadius ) )
		{
			CaptainFx.DropHits++;
			SkillFx.HitPart( c, damage, at, controller );
			if ( c.IsDead ) continue;
			var out_ = (c.GlobalPosition - at).Flat().SafeNormal();
			if ( KrakenFx.Launchable( c ) )
			{
				KrakenFlight.Launch( controller, weapon, c, Vector3.Up * CaptainFx.DropThrow * (1f + CaptainFx.OverboardPer * overboard) + out_ * 2.5f );
				if ( overboard > 0 ) KrakenFx.Daze( c, 0.8f + CaptainFx.OverboardDaze( overboard ) );
			}
			else KrakenFx.Stagger( c, CaptainFx.DropStagger );
		}
		Shockwave.Spawn( GetTree().CurrentScene, at + Vector3.Up * 0.15f, CaptainFx.DropRadius, CaptainFx.Gold );
		SeaStir.SiltRing( at, 0.8f );
		for ( var i = 0; i < 14; i++ ) WaterBubble.Create( at + Rng.InSphere( 0.8f ) + Vector3.Up * 0.3f, Rng.Float( 0.5f, 1.2f ), 0f, Rng.Float( 0.3f, 0.8f ) );
		Sfx.Play( "anchor_slam", at, 1f, 0.75f );
		Sfx.Play( "anchor_thud", at, 0.8f, 0.9f );
		Juice?.Shake( 0.45f );
		Controls.Rumble( 0.45f );
		// Fire at Will: chain shots at the nearest enemies.
		var shots = Skill( SkillId.FireAtWill );
		if ( shots <= 0 || weapon is null || !weapon.ChainGun ) return;
		var skip = new HashSet<Creature>();
		for ( var i = 0; i < shots; i++ )
		{
			var c = CaptainFx.NearestTo( controller, at + Vector3.Up * 1.4f, CaptainFx.HomeRange * 0.5f, skip );
			if ( c is null ) break;
			skip.Add( c );
			weapon.FreeChainShot( c );
		}
	}

	/// <summary> A dead or respawned robot ends the plunge. </summary>
	void EndDrop()
	{
		dropStage = DropStage.None;
		dropAnchor?.Hide();
	}
}
