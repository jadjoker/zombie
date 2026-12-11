using Godot;

/// <summary>
/// Ram-Bot's Rocket Launcher (user's ask 12/4: Ram-Bot turns into the rocket jump robot). A slow, heavy rocket that
/// flies straight to the crosshair and bursts on whatever it touches: every enemy in the blast takes the hit, and the
/// blast throws the robot that fired it (never hurting it), so a rocket at your feet as you jump is a rocket jump.
/// The rifle and shotgun stay in slots 1 and 2; this is slot 3.
/// </summary>
public partial class PlayerWeapon
{
	/// <summary> Fires rockets (RocketShot) instead of rays. </summary>
	public bool Rocket;

	public static PlayerWeapon RocketLauncher( int slot = 3 ) => new()
	{
		Name = "RocketLauncher", DisplayName = "Rocket Launcher", Slot = slot, ModelName = "rocket", Rocket = true,
		Damage = RocketFx.Damage, FireRate = 1.25f, Range = 120f, SpreadDegrees = 0f, Recoil = 2.6f,
		MagazineSize = 4, StartingReserve = 32, ReloadTime = 2.0f, Automatic = false,
		MuzzleFlashScale = 0.55f, ShakePerShot = 0.5f, FovKickPerShot = 3f, ShootSound = "missile_launch",
		AimFovScale = 0.85f, AimSpreadScale = 1f, AimRecoilScale = 0.8f,
	};

	/// <summary> Launches a rocket from the muzzle at what is under the crosshair. </summary>
	void FireRocket( Vector3 start, Vector3 forward, Vector3 muzzle, Godot.Collections.Array<Rid> exclude )
	{
		var aim = Trace.Ray( controller, start, start + forward * Range, Layers.World | Layers.Creature, exclude );
		var target = aim.Hit ? aim.HitPosition : start + forward * Range;
		// Third person, or a barrel poking through a wall: leave from just in front of the eyes instead.
		var eyes = controller.SeenFromOutside ? controller.EyeTransform.Origin : start;
		var from = Trace.Ray( controller, eyes, muzzle, Layers.World, exclude ).Hit ? eyes + forward * 0.4f : muzzle;
		// Aimed at the floor right under you, the rocket can't go the long way round: it bursts where the crosshair is.
		var direction = (target - from).SafeNormal();
		if ( direction.Dot( forward ) < 0.3f ) direction = forward;
		RocketShot.Launch( GetTree().CurrentScene, from, direction, ShotDamage, controller, eyes, aim.Hit && aim.Distance < 1.2f ? target : null );
		SeaStir.Shot( start, 1.6f );
	}
}

/// <summary> The rocket's numbers, and the blast. </summary>
public static class RocketFx
{
	/// <summary> Damage to every enemy in the blast (damage upgrades add to it). </summary>
	public const float Damage = 130f;
	public const float Speed = 30f, Radius = 4.2f;
	/// <summary> The most the blast throws the robot that fired it (m/s), at the centre; less towards the edge. </summary>
	public const float JumpSpeed = 13.5f;
	/// <summary> How far out of the blast's middle the robot still gets the full throw (a rocket at your feet). </summary>
	public const float FullJumpWithin = 1.6f;
	/// <summary> Testing: blasts so far, and the last throw given to a robot. </summary>
	public static int Blasts, Jumps;
	public static Vector3 LastJump;

	/// <summary>
	/// A rocket bursts: hurts every enemy within <see cref="Radius"/>, and throws the robot
	/// that fired it away from the blast (a rocket jump). Only the shooter's own machine moves the shooter.
	/// </summary>
	public static void Burst( Node context, Vector3 at, float damage, PlayerController shooter )
	{
		Blasts++;
		var scene = context.GetTree().CurrentScene;
		RocketBlast.Spawn( scene, at );
		Sfx.Play( "missile_boom", at, 1.1f, Rng.Float( 0.92f, 1.05f ) );
		PlayerPerks.HurtCreatures( at, Radius, damage, shooter );
		if ( shooter is null || !GodotObject.IsInstanceValid( shooter ) ) return;
		// Teammates in the blast are thrown the same way, never hurt (#97: the rocket jump takes friends along).
		TeamPlay.Rocket( shooter, at );
		var body = shooter.GlobalPosition + Vector3.Up * 0.9f;
		var distance = body.DistanceTo( at );
		if ( distance < 12f && !shooter.IsRemote ) shooter.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( MathX.Lerp( 1.2f, 0.15f, distance / 12f ) );
		if ( distance >= Radius || shooter.IsRemote || shooter.Scripted ) return;
		// The throw: full strength close in, fading to nothing at the edge, straight away from the blast but always
		// with some lift (a rocket into a wall beside you still pops you up and off it).
		var strength = JumpSpeed * (distance <= FullJumpWithin ? 1f : 1f - (distance - FullJumpWithin) / (Radius - FullJumpWithin));
		var away = (body - at).SafeNormal();
		if ( away.LengthSquared() < 0.01f ) away = Vector3.Up;
		away = (away + Vector3.Up * 0.35f).Normalized();
		var up = MathF.Max( 0f, away.Y ) * strength;
		shooter.Jump( Vector3.Up * up );
		shooter.Velocity += away.Flat() * strength;
		Jumps++;
		LastJump = away * strength;
		Controls.Rumble( 0.6f );
	}
}

/// <summary>
/// A rocket in flight: a straight, fast shot with a fiery tail and a smoke trail, bursting (RocketFx.Burst) on the
/// first thing it meets, or after its range.
/// </summary>
public partial class RocketShot : Node3D
{
	Vector3 velocity;
	float damage;
	PlayerController shooter;
	Vector3? burstAt;
	float flown;
	TimeSince sincePuff;
	Node3D flame;
	public static int Flying;

	public static void Launch( Node parent, Vector3 from, Vector3 direction, float damage, PlayerController shooter, Vector3 eyes, Vector3? burstAt = null )
	{
		var r = new RocketShot { Name = "Rocket", velocity = direction * RocketFx.Speed, damage = damage, shooter = shooter, burstAt = burstAt };
		parent.AddChild( r );
		r.GlobalPosition = from;
		if ( direction.LengthSquared() > 0.01f ) r.LookAt( from + direction, MathF.Abs( direction.Y ) > 0.95f ? Vector3.Right : Vector3.Up );
		RocketModels.Rocket( r, 0.0254f );
		r.flame = r.FindChild( "Flame", true, false ) as Node3D;
		r.AddChild( new OmniLight3D { LightColor = new Color( 1f, 0.6f, 0.25f ), LightEnergy = 2.2f, OmniRange = 4f, ShadowEnabled = false, Position = new Vector3( 0f, 0f, 0.35f ) } );
		Flying++;
	}

	public override void _ExitTree() => Flying--;

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		if ( burstAt is { } close ) { Burst( close ); return; }   // fired into the floor at your feet: no flight to show
		var from = GlobalPosition;
		var to = from + velocity * dt;
		var exclude = shooter is not null && IsInstanceValid( shooter ) ? new Godot.Collections.Array<Rid> { shooter.GetRid() } : null;
		var hit = Trace.Ray( this, from, to, Layers.World | Layers.Creature, exclude );
		flown += velocity.Length() * dt;
		if ( hit.Hit ) { Burst( hit.HitPosition - velocity.SafeNormal() * 0.15f ); return; }
		if ( flown > 120f ) { Burst( to ); return; }
		GlobalPosition = to;
		if ( flame is not null ) flame.Scale = new Vector3( Rng.Float( 0.75f, 1.3f ), 1f, 1f );
		if ( sincePuff > 0.025f ) { sincePuff = 0f; RocketBlast.Puff( GetTree().CurrentScene, from - velocity.SafeNormal() * 0.4f ); }
	}

	void Burst( Vector3 at )
	{
		RocketFx.Burst( this, at, damage, IsInstanceValid( shooter ) ? shooter : null );
		QueueFree();
	}
}

/// <summary> The rocket's burst: an orange fireball swelling and fading, a white-hot core, a flash of light and smoke. </summary>
public partial class RocketBlast : Node3D
{
	const float Life = 0.7f;
	TimeSince age;
	MeshInstance3D fire, core;
	StandardMaterial3D fireM, coreM;
	OmniLight3D light;
	readonly List<(MeshInstance3D Mesh, Vector3 Velocity)> smoke = new();
	static StandardMaterial3D smokeM;

	static StandardMaterial3D Hot( Color c, float energy ) => new()
	{
		AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, EmissionEnabled = true, Emission = c,
		EmissionEnergyMultiplier = energy, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
	};

	public static void Spawn( Node parent, Vector3 at )
	{
		var b = new RocketBlast { Name = "Rocket Blast" };
		parent.AddChild( b );
		b.GlobalPosition = at;
		b.fireM = Hot( new Color( 1f, 0.55f, 0.15f ), 6f );
		b.coreM = Hot( new Color( 1f, 0.95f, 0.7f ), 6f );
		b.fire = new MeshInstance3D { Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 20, Rings = 10 }, MaterialOverride = b.fireM, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		b.core = new MeshInstance3D { Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 16, Rings = 8 }, MaterialOverride = b.coreM, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		b.AddChild( b.fire );
		b.AddChild( b.core );
		b.light = new OmniLight3D { LightColor = new Color( 1f, 0.6f, 0.3f ), LightEnergy = 8f, OmniRange = 9f, ShadowEnabled = false };
		b.AddChild( b.light );
		smokeM ??= new StandardMaterial3D { AlbedoColor = new Color( 0.35f, 0.33f, 0.32f, 0.55f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 1f };
		for ( var i = 0; i < 8; i++ )
		{
			var m = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 5 }, MaterialOverride = smokeM, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			b.AddChild( m );
			var dir = Rng.OnSphere();
			dir.Y = MathF.Abs( dir.Y );
			m.Position = dir * 0.6f;
			b.smoke.Add( (m, dir * Rng.Float( 2f, 4.5f )) );
		}
		b.Step( 0f );
		SeaStir.Blast( at, 0.6f );   // a smaller silt cloud than the alien blasts' (a big one hid the whole fight)
	}

	/// <summary> One puff of the rocket's smoke trail: a small grey ball that swells and fades. </summary>
	public static void Puff( Node parent, Vector3 at )
	{
		smokeM ??= new StandardMaterial3D { AlbedoColor = new Color( 0.35f, 0.33f, 0.32f, 0.55f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 1f };
		var puff = new MeshInstance3D { Name = "Rocket Smoke", Mesh = new SphereMesh { Radius = 0.12f, Height = 0.24f, RadialSegments = 8, Rings = 4 }, MaterialOverride = smokeM, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		parent.AddChild( puff );
		puff.GlobalPosition = at + Rng.InSphere( 0.05f );
		var tween = puff.CreateTween();
		tween.TweenProperty( puff, "scale", Vector3.One * Rng.Float( 2.2f, 3.2f ), 0.6f );
		tween.Parallel().TweenProperty( puff, "position", puff.Position + Vector3.Up * 0.3f, 0.6f );
		tween.TweenCallback( Callable.From( puff.QueueFree ) );
	}

	public override void _Process( double delta )
	{
		if ( age > Life ) { QueueFree(); return; }
		Step( (float)delta );
	}

	void Step( float dt )
	{
		var t = MathX.Clamp( (float)age / Life, 0f, 1f );
		var swell = 1f - (1f - t) * (1f - t) * (1f - t);
		fire.Scale = Vector3.One * MathX.Lerp( 0.5f, 2.3f, swell );
		fireM.AlbedoColor = new Color( 1f, MathX.Lerp( 0.7f, 0.3f, t ), 0.15f, MathF.Pow( 1f - t, 2.2f ) * 0.9f );
		fireM.Emission = fireM.AlbedoColor;
		core.Scale = Vector3.One * MathX.Lerp( 0.9f, 0.2f, t ) * (t < 0.4f ? 1f : 0f);
		coreM.AlbedoColor = new Color( 1f, 0.95f, 0.7f, 1f - t );
		light.LightEnergy = 8f * (1f - t) * (1f - t);
		foreach ( var (mesh, v) in smoke )
		{
			mesh.Position += v * dt * (1f - t);
			mesh.Scale = Vector3.One * MathX.Lerp( 0.8f, 2.6f, swell ) * (t > 0.85f ? (1f - t) / 0.15f : 1f);
		}
	}
}

/// <summary>
/// The Rocket Launcher's model (gun space, inches, +X along the barrel, +Z up, the grip at the origin): a fat olive tube
/// over the shoulder of the grip with a flared blast cone at the back, a sight and carry handle on top, hazard stripes,
/// the next rocket's red nose showing in the mouth ("Loaded"); and the rocket itself.
/// </summary>
public static class RocketModels
{
	public static readonly Vector3 Muzzle = new( 20.5f, 0f, 3.4f );
	static readonly Color Olive = new( 0.36f, 0.42f, 0.22f );
	static readonly Color DarkOlive = new( 0.2f, 0.24f, 0.13f );
	static readonly Color Steel = new( 0.5f, 0.52f, 0.56f );
	static readonly Color Hazard = new( 1f, 0.78f, 0.1f );
	static readonly Color RocketRed = new( 0.86f, 0.16f, 0.12f );

	public static void Launcher( Node3D gun )
	{
		var olive = GunKit.Paint( Olive, 0.6f );
		var dark = GunKit.Paint( DarkOlive, 0.7f );
		var steel = GunKit.Paint( Steel, 0.35f, 0.6f );
		var black = GunKit.Paint( new Color( 0.04f, 0.04f, 0.05f ), 0.6f );
		var hazard = GunKit.Paint( Hazard, 0.5f );
		const float z = 3.4f;
		GunKit.Grip( gun, dark );
		// The tube: one long barrel from just behind the grip to the mouth, a flared venturi at the back.
		GunKit.Barrel( gun, new Vector3( 8f, 0f, z ), 1.9f, 24f, olive, 1.9f, 32 );
		GunKit.Barrel( gun, new Vector3( -5.2f, 0f, z ), 1.75f, 2.6f, steel, 2.4f, 32 );
		GunKit.Cap( gun, new Vector3( -6.5f, 0f, z ), Vector3.Left, 2.0f, 0.1f, black );
		// The mouth: a steel ring, a dark bore and the next rocket's nose in it.
		GunKit.Barrel( gun, new Vector3( 19.8f, 0f, z ), 2.15f, 1.2f, steel, 2.2f, 32 );
		GunKit.Cap( gun, new Vector3( 20.35f, 0f, z ), Vector3.Right, 1.7f, 0.05f, black );
		var loaded = new Node3D { Name = "Loaded", Position = new Vector3( 18.4f, 0f, z ) };
		gun.AddChild( loaded );
		GunKit.Spike( loaded, Vector3.Zero, new Vector3( 2.6f, 0f, 0f ), 1.35f, GunKit.Paint( RocketRed, 0.4f ), 20 );
		// Bands and hazard stripes round the tube.
		foreach ( var x in new[] { -2.6f, 3.5f, 11.5f } ) GunKit.Band( gun, new Vector3( x, 0f, z ), 2.02f, 0.7f, dark );
		foreach ( var x in new[] { 15.4f, 16.5f } ) GunKit.Band( gun, new Vector3( x, 0f, z ), 1.98f, 0.55f, hazard );
		// The front grip under the tube, the carry handle and sight on top.
		GunKit.Block( gun, new Vector3( 9f, 0f, 0.4f ), new Vector3( 1.8f, 1.8f, 3.6f ), dark, 10f, 0.5f );
		GunKit.Strut( gun, new Vector3( -1f, 0f, z + 1.7f ), new Vector3( -1f, 0f, z + 3f ), 0.32f, dark );
		GunKit.Strut( gun, new Vector3( 4.5f, 0f, z + 1.7f ), new Vector3( 4.5f, 0f, z + 3f ), 0.32f, dark );
		GunKit.Strut( gun, new Vector3( -1f, 0f, z + 3f ), new Vector3( 4.5f, 0f, z + 3f ), 0.36f, dark );
		GunKit.Block( gun, new Vector3( 11.5f, 0f, z + 2.4f ), new Vector3( 2f, 1.2f, 1.4f ), black, 0f, 0.3f );
		GunKit.Lamp( gun, new Vector3( 12.55f, 0f, z + 2.4f ), Vector3.Right, 0.42f, new Color( 1f, 0.3f, 0.2f ) );
		GunKit.Bolts( gun, new Vector3( -1.5f, 1.95f, z ), new Vector3( 9f, 1.95f, z ), 5, 0.24f, new Vector3( 0f, 1f, 0f ), steel );
	}

	/// <summary> The rocket in flight, nose along -Z (LookAt), `scale` metres per inch. </summary>
	public static void Rocket( Node3D root, float scale )
	{
		var body = new Node3D { Name = "Rocket Body", Basis = new Basis( Vector3.Up, MathF.PI * 0.5f ).Scaled( Vector3.One * scale ) };
		root.AddChild( body );
		var red = GunKit.Paint( RocketRed, 0.4f );
		var steel = GunKit.Paint( Steel, 0.35f, 0.6f );
		var olive = GunKit.Paint( Olive, 0.6f );
		GunKit.Barrel( body, new Vector3( 0f, 0f, 0f ), 1.8f, 9f, olive, 1.8f, 20 );
		GunKit.Spike( body, new Vector3( 4.5f, 0f, 0f ), new Vector3( 9f, 0f, 0f ), 1.8f, red, 20 );
		GunKit.Band( body, new Vector3( 3.4f, 0f, 0f ), 1.88f, 0.8f, GunKit.Paint( Hazard, 0.5f ) );
		for ( var k = 0; k < 4; k++ )
		{
			var a = k / 4f * MathF.Tau;
			var o = new Vector3( 0f, MathF.Cos( a ), MathF.Sin( a ) );
			GunKit.Block( body, new Vector3( -3.6f, 0f, 0f ) + o * 2.4f, new Vector3( 2.6f, 0.3f + 1.6f * MathF.Abs( o.Y ), 0.3f + 1.6f * MathF.Abs( o.Z ) ), steel );
		}
		var flame = new Node3D { Name = "Flame", Position = new Vector3( -4.5f, 0f, 0f ) };
		body.AddChild( flame );
		GunKit.Spike( flame, Vector3.Zero, new Vector3( -7f, 0f, 0f ), 1.4f, GunKit.Paint( new Color( 1f, 0.55f, 0.15f ), 0.3f, 0f, 4f ), 12 );
		GunKit.Spike( flame, Vector3.Zero, new Vector3( -3.5f, 0f, 0f ), 0.8f, GunKit.Paint( new Color( 1f, 0.95f, 0.7f ), 0.3f, 0f, 6f ), 10 );
	}
}
