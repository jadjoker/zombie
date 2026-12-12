using Godot;

/// <summary>
/// Chef-Bot's Fish Fryer right click (user's ask 12/12): a hot oil "noob tube". It lobs a glass jar of boiling oil for
/// `ChefFx.OilBombCost` ammo; the jar bursts on the first thing it meets (or after `OilBombFuse` s) in a hot oil blast:
/// `OilBombDamage` (scaled by the fryer's upgrades, less toward the edge of `OilBombRadius`), and everything splashed
/// sizzles (Burn for `OilBombBurnTime` s) and cooks `OilBombCook`. Online every machine flies its own copy (the fryer
/// runs on everyone's copy of the robot from its input); hits go through `SkillFx.HitPart` like the Flambé.
/// </summary>
public partial class PlayerWeapon
{
	float oilBombCooldown;

	void UpdateOilBomb( float dt, bool free )
	{
		oilBombCooldown -= dt;
		if ( !free || !controller.In.JustPressed( "attack2" ) || IsReloading || oilBombCooldown > 0f ) return;
		FireOilBomb();
	}

	/// <summary> Lobs a hot oil jar as if right clicked (and the testing hook). False when there isn't the ammo. </summary>
	public bool FireOilBomb()
	{
		if ( Ammo < ChefFx.OilBombCost && !InfiniteAmmo )
		{
			Sfx.Play2D( "dry_fire", 0.6f, 0.8f );
			if ( Ammo + Reserve >= ChefFx.OilBombCost && Reserve > 0 ) StartReload();
			return false;
		}
		if ( !InfiniteAmmo ) Ammo -= ChefFx.OilBombCost;
		oilBombCooldown = ChefFx.OilBombCooldown;
		TimeSinceShot = 0f;
		ChefFx.OilBombs++;
		var aim = Aim;
		var from = controller.SeenFromOutside ? controller.EyeTransform.Origin + aim * 0.7f : Eye + aim * 0.6f - controller.Camera.GlobalBasis.Y * 0.2f;
		OilBomb.Fire( this, controller, from, aim * ChefFx.OilBombSpeed + Vector3.Up * ChefFx.OilBombLoft );
		Sfx.Play2D( "oil_tube", 1f, Rng.Float( 0.95f, 1.05f ), Sfx.GunBus );
		SeaStir.Shot( Eye );
		juice?.Shake( 0.3f );
		juice?.KickFov( 2.5f );
		Controls.Rumble( 0.35f );
		controller.EyeAngles += new Angles( -2.5f, 0f, 0f );
		return true;
	}
}

/// <summary> The jar of boiling oil in flight: an arc, and a hot oil blast where it lands. </summary>
public partial class OilBomb : Node3D
{
	PlayerController owner;
	PlayerWeapon weapon;
	Vector3 velocity;
	float age;
	Godot.Collections.Array<Rid> exclude;
	Node3D look;
	static SphereMesh jar;
	static CylinderMesh neck;
	static StandardMaterial3D glass, oil, cork;

	public static void Fire( PlayerWeapon weapon, PlayerController owner, Vector3 from, Vector3 velocity )
	{
		var b = new OilBomb { Name = "Oil Bomb", weapon = weapon, owner = owner, velocity = velocity };
		owner.GetTree().CurrentScene.AddChild( b );
		b.GlobalPosition = from;
		b.exclude = new Godot.Collections.Array<Rid> { owner.GetRid() };
		jar ??= new SphereMesh { Radius = 0.13f, Height = 0.26f, RadialSegments = 14, Rings = 7 };
		neck ??= new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.06f, Height = 0.1f, RadialSegments = 8, Rings = 1 };
		glass ??= new StandardMaterial3D { AlbedoColor = new Color( 0.9f, 0.95f, 1f, 0.35f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.05f, RimEnabled = true, Rim = 0.5f };
		oil ??= GunKit.Paint( ChefFx.Oil, 0.2f, 0f, 2.2f );
		cork ??= GunKit.Paint( ChefFx.Wood, 0.8f );
		b.look = new Node3D { Name = "Look" };
		b.AddChild( b.look );
		b.look.AddChild( new MeshInstance3D { Mesh = jar, MaterialOverride = glass, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		b.look.AddChild( new MeshInstance3D { Mesh = jar, MaterialOverride = oil, Scale = Vector3.One * 0.8f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		b.look.AddChild( new MeshInstance3D { Mesh = neck, MaterialOverride = cork, Position = new Vector3( 0f, 0.15f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		b.AddChild( new OmniLight3D { LightColor = ChefFx.Oil, LightEnergy = 1.2f, OmniRange = 2.5f, ShadowEnabled = false } );
	}

	public override void _PhysicsProcess( double delta )
	{
		var dt = (float)delta;
		age += dt;
		if ( !IsInstanceValid( owner ) ) { QueueFree(); return; }
		using var remoteSounds = Sfx.Remote( owner );
		velocity += Vector3.Down * ChefFx.OilBombGravity * dt;
		var from = GlobalPosition;
		var to = from + velocity * dt;
		look.Rotation += new Vector3( 7f, 0f, 4f ) * dt;   // tumbling end over end
		var tr = Trace.Sphere( owner, 0.12f, from, to, Layers.World | Layers.Creature, exclude );
		if ( tr.Hit ) { Burst( tr.HitPosition + tr.Normal * 0.1f ); return; }
		GlobalPosition = to;
		if ( age > ChefFx.OilBombFuse ) Burst( to );
	}

	void Burst( Vector3 at )
	{
		QueueFree();
		Blast( owner, weapon, at );
	}

	/// <summary> The hot oil blast at `at`: hits, sizzles and cooks every enemy splashed. </summary>
	public static void Blast( PlayerController owner, PlayerWeapon weapon, Vector3 at )
	{
		ChefFx.OilBlasts++;
		var scale = IsInstanceValid( weapon ) ? weapon.UpgradeScale * (1f + ChefFx.HotOilPer * Skills.Rank( owner, SkillId.HotOil )) : 1f;
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) continue;
			var part = SkillFx.NearestPart( c, at );
			var d = part.DistanceTo( at );
			if ( d > ChefFx.OilBombRadius ) continue;
			var falloff = MathX.Lerp( 1f, 0.5f, d / ChefFx.OilBombRadius );
			ChefFx.OilBombHits++;
			SkillFx.HitPart( c, ChefFx.OilBombDamage * scale * falloff * ChefCook.Scale( owner, c ), at, owner );
			if ( IsInstanceValid( weapon ) ) { if ( c.IsDead ) weapon.MarkKill(); else weapon.MarkHit(); }
			if ( c.IsDead ) continue;
			ChefCook.Heat( c, ChefFx.OilBombCook, owner, ding: false );
			Affliction.Apply( c, Affliction.Kind.Burn, ChefFx.OilBombBurn * scale, ChefFx.OilBombBurnTime, owner );
		}
		var scene = (Engine.GetMainLoop() as SceneTree)?.CurrentScene;
		for ( var i = 0; i < 34; i++ ) GooDroplet.Spawn( at, (Rng.OnSphere() + Vector3.Up * 0.8f).SafeNormal() * Rng.Float( 2f, 7f ), i % 3 == 0 ? ChefFx.Flame : ChefFx.Oil, Rng.Float( 0.7f, 1.4f ) );
		Shockwave.Spawn( scene, at, ChefFx.OilBombRadius, ChefFx.Oil );
		if ( scene is not null )
		{
			var glow = new OmniLight3D { LightColor = ChefFx.Flame, LightEnergy = 4f, OmniRange = ChefFx.OilBombRadius * 2f, ShadowEnabled = false };
			scene.AddChild( glow );
			glow.GlobalPosition = at + Vector3.Up * 0.5f;
			glow.CreateTween().TweenProperty( glow, "light_energy", 0f, 0.5f );
			Fx.Expire( glow, 0.6f );
		}
		Sfx.Play( "oil_burst", at, 1f, Rng.Float( 0.95f, 1.05f ) );
		Sfx.Play( "fry_sizzle", at, 0.9f, Rng.Float( 0.9f, 1.05f ) );
		PinballPopup.Show( at + Vector3.Up, "SIZZLE!", ChefFx.Oil, 1.1f );
	}
}
