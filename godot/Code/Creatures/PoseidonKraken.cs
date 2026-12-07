using Godot;

/// <summary>
/// Poseidon's fifth phase 3 move, Kraken's Call (user's ask 12/7): he drives the trident down and green cracks open in the
/// floor under one or two players; a moment later a great tentacle bursts up out of each. One that catches a player lifts
/// and squeezes them (they can still shoot) while Poseidon throws tridents at them; mash jump, or shoot its glowing sucker
/// (a teammate, or the player themself), to break free. One that catches no one stays up a while and lashes at anyone near.
/// </summary>
public partial class Poseidon
{
	public const float KrakenSlamAt = 0.6f, KrakenEnd = 1.1f;
	public float TentacleShare = 0.005f;
	public const int TentacleIndex = 8, TentacleSlots = 2;
	public static int KrakenCalls;
	TimeUntil krakenReady;
	readonly PoseidonTentacle[] tentacles = new PoseidonTentacle[TentacleSlots];
	int tentacleIds;

	/// <summary> A player one of his tentacles is holding: his tridents go at them. </summary>
	public PlayerSurvivor HeldVictim
	{
		get
		{
			foreach ( var t in tentacles ) if ( t is not null && IsInstanceValid( t ) && t.Victim is { IsAlive: true } v ) return v;
			return null;
		}
	}

	public PoseidonTentacle TentacleHolding( PlayerSurvivor who )
	{
		foreach ( var t in tentacles ) if ( t is not null && IsInstanceValid( t ) && t.Victim == who ) return t;
		return null;
	}

	void KrakenMove( PlayerSurvivor prey, float dt )
	{
		Hold( prey, dt );
		if ( !stormCast && inMode >= KrakenSlamAt ) { stormCast = true; CallKraken(); }
		if ( inMode >= KrakenEnd ) { SetMode( Mode.Swim ); nextAttack = Rest(); }
	}

	void CallKraken()
	{
		var prey = Target;
		if ( prey is null ) return;
		KrakenCalls++;
		krakenReady = 16f;
		Sfx.Play( "kraken_slam", GlobalPosition, 1.1f, 0.7f );
		foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive ) p.Juice?.Shake( 0.5f );
		// Under the target and under another player; alone, under them and where they are heading.
		var spots = new List<Vector3> { prey.WorldPosition };
		var other = PlayerSurvivor.All.FirstOrDefault( p => p != prey && p.IsAlive && p.Controller is not null );
		var run = prey.Controller?.Velocity.Flat() ?? Vector3.Zero;
		var side = Vector3.Up.Cross( (prey.WorldPosition - GlobalPosition).Flat().SafeNormal() ) * (Rng.Float() < 0.5f ? -5f : 5f);
		spots.Add( other is not null ? other.WorldPosition : prey.WorldPosition + (run.Length() > 2f ? run * 1.1f : side) );
		// Only where it can rise clear (no roof, arch or wall in the way in Atlantis); none if they stand under cover.
		for ( var i = 0; i < TentacleSlots; i++ )
		{
			if ( tentacles[i] is not null && IsInstanceValid( tentacles[i] ) ) tentacles[i].Sink();
			tentacles[i] = null;
			if ( OpenSpot( spots[i], TentacleSky, TentacleClear, 4.5f ) is not { } at )
			{
				if ( AutoTest.Requested ) GD.Print( $"[autotest] poseidon kraken: no open floor near {spots[i]}, no tentacle there" );
				continue;
			}
			if ( i == 1 && tentacles[0] is { } first && first.GlobalPosition.Flat().DistanceTo( at.Flat() ) < 3f ) continue;   // not on top of the first
			tentacles[i] = PoseidonTentacle.Raise( this, i, ++tentacleIds, at, Puppet, TentacleShare * health.MaxHealth );
		}
	}

	void ShootTentacle( int slot, float damage, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( slot < 0 || slot >= TentacleSlots || tentacles[slot] is not { } t || !IsInstanceValid( t ) ) return;
		if ( t.Shot( damage ) ) shooter?.RewardHit( false, true, scoreHit );
	}

	void EndKraken()
	{
		for ( var i = 0; i < TentacleSlots; i++ )
		{
			if ( tentacles[i] is not null && IsInstanceValid( tentacles[i] ) ) tentacles[i].QueueFree();
			tentacles[i] = null;
		}
	}

	// ---- Online ----

	const int KrakenSlot = StormSlot + StormLength, KrakenLength = TentacleSlots * 5;

	void KrakenWrite( List<float> s )
	{
		foreach ( var t in tentacles )
		{
			var live = t is not null && IsInstanceValid( t ) && !t.Sinking;
			s.Add( live ? t.Id : 0f ); s.Add( live ? t.State : 0f );
			var at = live ? t.GlobalPosition : Vector3.Zero;
			s.Add( at.X ); s.Add( at.Y ); s.Add( at.Z );
		}
	}

	void KrakenRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < KrakenSlot + KrakenLength ) return;
		for ( var i = 0; i < TentacleSlots; i++ )
		{
			var r = s.Slice( KrakenSlot + i * 5, 5 );
			var id = (int)r[0];
			var mine = tentacles[i] is not null && IsInstanceValid( tentacles[i] ) ? tentacles[i] : null;
			if ( id == 0 ) { if ( mine is not null && !mine.Sinking ) mine.Sink(); continue; }
			if ( mine is null || mine.Id != id )
			{
				mine?.Sink();
				mine = tentacles[i] = PoseidonTentacle.Raise( this, i, id, new Vector3( r[2], r[3], r[4] ), true, 1f );
			}
			mine.Follow( (int)r[1] );
		}
	}
}

/// <summary> One of Poseidon's tentacles (Kraken's Call). A joiner's copy (harmless) follows the host's state. </summary>
public partial class PoseidonTentacle : Node3D
{
	public float Warn = 1.1f, RiseTime = 0.35f, GrabRadius = 1.9f, SqueezeDamage = 10f, SqueezeEvery = 0.5f, HoldMax = 6f;
	public float Linger = 5f, Reach = 4.5f, SwipeDamage = 18f, SwipeEvery = 1.6f, SwipeWind = 0.45f;
	public int MashesNeeded = 8;
	public static int Raised, Grabs, MashFree, CutFree, Swipes, SwipeHits;
	public static readonly List<PoseidonTentacle> All = new();

	public const int Warning = 1, Up = 2, Holding = 3, Sunk = 4;
	const int Segments = 9;
	const float SegLength = 0.62f;

	Poseidon owner;
	int slot;
	public int Id { get; private set; }
	bool harmless;
	float health;
	TimeSince age, inState, sinceSqueeze, sinceSwipe;
	public int State { get; private set; } = Warning;
	public PlayerSurvivor Victim { get; private set; }
	public int Mashes { get; private set; }
	public bool Sinking => State == Sunk;
	bool swiping, swung;
	Node3D rise, crack;
	readonly List<Node3D> joints = new();
	StandardMaterial3D crackPaint;
	static StandardMaterial3D skinPaint, suckerPaint, glowPaint;

	public int PartIndex => Poseidon.TentacleIndex + slot;

	public static PoseidonTentacle Raise( Poseidon owner, int slot, int id, Vector3 at, bool harmless, float health )
	{
		var scene = owner?.GetTree()?.CurrentScene;
		if ( scene is null ) return null;
		var t = new PoseidonTentacle { Name = "Poseidon Tentacle", owner = owner, slot = slot, Id = id, harmless = harmless, health = health };
		scene.AddChild( t );
		t.GlobalPosition = at;
		Raised++;
		return t;
	}

	public override void _Ready()
	{
		All.Add( this );
		age = 0f; inState = 0f; sinceSqueeze = 0f; sinceSwipe = 0f;
		skinPaint ??= GibKit.Paint( new Color( 0.32f, 0.14f, 0.46f ), 0.45f, true );
		suckerPaint ??= GibKit.Paint( new Color( 0.86f, 0.62f, 0.78f ), 0.5f, true );
		if ( glowPaint is null )
		{
			glowPaint = new StandardMaterial3D { AlbedoColor = new Color( 0.45f, 1f, 0.4f ), EmissionEnabled = true, Emission = new Color( 0.45f, 1f, 0.4f ), EmissionEnergyMultiplier = 3f };
			glowPaint.SetMeta( "no_caustics", true );
		}
		// The cracks: glowing green lines split out from the middle, and a faint disc where it will burst up.
		crackPaint = new StandardMaterial3D
		{
			AlbedoColor = new Color( 0.45f, 1f, 0.45f, 0.9f ), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		crackPaint.SetMeta( "no_caustics", true );
		crack = new Node3D { Name = "Cracks", Position = Vector3.Up * 0.06f };
		AddChild( crack );
		for ( var i = 0; i < 7; i++ )
		{
			var a = i * MathF.Tau / 7f + Rng.Float( -0.3f, 0.3f );
			var length = Rng.Float( 1.3f, 2.4f );
			var dir = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			var line = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3( 0.09f, 0.02f, length ) }, MaterialOverride = crackPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			crack.AddChild( line );
			line.Basis = Shapes.LookAt( dir, Vector3.Up );
			line.Position = dir * length * 0.5f;
		}
		crack.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = GrabRadius, BottomRadius = GrabRadius, Height = 0.02f, RadialSegments = 24, Rings = 1 }, MaterialOverride = crackPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Transparency = 0.75f } );

		// The tentacle: a chain of tapering segments with suckers up its inside, a glowing green sucker (the weak spot)
		// two thirds up. Starts under the floor.
		rise = new Node3D { Name = "Rise", Position = Vector3.Down * (Segments * SegLength + 0.5f), Visible = false };
		AddChild( rise );
		Node3D parent = rise;
		for ( var i = 0; i < Segments; i++ )
		{
			var k = i / (float)(Segments - 1);
			var r0 = MathX.Lerp( 0.6f, 0.14f, k );
			var r1 = MathX.Lerp( 0.6f, 0.14f, (i + 1f) / Segments );
			var joint = new Node3D { Name = $"Joint {i}", Position = i == 0 ? Vector3.Zero : Vector3.Up * SegLength };
			parent.AddChild( joint );
			joint.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = r1, BottomRadius = r0, Height = SegLength + 0.04f, RadialSegments = 12, Rings = 1 }, MaterialOverride = skinPaint, Position = Vector3.Up * SegLength * 0.5f } );
			joint.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = r0 * 0.32f, Height = r0 * 0.3f, RadialSegments = 8, Rings = 3 }, MaterialOverride = suckerPaint, Position = new Vector3( 0f, SegLength * 0.5f, -r0 * 0.92f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
			if ( i == 5 )
			{
				var spot = new Vector3( 0f, SegLength * 0.5f, r0 * 0.95f );
				joint.AddChild( new MeshInstance3D { Name = "Weak Sucker", Mesh = new SphereMesh { Radius = 0.3f, Height = 0.4f, RadialSegments = 12, Rings = 6 }, MaterialOverride = glowPaint, Position = spot, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
				if ( owner is not null && IsInstanceValid( owner ) )
				{
					var part = CreaturePart.Create( owner, PartIndex, $"Poseidon Tentacle {slot}", 0.5f );
					joint.AddChild( part );
					part.Position = spot;
				}
			}
			joints.Add( joint );
			parent = joint;
		}
		Sfx.Play( "kraken_rise", GlobalPosition, 0.9f, 0.8f );
	}

	public override void _ExitTree()
	{
		All.Remove( this );
		Let( false );
	}

	/// <summary> A joiner's copy: the host's state. </summary>
	public void Follow( int hostState )
	{
		if ( hostState == State || State == Sunk ) return;
		if ( hostState >= Up && State == Warning ) Burst();
		State = hostState;
		inState = 0f;
	}

	/// <summary> Its sucker was shot (host). True if it still counted. </summary>
	public bool Shot( float damage )
	{
		if ( State is Warning or Sunk ) return false;
		health -= damage;
		SeaStir.Blast( GlobalPosition + Vector3.Up * 3f, 0.2f );
		if ( health <= 0f )
		{
			if ( Victim is not null ) CutFree++;
			Sfx.Play( "octo_cut", GlobalPosition + Vector3.Up * 3f, 1f, 0.7f );
			Sink();
		}
		return true;
	}

	/// <summary> The held player pressed jump (also tests). </summary>
	public void Mash()
	{
		if ( State != Holding ) return;
		Mashes++;
		Sfx.Play( "shield_block", GlobalPosition + Vector3.Up * 3f, 0.5f, 0.9f + Mashes * 0.04f );
		if ( Mashes >= MashesNeeded ) { MashFree++; Sink(); }
	}

	public void Sink()
	{
		if ( State == Sunk ) return;
		Let( true );
		State = Sunk;
		inState = 0f;
	}

	float burstAt = -1f;

	void Burst()
	{
		burstAt = (float)age;
		rise.Visible = true;
		crack.Visible = false;
		SeaStir.Blast( GlobalPosition, 0.9f );
		SeaStir.SiltRing( GlobalPosition, 0.8f );
		Sfx.Play( "kraken_erupt", GlobalPosition, 1.1f, 0.8f );
		for ( var i = 0; i < 8; i++ ) WaterBubble.Create( GlobalPosition + Rng.InSphere( 1.2f ) + Vector3.Up * 0.5f, Rng.Float( 0.3f, 0.7f ), 0f, Rng.Float( 0.6f, 1.2f ) );
	}

	void Let( bool fling )
	{
		if ( Victim?.Controller is { } c && IsInstanceValid( c ) )
		{
			c.Scripted = false;
			if ( fling && !harmless ) NetPlayer.Push( c, (c.GlobalPosition - GlobalPosition).Flat().SafeNormal() * 6f + Vector3.Up * 4f );
		}
		Victim = null;
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		var t = (float)age;
		var u = (float)inState;
		switch ( State )
		{
			case Warning:
				crackPaint.AlbedoColor = crackPaint.AlbedoColor with { A = 0.4f + 0.6f * MathF.Abs( MathF.Sin( t * (5f + t * 10f) ) ) };
				crack.Scale = Vector3.One * MathX.Clamp( 0.3f + t / Warn, 0.3f, 1f );
				if ( Rng.Float() < 0.3f ) WaterBubble.Create( GlobalPosition + Rng.InSphere( GrabRadius ).Flat(), Rng.Float( 0.15f, 0.35f ), 0f, 0.6f );
				if ( !harmless && t >= Warn ) { Burst(); State = Up; inState = 0f; Grab(); }
				break;
			case Up:
				if ( harmless ) break;
				if ( u >= Linger ) { Sink(); break; }
				Lash();
				break;
			case Holding:
				if ( harmless ) break;
				Squeeze();
				break;
			case Sunk:
				break;
		}
		Pose( t, u, dt );
	}

	/// <summary> Just burst up: a player over it is caught (one, not already held by something). </summary>
	void Grab()
	{
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
			if ( (c.GlobalPosition - GlobalPosition).Flat().Length() > GrabRadius || MathF.Abs( c.GlobalPosition.Y - GlobalPosition.Y ) > 3f ) continue;
			Victim = p;
			c.Scripted = true;
			c.Velocity = Vector3.Zero;
			State = Holding;
			inState = 0f;
			sinceSqueeze = 0f;
			Grabs++;
			Sfx.Play( "octo_grab", c.GlobalPosition, 1f, 0.7f );
			return;
		}
	}

	void Squeeze()
	{
		var c = Victim?.Controller;
		if ( c is null || !IsInstanceValid( c ) || !Victim.IsAlive ) { Sink(); return; }
		// Held up in the coil near the tip.
		var hold = joints[Segments - 3].GlobalPosition + GlobalBasis.Z * 0.6f;
		c.GlobalPosition = c.GlobalPosition.Lerp( hold - Vector3.Up * 0.9f, 1f - MathF.Exp( -10f * (float)GetProcessDeltaTime() ) );
		c.Velocity = Vector3.Zero;
		if ( c.In.JustPressed( "jump" ) ) Mash();
		if ( State != Holding ) return;
		if ( sinceSqueeze >= SqueezeEvery )
		{
			sinceSqueeze = 0f;
			Victim.Health?.OnDamage( new DamageInfo { Damage = SqueezeDamage, Attacker = IsInstanceValid( owner ) ? owner : null, Position = c.GlobalPosition + Vector3.Up, Origin = GlobalPosition } );
			c.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.35f );
			Sfx.Play( "kraken_squeeze", c.GlobalPosition, 0.7f, 0.8f );
		}
		if ( (float)inState >= HoldMax ) Sink();   // thrown clear in the end
	}

	/// <summary> Caught no one: it lashes at anyone within reach now and then. </summary>
	void Lash()
	{
		if ( !swiping )
		{
			if ( sinceSwipe < SwipeEvery ) return;
			var near = PlayerSurvivor.All.FirstOrDefault( p => p.IsAlive && p.Controller is not null && (p.RealPosition - GlobalPosition).Flat().Length() < Reach + 1f );
			if ( near is null ) return;
			swiping = true; swung = false; sinceSwipe = 0f;
			LookAtFlat( near.RealPosition );
			Swipes++;
			return;
		}
		if ( !swung && sinceSwipe >= SwipeWind )
		{
			swung = true;
			Sfx.Play( "kraken_swat", GlobalPosition + Vector3.Up * 3f, 1f, 0.8f );
			var forward = -GlobalBasis.Z.Flat().SafeNormal();
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
				var off = (c.GlobalPosition - GlobalPosition).Flat();
				if ( off.Length() > Reach || off.SafeNormal().Dot( forward ) < 0.2f ) continue;
				SwipeHits++;
				p.Health?.OnDamage( new DamageInfo { Damage = SwipeDamage, Attacker = IsInstanceValid( owner ) ? owner : null, Position = c.GlobalPosition + Vector3.Up, Origin = GlobalPosition } );
				NetPlayer.Push( c, off.SafeNormal() * 9f + Vector3.Up * 3f );
			}
		}
		if ( sinceSwipe >= SwipeWind + 0.4f ) { swiping = false; sinceSwipe = 0f; }
	}

	void LookAtFlat( Vector3 at )
	{
		var to = (at - GlobalPosition).Flat();
		if ( to.LengthSquared() > 0.01f ) GlobalBasis = Shapes.LookAt( to.Normalized(), Vector3.Up );
	}

	/// <summary> Rising, swaying, coiling round a held player, lashing, sinking away. </summary>
	void Pose( float t, float u, float dt )
	{
		var full = Segments * SegLength + 0.5f;
		var risen = burstAt >= 0f ? MathX.Clamp( (t - burstAt) / RiseTime, 0f, 1f ) : 0f;
		var y = MathX.Lerp( -full, 0f, risen * (2f - risen) );
		if ( State == Sunk ) y = MathX.Lerp( y, -full, MathX.Clamp( u / 0.6f, 0f, 1f ) );
		rise.Position = Vector3.Up * y;
		if ( State == Sunk && u >= 0.65f ) { QueueFree(); return; }
		var swipeBack = swiping && !swung ? MathX.Clamp( (float)sinceSwipe / SwipeWind, 0f, 1f ) : 0f;
		var swipeOut = swiping && swung ? MathX.Clamp( ((float)sinceSwipe - SwipeWind) / 0.15f, 0f, 1f ) : 0f;
		for ( var i = 0; i < joints.Count; i++ )
		{
			var k = i / (float)(joints.Count - 1);
			var sway = MathF.Sin( t * 2.2f + i * 0.6f ) * 0.12f * k;
			var bend = State == Holding ? (i >= Segments - 4 ? 0.55f : 0.05f) : -0.25f * swipeBack + 0.35f * swipeOut * (1f - swipeBack);
			var want = new Vector3( bend + sway, 0f, MathF.Cos( t * 1.7f + i * 0.5f ) * 0.1f * k );
			joints[i].Rotation = joints[i].Rotation.Lerp( want, 1f - MathF.Exp( -10f * dt ) );
		}
	}
}
