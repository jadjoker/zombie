using Godot;

/// <summary>
/// The Olympian Turtle (user's design, Atlantis only, two at most): a sea turtle athlete standing on its hind flippers in
/// a laurel wreath and a gold medal, an Olympic torch in one flipper. Built in code (`OlympianTurtleLook.cs`).
/// - Discus Throw: it spins and throws its own shell straight out past the player (up to `DiscusRange`) and back on a curve,
///   `DiscusDamage` and a shove to each player it passes. While the shell is off it takes `ShellOffMultiplier`.
/// - Torch Run: it sprints through the player with the torch out, leaving a trail of Greek fire (`FlameBurn` a second);
///   running into a player is `TorchDamage` and a shove.
/// - Shot Put: a ring marks where the ball will land (it locks `LockBefore`), then the ball is lobbed and lands in a
///   shockwave (`ShotPutDamage` and a throw) inside `ShotPutRadius`.
/// - A flipper slap close up.
/// Parts: the head (0, weak), the shell (1, armour), the plastron (2) and the torch (3).
/// </summary>
public partial class OlympianTurtle : Creature
{
	public static readonly List<OlympianTurtle> All = new();
	public override string Voice => "turtle_grunt";
	public override bool WeakSpot( int index ) => index == 0;
	public override bool Pullable => false;

	public float WalkSpeed = 3.2f, KeepMin = 6f, KeepMax = 14f;
	public float DiscusWindup = 0.8f, DiscusFlight = 2.2f, DiscusRange = 16f, DiscusCurve = 3.5f, DiscusDamage = 24f, DiscusKnock = 10f, DiscusCooldown = 6f;
	public float TorchWindup = 0.6f, TorchTime = 2.6f, TorchSpeed = 8f, TorchDamage = 18f, TorchKnock = 9f, FlameBurn = 12f, FlameLife = 4f, FlameRadius = 1.1f, TorchCooldown = 8f;
	public float ShotPutWindup = 1.1f, LockBefore = 0.35f, ShotPutFlight = 1.1f, ShotPutRadius = 3.5f, ShotPutDamage = 28f, ShotPutKnock = 9f, ShotPutCooldown = 5f, ShotPutRange = 22f;
	public float SlapRange = 2.3f, SlapDamage = 15f, SlapCooldown = 1.6f;
	public float HeadMultiplier = 1.75f, ShellScale = 0.35f, ShellOffMultiplier = 1.5f;

	/// <summary> Tests: what it has done. </summary>
	public static int Discuses, DiscusHits, Catches, TorchRuns, TorchHits, Burns, ShotPuts, ShotPutHits, Slaps;

	public enum Act { Walk, Discus, Torch, ShotPut, Slap }
	Act act = Act.Walk;
	TimeSince sinceAct, sinceDiscus, sinceTorch, sinceShotPut, sinceSlap = 99f;
	Vector3 aim, throwDir = Vector3.Forward, putTarget, putFrom, torchDir = Vector3.Forward, lastFlame;
	bool struck, landed;
	float discusReach = 12f;
	readonly List<PlayerSurvivor> hitOut = new(), hitBack = new();
	NavAgent agent;

	public Act Doing => act;
	/// <summary> The shell is away (thrown), so it takes `ShellOffMultiplier`. </summary>
	public bool ShellOff => act == Act.Discus && sinceAct >= DiscusWindup && sinceAct < DiscusWindup + DiscusFlight;
	public Vector3 ShotPutTarget => putTarget;
	public Vector3 ThrowDirection => throwDir;

	public static OlympianTurtle Spawn( Node parent, Vector3 position, float maxHealth ) =>
		Place( new OlympianTurtle { Name = "Olympian Turtle" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Setup()
	{
		BeginSetup( 1000f );
		agent = new NavAgent( this ) { Acceleration = 12f, MaxSpeed = WalkSpeed };
		var down = Trace.Ray( this, GlobalPosition + Vector3.Up * 1f, GlobalPosition + Vector3.Down * 60f, Layers.World );
		if ( down.Hit ) GlobalPosition = down.HitPosition;
		agent.Snap();
		sinceDiscus = Rng.Float( 0f, DiscusCooldown * 0.6f );
		sinceTorch = Rng.Float( 0f, TorchCooldown * 0.4f );
		sinceShotPut = Rng.Float( 0f, ShotPutCooldown * 0.6f );
		Build();
	}

	public override void _Process( double delta )
	{
		if ( health is null || body is null ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		Pose( (float)Clock.Now, dt );
		if ( IsDead ) return;
		if ( Puppet ) { PuppetMoves(); return; }
		if ( Frozen ) return;
		Think( dt );
	}

	Vector3 Ahead => -GlobalBasis.Z.Flat().SafeNormal();

	// ---- The brain ----

	void Think( float dt )
	{
		var a = (float)sinceAct;
		var prey = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		if ( prey is null ) { agent.Stop(); agent.Update( dt ); return; }
		var to = (prey.RealPosition - GlobalPosition).Flat();
		var d = to.Length();
		var chest = prey.RealPosition + Vector3.Up * 1.1f;
		switch ( act )
		{
			case Act.Walk:
				agent.MaxSpeed = WalkSpeed;
				aim = chest;
				Face( agent.Velocity.Flat().Length() > 0.5f ? agent.Velocity : to, 4f, dt );
				if ( d < SlapRange && sinceSlap > SlapCooldown ) { Begin( Act.Slap ); break; }
				if ( d < DiscusRange * 0.9f && d > 4f && sinceDiscus > DiscusCooldown ) { Begin( Act.Discus ); break; }
				if ( d < ShotPutRange && d > 5f && sinceShotPut > ShotPutCooldown ) { Begin( Act.ShotPut ); break; }
				if ( d < 14f && d > 4f && sinceTorch > TorchCooldown ) { Begin( Act.Torch ); break; }
				agent.MoveTo( d > KeepMax ? Approach( prey ) : d < KeepMin ? Nav.Closest( this, GlobalPosition - to.SafeNormal() * 3f ) : GlobalPosition + to.SafeNormal().Cross( Vector3.Up ) * 3f );
				break;
			case Act.Discus:
				agent.Stop();
				if ( a < DiscusWindup ) { throwDir = to.SafeNormal(); aim = chest; discusReach = MathX.Clamp( d + 3f, 8f, DiscusRange ); }
				Face( throwDir, 6f, dt );
				DiscusStep();
				if ( a >= DiscusWindup + DiscusFlight ) { Catches++; Begin( Act.Walk ); }
				break;
			case Act.Torch:
				if ( a < TorchWindup ) { agent.Stop(); torchDir = to.SafeNormal(); Face( torchDir, 8f, dt ); break; }
				// Sprints through: steers a little toward the player, keeps going past them.
				if ( to.SafeNormal().Dot( torchDir ) > 0.3f ) torchDir = torchDir.Lerp( to.SafeNormal(), MathX.Clamp( dt * 1.5f, 0f, 1f ) ).SafeNormal();
				agent.MaxSpeed = TorchSpeed;
				agent.MoveTo( Nav.Closest( this, GlobalPosition + torchDir * 5f ) );
				Face( torchDir, 8f, dt );
				TorchContact();
				if ( a >= TorchWindup + TorchTime ) Begin( Act.Walk );
				break;
			case Act.ShotPut:
				agent.Stop();
				if ( a < ShotPutWindup - LockBefore ) { putTarget = Nav.Closest( this, prey.RealPosition ); aim = chest; }
				Face( (putTarget - GlobalPosition).Flat(), 6f, dt );
				if ( !landed && a >= ShotPutWindup + ShotPutFlight ) Land();
				if ( a >= ShotPutWindup + ShotPutFlight + 0.4f ) Begin( Act.Walk );
				break;
			case Act.Slap:
				agent.Stop();
				Face( to, 8f, dt );
				if ( !struck && a >= 0.3f ) Slap();
				if ( a >= 0.8f ) Begin( Act.Walk );
				break;
		}
		agent.Update( dt );
	}

	// ---- The discus ----

	/// <summary> Where the thrown shell is, a time into its flight: out along the throw on a curve, and back to the flipper. </summary>
	public Vector3 DiscusAt( float t )
	{
		var u = MathX.Clamp( t / DiscusFlight, 0f, 1f );
		var hand = HandAt;
		var side = throwDir.Cross( Vector3.Up ).SafeNormal();
		var outward = MathF.Sin( MathF.PI * u );
		// Straight out along the throw (through whoever it was aimed at), curving wide on the way back.
		var swing = u > 0.5f ? -MathF.Sin( MathF.Tau * u ) : 0f;
		return hand + throwDir * discusReach * outward + side * DiscusCurve * swing + Vector3.Up * (0.2f * outward);
	}

	Vector3 HandAt => GlobalPosition + Vector3.Up * 1.2f + Ahead * 0.5f;

	void DiscusStep()
	{
		var a = (float)sinceAct;
		if ( a < DiscusWindup || Puppet ) return;
		var t = a - DiscusWindup;
		var at = DiscusAt( t );
		var back = t > DiscusFlight * 0.5f;
		var hit = back ? hitBack : hitOut;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || hit.Contains( p ) ) continue;
			var chest = p.RealPosition + Vector3.Up * 1f;
			if ( chest.DistanceTo( at ) > 1.3f ) continue;
			hit.Add( p );
			DiscusHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = DiscusDamage, Attacker = this, Position = chest, Origin = at } );
			var push = (p.RealPosition - at).Flat().SafeNormal();
			NetPlayer.Push( c, push * DiscusKnock + Vector3.Up * 4f );
			p.Juice?.Shake( 0.5f );
			Sfx.Play( "mantis_block", chest, 0.8f, 0.8f );
		}
	}

	// ---- The torch run ----

	void TorchContact()
	{
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || hitOut.Contains( p ) ) continue;
			var off = (p.RealPosition - GlobalPosition).Flat();
			if ( off.Length() > 1.5f || MathF.Abs( p.RealPosition.Y - GlobalPosition.Y ) > 2f ) continue;
			hitOut.Add( p );
			TorchHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = TorchDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = GlobalPosition } );
			p.Afflictions?.Cursed( PlayerAfflictions.Curse.Burn );
			var side = off - torchDir * off.Dot( torchDir );
			NetPlayer.Push( c, (torchDir + side.SafeNormal() * 0.8f).SafeNormal() * TorchKnock + Vector3.Up * 5f );
			p.Juice?.Shake( 0.6f );
		}
	}

	/// <summary> While running, a flame is dropped every so often behind it (every machine; only the host's burn). </summary>
	void DropFlames()
	{
		if ( act != Act.Torch || sinceAct < TorchWindup ) return;
		if ( GlobalPosition.DistanceTo( lastFlame ) < 0.9f ) return;
		lastFlame = GlobalPosition;
		GreekFire.Light( GetTree().CurrentScene, GlobalPosition, FlameLife, FlameRadius, Puppet ? 0f : FlameBurn, this );
	}

	// ---- The shot put ----

	/// <summary> Where the ball is, a time into its flight: a lob from the flipper to the locked spot. </summary>
	public Vector3 BallAt( float t )
	{
		var u = MathX.Clamp( t / ShotPutFlight, 0f, 1f );
		var p = putFrom.Lerp( putTarget, u );
		p.Y += MathF.Sin( MathF.PI * u ) * (4f + putFrom.DistanceTo( putTarget ) * 0.2f);
		return p;
	}

	void Land()
	{
		landed = true;
		Sfx.Play( "shotput_land", putTarget, 1f );
		for ( var i = 0; i < 12; i++ ) GpuFx.SandPuff( putTarget + Rng.InSphere( 1f ).Flat(), Rng.InSphere( 3f ).Flat() + Vector3.Up * 2f, new Color( 0.85f, 0.8f, 0.65f ), Rng.Float( 3f, 5f ), Rng.Float( 0.5f, 1.1f ) );
		ShockRing.Send( GetTree().CurrentScene, putTarget, 14f, ShotPutRadius + 1f, 0f, 0f, this, true );
		if ( Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			var off = (p.RealPosition - putTarget).Flat();
			if ( p.RealPosition.DistanceTo( putTarget ) < 14f ) p.Juice?.Shake( 0.4f );
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			if ( off.Length() > ShotPutRadius || p.RealPosition.Y - putTarget.Y > 2.5f ) continue;
			ShotPutHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = ShotPutDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = putTarget } );
			NetPlayer.Push( c, off.SafeNormal() * ShotPutKnock + Vector3.Up * 7f );
		}
	}

	// ---- The slap ----

	void Slap()
	{
		struck = true;
		slapKick = 1f;
		Sfx.Play( "turtle_grunt", GlobalPosition + Vector3.Up, 0.8f, 1.2f );
		if ( Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var off = (p.RealPosition - GlobalPosition).Flat();
			if ( off.Length() > SlapRange + 0.4f || (off.Length() > 0.5f && off.SafeNormal().Dot( Ahead ) < 0.3f) ) continue;
			Slaps++;
			p.Health?.OnDamage( new DamageInfo { Damage = SlapDamage, Attacker = this, Position = p.RealPosition + Vector3.Up * 1.1f, Origin = GlobalPosition } );
			NetPlayer.Push( c, off.SafeNormal() * 5f + Vector3.Up * 2f );
			p.Juice?.Shake( 0.35f );
		}
	}

	void Begin( Act next )
	{
		act = next;
		sinceAct = 0f;
		struck = false;
		landed = false;
		hitOut.Clear();
		hitBack.Clear();
		switch ( next )
		{
			case Act.Discus: Discuses++; sinceDiscus = 0f; Sfx.Play( "turtle_grunt", GlobalPosition + Vector3.Up, 1f ); break;
			case Act.Torch: TorchRuns++; sinceTorch = 0f; lastFlame = GlobalPosition; Sfx.Play( "torch_roar", GlobalPosition + Vector3.Up, 1f ); break;
			case Act.ShotPut: ShotPuts++; sinceShotPut = 0f; putFrom = HandAt + Vector3.Up * 0.5f; Sfx.Play( "turtle_grunt", GlobalPosition + Vector3.Up, 1f, 0.85f ); break;
			case Act.Slap: sinceSlap = 0f; break;
		}
	}

	/// <summary> Tests and the dev menu: start a move now. </summary>
	public void Force( Act next )
	{
		if ( PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } p )
		{
			aim = p.RealPosition + Vector3.Up * 1.1f;
			var to = (p.RealPosition - GlobalPosition).Flat();
			if ( !to.IsNearlyZero() ) { throwDir = to.SafeNormal(); torchDir = throwDir; }
			discusReach = MathX.Clamp( to.Length() + 3f, 8f, DiscusRange );
			putTarget = Nav.Closest( this, p.RealPosition );
		}
		Begin( next );
	}

	// ---- Online ----

	void PuppetMoves()
	{
		var a = (float)sinceAct;
		if ( act == Act.Slap && !struck && a >= 0.3f ) Slap();
		if ( act == Act.ShotPut && !landed && a >= ShotPutWindup + ShotPutFlight ) Land();
	}

	protected override void PuppetMoved( Vector3 velocity ) => puppetSpeed = velocity.Flat().Length();
	float puppetSpeed;

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( aim.X ); s.Add( aim.Y ); s.Add( aim.Z );
		s.Add( throwDir.X ); s.Add( throwDir.Z ); s.Add( putTarget.X ); s.Add( putTarget.Y ); s.Add( putTarget.Z ); s.Add( discusReach );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 11 ) return;
		var next = (Act)(int)s[0];
		aim = new Vector3( s[2], s[3], s[4] );
		throwDir = new Vector3( s[5], 0f, s[6] ).SafeNormal();
		putTarget = new Vector3( s[7], s[8], s[9] );
		discusReach = s[10];
		var changed = next != act;
		if ( changed ) Begin( next );
		NetTimer( ref sinceAct, s[1], changed );
	}

	// ---- Hits and death ----

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;
		if ( IsDead ) return;
		NoteShot( direction, position, origin );
		var scale = index switch { 0 => HeadMultiplier, 1 => ShellOff ? 1f : ShellScale, _ => 1f };
		if ( ShellOff ) scale *= ShellOffMultiplier;
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = damage * scale, Position = position, Origin = origin, Attacker = shooter } );
		if ( index == 1 && !ShellOff && shellSound > 0.1f ) { shellSound = 0f; Sfx.Play( "mantis_block", position, 0.45f, Rng.Float( 0.8f, 1f ) ); }
		if ( gibs++ % 2 == 0 ) GibKit.Chips( Gibs, position, -direction, direction, 0.07f, 1, 0.5f );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, index == 0, scoreHit );
	}
	int gibs;
	TimeSince shellSound;

	protected override void OnDied()
	{
		RaiseKilled();
		Sfx.Play( "turtle_grunt", GlobalPosition + Vector3.Up, 1f, 0.6f );
		ThrowShell();
		GibKit.Burst( Gibs, GlobalPosition + Vector3.Up, lastShotDirection, 0.3f, 12, 0.5f );
		QueueFree();
	}
}

/// <summary> A patch of Greek fire the Olympian Turtle's torch leaves: burns players standing in it, then dies down. </summary>
public partial class GreekFire : Node3D
{
	float life, left, radius, burn, tick;
	Node3D owner;
	readonly List<MeshInstance3D> flames = new();
	OmniLight3D light;

	public static void Light( Node parent, Vector3 at, float life, float radius, float burn, Node3D owner )
	{
		var f = new GreekFire { Name = "Greek Fire", life = life, left = life, radius = radius, burn = burn, owner = owner };
		parent.AddChild( f );
		var floor = Sculpt.FloorBelow( f, at + Vector3.Up * 1f, 4f );
		f.GlobalPosition = new Vector3( at.X, floor + 0.05f, at.Z );
		var hot = Sculpt.Glow( new Color( 1f, 0.55f, 0.1f ), 4f );
		var core = Sculpt.Glow( new Color( 0.3f, 0.9f, 1f ), 3f );   // Greek fire burns blue at the heart, underwater too
		for ( var i = 0; i < 4; i++ )
		{
			var off = Rng.InSphere( radius * 0.5f ).Flat();
			f.flames.Add( SmoothKit.Ball( f, off + Vector3.Up * 0.2f, new Vector3( 0.18f, 0.35f, 0.18f ), i == 0 ? core : hot, null, "Flame" ) );
		}
		f.light = new OmniLight3D { LightColor = new Color( 1f, 0.6f, 0.2f ), LightEnergy = 1.2f, OmniRange = 3f, ShadowEnabled = false, Position = Vector3.Up * 0.5f };
		f.AddChild( f.light );
		foreach ( var m in f.flames ) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		left -= dt;
		if ( left <= 0f ) { QueueFree(); return; }
		var t = (float)Clock.Now;
		var fade = MathF.Min( 1f, left / 0.8f );
		for ( var i = 0; i < flames.Count; i++ )
		{
			var flick = 1f + 0.3f * MathF.Sin( t * 13f + i * 2f );
			flames[i].Scale = new Vector3( fade, fade * flick, fade );
		}
		light.LightEnergy = 1.2f * fade;
		if ( burn <= 0f ) return;
		tick += dt;
		if ( tick < 0.25f ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive ) continue;
			if ( (p.RealPosition - GlobalPosition).Flat().Length() > radius || MathF.Abs( p.RealPosition.Y - GlobalPosition.Y ) > 1.5f ) continue;
			OlympianTurtle.Burns++;
			p.Health?.OnDamage( new DamageInfo { Damage = burn * tick, Attacker = IsInstanceValid( owner ) ? owner : null, Position = p.RealPosition + Vector3.Up * 0.3f, Origin = GlobalPosition } );
		}
		tick = 0f;
	}
}
