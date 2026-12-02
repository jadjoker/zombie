using Godot;

/// <summary>
/// The Philosopher Squid (user's design, Atlantis only, one at a time): a purple squid in a toga and laurel wreath with
/// gold spectacles and a tentacle beard, reading a scroll. It hovers 3 to 5 m up and keeps 10 to 16 m off, jetting away
/// from anyone who gets close. Built in code (`PhilosopherSquidLook.cs`).
/// - The Question: a "?" hangs off to the side of a player's view. Look at it for `AnswerTime` to answer it; left
///   unanswered for `QuestionTime` it hurts (`QuestionDamage`), slows (the Slow curse) and shakes the view.
/// - Scroll Volley: three `InkScroll`s lobbed in arcs (`ScrollDamage` each and ink).
/// - Eureka!: a bulb lights over its head for `EurekaTime`; `EurekaShare` of its health shot into the bulb (part 3) pops it
///   and it is dazed (`EurekaMultiplier`); otherwise every enemy within `EurekaRange` heals `EurekaHeal` of its health.
/// The eyes (2) and head (0) are weak spots; the scroll (4) is half armour.
/// </summary>
public partial class PhilosopherSquid : Creature
{
	public static readonly List<PhilosopherSquid> All = new();
	public override string Voice => "squid_hmm";
	public override bool WeakSpot( int index ) => index is 0 or 2;

	public float HoverMin = 3f, HoverMax = 5f, KeepMin = 10f, KeepMax = 16f, SwimSpeed = 4.2f, JetSpeed = 13f, JetRange = 6f, JetTime = 0.7f;
	public float QuestionTime = 4f, AnswerTime = 1.1f, AnswerCone = 16f, QuestionSide = 60f, QuestionReach = 4.5f, QuestionDamage = 22f;
	public float ScrollGap = 0.4f, ScrollDamage = 16f, ScrollSpeed = 15f;
	public float EurekaTime = 1.6f, EurekaShare = 0.04f, EurekaHeal = 0.15f, EurekaRange = 18f, EurekaMultiplier = 1.5f, StunTime = 2f;
	/// <summary> Playtest 12/2: run at it and it only ever backed off. Now its jet takes it up to `HighHover` and back, and
	/// from up there it throws a volley at once; for `HighTime` after a jet it stands and fights instead of jetting again. </summary>
	public float HighHover = 8.5f, HighTime = 4f;
	public float MoveGapMin = 2f, MoveGapMax = 3.2f, EyeMultiplier = 2f, HeadMultiplier = 1.4f, ScrollArmour = 0.5f;
	public const int ScrollCount = 3;

	/// <summary> Tests: what it has done. </summary>
	public static int Questions, Answered, Unanswered, ScrollsThrown, ScrollHits, Eurekas, EurekaHeals, EurekaPops, Jets;

	public enum Act { Drift, Question, Scrolls, Eureka, Stunned, Jet }
	Act act = Act.Drift;
	TimeSince sinceAct, sinceMove, sinceJet = 99f;
	float baseHover = 4f;
	float moveGap = 2.5f, hover = 4f, orbit = 1f, answered, eurekaDamage;
	int thrown;
	bool struck;
	Vector3 aim, questionAt, jetDir, velocity;
	PlayerSurvivor questioned;

	public Act Doing => act;
	public Vector3 QuestionAt => questionAt;
	public float AnswerProgress => answered / AnswerTime;

	public static PhilosopherSquid Spawn( Node parent, Vector3 position, float maxHealth ) =>
		Place( new PhilosopherSquid { Name = "Philosopher Squid" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Setup()
	{
		BeginSetup( 900f );
		hover = baseHover = Rng.Float( HoverMin, HoverMax );
		orbit = Rng.Float( 0f, 1f ) < 0.5f ? -1f : 1f;
		moveGap = Rng.Float( MoveGapMin, MoveGapMax );
		var floor = Sculpt.FloorBelow( this, GlobalPosition + Vector3.Up * 2f, 60f );
		GlobalPosition = GlobalPosition with { Y = MathF.Max( GlobalPosition.Y, floor + hover ) };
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
		if ( prey is null ) { Swim( GlobalPosition, dt, 0f ); return; }
		var to = (prey.RealPosition - GlobalPosition).Flat();
		var d = to.Length();
		aim = prey.RealPosition + Vector3.Up * 1.1f;
		Face( to, 3f, dt );
		// Too close: it jets up and back, breaking off a Question or a volley too, then fights from up high for a while.
		var high = sinceJet < HighTime;
		if ( !high ) hover = baseHover;
		if ( !high && d < JetRange && act is Act.Drift or Act.Question or Act.Scrolls ) { Begin( Act.Jet ); return; }
		switch ( act )
		{
			case Act.Drift:
				Swim( Keep( prey ), dt, SwimSpeed );
				if ( sinceMove > (high ? moveGap * 0.4f : moveGap) ) PickMove( prey, d );
				break;
			case Act.Question:
				Swim( Keep( prey ), dt, SwimSpeed * 0.4f );
				AskStep( dt );
				break;
			case Act.Scrolls:
				Swim( Keep( prey ), dt, SwimSpeed * 0.3f );
				if ( thrown < ScrollCount && a >= 0.35f + thrown * ScrollGap ) Throw();
				if ( a >= 0.35f + ScrollCount * ScrollGap + 0.3f ) Begin( Act.Drift );
				break;
			case Act.Eureka:
				Swim( GlobalPosition, dt, 0f );
				if ( a >= EurekaTime ) { Enlighten(); Begin( Act.Drift ); }
				break;
			case Act.Stunned:
				Swim( GlobalPosition + Vector3.Down * 0.5f, dt, 1f );
				if ( a >= StunTime ) Begin( Act.Drift );
				break;
			case Act.Jet:
				Swim( GlobalPosition + jetDir * 4f, dt, JetSpeed, 30f );
				if ( a >= JetTime ) Begin( Act.Scrolls );   // a counter from up high
				break;
		}
	}

	void PickMove( PlayerSurvivor prey, float d )
	{
		var roll = Rng.Float( 0f, 1f );
		var hurtFriends = Creature.Everyone.Any( c => c != this && CleanerWrasse.Treats( c ) && c.GlobalPosition.DistanceTo( GlobalPosition ) < EurekaRange && c.Health.Current < c.Health.MaxHealth * 0.8f );
		if ( hurtFriends && roll < 0.35f ) Begin( Act.Eureka );
		else if ( roll < 0.65f && SeenBy( prey ) ) Begin( Act.Question );
		else Begin( Act.Scrolls );
	}

	/// <summary> Where it wants to be: between `KeepMin` and `KeepMax` off the player, drifting round them, hovering. </summary>
	Vector3 Keep( PlayerSurvivor prey )
	{
		var from = (GlobalPosition - prey.RealPosition).Flat();
		var dist = MathX.Clamp( from.Length(), KeepMin, KeepMax );
		var dir = from.IsNearlyZero() ? Vector3.Forward : from.SafeNormal();
		dir = dir.Rotated( Vector3.Up, orbit * 0.25f );
		return prey.RealPosition + dir * dist;
	}

	/// <summary> Swims toward a spot at a speed, hovering `hover` over the floor (roofs too), kept in bounds. </summary>
	void Swim( Vector3 target, float dt, float speed, float accel = 6f )
	{
		var want = (target - GlobalPosition).Flat();
		var wanted = want.Length() > 0.3f ? want.SafeNormal() * MathF.Min( speed, want.Length() * 2f ) : Vector3.Zero;
		velocity = velocity.Flat().MoveToward( wanted, accel * dt );
		var next = GlobalPosition + velocity * dt;
		// Something solid ahead: rise over it instead.
		var chest = GlobalPosition + Vector3.Up * 0.5f;
		var blocked = !velocity.IsNearlyZero() && Trace.Ray( this, chest, chest + velocity.SafeNormal() * 1.5f, Layers.World ).Hit;
		var floor = Sculpt.FloorBelow( this, next + Vector3.Up * 2f, 40f );
		var height = floor + hover + MathF.Sin( (float)Clock.Now * 0.8f + orbit ) * 0.4f;
		if ( blocked ) { next = GlobalPosition with { Y = GlobalPosition.Y + 4f * dt }; height = MathF.Max( height, next.Y ); }
		next.Y = MathX.Lerp( next.Y, height, MathX.Clamp( dt * 2f, 0f, 1f ) );
		GlobalPosition = Sculpt.InBounds( next );
	}

	/// <summary> Can the player see it at all (a question from nowhere would be unfair)? </summary>
	bool SeenBy( PlayerSurvivor p )
	{
		var eye = p.RealPosition + Vector3.Up * 1.6f;
		return !Trace.Ray( this, eye, GlobalPosition + Vector3.Up * 1f, Layers.World ).Hit;
	}

	// ---- The Question ----

	/// <summary> Puts the "?" off to one side of the player's view, `QuestionSide` round, short of walls. </summary>
	void PlaceQuestion( PlayerSurvivor p )
	{
		questioned = p;
		var eye = p.RealPosition + Vector3.Up * 1.6f;
		var look = p.Controller is { } c ? c.EyeAngles.Forward.Flat().SafeNormal() : (GlobalPosition - p.RealPosition).Flat().SafeNormal();
		if ( look.IsNearlyZero() ) look = Vector3.Forward;
		var dir = look.Rotated( Vector3.Up, MathX.Rad( QuestionSide ) * (Rng.Float( 0f, 1f ) < 0.5f ? -1f : 1f) );
		var reach = QuestionReach;
		var wall = Trace.Ray( this, eye, eye + dir * reach, Layers.World );
		if ( wall.Hit ) reach = MathF.Max( 1.5f, eye.DistanceTo( wall.HitPosition ) - 0.5f );
		questionAt = eye + dir * reach + Vector3.Up * 0.5f;
		answered = 0f;
	}

	/// <summary> Is the player looking at the "?" (within `AnswerCone`, nothing solid between)? </summary>
	public bool LookingAtQuestion( PlayerSurvivor p )
	{
		if ( p?.Controller is not { } c ) return false;
		var eye = p.RealPosition + Vector3.Up * 1.6f;
		var to = questionAt - eye;
		if ( to.IsNearlyZero() ) return true;
		if ( c.EyeAngles.Forward.Dot( to.Normalized() ) < MathF.Cos( MathX.Rad( AnswerCone ) ) ) return false;
		return !Trace.Ray( this, eye, questionAt, Layers.World ).Hit;
	}

	void AskStep( float dt )
	{
		if ( questioned is null || !IsInstanceValid( questioned ) || !questioned.IsAlive ) { Begin( Act.Drift ); return; }
		if ( LookingAtQuestion( questioned ) ) answered += dt;
		if ( answered >= AnswerTime )
		{
			Answered++;
			Sfx.Play( "bubble_pop", questionAt, 1f, 1.2f );
			Sfx.Play( "squid_hmm", GlobalPosition + Vector3.Up, 0.8f, 0.85f );
			ShowAnswer();
			Begin( Act.Drift );
			return;
		}
		if ( sinceAct >= QuestionTime )
		{
			Unanswered++;
			var p = questioned;
			p.Health?.OnDamage( new DamageInfo { Damage = QuestionDamage, Attacker = this, Position = p.RealPosition + Vector3.Up * 1.6f, Origin = GlobalPosition } );
			p.Afflictions?.Cursed( PlayerAfflictions.Curse.Slow );
			p.Juice?.Shake( 0.6f );
			Sfx.Play( "squid_question", p.RealPosition + Vector3.Up * 1.6f, 1f, 0.7f );
			Begin( Act.Drift );
		}
	}

	// ---- Scrolls ----

	void Throw()
	{
		thrown++;
		ScrollsThrown++;
		scrollKick = 1f;
		var from = ScrollAt;
		Sfx.Play( "squid_scroll", from, 0.9f, Rng.Float( 0.9f, 1.15f ) );
		var target = aim + Rng.InSphere( 0.6f ).Flat() * (thrown - 1);
		InkScroll.Throw( GetTree().CurrentScene, from, target, ScrollSpeed, Puppet ? 0f : ScrollDamage, this );
	}

	// ---- Eureka ----

	void Enlighten()
	{
		Eurekas++;
		Sfx.Play( "squid_eureka", GlobalPosition + Vector3.Up * 2f, 1f );
		foreach ( var c in Creature.Everyone.ToList() )
		{
			if ( c == this || !CleanerWrasse.Treats( c ) ) continue;
			if ( c.GlobalPosition.DistanceTo( GlobalPosition ) > EurekaRange ) continue;
			c.Health.Heal( c.Health.MaxHealth * EurekaHeal );
			EurekaHeals++;
			GpuFx.SandPuff( c.GlobalPosition + Vector3.Up, Vector3.Up * 2f, new Color( 1f, 0.95f, 0.5f ), 2f, 0.8f );
		}
	}

	void Begin( Act next )
	{
		act = next;
		sinceAct = 0f;
		struck = false;
		if ( next != Act.Drift && next != Act.Jet && next != Act.Stunned ) { sinceMove = 0f; moveGap = Rng.Float( MoveGapMin, MoveGapMax ); }
		switch ( next )
		{
			case Act.Question:
				Questions++;
				if ( PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } p ) PlaceQuestion( p );
				Sfx.Play( "squid_question", GlobalPosition + Vector3.Up * 1.5f, 1f );
				break;
			case Act.Scrolls: thrown = 0; break;
			case Act.Eureka: eurekaDamage = 0f; Sfx.Play( "squid_hmm", GlobalPosition + Vector3.Up, 1f, 1.1f ); break;
			case Act.Stunned: Sfx.Play( "bubble_pop", BulbAt, 1f, 0.6f ); break;
			case Act.Jet:
				Jets++;
				sinceJet = 0f;
				hover = HighHover;
				var away = PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } q ? (GlobalPosition - q.RealPosition).Flat().SafeNormal() : -GlobalBasis.Z;
				jetDir = away.IsNearlyZero() ? Vector3.Forward : away.Rotated( Vector3.Up, Rng.Float( -0.5f, 0.5f ) );
				Sfx.Play( "bubble_blow", GlobalPosition, 0.8f, 0.7f );
				for ( var i = 0; i < 6; i++ ) GpuFx.SandPuff( GlobalPosition + Rng.InSphere( 0.5f ), -jetDir * 3f + Rng.InSphere( 1f ), new Color( 0.1f, 0.05f, 0.15f ), Rng.Float( 2f, 3.5f ), Rng.Float( 0.8f, 1.4f ) );
				break;
		}
		ShowBulb( next == Act.Eureka );
	}

	/// <summary> Tests and the dev menu: start a move now. </summary>
	public void Force( Act next )
	{
		if ( PlayerSurvivor.FindNearestAlive( GlobalPosition ) is { } p ) aim = p.RealPosition + Vector3.Up * 1.1f;
		sinceMove = 0f;
		Begin( next );
	}

	// ---- Online ----

	void PuppetMoves()
	{
		var a = (float)sinceAct;
		if ( act == Act.Scrolls && thrown < ScrollCount && a >= 0.35f + thrown * ScrollGap ) Throw();
	}

	public override void NetWrite( List<float> s )
	{
		s.Add( (int)act ); s.Add( (float)sinceAct ); s.Add( aim.X ); s.Add( aim.Y ); s.Add( aim.Z );
		s.Add( questionAt.X ); s.Add( questionAt.Y ); s.Add( questionAt.Z ); s.Add( answered );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 9 ) return;
		var next = (Act)(int)s[0];
		aim = new Vector3( s[2], s[3], s[4] );
		var changed = next != act;
		if ( changed ) { act = next; struck = false; if ( next == Act.Scrolls ) thrown = 0; ShowBulb( next == Act.Eureka ); }
		questionAt = new Vector3( s[5], s[6], s[7] );
		answered = s[8];
		NetTimer( ref sinceAct, s[1], changed );
	}

	// ---- Hits and death ----

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;
		if ( IsDead ) return;
		NoteShot( direction, position, origin );
		var scale = index switch { 0 => HeadMultiplier, 2 => EyeMultiplier, 4 => ScrollArmour, _ => 1f };
		if ( act == Act.Stunned ) scale *= EurekaMultiplier;
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = damage * scale, Position = position, Origin = origin, Attacker = shooter } );
		if ( index == 3 && act == Act.Eureka && !Puppet && !IsDead )
		{
			eurekaDamage += damage;
			if ( eurekaDamage >= health.MaxHealth * EurekaShare ) { EurekaPops++; Begin( Act.Stunned ); }
		}
		else if ( !Puppet && !IsDead && act == Act.Drift && shooter is not null && (shooter.RealPosition - GlobalPosition).Flat().Length() < JetRange ) Begin( Act.Jet );
		if ( gibs++ % 2 == 0 ) GibKit.Chips( Gibs, position, -direction, direction, 0.07f, 1, 0.5f );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, index is 0 or 2, scoreHit );
	}
	int gibs;

	protected override void OnDied()
	{
		RaiseKilled();
		Sfx.Play( "squid_hmm", GlobalPosition + Vector3.Up, 1f, 0.6f );
		DropScroll();
		GibKit.Burst( Gibs, GlobalPosition + Vector3.Up, lastShotDirection, 0.3f, 12, 0.5f );
		QueueFree();
	}
}

/// <summary> A scroll the Philosopher Squid lobs: arcs to where the player was, hits for damage and ink, or splats. </summary>
public partial class InkScroll : Node3D
{
	public const float Gravity = 9f, HitRadius = 0.85f, Life = 4f;
	Vector3 velocity;
	float damage, age;
	Node3D owner;

	public static void Throw( Node parent, Vector3 from, Vector3 target, float speed, float damage, Node3D owner )
	{
		var s = new InkScroll { Name = "Ink Scroll", damage = damage, owner = owner };
		parent.AddChild( s );
		s.GlobalPosition = from;
		var flat = (target - from).Flat();
		var t = MathX.Clamp( flat.Length() / speed, 0.35f, 1.6f );
		s.velocity = flat / t + Vector3.Up * ((target.Y - from.Y) / t + 0.5f * Gravity * t);
		var paper = Sculpt.Paint( new Color( 0.95f, 0.88f, 0.7f ), 0.8f );
		var wood = Sculpt.Paint( new Color( 0.45f, 0.28f, 0.15f ), 0.7f );
		SmoothKit.Tube( s, new Vector3( -0.22f, 0f, 0f ), new Vector3( 0.22f, 0f, 0f ), 0.07f, 0.07f, paper, "Scroll" );
		foreach ( var x in new[] { -0.26f, 0.26f } ) SmoothKit.Ball( s, new Vector3( x, 0f, 0f ), Vector3.One * 0.07f, wood, null, "Scroll End" );
		SmoothKit.Ball( s, new Vector3( 0f, 0.05f, 0f ), new Vector3( 0.12f, 0.04f, 0.12f ), Sculpt.Glow( new Color( 0.35f, 0.1f, 0.5f ), 1.5f ), null, "Ink Seal" );
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.05f );
		age += dt;
		var from = GlobalPosition;
		velocity += Vector3.Down * Gravity * dt;
		var next = from + velocity * dt;
		Rotation = new Vector3( age * 9f, age * 4f, 0f );
		if ( damage > 0f )
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( !p.IsAlive ) continue;
				var chest = p.RealPosition + Vector3.Up * 1.1f;
				if ( chest.DistanceTo( next ) > HitRadius && chest.DistanceTo( from ) > HitRadius ) continue;
				PhilosopherSquid.ScrollHits++;
				p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = IsInstanceValid( owner ) ? owner : null, Position = chest, Origin = from } );
				p.Afflictions?.Inked();
				p.Juice?.Shake( 0.3f );
				Splat( chest );
				return;
			}
		var wall = Trace.Ray( this, from, next, Layers.World );
		if ( wall.Hit || age > Life ) { Splat( wall.Hit ? wall.HitPosition : next ); return; }
		GlobalPosition = next;
	}

	void Splat( Vector3 at )
	{
		Sfx.Play( "goo_stick", at, 0.6f, 0.8f );
		for ( var i = 0; i < 6; i++ ) GpuFx.SandPuff( at + Rng.InSphere( 0.3f ), Rng.InSphere( 2f ), new Color( 0.12f, 0.05f, 0.2f ), Rng.Float( 1.5f, 2.5f ), Rng.Float( 0.5f, 1f ) );
		QueueFree();
	}
}
