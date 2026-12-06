using Godot;

/// <summary>
/// The pistol shrimp (issue #56, user's rework: the alien trash made it evolve; no more cowboy kit): a wave mob on waves
/// <see cref="WaveDirector.ShrimpFromWave"/> to <see cref="WaveDirector.ShrimpToWave"/>. A real snapping shrimp with one
/// huge claw grown round a swallowed battery. It walks the navmesh keeping `KeepMin`..`KeepMax` from the nearest player:
/// - Snap shot: it squares up, the claw cocks with a rising whine as the battery glows (`DrawTime`), then snaps a fast
///   cavitation bubble (<see cref="ShrimpBubble"/>) at where the player stood `LockBefore` before. Shoot it first: any
///   hit during the draw staggers it and wastes the shot.
/// - Rapid snaps (`Act.Fan`): at middle range now and then, `FanShots` quicker, wilder snaps.
/// - Flash bubble (`Act.Charge`): every `FlashEvery` draws, a long charge, then a big slow glowing bubble that can be shot
///   out of the air and pops with the real snap's flash of light (<see cref="PlayerAfflictions.Flashed"/>, worse close
///   and looking at it).
/// - Overheat: each snap heats the battery (`Heat`); at `HeatMax` the claw steams and the battery (part 6) is a weak spot
///   for `OverheatTime`; a hit there shorts it out (`Act.Shorted`, stunned `ShortTime`). Heat cools off over time.
/// - Snap Blast: up close, a point blank snap whose shockwave throws the player back.
/// - Strafe: after shooting it side-steps and backs off: the window to rush it.
/// The eyes are weak spots; the big claw can be shot off (`ClawShare`; then it can only rush and pinch). Its gore spills
/// trash (<see cref="TrashBits"/>). Built in code (`PistolShrimpLook.cs`).
/// </summary>
public partial class PistolShrimp : Creature
{
	public static readonly List<PistolShrimp> All = new();
	public override string Voice => "shrimp_whistle";
	public override float VoicePitch => 1.1f;
	public override bool WeakSpot( int index ) => index is 2 or 3 || index == 6 && act == Act.Overheat;

	public float WalkSpeed = 3.6f;
	public float KeepMin = 7f, KeepMax = 14f, DrawRange = 22f;
	public float DrawTime = 0.8f, FanDrawTime = 0.5f, ChargeTime = 1.3f;
	public const float LockBefore = 0.15f;
	public float ShotDamage = 18f, FanDamage = 10f, FlashDamage = 12f;
	public int FanShots = 3;
	/// <summary> How much of a moving player's lead it aims for (1 would be dead on if they kept going). </summary>
	public const float LeadShare = 0.75f;
	PlayerSurvivor lastPrey;
	Vector3 lastPreyAt, preyVelocity;
	/// <summary> Tests: the player's speed it reads. </summary>
	public Vector3 PreyVelocity => preyVelocity;
	public float FanChance = 0.3f;
	public int FlashEvery = 3;
	public float DrawCooldown = 2.6f;
	public float BlastRange = 3f, BlastDamage = 12f, BlastPush = 9f, BlastCooldown = 3f;
	public float StrafeTime = 1.5f;
	public int HeatMax = 3;
	public float HeatCool = 5f, OverheatTime = 3f, ShortTime = 2.2f;
	public float ClawShare = 0.25f;           // this much of its health shot into the big claw takes it off
	public float PinchRange = 1.4f, PinchDamage = 8f;
	public float EyeMultiplier = 2f, ClawMultiplier = 0.8f, ShellMultiplier = 1f, BatteryMultiplier = 0.8f, HotBatteryMultiplier = 3f;

	/// <summary> Tests: what it has done. </summary>
	public static int Draws, Snaps, Fans, Staggers, Blasts, BlastHits, ShotHits, ClawsOff, Pinches, Charges, Overheats, Shorts;

	public enum Act { Walk, Draw, Fan, Blast, Strafe, Stagger, Pinch, Charge, Overheat, Shorted }
	Act act = Act.Walk;
	TimeSince sinceAct, sinceDraw = 99f, sinceBlast = 99f, sinceHit = 99f, sinceSnap = 99f;
	Vector3 aim, strafeDir;
	int fired, drawsSinceFlash;
	bool locked;
	float clawDamage;
	NavAgent agent;

	public Act Doing => act;
	public bool ClawGone { get; private set; }
	/// <summary> How hot the battery is: one a snap, `HeatMax` overheats it. </summary>
	public int Heat { get; private set; }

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
		// The battery cools off a notch at a time when it isn't snapping.
		if ( Heat > 0 && act != Act.Overheat && sinceSnap > HeatCool ) { Heat--; sinceSnap = HeatCool * 0.5f; }
		var prey = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		if ( prey is null ) { agent.Stop(); agent.Update( dt ); return; }
		// Aimed a little ahead of a moving player (12/6, user's ask: it missed too often): `LeadShare` of where they will
		// be when the bubble gets there, from their own smoothed speed (works for a joiner too).
		if ( prey == lastPrey && dt > 0f ) preyVelocity = preyVelocity.Lerp( (prey.RealPosition - lastPreyAt) / dt, MathX.Clamp( dt * 6f, 0f, 1f ) );
		else preyVelocity = Vector3.Zero;
		lastPrey = prey;
		lastPreyAt = prey.RealPosition;
		var chest = prey.RealPosition + Vector3.Up * 1.1f;
		chest += preyVelocity.Flat() * (chest.DistanceTo( MuzzleAt ) / ShrimpBubble.Speed + LockBefore) * LeadShare;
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
					Begin( drawsSinceFlash >= FlashEvery - 1 && d > 5f ? Act.Charge : d > 8f && Rng.Float() < FanChance ? Act.Fan : Act.Draw );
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
			case Act.Charge:
			{
				agent.Stop();
				Face( to, 8f, dt );
				var draw = DrawFor( act );
				if ( !locked ) aim = chest;
				if ( !locked && a >= draw - LockBefore ) locked = true;
				if ( a < draw ) break;
				var shots = act == Act.Fan ? FanShots : 1;
				var gap = 0.18f;
				while ( fired < shots && a >= draw + fired * gap )
				{
					if ( act == Act.Charge ) SnapFlash( FlashDamage );
					else Snap( act == Act.Fan ? FanDamage : ShotDamage, act == Act.Fan ? 3f : 0f );
					fired++;
				}
				if ( fired >= shots && a >= draw + shots * gap + 0.15f ) Begin( Heat >= HeatMax ? Act.Overheat : Act.Strafe );
				break;
			}
			case Act.Blast:
				agent.Stop();
				Face( to, 8f, dt );
				if ( fired == 0 && a >= 0.35f ) { fired = 1; Blast(); }
				if ( a >= 0.7f ) Begin( Heat >= HeatMax ? Act.Overheat : Act.Strafe );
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
				// Side-steps and backs off.
				Face( to, 4f, dt );
				agent.MaxSpeed = WalkSpeed * 1.2f;
				var away = d < KeepMin ? -to.SafeNormal() : Vector3.Zero;
				agent.MoveTo( Nav.Closest( this, GlobalPosition + (strafeDir + away).SafeNormal() * 3f ) );
				if ( a >= StrafeTime ) Begin( Act.Walk );
				break;
			}
			case Act.Overheat:
				// Steaming, the battery bare: it backs off slowly, shaking the claw.
				Face( to, 2f, dt );
				agent.MaxSpeed = WalkSpeed * 0.4f;
				agent.MoveTo( Nav.Closest( this, GlobalPosition - to.SafeNormal() * 2f ) );
				if ( a >= OverheatTime ) { Heat = 0; Begin( Act.Walk ); }
				break;
			case Act.Shorted:
				agent.Stop();
				if ( a >= ShortTime ) Begin( Act.Walk );
				break;
			case Act.Stagger:
				agent.Stop();
				if ( a >= 0.7f ) Begin( Act.Walk );
				break;
		}
		agent.Update( dt );
	}

	float DrawFor( Act a ) => a == Act.Fan ? FanDrawTime : a == Act.Charge ? ChargeTime : DrawTime;

	void Begin( Act next )
	{
		// No claw, no gun: a draw, fan, charge or blast turns into walking in to pinch.
		if ( ClawGone && next is Act.Draw or Act.Fan or Act.Blast or Act.Charge or Act.Overheat ) next = Act.Walk;
		act = next;
		sinceAct = 0f;
		fired = 0;
		locked = false;
		switch ( next )
		{
			case Act.Draw:
			case Act.Fan:
			case Act.Charge:
				Draws++;
				if ( next == Act.Fan ) Fans++;
				if ( next == Act.Charge ) { Charges++; drawsSinceFlash = 0; }
				else drawsSinceFlash++;
				sinceDraw = 0f;
				Sfx.Play( "shrimp_cock", GlobalPosition + Vector3.Up * 0.5f, 0.7f, next == Act.Fan ? 1.2f : 1f );
				Sfx.Play( "shrimp_whine", GlobalPosition + Vector3.Up * 0.5f, next == Act.Charge ? 1f : 0.6f, next == Act.Charge ? 0.8f : next == Act.Fan ? 1.5f : 1.15f );
				break;
			case Act.Blast: sinceBlast = 0f; break;
			case Act.Strafe: strafeDir = (Rng.Float() < 0.5f ? 1f : -1f) * Ahead.Cross( Vector3.Up ); break;
			case Act.Overheat:
				Overheats++;
				Sfx.Play( "diver_hiss", MuzzleAt, 0.8f, 1.3f );
				break;
			case Act.Shorted:
				Shorts++;
				Heat = 0;
				Sfx.Play( "shrimp_short", MuzzleAt, 1f, Rng.Float( 0.95f, 1.05f ) );
				break;
		}
	}

	/// <summary> Tests and the dev menu: start a move now (an overheat fills the battery first). </summary>
	public void Force( Act next )
	{
		if ( PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } p ) aim = p.RealPosition + Vector3.Up * 1.1f;
		if ( next is Act.Draw or Act.Charge ) sinceDraw = 99f;
		if ( next == Act.Overheat ) Heat = HeatMax;
		Begin( next );
	}

	/// <summary> Tests: cool the battery right down. </summary>
	public void Cool() => Heat = 0;

	Vector3 Ahead => -GlobalBasis.Z.Flat().SafeNormal();

	bool Sees( Vector3 at ) => !Trace.Ray( this, MuzzleAt, at, Layers.World ).Hit;

	void Warm()
	{
		if ( !Puppet ) Heat = Math.Min( HeatMax, Heat + 1 );
		sinceSnap = 0f;
	}

	/// <summary> The snap: a cavitation bubble out of the big claw, a flash and a crack. </summary>
	void Snap( float damage, float wild )
	{
		if ( ClawGone ) return;
		Snaps++;
		Warm();
		var from = MuzzleAt;
		var dir = (aim - from).SafeNormal();
		if ( wild > 0f ) dir = (new Basis( Vector3.Up, MathX.Rad( Rng.Float( -wild, wild ) ) ) * new Basis( Ahead.Cross( Vector3.Up ), MathX.Rad( Rng.Float( -wild, wild ) * 0.5f ) ) * dir).Normalized();
		ShrimpBubble.Fire( GetTree().CurrentScene, from, dir, Puppet ? 0f : damage, this );
		snapFlash = 1f;
		Sfx.Play( "shrimp_snap", from, 1.1f, Rng.Float( 0.95f, 1.08f ) );
	}

	/// <summary> The flash bubble: a big slow glowing one that pops with a blinding flash. </summary>
	void SnapFlash( float damage )
	{
		if ( ClawGone ) return;
		Snaps++;
		Warm();
		var from = MuzzleAt;
		ShrimpBubble.Fire( GetTree().CurrentScene, from, (aim - from).SafeNormal(), Puppet ? 0f : damage, this, flash: true );
		snapFlash = 1.5f;
		Sfx.Play( "shrimp_snap", from, 1.2f, 0.7f );
	}

	/// <summary> Snap Blast: a point blank shockwave that throws the player back and rings the view. </summary>
	void Blast()
	{
		Blasts++;
		Warm();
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
		if ( act is Act.Draw or Act.Fan or Act.Charge && !ClawGone )
		{
			var draw = DrawFor( act );
			var shots = act == Act.Fan ? FanShots : 1;
			while ( fired < shots && a >= draw + fired * 0.18f )
			{
				if ( act == Act.Charge ) SnapFlash( 0f );
				else Snap( 0f, act == Act.Fan ? 4f : 0f );
				fired++;
			}
		}
		if ( act == Act.Blast && fired == 0 && a >= 0.35f ) { fired = 1; snapFlash = 1f; Sfx.Play( "shrimp_snap", MuzzleAt, 1.2f, 0.8f ); }
	}

	protected override void PuppetMoved( Vector3 velocity ) => puppetSpeed = velocity.Flat().Length();
	float puppetSpeed;

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( aim.X ); s.Add( aim.Y ); s.Add( aim.Z );
		s.Add( ClawGone ? 1f : 0f ); s.Add( Heat );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 7 ) return;
		var next = (Act)(int)s[0];
		aim = new Vector3( s[2], s[3], s[4] );
		if ( s[5] > 0.5f && !ClawGone ) ShootClawOff();
		Heat = (int)s[6];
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
		var hot = act == Act.Overheat;
		var scale = index switch { 2 or 3 => EyeMultiplier, 5 => ClawMultiplier, 6 => hot ? HotBatteryMultiplier : BatteryMultiplier, _ => ShellMultiplier };
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = damage * scale, Position = position, Origin = origin, Attacker = shooter } );
		if ( index is 5 or 6 && !ClawGone && !Puppet )
		{
			clawDamage += damage * scale;
			if ( clawDamage >= health.MaxHealth * ClawShare && !IsDead ) ShootClawOff();
		}
		// The bare battery hit while it overheats: it shorts out.
		if ( index == 6 && hot && !IsDead && !Puppet && !ClawGone )
		{
			Begin( Act.Shorted );
			Sparks( position, 14 );
		}
		// Shot first: a hit while it draws staggers it and wastes the shot.
		else if ( !IsDead && !Puppet && act is Act.Draw or Act.Fan or Act.Charge && fired == 0 )
		{
			Staggers++;
			Begin( Act.Stagger );
			Sfx.Play( "shrimp_ricochet", position, 0.8f, Rng.Float( 0.9f, 1.2f ) );
		}
		if ( gibs++ % 2 == 0 ) GibKit.Chips( Gibs, position, -direction, direction, 0.06f, 1, 0.5f );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, index is 2 or 3 || index == 6 && hot, scoreHit );
	}
	int gibs;

	/// <summary> Green-white sparks off the battery. </summary>
	static void Sparks( Vector3 at, int count )
	{
		for ( var i = 0; i < count; i++ )
			GpuFx.SandPuff( at + Rng.InSphere( 0.1f ), Rng.InSphere( 1f ) * 4f + Vector3.Up, i % 3 == 0 ? new Color( 1f, 1f, 0.85f ) : new Color( 0.45f, 1f, 0.4f ), Rng.Float( 0.6f, 1.2f ), Rng.Float( 0.15f, 0.35f ) );
	}

	protected override void OnDied()
	{
		RaiseKilled();
		Sfx.Play( "shrimp_whistle", GlobalPosition, 0.8f, 0.6f );
		GoreBurst( body.GlobalPosition, 1.1f );
		TrashBits.Spill( GetTree().CurrentScene, body.GlobalPosition, lastShotDirection, TrashBits.Kind.Battery, TrashBits.Kind.BottleCap, TrashBits.Kind.Can );
		QueueFree();
	}
}

/// <summary>
/// A pistol shrimp's cavitation bubble: a small bright bubble that flies very fast with a glowing streak, hurts the
/// player it reaches and pops on the world. The flash bubble (issue #56) is big, slow and green-white, can be shot out
/// of the air (<see cref="ShrimpBubbleBody"/>), and pops with a flash: each machine flashes its own robot by how close
/// and how square on it was (<see cref="PlayerAfflictions.Flashed"/>), so a joiner's copy flashes its joiner too.
/// </summary>
public partial class ShrimpBubble : Node3D
{
	public const float Speed = 38f, FlashSpeed = 13f, Range = 30f, HitRadius = 0.7f /* 12/6: was 0.6 */, FlashHitRadius = 0.8f;
	/// <summary> The flash reaches this far, full strength inside `FlashFull`. </summary>
	public const float FlashRange = 10f, FlashFull = 3f;
	public static int FlashPops, FlashesShot;
	/// <summary> Tests: the strength the local robot was last flashed at. </summary>
	public static float LastFlash;
	Vector3 dir;
	float damage, travelled, age;
	bool flash, popped;
	Node3D owner;
	MeshInstance3D streak;
	Node3D ball;
	OmniLight3D light;

	public static ShrimpBubble Fire( Node parent, Vector3 from, Vector3 dir, float damage, Node3D owner, bool flash = false )
	{
		var b = new ShrimpBubble { Name = flash ? "Shrimp Flash Bubble" : "Shrimp Bubble", dir = dir, damage = damage, owner = owner, flash = flash };
		parent.AddChild( b );
		b.GlobalPosition = from;
		b.GlobalBasis = Shapes.LookAt( dir );
		if ( flash )
		{
			b.ball = new Node3D { Name = "Ball" };
			b.AddChild( b.ball );
			SmoothKit.Ball( b.ball, Vector3.Zero, Vector3.One * 0.5f, Sculpt.Glow( new Color( 0.8f, 1f, 0.85f ), 3f ), null, "Bubble" );
			SmoothKit.Ball( b.ball, Vector3.Zero, Vector3.One * 0.3f, Sculpt.Glow( new Color( 0.4f, 1f, 0.45f ), 6f ), null, "Core" );
			b.light = new OmniLight3D { LightColor = new Color( 0.6f, 1f, 0.6f ), LightEnergy = 2.5f, OmniRange = 5f, ShadowEnabled = false };
			b.AddChild( b.light );
			var shell = new ShrimpBubbleBody { Name = "Bubble Body", Bubble = b, CollisionLayer = Layers.Creature, CollisionMask = 0 };
			shell.AddChild( new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.4f } } );
			b.AddChild( shell );
			return b;
		}
		var glow = Sculpt.Glow( new Color( 0.75f, 0.95f, 1f ), 4f );
		// Drawn to its hit size (12/6: grown with `HitRadius`; 0.16 was drawn for 0.6).
		var grow = HitRadius / 0.6f;
		SmoothKit.Ball( b, Vector3.Zero, Vector3.One * 0.16f * grow, glow, null, "Bubble" );
		b.streak = Sculpt.Limb( b, Vector3.Zero, new Vector3( 0f, 0f, 1.4f * grow ), 0.05f * grow, 0.005f, Sculpt.Glow( new Color( 0.6f, 0.9f, 1f ), 2.5f ), "Streak" );
		b.AddChild( new OmniLight3D { LightColor = new Color( 0.7f, 0.9f, 1f ), LightEnergy = 1.5f, OmniRange = 3f, ShadowEnabled = false } );
		return b;
	}

	public override void _Process( double delta )
	{
		if ( popped ) return;
		var dt = MathF.Min( (float)delta, 0.05f );
		age += dt;
		var speed = flash ? FlashSpeed : Speed;
		var radius = flash ? FlashHitRadius : HitRadius;
		var step = speed * dt;
		var next = GlobalPosition + dir * step;
		var wall = Trace.Ray( this, GlobalPosition, next, Layers.World );
		if ( flash )
		{
			// It wobbles and throbs brighter as it goes.
			ball.Scale = new Vector3( 1f + MathF.Sin( age * 17f ) * 0.08f, 1f + MathF.Sin( age * 13f + 1f ) * 0.08f, 1f + MathF.Cos( age * 15f ) * 0.08f );
			light.LightEnergy = 2.5f + MathF.Sin( age * 20f ) * 0.8f + age * 1.5f;
		}
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive ) continue;
			var chest = p.RealPosition + Vector3.Up * 1.1f;
			var along = MathX.Clamp( (chest - GlobalPosition).Dot( dir ), 0f, step );
			if ( (GlobalPosition + dir * along).DistanceTo( chest ) > radius ) continue;
			if ( damage > 0f )
			{
				PistolShrimp.ShotHits++;
				p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = IsInstanceValid( owner ) ? owner : null, Position = chest, Origin = GlobalPosition } );
				p.Juice?.Shake( 0.35f );
			}
			// A joiner's copy (no damage) still pops on whoever it reaches, so the flash lands for them too.
			if ( damage > 0f || flash ) { Pop( GlobalPosition + dir * along ); return; }
		}
		travelled += step;
		if ( wall.Hit || travelled > Range ) { Pop( wall.Hit ? wall.HitPosition : next ); return; }
		GlobalPosition = next;
	}

	/// <summary> Shot out of the air: it pops where it is (far off, so the flash is weak). </summary>
	public void Shot( Node attacker )
	{
		if ( popped || !flash ) return;
		FlashesShot++;
		(attacker as PlayerController)?.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.AddPoints( 25 );
		Pop( GlobalPosition );
	}

	public bool Popped => popped;

	void Pop( Vector3 at )
	{
		if ( popped ) return;
		popped = true;
		if ( flash ) FlashPop( at );
		else
		{
			for ( var i = 0; i < 4; i++ ) GpuFx.SandPuff( at + Rng.InSphere( 0.2f ), Rng.InSphere( 1.5f ), new Color( 0.8f, 0.95f, 1f ), Rng.Float( 2f, 4f ), Rng.Float( 0.3f, 0.6f ) );
			Sfx.Play( "bubble_pop", at, 0.6f, Rng.Float( 1.4f, 1.8f ) );
		}
		QueueFree();
	}

	/// <summary> The flash: a bang, a burst of light, and the local robot flashed by how close and how square on it was. </summary>
	static void FlashPop( Vector3 at )
	{
		FlashPops++;
		Sfx.Play( "shrimp_flash", at, 1.2f, Rng.Float( 0.95f, 1.05f ) );
		for ( var i = 0; i < 10; i++ ) GpuFx.SandPuff( at + Rng.InSphere( 0.3f ), Rng.InSphere( 1f ) * 3f, i % 2 == 0 ? new Color( 1f, 1f, 0.95f ) : new Color( 0.5f, 1f, 0.5f ), Rng.Float( 2f, 5f ), Rng.Float( 0.2f, 0.5f ) );
		SeaStir.Push( at, 2.5f, 0.4f );
		var me = PlayerSurvivor.Local;
		if ( me is null || !me.IsAlive || me.Afflictions is not { } af ) return;
		var eye = me.RealPosition + Vector3.Up * 1.5f;
		var cam = me.GetViewport()?.GetCamera3D();
		var d = eye.DistanceTo( at );
		if ( d > FlashRange ) return;
		var near = 1f - MathX.Clamp( (d - FlashFull) / (FlashRange - FlashFull), 0f, 1f );
		if ( cam is not null ) eye = cam.GlobalPosition;
		var look = cam is not null ? -cam.GlobalBasis.Z : Vector3.Forward;
		var toward = (at - eye).SafeNormal();
		// Square on is full; side on is about half; looking away is just a flicker.
		var facing = MathX.Clamp( (look.Dot( toward ) + 0.3f) / 1.3f, 0f, 1f );
		var strength = near * MathX.Lerp( 0.15f, 1f, facing );
		if ( d < 1.2f ) strength = MathF.Max( strength, 0.6f );   // right in your face: no looking away from that
		LastFlash = strength;
		af.Flashed( strength );
	}
}

/// <summary> A flash bubble's shootable body (on the creature layer, so shots stop on it): one hit pops it. </summary>
public partial class ShrimpBubbleBody : StaticBody3D, IShootable
{
	public ShrimpBubble Bubble;
	public Node ShotOwner => this;
	public bool IsDead => Bubble is null || !IsInstanceValid( Bubble ) || Bubble.Popped;
	public void ReceiveShot( float damage, Node3D hitPart, Vector3 direction, Vector3 position, Vector3 origin, Node attacker, bool scoreHit )
	{
		if ( IsDead ) return;
		Bubble.Shot( attacker );
	}
}
