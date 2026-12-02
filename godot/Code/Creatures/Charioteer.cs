using Godot;

/// <summary>
/// The Charioteer (user's design, Atlantis only, one at a time): a crab in a Greek helmet driving a gold chariot pulled by
/// two seahorses. Built in code (`CharioteerLook.cs`).
/// - Chariot Charge: it lines up (the seahorses paw, a strip glows on the sand, the aim locks), then thunders along the
///   line; a player it runs into takes `ChargeDamage` and is knocked flying (user's ask). Into a wall it crashes, dazed.
/// - Whip Crack: a player within `WhipRange` is lashed and pulled in.
/// - Victory Lap: after a hit it circles and gloats (a line over it), taking `VictoryMultiplier`.
/// Each seahorse (parts 2, 3) cut loose by `HorseShare` of its health swims off; with both gone the chariot crashes and
/// the crab fights on foot (`OnFootMultiplier`). The chariot (4) is armour; the head and eyes (0) are the weak spot.
/// </summary>
public partial class Charioteer : Creature
{
	public static readonly List<Charioteer> All = new();
	public override string Voice => "chariot_neigh";
	public override bool WeakSpot( int index ) => index == 0;
	public override bool Pullable => false;

	public float DriveSpeed = 5.5f, ChargeSpeed = 16f, ChargeLength = 22f, ChargeDamage = 34f, ChargeKnock = 15f, ChargeHitRadius = 1.7f;
	public float LineUpTime = 1.1f, LockBefore = 0.3f, ChargeCooldown = 4.5f, ChargeMin = 6f, ChargeMax = 26f;
	public float WhipRange = 5.5f, WhipDamage = 14f, WhipPull = 8f, WhipWindup = 0.45f, WhipCooldown = 2.6f;
	public float PinchRange = 2.2f, PinchDamage = 16f, FootSpeed = 3.6f;
	public float VictoryTime = 2.4f, VictoryMultiplier = 1.25f, DazedTime = 1.8f, DazedMultiplier = 1.5f, CrashTime = 1.3f;
	public float HorseShare = 0.18f, OnFootMultiplier = 1.35f, ArmourScale = 0.4f, HeadMultiplier = 1.75f;

	/// <summary> Tests: what it has done. </summary>
	public static int Charges, ChargeHits, Crashes, Whips, WhipHits, HorsesLost, Victories, Pinches;

	public enum Act { Drive, LineUp, Charge, Whip, Victory, Dazed, Crash, OnFoot, Pinch }
	Act act = Act.Drive;
	TimeSince sinceAct, sinceCharge = 99f, sinceWhip = 99f;
	Vector3 aim, chargeDir = Vector3.Forward;
	float charged;
	bool hitThisCharge, struck;
	readonly bool[] horseGone = new bool[2];
	readonly float[] horseDamage = new float[2];
	NavAgent agent;

	public Act Doing => act;
	public bool HorseGone( int side ) => horseGone[side];
	public bool OnFoot => horseGone[0] && horseGone[1];
	public Vector3 ChargeDirection => chargeDir;

	public static Charioteer Spawn( Node parent, Vector3 position, float maxHealth ) =>
		Place( new Charioteer { Name = "Charioteer" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Setup()
	{
		BeginSetup( 2000f );
		agent = new NavAgent( this ) { Acceleration = 10f, MaxSpeed = DriveSpeed };
		var down = Trace.Ray( this, GlobalPosition + Vector3.Up * 1f, GlobalPosition + Vector3.Down * 60f, Layers.World );
		if ( down.Hit ) GlobalPosition = down.HitPosition;
		agent.Snap();
		sinceCharge = Rng.Float( 0f, ChargeCooldown * 0.5f );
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
	float HorsePower => OnFoot ? 0f : (horseGone[0] || horseGone[1]) ? 0.75f : 1f;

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
			case Act.Drive:
				Face( agent.Velocity.Flat().Length() > 0.5f ? agent.Velocity : to, 3.5f, dt );
				agent.MaxSpeed = DriveSpeed * HorsePower;
				aim = chest;
				if ( d < WhipRange && sinceWhip > WhipCooldown ) { Begin( Act.Whip ); break; }
				if ( d > ChargeMin && d < ChargeMax && sinceCharge > ChargeCooldown && ClearLine( to.SafeNormal(), MathF.Min( d, 10f ) ) ) { Begin( Act.LineUp ); break; }
				// Keeps a run-up off: drives round the player at about charge distance.
				var want = d < 9f ? prey.RealPosition - to.SafeNormal() * 12f + to.SafeNormal().Cross( Vector3.Up ) * 6f : Approach( prey );
				agent.MoveTo( Nav.Closest( this, want ) );
				break;
			case Act.LineUp:
				agent.Stop();
				if ( a < LineUpTime - LockBefore ) { aim = chest; chargeDir = to.SafeNormal(); }
				Face( chargeDir, 5f, dt );
				if ( a >= LineUpTime ) Begin( Act.Charge );
				break;
			case Act.Charge:
				agent.Stop();
				ChargeStep( dt );
				break;
			case Act.Whip:
				agent.Stop();
				Face( to, 6f, dt );
				if ( !struck && a >= WhipWindup ) Crack();
				if ( a >= WhipWindup + 0.5f ) Begin( OnFoot ? Act.OnFoot : Act.Drive );
				break;
			case Act.Victory:
				// A lap of honour: it circles where it stands.
				agent.MaxSpeed = DriveSpeed * 0.8f * HorsePower;
				var round = GlobalPosition + Ahead.Rotated( Vector3.Up, 0.9f ) * 4f;
				agent.MoveTo( Nav.Closest( this, round ) );
				Face( agent.Velocity.Flat().Length() > 0.3f ? agent.Velocity : Ahead, 3f, dt );
				if ( a >= VictoryTime ) Begin( Act.Drive );
				break;
			case Act.Dazed:
				agent.Stop();
				if ( a >= DazedTime ) Begin( OnFoot ? Act.OnFoot : Act.Drive );
				break;
			case Act.Crash:
				agent.Stop();
				if ( a >= CrashTime ) Begin( Act.OnFoot );
				break;
			case Act.OnFoot:
				Face( to, 5f, dt );
				agent.MaxSpeed = FootSpeed;
				aim = chest;
				if ( d < PinchRange ) { Begin( Act.Pinch ); break; }
				if ( d < WhipRange && d > PinchRange + 0.5f && sinceWhip > WhipCooldown ) { Begin( Act.Whip ); break; }
				agent.MoveTo( d > 4f ? Approach( prey ) : prey.RealPosition );
				break;
			case Act.Pinch:
				agent.Stop();
				Face( to, 8f, dt );
				if ( !struck && a >= 0.35f ) Pinch();
				if ( a >= 0.9f ) Begin( Act.OnFoot );
				break;
		}
		agent.Update( dt );
	}

	/// <summary> Is the ground open along a line from here (no rock or wall in the first stretch)? </summary>
	bool ClearLine( Vector3 dir, float length )
	{
		var from = GlobalPosition + Vector3.Up * 0.9f;
		if ( Trace.Ray( this, from, from + dir * length, Layers.World ).Hit ) return false;
		var end = GlobalPosition + dir * length;
		return Nav.Closest( this, end ).Flat().DistanceTo( end.Flat() ) < 1f;
	}

	/// <summary> One frame of the charge along the locked line: runs players down, crashes into walls. </summary>
	void ChargeStep( float dt )
	{
		var speed = ChargeSpeed * MathF.Max( 0.6f, HorsePower );
		var step = speed * dt;
		var from = GlobalPosition;
		var next = from + chargeDir * step;
		GlobalBasis = Shapes.LookAt( chargeDir );
		HitPlayers( from, step );
		var chestFrom = from + Vector3.Up * 0.9f;
		var wall = Trace.Ray( this, chestFrom, chestFrom + chargeDir * (step + 1.6f), Layers.World ).Hit;
		var onMesh = Nav.Closest( this, next );
		var off = onMesh.Flat().DistanceTo( next.Flat() ) > 0.8f;
		if ( wall || off )
		{
			Crashes++;
			Sfx.Play( "chariot_crash", GlobalPosition + Vector3.Up, 1f );
			foreach ( var p in PlayerSurvivor.All ) if ( p.RealPosition.DistanceTo( GlobalPosition ) < 10f ) p.Juice?.Shake( 0.5f );
			for ( var i = 0; i < 8; i++ ) GpuFx.SandPuff( GlobalPosition + Ahead * 1.5f + Rng.InSphere( 0.8f ), Rng.InSphere( 3f ) + Vector3.Up, new Color( 0.85f, 0.8f, 0.65f ), Rng.Float( 3f, 5f ), Rng.Float( 0.5f, 1f ) );
			Begin( Act.Dazed );
			return;
		}
		agent.SetAgentPosition( next );
		charged += step;
		if ( charged > 1f && (int)(charged / 3f) != (int)((charged - step) / 3f) )
			GpuFx.SandPuff( GlobalPosition - chargeDir * 1.2f + Rng.InSphere( 0.5f ), -chargeDir * 2f + Vector3.Up * 1.5f, new Color( 0.85f, 0.8f, 0.65f ), Rng.Float( 3f, 5f ), 0.8f );
		SeaStir.Push( GlobalPosition, 1.5f, 0.2f );
		if ( charged >= ChargeLength ) Begin( hitThisCharge ? Act.Victory : Act.Drive );
	}

	void HitPlayers( Vector3 from, float step )
	{
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var rel = (p.RealPosition - from).Flat();
			var along = rel.Dot( chargeDir );
			if ( along < -1f || along > 2.6f + step ) continue;   // the horses run ahead of the chariot
			if ( (rel - chargeDir * along).Length() > ChargeHitRadius ) continue;
			if ( MathF.Abs( p.RealPosition.Y - from.Y ) > 2.5f ) continue;
			if ( hitPlayers.Contains( p ) ) continue;
			hitPlayers.Add( p );
			ChargeHits++;
			hitThisCharge = true;
			var side = rel - chargeDir * along;
			var away = (chargeDir * 1f + side.SafeNormal() * 0.6f).SafeNormal();
			p.Health?.OnDamage( new DamageInfo { Damage = ChargeDamage, Attacker = this, Position = p.RealPosition + Vector3.Up * 1.1f, Origin = from } );
			NetPlayer.Push( c, away * ChargeKnock + Vector3.Up * 6f );
			p.Juice?.Shake( 0.9f );
			Sfx.Play( "chariot_crash", p.RealPosition + Vector3.Up, 0.7f, 1.3f );
		}
	}
	readonly List<PlayerSurvivor> hitPlayers = new();

	/// <summary> The whip cracks: a player in reach in front is lashed and pulled in. </summary>
	void Crack()
	{
		struck = true;
		whipKick = 1f;
		var tip = GlobalPosition + Ahead * WhipRange * 0.8f + Vector3.Up * 1.2f;
		Sfx.Play( "chariot_whip", tip, 1f, Rng.Float( 0.92f, 1.1f ) );
		MantisFlash.Spawn( GetTree().CurrentScene, tip, 0.6f );
		if ( Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var off = (p.RealPosition - GlobalPosition).Flat();
			if ( off.Length() > WhipRange + 0.5f || off.SafeNormal().Dot( Ahead ) < 0.4f ) continue;
			WhipHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = WhipDamage, Attacker = this, Position = p.RealPosition + Vector3.Up * 1.1f, Origin = tip } );
			NetPlayer.Push( c, -off.SafeNormal() * WhipPull + Vector3.Up * 2f );
			p.Juice?.Shake( 0.4f );
		}
	}

	/// <summary> On foot: a claw pinch. </summary>
	void Pinch()
	{
		struck = true;
		pinchKick = 1f;
		Sfx.Play( "mantis_block", GlobalPosition + Vector3.Up * 0.5f, 0.8f, 0.7f );
		if ( Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var off = (p.RealPosition - GlobalPosition).Flat();
			if ( off.Length() > PinchRange + 0.4f || (off.Length() > 0.5f && off.SafeNormal().Dot( Ahead ) < 0.3f) ) continue;
			Pinches++;
			p.Health?.OnDamage( new DamageInfo { Damage = PinchDamage, Attacker = this, Position = p.RealPosition + Vector3.Up * 1.1f, Origin = GlobalPosition } );
			NetPlayer.Push( c, off.SafeNormal() * 3f + Vector3.Up );
			p.Juice?.Shake( 0.35f );
		}
	}

	void Begin( Act next )
	{
		act = next;
		sinceAct = 0f;
		struck = false;
		switch ( next )
		{
			case Act.LineUp:
				Sfx.Play( "chariot_horn", GlobalPosition + Vector3.Up * 1.5f, 1f );
				Sfx.Play( "chariot_neigh", GlobalPosition + Ahead * 2f + Vector3.Up, 0.8f, Rng.Float( 0.9f, 1.1f ) );
				break;
			case Act.Charge:
				Charges++;
				sinceCharge = 0f;
				charged = 0f;
				hitThisCharge = false;
				hitPlayers.Clear();
				Sfx.Play( "chariot_hooves", GlobalPosition + Vector3.Up, 1f );
				break;
			case Act.Whip: Whips++; sinceWhip = 0f; break;
			case Act.Victory:
				Victories++;
				ShowVictory();
				Sfx.Play( "mantis_cheer", GlobalPosition + Vector3.Up, 0.7f, 1.1f );
				break;
			case Act.Crash:
				Sfx.Play( "chariot_crash", GlobalPosition + Vector3.Up, 1.1f, 0.85f );
				ThrowChariot();
				break;
		}
	}

	/// <summary> Tests and the dev menu: start a move now. </summary>
	public void Force( Act next )
	{
		if ( PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } p )
		{
			aim = p.RealPosition + Vector3.Up * 1.1f;
			var to = (p.RealPosition - GlobalPosition).Flat();
			if ( !to.IsNearlyZero() ) chargeDir = to.SafeNormal();
		}
		if ( OnFoot && next is Act.LineUp or Act.Charge or Act.Victory or Act.Drive ) next = Act.OnFoot;
		Begin( next );
	}

	// ---- Online ----

	void PuppetMoves()
	{
		var a = (float)sinceAct;
		if ( act == Act.Whip && !struck && a >= WhipWindup ) Crack();
		if ( act == Act.Pinch && !struck && a >= 0.35f ) Pinch();
	}

	protected override void PuppetMoved( Vector3 velocity ) => puppetSpeed = velocity.Flat().Length();
	float puppetSpeed;

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( aim.X ); s.Add( aim.Y ); s.Add( aim.Z );
		s.Add( chargeDir.X ); s.Add( chargeDir.Z );
		s.Add( horseGone[0] ? 1f : 0f ); s.Add( horseGone[1] ? 1f : 0f );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 9 ) return;
		var next = (Act)(int)s[0];
		aim = new Vector3( s[2], s[3], s[4] );
		chargeDir = new Vector3( s[5], 0f, s[6] ).SafeNormal();
		for ( var side = 0; side < 2; side++ ) if ( s[7 + side] > 0.5f && !horseGone[side] ) CutHorse( side );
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
		var scale = index switch { 0 => HeadMultiplier, 4 => ArmourScale, _ => 1f };
		if ( index is 2 or 3 && horseGone[index - 2] ) scale = 1f;   // a shot through the empty traces lands on the crab
		if ( OnFoot ) scale *= OnFootMultiplier;
		if ( act == Act.Victory ) scale *= VictoryMultiplier;
		if ( act == Act.Dazed ) scale *= DazedMultiplier;
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = damage * scale, Position = position, Origin = origin, Attacker = shooter } );
		if ( index is 2 or 3 && !Puppet && !IsDead )
		{
			var side = index - 2;
			if ( !horseGone[side] )
			{
				horseDamage[side] += damage * scale;
				if ( horseDamage[side] >= health.MaxHealth * HorseShare ) CutHorse( side );
			}
		}
		if ( index == 4 && armourSound > 0.1f ) { armourSound = 0f; Sfx.Play( "mantis_block", position, 0.45f, Rng.Float( 1.3f, 1.6f ) ); }
		if ( gibs++ % 2 == 0 ) GibKit.Chips( Gibs, position, -direction, direction, 0.07f, 1, 0.5f );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, index == 0, scoreHit );
	}
	int gibs;
	TimeSince armourSound;

	/// <summary> A seahorse is cut loose: it swims off. With both gone the chariot crashes. </summary>
	void CutHorse( int side )
	{
		if ( horseGone[side] ) return;
		horseGone[side] = true;
		HorsesLost++;
		Sfx.Play( "chariot_neigh", HorseAt( side ), 1f, 1.25f );
		LooseHorse( side );
		if ( OnFoot && !Puppet && !IsDead ) Begin( Act.Crash );
	}

	protected override void OnDied()
	{
		RaiseKilled();
		Sfx.Play( "chariot_crash", GlobalPosition, 0.9f, 0.7f );
		for ( var side = 0; side < 2; side++ ) if ( !horseGone[side] ) { horseGone[side] = true; LooseHorse( side ); }
		if ( chariot is not null && IsInstanceValid( chariot ) && chariot.Visible ) ThrowChariot();
		GibKit.Burst( Gibs, crab.GlobalPosition, lastShotDirection, 0.3f, 12, 0.5f );
		QueueFree();
	}
}
