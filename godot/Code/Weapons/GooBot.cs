using Godot;

/// <summary> The Goo-Bot's numbers (what one skill point does, and the base kit). </summary>
public static partial class GooFx
{
	// The Goo Gun (user's rework, issue 48): hold to spray a stream of goo, one ammo a tick (32 a magazine, 12 a second).
	// Every `AmmoPer` ticks that stick are a blob on the enemy's ball, each blob hitting harder than the last (`BlobStep`),
	// up to `MaxBlobs`. Right click sets off all your goo, on enemies and on the ground; a ball left alone for `PopTime`
	// goes off by itself, and at once if its enemy dies.
	public const int AmmoPer = 4, MaxBlobs = 6, GlobsPerTick = 4;
	public const float SpraySpeed = 24f, SprayGravity = 5.5f, SprayLife = 1.3f, SprayHoming = 5f, BlobStep = 10f;
	public const float PopTime = 8f, PopPerBlob = 60f, PopBase = 2f, PopPerRadius = 0.35f, SlowPerBlob = 0.05f, MaxSlow = 0.6f;
	// Goo left on the world: set off, each patch within `CoatReach` of an enemy does `CoatDamage`, at most `CoatMost` of them.
	public const float CoatLife = 9f, CoatReach = 1.8f, CoatDamage = 9f;
	public const int CoatMost = 10;
	public static float PopRadius( int blobs ) => PopBase + PopPerRadius * blobs;
	// The ball's look: the heart is `HeartBase` m round on one blob and `HeartPer` m bigger with each one after.
	public const float HeartBase = 0.14f, HeartPer = 0.07f;
	public const float ThickPer = 0.12f, SlowSetPer = 1.5f, TarPitPer = 0.03f, HeavyPer = 0.1f, FeedbackPer = 0.08f, SplatterReach = 2f;
	public static float BoulderDamage( int n ) => 60f + 40f * n;
	public static float BoulderTime( int n ) => 2.5f + 0.5f * n;
	public const float VolatileRadius = 3f;
	// The Splat Jump (mouse 4): bounce up as a blob of jelly, land in a splat that glues the enemies near you.
	public const float SplatCost = 0.66f /* of the power bar, user's ask: no spamming it; +10% playtest 12/1 */, SplatHeight = 12.5f, RiseGravity = 14f, RiseMax = 2.2f, SplatForward = 2.5f, SlamSpeed = 24f, SlamTop = 36f, SlamGain = 40f, SlamHang = 0.1f, SlamMax = 1.6f, SlamSteer = 5f, SlamNudge = 0.5f, SplatRadius = 7f /* a ball, so it reaches enemies off the ground */, SplatDamage = 85f, SplatGlue = 1f, SplatPuddle = 3f, SplatPuddleTime = 4f, SplatStick = 0.9f;
	public const float BouncePer = 0.12f, SoftPer = 0.06f, SoftTime = 3f, ShellPer = 0.15f, PuddleSlow = 0.25f, PuddleSlowPer = 0.05f, PuddleDps = 4f;
	// The slam takes enemies it meets in the water down with it (issue 48), and its landing rolls out as a wave of goo.
	public const float SlamCatch = 1.7f, SlamLift = 0.8f, SlamHit = 60f, SlamPerMetre = 5f, WaveSpeed = 20f, WaveCore = 2.5f;
	public static int Dragged, DragHits, Detonations, CoatPops;
	public static float PuddleTime( int n ) => 3f + n;
	public static float QuakeReach( int n ) => 6f + n;
	public static float QuakeDamage( int n ) => 50f + 35f * n;
	public const float QuakeDelay = 0.3f;

	public static readonly Color Grape = new( 0.55f, 0.12f, 0.78f ), Magenta = new( 0.95f, 0.25f, 0.75f ), Pink = new( 1f, 0.62f, 0.92f ),
		Core = new( 0.2f, 0.03f, 0.34f ), Steel = new( 0.42f, 0.38f, 0.5f );

	/// <summary> Tests: how often each thing happened. </summary>
	public static int Blobs, BlobHits, Pops, BigPops, Splats, Quakes, Splatters, Boulders, BoulderHits, Refunds, Shells;
	public static int MostBlobs;

	// ---- The goo look: a cel-shaded translucent jelly with a dark core, a bright rim and bubbles inside, that wobbles ----

	static ShaderMaterial goo, jelly, puddle, gel;
	static ShaderMaterial golemSkin;
	/// <summary> A golem: see-through purple, so what it swallowed shows inside. </summary>
	public static ShaderMaterial GolemSkin => golemSkin ??= Make( new Color( 0.72f, 0.22f, 0.88f ), new Color( 0.32f, 0.05f, 0.45f ), Pink, 0.5f );
	public static ShaderMaterial Gel => gel ??= Make( Grape.Lerp( Magenta, 0.25f ), Grape.Darkened( 0.3f ), Magenta.Lerp( Pink, 0.35f ), 1f );
	public static ShaderMaterial Goo => goo ??= Make( Grape, Core, Pink, 0.8f );
	public static ShaderMaterial Jelly => jelly ??= Make( Magenta, Grape.Darkened( 0.3f ), Pink, 0.7f );
	public static ShaderMaterial PuddleLook => puddle ??= Make( Grape.Darkened( 0.25f ), Core, Magenta.Darkened( 0.2f ), 0.75f );
	static SphereMesh ball;
	public static SphereMesh Ball => ball ??= new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 24, Rings = 12 };

	static ShaderMaterial Make( Color body, Color core, Color rim, float alpha )
	{
		var m = new ShaderMaterial { Shader = ShaderPrep.Shared( GooCode ) };
		m.SetShaderParameter( "body", body );
		m.SetShaderParameter( "core", core );
		m.SetShaderParameter( "rim", rim );
		m.SetShaderParameter( "alpha", alpha );
		m.SetMeta( "no_caustics", true );
		return m;
	}

	/// <summary> A ball of goo (radius `r`) on its own node; `wobble` and `glow` are per instance. </summary>
	public static MeshInstance3D Blob( Node3D parent, Vector3 at, float r, Material look = null, string name = "Goo" )
	{
		var mi = new MeshInstance3D { Name = name, Mesh = Ball, MaterialOverride = look ?? Goo, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		parent.AddChild( mi );
		mi.Position = at;
		mi.Scale = Vector3.One * r;
		mi.SetInstanceShaderParameter( "seed", Rng.Float( 0f, 10f ) );
		mi.SetInstanceShaderParameter( "wobble", 0.06f );
		return mi;
	}

	/// <summary> A splash of goo drops. </summary>
	/// <summary> The splat jump's ball of goo: it swells out to `radius` and shrinks away. </summary>
	public static void Burst( Node parent, Vector3 at, float radius )
	{
		if ( parent is not Node3D root ) return;
		var ball = Blob( root, Vector3.Zero, 0.3f, Jelly, "Splat Ball" );
		ball.GlobalPosition = at;
		ball.SetInstanceShaderParameter( "wobble", 0.12f );
		var tween = ball.CreateTween();
		tween.TweenProperty( ball, "scale", Vector3.One * radius, 0.16f ).SetEase( Tween.EaseType.Out ).SetTrans( Tween.TransitionType.Cubic );
		tween.TweenProperty( ball, "scale", Vector3.One * 0.05f, 0.3f ).SetEase( Tween.EaseType.In ).SetTrans( Tween.TransitionType.Quad );
		tween.TweenCallback( Callable.From( ball.QueueFree ) );
	}

	public static void Splash( Vector3 at, int count, float speed, float size = 1.5f )
	{
		for ( var i = 0; i < count; i++ )
			GooDroplet.Spawn( at, (Rng.OnSphere() + Vector3.Up * 0.6f).SafeNormal() * Rng.Float( speed * 0.4f, speed ), Rng.Float() < 0.6f ? Grape : Magenta, Rng.Float( size * 0.6f, size * 1.3f ) );
	}

	/// <summary> The ground under a point (the world below it, else the sea floor). </summary>
	public static Vector3 Ground( Node3D context, Vector3 at )
	{
		var tr = Trace.Ray( context, at + Vector3.Up * 0.5f, at + Vector3.Down * 8f, Layers.World );
		return tr.Hit ? tr.HitPosition : at with { Y = SeaTerrain.HeightAt( at.X, at.Z ) };
	}

	/// <summary> Every live enemy within a radius of a point (by its nearest part). </summary>
	public static List<Creature> Near( Vector3 at, float radius, Creature skip = null )
	{
		var list = new List<Creature>();
		foreach ( var c in Creature.Everyone )
		{
			if ( c == skip || !GodotObject.IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
			if ( SkillFx.NearestPart( c, at ).DistanceTo( at ) <= radius ) list.Add( c );
		}
		return list;
	}

	const string GooCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_back, diffuse_toon, specular_toon;
uniform vec3 body : source_color = vec3( 0.55, 0.12, 0.78 );
uniform vec3 core : source_color = vec3( 0.2, 0.03, 0.34 );
uniform vec3 rim : source_color = vec3( 1.0, 0.62, 0.92 );
uniform float alpha = 0.8;
instance uniform float wobble = 0.06;
instance uniform float glow = 0.0;
instance uniform float seed = 0.0;
varying vec3 obj;
float hash( vec3 p ) { return fract( sin( dot( p, vec3( 12.9898, 78.233, 37.719 ) ) ) * 43758.5453 ); }
void vertex()
{
	obj = VERTEX;
	float t = TIME * 6.0 + seed * 13.0;
	float w = sin( VERTEX.y * 5.0 + t ) * 0.5 + sin( VERTEX.x * 4.0 - t * 1.3 ) * 0.35 + sin( VERTEX.z * 6.0 + t * 0.7 ) * 0.25;
	VERTEX += NORMAL * w * wobble * length( VERTEX );
}
void fragment()
{
	float f = 1.0 - clamp( dot( NORMAL, VIEW ), 0.0, 1.0 );
	vec3 c = mix( core, body, smoothstep( 0.0, 0.65, f ) );
	// Bubbles hanging inside: a few bright dots in object space cells.
	vec3 q = obj * 3.0 + seed;
	vec3 cell = floor( q );
	float b = step( 0.8, hash( cell ) ) * smoothstep( 0.3, 0.16, length( fract( q ) - 0.5 ) );
	c = mix( c, rim, b * 0.55 );
	float edge = smoothstep( 0.55, 0.95, f );
	c = mix( c, rim, edge * 0.8 );
	ALBEDO = c;
	EMISSION = c * ( 0.22 + glow * 2.2 ) + rim * edge * 0.5;
	ROUGHNESS = 0.12;
	SPECULAR = 0.9;
	ALPHA = mix( alpha, 1.0, edge );
}";
}

/// <summary>
/// The Goo-Bot's guns. The Goo Gun (slot 1): hold left click for a stream of goo (`GooSpray`) that coats the world and
/// piles up on enemies (`GooBall`); right click sets it all off. The Golem Launcher (slot 2, `GooGolem.cs`):
/// goo golems that hop to an enemy, swallow or hug it, digest it and pop.
/// </summary>
public partial class PlayerWeapon
{
	public bool Goo;
	Node3D tankGoo;

	public static PlayerWeapon GooGun( int slot = 1 ) => new()
	{
		Name = "GooGun", DisplayName = "Goo Gun", Slot = slot, ModelName = "goo", Goo = true,
		Damage = 35f /* the first blob on a ball; each one after it 10 more */, FireRate = 12f, Range = 30f, SpreadDegrees = 0f, Recoil = 0.05f,
		MagazineSize = 32, StartingReserve = 320, ReloadTime = 1.8f, Automatic = true,
		MuzzleFlashScale = 0f, ShakePerShot = 0.02f, FovKickPerShot = 0f, ShootSound = "goo_spray",
	};


	/// <summary> A shot for the guns that fire on their own terms (goo, jelly, pinball): ammo (`cost` a shot), sound, kick. </summary>
	bool BotShot( float volume = 0.9f, float pitch = 1f, int cost = 1 )
	{
		if ( IsReloading || TimeSinceShot < 1f / CurrentFireRate ) return false;
		if ( Ammo < cost && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); else Sfx.Play2D( "dry_fire" ); return false; }
		TimeSinceShot = 0f;
		if ( !InfiniteAmmo ) Ammo -= cost;
		Sfx.Play2D( ShootSound, volume, pitch, Sfx.GunBus );
		SeaStir.Shot( Eye );   // heard like any gun (the Blind Warden, fish)
		if ( ViewModel is not null && ViewModel.Visible ) ViewModel.Fire();
		juice?.Shake( ShakePerShot );
		juice?.KickFov( FovKickPerShot );
		Controls.Rumble( 0.25f );
		controller.EyeAngles += new Angles( -Recoil, Rng.Float( -Recoil, Recoil ) * 0.3f, 0f );
		return true;
	}

	Vector3 Aim => controller.Camera is { } cam ? -cam.GlobalBasis.Z : controller.EyeAngles.Forward;
	Vector3 Eye => controller.Camera?.GlobalPosition ?? controller.EyeTransform.Origin;

	/// <summary> Where a shot leaves from: the muzzle in view, the eye ahead of the robot from outside. </summary>
	Vector3 ShotFrom( Vector3 aim, float ahead ) => controller.SeenFromOutside ? controller.EyeTransform.Origin + aim * (ahead + 0.1f) : Eye + aim * ahead - controller.Camera.GlobalBasis.Y * 0.14f;

	/// <summary> Feedback: ammo back into the magazine (never past it). </summary>
	public void Refund( int ammo ) => Ammo = Math.Min( MagazineSize, Ammo + ammo );

	/// <summary> The Goo Gun and the Golem Launcher each frame (their own triggers, no aiming down sights). </summary>
	void UpdateGoo( float dt, bool free )
	{
		if ( controller.In.JustPressed( "reload" ) ) StartReload();
		if ( Goo && !IsReloading && Ammo < 1 && Reserve > 0 && !InfiniteAmmo ) StartReload();
		// Right click, with either gun and mid reload too: every bit of your goo goes off.
		if ( free && controller.In.JustPressed( "attack2" ) ) GooFx.Detonate( controller );
		if ( TestHoldGoo ) { SprayGoo( dt ); ShowTank( dt ); return; }
		var fire = Automatic ? controller.In.Pressed( "attack1" ) : controller.In.JustPressed( "attack1" );
		if ( Golems ) { UpdateGolems( free ); return; }
		if ( free && fire && !IsReloading ) SprayGoo( dt );
		else { spraying = 0f; sprayLeft = 0f; }
		if ( Goo ) ShowTank( dt );
	}

	float spraying, sprayLeft, sprayHeard;

	/// <summary> The stream, even at any frame rate: a tick for each 1/12 s held. </summary>
	void SprayGoo( float dt )
	{
		spraying += dt;
		sprayLeft = MathF.Min( sprayLeft + dt * CurrentFireRate, 3f );
		if ( spraying <= dt ) sprayLeft = MathF.Max( sprayLeft, TimeSinceShot > 1f / CurrentFireRate ? 1f : 0f );
		for ( ; sprayLeft >= 1f; sprayLeft-- ) if ( !SprayTick() ) { sprayLeft = 0f; break; }
	}

	bool SprayTick()
	{
		if ( Ammo < 1 && !InfiniteAmmo ) { if ( Reserve > 0 ) StartReload(); else if ( TimeSinceShot > 0.4f ) { TimeSinceShot = 0f; Sfx.Play2D( "dry_fire" ); } return false; }
		if ( !InfiniteAmmo ) Ammo--;
		TimeSinceShot = 0f;
		var sound = (sprayHeard += 1f) >= 2f || spraying < 0.05f;
		if ( sound ) { sprayHeard = 0f; Sfx.Play2D( ShootSound, 0.5f, Rng.Float( 0.94f, 1.06f ), Sfx.GunBus ); SeaStir.Shot( Eye ); }
		juice?.Shake( ShakePerShot );
		Controls.Rumble( 0.12f );
		controller.EyeAngles += new Angles( -Recoil, Rng.Float( -Recoil, Recoil ) * 0.6f, 0f );
		sloshSpeed += Rng.Float( -1.6f, 1.6f );
		var muzzle = ViewModel is not null && ViewModel.Visible ? ViewModel.Muzzle().Origin
			: controller.SeenFromOutside && controller.GetNodeOrNull<PlayerRig>( "PlayerRig" )?.WorldMuzzle() is { } held ? held.Origin : ShotFrom( Aim, 0.7f );
		GooSpray.Of( controller ).Emit( this, ShotFrom( Aim, 0.5f ), muzzle, Aim, 1f / CurrentFireRate );
		return true;
	}

	/// <summary> Testing aids: one blob's worth of stream, the trigger held this long, one jelly. </summary>
	public void TestGoo() { spraying = 1f; for ( var i = 0; i < GooFx.AmmoPer; i++ ) SprayTick(); }
	public void TestSpray( float dt ) => SprayGoo( dt );
	public bool TestHoldGoo;


	float slosh, sloshSpeed, shudder;

	/// <summary> The Goo Gun in hand: the tank empties and sloshes, and the nozzle shudders and swells as it sprays. </summary>
	void ShowTank( float dt )
	{
		if ( ViewModel is null ) return;
		if ( tankGoo is null || !IsInstanceValid( tankGoo ) ) { tankGoo = ViewModel.FindChild( "Tank Goo", true, false ) as Node3D; sprayNozzle = ViewModel.FindChild( "Nozzle", true, false ) as Node3D; gaugeNeedle = ViewModel.FindChild( "Needle", true, false ) as Node3D; }
		if ( tankGoo is null ) return;
		dt = MathF.Min( dt, 0.05f );
		sloshSpeed += (-90f * slosh - 3.5f * sloshSpeed) * dt;
		slosh = MathX.Clamp( slosh + sloshSpeed * dt, -0.35f, 0.35f );
		shudder = MathX.Lerp( shudder, spraying > 0f ? 1f : 0f, 1f - MathF.Exp( -18f * dt ) );
		var full = MathX.Clamp( Ammo / (float)MagazineSize, 0.04f, 1f );
		var z = MathX.Lerp( tankGoo.Scale.Z, full, 1f - MathF.Exp( -10f * dt ) );
		tankGoo.Transform = new Transform3D( new Basis( Vector3.Right, slosh ) * Basis.FromScale( new Vector3( 1f, 1f, z ) ), tankGoo.Position );
		if ( sprayNozzle is not null )
		{
			var throb = 1f + shudder * (0.1f + 0.07f * MathF.Sin( (float)Clock.Now * 46f ));
			sprayNozzle.Scale = new Vector3( 2f - throb, throb, throb );
		}
		if ( gaugeNeedle is not null ) gaugeNeedle.Rotation = new Vector3( MathX.Lerp( -1.1f, 1.1f, shudder ) + shudder * 0.12f * MathF.Sin( (float)Clock.Now * 31f ), 0f, 0f );
	}
	Node3D sprayNozzle, gaugeNeedle;

	/// <summary> A blob on a ball of this many blobs hits for this (the first one the gun's damage, each after it more). </summary>
	public float BlobDamage( int blob ) => (CurrentDamage + GooFx.BlobStep * ShotScale * (blob - 1)) * (1f + GooFx.ThickPer * Skill( SkillId.ThickGoo ));
}

/// <summary>
/// The goo on one enemy. Each blob is a lump stuck where it hit (carried by the nearest part, so it moves with the
/// limb), and they all swell with the count; the ball jiggles on a spring with each new blob, drips, and slows the
/// enemy (more with Tar Pit). set off by right click, or `PopTime` s after its last goo, it swells, glows and pops:
/// damage by the blobs to it and everything near, a shove, a splash (Splatter throws blobs onto the enemies near
/// by, Feedback refunds shots, Big Ball Energy turns a full ball into a rolling boulder). If the enemy dies under
/// it, it pops at once.
/// </summary>
public partial class GooBall : Node3D
{
	public static readonly List<GooBall> All = new();
	Creature victim;
	PlayerController owner;
	PlayerWeapon weapon;
	int blobs;
	float part;
	float left, jiggle, jiggleSpeed, dripTick, tickSound;
	Vector3 last, centre;
	bool hasLast, popped;
	readonly List<MeshInstance3D> lumps = new();
	readonly List<float> lumpSize = new();
	readonly List<Vector3> lumpDir = new();   // each stacked lump's way out from the heart, in the holder's turn
	readonly List<float> lumpAge = new();

	public int Blobs => blobs;
	/// <summary> Tests: the heart's position, and each lump's holder and size. </summary>
	public Vector3? HeartAt => lumps.Count > 0 && IsInstanceValid( lumps[0] ) ? lumps[0].GlobalPosition : null;
	public IEnumerable<(Node Holder, Vector3 At, float Size)> Lumps => lumps.Where( IsInstanceValid ).Select( l => (l.GetParent(), l.GlobalPosition, l.GlobalBasis.Scale.X) );
	public float Left => left;
	public Creature Victim => victim;
	int Skill( SkillId id ) => Skills.Rank( owner, id );
	float Upgrade => weapon is not null && IsInstanceValid( weapon ) ? weapon.UpgradeScale : 1f;
	float ShotScale => weapon is not null && IsInstanceValid( weapon ) ? weapon.ShotScale : 1f;
	public float PopTime => GooFx.PopTime + GooFx.SlowSetPer * Skill( SkillId.SlowSet );

	public static GooBall Of( Creature c ) => c is null ? null : All.FirstOrDefault( b => b.victim == c && !b.popped && IsInstanceValid( b ) );

	/// <summary> A tick of the stream sticks: every `AmmoPer` of them on one enemy are a blob (the first at once). </summary>
	public static void Spray( Creature c, Vector3 at, PlayerController owner, PlayerWeapon weapon )
	{
		var ball = Of( c );
		if ( ball is null ) { GooFx.BlobHits++; if ( Add( c, at, owner, weapon ) is { } made ) made.part = 1f; return; }
		ball.left = ball.PopTime;
		ball.jiggleSpeed += 2.5f;
		ball.part += 1f;
		if ( ball.part < GooFx.AmmoPer ) return;
		ball.part = 0f;
		GooFx.BlobHits++;
		Add( c, at, owner, weapon );
	}

	/// <summary> Goes off this many seconds from now. </summary>
	public void SetOff( float delay ) => left = MathF.Min( left, delay );
	public PlayerController Owner => owner;

	/// <summary> A blob of goo lands on an enemy at this point: on its ball, or a new ball. Returns the ball. </summary>
	public static GooBall Add( Creature c, Vector3 at, PlayerController owner, PlayerWeapon weapon )
	{
		if ( c is null || !IsInstanceValid( c ) || !IsInstanceValid( owner ) ) return null;
		var ball = Of( c );
		if ( ball is null )
		{
			if ( c.IsDead ) return null;
			ball = new GooBall { Name = "Goo Ball", victim = c, owner = owner, weapon = weapon };
			owner.GetTree().CurrentScene.AddChild( ball );
			All.Add( ball );
		}
		if ( weapon is not null && IsInstanceValid( weapon ) && weapon.Goo ) ball.weapon = weapon;
		ball.Stick( at );
		return ball;
	}

	/// <summary> The Goo Gun the owner carries (for the pop's damage upgrades), if any. </summary>
	public static PlayerWeapon GunOf( PlayerController owner ) => owner?.GetNodeOrNull<WeaponInventory>( "WeaponInventory" )?.Weapons.FirstOrDefault( w => w.Goo );

	void Stick( Vector3 at )
	{
		var more = blobs < GooFx.MaxBlobs;
		blobs = Math.Min( GooFx.MaxBlobs, blobs + 1 );
		GooFx.MostBlobs = Math.Max( GooFx.MostBlobs, blobs );
		left = PopTime;
		jiggleSpeed += 7f;
		if ( more ) Lump( at );
		Grow();
	}

	/// <summary>
	/// Where goo can hold on: the creature's own body parts, not its eyes and other weak spots, lanterns, hats and other small
	/// bits that swing, blink or get shot off (goo on them flapped about and vanished with them).
	/// </summary>
	CreaturePart Holder( Vector3 at )
	{
		CreaturePart best = null, any = null;
		float bestD = float.MaxValue, anyD = float.MaxValue;
		foreach ( var p in CreaturePart.All )
		{
			if ( p.Creature != victim || !IsInstanceValid( p ) || p.CollisionLayer == 0 ) continue;
			var d = Surface( p, at ).DistanceTo( at );
			if ( d < anyD ) { anyD = d; any = p; }
			if ( victim.WeakSpot( p.Index ) || Size( p ) < 0.14f || Dangly( p.Name ) ) continue;
			if ( d < bestD ) { bestD = d; best = p; }
		}
		return best ?? any;
	}

	static readonly string[] Danglers = { "Eye", "Lantern", "Lure", "Hat", "Crown", "Stalk", "Antenna", "Feeler", "Barb", "Whisker", "Lamp", "Horn", "Glove", "Scroll", "Bulb", "Shield", "Tentacle" };
	/// <summary> A bit that swings, blinks or comes off (by its name). </summary>
	static bool Dangly( string name ) => Danglers.Any( d => name.Contains( d, StringComparison.OrdinalIgnoreCase ) );

	/// <summary> A part's hit shape's radius in metres (its smallest half size). </summary>
	static float Size( CreaturePart p )
	{
		var scale = p.GlobalBasis.Scale.X;
		return (p.Collider?.Shape switch
		{
			SphereShape3D sp => sp.Radius,
			CapsuleShape3D cp => cp.Radius,
			CylinderShape3D cy => cy.Radius,
			BoxShape3D bx => MathF.Min( bx.Size.X, MathF.Min( bx.Size.Y, bx.Size.Z ) ) * 0.5f,
			_ => 0.3f,
		}) * scale;
	}

	/// <summary> The point on a part's skin nearest `p` (a little inside its hit shape, which is drawn a bit bigger than the body). </summary>
	static Vector3 Surface( CreaturePart part, Vector3 p )
	{
		var shape = part.Collider is { } c && IsInstanceValid( c ) ? c : null;
		var frame = shape?.GlobalTransform ?? part.GlobalTransform;
		var r = Size( part ) * 0.8f;
		var core = frame.Origin;
		if ( shape?.Shape is CapsuleShape3D cap )
		{
			var half = MathF.Max( 0f, cap.Height * 0.5f - cap.Radius ) * frame.Basis.Scale.Y;
			var axis = frame.Basis.Y.Normalized();
			core = frame.Origin + axis * MathX.Clamp( (p - frame.Origin).Dot( axis ), -half, half );
		}
		var off = p - core;
		return core + (off.LengthSquared() > 1e-6f ? off.Normalized() : Vector3.Up) * r;
	}

	void Lump( Vector3 at )
	{
		// Every lump sits on the part the heart is on, so the ball moves as one with it.
		var part = heartPart is not null && IsInstanceValid( heartPart ) ? heartPart : Holder( at );
		Node3D holder = part is not null ? part : victim;
		if ( part is not null && heartPart is null ) { heartPart = part; heartCap = MathF.Max( 0.12f, Size( part ) * 1.1f ); }
		// The first blob is the heart where it hit; later ones land round it, pulled in toward it, all pressed onto the skin.
		var spot = at;
		if ( lumps.Count > 0 && IsInstanceValid( lumps[0] ) )
		{
			var heart = lumps[0].GlobalPosition;
			var toward = at - heart;
			var reach = HeartRadius() * 1.1f;
			spot = heart + (toward.LengthSquared() > 1e-4f ? toward.LimitLength( reach ) : Rng.InSphere( reach ));
		}
		if ( part is not null ) spot = Surface( part, spot );
		var normal = part is not null ? (spot - Surface( part, spot ) + (spot - part.GlobalPosition)).SafeNormal() : Vector3.Up;
		if ( normal == Vector3.Zero ) normal = Vector3.Up;
		var lump = GooFx.Blob( holder, Vector3.Zero, 0.1f, null, "Goo Lump" );
		lump.GlobalPosition = spot;
		var inv = holder.GlobalTransform.AffineInverse();
		lumps.Add( lump );
		lumpSize.Add( lumps.Count == 1 ? 1f : Rng.Float( 0.6f, 0.8f ) );
		lumpDir.Add( (holder.GlobalBasis.Orthonormalized().Inverse() * normal).Normalized() );
		lumpAt.Add( inv * spot );
		lumpAge.Add( 0f );
	}
	CreaturePart heartPart;
	float heartCap = 1f;
	readonly List<Vector3> lumpAt = new();   // each lump's spot in its holder's space

	/// <summary> The heart's radius in metres: it swells a good step with every blob. </summary>
	float HeartRadius() => MathF.Min( heartCap, GooFx.HeartBase + GooFx.HeartPer * (blobs - 1) );   // never bigger than the part it is on

	/// <summary> Drops lumps freed with their part. </summary>
	void Grow()
	{
		for ( var i = lumps.Count - 1; i >= 0; i-- ) if ( !IsInstanceValid( lumps[i] ) ) { lumps.RemoveAt( i ); lumpSize.RemoveAt( i ); lumpDir.RemoveAt( i ); lumpAt.RemoveAt( i ); lumpAge.RemoveAt( i ); }
	}

	public override void _ExitTree() => All.Remove( this );

	public override void _PhysicsProcess( double delta )
	{
		var dt = (float)delta;
		if ( popped ) return;
		if ( !IsInstanceValid( owner ) || victim is null || !IsInstanceValid( victim ) ) { Clear(); QueueFree(); return; }
		Grow();
		if ( lumps.Count > 0 )
		{
			var sum = Vector3.Zero;
			foreach ( var l in lumps ) sum += l.GlobalPosition;
			centre = sum / lumps.Count;
		}
		else centre = victim.GlobalPosition + Vector3.Up * 0.5f;
		GlobalPosition = centre;
		// It went down under the goo: the ball pops at once.
		if ( victim.IsDead ) { Pop(); return; }
		left -= dt;
		if ( left <= 0f ) { Pop(); return; }
		// The slow: hold back part of each step it took (its walking and pulls alike), like coral. Bosses are too big.
		var now = victim.GlobalPosition;
		if ( hasLast && victim.Pullable )
		{
			var step = now - last;
			var slow = MathF.Min( GooFx.MaxSlow, (GooFx.SlowPerBlob + GooFx.TarPitPer * Skill( SkillId.TarPit )) * blobs );
			if ( step.Length() < 2f ) victim.Pull( -step * slow );
		}
		last = victim.GlobalPosition;
		hasLast = true;
		Animate( dt );
	}

	/// <summary> The jiggle (an underdamped spring kicked by each blob), the warning swell and glow, the drips. </summary>
	void Animate( float dt )
	{
		jiggleSpeed += (-140f * jiggle - 5f * jiggleSpeed) * dt;
		jiggle += jiggleSpeed * dt;
		var warn = MathF.Max( MathX.Clamp( 1f - left / 1.2f, 0f, 1f ), blobs >= GooFx.MaxBlobs ? 0.45f : 0f );   // a full ball throbs, ready
		var pulse = warn > 0f ? MathF.Sin( (float)Clock.Now * MathX.Lerp( 8f, 30f, warn ) ) * 0.5f + 0.5f : 0f;
		var swell = 1f + 0.35f * warn * warn + 0.08f * pulse * warn;
		var heartR = HeartRadius();
		var squash = MathX.Clamp( jiggle * 0.08f, -0.35f, 0.35f );
		var heartAt = lumps.Count > 0 ? lumps[0].GlobalPosition : centre;
		for ( var i = 0; i < lumps.Count; i++ )
		{
			var l = lumps[i];
			lumpAge[i] += dt;
			// A new lump plops on: it grows in with an overshoot, and glows a moment.
			var a = lumpAge[i];
			var plop = a < 0.3f ? 1f + 0.35f * MathF.Sin( a / 0.3f * MathF.PI ) - 0.6f * MathF.Max( 0f, 1f - a / 0.12f ) : 1f;
			var r = lumpSize[i] * heartR * swell * plop;
			// Pinned where it landed on the part (it rides the limb), flattened onto the skin, swelling outward.
			if ( l.GetParent() is Node3D holder )
			{
				var basis = holder.GlobalBasis.Orthonormalized();
				var normal = (basis * lumpDir[i]).Normalized();
				var flat = i == 0 ? 0.75f : 0.6f;
				l.GlobalPosition = holder.GlobalTransform * lumpAt[i] + normal * r * flat * 0.35f;
				var y = normal;
				var x = y.Cross( MathF.Abs( y.Y ) < 0.95f ? Vector3.Up : Vector3.Right ).Normalized();
				l.GlobalBasis = new Basis( x, y, x.Cross( y ) ) * Basis.FromScale( new Vector3( r * (1f + squash), r * flat * (1f - squash), r * (1f + squash) ) );   // in metres, whatever the part's scale
			}
			l.SetInstanceShaderParameter( "glow", MathF.Max( warn * (0.5f + 0.5f * pulse), MathF.Max( 0f, 1f - a / 0.25f ) * 0.6f ) );
			l.SetInstanceShaderParameter( "wobble", 0.06f + 0.04f * blobs / 6f + MathF.Abs( squash ) * 0.4f + 0.1f * warn );
		}
		if ( left < 1.2f && (tickSound -= dt) <= 0f ) { tickSound = MathX.Lerp( 0.35f, 0.1f, warn ); Sfx.Play( "goo_stick", centre, 0.25f, 1.2f + warn ); }
		if ( (dripTick -= dt) <= 0f && lumps.Count > 0 )
		{
			dripTick = Rng.Float( 0.15f, 0.35f ) / MathF.Max( 1f, blobs * 0.5f );
			var from = lumps[Rng.Int( 0, lumps.Count - 1 )];
			GooDroplet.Spawn( from.GlobalPosition + Vector3.Down * from.Scale.Y * 0.6f, Vector3.Down * Rng.Float( 0.3f, 1f ), GooFx.Grape, Rng.Float( 0.8f, 1.6f ), 1.4f );
		}
	}

	void Clear()
	{
		foreach ( var l in lumps ) if ( IsInstanceValid( l ) ) l.QueueFree();
		lumps.Clear();
		lumpSize.Clear();
		lumpDir.Clear();
		lumpAt.Clear();
		lumpAge.Clear();
	}

	/// <summary> Testing aid: pops it now. </summary>
	public void TestPop() => Pop();

	void Pop()
	{
		if ( popped ) return;
		popped = true;
		GooFx.Pops++;
		var n = blobs;
		var at = centre;
		Clear();
		QueueFree();
		if ( !IsInstanceValid( owner ) ) return;
		var heavy = 1f + GooFx.HeavyPer * Skill( SkillId.HeavyGoo );
		var radius = GooFx.PopRadius( n ) * heavy;
		var damage = GooFx.PopPerBlob * n * ShotScale * heavy;
		if ( n >= GooFx.MaxBlobs ) GooFx.BigPops++;
		if ( IsInstanceValid( victim ) && !victim.IsDead ) SkillFx.HitPart( victim, damage, at, owner );
		foreach ( var c in GooFx.Near( at, radius, victim ) )
		{
			var d = SkillFx.NearestPart( c, at ).DistanceTo( at );
			SkillFx.HitPart( c, damage * (1f - 0.5f * d / radius), at, owner );
			SkillFx.Shove( c, (c.GlobalPosition - at).Flat().SafeNormal() * (0.5f + 0.15f * n) + Vector3.Up * 0.3f );
			if ( !c.IsDead ) c.Stun( 0.3f );
		}
		weapon?.MarkHit();
		// The splash.
		GooFx.Splash( at, 6 + 5 * n, 2.5f + 0.7f * n, 1.6f + 0.15f * n );
		for ( var i = 0; i < 3 + n; i++ ) GpuFx.Bubble( at + Rng.InSphere( 0.4f ), Rng.Float( 0.05f, 0.14f ), Rng.Float( 0f, 0.2f ), Rng.Float( 0.8f, 1.6f ) );
		Shockwave.Spawn( GetTree().CurrentScene, at, radius, GooFx.Magenta );
		GooPuddle.Lay( owner, GooFx.Ground( owner, at ), 0.5f + 0.12f * n, 4f, 0f, 0f );
		Sfx.Play( "goo_pop", at, 0.6f + 0.07f * n, 1.25f - 0.06f * n );
		if ( owner.GlobalPosition.DistanceTo( at ) < 14f ) owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.06f * n );
		// Feedback: shots back into the Goo Gun's magazine (a chance for each blob).
		var feed = Skill( SkillId.Feedback );
		if ( feed > 0 && GunOf( owner ) is { } gun )
		{
			var back = 0;
			for ( var i = 0; i < n; i++ ) if ( Rng.Float() < GooFx.FeedbackPer * feed ) back++;
			if ( back > 0 ) { GooFx.Refunds += back; gun.Refund( back * GooFx.AmmoPer ); }
		}
		// Splatter: the splash throws a blob onto the enemies near by (restarting their own balls' clocks).
		var splat = Skill( SkillId.Splatter );
		if ( splat > 0 )
			foreach ( var c in GooFx.Near( at, radius + GooFx.SplatterReach, victim ).OrderBy( c => c.GlobalPosition.DistanceTo( at ) ).Take( splat ).ToList() )
			{
				GooFx.Splatters++;
				var to = SkillFx.NearestPart( c, at );
				GooStreak( at, to );
				Add( c, to, owner, weapon );
			}
		// Big Ball Energy: a full ball breaks off and rolls on as a boulder of goo.
		var big = Skill( SkillId.BigBallEnergy );
		if ( big > 0 && n >= GooFx.MaxBlobs )
		{
			var away = (at - owner.GlobalPosition).Flat().SafeNormal();
			if ( away == Vector3.Zero ) away = Vector3.Forward;
			GooBoulder.Roll( weapon, owner, at + Vector3.Up * 0.3f, away * 9f + Vector3.Up * 2f, big );
		}
	}

	/// <summary> A blob thrown from one point to another (Splatter): a short arc of drops. </summary>
	static void GooStreak( Vector3 from, Vector3 to )
	{
		for ( var i = 0; i < 6; i++ )
		{
			var t = i / 5f;
			var p = from.Lerp( to, t ) + Vector3.Up * MathF.Sin( t * MathF.PI ) * 0.8f;
			GooDroplet.Spawn( p, (to - from).SafeNormal() * 2f, GooFx.Magenta, 1.4f, 0.6f );
		}
	}
}

/// <summary> A puddle of goo on the ground: it grows in, and fades by shrinking. One with a slow (Sticky Split, the Splat's Puddle) holds enemies back in it, and one with damage stings them. </summary>
public partial class GooPuddle : Node3D
{
	public static readonly List<GooPuddle> All = new();
	PlayerController owner;
	float radius, life, age, slow, dps, tick;
	MeshInstance3D disc;
	readonly Dictionary<Creature, Vector3> lastAt = new();

	public float Slow => slow;
	/// <summary> Seconds an enemy coming into the puddle is stuck (the splat jump's), once each. </summary>
	public float Stick;
	readonly HashSet<Creature> stuck = new();
	public bool Holds( Creature c ) => GodotObject.IsInstanceValid( c ) && (c.GlobalPosition - GlobalPosition).Flat().Length() < radius;

	public static GooPuddle Lay( PlayerController owner, Vector3 at, float radius, float life, float slow, float dps )
	{
		if ( owner is null || !IsInstanceValid( owner ) ) return null;
		// Only so many: the oldest plain ones go first.
		if ( All.Count > 40 ) All.FirstOrDefault( p => p.slow <= 0f )?.QueueFree();
		var p = new GooPuddle { Name = "Goo Puddle", owner = owner, radius = radius, life = life, slow = slow, dps = dps };
		owner.GetTree().CurrentScene.AddChild( p );
		p.GlobalPosition = at + Vector3.Up * 0.03f;
		p.disc = GooFx.Blob( p, Vector3.Zero, 0.01f, GooFx.PuddleLook, "Puddle" );
		p.disc.SetInstanceShaderParameter( "wobble", 0.03f );
		All.Add( p );
		return p;
	}

	public override void _ExitTree() => All.Remove( this );

	public override void _PhysicsProcess( double delta )
	{
		var dt = (float)delta;
		age += dt;
		if ( age > life || !IsInstanceValid( owner ) ) { QueueFree(); return; }
		var grow = MathX.Clamp( age / 0.25f, 0f, 1f );
		var fade = MathX.Clamp( (life - age) / 0.8f, 0f, 1f );
		var r = radius * (1f - (1f - grow) * (1f - grow)) * fade;
		disc.Scale = new Vector3( r, 0.035f + 0.02f * fade, r );
		if ( slow <= 0f && dps <= 0f && Stick <= 0f ) return;
		tick -= dt;
		var sting = tick <= 0f;
		if ( sting ) tick = 0.5f;
		foreach ( var c in Creature.Everyone )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || !Holds( c ) ) { if ( c is not null ) lastAt.Remove( c ); continue; }
			if ( slow > 0f && c.Pullable && lastAt.TryGetValue( c, out var was ) )
			{
				var step = c.GlobalPosition - was;
				if ( step.Length() < 2f ) c.Pull( -step.Flat() * slow );
			}
			lastAt[c] = c.GlobalPosition;
			if ( Stick > 0f && stuck.Add( c ) ) c.Stun( Stick );
			if ( sting && dps > 0f ) PlayerPerks.Hurt( c, dps * 0.5f, c.GlobalPosition, GlobalPosition, owner );
		}
	}
}

/// <summary> Big Ball Energy: a full goo ball breaks off as a boulder of goo that rolls through enemies (each hit is a blob on them too), growing as it goes, then splats. </summary>
public partial class GooBoulder : BotBall
{
	int rank;
	float grow = 1f;
	MeshInstance3D skin;

	public static GooBoulder Roll( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 velocity, int rank )
	{
		GooFx.Boulders++;
		var b = new GooBoulder { Name = "Goo Boulder", rank = rank };
		b.Radius = 0.5f;
		b.Gravity = 9f;
		b.Drag = 0.05f;
		b.Restitution = 0.3f;
		b.MaxBounces = 8;
		b.Life = GooFx.BoulderTime( rank );
		b.HitGap = 0.6f;
		b.Launch( weapon, owner, from, velocity );
		return b;
	}

	protected override void Build()
	{
		skin = GooFx.Blob( look, Vector3.Zero, Radius, GooFx.Goo, "Boulder" );
		skin.SetInstanceShaderParameter( "wobble", 0.12f );
		for ( var i = 0; i < 6; i++ ) GooFx.Blob( look, Rng.OnSphere() * Radius * 0.8f, Radius * Rng.Float( 0.3f, 0.45f ), GooFx.Jelly, "Lump" );
	}

	protected override void Step( float dt )
	{
		// It keeps rolling on: pushed along the way it goes (water drag would stop it).
		var flat = Velocity.Flat();
		if ( flat.Length() < 7f ) Velocity += flat.SafeNormal() * 6f * dt;
		if ( (age % 0.1f) < dt ) GooDroplet.Spawn( GlobalPosition + Vector3.Down * Radius * 0.8f, Vector3.Up * 0.5f, GooFx.Grape, 2f, 0.8f );
	}

	protected override bool HitEnemy( Creature c, Node3D part, Vector3 at, float speed )
	{
		GooFx.BoulderHits++;
		var scale = weapon is not null && IsInstanceValid( weapon ) ? weapon.UpgradeScale : 1f;
		SkillFx.HitPart( c, GooFx.BoulderDamage( rank ) * scale, at, owner );
		SkillFx.Shove( c, (Velocity.Flat().SafeNormal() + (c.GlobalPosition - GlobalPosition).Flat().SafeNormal()).SafeNormal() * 1.6f + Vector3.Up * 0.7f );
		if ( !c.IsDead ) { c.Stun( 0.5f ); GooBall.Add( c, at, owner, weapon ); }
		Sfx.Play( "goo_stick", at, 0.8f, 0.6f );
		owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.1f );
		// Picking up goo as it goes.
		grow = MathF.Min( 1.8f, grow + 0.12f );
		Radius = 0.5f * grow;
		look.Scale = Vector3.One * grow;
		return false;
	}

	protected override void Finish()
	{
		var at = GlobalPosition;
		GooFx.Splash( at, 24, 4f, 2f );
		Shockwave.Spawn( GetTree().CurrentScene, at, 2.5f * grow, GooFx.Magenta );
		GooPuddle.Lay( owner, GooFx.Ground( owner, at ), 0.8f * grow, 4f, 0f, 0f );
		Sfx.Play( "goo_pop", at, 0.8f, 0.7f );
	}
}

/// <summary> The Goo-Bot's gun models, on the Blaster's rig like the trident shooter. </summary>
public static class GooModels
{
	public static readonly Vector3 GooMuzzle = new( 27f, 0f, 3.2f ), GolemMuzzle = new( 20f, 0f, 3.4f );
	static readonly Color Dark = new( 0.16f, 0.12f, 0.22f );

	/// <summary>
	/// The Goo Gun (weapon redesign, user's ask "go bolder"): a big flit-gun sprayer. A fat plum pump body in chrome
	/// bands, a tall glass tank of sloshing goo on top ("Tank", "Tank Goo"), hoses down to a ribbed barrel, a wide flared
	/// bell of a nozzle ("Nozzle": it throbs as it sprays) dripping goo, a pressure gauge for the player ("Gauge",
	/// "Needle") and a T-handled pump rod out the back.
	/// </summary>
	public static void GooGun( Node3D gun )
	{
		var dark = GunKit.Paint( Dark, 0.5f, 0.4f );
		var plum = GunKit.Paint( GooFx.Grape.Darkened( 0.35f ), 0.4f, 0.3f );
		var magenta = GunKit.Paint( GooFx.Magenta, 0.35f, 0.1f );
		var chrome = GunKit.Paint( new Color( 0.82f, 0.82f, 0.88f ), 0.2f, 0.9f );
		var glass = new StandardMaterial3D { AlbedoColor = new Color( 0.85f, 0.9f, 1f, 0.22f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f, Metallic = 0.1f, RimEnabled = true, Rim = 0.6f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		GunKit.Grip( gun, dark );
		// The pump body, fat in the middle, with chrome bands and a magenta stripe down each side.
		GunKit.Hull( gun, new[] { (-2.6f, 1.3f, 1.4f, 3.2f), (0f, 2.5f, 2.6f, 3.3f), (6f, 2.9f, 3.0f, 3.3f), (10.5f, 2.2f, 2.3f, 3.2f), (12.2f, 1.6f, 1.7f, 3.2f) }, plum, 2.4f, 32, "Pump" );
		foreach ( var (x, w, h) in new[] { (2.2f, 2.8f, 2.9f), (8.6f, 2.6f, 2.7f) } )
			GunKit.Hull( gun, new[] { (x - 0.45f, w + 0.12f, h + 0.12f, 3.3f), (x + 0.45f, w + 0.1f, h + 0.1f, 3.3f) }, chrome, 2.4f, 32, "Band" );
		foreach ( var y in new[] { -1f, 1f } ) GunKit.Block( gun, new Vector3( 5.4f, y * 2.82f, 2.6f ), new Vector3( 5.2f, 0.25f, 0.8f ), magenta );
		// The barrel: dark, ringed with plum ribs.
		GunKit.Barrel( gun, new Vector3( 15f, 0f, 3.2f ), 1.5f, 6.4f, dark, 1.3f, 20 );
		foreach ( var x in new[] { 12.8f, 14.6f, 16.4f } ) GunKit.Band( gun, new Vector3( x, 0f, 3.2f ), 1.72f - (x - 12.8f) * 0.04f, 0.75f, plum );
		// The nozzle: a wide flared bell with a chrome rim, goo in its mouth and drips off the lip.
		var nozzle = new Node3D { Name = "Nozzle", Position = new Vector3( 19f, 0f, 3.2f ) };
		gun.AddChild( nozzle );
		GunKit.Barrel( nozzle, new Vector3( 2.1f, 0f, 0f ), 1.3f, 5.4f, magenta, 3.3f, 28 );
		GunKit.Barrel( nozzle, new Vector3( 4.9f, 0f, 0f ), 3.45f, 0.8f, chrome, -1f, 28 );
		var inside = GooFx.Blob( nozzle, new Vector3( 4.6f, 0f, 0f ), 1f, GooFx.Goo, "Mouth Goo" );
		inside.Scale = new Vector3( 1.1f, 2.8f, 2.8f );
		inside.SetInstanceShaderParameter( "wobble", 0.12f );
		GooFx.Blob( nozzle, new Vector3( 5.3f, 0f, -3.1f ), 0.85f, GooFx.Goo, "Drip" );
		GooFx.Blob( nozzle, new Vector3( 5.0f, 1.3f, -2.8f ), 0.55f, GooFx.Goo, "Drip" );
		// The tank: tall glass on chrome collars, the goo sloshing inside.
		var tank = new Node3D { Name = "Tank", Position = new Vector3( 5.6f, 0f, 5.8f ) };
		gun.AddChild( tank );
		GunKit.Strut( tank, Vector3.Zero, new Vector3( 0f, 0f, 5.6f ), 2.9f, glass, 24 );
		var fill = new Node3D { Name = "Tank Goo" };
		tank.AddChild( fill );
		var goo = GooFx.Blob( fill, new Vector3( 0f, 0f, 2.7f ), 1f, GooFx.Goo, "Goo" );
		goo.Scale = new Vector3( 2.6f, 2.6f, 2.7f );
		goo.SetInstanceShaderParameter( "wobble", 0.12f );
		GunKit.Strut( tank, new Vector3( 0f, 0f, 5.4f ), new Vector3( 0f, 0f, 6.2f ), 3.15f, chrome, 24 );
		GunKit.Strut( tank, new Vector3( 0f, 0f, -0.4f ), new Vector3( 0f, 0f, 0.5f ), 3.15f, chrome, 24 );
		GunKit.Strut( tank, new Vector3( 0f, 0f, 6.2f ), new Vector3( 0f, 0f, 7.0f ), 1.0f, magenta, 16 );
		foreach ( var y in new[] { -1f, 1f } )
		{
			var points = new[] { new Vector3( 7.2f, 2.4f * y, 6.4f ), new Vector3( 10f, 3.1f * y, 5.6f ), new Vector3( 13.5f, 2.6f * y, 4.4f ), new Vector3( 17.4f, 1.3f * y, 3.6f ) };
			GunKit.Pipe( gun, points, 0.5f, dark );
			GunKit.Ball( gun, points[0], 0.8f, chrome );
			GunKit.Ball( gun, points[^1], 0.7f, chrome );
		}
		// The pressure gauge, on the back of the body facing the player.
		var gauge = new Node3D { Name = "Gauge", Position = new Vector3( -0.6f, 0f, 5.6f ) };
		gun.AddChild( gauge );
		GunKit.Barrel( gauge, Vector3.Zero, 1.3f, 0.7f, chrome, -1f, 20 );
		GunKit.Barrel( gauge, new Vector3( -0.25f, 0f, 0f ), 1.06f, 0.35f, GunKit.Paint( new Color( 0.95f, 0.93f, 0.85f ), 0.6f, 0f ), -1f, 20 );
		var needle = new Node3D { Name = "Needle" };
		gauge.AddChild( needle );
		GunKit.Strut( needle, new Vector3( -0.5f, 0f, -0.15f ), new Vector3( -0.5f, 0f, 0.85f ), 0.11f, GunKit.Paint( new Color( 0.9f, 0.15f, 0.2f ), 0.4f, 0f ), 6 );
		// The pump rod and its T-handle out the back.
		GunKit.Strut( gun, new Vector3( -2.4f, 0f, 3.2f ), new Vector3( -5.2f, 0f, 3.2f ), 0.45f, chrome, 14 );
		GunKit.Strut( gun, new Vector3( -5.6f, -2.0f, 3.2f ), new Vector3( -5.6f, 2.0f, 3.2f ), 0.6f, dark, 14 );
		foreach ( var y in new[] { -2.1f, 2.1f } ) GunKit.Ball( gun, new Vector3( -5.6f, y, 3.2f ), 0.75f, magenta );
	}

	/// <summary>
	/// The Golem Launcher (weapon redesign): a gun that is a monster. A plum body swelling into a wide mouth ringed with
	/// white fangs, two goggling eyes on top, and the glass brood jar on its back with a little golem wobbling inside
	/// ("Jar", "Loaded": it hides just after a shot).
	/// </summary>
	public static void GolemLauncher( Node3D gun )
	{
		var dark = GunKit.Paint( Dark, 0.5f, 0.4f );
		var plum = GunKit.Paint( GooFx.Grape.Darkened( 0.35f ), 0.4f, 0.3f );
		var pink = GunKit.Paint( GooFx.Magenta, 0.35f, 0.1f );
		var chrome = GunKit.Paint( new Color( 0.82f, 0.82f, 0.88f ), 0.2f, 0.9f );
		var white = GunKit.Paint( new Color( 0.97f, 0.97f, 1f ), 0.2f, 0f );
		var black = GunKit.Paint( new Color( 0.02f, 0.02f, 0.04f ), 0.1f, 0f );
		var throat = GunKit.Paint( new Color( 0.35f, 0.05f, 0.18f ), 0.6f );
		var glass = new StandardMaterial3D { AlbedoColor = new Color( 0.85f, 0.9f, 1f, 0.22f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f, Metallic = 0.1f, RimEnabled = true, Rim = 0.6f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		GunKit.Grip( gun, dark );
		// The body swells forward into the mouth.
		GunKit.Hull( gun, new[] { (-2.4f, 1.1f, 1.2f, 3.4f), (1f, 2.1f, 2.3f, 3.4f), (7f, 2.6f, 2.8f, 3.4f), (12f, 3.0f, 3.1f, 3.4f), (16f, 4.6f, 4.6f, 3.4f), (16.6f, 4.7f, 4.7f, 3.4f) }, plum, 2.2f, 36, "Body" );
		foreach ( var (x, w) in new[] { (4f, 2.4f), (9.5f, 2.85f) } ) GunKit.Hull( gun, new[] { (x - 0.4f, w + 0.1f, w + 0.25f, 3.4f), (x + 0.4f, w + 0.12f, w + 0.27f, 3.4f) }, chrome, 2.2f, 36, "Band" );
		// The mouth: a pink lip, a dark red throat and a ring of fangs.
		GunKit.Part( gun, new TorusMesh { InnerRadius = 3.8f, OuterRadius = 5.4f, Rings = 32, RingSegments = 12 }, pink, new Vector3( 16.9f, 0f, 3.4f ), new Basis( Vector3.Back, -MathF.PI * 0.5f ), "Lip" );
		GunKit.Cap( gun, new Vector3( 16.4f, 0f, 3.4f ), Vector3.Right, 4.0f, 0.2f, throat, 28 );
		for ( var i = 0; i < 10; i++ )
		{
			var a = i * MathF.Tau / 10f + 0.3f;
			var dir = new Vector3( 0f, MathF.Cos( a ), MathF.Sin( a ) );
			var at = new Vector3( 17.2f, 0f, 3.4f ) + dir * 3.9f;
			GunKit.Spike( gun, at, at - dir * 1.9f + new Vector3( 0.6f, 0f, 0f ), 0.55f, white, 6 );
			// Fins of fang round the outside of the lip, so the mouth reads from behind the gun.
			GunKit.Spike( gun, at + dir * 1.2f - new Vector3( 0.4f, 0f, 0f ), at + dir * 2.6f + new Vector3( 1.0f, 0f, 0f ), 0.42f, pink, 6 );
		}
		// Two goggling eyes on top, behind the mouth.
		foreach ( var y in new[] { -1.5f, 1.5f } )
		{
			GunKit.Pipe( gun, new[] { new Vector3( 9.4f, y * 1.2f, 5.6f ), new Vector3( 9.6f, y * 2.4f, 8.0f ), new Vector3( 9.0f, y * 2.9f, 9.2f ) }, 0.42f, plum );
			GunKit.Ball( gun, new Vector3( 9.0f, y * 2.9f, 9.6f ), 1.25f, white );
			GunKit.Ball( gun, new Vector3( 8.0f, y * 2.95f, 9.7f ), 0.6f, black );
		}
		// The brood jar on the back, with a little golem in goo, eyes and all.
		var jar = new Node3D { Name = "Jar", Position = new Vector3( 4.5f, 0f, 6.2f ) };
		gun.AddChild( jar );
		GunKit.Strut( jar, new Vector3( 0f, 0f, -0.6f ), new Vector3( 0f, 0f, 0.2f ), 2.75f, chrome, 22 );
		GunKit.Strut( jar, Vector3.Zero, new Vector3( 0f, 0f, 5f ), 2.4f, glass, 22 );
		GunKit.Strut( jar, new Vector3( 0f, 0f, 4.9f ), new Vector3( 0f, 0f, 5.5f ), 2.7f, chrome, 22 );
		GunKit.Ball( jar, new Vector3( 0f, 0f, 5.8f ), 0.7f, pink );
		var loaded = new Node3D { Name = "Loaded" };
		jar.AddChild( loaded );
		var g = GooFx.Blob( loaded, new Vector3( 0f, 0f, 2.2f ), 1.9f, GooFx.Jelly, "Jar Golem" );
		g.SetInstanceShaderParameter( "wobble", 0.14f );
		foreach ( var y in new[] { -0.7f, 0.7f } )
		{
			GunKit.Ball( loaded, new Vector3( -1.4f, y, 3.2f ), 0.75f, white );
			GunKit.Ball( loaded, new Vector3( -2f, y, 3.25f ), 0.35f, black );
		}
		GunKit.Pipe( gun, new[] { new Vector3( 6.4f, 1.4f, 8.6f ), new Vector3( 8.6f, 1.6f, 8.0f ), new Vector3( 10f, 1.6f, 6.0f ) }, 0.42f, chrome );
		GunKit.Barrel( gun, new Vector3( -3.0f, 0f, 3.2f ), 1.0f, 1.6f, dark, 1.3f, 16 );
	}
}
