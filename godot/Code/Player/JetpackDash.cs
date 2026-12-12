using Godot;

/// <summary>
/// The Eel-Bot's and Chef-Bot's mouse 4 moves, both dashes that go through enemies. Ride the Current turns the robot
/// into a bolt along the aim (bent onto an enemy just beside the crosshair) for up to `RideRange`, untouchable, hurting
/// and charging everything it passes (Storm Trail leaves a crackling path). The Food Truck charges along the ground on a
/// serving cart for `TruckTime`, bowling enemies aside (cooked ones take more; Grease Trail leaves burning oil).
/// </summary>
public partial class Jetpack
{
	bool dashing, dashRide;
	Vector3 dashDir;
	float dashSpeed, dashLeft, trailDrop;
	readonly HashSet<Creature> dashHit = new();
	Node3D cart;
	float steerAngle;
	HazardTrail trail;

	/// <summary> Riding the current (the third person rig flies it superman style, like the splat). </summary>
	public bool Slinging => dashing && dashRide;
	public bool Trucking => dashing && !dashRide;
	public static int Rides, Trucks;

	public void TestRide() => TryRide();
	public void TestTruck() => TryTruck();

	void TryRide()
	{
		if ( Surging || dashing ) return;
		var cost = EelFx.RideCost * MathF.Max( 0.4f, 1f - EelFx.FastCurrentPer * Skill( SkillId.FastCurrent ) );
		if ( Power < cost ) { TimeSinceRefused = 0f; return; }
		var camera = controller.Camera;
		var eye = camera?.GlobalPosition ?? controller.EyeTransform.Origin;
		var aim = camera is not null ? -camera.GlobalBasis.Z : controller.EyeAngles.Forward;
		var range = EelFx.RideRange + EelFx.LongCurrentPer * Skill( SkillId.LongCurrent );
		var from = controller.GlobalPosition + Vector3.Up * 0.9f;
		// Bent onto an enemy just beside the aim, and on through it.
		var dir = aim;
		if ( GoreBall.NearestToLine( eye, aim, range, 2f ) is { } target ) { dir = (target - from).SafeNormal(); range = MathF.Min( range, from.DistanceTo( target ) + 3f ); }
		if ( controller.IsOnGround && dir.Y < 0.05f ) dir = (dir + Vector3.Up * 0.08f).SafeNormal();
		Power -= cost;
		timeSinceThrust = 0f;
		StartDash( true, dir, EelFx.RideSpeed, range / EelFx.RideSpeed );
		EelFx.Rides++;
		Rides++;
		if ( controller.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" ) is { } survivor ) survivor.UntouchableUntil = Clock.Now + dashLeft + 0.15f;
		Sfx.Play( "eel_ride", controller.GlobalPosition, 0.9f, Rng.Float( 0.95f, 1.05f ) );
		Juice?.Shake( 0.2f );
		Juice?.KickFov( 18f );
	}

	void TryTruck()
	{
		if ( Surging || dashing ) return;
		var cost = ChefFx.TruckCost * MathF.Max( 0.4f, 1f - ChefFx.DriveThruPer * Skill( SkillId.DriveThru ) );
		if ( Power < cost ) { TimeSinceRefused = 0f; return; }
		var dir = new Angles( 0f, controller.EyeAngles.Yaw, 0f ).Forward.Flat().SafeNormal();
		Power -= cost;
		timeSinceThrust = 0f;
		StartDash( false, dir, ChefFx.TruckSpeed, ChefFx.TruckTime * (1f + ChefFx.RushHourPer * Skill( SkillId.RushHour )) );
		ChefFx.Trucks++;
		Trucks++;
		cart = ChefModels.Cart( controller );
		cart.Scale = Vector3.One * 0.8f;
		controller.Driving = true;
		steerAngle = 0f;
		if ( !controller.SeenFromOutside && !controller.IsRemote ) ChefModels.DriverHands( cart, controller.Robot?.Paint ?? CharacterSkins.Current );
		if ( !controller.SeenFromOutside )
			foreach ( var n in cart.GetChildren().OfType<Node3D>() ) if ( n.Name.ToString() is var nm && (nm.StartsWith( "Awning" ) || nm.StartsWith( "Roof" ) || nm.StartsWith( "Windscreen" )) ) n.Visible = false;
		Sfx.Play( "truck_horn", controller.GlobalPosition, 0.8f, Rng.Float( 0.97f, 1.03f ) );
		Sfx.Play( "dash", controller.GlobalPosition, 0.7f, 0.8f );
		Juice?.Shake( 0.25f );
		Juice?.KickFov( 10f );
	}

	void StartDash( bool ride, Vector3 dir, float speed, float time )
	{
		dashing = true;
		dashRide = ride;
		dashDir = dir;
		dashSpeed = speed;
		dashLeft = time;
		dashHit.Clear();
		trailDrop = 0f;
		controller.PreventGrounding( ride ? 0.1f : 0f );
	}

	void EndDash()
	{
		dashing = false;
		TimeSinceSurgeEnded = 0f;
		controller.Velocity = dashDir * (dashRide ? 4f : 3f) + Vector3.Up * MathF.Min( 0f, controller.Velocity.Y );
		if ( cart is not null && IsInstanceValid( cart ) ) cart.QueueFree();
		cart = null;
		controller.Driving = false;
	}

	/// <summary> One physics tick of a dash (true while one runs: the rest of the pack waits). </summary>
	bool DashStep( float dt )
	{
		if ( !dashing ) return false;
		if ( !(controller.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.IsAlive ?? true) ) { EndDash(); return false; }
		dashLeft -= dt;
		if ( dashRide )
		{
			controller.Velocity = dashDir * dashSpeed;
			controller.GravityScale = 0f;
			controller.PreventGrounding( 0.05f );
		}
		else
		{
			// Steered left and right (12/12, user's ask); the view turns with the truck, the wheel with the steering.
			var steer = controller.In.GetVector( "left", "right", "backward", "forward" ).X;
			if ( MathF.Abs( steer ) > 0.1f )
			{
				var turn = -steer * MathX.Rad( ChefFx.TruckTurn ) * dt;
				dashDir = dashDir.Rotated( Vector3.Up, turn ).Flat().SafeNormal();
				if ( !controller.IsRemote ) controller.EyeAngles += new Angles( 0f, MathX.Deg( turn ), 0f );
			}
			steerAngle = MathX.Lerp( steerAngle, steer * 1.6f, 1f - MathF.Exp( -10f * dt ) );
			if ( cart is not null && IsInstanceValid( cart ) && cart.FindChild( "Steer", true, false ) is Node3D wheel ) wheel.Rotation = new Vector3( 0f, -steerAngle, 0f );
			controller.Velocity = dashDir * dashSpeed + Vector3.Up * MathF.Min( controller.Velocity.Y, 0f );
			if ( cart is not null && IsInstanceValid( cart ) ) cart.GlobalBasis = Shapes.LookAt( dashDir.Flat().SafeNormal() == Vector3.Zero ? Vector3.Forward : dashDir.Flat().SafeNormal() );
		}
		DashHits();
		DashTrail( dt );
		if ( dashLeft <= 0f ) EndDash();
		return true;
	}

	void DashHits()
	{
		var at = controller.GlobalPosition + Vector3.Up * (dashRide ? 0.9f : 0.6f);
		var reach = dashRide ? EelFx.RideWidth : ChefFx.TruckWidth;
		var weapon = controller.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => dashRide ? w.Lance : w.Fryer );
		var scale = weapon?.UpgradeScale ?? 1f;
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || dashHit.Contains( c ) ) continue;
			var part = SkillFx.NearestPart( c, at );
			if ( part.DistanceTo( at ) > reach ) continue;
			dashHit.Add( c );
			if ( dashRide )
			{
				EelFx.RideHits++;
				var galvanic = Skill( SkillId.Galvanic );
				SkillFx.HitPart( c, EelFx.RideDamage * scale * (1f + EelFx.GalvanicPer * galvanic), at, controller );
				SkillFx.Zap( at, part );
				if ( !c.IsDead ) { EelCharge.Add( c, EelFx.RideCharge + EelFx.GalvanicChargePer * galvanic, controller ); c.Stun( 0.2f ); }
				Power = MathF.Min( MaxPower, Power + EelFx.RechargeBackPer * Skill( SkillId.Rewire ) );
				Sfx.Play( "eel_pulse", part, 0.6f, Rng.Float( 1.05f, 1.25f ) );
			}
			else
			{
				ChefFx.TruckHits++;
				SkillFx.HitPart( c, (ChefFx.TruckDamage + ChefFx.RoadRagePer * Skill( SkillId.RoadRage )) * scale * ChefCook.Scale( controller, c ), at, controller );
				var side = (c.GlobalPosition - controller.GlobalPosition).Flat().SafeNormal();
				SkillFx.Shove( c, (dashDir * 0.7f + side * 0.6f).SafeNormal() * ChefFx.TruckShove + Vector3.Up * 0.4f );
				if ( !c.IsDead ) c.Stun( ChefFx.TruckStun );
				Power = MathF.Min( MaxPower, Power + ChefFx.TipJarPer * Skill( SkillId.TipJar ) );
				PinballPopup.Show( part + Vector3.Up * 0.6f, "ORDER UP!", ChefFx.Oil, 0.7f );
				Sfx.Play( "truck_hit", part, 0.7f, Rng.Float( 0.92f, 1.06f ) );
			}
			if ( c.IsDead ) weapon?.MarkKill(); else weapon?.MarkHit();
			Juice?.Shake( 0.2f );
			Controls.Rumble( 0.3f );
		}
	}

	/// <summary> The look of the dash, and Storm Trail or Grease Trail's hazard left behind. </summary>
	void DashTrail( float dt )
	{
		var at = controller.GlobalPosition + Vector3.Up * (dashRide ? 0.9f : 0.15f);
		if ( dashRide && Rng.Float() < 0.5f ) LightningArc.Spark( GetTree().CurrentScene, at + Rng.InSphere( 0.5f ) );
		if ( !dashRide && WaterFeel.IsOn() && Rng.Float() < 0.5f ) WaterBubble.Create( at + Rng.InSphere( 0.4f ), Rng.Float( 0.5f, 1.2f ), 0f, Rng.Float( 0.5f, 1f ) );
		var cap = Skill( dashRide ? SkillId.StormTrail : SkillId.GreaseTrail );
		if ( cap <= 0 ) return;
		trailDrop -= dt;
		if ( trailDrop > 0f ) return;
		trailDrop = 0.06f;
		var weapon = controller.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => dashRide ? w.Lance : w.Fryer );
		var scale = weapon?.UpgradeScale ?? 1f;
		trail = HazardTrail.Get( controller, ref trail );
		if ( dashRide ) trail.Add( at, EelFx.StormDps( cap ) * scale, EelFx.StormTime( cap ), EelFx.Arc, true );
		else trail.Add( at, ChefFx.GreaseTrailDps( cap ) * scale, ChefFx.GreaseTrailTime( cap ), ChefFx.Flame, false );
	}
}

/// <summary>
/// A player's trail of hurting spots (Eel-Bot's Storm Trail, Chef-Bot's Grease Trail): each spot hurts enemies within
/// `Reach` for its damage a second until it runs out. One per player, so the blows are theirs.
/// </summary>
public partial class HazardTrail : Node3D
{
	const float Reach = 1.4f;
	readonly List<(Vector3 At, float Dps, double Until, bool Spark, Color Colour)> spots = new();
	PlayerController owner;
	float tick, fx, hiss;
	public static int Hits;

	public static HazardTrail Get( PlayerController owner, ref HazardTrail held )
	{
		if ( held is not null && IsInstanceValid( held ) && held.IsInsideTree() ) return held;
		held = new HazardTrail { Name = "Hazard Trail", owner = owner };
		owner.GetTree().CurrentScene.AddChild( held );
		return held;
	}

	public void Add( Vector3 at, float dps, float seconds, Color colour, bool spark ) => spots.Add( (at, dps, Clock.Now + seconds, spark, colour) );

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		spots.RemoveAll( s => s.Until < Clock.Now );
		if ( spots.Count == 0 ) return;
		if ( !IsInstanceValid( owner ) ) { QueueFree(); return; }
		fx -= dt;
		if ( fx <= 0f )
		{
			fx = 0.08f;
			var s = spots[Rng.Int( 0, spots.Count - 1 )];
			if ( s.Spark ) LightningArc.Spark( this, s.At + Rng.InSphere( 0.4f ) );
			else GooDroplet.Spawn( s.At + Vector3.Up * 0.1f, Vector3.Up * Rng.Float( 1f, 2.5f ) + Rng.InSphere( 0.6f ), s.Colour, Rng.Float( 0.4f, 0.8f ) );
		}
		hiss -= dt;
		if ( hiss <= 0f )
		{
			hiss = 0.45f;   // the trail crackles (Storm Trail) or sizzles (Grease Trail) while it lasts
			var s = spots[Rng.Int( 0, spots.Count - 1 )];
			Sfx.Play( s.Spark ? "eel_storm" : "grease_burn", s.At, s.Spark ? 0.3f : 0.45f, Rng.Float( 0.9f, 1.1f ) );
		}
		tick -= dt;
		if ( tick > 0f ) return;
		tick = 0.25f;
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
			var best = 0f;
			foreach ( var s in spots ) if ( s.At.DistanceTo( c.GlobalPosition ) < Reach + 0.4f && s.Dps > best ) best = s.Dps;
			if ( best <= 0f ) continue;
			Hits++;
			PlayerPerks.Hurt( c, best * 0.25f, c.GlobalPosition, c.GlobalPosition, owner );
		}
	}
}
