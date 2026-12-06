using Godot;

/// <summary>
/// The bag jelly (issue #62): a plastic bag drifting like a jellyfish, pulsing toward the nearest player's head, a wave
/// mob on the shore and the wreck (stages 1 and 2), one alive at a time. On contact it wraps the robot's head and fills
/// with gas: the robot floats up, helpless, until the bag is popped by its own melee strike, by its shots, or by a
/// teammate's shot (players' weapons never hurt players). While wrapped the view gets a light crinkled-plastic edge
/// (<see cref="BagCrinkle"/>), the middle clear. Online the host runs it; the wrap, the float and the pop reach joiners
/// through the snapshot (who is wrapped goes by peer id). Looks in BagJellyLook.cs. Metres, facing -Z.
/// </summary>
public partial class BagJelly : Creature
{
	public override bool OwnGore => true;
	public override bool CanScare => false;
	public static readonly List<BagJelly> All = new();

	/// <summary> Swim speed (playtest: x2, it hardly ever reached anyone at 1.5). </summary>
	public float Speed = 3f;
	/// <summary> This close to a head it darts at it (`DartScale` x its speed) instead of drifting. </summary>
	public const float DartRange = 3f, DartScale = 2.2f;
	/// <summary> From the bag's middle to a head: this close and it wraps it. </summary>
	public const float WrapRange = 0.8f;
	/// <summary> How fast a wrapped robot floats up (m/s) and how far it goes (less under a roof). </summary>
	public const float RiseSpeed = 0.9f, FloatHeight = 5f;
	/// <summary> The gas runs out after this long and it bursts by itself (nobody is held for ever). </summary>
	public const float HoldMax = 20f;
	/// <summary> How big it swells full of gas, and how long that takes. </summary>
	public const float Inflate = 1.6f, FillTime = 0.7f;
	/// <summary> The bag's radius at rest (m). </summary>
	public const float Radius = 0.38f;
	/// <summary> After a player gets away it waits this long before it tries again. </summary>
	public const float WrapCooldown = 1.5f;
	/// <summary> A pulse of its bell every this many seconds (the push toward its prey). </summary>
	const float PulseEvery = 1.15f;

	/// <summary> Tests: heads wrapped, and pops (by the wrapped player's melee, by a shot, by the gas running out). </summary>
	public static int Wraps, Pops, MeleePops, ShotPops;

	enum Act { Drift, Wrap }
	Act act = Act.Drift;
	TimeSince sinceAct = 99f, sinceWrap = 99f, sinceFloor = 99f, sinceHit = 99f;
	Vector3 velocity;
	float phase, rayFloor = float.MinValue;
	PlayerSurvivor held;
	/// <summary> The wrapped player's peer (online; 0 offline), how high it has floated them, from where, and the head's offset off their feet. </summary>
	long heldPeer;
	float rise;
	Vector3 heldFrom, headOffset;
	bool popped;

	public static BagJelly Spawn( Node parent, Vector3 position, float maxHealth ) =>
		Place( new BagJelly { Name = "Bag Jelly" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	public override bool Pullable => act != Act.Wrap && base.Pullable;
	public bool Wrapping => act == Act.Wrap;
	public PlayerSurvivor Held => act == Act.Wrap ? held : null;
	public float Rise => rise;
	public Vector3 Centre => body is not null && IsInstanceValid( body ) ? body.GlobalPosition : GlobalPosition;
	/// <summary> How full of gas it is, 0 to 1 (0 while it drifts). </summary>
	public float Fill => act == Act.Wrap ? MathX.Clamp( (float)sinceAct / FillTime, 0f, 1f ) : 0f;

	/// <summary> This machine's player is the one wrapped (a joiner's copy goes by the host's peer id). </summary>
	public bool WrapsLocal => act == Act.Wrap && (Puppet
		? heldPeer != 0 && heldPeer == Net.Me && PlayerSurvivor.Local is { IsAlive: true }
		: held is not null && held.Controller is { IsRemote: false });

	/// <summary> The bag wrapping this machine's player, if any (the screen edge and the HUD cue). </summary>
	public static BagJelly WrappingLocal
	{
		get
		{
			foreach ( var b in All ) if ( !b.IsDead && b.WrapsLocal ) return b;
			return null;
		}
	}

	protected override void Setup()
	{
		BeginSetup( 45f );
		phase = Rng.Float( 0f, MathF.Tau );
		PlayerMelee.Swung += OnSwung;
		Build();
		Pose( 0f );
	}

	protected override void Cleanup()
	{
		PlayerMelee.Swung -= OnSwung;
		Release();
	}

	public override void _Process( double delta )
	{
		if ( health is null || body is null ) return;
		var dt = MathF.Min( (float)delta, 0.1f );
		if ( !IsDead && !Puppet )
		{
			if ( act == Act.Wrap ) HoldStep( dt );   // even stunned or bubbled it keeps its grip
			else if ( !Frozen ) Think( dt );
		}
		if ( !IsDead ) Pose( dt );
	}

	// ---- Brain ----

	void Think( float dt )
	{
		var prey = Prey();
		var wish = Vector3.Zero;
		if ( prey?.Controller is { } c )
		{
			var head = PlayerRig.HeadOf( c );
			var to = head - GlobalPosition;
			var dist = to.Length();
			// A jellyfish's push: a pulse of the bell now and then, gliding between.
			var pulse = MathF.Max( 0f, MathF.Sin( ((float)Clock.Now + phase) * MathF.Tau / PulseEvery ) );
			var way = ChaseMap.Waypoint( GlobalPosition, head ) is { } via ? (via - GlobalPosition).SafeNormal() : to.SafeNormal();
			wish = way * Speed * (0.45f + 1.1f * pulse) * HuntBoost( prey );
			// Close in: a dart straight at the head (playtest: attacks quicker).
			if ( dist < DartRange && sinceWrap > WrapCooldown ) wish = to.SafeNormal() * Speed * DartScale;
			if ( dist < WrapRange && sinceWrap > WrapCooldown && !c.Scripted ) { Wrap( prey ); return; }
		}
		Move( wish, dt );
	}

	/// <summary> The nearest player it can still get: alive, not down, not held by something else. </summary>
	PlayerSurvivor Prey()
	{
		PlayerSurvivor best = null;
		var bestD = float.MaxValue;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Downed || p.Controller is not { } c || c.Scripted ) continue;
			var d = p.RealPosition.DistanceSquaredTo( GlobalPosition );
			if ( d < bestD ) { bestD = d; best = p; }
		}
		return best;
	}

	/// <summary> Drifts toward where it wants to be, off the walls, the floor and the other bags. </summary>
	void Move( Vector3 wish, float dt )
	{
		velocity = velocity.Lerp( wish, 1f - MathF.Exp( -2f * dt ) );
		var p = GlobalPosition;
		foreach ( var other in All )
		{
			if ( other == this || other.IsDead ) continue;
			var away = p - other.GlobalPosition;
			var d = away.Length();
			if ( d < Radius * 3f && d > 0.01f ) velocity += away / d * (Radius * 3f - d) * 3f * dt;
		}
		if ( velocity.LengthSquared() > 0.01f )
		{
			var hit = Trace.Sphere( this, Radius * 0.9f, p, p + velocity.SafeNormal() * (Radius + 0.4f), Layers.World );
			if ( hit.Hit ) velocity = velocity.Slide( hit.Normal );
		}
		var next = p + velocity * dt;
		if ( sinceFloor > 0.15f ) { sinceFloor = 0f; rayFloor = Sculpt.FloorBelow( this, next + Vector3.Up * 0.3f, 12f ); }
		var ground = Sculpt.GroundAt( next );
		var floor = MathF.Max( ground == float.MinValue ? rayFloor : ground, rayFloor );
		var low = floor + Radius + 0.5f;
		if ( next.Y < low ) { next.Y = MathX.Lerp( next.Y, low, 1f - MathF.Exp( -6f * dt ) ); velocity.Y = MathF.Max( velocity.Y, 0f ); }
		GlobalPosition = Sculpt.InBounds( next );
	}

	void Wrap( PlayerSurvivor p )
	{
		if ( p.Controller is not { } c ) return;
		Wraps++;
		held = p;
		heldPeer = c.IsRemote ? c.PeerId : Net.Me;
		heldFrom = c.GlobalPosition;
		headOffset = PlayerRig.HeadOf( c ) - c.GlobalPosition;
		headOffset = new Vector3( 0f, MathX.Clamp( headOffset.Y, 1.2f, 2.1f ), 0f );
		rise = 0f;
		c.Scripted = true;
		c.Velocity = Vector3.Zero;
		velocity = Vector3.Zero;
		p.Juice?.Shake( 0.4f );
		Sfx.Play( "bag_wrap", heldFrom + headOffset, 1f, Rng.Float( 0.92f, 1.06f ) );
		Begin( Act.Wrap );
	}

	/// <summary> Host: the wrapped robot floats up, the bag on its head, until it pops (or they go down). </summary>
	void HoldStep( float dt )
	{
		if ( held is null || !IsInstanceValid( held ) || !held.IsAlive || held.Downed || held.Controller is not { } c || !IsInstanceValid( c ) )
		{
			LetGo();
			return;
		}
		if ( sinceAct > HoldMax ) { Pop( null, false ); return; }
		// Up as the gas fills it, slowing near the top or under a roof.
		var top = FloatHeight;
		var headNow = heldFrom + headOffset + Vector3.Up * rise;
		var roof = Trace.Ray( this, headNow, headNow + Vector3.Up * (Radius * Inflate + 0.6f), Layers.World );
		if ( roof.Hit ) top = rise;
		var speed = RiseSpeed * Fill * MathX.Clamp( (top - rise) / 1.2f, 0f, 1f );
		rise = MathF.Min( top, rise + speed * dt );
		var sway = new Vector3( MathF.Sin( (float)sinceAct * 1.3f + phase ), 0f, MathF.Cos( (float)sinceAct * 1.1f + phase ) ) * 0.12f * Fill;
		c.Scripted = true;
		c.Velocity = Vector3.Zero;
		c.GlobalPosition = heldFrom + Vector3.Up * rise + sway;
		GlobalPosition = c.GlobalPosition + headOffset;
		GlobalBasis = new Basis( Vector3.Up, MathX.Rad( c.EyeAngles.Yaw ) );
	}

	/// <summary> The player got away some other way (went down, left): it lets go and drifts on. </summary>
	void LetGo()
	{
		Release();
		Begin( Act.Drift );
	}

	void Release()
	{
		if ( held?.Controller is { } c && IsInstanceValid( c ) ) c.Scripted = false;
		held = null;
		heldPeer = 0;
		sinceWrap = 0f;
	}

	void Begin( Act next )
	{
		act = next;
		sinceAct = 0f;
		if ( next == Act.Drift ) rise = 0f;
	}

	// ---- Popping it ----

	void OnSwung( PlayerController striker )
	{
		if ( Puppet || IsDead || act != Act.Wrap || held?.Controller != striker ) return;
		MeleePops++;
		Pop( held, true );
	}

	/// <summary> It bursts (by dying, so a joiner's copy bursts with it): the robot drops free. </summary>
	void Pop( PlayerSurvivor by, bool score )
	{
		if ( IsDead ) return;
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = health.Current + 1f, Position = Centre, Origin = Centre, Attacker = by } );
		if ( !IsDead ) health.Kill();
		if ( wasAlive && by is not null && score ) by.RewardHit( true, false, true );
	}

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;
		if ( IsDead ) return;
		NoteShot( direction, position, origin );
		sinceHit = 0f;
		// Full of gas round someone's head, any shot pops it (a teammate's rescue).
		if ( act == Act.Wrap )
		{
			ShotPops++;
			Pop( shooter, scoreHit );
			return;
		}
		var wasAlive = !IsDead;
		if ( !Lethal( damage ) ) gore?.GooBurst( position, -direction, GooColour, 3, 140f, 0.4f );
		health.OnDamage( new DamageInfo { Damage = damage, Position = position, Origin = origin, Attacker = shooter } );
		if ( wasAlive && shooter is not null ) shooter.RewardHit( wasAlive && IsDead, false, scoreHit );
	}

	protected override void OnDied()
	{
		var wasHolding = held?.Controller;
		Release();
		// Dropped from the float: a little push down so they fall straight away.
		if ( wasHolding is not null && IsInstanceValid( wasHolding ) && !Puppet ) wasHolding.Velocity = Vector3.Down * 0.5f;
		RaiseKilled();
		PopFx();
		QueueFree();
	}

	void PopFx()
	{
		if ( popped ) return;
		popped = true;
		Pops++;
		var at = Centre;
		Sfx.Play( "bag_pop", at, 1f, Rng.Float( 0.92f, 1.08f ) );
		GoreBurst( at, 0.45f, GooColour );
		if ( GetTree()?.CurrentScene is Node3D scene ) BagScrap.Burst( scene, at, Radius * MathF.Max( 1f, swell ), 9 );
	}

	// ---- Online ----

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act );
		s.Add( (float)sinceAct );
		NetCreatures.WritePeer( s, act == Act.Wrap ? heldPeer : 0 );
		s.Add( rise );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 5 ) return;
		var next = (Act)(int)s[0];
		var changed = next != act;
		if ( changed )
		{
			Begin( next );
			if ( next == Act.Wrap ) Sfx.Play( "bag_wrap", GlobalPosition, 1f, 1f );
		}
		NetTimer( ref sinceAct, s[1], changed );
		heldPeer = NetCreatures.ReadPeer( s, 2 );
		rise = s[4];
	}

	// ---- Tests ----

	/// <summary> Tests: wrap this player now (host). </summary>
	public void ForceWrap( PlayerSurvivor p ) { if ( !Puppet && act == Act.Drift ) Wrap( p ); }
}
