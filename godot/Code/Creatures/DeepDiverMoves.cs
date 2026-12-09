using Godot;

/// <summary>
/// The Deep Diver's later moves (DeepDiverBrain.cs says when). Each is laid out in beats by time into the move, so the host and
/// joiners play the same thing from the act and its timer; only the host deals damage.
/// - Trawl (phase 2+, the net): the net dragged low through the sand in a wide arc, a wall of sand in front of it: jump it.
/// - Barge (the net arm gone): head down, a charge along a line, knocking players aside.
/// - Short Circuit (phase 2+): a hand plunged into the sand; lines of light run out along it (a warning), then arcs: jump.
/// - Specimen Release (phase 2+, players doing well): a jar off the belt smashed on the sand, crabs spill out.
/// - Leap (phase 3): a crouch, a jump high over the sea floor, a mark where it will land, a slam; chained when the players
///   are cruising, shorter on hurt legs.
/// - Grab (phase 3, the left hand): a lunge; a player caught is lifted up to its eye and squeezed. Mash jump to break free,
///   or teammates shoot the hand (<see cref="GrabFreeShare"/>), or take the arm off; held too long, thrown down.
/// - Ground Pound (a boot gone, or later phases): both fists up overhead and down into the sand; rings roll out.
/// </summary>
public partial class DeepDiver
{
	// Trawl.
	public float TrawlWindup = 1.1f, TrawlSwing = 1.7f, TrawlDamage = 28f, TrawlReach = 3f, TrawlHeight = 1.8f;
	// Barge.
	public float BargeTurn = 1.3f;
	public float BargeWindup = 0.9f, BargeRun = 1.8f, BargeSpeed = 12f, BargeDamage = 34f, BargeReach = 4.5f;
	// Short Circuit.
	public float ShortPlunge = 0.6f, ShortWarn = 1.1f, ShortDamage = 30f, ShortWidth = 1.4f, ShortLength = 40f, ShortClear = 1.1f;
	// Specimen Release.
	public float ReleaseSmash = 1.15f;
	public int AddCap = 5;
	// Leap.
	public float LeapCrouch = 0.65f, LeapAir = 1.25f, LeapRecover = 1f, LeapHeight = 16f, LeapRange = 30f, LeapDamage = 26f, LeapReach = 7f;
	// Grab.
	public float GrabReach = 1.1f, GrabCatch = 5.5f, GrabHold = 5f, GrabDps = 9f, GrabThrowDamage = 18f, GrabFreeShare = 0.015f;
	public int GrabMashes = 10;
	// Ground Pound.
	public float PoundHit = 1.15f, PoundDamage = 34f, PoundReach = 5.5f;

	public static int Trawls, TrawlHits, Barges, BargeHits, Shorts, ShortHits, Releases, AddsSpawned, Leaps, LeapHits, Grabs, Grabbed, GrabEscapes, GrabThrows, Pounds, PoundHits;

	readonly HashSet<PlayerSurvivor> hitOnce = new();
	TimeSince sinceRelease = 99f;
	readonly List<Node3D> adds = new();
	Vector3 bargeDir, leapFrom, leapTo;
	float hopStart;
	int leapsLeft, shortLines;
	/// <summary> The player in its hand, how many times they have mashed, the damage shot into the hand meanwhile. </summary>
	PlayerSurvivor grabbed;
	int grabMashes;
	float grabHurt, grabbedAt = -1f, nextSqueeze;
	const float SqueezeEvery = 0.6f;
	public PlayerSurvivor Grabbing => grabbed;
	/// <summary> Tests: how far the hand was from the target when it closed. </summary>
	public float GrabMissBy;
	/// <summary> The player this machine plays, when in a Deep Diver's hand (the HUD). </summary>
	public static DeepDiver LocalGrabber => All.FirstOrDefault( g => g.grabbed is not null && g.grabbed == PlayerSurvivor.Local );
	public int GrabMashCount => grabMashes;

	/// <summary> A shove that lifts a player off the sand (grounding would eat the upward part). </summary>
	public static void Knock( PlayerController c, Vector3 change )
	{
		if ( change.Y > 0.5f ) c.PreventGrounding( 0.25f );
		NetPlayer.Push( c, change );
	}

	int AddsAlive()
	{
		adds.RemoveAll( a => a is null || !IsInstanceValid( a ) || a is Creature { IsDead: true } );
		return adds.Count;
	}

	/// <summary> Which hand plunges and smashes: the left if it has one. </summary>
	int FreeHand => armGone[0] == 0 ? 0 : 1;

	/// <summary> Host: the later moves' thinking (their beats are shared). </summary>
	void ThinkMore( PlayerSurvivor prey, float dt, float a )
	{
		switch ( act )
		{
			case Act.Break:
				BreakBeats( a );
				if ( a >= BreakTime )
				{
					if ( Phase == 2 ) ConnectLine();
					Done();
				}
				break;
			case Act.Suffocate:
				if ( a < 1.6f ) { var back = Sculpt.InBounds( GlobalPosition - Forward * 1.1f * dt ); GlobalPosition = back with { Y = GroundAt( back ) }; }
				SuffocateBeats( a );
				if ( a >= SuffocateFor )
				{
					Air = Phase == 2 && !LineGone ? 0.55f : AirAfterGasp;
					if ( Phase == 2 && !LineGone && !LineOn && lineState == 0 ) ConnectLine();
					Done();
				}
				break;
			case Act.Trawl:
				if ( a < TrawlWindup ) { Face( prey, dt, 2.6f ); Close( prey, dt, 10f, 4f ); }
				TrawlBeats( a );
				if ( a >= TrawlWindup + TrawlSwing + 0.9f ) Done();
				break;
			case Act.Barge:
				if ( a < BargeWindup )
				{
					Face( prey, dt, 2.2f );
					if ( prey is not null ) bargeDir = (prey.RealPosition + prey.Controller.Velocity.Flat() * 0.4f - GlobalPosition).Flat().SafeNormal();
					if ( bargeDir == Vector3.Zero ) bargeDir = Forward;
				}
				else if ( a < BargeWindup + BargeRun )
				{
					// It steers after them as it runs, like a bull (playtest: a straight charge never hit anyone moving).
					if ( prey is not null && hitOnce.Count == 0 )
					{
						var want = (prey.RealPosition + prey.Controller.Velocity.Flat() * 0.3f - GlobalPosition).Flat().SafeNormal();
						var turn = MathX.Clamp( bargeDir.SignedAngleTo( want, Vector3.Up ), -BargeTurn * dt, BargeTurn * dt );
						if ( want != Vector3.Zero && bargeDir.Dot( want ) > -0.2f ) bargeDir = bargeDir.Rotated( Vector3.Up, turn ).Normalized();
					}
					Face( bargeDir, 6f, dt );
					var next = Sculpt.InBounds( GlobalPosition + bargeDir * BargeSpeed * Limp * dt );
					GlobalPosition = next with { Y = MathX.Lerp( GlobalPosition.Y, GroundAt( next ), 1f - MathF.Exp( -10f * dt ) ) };
					BargeHit();
				}
				BargeBeats( a );
				if ( a >= BargeWindup + BargeRun + 0.9f ) Done();
				break;
			case Act.Short:
				if ( a < ShortPlunge ) Face( prey, dt, 2f );
				ShortBeats( a );
				if ( a >= ShortPlunge + ShortWarn + ShortClear ) Done();
				break;
			case Act.Release:
				Face( prey, dt, 1.5f );
				ReleaseBeats( a );
				if ( a >= ReleaseSmash + 0.9f ) Done();
				break;
			case Act.Leap:
				LeapThink( prey, dt, a );
				break;
			case Act.Grab:
				GrabThink( prey, dt, a );
				break;
			case Act.Swipe:
				SwipeThink( prey, dt, a );
				break;
			case Act.Anchor:
				AnchorThink( prey, dt, a );
				break;
			case Act.Pound:
				if ( a < PoundHit - 0.3f ) { Face( prey, dt, 3f ); Close( prey, dt, 6.5f, 5f ); }
				PoundBeats( a );
				if ( a >= PoundHit + 1.2f ) Done();
				break;
		}
	}

	/// <summary> Joiners: the shared beats from the act and timer. </summary>
	void PuppetMore( float a )
	{
		switch ( act )
		{
			case Act.Break: BreakBeats( a ); break;
			case Act.Suffocate: SuffocateBeats( a ); break;
			case Act.Trawl: TrawlBeats( a ); break;
			case Act.Barge: BargeBeats( a ); break;
			case Act.Short: ShortBeats( a ); break;
			case Act.Release: ReleaseBeats( a ); break;
			case Act.Pound: PoundBeats( a ); break;
			case Act.Leap: LeapBeats( a - hopStart ); break;
			case Act.Grab: HoldGrabbed(); break;
			case Act.Swipe: SwipeBeats( a ); break;
			case Act.Anchor: AnchorBeats( a ); HoldGrabbed(); break;
		}
	}

	void StartMore( Act next )
	{
		hitOnce.Clear();
		HideAnchor();
		reelStart = -1f;
		roaredBreak = false;
		shortFired = false;
		if ( shortMesh is not null ) ShowShort( -1f, false );
		switch ( next )
		{
			case Act.Break:
				Say( Phase == 2 ? "THE DEEP DIVER IS BREAKING" : "THE DEEP DIVER IS DROWNING" );
				Sfx.Play( "hull_groan", ChestAt, 1.8f, 0.45f );
				Sfx.Play( "stomach_gurgle", PortholeAt, 1.4f, 0.6f );
				break;
			case Act.Suffocate:
				Say( "HE'S SUFFOCATING: SHOOT HIM NOW" );
				Sfx.Play( "stomach_gurgle", PortholeAt, 1.6f, 0.5f );
				Sfx.Play( "diver_hiss", PortholeAt, 1.4f, 0.6f );
				break;
			case Act.Trawl: Trawls++; Say( "HE'S TRAWLING: JUMP THE NET" ); Sfx.Play( "sword_swish", HoopAt, 1.2f, 0.35f ); break;
			case Act.Barge: Barges++; bargeDir = Forward; Sfx.Play( "hull_groan", ChestAt, 1.3f, 0.8f ); break;
			case Act.Short:
				Shorts++;
				shortLines = Math.Min( 6, 2 + Phase + (Pressure > 0.7f ? 1 : 0) );
				Say( "THE SAND IS LIVE: JUMP" );
				Sfx.Play( "beam_charge", GlobalPosition, 1.2f, 0.6f );
				break;
			case Act.Release: Releases++; sinceRelease = 0f; Say( "HE'S LETTING HIS SPECIMENS OUT" ); break;
			case Act.Leap:
				Leaps++;
				leapsLeft = Phase < 3 || legGone[0] == 2 || legGone[1] == 2 ? 1 : 1 + (Pressure > 0.35f ? 1 : 0) + (Pressure > 0.7f ? 1 : 0);
				hopStart = 0f;
				leapFrom = leapTo = GlobalPosition;
				break;
			case Act.Grab: Grabs++; grabbedAt = -1f; grabMashes = 0; grabHurt = 0f; Say( "HE WANTS A CLOSER LOOK" ); Sfx.Play( "octo_grab", HandAt( 0 ), 1f, 0.5f ); break;
			case Act.Pound: Pounds++; Sfx.Play( "hull_groan", ChestAt, 1.2f, 1f ); break;
			case Act.Swipe: Swipes++; break;
			case Act.Anchor: Anchors++; AnchorMissBy = 99f; Say( "ANCHOR: GET OUT OF ITS PATH" ); Sfx.Play( "hull_groan", ChestAt, 1f, 0.9f ); break;
		}
	}

	// ---- Trawl ----

	void TrawlBeats( float a )
	{
		if ( a < TrawlWindup || a >= TrawlWindup + TrawlSwing ) return;
		var hoop = HoopAt;
		var floor = hoop with { Y = GroundAt( hoop ) };
		// A wall of sand in front of the net.
		if ( Rng.Float() < 0.7f )
		{
			var out_ = (floor - GlobalPosition).Flat().SafeNormal();
			GpuFx.SandPuff( floor + Vector3.Up * 0.6f + Rng.InSphere( 1f ), out_ * Rng.Float( 3f, 7f ) + Vector3.Up * Rng.Float( 2f, 5f ), new Color( 0.55f, 0.52f, 0.42f ), Rng.Float( 40f, 70f ), Rng.Float( 1.2f, 2f ) );
		}
		if ( Rng.Float() < 0.12f ) Sfx.Play( "bubbles", floor, 0.8f, 0.6f );
		if ( Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted || hitOnce.Contains( p ) ) continue;
			// The wall is the whole net, from the hand down the pole to the hoop.
			if ( ToSegment( p.RealPosition with { Y = 0f }, HandAt( 1 ) with { Y = 0f }, hoop with { Y = 0f } ) > TrawlReach ) continue;
			if ( p.RealPosition.Y - GroundAt( p.RealPosition ) > TrawlHeight ) continue;
			hitOnce.Add( p );
			TrawlHits++;
			var out_ = (p.RealPosition - GlobalPosition).Flat().SafeNormal();
			var along = Vector3.Up.Cross( out_ );
			p.Health?.OnDamage( new DamageInfo { Damage = TrawlDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = floor } );
			Knock( c, -along * 9f + out_ * 5f + Vector3.Up * 5f );
			p.Juice?.Shake( 0.6f );
		}
	}

	// ---- Barge ----

	void BargeBeats( float a )
	{
		if ( a < BargeWindup || a >= BargeWindup + BargeRun ) return;
		if ( Rng.Float() < 0.6f )
		{
			var at = GlobalPosition + Rng.InSphere( 2.5f ).Flat();
			GpuFx.SandPuff( at + Vector3.Up * 0.5f, -bargeDir * Rng.Float( 2f, 5f ) + Vector3.Up * Rng.Float( 2f, 4f ), new Color( 0.55f, 0.52f, 0.42f ), Rng.Float( 40f, 70f ), Rng.Float( 1.2f, 2f ) );
		}
	}

	void BargeHit()
	{
		var front = GlobalPosition + bargeDir * 2.5f;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted || hitOnce.Contains( p ) ) continue;
			var off = (p.RealPosition - front).Flat();
			if ( off.Length() > BargeReach || p.RealPosition.Y - GlobalPosition.Y > 6f ) continue;
			hitOnce.Add( p );
			BargeHits++;
			var aside = Vector3.Up.Cross( bargeDir ) * MathF.Sign( off.Dot( Vector3.Up.Cross( bargeDir ) ) + 0.01f );
			p.Health?.OnDamage( new DamageInfo { Damage = BargeDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = front } );
			Knock( c, bargeDir * 10f + aside * 9f + Vector3.Up * 6f );
			p.Juice?.Shake( 0.8f );
			Sfx.Play( "kraken_slam", p.RealPosition, 1f, 1.1f );
		}
	}

	// ---- Short Circuit ----

	/// <summary> Where the hand goes into the sand. </summary>
	Vector3 ShortAt => (GlobalPosition + Forward * 5.5f + GlobalBasis.X * (FreeHand == 0 ? -2.4f : 2.4f)) with { Y = ground };

	/// <summary> The direction of line i: evenly round, the first at the target (aim). </summary>
	Vector3 ShortDir( int i )
	{
		var to = (aim - ShortAt).Flat().SafeNormal();
		if ( to == Vector3.Zero ) to = Forward;
		return to.Rotated( Vector3.Up, i * MathF.Tau / shortLines );
	}

	MeshInstance3D[] shortMesh;
	StandardMaterial3D shortMat;

	void ShortBeats( float a )
	{
		var fire = ShortPlunge + ShortWarn;
		if ( a < ShortPlunge ) { ShowShort( 0f, false ); return; }
		if ( !struck )
		{
			struck = true;
			var at = ShortAt;
			Sfx.Play( "kraken_slam", at, 1f, 1.3f );
			SeaStir.Blast( at, 0.8f );
			DiverVent.Sparkle( at + Vector3.Up, Vector3.Up, 18 );
		}
		if ( a < fire ) { ShowShort( Seg( a, ShortPlunge, fire ), false ); return; }
		if ( shortFired ) { ShowShort( 1f, a < fire + 0.35f ); if ( a >= fire + 0.35f ) ShowShort( -1f, false ); return; }
		shortFired = true;
		ShowShort( 1f, true );
		var from = ShortAt;
		Sfx.Play( "eel_discharge", from, 1.6f, 0.6f );
		Sfx.Play( "fry_sizzle", from, 1.2f, 0.8f );
		for ( var i = 0; i < shortLines; i++ )
			for ( var k = 1; k <= 6; k++ )
			{
				var p = from + ShortDir( i ) * (ShortLength * k / 6f);
				DiverVent.Sparkle( p with { Y = GroundAt( p ) + 0.3f }, Vector3.Up, 4 );
			}
		if ( Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
			if ( p.RealPosition.Y - GroundAt( p.RealPosition ) > 1.2f ) continue;
			var off = (p.RealPosition - from).Flat();
			var on = false;
			for ( var i = 0; i < shortLines && !on; i++ )
			{
				var dir = ShortDir( i );
				var along = off.Dot( dir );
				if ( along < 0f || along > ShortLength ) continue;
				on = (off - dir * along).Length() < ShortWidth;
			}
			if ( !on ) continue;
			ShortHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = ShortDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = from } );
			Knock( c, Vector3.Up * 6f );
			p.Juice?.Shake( 0.5f );
		}
	}
	bool shortFired;

	/// <summary> The lines on the sand: warn 0 to 1 (thin and flickering, growing out), or the discharge (wide, white). Below 0 hides them. </summary>
	void ShowShort( float warn, bool live )
	{
		if ( warn < 0f || shortLines == 0 )
		{
			if ( shortMesh is not null ) foreach ( var m in shortMesh ) if ( IsInstanceValid( m ) ) m.Visible = false;
			return;
		}
		if ( shortMesh is null )
		{
			shortMat = Sculpt.Glow( new Color( 0.55f, 0.95f, 1f ), 3f );
			// The same kind of material as the jar's landing ring (its shader is already warm).
			shortMat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
			shortMat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
			shortMesh = new MeshInstance3D[6];
			var box = new BoxMesh { Size = Vector3.One };
			for ( var i = 0; i < 6; i++ )
			{
				shortMesh[i] = new MeshInstance3D { Name = "Short Line", Mesh = box, MaterialOverride = shortMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
				GetTree().CurrentScene.AddChild( shortMesh[i] );
			}
		}
		var t = (float)Clock.Now;
		var from = ShortAt;
		shortMat.AlbedoColor = live ? new Color( 0.9f, 1f, 1f, 0.95f ) : new Color( 0.55f, 0.95f, 1f, 0.35f + 0.35f * warn * (0.6f + 0.4f * MathF.Sin( t * 40f )) );
		shortMat.EmissionEnergyMultiplier = live ? 9f : 2f + 3f * warn;
		for ( var i = 0; i < 6; i++ )
		{
			var m = shortMesh[i];
			if ( !IsInstanceValid( m ) ) continue;
			m.Visible = i < shortLines;
			if ( !m.Visible ) continue;
			var dir = ShortDir( i );
			var length = ShortLength * (live ? 1f : MathF.Min( 1f, warn * 1.6f ));
			var mid = from + dir * length * 0.5f;
			var width = live ? ShortWidth * 1.4f : 0.35f + 0.25f * warn;
			m.GlobalTransform = new Transform3D( Shapes.LookAt( dir ) * Basis.FromScale( new Vector3( width, 0.08f, MathF.Max( 0.1f, length ) ) ), mid with { Y = GroundAt( mid ) + 0.12f } );
		}
	}

	// ---- Specimen Release ----

	void ReleaseBeats( float a )
	{
		ShowHeldJar( a > 0.35f && a < ReleaseSmash && FreeHand == 0 );
		if ( struck || a < ReleaseSmash ) return;
		struck = true;
		var at = (GlobalPosition + Forward * 6f) with { Y = ground };
		Sfx.Play( "shield_break", at, 1.4f, 1.1f );
		Sfx.Play( "bubble_burst", at, 1.2f, 0.8f );
		DiverAirBurst.Spawn( GetTree().CurrentScene, at + Vector3.Up, 2.4f, 0.7f );
		for ( var i = 0; i < 14; i++ ) GpuFx.SandPuff( at + Vector3.Up * 0.6f, Rng.InSphere( 1f ).Flat() * 8f + Vector3.Up * 4f, Goo, Rng.Float( 30f, 50f ), Rng.Float( 1f, 1.8f ) );
		if ( Puppet || WaveDirector.Current is not { } wd ) return;
		var players = PlayerSurvivor.All.Count( p => p.IsAlive );
		var count = Math.Min( AddCap - AddsAlive(), 1 + players + (Pressure > 0.75f ? 1 : 0) );
		var face = Target?.RealPosition ?? at + Forward;
		for ( var i = 0; i < count; i++ )
		{
			var spot = Sculpt.InBounds( at + Rng.InSphere( 2.5f ).Flat() );
			spot = spot with { Y = GroundAt( spot ) + 0.3f };
			var kind = i % 3 == 2 ? WaveDirector.EnemyKind.Squilien : WaveDirector.EnemyKind.Crab;
			if ( wd.SpawnAt( kind, spot, face ) is { } add ) { adds.Add( add ); AddsSpawned++; }
		}
	}

	// ---- Leap ----

	float LeapReachNow => LeapRange * (legGone[0] == 2 || legGone[1] == 2 ? 0.5f : legGone[0] + legGone[1] > 0 ? 0.75f : 1f);

	void LeapThink( PlayerSurvivor prey, float dt, float a )
	{
		var h = a - hopStart;
		if ( h < LeapCrouch )
		{
			Face( prey, dt, 2.5f );
			if ( prey is not null )
			{
				// Where it will come down: ahead of where they are going, as far as its legs let it.
				var want = prey.RealPosition + prey.Controller.Velocity.Flat() * (LeapAir * 0.6f);
				var off = (want - GlobalPosition).Flat();
				if ( off.Length() > LeapReachNow ) off = off.SafeNormal() * LeapReachNow;
				leapFrom = GlobalPosition;
				leapTo = Sculpt.InBounds( GlobalPosition + off );
				if ( OnShipStage ) leapTo = ShipWreck.KeepOut( leapTo, ShipMargin );
				leapTo = leapTo with { Y = GroundAt( leapTo ) };
			}
		}
		else if ( h < LeapCrouch + LeapAir )
		{
			var u = Seg( h, LeapCrouch, LeapCrouch + LeapAir );
			var flat = leapFrom.Lerp( leapTo, Ease( u ) );
			GlobalPosition = flat + Vector3.Up * LeapHeight * 4f * u * (1f - u);
			var to = (leapTo - leapFrom).Flat();
			if ( to.LengthSquared() > 1f ) Face( to, 3f, dt );
		}
		LeapBeats( h );
		if ( h >= LeapCrouch + LeapAir + LeapRecover )
		{
			if ( --leapsLeft > 0 ) { hopStart = a; struck = false; LeapHops++; }
			else Done();
		}
	}
	public static int LeapHops;

	void LeapBeats( float h )
	{
		if ( h >= 0.05f && h < LeapCrouch + LeapAir ) MarkLanding( h, Seg( h, LeapCrouch, LeapCrouch + LeapAir ), leapTo, LeapReach );
		if ( h >= LeapCrouch && h < LeapCrouch + 0.1f && !kicked ) { kicked = true; Sfx.Play( "kraken_slam", GlobalPosition, 1.2f, 0.8f ); SeaStir.Blast( GlobalPosition, 1.4f ); }
		if ( h < LeapCrouch ) kicked = false;
		if ( h > LeapCrouch && h < LeapCrouch + LeapAir && Rng.Float() < 0.5f ) GpuFx.Bubble( ChestAt + Rng.InSphere( 3f ), Rng.Float( 0.15f, 0.35f ), 0f, Rng.Float( 0.6f, 1.2f ) );
		if ( !struck && h >= LeapCrouch + LeapAir )
		{
			struck = true;
			ground = leapTo.Y;
			if ( !Puppet ) GlobalPosition = leapTo;
			var before = LandHits;
			Land( LeapDamage, LeapReach, 30f );
			LeapHits += LandHits - before;
		}
	}
	bool kicked;

	// ---- Grab ----

	void GrabThink( PlayerSurvivor prey, float dt, float a )
	{
		if ( grabbed is null && grabbedAt < 0f )
		{
			// The lunge: a few steps in, the hand reaching for them.
			Face( prey, dt, 3f );
			if ( a < GrabReach )
			{
				if ( prey is null || (prey.RealPosition - GlobalPosition).Flat().Length() > 6f )
				{
					var next = Sculpt.InBounds( GlobalPosition + Forward * 7f * Limp * dt );
					GlobalPosition = next with { Y = GroundAt( next ) };
				}
				if ( prey is not null ) aim = prey.RealPosition;
				return;
			}
			if ( !struck )
			{
				struck = true;
				var hand = HandAt( 0 );
				var catchAt = lastBreath ? GrabCatch * 1.5f : GrabCatch;
				GrabMissBy = prey is null ? -1f : (prey.RealPosition + Vector3.Up).DistanceTo( hand );
				var near = prey is not null && ((prey.RealPosition + Vector3.Up).DistanceTo( hand ) < catchAt || ((prey.RealPosition - hand).Flat().Length() < catchAt * 0.8f && hand.Y - prey.RealPosition.Y < 6f));
				if ( near && HasJarHand && prey.Controller is { Scripted: false } c )
				{
					grabbed = prey;
					grabbedAt = a;
					nextSqueeze = 0.5f;
					Grabbed++;
					c.Scripted = true;
					c.Velocity = Vector3.Zero;
					Sfx.Play( "octo_grab", hand, 1.4f, 0.45f );
					Say( "HE'S GOT YOU: MASH JUMP" );
				}
				else
				{
					// Missed: the hand slams the sand.
					var at = hand with { Y = ground };
					Sfx.Play( "kraken_slam", at, 1f, 1.2f );
					SeaStir.Blast( at, 1f );
					grabbedAt = 99f;
				}
			}
			return;
		}
		if ( grabbed is null )
		{
			if ( a >= GrabReach + 1.1f ) Done();
			return;
		}
		HoldGrabbed();
		if ( grabbed is null ) return;
		var held = a - grabbedAt;
		var c2 = grabbed.Controller;
		// Squeezes in beats, not a sliver every frame (playtest: the hurt sound every frame was a horrible loud buzz).
		if ( held >= nextSqueeze )
		{
			nextSqueeze = held + SqueezeEvery;
			grabbed.Health?.OnDamage( new DamageInfo { Damage = GrabDps * SqueezeEvery, Attacker = this, Position = c2.GlobalPosition + Vector3.Up, Origin = HandAt( 0 ) } );
			grabbed.Juice?.Shake( 0.35f );
			Sfx.Play( "hull_groan", HandAt( 0 ), 0.6f, 1.6f );
		}
		if ( c2.In.JustPressed( "jump" ) ) { grabMashes++; Sfx.Play( "shield_block", c2.GlobalPosition, 0.5f, 0.9f + grabMashes * 0.04f ); }
		if ( grabMashes >= GrabMashes ) { GrabEscapes++; Say( "BROKE FREE" ); ReleaseGrab( true ); return; }
		if ( grabHurt >= health.MaxHealth * GrabFreeShare ) { GrabEscapes++; Say( "HE DROPPED THEM" ); ReleaseGrab( true ); Begin( Act.Stagger ); return; }
		if ( !HasJarHand ) { GrabEscapes++; ReleaseGrab( true ); return; }
		if ( held >= GrabHold )
		{
			// Thrown down into the sand.
			var p = grabbed;
			GrabThrows++;
			ReleaseGrab( false );
			if ( p.Controller is { } c3 )
			{
				p.Health?.OnDamage( new DamageInfo { Damage = GrabThrowDamage, Attacker = this, Position = c3.GlobalPosition, Origin = ChestAt } );
				Knock( c3, Forward * 16f + Vector3.Down * 10f );
				p.Juice?.Shake( 1f );
			}
			Sfx.Play( "hermit_slam", HandAt( 0 ), 1.2f, 0.8f );
			grabbedAt = 99f;
		}
	}

	/// <summary> The player in the hand stays in it (host and, for their own player, a joiner). </summary>
	void HoldGrabbed()
	{
		if ( grabbed is null ) return;
		if ( !IsInstanceValid( grabbed ) || grabbed.Controller is not { } c || !IsInstanceValid( c ) || !grabbed.IsAlive ) { ReleaseGrab( false ); return; }
		if ( Puppet && grabbed != PlayerSurvivor.Local ) return;
		c.Scripted = true;
		c.GlobalPosition = act == Act.Anchor ? ReelSpot( (float)sinceAct ) : HandAt( 0 ) + Vector3.Down * 1.6f + Forward * 0.6f;
		c.Velocity = Vector3.Zero;
	}

	void ReleaseGrab( bool free )
	{
		if ( grabbed is null ) return;
		if ( IsInstanceValid( grabbed ) && grabbed.Controller is { } c && IsInstanceValid( c ) )
		{
			c.Scripted = false;
			if ( free ) Knock( c, Forward * 8f + Vector3.Up * 4f );
		}
		grabbed = null;
		if ( act == Act.Grab ) grabbedAt = 99f;
	}

	// ---- Ground Pound ----

	void PoundBeats( float a )
	{
		if ( struck || a < PoundHit ) return;
		struck = true;
		var at = (GlobalPosition + Forward * 5.5f) with { Y = ground };
		crouchV += 6f;
		Sfx.Play( "kraken_slam", at, 1.6f, 0.7f );
		Sfx.Play( "hermit_slam", at, 1.2f, 0.75f );
		SeaStir.Blast( at, 1.6f );
		SeaStir.SiltRing( at, 2.4f );
		ShakeNear( at, 0.7f, 30f );
		var scene = GetTree().CurrentScene;
		ShockRing.Send( scene, at, RingSpeed, RingReach, Puppet ? 0f : RingDamage, 0f, this, sand: true );
		if ( Phase >= 2 ) ShockRing.Send( scene, at, RingSpeed * 0.7f, RingReach * 0.7f, Puppet ? 0f : RingDamage, 0f, this, sand: true );
		if ( Puppet ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
			var off = (p.RealPosition - at).Flat();
			if ( off.Length() > PoundReach || p.RealPosition.Y - at.Y > 3f ) continue;
			PoundHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = PoundDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = at } );
			Knock( c, off.SafeNormal() * 9f + Vector3.Up * 6f );
		}
	}

	// ---- Choking ----

	void SuffocateBeats( float a )
	{
		// Bubbles pour out of the helmet, the eye dims, the glass fogs.
		if ( Rng.Float() < 0.8f ) GpuFx.Bubble( PortholeAt + Rng.InSphere( 1.2f ) + Vector3.Up * 1.5f, Rng.Float( 0.1f, 0.3f ), 0f, Rng.Float( 1f, 2f ) );
		if ( !struck && a > 0.3f ) { struck = true; ShakeNear( ChestAt, 0.3f, 40f ); }
	}
}
