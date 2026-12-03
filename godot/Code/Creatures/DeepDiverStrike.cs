using Godot;

/// <summary>
/// The Deep Diver's answers to players who stay close or stay away (playtest: "make him an actual threat", "his attacks
/// miss a lot", "more attack variation"):
/// - Swipe: a quick backhand with an arm (the net pole if it has it) across everything close in front. A short wind-up
///   while it turns and steps in; jump it or keep your distance.
/// - Anchor: a weighted hook on a chain thrown at a player far off, aimed where they are running to. Hooked, they are
///   reeled in to its feet and it follows straight up with a Swipe. Missed, the anchor drags back over the sand.
/// Both are scored like the rest (<see cref="Want"/>), so neither comes in a fixed order.
/// </summary>
public partial class DeepDiver
{
	// Swipe.
	public float SwipeWindup = 0.45f, SwipeSwing = 0.35f, SwipeRecover = 0.6f, SwipeDamage = 26f, SwipeReach = 10.5f;
	// Anchor.
	public float AnchorWindup = 0.75f, AnchorSpeed = 42f, AnchorRange = 46f, AnchorHook = 3.4f, AnchorReel = 1.1f, AnchorDamage = 12f;
	public static int Swipes, SwipeHits, Anchors, AnchorHooks;
	/// <summary> Tests: how close the anchor came to a player in its flight. </summary>
	public float AnchorMissBy = 99f;

	Vector3 anchorFrom, hookSpot;
	float anchorFlight = 0.6f, reelStart = -1f;
	Node3D anchor;
	MeshInstance3D chain;
	static StandardMaterial3D ironMat;

	/// <summary> The player on the anchor is being reeled (the HUD says so instead of "mash"). </summary>
	public bool Hooking => act == Act.Anchor && grabbed is not null;

	/// <summary> Which arm swings: the net arm if it has one. </summary>
	int SwipeArm => armGone[1] < 2 ? 1 : 0;

	/// <summary> Steps in toward the prey until within reach (the wind-up of a close move: playtest, it swung at air). </summary>
	void Close( PlayerSurvivor prey, float dt, float reach, float speed )
	{
		if ( prey is null ) return;
		var to = (prey.RealPosition - GlobalPosition).Flat();
		if ( to.Length() <= reach ) return;
		var next = Sculpt.InBounds( GlobalPosition + to.SafeNormal() * speed * Limp * dt );
		GlobalPosition = next with { Y = MathX.Lerp( GlobalPosition.Y, GroundAt( next ), 1f - MathF.Exp( -8f * dt ) ) };
	}

	Vector3 puppetLast;

	/// <summary> A joiner's copy: how fast it walks, from how it moves (its legs and lean follow it, the stride too). </summary>
	void PuppetMoving( float dt )
	{
		var v = (GlobalPosition - puppetLast).Flat().Dot( Forward ) / MathF.Max( dt, 0.001f );
		if ( puppetLast == Vector3.Zero ) v = 0f;
		puppetLast = GlobalPosition;
		var top = MathX.Lerp( WalkSpeed, StrideSpeed, Striding );
		var want = act == Act.Walk ? MathX.Clamp( v / MathF.Max( 0.5f, top ), -0.5f, 1f ) : 0f;
		moving = MathX.Lerp( moving, want, 1f - MathF.Exp( -4f * dt ) );
	}

	// ---- Swipe ----

	void SwipeThink( PlayerSurvivor prey, float dt, float a )
	{
		if ( a < SwipeWindup ) { Face( prey, dt, 5f ); Close( prey, dt, 6f, 6f ); }
		SwipeBeats( a );
		if ( a >= SwipeWindup + SwipeSwing + SwipeRecover ) Done();
	}

	void SwipeBeats( float a )
	{
		if ( a < SwipeWindup || a >= SwipeWindup + SwipeSwing ) return;
		if ( !struck )
		{
			struck = true;
			Sfx.Play( "sword_swish", HandAt( SwipeArm ), 1.4f, 0.5f );
			Sfx.Play( "hull_groan", ChestAt, 0.8f, 1.3f );
		}
		if ( Puppet ) return;
		var side = SwipeArm == 1 ? 1f : -1f;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c || c.Scripted || hitOnce.Contains( p ) ) continue;
			var off = (p.RealPosition - GlobalPosition).Flat();
			if ( off.Length() > SwipeReach || off.SafeNormal().Dot( Forward ) < -0.35f ) continue;
			if ( p.RealPosition.Y - ground > 7f ) continue;
			hitOnce.Add( p );
			SwipeHits++;
			// Knocked the way the arm is going (right to left for the right arm).
			var across = Vector3.Up.Cross( Forward ) * side;
			p.Health?.OnDamage( new DamageInfo { Damage = SwipeDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = ChestAt } );
			Knock( c, across * 13f + off.SafeNormal() * 6f + Vector3.Up * 6f );
			p.Juice?.Shake( 0.7f );
			Sfx.Play( "kraken_slam", p.RealPosition, 0.9f, 1.3f );
		}
	}

	// ---- Anchor ----

	void AnchorThink( PlayerSurvivor prey, float dt, float a )
	{
		if ( a < AnchorWindup )
		{
			Face( prey, dt, 3f );
			if ( prey is not null )
			{
				// Aimed where they are running to.
				var d = (prey.RealPosition - HandAt( FreeHand )).Length();
				var flight = MathX.Clamp( d / AnchorSpeed, 0.3f, 1.1f );
				var want = prey.RealPosition + prey.Controller.Velocity.Flat() * flight;
				var off = (want - GlobalPosition).Flat();
				if ( off.Length() > AnchorRange ) off = off.SafeNormal() * AnchorRange;
				aim = Sculpt.InBounds( GlobalPosition + off );
				aim = aim with { Y = GroundAt( aim ) + 1f };
			}
		}
		AnchorBeats( a );
		if ( Puppet ) return;
		var landAt = AnchorWindup + anchorFlight;
		if ( grabbed is null && reelStart < 0f && a >= AnchorWindup && a < landAt )
		{
			var at = AnchorAt( a );
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
				AnchorMissBy = MathF.Min( AnchorMissBy, (p.RealPosition + Vector3.Up).DistanceTo( at ) );
				if ( (p.RealPosition + Vector3.Up).DistanceTo( at ) > AnchorHook ) continue;
				grabbed = p;
				hookSpot = p.RealPosition;
				reelStart = a;
				c.Scripted = true;
				c.Velocity = Vector3.Zero;
				AnchorHooks++;
				Say( "HOOKED: HE'S REELING YOU IN" );
				Sfx.Play( "octo_grab", at, 1.3f, 0.6f );
				p.Juice?.Shake( 0.5f );
				break;
			}
		}
		if ( reelStart < 0f && a >= landAt ) reelStart = a;   // missed: it drags back
		if ( grabbed is not null )
		{
			HoldGrabbed();
			if ( grabbed is not null && a >= reelStart + AnchorReel )
			{
				// At its feet: a yank, a hit, and straight into a swipe.
				var p = grabbed;
				ReleaseGrab( false );
				p.Health?.OnDamage( new DamageInfo { Damage = AnchorDamage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = ChestAt } );
				HideAnchor();
				Combos++;
				Begin( AnyArm ? Act.Swipe : Act.Stomp );
			}
			return;
		}
		if ( reelStart >= 0f && a >= reelStart + AnchorReel * 0.8f ) Done();
	}

	/// <summary> Where the anchor is at a time into the move (host and joiners alike, from <see cref="aim"/>). </summary>
	Vector3 AnchorAt( float a )
	{
		var landAt = AnchorWindup + anchorFlight;
		if ( a < AnchorWindup ) return HandAt( FreeHand );
		if ( a < landAt )
		{
			var u = Seg( a, AnchorWindup, landAt );
			return anchorFrom.Lerp( aim, u ) + Vector3.Up * 4f * 4f * u * (1f - u);
		}
		var r = reelStart >= 0f ? Ease( Seg( a, reelStart, reelStart + AnchorReel * (grabbed is null ? 0.8f : 1f) ) ) : 0f;
		var end = grabbed is not null ? hookSpot + Vector3.Up : aim;
		return end.Lerp( HandAt( FreeHand ), r );
	}

	/// <summary> Where a reeled player is: dragged from where they were hooked to its feet, bouncing over the sand. </summary>
	Vector3 ReelSpot( float a )
	{
		var u = reelStart >= 0f ? Ease( Seg( a, reelStart, reelStart + AnchorReel ) ) : 0f;
		var feet = (GlobalPosition + Forward * 6.5f) with { Y = ground };
		return hookSpot.Lerp( feet, u ) + Vector3.Up * (0.3f + 2.2f * MathF.Sin( u * MathF.PI ));
	}

	void AnchorBeats( float a )
	{
		if ( a < AnchorWindup ) { HideAnchor(); return; }
		if ( anchor is null )
		{
			anchorFrom = HandAt( FreeHand );
			anchorFlight = MathX.Clamp( anchorFrom.DistanceTo( aim ) / AnchorSpeed, 0.3f, 1.1f );
			BuildAnchor();
			Sfx.Play( "lure_throw", anchorFrom, 1.4f, 0.5f );
			Sfx.Play( "sword_swish", anchorFrom, 1.2f, 0.4f );
		}
		var at = AnchorAt( a );
		var landAt = AnchorWindup + anchorFlight;
		if ( a < landAt && Rng.Float() < 0.8f ) GpuFx.Bubble( at + Rng.InSphere( 0.6f ), Rng.Float( 0.1f, 0.25f ), 0f, Rng.Float( 0.6f, 1.1f ) );
		if ( a >= landAt && !kicked )
		{
			kicked = true;
			if ( grabbed is null ) { Sfx.Play( "kraken_slam", aim, 0.9f, 1.4f ); SeaStir.Blast( aim with { Y = aim.Y - 1f }, 0.7f ); }
		}
		if ( a >= landAt && grabbed is null && Rng.Float() < 0.5f )
			GpuFx.SandPuff( at with { Y = GroundAt( at ) + 0.4f }, Rng.InSphere( 1f ) + Vector3.Up * 2f, new Color( 0.55f, 0.52f, 0.42f ), Rng.Float( 20f, 40f ), Rng.Float( 1f, 1.6f ) );
		anchor.GlobalPosition = at;
		var hand = HandAt( FreeHand );
		var along = at - hand;
		var len = along.Length();
		if ( len > 0.05f )
		{
			var dir = along / len;
			anchor.GlobalBasis = Basis.LookingAt( dir, MathF.Abs( dir.Y ) > 0.95f ? Forward : Vector3.Up );
			var turn = dir.Dot( Vector3.Up ) < -0.999f ? new Basis( Vector3.Right, MathF.PI ) : new Basis( new Quaternion( Vector3.Up, dir ) );
			chain.GlobalTransform = new Transform3D( turn * Basis.FromScale( new Vector3( 1f, len, 1f ) ), hand + along * 0.5f );
		}
	}

	void BuildAnchor()
	{
		// Brass with a little glow, so it reads in the murk (filmed: dark iron was lost against the sand).
		ironMat ??= new StandardMaterial3D { AlbedoColor = new Color( 0.85f, 0.62f, 0.25f ), Roughness = 0.45f, Metallic = 0.5f, EmissionEnabled = true, Emission = new Color( 0.9f, 0.55f, 0.15f ), EmissionEnergyMultiplier = 0.6f };
		anchor = new Node3D { Name = "Diver Anchor", Scale = Vector3.One * 1.5f };
		GetTree().CurrentScene.AddChild( anchor );
		// The anchor points along its flight (-Z): the ring at the back, the flukes ahead.
		void Piece( Mesh mesh, Vector3 at, Vector3 rot )
		{
			var m = new MeshInstance3D { Mesh = mesh, MaterialOverride = ironMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = at, Rotation = rot };
			anchor.AddChild( m );
		}
		Piece( new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 2.6f, RadialSegments = 8 }, Vector3.Zero, new Vector3( MathF.PI / 2f, 0f, 0f ) );
		Piece( new TorusMesh { InnerRadius = 0.25f, OuterRadius = 0.45f, Rings = 12, RingSegments = 6 }, new Vector3( 0f, 0f, 1.5f ), new Vector3( 0f, 0f, MathF.PI / 2f ) );
		Piece( new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 1.8f, RadialSegments = 6 }, new Vector3( 0f, 0f, 0.8f ), new Vector3( 0f, 0f, MathF.PI / 2f ) );
		Piece( new BoxMesh { Size = new Vector3( 0.3f, 0.3f, 1.4f ) }, new Vector3( -0.7f, 0f, -1.1f ), new Vector3( 0f, -0.7f, 0f ) );
		Piece( new BoxMesh { Size = new Vector3( 0.3f, 0.3f, 1.4f ) }, new Vector3( 0.7f, 0f, -1.1f ), new Vector3( 0f, 0.7f, 0f ) );
		chain = new MeshInstance3D { Name = "Chain", Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.16f, Height = 1f, RadialSegments = 6 }, MaterialOverride = ironMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		anchor.AddChild( chain );
		chain.TopLevel = true;
	}

	void HideAnchor()
	{
		if ( anchor is not null && IsInstanceValid( anchor ) ) anchor.QueueFree();
		anchor = null;
		chain = null;
		kicked = false;
	}
}
