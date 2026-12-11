using Godot;

/// <summary>
/// The Pinball-Bot's mouse 4 move. The roll curls you into a ball: fast and low, bowling over the enemies you run into (High Score ends
/// a big enough strike in a blast and a spray of pinballs).
/// </summary>
public partial class Jetpack
{
	// Roll
	public bool Rolling { get; private set; }
	float rollLeft, sinceBounce;
	bool rollWasThird;
	readonly HashSet<Creature> bowled = new();
	readonly Dictionary<Creature, double> rollHits = new();
	Node3D rollShell, rollFixed;
	MeshInstance3D rollStreak;
	RollLooks shellLook;
	public int BowledThisRoll => bowled.Count;

	/// <summary> Testing aids: the moves as if mouse 4 were tapped (or held for a charged launch), jump pressed mid-roll. </summary>
	public void TestRoll() => ToggleRoll();
	public void TestRollCharged( float charge ) => StartRoll( charge );
	public void TestRollJump() => testRollJump = true;
	bool testRollJump, slamming;
	/// <summary> The roll's launch speed from the plunger pull (0 to 1), and whether it is slamming down. </summary>
	public float RollLaunch { get; private set; }
	public bool Slamming => slamming;
	public void TestRefill() => Power = MaxPower;

	// ---- Pinball-Bot: the roll ----

	float SpinUp => 1f + PinballFx.SpinUpPer * Skill( SkillId.SpinUp );
	Vector3 BallCentre => controller.GlobalPosition + Vector3.Up * 0.6f;

	/// <summary>
	/// Ways to make the roll easier to hit with, on trial (`--rollassist` measures each; the user picks): a bigger hit
	/// reach, the ball curving onto an enemy just off its line, enemies near its path pulled into it.
	/// </summary>
	public enum RollAssists { None, BigReach, Homing, Magnet }
	public static RollAssists RollAssist = RollAssists.Magnet;   // the user picked the magnet (12/5)
	float RollReach => PinballFx.RollReach * (RollAssist == RollAssists.BigReach ? 1.5f : 1f);

	/// <summary> Homing: the enemy the ball curves onto (near, within ~40 degrees of its heading, not just hit). </summary>
	Creature RollTarget( Vector3 heading )
	{
		Creature best = null;
		var bestScore = float.MaxValue;
		var at = BallCentre;
		var now = Clock.Now;
		foreach ( var c in Creature.Everyone )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || c.Grabbed ) continue;
			if ( rollHits.TryGetValue( c, out var last ) && now - last < PinballFx.RollRehit ) continue;
			var to = (c.GlobalPosition - at).Flat();
			var d = to.Length();
			if ( d > 9f || d < 0.3f ) continue;
			var dot = to.Dot( heading ) / d;
			if ( dot < 0.75f ) continue;
			var score = d * (2f - dot);
			if ( score < bestScore ) { bestScore = score; best = c; }
		}
		return best;
	}

	/// <summary> One physics tick of the roll: the body is a ball with momentum (the controller's own walk is off). </summary>
	bool RollStep( float dt )
	{
		if ( !Rolling ) return false;
		var c = controller;
		var v = c.Velocity;
		var h = v.Flat();
		var input = c.UseInputControls ? c.In.GetVector( "left", "right", "backward", "forward" ) : Vector2.Zero;
		var yaw = new Angles( 0f, c.EyeAngles.Yaw, 0f );
		var dir = (yaw.Forward * input.Y + yaw.Right * input.X).Flat().ClampLength( 1f );
		var top = PinballFx.RollTop * SpinUp;
		// Steering pushes the ball the way you press; rolling on its own it slows only a little.
		if ( dir.Length() > 0.1f ) h += dir * PinballFx.RollAccel * dt;
		h *= MathF.Exp( -(dir.Length() > 0.1f ? 0.2f : 0.5f) * dt );
		// Downhill it gathers speed, uphill it loses it.
		if ( c.IsOnGround )
		{
			var n = c.GroundNormal;
			var g = Vector3.Down * PinballFx.RollGravity;
			h += (g - n * g.Dot( n )).Flat() * dt;
		}
		// Past its top speed (a slope, a bumper) it eases back down to it; never more than twice it.
		var speed = h.Length();
		if ( speed > top ) h = h / speed * MathF.Min( top * 2f, MathF.Max( top, speed - (speed - top) * 1.5f * dt ) );
		if ( RollAssist == RollAssists.Homing && h.LengthSquared() > 1f && RollTarget( h.Normalized() ) is { } target )
		{
			var size = h.Length();
			var heading = h / size;
			var want = (target.GlobalPosition - c.GlobalPosition).Flat().SafeNormal();
			var angle = heading.AngleTo( want );
			if ( want != Vector3.Zero && angle > 0.001f ) h = heading.Slerp( want, MathF.Min( 1f, 3f * dt / angle ) ).Normalized() * size;
		}
		var y = v.Y;
		var jump = c.UseInputControls && c.In.JustPressed( "jump" ) || testRollJump;
		testRollJump = false;
		if ( c.IsOnGround && slamming ) { slamming = false; TiltSlam(); y = PinballFx.SlamBounce; c.PreventGrounding( 0.15f ); }
		else if ( c.IsOnGround )
		{
			y = -1f;
			if ( jump ) { y = PinballFx.RollHop; c.PreventGrounding( 0.15f ); Sfx.Play( "boing", c.GlobalPosition, 0.5f, 1.3f ); }
		}
		else if ( jump && !slamming )
		{
			// Tilt Slam: down hard.
			slamming = true;
			y = -PinballFx.SlamSpeed;
			Sfx.Play( "plunger_launch", c.GlobalPosition, 0.8f, 0.7f );
			Juice?.KickFov( -6f );
		}
		else y -= PinballFx.RollGravity * (slamming ? 3f : 1.3f) * dt;
		var before = h + Vector3.Up * y;
		c.Velocity = before;
		c.MoveAndSlide();
		// Off a wall it bounces like a ball off a rail.
		for ( var i = 0; i < c.GetSlideCollisionCount(); i++ )
		{
			var n = c.GetSlideCollision( i ).GetNormal();
			if ( MathF.Abs( n.Y ) > 0.55f ) continue;
			var flat = n.Flat().SafeNormal();
			var into = -before.Flat().Dot( flat );
			if ( into < 2.5f || sinceBounce < 0.1f ) continue;
			sinceBounce = 0f;
			var hb = before.Flat();
			hb = (hb - 2f * hb.Dot( flat ) * flat) * 0.75f;
			c.Velocity = hb + Vector3.Up * c.Velocity.Y;
			PinballFx.HitSound( c.GlobalPosition + Vector3.Up * 0.6f, 1, MathX.Clamp( into / 12f, 0.4f, 1f ) );
			BumperFlash.Spawn( c.GlobalPosition + Vector3.Up * 0.6f - flat * 0.6f, flat, PinballFx.Neon, 1.2f );
			Juice?.Shake( MathX.Clamp( into / 30f, 0.1f, 0.4f ) );
			Controls.Rumble( 0.3f );
			break;
		}
		c.SetGround( c.IsOnFloor() && c.Velocity.Y <= 0.5f, c.GetFloorNormal() );
		return true;
	}

	/// <summary> Enemies the ball meets: damage by its speed; light ones are knocked flying (human pinballs), heavy ones bounce it off. </summary>
	void RollHits()
	{
		var at = BallCentre;
		var v = controller.Velocity;
		var speed = v.Flat().Length();
		if ( speed < PinballFx.RollMinSpeed ) return;
		var now = Clock.Now;
		var strike = 1f + PinballFx.StrikePer * Skill( SkillId.Strike );
		var launcher = controller.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => w.Pinball );
		var dt = (float)GetProcessDeltaTime();
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || c.Grabbed ) continue;
			var part = SkillFx.NearestPart( c, at );
			if ( RollAssist == RollAssists.Magnet && c.Pullable && !c.Carried )
			{
				// Magnet: light enemies near its path ahead are drawn in across it.
				var to = (c.GlobalPosition - at).Flat();
				var ahead = v.Flat().SafeNormal();
				var along = to.Dot( ahead );
				var across = to - ahead * along;
				if ( along > -0.5f && along < 4f && across.Length() < 3.2f && across.Length() > 0.3f ) c.Pull( -across.SafeNormal() * MathF.Min( across.Length(), 6f * dt ) );
			}
			if ( part.DistanceTo( at ) > RollReach ) continue;
			if ( rollHits.TryGetValue( c, out var last ) && now - last < PinballFx.RollRehit ) continue;
			rollHits[c] = now;
			var fresh = bowled.Add( c );
			PinballFx.Bowled++;
			var damage = PinballFx.RollDamagePer * speed * strike;
			SkillFx.HitPart( c, damage, at, controller );
			var away = (c.GlobalPosition - controller.GlobalPosition).Flat().SafeNormal();
			if ( away == Vector3.Zero ) away = v.Flat().SafeNormal();
			BumperFlash.Spawn( part, -away, bowled.Count >= 3 ? PinballFx.Yellow : PinballFx.Neon, 1.3f );
			PinballFx.HitSound( part, bowled.Count );   // the pinball's own hit sounds (user's ask)
			PinballFx.ShellBumps++;
			if ( fresh && bowled.Count >= 2 ) PinballPopup.Show( part + Vector3.Up * 0.6f, bowled.Count >= 5 ? "STRIKE!" : $"x{bowled.Count}", bowled.Count >= 3 ? PinballFx.Yellow : PinballFx.Neon, 1f + 0.08f * bowled.Count );
			Power = MathF.Min( MaxPower, Power + PinballFx.TiltPer * Skill( SkillId.TiltBonus ) );
			Juice?.Shake( MathX.Clamp( speed / 40f, 0.15f, 0.4f ) );
			Controls.Rumble( 0.35f );
			if ( c.IsDead ) { launcher?.MarkKill(); continue; }
			launcher?.MarkHit();
			if ( c.Pullable && !c.Carried && launcher is not null )
			{
				// A light one is bowled away ahead of the ball, into the others; the ball loses a little.
				var fling = (v.Flat().SafeNormal() * 0.6f + away * 0.4f).SafeNormal();
				// Bumper Shell: it is kicked off hard and the ball comes away faster.
				HumanPinball.Launch( launcher, controller, c, (fling + Vector3.Up * 0.35f).SafeNormal() * MathF.Max( PinballFx.LaunchSpeed, speed * 1.1f ) * PinballFx.ShellKick, damage * 0.6f );
				controller.Velocity = ShellSpeedUp( v );
			}
			else
			{
				// A heavy one: the ball bounces off it.
				var hb = v.Flat();
				hb = (hb - 2f * hb.Dot( -away ) * -away) * 0.7f;
				controller.Velocity = ShellSpeedUp( hb / 0.7f ) + Vector3.Up * MathF.Max( v.Y, 2.5f );
				SkillFx.Shove( c, away * 1.2f );
				c.Stun( 0.4f );
			}
		}
	}

	/// <summary> Bumper Shell: the ball comes off a bump at its top speed or faster (`ShellGain`), up to twice its top speed. </summary>
	Vector3 ShellSpeedUp( Vector3 v )
	{
		var flat = v.Flat();
		var top = PinballFx.RollTop * SpinUp;
		var speed = MathF.Min( MathF.Max( flat.Length(), top ) * PinballFx.ShellGain, top * 2f );   // kicked out at least at top speed, as off a pop bumper
		return flat.SafeNormal() * speed + Vector3.Up * v.Y;
	}

	/// <summary>
	/// Tilt Slam: the landing of a slam is a bumper shockwave. Enemies within `SlamRadius` take `SlamDamage` (less toward
	/// the edge, scaled like a skill); light ones fly out as human pinballs, heavy ones are shoved and stunned.
	/// </summary>
	void TiltSlam()
	{
		PinballFx.Slams++;
		var at = controller.GlobalPosition + Vector3.Up * 0.3f;
		var launcher = controller.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => w.Pinball );
		var scale = launcher?.UpgradeScale ?? 1f;
		var hits = 0;
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || c.Grabbed ) continue;
			var part = SkillFx.NearestPart( c, at );
			var d = part.DistanceTo( at );
			if ( d > PinballFx.SlamRadius ) continue;
			hits++;
			PinballFx.SlamHits++;
			var damage = PinballFx.SlamDamage * scale * MathX.Lerp( 1f, 0.5f, d / PinballFx.SlamRadius );
			SkillFx.HitPart( c, damage, at, controller );
			var away = (c.GlobalPosition - at).Flat().SafeNormal();
			if ( away == Vector3.Zero ) away = Rng.OnSphere().Flat().SafeNormal();
			BumperFlash.Spawn( part, -away, PinballFx.Yellow, 1.2f );
			if ( c.IsDead ) { launcher?.MarkKill(); continue; }
			launcher?.MarkHit();
			if ( c.Pullable && !c.Carried && launcher is not null )
				HumanPinball.Launch( launcher, controller, c, (away + Vector3.Up * 0.6f).SafeNormal() * PinballFx.LaunchSpeed * 1.1f, damage * 0.5f );
			else { SkillFx.Shove( c, away * 1.5f ); c.Stun( 0.6f ); }
		}
		Shockwave.Spawn( GetTree().CurrentScene, at, PinballFx.SlamRadius, PinballFx.Neon );
		SeaStir.SiltRing( controller.GlobalPosition, 1.2f );
		PinballFx.HitSound( at, Math.Max( 1, hits ), 1f );
		Sfx.Play( "pinball_ding", at, 0.9f, 0.9f );
		Sfx.Play( "dive_impact", at, 0.8f, 1.1f );
		Juice?.Shake( 0.45f );
		Controls.Rumble( 0.5f );
	}

	/// <summary> A see-through pinball round the curled-up robot, with neon bands, turning as it rolls. </summary>
	/// <summary> The roll's glass ball: big enough that the tucked robot never pokes through in third person (0.78 did). </summary>
	public const float ShellRadius = 1.02f;

	/// <summary>
	/// The roll ball's look (mock-ups for the user, `--rolllooks`): the glass ball, the glass with the robot centred in
	/// it, a solid chrome ball like the launched pinball (the robot hidden), and that with the pinball's neon glow and streak.
	/// </summary>
	public enum RollLooks { Spread, Glass, GlassCentred, Chrome, ChromeNeon }
	/// <summary> The user's pick: the glass ball with the robot strapped in spread out in an X, turning with the ball. </summary>
	public static RollLooks RollLook = RollLooks.Spread;
	public static bool RollSpreads => RollLook == RollLooks.Spread;
	/// <summary> The glass ball's turn, for the robot strapped inside it. </summary>
	public Basis? RollShellBasis => rollShell is not null && rollShell.Visible ? rollShell.GlobalBasis : null;
	public static bool RollHidesRobot => RollLook is RollLooks.Chrome or RollLooks.ChromeNeon;
	public static bool RollCentresRobot => RollLook is RollLooks.GlassCentred or RollLooks.Spread;

	void Shell( bool on )
	{
		if ( rollShell is not null && on && shellLook != RollLook )
		{
			rollShell.QueueFree();
			rollFixed?.QueueFree();
			rollShell = rollFixed = null;
			rollStreak = null;
		}
		if ( on && rollShell is null && RollHidesRobot ) BuildChromeShell();
		if ( on && rollShell is null )
		{
			shellLook = RollLook;
			rollShell = new Node3D { Name = "Roll Shell" };
			controller.AddChild( rollShell );
			// Plain glass (user's ask, no neon bands): clear in the middle, bright at the edges, bending what is behind it a
			// little, with a sharp highlight; the inside drawn too, faintly, so it reads as a hollow ball.
			var glass = new ShaderMaterial { Shader = RollGlass };
			glass.SetMeta( "no_caustics", true );
			var inner = new ShaderMaterial { Shader = RollGlass };
			inner.SetShaderParameter( "inside", 1f );
			inner.SetMeta( "no_caustics", true );
			var sphere = new SphereMesh { Radius = ShellRadius, Height = ShellRadius * 2f, RadialSegments = 64, Rings = 32 };
			rollShell.AddChild( new MeshInstance3D { Mesh = sphere, MaterialOverride = inner, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
			rollShell.AddChild( new MeshInstance3D { Mesh = sphere, MaterialOverride = glass, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		}
		if ( rollShell is null ) return;
		rollShell.Visible = on;
		rollShell.Position = Vector3.Up * (ShellRadius - 0.16f);   // resting on the ground
		if ( rollFixed is not null ) { rollFixed.Visible = on; rollFixed.Position = rollShell.Position; }
	}

	/// <summary> The solid chrome ball, the launched pinball's paint and glint (the glint and glow stay put as it spins). </summary>
	void BuildChromeShell()
	{
		shellLook = RollLook;
		rollShell = new Node3D { Name = "Roll Shell" };
		controller.AddChild( rollShell );
		// The pinball's chrome, a touch less mirror-like: a full mirror this big only shows the dark sea.
		var chrome = new StandardMaterial3D
		{
			AlbedoColor = PinballFx.Chrome, Metallic = 0.65f, Roughness = 0.1f, RimEnabled = true, Rim = 0.7f, RimTint = 0.2f,
			ClearcoatEnabled = true, Clearcoat = 1f, ClearcoatRoughness = 0.05f, EmissionEnabled = true, Emission = new Color( 0.55f, 0.62f, 0.75f ), EmissionEnergyMultiplier = 0.25f,
		};
		var sphere = new SphereMesh { Radius = ShellRadius, Height = ShellRadius * 2f, RadialSegments = 64, Rings = 32 };
		rollShell.AddChild( new MeshInstance3D { Mesh = sphere, MaterialOverride = chrome } );
		rollFixed = new Node3D { Name = "Roll Shine" };
		controller.AddChild( rollFixed );
		Sculpt.Blob( rollFixed, new Vector3( -0.45f, 0.6f, 0.55f ).Normalized() * ShellRadius * 0.93f, new Vector3( 0.22f, 0.22f, 0.08f ) * ShellRadius, Sculpt.Glow( Colors.White, 2f ), Shapes.LookAt( new Vector3( -0.45f, 0.6f, 0.55f ) ), "Glint" );
		if ( RollLook != RollLooks.ChromeNeon ) return;
		rollFixed.AddChild( new OmniLight3D { LightColor = PinballFx.Neon, LightEnergy = 1.2f, OmniRange = 3f, ShadowEnabled = false, Position = Vector3.Down * (ShellRadius * 0.7f) } );
		var streakPaint = new StandardMaterial3D
		{
			AlbedoColor = PinballFx.Neon with { A = 0.45f }, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		streakPaint.SetMeta( "no_caustics", true );
		rollStreak = new MeshInstance3D { Name = "Streak", Mesh = new CylinderMesh { TopRadius = ShellRadius * 0.45f, BottomRadius = 0.03f, Height = 1f, RadialSegments = 24, Rings = 1 }, MaterialOverride = streakPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		controller.AddChild( rollStreak );
	}

	static readonly Shader RollGlass = new()
	{
		Code = @"shader_type spatial;
render_mode blend_mix, depth_draw_never, specular_schlick_ggx;
uniform float inside = 0.0;
uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;
void vertex() { if (inside > 0.5) { NORMAL = -NORMAL; } }
void fragment() {
	float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.6);
	// What is behind, bent toward the edges like a lens.
	vec2 bend = NORMAL.xy * (0.025 + 0.04 * fres) * (inside > 0.5 ? -0.5 : 1.0);
	vec3 behind = textureLod(screen, SCREEN_UV - bend, 0.0).rgb;
	vec3 tint = vec3(0.86, 0.95, 1.0);
	ALBEDO = mix(behind * tint, vec3(0.9, 0.97, 1.0), fres * 0.35);
	ALPHA = (inside > 0.5 ? 0.25 : 1.0) * clamp(0.18 + fres * 0.75, 0.0, 0.92);
	ROUGHNESS = 0.03;
	METALLIC = 0.0;
	SPECULAR = 1.0;
	CLEARCOAT = 1.0;
	CLEARCOAT_ROUGHNESS = 0.02;
	EMISSION = vec3(0.6, 0.8, 1.0) * fres * 0.15;
}",
	};

	void SpinShell( float dt )
	{
		if ( rollShell is null ) return;
		var flat = controller.Velocity.Flat();
		if ( flat.LengthSquared() < 0.01f ) return;
		var axis = Vector3.Up.Cross( flat ).Normalized();
		rollShell.GlobalBasis = (new Basis( axis, flat.Length() * dt / ShellRadius ) * rollShell.GlobalBasis).Orthonormalized();
		if ( rollStreak is not null )
		{
			// The launched ball's neon streak, behind the roll ball.
			var length = MathX.Clamp( flat.Length() * 0.1f, 0f, 2f );
			rollStreak.Visible = Rolling && length > 0.2f;
			var back = -flat.Normalized();
			var centre = rollShell.GlobalPosition;
			rollStreak.GlobalTransform = new Transform3D( GunKit.Along( -back ) * Basis.FromScale( new Vector3( 1f, length, 1f ) ), centre + back * (ShellRadius * 0.8f + length * 0.5f) + Vector3.Down * ShellRadius * 0.45f );
		}
	}

	void ToggleRoll()
	{
		if ( Rolling ) { EndRoll(); return; }
		StartRoll( 0f );
	}

	/// <summary>
	/// Plunger Launch: mouse 4 held pulls the plunger (the jet bar shows it), let go launches the roll; pressed while
	/// rolling ends it. Held past a full pull it launches on its own, and you stay in the ball for as long as it is held
	/// (its timer waits, the power drains at `PinballFx.RollHoldDrain`; issue #67); let go and the roll runs its time.
	/// </summary>
	void RollInput( bool pressed, bool released, float dt )
	{
		if ( testRollHold > 0f ) { testRollHold -= dt; released = testRollHold <= 0f; }
		if ( Rolling && HoldingRoll )
		{
			Power = MathF.Max( 0f, Power - PinballFx.RollHoldDrain * dt );
			if ( released || Power <= 0f ) HoldingRoll = false;
			return;
		}
		if ( pressed && Rolling ) { EndRoll(); return; }
		if ( pressed && !Charging )
		{
			if ( Surging ) return;
			if ( Power < PinballFx.RollCost ) { TimeSinceRefused = 0f; return; }
			Charging = true;
			Charge = 0f;
			Sfx.Play( "plunger_pull", controller.GlobalPosition, 0.6f, 1f );
			return;
		}
		if ( !Charging ) return;
		Charge = MathF.Min( 1f, Charge + dt / PinballFx.RollChargeTime );
		// Still held at a full pull: off it goes, and the ball stays while the key does.
		if ( !released && Charge < 1f ) return;
		Charging = false;
		StartRoll( Charge );
		HoldingRoll = Rolling && !released;
	}

	/// <summary> Mouse 4 still held after the launch: the roll lasts until it is let go (or the power runs out). </summary>
	public bool HoldingRoll { get; private set; }
	float testRollHold;
	/// <summary> Tests: mouse 4 pressed and held for `seconds`. </summary>
	public void TestRollHold( float seconds ) { testRollHold = seconds; RollInput( true, false, 0f ); }

	void StartRoll( float charge )
	{
		if ( Rolling || Surging ) return;
		if ( Power < PinballFx.RollCost ) { TimeSinceRefused = 0f; return; }
		Power -= PinballFx.RollCost;
		slamming = false;
		timeSinceThrust = 0f;
		PinballFx.Rolls++;
		Rolling = true;
		bowled.Clear();
		rollHits.Clear();
		rollLeft = PinballFx.RollTime + PinballFx.LongRollPer * Skill( SkillId.LongRoll );
		// Into third person (first person showed nothing of it), back to the view you had at the end.
		rollWasThird = controller.ThirdPerson;
		if ( !controller.IsRemote ) controller.ThirdPerson = true;
		// Launched off in the way you move (or look), at least `RollStart` fast.
		var yaw = new Angles( 0f, controller.EyeAngles.Yaw, 0f );
		var input = controller.UseInputControls ? controller.In.GetVector( "left", "right", "backward", "forward" ) : Vector2.Zero;
		var dir = (yaw.Forward * input.Y + yaw.Right * input.X).Flat().SafeNormal();
		if ( dir == Vector3.Zero ) dir = yaw.Forward.Flat().SafeNormal();
		var h = controller.Velocity.Flat();
		RollLaunch = PinballFx.RollStart * SpinUp * (1f + PinballFx.LaunchBoost * charge);
		controller.Velocity = dir * MathF.Max( h.Length(), RollLaunch ) + Vector3.Up * controller.Velocity.Y;
		controller.MoveOverride = RollStep;
		Shell( true );
		if ( charge > 0.15f ) { Sfx.Play( "plunger_launch", controller.GlobalPosition, 0.9f, 0.9f + 0.2f * charge ); Juice?.KickFov( 6f * charge ); }
		Sfx.Play( "pinball_ding", controller.GlobalPosition, 0.8f, 0.7f );
		Sfx.Play( "boing", controller.GlobalPosition, 0.6f, 0.8f );
		Sfx.Play( "slide", controller.GlobalPosition, 0.7f, 1.3f );
		Juice?.KickFov( 8f );
	}

	void EndRoll()
	{
		if ( !Rolling ) return;
		Rolling = false;
		HoldingRoll = false;
		slamming = false;
		rollLeft = 0f;
		if ( controller.MoveOverride == RollStep ) controller.MoveOverride = null;
		if ( !controller.IsRemote ) controller.ThirdPerson = rollWasThird;
		Shell( false );
		if ( rollStreak is not null ) rollStreak.Visible = false;
		var n = Skill( SkillId.HighScore );
		if ( n <= 0 || bowled.Count < PinballFx.HighScoreNeeds ) return;
		// High Score: a big enough strike ends in a blast, and pinballs spray out of it.
		PinballFx.HighScores++;
		var at = controller.GlobalPosition + Vector3.Up * 0.6f;
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || c.GlobalPosition.DistanceTo( at ) > PinballFx.HighScoreRadius ) continue;
			SkillFx.HitPart( c, PinballFx.HighScoreDamage( n ), at, controller );
			SkillFx.Shove( c, (c.GlobalPosition - at).Flat().SafeNormal() * 1.5f );
		}
		if ( controller.GetChildren().OfType<PlayerWeapon>().FirstOrDefault( w => w.Pinball ) is { } launcher )
			for ( var i = 0; i < 3; i++ )
			{
				var dir = (Rng.OnSphere().Flat().SafeNormal() + Vector3.Up * 0.4f).SafeNormal();
				Pinball.Fire( launcher, controller, at + dir * 0.5f, dir * PinballFx.MaxSpeed * 0.8f, launcher.CurrentDamage * 0.7f, true );
			}
		Shockwave.Spawn( GetTree().CurrentScene, at, PinballFx.HighScoreRadius, PinballFx.Yellow );
		Sfx.Play( "pinball_ding", at, 1f, 1.2f );
		Sfx.Play( "pinball_ding", at, 1f, 1.5f );
		Sfx.Play( "missile_boom", at, 0.6f, 1.3f );
		Juice?.Shake( 0.5f );
	}

	/// <summary> Each frame: the Kraken-Bot's skills, the roll's bowling and timer. </summary>
	void ToySkills( float dt )
	{
		if ( controller.Robot.Vault ) KrakenSkills( dt );
		if ( controller.Robot.DropAnchor ) CaptainSkills( dt );
		if ( Rolling )
		{
			if ( !HoldingRoll ) rollLeft -= dt;
			sinceBounce += dt;
			controller.EyeDrop = MathX.Lerp( controller.EyeDrop, PinballFx.EyeDrop, 1f - MathF.Exp( -14f * dt ) );
			SpinShell( dt );
			RollHits();
			if ( rollLeft <= 0f || !(controller.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.IsAlive ?? true) ) EndRoll();
		}
	}
}
