using Godot;

/// <summary>
/// Poseidon's third phase, "Lord of the Deep" (user's ask 12/7), at <see cref="Poseidon.Phase3At"/>: he roars, a storm
/// breaks over the sea (green lightning flashes in the distance) and he gains four moves:
/// - Trident Lightning: glowing circles on the sand where players stand and are heading; each is struck a moment later.
/// - Riptide: a current sweeps across the arena and drags everyone while he throws tridents.
/// - Maelstrom: one giant whirlpool round him pulls everyone in; its middle hurts; two seahorses come up.
/// - Last Stand, at <see cref="Poseidon.LastStandAt"/>: he rises and charges a blast in a crystal on his trident (part
///   <see cref="Poseidon.CrystalIndex"/>). Shoot it to pieces in time and he is stunned; if not, the blast fills the arena.
/// </summary>
public partial class Poseidon
{
	public const float Phase3At = 0.2f, LastStandAt = 0.05f;
	// Trident Lightning.
	public float LightningRadius = 2.6f, LightningDamage = 32f;
	public const float LightningWarn = 1.2f, LightningGap = 0.3f, LightningRaise = 0.7f;
	// Riptide.
	public float RiptideAccel = 18f;
	public const float RiptideTime = 6f, RiptideRaise = 0.8f;
	// Maelstrom.
	public float MaelstromRadius = 32f, MaelstromCore = 5f, MaelstromPull = 14f, MaelstromDps = 30f;
	public const float MaelstromTime = 7f;
	// Last Stand.
	public float LastStandShare = 0.025f, LastStandDamage = 75f, LastStandReach = 80f, LastStandBodyMultiplier = 0.25f, StunnedMultiplier = 1.5f;
	public const float LastStandCharge = 9f, LastStandStun = 4f, LastStandAgain = 25f;
	public const int CrystalIndex = 7;
	/// <summary> Tests: what the third phase did. </summary>
	public static int Storms, Bolts, BoltHits, Riptides, Maelstroms, MaelstromHits, LastStands, LastStandBlasts, LastStandBreaks;

	TimeUntil riptideReady, maelstromReady, lastStandReady, nextFlash = 2f;
	TimeSince maelstromTick;
	Riptide riptide;
	PoseidonVortex maelstrom;
	bool stormCast;
	float crystalHealth;
	Node3D crystal;
	MeshInstance3D crystalMesh;
	StandardMaterial3D crystalPaint;
	OmniLight3D crystalLight;
	// Online: the last lightning cast, sent to joiners.
	readonly Vector3[] boltAt = new Vector3[6];
	int boltCount, boltCasts;

	/// <summary> The pose his body takes: the new moves borrow the summon (both arms up, roaring). </summary>
	Mode Pose => mode switch
	{
		Mode.Lightning or Mode.Riptide or Mode.Maelstrom or Mode.LastStand => Mode.Summon,
		Mode.Stunned => Mode.Swim,
		_ => mode,
	};

	public bool RiptideLive => riptide is not null && IsInstanceValid( riptide ) && riptide.Live;
	public float CrystalFraction => crystalHealth / MathF.Max( 1f, LastStandShare * (health?.MaxHealth ?? 1f) );
	public bool InLastStand => mode == Mode.LastStand;

	/// <summary> His third phase: a roar, a ring of lightning and whirlpools, and from now on faster and closer still. </summary>
	void Storm()
	{
		if ( Phase >= 3 || mode is Mode.Dead ) return;
		Phase = 3;
		Storms++;
		afterWindUp = null;
		SwimSpeed = 8f; KeepAway = 10f; Volley = 5; MaxSeahorses = 8;
		riptideReady = 4f; maelstromReady = 8f; lastStandReady = 0f;
		Sfx.Play2D( "boss_spawn", 1f, 0.6f );
		Sfx.Play2D( "eel_thunder", 0.9f, 0.7f );
		var floor = Sculpt.FloorBelow( this, GlobalPosition, 80f );
		for ( var i = 0; i < 6; i++ )
		{
			var a = i * MathF.Tau / 6f;
			var at = GlobalPosition + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * 7f;
			at.Y = floor;
			PoseidonVortex.Burst( this, at, 1.2f );
			RayBolt.Arc( GetTree().CurrentScene, at + Vector3.Up * 40f, at, 0.25f, 8f, i % 2 == 0 );
		}
		foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive ) p.Juice?.Shake( 1f );
		WindUp( Mode.Summon, null );
	}

	/// <summary> Phase 3's moves, chosen first when he is ready for one; false to let the older moves be picked. </summary>
	bool StormAttack()
	{
		if ( RiptideLive ) { WindUp( Mode.WindUp, ThrowTrident ); return true; }   // tridents while the current drags them
		var roll = Rng.Float();
		if ( roll < 0.25f ) { StartStorm( Mode.Lightning ); return true; }
		if ( roll < 0.4f && riptideReady <= 0f ) { StartStorm( Mode.Riptide ); return true; }
		if ( roll < 0.52f && maelstromReady <= 0f ) { StartStorm( Mode.Maelstrom ); return true; }
		return false;
	}

	void StartStorm( Mode m )
	{
		stormCast = false;
		SetMode( m );
		nextAttack = Rest();
		switch ( m )
		{
			case Mode.Lightning: Sfx.Play( "trident_charge", GlobalPosition, 1.1f, 0.6f ); break;
			case Mode.Riptide: Sfx.Play( "whirl_warn", GlobalPosition, 1.1f, 0.7f ); break;
			case Mode.Maelstrom: Sfx.Play( "whirlpool", GlobalPosition, 1.2f, 0.55f ); break;
		}
	}

	/// <summary> Every frame of a phase 3 move (host). </summary>
	void StormMove( PlayerSurvivor prey, float dt )
	{
		var u = (float)inMode;
		switch ( mode )
		{
			case Mode.Lightning:
				Hold( prey, dt );
				if ( !stormCast && u >= LightningRaise ) { stormCast = true; CastLightning(); }
				if ( u >= LightningRaise + 0.7f ) { SetMode( Mode.Swim ); nextAttack = Rest(); }
				break;
			case Mode.Riptide:
				Hold( prey, dt );
				if ( !stormCast && u >= RiptideRaise ) { stormCast = true; StartRiptide( prey ); }
				if ( u >= RiptideRaise + 0.3f ) { SetMode( Mode.Swim ); nextAttack = 0.5f; }
				break;
			case Mode.Maelstrom:
				Hold( prey, dt );
				RotateY( dt * 1.5f );
				Maelstrom( u, dt );
				if ( u >= MaelstromTime ) { maelstrom?.Finish(); maelstrom = null; SetMode( Mode.Swim ); nextAttack = Rest(); }
				break;
			case Mode.LastStand:
				LastStand( prey, u, dt );
				break;
			case Mode.Stunned:
				// Reeling: sinks low, the trident drooping, open to every shot.
				velocity = velocity.Lerp( Vector3.Zero, 1f - MathF.Exp( -3f * dt ) );
				var low = floorY + HoverHeight * 0.55f;
				GlobalPosition = GlobalPosition with { Y = MathX.Lerp( GlobalPosition.Y, low, 1f - MathF.Exp( -2f * dt ) ) };
				RotateY( dt * MathF.Sin( u * 3f ) * 0.6f );
				if ( u >= LastStandStun ) { SetMode( Mode.Swim ); nextAttack = 0.6f; }
				break;
		}
	}

	// ---- Trident Lightning ----

	void CastLightning()
	{
		var prey = Target;
		if ( prey is null ) return;
		var alive = PlayerSurvivor.All.Where( p => p.IsAlive && p.Controller is not null ).ToList();
		var count = Math.Min( boltAt.Length, 4 + alive.Count );
		var spots = new List<Vector3>();
		// Where the target is, and where they will be in 0.7 and 1.4 s if they keep going.
		var v = prey.Controller?.Velocity.Flat() ?? Vector3.Zero;
		spots.Add( prey.WorldPosition );
		spots.Add( prey.WorldPosition + v * 0.7f );
		spots.Add( prey.WorldPosition + v * 1.4f );
		foreach ( var p in alive ) if ( p != prey && spots.Count < count ) spots.Add( p.WorldPosition + p.Controller.Velocity.Flat() * 0.7f );
		while ( spots.Count < count )
		{
			var a = Rng.Float( 0f, MathF.Tau );
			spots.Add( prey.WorldPosition + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * Rng.Float( 3f, 7f ) );
		}
		// The first two would land on top of each other for a player standing still: spread them.
		if ( v.Length() < 1f ) spots[1] = prey.WorldPosition + Vector3.Up.Cross( (prey.WorldPosition - GlobalPosition).Flat().SafeNormal() ) * 4f;
		if ( v.Length() < 1f ) spots[2] = prey.WorldPosition - Vector3.Up.Cross( (prey.WorldPosition - GlobalPosition).Flat().SafeNormal() ) * 4f;
		boltCount = count;
		for ( var i = 0; i < count; i++ )
		{
			var at = Sculpt.InBounds( spots[i] );
			at.Y = Sculpt.FloorBelow( this, at + Vector3.Up * 3f, 30f );
			boltAt[i] = at;
			StormMark.Place( this, at, LightningRadius, LightningWarn + i * LightningGap, Puppet ? 0f : LightningDamage );
		}
		boltCasts++;
		Sfx.Play2D( "eel_storm", 0.8f, 0.7f );
	}

	// ---- Riptide ----

	void StartRiptide( PlayerSurvivor prey )
	{
		if ( prey is null ) return;
		var across = Vector3.Up.Cross( (prey.WorldPosition - GlobalPosition).Flat().SafeNormal() ) * (Rng.Float() < 0.5f ? -1f : 1f);
		if ( across == Vector3.Zero ) across = Vector3.Right;
		riptide?.Finish();
		riptide = Riptide.Start( this, across, RiptideTime, Puppet ? 0f : RiptideAccel );
		riptideReady = 16f;
		Riptides++;
		Sfx.Play2D( "surge", 0.9f, 0.6f );
	}

	// ---- Maelstrom ----

	Vector3 MaelstromCentre => GlobalPosition with { Y = floorY };

	void Maelstrom( float u, float dt )
	{
		if ( !stormCast )
		{
			stormCast = true;
			Maelstroms++;
			maelstromReady = 18f;
			maelstromTick = 0f;
			maelstrom = PoseidonVortex.Whirl( this, MaelstromCentre, 4.5f, MaelstromTime + 0.4f );
			var horses = Seahorse.All.Count( s => !s.IsDead );
			if ( horses < MaxSeahorses && !Puppet )
			{
				var director = WaveDirector.Current;
				for ( var i = 0; i < Math.Min( 2, MaxSeahorses - horses ); i++ )
				{
					var a = Rng.Float( 0f, MathF.Tau );
					var at = Sculpt.InBounds( GlobalPosition + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * 12f );
					at.Y = Sculpt.FloorBelow( this, at, 80f ) + 1.6f;
					var horse = Seahorse.Spawn( GetTree().CurrentScene, at, SeahorseHealth );
					Summoned++;
					director?.Adopt( horse );
				}
			}
		}
		if ( Puppet ) return;
		var ramp = MathX.Clamp( u / 1.5f, 0f, 1f ) * MathX.Clamp( (MaelstromTime - u) / 0.5f, 0f, 1f );
		var centre = MaelstromCentre;
		var bite = maelstromTick >= 0.5f;
		if ( bite ) maelstromTick = 0f;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
			var off = (centre - c.GlobalPosition).Flat();
			var d = off.Length();
			if ( d > MaelstromRadius ) continue;
			var inward = off.SafeNormal();
			var swirl = Vector3.Up.Cross( inward );
			var pull = MaelstromPull * ramp * (0.5f + 0.5f * (1f - d / MaelstromRadius));
			NetPlayer.Push( c, (inward + swirl * 0.4f) * pull * dt );
			if ( bite && d < MaelstromCore && ramp > 0.5f )
			{
				MaelstromHits++;
				p.Health?.OnDamage( new DamageInfo { Damage = MaelstromDps * 0.5f, Attacker = this, Position = c.GlobalPosition + Vector3.Up, Origin = centre } );
			}
		}
	}

	// ---- Last Stand ----

	void StartLastStand()
	{
		if ( mode is Mode.Dead ) return;
		afterWindUp = null;
		LastStands++;
		crystalHealth = LastStandShare * health.MaxHealth;
		SetMode( Mode.LastStand );
		MakeCrystal();
		Sfx.Play2D( "trident_charge", 1f, 0.5f );
		Sfx.Play2D( "boss_spawn", 0.8f, 0.5f );
	}

	void LastStand( PlayerSurvivor prey, float u, float dt )
	{
		// Rises high over the sand, turning to face them, the crystal blazing brighter.
		velocity = Vector3.Zero;
		var high = floorY + HoverHeight + 3f;
		GlobalPosition = GlobalPosition with { Y = MathX.Lerp( GlobalPosition.Y, high, 1f - MathF.Exp( -1.5f * dt ) ) };
		if ( prey is not null ) Face( prey.WorldPosition - GlobalPosition, 2f, dt );
		ShowCrystal( u );
		if ( crystalHealth <= 0f ) { BreakCrystal(); return; }
		if ( u >= LastStandCharge ) Blast();
	}

	void MakeCrystal()
	{
		DropCrystal();
		if ( heldTrident is null ) return;
		crystal = new Node3D { Name = "Storm Crystal", Position = new Vector3( 0f, 0f, -0.33f ) };
		heldTrident.AddChild( crystal );
		crystalPaint = new StandardMaterial3D
		{
			AlbedoColor = new Color( 0.45f, 1f, 0.4f ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			EmissionEnabled = true, Emission = new Color( 0.45f, 1f, 0.4f ), EmissionEnergyMultiplier = 2f,
		};
		crystalPaint.SetMeta( "no_caustics", true );
		crystalMesh = new MeshInstance3D { Name = "Gem", Mesh = new SphereMesh { Radius = 0.08f, Height = 0.22f, RadialSegments = 6, Rings = 2 }, MaterialOverride = crystalPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Rotation = new Vector3( MathF.PI / 2f, 0f, 0f ) };
		crystal.AddChild( crystalMesh );
		crystalLight = new OmniLight3D { LightColor = new Color( 0.45f, 1f, 0.45f ), LightEnergy = 2f, OmniRange = 8f, ShadowEnabled = false };
		crystal.AddChild( crystalLight );
		var part = CreaturePart.Create( this, CrystalIndex, "Poseidon Crystal", 0.12f );
		crystal.AddChild( part );
	}

	void DropCrystal()
	{
		if ( crystal is not null && IsInstanceValid( crystal ) ) crystal.QueueFree();
		crystal = null;
	}

	/// <summary> The crystal pulses faster and brighter as the charge builds, cracks show as it is shot (its light flickers). </summary>
	void ShowCrystal( float u )
	{
		if ( crystal is null || !IsInstanceValid( crystal ) ) return;
		var k = MathX.Clamp( u / LastStandCharge, 0f, 1f );
		var beat = 0.5f + 0.5f * MathF.Sin( u * (4f + k * 20f) );
		var hurt = 1f - MathX.Clamp( CrystalFraction, 0f, 1f );
		crystalMesh.Scale = Vector3.One * (1f + k * 0.6f + beat * 0.15f);
		crystalPaint.EmissionEnergyMultiplier = 2f + k * 6f + beat * 2f;
		crystalLight.LightEnergy = (2f + k * 8f) * (Rng.Float() < hurt * 0.4f ? 0.2f : 1f);
		crystalLight.OmniRange = 8f + k * 20f;
		if ( Rng.Float() < 0.1f + k * 0.4f )
			RayBolt.Arc( GetTree().CurrentScene, crystal.GlobalPosition, crystal.GlobalPosition + Rng.OnSphere() * Rng.Float( 2f, 4f + k * 6f ), 0.08f, 3f, false );
	}

	void BreakCrystal()
	{
		LastStandBreaks++;
		var at = crystal is not null && IsInstanceValid( crystal ) ? crystal.GlobalPosition : HandAt;
		ShatterFx( at );
		DropCrystal();
		lastStandReady = LastStandAgain;
		SetMode( Mode.Stunned );
	}

	void ShatterFx( Vector3 at )
	{
		Sfx.Play( "glass_break", at, 1.2f, 0.6f );
		Sfx.Play2D( "boss_spawn", 0.7f, 0.9f );
		gore?.GooBurst( at, Vector3.Up, new Color( 0.45f, 1f, 0.4f ), 10, 300f, 1f );
		for ( var i = 0; i < 6; i++ ) RayBolt.Arc( GetTree().CurrentScene, at, at + Rng.OnSphere() * 5f, 0.15f, 4f, i == 0 );
	}

	void Blast()
	{
		LastStandBlasts++;
		var at = crystal is not null && IsInstanceValid( crystal ) ? crystal.GlobalPosition : HandAt;
		BlastFx( at );
		DropCrystal();
		lastStandReady = LastStandAgain;
		SetMode( Mode.Swim );
		nextAttack = Rest();
		if ( Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			if ( c.GlobalPosition.DistanceTo( at ) > LastStandReach ) continue;
			p.Health?.OnDamage( new DamageInfo { Damage = LastStandDamage, Attacker = this, Position = c.GlobalPosition + Vector3.Up, Origin = at } );
			NetPlayer.Push( c, (c.GlobalPosition - at).Flat().SafeNormal() * 12f + Vector3.Up * 6f );
		}
	}

	void BlastFx( Vector3 at )
	{
		Sfx.Play2D( "leviathan_crash", 1f, 0.6f );
		Sfx.Play2D( "eel_thunder", 1f, 0.5f );
		var scene = GetTree().CurrentScene;
		AlienBlast.Spawn( scene, at, 6f );
		var floor = Sculpt.FloorBelow( this, at, 80f );
		ShockRing.Send( scene, at with { Y = floor }, 30f, 60f, 0f, 0f, this );
		for ( var i = 0; i < 10; i++ )
		{
			var a = i * MathF.Tau / 10f;
			var to = at with { Y = floor } + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * Rng.Float( 10f, 30f );
			RayBolt.Arc( scene, at, to, 0.3f, 8f, i % 3 == 0 );
		}
		foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive ) p.Juice?.Shake( 1.2f );
	}

	// ---- The storm overhead ----

	/// <summary> Phase 3, host and joiners: now and then green lightning strikes the sand far off, with thunder. </summary>
	void StormTick( float dt )
	{
		if ( nextFlash > 0f ) return;
		nextFlash = Rng.Float( 2.5f, 5f );
		var near = PlayerSurvivor.Local ?? Target;
		if ( near is null ) return;
		var a = Rng.Float( 0f, MathF.Tau );
		var at = Sculpt.InBounds( near.WorldPosition + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * Rng.Float( 18f, 35f ) );
		at.Y = Sculpt.FloorBelow( this, at + Vector3.Up * 10f, 60f );
		var scene = GetTree().CurrentScene;
		RayBolt.Arc( scene, at + Vector3.Up * 45f, at, 0.18f, 10f, false );
		var flash = new OmniLight3D { Name = "Storm Flash", LightColor = new Color( 0.6f, 1f, 0.75f ), LightEnergy = 6f, OmniRange = 70f, ShadowEnabled = false };
		scene.AddChild( flash );
		flash.GlobalPosition = at + Vector3.Up * 20f;
		Fx.Expire( flash, 0.12f );
		Sfx.Play2D( "eel_thunder", 0.45f, Rng.Float( 0.55f, 0.75f ) );
	}

	/// <summary> His third phase's leftovers when he dies or leaves. </summary>
	void EndStorm()
	{
		riptide?.Finish();
		riptide = null;
		if ( maelstrom is not null && IsInstanceValid( maelstrom ) ) maelstrom.Finish();
		maelstrom = null;
		DropCrystal();
	}

	// ---- Online ----

	void StormWrite( List<float> s )
	{
		s.Add( boltCasts ); s.Add( boltCount );
		for ( var i = 0; i < boltAt.Length; i++ ) { s.Add( boltAt[i].X ); s.Add( boltAt[i].Y ); s.Add( boltAt[i].Z ); }
		var live = RiptideLive;
		s.Add( live ? 1f : 0f );
		s.Add( live ? riptide.Heading.X : 0f ); s.Add( live ? riptide.Heading.Z : 0f );
		s.Add( crystalHealth );
	}

	int seenBolts = -1;
	const int StormSlot = 14, StormLength = 2 + 18 + 4;

	void StormRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < StormSlot + StormLength ) return;
		var r = s[StormSlot..];
		var casts = (int)r[0];
		if ( seenBolts >= 0 && casts > seenBolts )
		{
			var count = Math.Clamp( (int)r[1], 0, boltAt.Length );
			for ( var i = 0; i < count; i++ ) StormMark.Place( this, new Vector3( r[2 + i * 3], r[3 + i * 3], r[4 + i * 3] ), LightningRadius, LightningWarn + i * LightningGap, 0f );
			Sfx.Play2D( "eel_storm", 0.8f, 0.7f );
		}
		seenBolts = casts;
		var live = r[20] > 0.5f;
		if ( live && !RiptideLive ) riptide = Riptide.Start( this, new Vector3( r[21], 0f, r[22] ), RiptideTime, 0f );
		else if ( !live && RiptideLive ) { riptide.Finish(); riptide = null; }
		crystalHealth = r[23];
	}

	/// <summary> A joiner's copy changing move: the maelstrom shows, the crystal appears, shatters or blasts (harmless here). </summary>
	void StormModeChange( Mode from, Mode next )
	{
		if ( next == Mode.Maelstrom ) maelstrom = PoseidonVortex.Whirl( this, MaelstromCentre, 4.5f, MaelstromTime + 0.4f );
		if ( from == Mode.Maelstrom && maelstrom is not null && IsInstanceValid( maelstrom ) ) { maelstrom.Finish(); maelstrom = null; }
		if ( next == Mode.LastStand ) MakeCrystal();
		if ( from == Mode.LastStand )
		{
			var at = crystal is not null && IsInstanceValid( crystal ) ? crystal.GlobalPosition : HandAt;
			if ( next == Mode.Stunned ) ShatterFx( at ); else BlastFx( at );
			DropCrystal();
		}
	}
}

/// <summary>
/// A circle of Poseidon's lightning on the sand: a ring with a filling disc of green light, then a bolt from the sky that
/// hurts players inside it. A joiner's copy (damage 0) only shows.
/// </summary>
public partial class StormMark : Node3D
{
	float radius, warn, damage;
	Node3D owner;
	TimeSince age;
	bool struck;
	MeshInstance3D ring, fill;
	StandardMaterial3D ringPaint, fillPaint;
	public static int Live;

	public static void Place( Node3D owner, Vector3 at, float radius, float warn, float damage )
	{
		var scene = owner?.GetTree()?.CurrentScene;
		if ( scene is null ) return;
		var m = new StormMark { Name = "Storm Mark", owner = owner, radius = radius, warn = warn, damage = damage };
		scene.AddChild( m );
		m.GlobalPosition = at + Vector3.Up * 0.08f;
	}

	static StandardMaterial3D Paint( float alpha )
	{
		var m = new StandardMaterial3D
		{
			AlbedoColor = new Color( 0.45f, 1f, 0.5f, alpha ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		m.SetMeta( "no_caustics", true );
		return m;
	}

	public override void _Ready()
	{
		Live++;
		age = 0f;
		ringPaint = Paint( 0.9f );
		fillPaint = Paint( 0.35f );
		ring = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = radius - 0.15f, OuterRadius = radius, Rings = 32, RingSegments = 4 }, MaterialOverride = ringPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		ring.Scale = new Vector3( 1f, 0.2f, 1f );
		AddChild( ring );
		fill = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = 0.02f, RadialSegments = 32, Rings = 1 }, MaterialOverride = fillPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		fill.Scale = new Vector3( 0.02f, 1f, 0.02f );
		AddChild( fill );
	}

	public override void _ExitTree() => Live--;

	public override void _Process( double delta )
	{
		var t = (float)age;
		if ( !struck )
		{
			var k = MathX.Clamp( t / warn, 0f, 1f );
			fill.Scale = new Vector3( MathF.Max( 0.02f, k ), 1f, MathF.Max( 0.02f, k ) );
			ringPaint.AlbedoColor = ringPaint.AlbedoColor with { A = 0.5f + 0.5f * MathF.Abs( MathF.Sin( t * (6f + k * 14f) ) ) };
			if ( t >= warn ) Strike();
			return;
		}
		var fade = MathX.Clamp( 1f - (t - warn) / 0.5f, 0f, 1f );
		fillPaint.AlbedoColor = fillPaint.AlbedoColor with { A = 0.6f * fade };
		ringPaint.AlbedoColor = ringPaint.AlbedoColor with { A = fade };
		if ( fade <= 0f ) QueueFree();
	}

	void Strike()
	{
		struck = true;
		Poseidon.Bolts++;
		var at = GlobalPosition;
		var scene = GetTree().CurrentScene;
		RayBolt.Arc( scene, at + Vector3.Up * 40f + Rng.InSphere( 3f ), at, 0.22f, 9f, true );
		RayBolt.Arc( scene, at + Vector3.Up * 40f, at, 0.16f, 4f, false );
		SeaStir.Blast( at, 0.6f );
		Sfx.Play( "eel_thunder", at, 1f, Rng.Float( 0.8f, 1f ) );
		if ( damage <= 0f ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var d = (c.GlobalPosition - at).Flat().Length();
			if ( d > radius || MathF.Abs( c.GlobalPosition.Y - at.Y ) > 4f ) continue;
			Poseidon.BoltHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = IsInstanceValid( owner ) ? owner : null, Position = c.GlobalPosition + Vector3.Up, Origin = at + Vector3.Up * 10f } );
			p.Juice?.Shake( 0.6f );
		}
	}
}

/// <summary>
/// Poseidon's riptide: a current that drags every player one way across the arena for a while, shown as streaks of
/// light and bubbles rushing past the local player. A joiner's copy (accel 0) only shows; the host pushes everyone.
/// </summary>
public partial class Riptide : Node3D
{
	Vector3 heading;
	float life, accel;
	TimeSince age;
	readonly List<MeshInstance3D> streaks = new();
	static StandardMaterial3D streakPaint;
	const int StreakCount = 40;
	const float Spread = 18f, StreakSpeed = 16f;

	public Vector3 Heading => heading;
	public bool Live => IsInstanceValid( this ) && (float)age < life;

	public static Riptide Start( Node3D owner, Vector3 heading, float life, float accel )
	{
		var scene = owner?.GetTree()?.CurrentScene;
		if ( scene is null ) return null;
		var r = new Riptide { Name = "Riptide", heading = heading.Flat().SafeNormal(), life = life, accel = accel, TopLevel = true };
		scene.AddChild( r );
		return r;
	}

	public void Finish() { if ( IsInstanceValid( this ) ) life = MathF.Min( life, (float)age ); }

	public override void _Ready()
	{
		age = 0f;
		streakPaint ??= new StandardMaterial3D
		{
			AlbedoColor = new Color( 0.6f, 1f, 0.95f, 0.35f ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
		};
		streakPaint.SetMeta( "no_caustics", true );
		var mesh = new BoxMesh { Size = new Vector3( 0.05f, 0.05f, 3f ) };
		var centre = PlayerSurvivor.Local?.WorldPosition ?? Vector3.Zero;
		for ( var i = 0; i < StreakCount; i++ )
		{
			var s = new MeshInstance3D { Mesh = mesh, MaterialOverride = streakPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
			AddChild( s );
			s.GlobalTransform = new Transform3D( Shapes.LookAt( heading, Vector3.Up ), centre + new Vector3( Rng.Float( -Spread, Spread ), Rng.Float( 0.2f, 5f ), Rng.Float( -Spread, Spread ) ) );
			streaks.Add( s );
		}
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		var t = (float)age;
		var ramp = MathX.Clamp( t / 0.6f, 0f, 1f ) * MathX.Clamp( (life - t) / 0.6f, 0f, 1f );
		if ( t >= life + 0.1f ) { QueueFree(); return; }
		// The streaks rush along the current round the local player, wrapping round as they pass.
		var centre = PlayerSurvivor.Local?.WorldPosition ?? Vector3.Zero;
		foreach ( var s in streaks )
		{
			s.Visible = ramp > 0.05f;
			var p = s.GlobalPosition + heading * StreakSpeed * dt;
			var off = (p - centre).Flat();
			if ( off.Dot( heading ) > Spread ) p -= heading * Spread * 2f;
			else if ( off.Dot( heading ) < -Spread ) p += heading * Spread * 2f;
			var side = Vector3.Up.Cross( heading );
			if ( MathF.Abs( off.Dot( side ) ) > Spread ) p -= side * MathF.Sign( off.Dot( side ) ) * Spread * 2f;
			s.GlobalPosition = p;
		}
		if ( Rng.Float() < ramp * 0.8f )
		{
			var b = centre + new Vector3( Rng.Float( -8f, 8f ), Rng.Float( 0f, 3f ), Rng.Float( -8f, 8f ) );
			WaterBubble.Create( b, Rng.Float( 0.2f, 0.5f ), 0f, Rng.Float( 0.4f, 0.8f ) );
		}
		if ( accel <= 0f || DevFlags.FreezeEnemies ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
			NetPlayer.Push( c, heading * accel * ramp * dt );
		}
	}
}
