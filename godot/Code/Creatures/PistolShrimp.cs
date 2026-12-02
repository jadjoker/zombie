using Godot;

/// <summary>
/// The pistol shrimp (user's design: "the fastest shooting fish in the sea", a little cowboy themed): a wave mob on waves
/// <see cref="WaveDirector.ShrimpFromWave"/> to <see cref="WaveDirector.ShrimpToWave"/>. It walks the navmesh keeping
/// `KeepMin`..`KeepMax` from the nearest player and duels:
/// - Quick Draw: it stops and squares up, "DRAW!" over its head, the hammer knuckle on its big claw cocks with a click
///   and a glint (`DrawTime`), then the snap: a cavitation bubble (<see cref="ShrimpBubble"/>) fired very fast at where the
///   player stood `LockBefore` before. Shoot it first: any hit during the draw staggers it and wastes the shot.
/// - Fan the Hammer: at middle range now and then, `FanShots` quicker, wilder snaps.
/// - Snap Blast: up close, a point blank snap whose shockwave throws the player back and rings their view.
/// - Strafe: after shooting it side-steps and backs off, twirling its little claw: the window to rush it.
/// The eyes are weak spots, the big claw can be shot off (`ClawShare`; then it can only rush and pinch) and the hat
/// knocked off. Built in code (`PistolShrimpLook.cs`).
/// </summary>
public partial class PistolShrimp : Creature
{
	public static readonly List<PistolShrimp> All = new();
	public override string Voice => "shrimp_whistle";
	public override float VoicePitch => 1.1f;
	public override bool WeakSpot( int index ) => index is 2 or 3;

	public float WalkSpeed = 3.6f;
	public float KeepMin = 7f, KeepMax = 14f, DrawRange = 22f;
	public float DrawTime = 0.8f, FanDrawTime = 0.5f;
	public const float LockBefore = 0.15f;
	public float ShotDamage = 18f, FanDamage = 10f;
	public int FanShots = 3;
	public float FanChance = 0.3f;
	public float DrawCooldown = 2.6f;
	public float BlastRange = 3f, BlastDamage = 12f, BlastPush = 9f, BlastCooldown = 3f;
	public float StrafeTime = 1.5f;
	public float ClawShare = 0.25f;           // this much of its health shot into the big claw takes it off
	public float PinchRange = 1.4f, PinchDamage = 8f;
	public float EyeMultiplier = 2f, ClawMultiplier = 0.8f, ShellMultiplier = 1f;

	/// <summary> Tests: what it has done. </summary>
	public static int Draws, Snaps, Fans, Staggers, Blasts, BlastHits, ShotHits, ClawsOff, HatsOff, Pinches;

	public enum Act { Walk, Draw, Fan, Blast, Strafe, Stagger, Pinch }
	Act act = Act.Walk;
	TimeSince sinceAct, sinceDraw = 99f, sinceBlast = 99f, sinceHit = 99f;
	Vector3 aim, strafeDir;
	int fired;
	bool locked;
	float clawDamage;
	NavAgent agent;

	public Act Doing => act;
	public bool ClawGone { get; private set; }
	public bool HatGone { get; private set; }

	public static PistolShrimp Spawn( Node parent, Vector3 position, float maxHealth ) =>
		Place( new PistolShrimp { Name = "Pistol Shrimp" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Setup()
	{
		BeginSetup( 300f );
		agent = new NavAgent( this ) { Acceleration = 14f, MaxSpeed = WalkSpeed };
		var down = Trace.Ray( this, GlobalPosition + Vector3.Up * 1f, GlobalPosition + Vector3.Down * 60f, Layers.World );
		if ( down.Hit ) GlobalPosition = down.HitPosition;
		agent.Snap();
		sinceDraw = Rng.Float( 0f, DrawCooldown );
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

	// ---- The brain ----

	void Think( float dt )
	{
		var a = (float)sinceAct;
		var prey = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		if ( prey is null ) { agent.Stop(); agent.Update( dt ); return; }
		var chest = prey.RealPosition + Vector3.Up * 1.1f;
		var to = (prey.RealPosition - GlobalPosition).Flat();
		var d = to.Length();
		switch ( act )
		{
			case Act.Walk:
			{
				Face( to, 4f, dt );
				if ( ClawGone )
				{
					// No gun: it rushes in for a sad little pinch.
					agent.MaxSpeed = WalkSpeed * 1.3f;
					agent.MoveTo( prey.RealPosition );
					if ( d < PinchRange ) { Begin( Act.Pinch ); break; }
					break;
				}
				if ( d < BlastRange && sinceBlast > BlastCooldown ) { Begin( Act.Blast ); break; }
				if ( d < DrawRange && sinceDraw > DrawCooldown && a > 0.4f && Sees( chest ) )
				{
					aim = chest;
					Begin( d > 8f && Rng.Float() < FanChance ? Act.Fan : Act.Draw );
					break;
				}
				// Keep its distance: in when far, back off when close, else edge sideways.
				agent.MaxSpeed = WalkSpeed;
				if ( d > KeepMax ) agent.MoveTo( Approach( prey ) );
				else if ( !Sees( chest ) ) agent.MoveTo( prey.RealPosition );
				else if ( d < KeepMin ) agent.MoveTo( Nav.Closest( this, GlobalPosition - to.SafeNormal() * 4f ) );
				else agent.MoveTo( Nav.Closest( this, GlobalPosition + to.SafeNormal().Cross( Vector3.Up ) * 2f ) );
				break;
			}
			case Act.Draw:
			case Act.Fan:
			{
				agent.Stop();
				Face( to, 8f, dt );
				var draw = act == Act.Fan ? FanDrawTime : DrawTime;
				if ( !locked ) aim = chest;
				if ( !locked && a >= draw - LockBefore ) locked = true;
				if ( a < draw ) break;
				var shots = act == Act.Fan ? FanShots : 1;
				var gap = 0.18f;
				while ( fired < shots && a >= draw + fired * gap )
				{
					Snap( act == Act.Fan ? FanDamage : ShotDamage, act == Act.Fan ? 4f : 0f );
					fired++;
				}
				if ( fired >= shots && a >= draw + shots * gap + 0.15f ) Begin( Act.Strafe );
				break;
			}
			case Act.Blast:
				agent.Stop();
				Face( to, 8f, dt );
				if ( fired == 0 && a >= 0.35f ) { fired = 1; Blast(); }
				if ( a >= 0.7f ) Begin( Act.Strafe );
				break;
			case Act.Pinch:
				agent.Stop();
				Face( to, 8f, dt );
				if ( fired == 0 && a >= 0.25f )
				{
					fired = 1;
					if ( d < PinchRange + 0.6f && prey.Controller is { } c )
					{
						Pinches++;
						prey.Health?.OnDamage( new DamageInfo { Damage = PinchDamage, Attacker = this, Position = chest, Origin = GlobalPosition } );
						Sfx.Play( "crab_snap", chest, 0.7f, 1.6f );
					}
				}
				if ( a >= 0.8f ) Begin( Act.Walk );
				break;
			case Act.Strafe:
			{
				// Side-steps and backs off, twirling the little claw.
				Face( to, 4f, dt );
				agent.MaxSpeed = WalkSpeed * 1.2f;
				var away = d < KeepMin ? -to.SafeNormal() : Vector3.Zero;
				agent.MoveTo( Nav.Closest( this, GlobalPosition + (strafeDir + away).SafeNormal() * 3f ) );
				if ( a >= StrafeTime ) Begin( Act.Walk );
				break;
			}
			case Act.Stagger:
				agent.Stop();
				if ( a >= 0.7f ) Begin( Act.Walk );
				break;
		}
		agent.Update( dt );
	}

	void Begin( Act next )
	{
		// No claw, no gun: a draw, fan or blast turns into walking in to pinch.
		if ( ClawGone && next is Act.Draw or Act.Fan or Act.Blast ) next = Act.Walk;
		act = next;
		sinceAct = 0f;
		fired = 0;
		locked = false;
		switch ( next )
		{
			case Act.Draw:
			case Act.Fan:
				Draws++;
				if ( next == Act.Fan ) Fans++;
				sinceDraw = 0f;
				Sfx.Play( "shrimp_cock", GlobalPosition + Vector3.Up * 0.5f, 0.9f, next == Act.Fan ? 1.2f : 1f );
				break;
			case Act.Blast: sinceBlast = 0f; break;
			case Act.Strafe: strafeDir = (Rng.Float() < 0.5f ? 1f : -1f) * Ahead.Cross( Vector3.Up ); break;
		}
	}

	/// <summary> Tests and the dev menu: start a move now. </summary>
	public void Force( Act next )
	{
		if ( PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } p ) aim = p.RealPosition + Vector3.Up * 1.1f;
		if ( next == Act.Draw ) sinceDraw = 99f;
		Begin( next );
	}

	Vector3 Ahead => -GlobalBasis.Z.Flat().SafeNormal();

	bool Sees( Vector3 at ) => !Trace.Ray( this, MuzzleAt, at, Layers.World ).Hit;

	/// <summary> The snap: a cavitation bubble out of the big claw, a flash and a crack. </summary>
	void Snap( float damage, float wild )
	{
		if ( ClawGone ) return;
		Snaps++;
		var from = MuzzleAt;
		var dir = (aim - from).SafeNormal();
		if ( wild > 0f ) dir = (new Basis( Vector3.Up, MathX.Rad( Rng.Float( -wild, wild ) ) ) * new Basis( Ahead.Cross( Vector3.Up ), MathX.Rad( Rng.Float( -wild, wild ) * 0.5f ) ) * dir).Normalized();
		ShrimpBubble.Fire( GetTree().CurrentScene, from, dir, Puppet ? 0f : damage, this );
		snapFlash = 1f;
		Sfx.Play( "shrimp_snap", from, 1.1f, Rng.Float( 0.95f, 1.08f ) );
	}

	/// <summary> Snap Blast: a point blank shockwave that throws the player back and rings the view. </summary>
	void Blast()
	{
		Blasts++;
		snapFlash = 1f;
		var at = MuzzleAt;
		Sfx.Play( "shrimp_snap", at, 1.2f, 0.8f );
		SeaStir.Push( at, 3f, 0.6f );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var off = (p.RealPosition - GlobalPosition).Flat();
			if ( off.Length() > BlastRange + 1f ) continue;
			BlastHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = BlastDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = at } );
			NetPlayer.Push( c, off.SafeNormal() * BlastPush + Vector3.Up * 3f );
			p.Juice?.Shake( 0.7f );
			if ( p == PlayerSurvivor.Local ) Sfx.Play( "shrimp_ring", p.RealPosition, 0.6f );
		}
	}

	// ---- Online ----

	void PuppetMoves()
	{
		var a = (float)sinceAct;
		if ( act is Act.Draw or Act.Fan && !ClawGone )
		{
			var draw = act == Act.Fan ? FanDrawTime : DrawTime;
			var shots = act == Act.Fan ? FanShots : 1;
			while ( fired < shots && a >= draw + fired * 0.18f ) { Snap( 0f, act == Act.Fan ? 4f : 0f ); fired++; }
		}
		if ( act == Act.Blast && fired == 0 && a >= 0.35f ) { fired = 1; snapFlash = 1f; Sfx.Play( "shrimp_snap", MuzzleAt, 1.2f, 0.8f ); }
	}

	protected override void PuppetMoved( Vector3 velocity ) => puppetSpeed = velocity.Flat().Length();
	float puppetSpeed;

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( aim.X ); s.Add( aim.Y ); s.Add( aim.Z );
		s.Add( ClawGone ? 1f : 0f ); s.Add( HatGone ? 1f : 0f );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 7 ) return;
		var next = (Act)(int)s[0];
		aim = new Vector3( s[2], s[3], s[4] );
		if ( s[5] > 0.5f && !ClawGone ) ShootClawOff();
		if ( s[6] > 0.5f && !HatGone ) KnockHatOff( Vector3.Up );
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
		sinceHit = 0f;
		if ( index == 6 ) { if ( !HatGone ) KnockHatOff( direction ); index = 0; }
		var scale = index switch { 2 or 3 => EyeMultiplier, 5 => ClawMultiplier, _ => ShellMultiplier };
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = damage * scale, Position = position, Origin = origin, Attacker = shooter } );
		if ( index == 5 && !ClawGone && !Puppet )
		{
			clawDamage += damage * scale;
			if ( clawDamage >= health.MaxHealth * ClawShare && !IsDead ) ShootClawOff();
		}
		// Shot first: a hit while it draws staggers it and wastes the shot.
		if ( !IsDead && !Puppet && act is Act.Draw or Act.Fan && fired == 0 )
		{
			Staggers++;
			Begin( Act.Stagger );
			Sfx.Play( "shrimp_ricochet", position, 0.8f, Rng.Float( 0.9f, 1.2f ) );
		}
		if ( gibs++ % 2 == 0 ) GibKit.Chips( Gibs, position, -direction, direction, 0.06f, 1, 0.5f );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, index is 2 or 3, scoreHit );
	}
	int gibs;

	protected override void OnDied()
	{
		RaiseKilled();
		Sfx.Play( "shrimp_whistle", GlobalPosition, 0.8f, 0.6f );
		if ( !HatGone ) KnockHatOff( lastShotDirection, slow: true );
		GibKit.Burst( Gibs, body.GlobalPosition, lastShotDirection, 0.2f, 8, 0.5f );
		QueueFree();
	}
}

/// <summary>
/// A pistol shrimp's cavitation bubble: a small bright bubble that flies very fast with a glowing streak, hurts the
/// player it reaches and pops on the world with a flash.
/// </summary>
public partial class ShrimpBubble : Node3D
{
	public const float Speed = 38f, Range = 30f, HitRadius = 0.6f;
	Vector3 dir;
	float damage, travelled;
	Node3D owner;
	MeshInstance3D streak;

	public static void Fire( Node parent, Vector3 from, Vector3 dir, float damage, Node3D owner )
	{
		var b = new ShrimpBubble { Name = "Shrimp Bubble", dir = dir, damage = damage, owner = owner };
		parent.AddChild( b );
		b.GlobalPosition = from;
		b.GlobalBasis = Shapes.LookAt( dir );
		var glow = Sculpt.Glow( new Color( 0.75f, 0.95f, 1f ), 4f );
		SmoothKit.Ball( b, Vector3.Zero, Vector3.One * 0.16f, glow, null, "Bubble" );
		b.streak = Sculpt.Limb( b, Vector3.Zero, new Vector3( 0f, 0f, 1.4f ), 0.05f, 0.005f, Sculpt.Glow( new Color( 0.6f, 0.9f, 1f ), 2.5f ), "Streak" );
		b.AddChild( new OmniLight3D { LightColor = new Color( 0.7f, 0.9f, 1f ), LightEnergy = 1.5f, OmniRange = 3f, ShadowEnabled = false } );
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.05f );
		var step = Speed * dt;
		var next = GlobalPosition + dir * step;
		var wall = Trace.Ray( this, GlobalPosition, next, Layers.World );
		if ( damage > 0f )
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( !p.IsAlive ) continue;
				var chest = p.RealPosition + Vector3.Up * 1.1f;
				var along = MathX.Clamp( (chest - GlobalPosition).Dot( dir ), 0f, step );
				if ( (GlobalPosition + dir * along).DistanceTo( chest ) > HitRadius ) continue;
				PistolShrimp.ShotHits++;
				p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = IsInstanceValid( owner ) ? owner : null, Position = chest, Origin = GlobalPosition } );
				p.Juice?.Shake( 0.35f );
				Pop( chest );
				return;
			}
		travelled += step;
		if ( wall.Hit || travelled > Range ) { Pop( wall.Hit ? wall.HitPosition : next ); return; }
		GlobalPosition = next;
	}

	void Pop( Vector3 at )
	{
		AlienFx( at );
		Sfx.Play( "bubble_pop", at, 0.6f, Rng.Float( 1.4f, 1.8f ) );
		QueueFree();
	}

	static void AlienFx( Vector3 at )
	{
		for ( var i = 0; i < 4; i++ ) GpuFx.SandPuff( at + Rng.InSphere( 0.2f ), Rng.InSphere( 1.5f ), new Color( 0.8f, 0.95f, 1f ), Rng.Float( 2f, 4f ), Rng.Float( 0.3f, 0.6f ) );
	}
}
