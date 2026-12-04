using Godot;

/// <summary>
/// The Deep Diver's motion (the attack animation pass, user's ask). The body is posed by springs from targets each move sets
/// (lean, hunch, chest twist, roll, crouch, a weight shift over the feet, the head), the legs reach the boots by two-bone IK
/// with the knees forward, and the arms either hang and swing (angles) or reach for a target by IK, blended by a weight, so a
/// move can put a hand exactly where it wants it: the net's hoop sweeps low across the sand, the jar comes off the belt, both
/// hands clutch at the helmet. Moves are laid out in beats: anticipation, a fast strike, a hold, a recovery.
/// - Stomp: weight onto the other foot, the knee hauled up high (arms out for balance), a beat at the top, then the boot
///   driven down accelerating, the body dropping into the impact and shuddering.
/// - Net: twisted back with the hoop up over its shoulder, then the hoop swept low in an arc across the front (a lunge, the
///   chest twisting through), heaved up overhead and hammered down into the sand.
/// - Jar: a hand down to the belt, the jar wound back high behind, then whipped forward.
/// - Flash: braced low, arms back, the helmet pushed forward trembling harder as it charges, then thrown back by the flare.
/// - Stagger: both hands to the helmet, gasping, stumbling back.
/// - Death: rears back, clutches its helmet, drops to its knees, slumps, then swells until it bursts (DeepDiverGore.cs).
/// </summary>
public partial class DeepDiver
{
	// Body springs: lean (+ forward), hunch, twist (chest yaw, + takes the left shoulder back), roll, crouch (m), shift (m: right, forward), head.
	float lean, leanV, hunch, hunchV, twist, twistV, roll, rollV, crouch, crouchV, shiftX, shiftXV, shiftZ, shiftZV, headPitch, headPitchV, headYaw, headYawV;
	float armL, armLV, armR, armRV, outL, outLV, outR, outRV, bob;
	// Hand reach: each hand's goal and where it is (diver space: x right, y up, z forward), and how much the reach rules the arm.
	readonly Vector3[] handGoal = new Vector3[2], handAt = new Vector3[2];
	readonly float[] ikW = new float[2];
	Vector3 poleGoal = new( 0f, -0.6f, 1f ), poleAt = new( 0f, -0.6f, 1f );
	float poleW;
	/// <summary> Dying: how far down on its knees (0 to 1), and how swollen (0 to 1). </summary>
	float kneel, puff;
	readonly Vector3[] deathFoot = new Vector3[2];
	bool deathFeetSet;
	Node3D heldJar;

	/// <summary> Seconds into the current move (tests film by it). </summary>
	public float SinceAct => sinceAct;
	/// <summary> Seconds into dying, for the death's beats. </summary>
	public float DeadFor => act == Act.Dead ? (float)timeSinceDeath : 0f;
	// The death's beats (seconds after it dies): rear back, clutch the helmet, down on its knees, slump, then swell until it bursts.
	public const float DeathRear = 0.7f, DeathClutch = 1.9f, DeathKneel = 2.7f, DeathSlump = 3.5f, DeathBurst = 5.4f;

	static float Seg( float a, float from, float to ) => MathX.Clamp( (a - from) / (to - from), 0f, 1f );
	static float In( float x ) => x * x * x;
	static float Out( float x ) { x = 1f - x; return 1f - x * x * x; }

	/// <summary> How high the stomping boot is (m) this far into the stomp: up, a beat at the top, then driven down, landing at <see cref="StompLift"/>. </summary>
	float StompHeight( float a )
	{
		var l = StompLift;
		if ( a < 0.16f * l || a >= l ) return 0f;
		if ( a < 0.7f * l ) return 6.4f * Out( Seg( a, 0.16f * l, 0.7f * l ) );
		if ( a < 0.8f * l ) return 6.4f + 0.12f * MathF.Sin( (a - 0.7f * l) * 70f );
		return 6.4f * (1f - In( Seg( a, 0.8f * l, l ) ));
	}

	/// <summary> Two-bone reach: the directions of the upper and lower bone so the end meets the target, the middle joint bent toward <paramref name="bend"/>. </summary>
	static (Vector3 Upper, Vector3 Lower) Reach( Vector3 root, Vector3 target, float l1, float l2, Vector3 bend )
	{
		var to = target - root;
		var d = MathX.Clamp( to.Length(), 0.05f, l1 + l2 - 0.02f );
		var dir = to.SafeNormal();
		if ( dir == Vector3.Zero ) dir = Vector3.Down;
		var ang = MathF.Acos( MathX.Clamp( (l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f ) );
		var axis = dir.Cross( bend ).SafeNormal();
		if ( axis == Vector3.Zero ) axis = dir.Cross( Vector3.Right ).SafeNormal();
		var upper = dir.Rotated( axis, ang );
		var mid = root + upper * l1;
		return (upper, (root + dir * d - mid).SafeNormal());
	}

	/// <summary> A basis whose -Y runs along `down`, its -Z as near `forward` as it can. </summary>
	static Basis DownAlong( Vector3 down, Vector3 forward )
	{
		var y = -down.Normalized();
		var z = (-forward - y * (-forward).Dot( y )).SafeNormal();
		if ( z == Vector3.Zero ) z = Vector3.Back;
		return new Basis( y.Cross( z ), y, z );
	}

	/// <summary> The jar in its left hand while it winds up a throw. </summary>
	void ShowHeldJar( bool show )
	{
		if ( armGone[0] > 0 ) show = false;
		if ( heldJar is null && show && hands[0] is { } hand && IsInstanceValid( hand ) )
		{
			heldJar = new Node3D { Name = "Held Jar" };
			hand.AddChild( heldJar );
			heldJar.Position = new Vector3( 0f, -1.2f, -0.6f );
			Sculpt.Limb( heldJar, Vector3.Down * 0.7f, Vector3.Up * 0.7f, 0.6f, 0.6f, Sculpt.Membrane( new Color( 0.7f, 0.95f, 0.9f ), 0.35f ), "Jar" );
			Sculpt.Limb( heldJar, Vector3.Up * 0.7f, Vector3.Up * 0.95f, 0.66f, 0.66f, BrassPaint( 0.15f ), "Jar Lid" );
			Sculpt.Blob( heldJar, Vector3.Zero, new Vector3( 0.45f, 0.3f, 0.3f ), Sculpt.Glow( Goo, 1.8f ), name: "Specimen" );
		}
		if ( heldJar is not null && IsInstanceValid( heldJar ) ) heldJar.Visible = show;
	}

	void Animate( float dt )
	{
		if ( body is null ) return;
		var t = (float)Clock.Now;
		var a = (float)sinceAct;
		var basis = GlobalBasis.Orthonormalized();
		var right = basis.X;
		var forward = Forward;
		Vector3 ToDiver( Vector3 w ) { var o = w - GlobalPosition; return new Vector3( o.Dot( right ), o.Y, o.Dot( forward ) ); }
		Vector3 FromDiver( Vector3 d ) => GlobalPosition + right * d.X + Vector3.Up * d.Y + forward * d.Z;
		Vector3 DirFromDiver( Vector3 d ) => (right * d.X + Vector3.Up * d.Y + forward * d.Z).SafeNormal();
		if ( !feetSet )
		{
			for ( var s = 0; s < 2; s++ ) foot[s] = GlobalPosition + right * (s == 0 ? -HipX : HipX) + Vector3.Up * AnkleY;
			feetSet = true;
		}
		var dead = act == Act.Dead;
		var d = DeadFor;

		// ---- Feet: step when a boot is left far behind where it would rest; one at a time ----
		var stride = 3.2f;
		var lift = 0f;
		for ( var s = 0; s < 2; s++ )
		{
			var rest = GlobalPosition + right * (s == 0 ? -HipX : HipX) + forward * moving * (1.4f + 2.5f * Striding);
			rest = rest with { Y = GroundAt( rest ) + FootY( s ) };
			var other = 1 - s;
			if ( (act == Act.Arrive && a < LandAt) || Airborne )
			{
				// Dropping: the boots hang under it.
				foot[s] = GlobalPosition + right * (s == 0 ? -HipX : HipX) + Vector3.Up * AnkleY;
				stepT[s] = 1f;
				continue;
			}
			if ( act == Act.Stomp && s == StompFoot )
			{
				// Hauled up high and a little forward, held, then driven down onto the spot.
				var h = StompHeight( a );
				lift = h / 6.4f;
				var along = MathF.Sin( MathF.PI * Seg( a, 0.16f * StompLift, StompLift ) );
				foot[s] = stompPlant + Vector3.Up * h + forward * 1.5f * along;
				stepT[s] = 1f;
				continue;
			}
			if ( dead ) continue;
			if ( stepT[s] < 1f )
			{
				// Striding, the steps come quicker, longer and heavier.
				stepT[s] = MathF.Min( 1f, stepT[s] + dt / MathX.Lerp( 0.55f, 0.3f, Striding ) );
				var p = stepFrom[s].Lerp( stepTo[s], SmoothKit.Ease( stepT[s] ) );
				foot[s] = p + Vector3.Up * MathF.Sin( stepT[s] * MathF.PI ) * (1.4f + 0.8f * Striding);
				if ( stepT[s] >= 1f )
				{
					Sfx.Play( "kraken_slam", foot[s], 0.35f + 0.4f * Striding, 1.6f - 0.4f * Striding );
					SeaStir.SiltRing( foot[s] with { Y = foot[s].Y - AnkleY }, 0.5f + 0.6f * Striding );
					if ( Striding > 0.3f ) ShakeNear( foot[s], 0.15f * Striding, 35f );
				}
				continue;
			}
			if ( foot[s].DistanceTo( rest ) > (stride + 2.6f * Striding) * (0.5f + 0.5f * MathF.Abs( moving )) + 0.4f && stepT[other] >= 1f )
			{
				stepT[s] = 0f;
				stepFrom[s] = foot[s];
				stepTo[s] = rest + (rest - foot[s]).Flat().SafeNormal() * (0.6f + 2.4f * Striding);
				stepTo[s] = stepTo[s] with { Y = GroundAt( stepTo[s] ) + FootY( s ) };
			}
		}

		// ---- What this move wants of the body ----
		float leanTo = moving * 0.08f + 0.2f * Striding, hunchTo = 0.12f * Striding, twistTo = 0f, rollTo = 0f, crouchTo = 0f, sxTo = 0f, szTo = 0f, hpTo = 0f, hyTo = 0f;
		float armLTo = 0.15f, armRTo = 0.25f, outLTo = 0f, outRTo = 0f, tremble = 0f;
		float ikLTo = 0f, ikRTo = 0f, poleTo = 0f, handRate = 8f, kneelTo = 0f, puffTo = 0f;
		var fast = false;
		// Walking: the weight rolls over the planted boot, the chest counter-twists.
		var sway = 0f;
		for ( var s = 0; s < 2; s++ ) if ( stepT[s] < 1f ) sway += (s == 0 ? 1f : -1f) * MathF.Sin( stepT[s] * MathF.PI );
		sxTo = 0.45f * sway * MathF.Min( 1f, MathF.Abs( moving ) + 0.3f );
		rollTo = -0.05f * sway;
		twistTo = 0.07f * sway;
		switch ( act )
		{
			case Act.Stomp:
			{
				fast = true;
				var l = StompLift;
				var weight = Ease( Seg( a, 0f, 0.25f * l ) ) * (1f - Ease( Seg( a, l + 0.6f, l + 1.3f ) ));
				sxTo = (StompFoot == 1 ? -1f : 1f) * weight;   // over the other boot
				if ( a < l )
				{
					var falling = a > 0.8f * l;
					crouchTo = falling ? 0.7f : 0.35f * weight * (1f - lift);
					leanTo = falling ? 0.25f : -0.16f * lift;
					twistTo = 0.1f * lift;
					armLTo = 0.5f + 0.6f * lift; outLTo = 1.1f * lift;
					armRTo = 0.4f + 0.6f * lift; outRTo = 0.7f * lift;
					hpTo = 0.3f * lift;
					if ( falling ) { armLTo = -0.2f; outLTo = 0.4f; armRTo = -0.1f; outRTo = 0.3f; }
				}
				else
				{
					// The impact: down into it, a shudder, then up again.
					var since = a - l;
					var fade = MathF.Exp( -since * 2.2f );
					crouchTo = 1.2f * fade;
					leanTo = 0.28f * fade;
					hpTo = 0.35f * fade;
					armLTo = -0.15f; outLTo = 0.35f * fade; armRTo = 0f; outRTo = 0.3f * fade;
					tremble = 0.05f * MathF.Exp( -since * 4f );
				}
				break;
			}
			case Act.Net:
			{
				fast = true;
				var w = NetWindup;
				var sw = NetSwing;
				var up = w + sw + 0.22f;
				var slam = w + sw + 0.35f;
				var end = w + sw + 1.2f;
				ikRTo = a < end - 0.3f ? 1f : 0f;
				poleTo = ikRTo;
				// Where the swing ends, for the heave up.
				var lastDir = new Vector3( MathF.Sin( -1.25f ), 0f, MathF.Cos( -1.25f ) );
				var swingEndHand = lastDir * 3.8f + new Vector3( 1.2f, 7.4f, 0f );
				var swingEndPole = (lastDir * 0.76f + Vector3.Down * 0.65f).Normalized();
				var overHand = new Vector3( 1.8f, 16f, 1.2f );
				var overPole = new Vector3( 0f, 1f, 0.35f ).Normalized();
				var slamHand = new Vector3( 1.4f, 6.2f, 4.2f );
				var slamPole = new Vector3( 0f, -0.66f, 0.75f ).Normalized();
				if ( a < w )
				{
					// Wound up: the hoop up over its right shoulder, twisted back, weight on the back foot.
					var p = Ease( Seg( a, 0f, w * 0.85f ) );
					handGoal[1] = new Vector3( 3.6f, 15.5f, -2.4f );
					poleGoal = new Vector3( 0.5f, 0.55f, -1f ).Normalized();
					handRate = 6f;
					twistTo = -0.55f * p; leanTo = -0.14f * p; crouchTo = 0.35f * p; szTo = -0.5f * p;
					armLTo = 0.8f * p; outLTo = 0.5f * p; hpTo = 0.1f;
				}
				else if ( a < w + sw )
				{
					// The sweep: the hoop low over the sand in an arc from its right to its left, lunging into it.
					var e = Ease( Seg( a, w, w + sw ) );
					var phi = MathX.Lerp( 1.15f, -1.25f, e );
					var dir = new Vector3( MathF.Sin( phi ), 0f, MathF.Cos( phi ) );
					handGoal[1] = dir * 3.8f + new Vector3( 1.2f, 7.4f, 0f );
					poleGoal = (dir * 0.76f + Vector3.Down * 0.65f).Normalized();
					handRate = 22f;
					twistTo = MathX.Lerp( -0.55f, 0.65f, e ); leanTo = 0.25f; crouchTo = 0.7f; szTo = 0.9f;
					armLTo = -0.4f; outLTo = 0.9f; hpTo = 0.25f;
				}
				else if ( a < up )
				{
					// Heaved up overhead, whatever it caught swinging in the bag.
					var e = Ease( Seg( a, w + sw, up ) );
					handGoal[1] = swingEndHand.Lerp( overHand, e );
					poleGoal = swingEndPole.Lerp( overPole, e ).Normalized();
					handRate = 20f;
					leanTo = -0.18f; twistTo = 0.1f; crouchTo = 0.1f; szTo = 0.3f; armLTo = 1f; hpTo = -0.15f;
				}
				else if ( a < slam )
				{
					// And hammered down into the sand, speeding up all the way.
					var e = In( Seg( a, up, slam ) );
					handGoal[1] = overHand.Lerp( slamHand, e );
					poleGoal = overPole.Lerp( slamPole, e ).Normalized();
					handRate = 30f;
					leanTo = 0.35f * e; hunchTo = 0.4f * e; crouchTo = 0.9f * e; szTo = 0.5f; hpTo = 0.3f;
				}
				else
				{
					var r = Ease( Seg( a, slam + 0.3f, end ) );
					handGoal[1] = slamHand;
					poleGoal = slamPole;
					handRate = 6f;
					leanTo = 0.35f * (1f - r); hunchTo = 0.4f * (1f - r); crouchTo = 0.9f * (1f - r); szTo = 0.5f * (1f - r); hpTo = 0.3f * (1f - r);
				}
				break;
			}
			case Act.Jar:
			{
				fast = true;
				var throws = Enraged ? 2 : 1;
				var k = 0;
				while ( k < throws - 1 && a >= JarAim + k * 0.9f + 0.25f ) k++;
				var at = JarAim + k * 0.9f;
				var u = a - (at - 0.9f);
				var belt = new Vector3( -2.6f, HipY + 0.8f, 1.2f );
				var back = new Vector3( -3.4f, 15f, -3.2f );
				var whip = new Vector3( -1.8f, 14.5f, 5f );
				ikLTo = a < JarAim + (throws - 1) * 0.9f + 0.45f ? 1f : 0f;
				ShowHeldJar( a < at && u >= 0.3f );
				if ( a >= at )
				{
					// Whipped forward and over.
					var f = Seg( a - at, 0f, 0.14f );
					handGoal[0] = f < 1f ? back.Lerp( whip, Out( f ) ) : new Vector3( -1.6f, 9.5f, 3.5f );
					handRate = f < 1f ? 30f : 7f;
					twistTo = -0.45f; leanTo = 0.22f; szTo = 0.6f; armRTo = -0.2f; hpTo = 0.15f;
				}
				else if ( u < 0.32f )
				{
					// Down to the belt for a jar.
					handGoal[0] = belt;
					handRate = 10f;
					hunchTo = 0.25f; twistTo = 0.15f; crouchTo = 0.3f; hpTo = 0.35f;
				}
				else
				{
					// Wound back high behind, the body coiling.
					var e = Ease( Seg( u, 0.32f, 0.85f ) );
					handGoal[0] = belt.Lerp( back, e );
					handRate = 12f;
					twistTo = 0.15f + 0.45f * e; leanTo = -0.15f * e; szTo = -0.5f * e; outLTo = 0.4f; armRTo = 0.6f; hpTo = 0.1f - 0.2f * e;
				}
				break;
			}
			case Act.Flash:
			{
				fast = true;
				if ( a < FlashCharge )
				{
					// Braced low, arms back, the helmet pushed out at them, trembling harder as it charges.
					var c = Seg( a, 0f, FlashCharge );
					crouchTo = 0.55f * Ease( c ); leanTo = 0.1f + 0.18f * c; hpTo = 0.35f * c;
					armLTo = -0.5f; armRTo = -0.3f; outLTo = 0.9f; outRTo = 0.7f;
					tremble = 0.03f * c * c;
				}
				else
				{
					// The flare throws it back.
					var r = a - FlashCharge;
					var fade = MathF.Exp( -r * 3f );
					leanTo = -0.25f * fade; hpTo = -0.5f * fade; crouchTo = 0.4f * MathF.Exp( -r * 2f );
					armLTo = 1.2f * MathF.Exp( -r * 2f ); armRTo = 1f * MathF.Exp( -r * 2f ); outLTo = 1.1f * fade; outRTo = 1.1f * fade;
				}
				break;
			}
			case Act.Arrive:
			{
				fast = true;
				if ( a < LandAt )
				{
					// Dropping: arms up, head back.
					armLTo = 2.6f; armRTo = 2.4f; outLTo = 0.5f; outRTo = 0.5f; hpTo = -0.3f; leanTo = 0.05f;
				}
				else
				{
					// Landed deep in a crouch, a hand down on the sand; it rises, roars with its arms flung out.
					var since = a - LandAt;
					var hold = 1f - Ease( Seg( since, 0.5f, 1.6f ) );
					crouchTo = 2.6f * hold; leanTo = 0.45f * hold; hunchTo = 0.3f * hold; hpTo = 0.35f * hold;
					ikLTo = since < 1.2f ? 1f : 0f;
					handGoal[0] = new Vector3( -3.2f, 2.2f, 4.2f );
					handRate = 14f;
					armRTo = -0.3f * hold; outRTo = 0.9f * hold;
					var roar = Seg( since, 1.2f, 1.5f ) * (1f - Seg( since, 2f, 2.3f ));
					if ( roar > 0f ) { hpTo = -0.45f * roar; armLTo = 0.6f * roar; outLTo = 1.2f * roar; armRTo = 0.6f * roar; outRTo = 1.2f * roar; leanTo = -0.12f * roar; }
					tremble = 0.06f * MathF.Exp( -since * 5f ) + 0.02f * roar;
				}
				break;
			}
			case Act.Stagger:
			{
				// Both hands at its helmet, gasping, stumbling back.
				ikLTo = ikRTo = a < StaggerTime - 0.4f ? 1f : 0f;
				handGoal[0] = new Vector3( -2.1f, 15.4f, 0.6f );
				handGoal[1] = new Vector3( 2.1f, 15.4f, 0.6f );
				handRate = 9f;
				hyTo = 0.25f * MathF.Sin( a * 7f );
				hpTo = -0.25f;
				leanTo = -0.15f + 0.1f * MathF.Sin( a * 3.1f );
				rollTo = 0.12f * MathF.Sin( a * 2.3f );
				crouchTo = 0.4f;
				break;
			}
			case Act.Break:
			{
				fast = true;
				// Down hard on a knee, a hand on the sand, the other clutching its chest; the hit jolts it; it rises and roars.
				var down = Ease( Seg( a, 0f, 0.6f ) ) * (1f - Ease( Seg( a, BreakTime - 1.3f, BreakTime - 0.4f ) ));
				crouchTo = 2.6f * down; leanTo = 0.45f * down; hunchTo = 0.35f * down; hpTo = 0.35f * down; rollTo = 0.1f * down;
				handRate = 10f;
				if ( Phase == 3 && a > 0.3f && a < BreakHit + 0.5f )
				{
					// Both hands down at the boots, tearing the weights off.
					ikLTo = ikRTo = 1f;
					handGoal[0] = new Vector3( -2.2f, 1.6f, 1.6f );
					handGoal[1] = new Vector3( 2.2f, 1.6f, 1.6f );
					hunchTo = 0.6f * down;
					tremble = a > BreakHit - 0.4f ? 0.05f : 0.02f;
				}
				else if ( down > 0.2f )
				{
					ikLTo = ikRTo = 1f;
					handGoal[0] = new Vector3( -3.2f, 2.2f, 4.2f );
					handGoal[1] = new Vector3( 1.2f, 12.8f, 2.6f );
					tremble = 0.02f + (a > BreakHit && a < BreakHit + 0.6f ? 0.06f : 0f);
				}
				var roar = Seg( a, BreakTime - 1.1f, BreakTime - 0.8f ) * (1f - Seg( a, BreakTime - 0.3f, BreakTime ));
				if ( roar > 0f ) { hpTo = -0.5f * roar; armLTo = 0.6f * roar; outLTo = 1.3f * roar; armRTo = 0.6f * roar; outRTo = 1.3f * roar; leanTo = -0.15f * roar; tremble = 0.03f * roar; }
				break;
			}
			case Act.Suffocate:
			{
				// Choking: clawing at its helmet, sinking lower, head jerking.
				var sink = Ease( Seg( a, 0f, 2.5f ) );
				ikLTo = ikRTo = 1f;
				var claw = MathF.Sin( a * 9f );
				handGoal[0] = new Vector3( -2.1f + 0.3f * claw, 15.2f - 0.4f * sink, 0.8f );
				handGoal[1] = new Vector3( 2.1f - 0.3f * claw, 15.2f - 0.4f * sink, 0.8f + 0.3f * claw );
				handRate = 12f;
				hyTo = 0.35f * MathF.Sin( a * 11f );
				hpTo = -0.3f + 0.15f * MathF.Sin( a * 5f );
				leanTo = -0.1f + 0.3f * sink;
				rollTo = 0.15f * MathF.Sin( a * 2.7f );
				crouchTo = 0.5f + 1.2f * sink;
				tremble = 0.03f;
				break;
			}
			case Act.Trawl:
			{
				fast = true;
				var w = TrawlWindup;
				var sw = TrawlSwing;
				var end = w + sw + 0.9f;
				ikRTo = a < end - 0.3f ? 1f : 0f;
				poleTo = ikRTo;
				if ( a < w )
				{
					// The net back and low behind its right side, crouching into it.
					var p = Ease( Seg( a, 0f, w * 0.85f ) );
					handGoal[1] = new Vector3( 4.2f, 9f, -2.5f );
					poleGoal = new Vector3( 0.6f, -0.45f, -0.7f ).Normalized();
					handRate = 6f;
					twistTo = -0.6f * p; leanTo = 0.15f * p; crouchTo = 1.2f * p; szTo = -0.3f * p; armLTo = 0.6f * p; outLTo = 0.6f * p;
				}
				else if ( a < w + sw )
				{
					// Dragged round through the sand, right to left, the hoop flat on the floor.
					var e = Seg( a, w, w + sw );
					e = e * e * (3f - 2f * e);
					var phi = MathX.Lerp( 1.5f, -1.5f, e );
					var dir = new Vector3( MathF.Sin( phi ), 0f, MathF.Cos( phi ) );
					handGoal[1] = dir * 5f + new Vector3( 1f, 6.5f, 0.4f );
					poleGoal = (dir * 0.85f + Vector3.Down * 0.5f).Normalized();
					handRate = 14f;
					twistTo = MathX.Lerp( -0.6f, 0.7f, e ); leanTo = 0.45f; hunchTo = 0.3f; crouchTo = 1.7f; szTo = 0.8f;
					armLTo = -0.3f; outLTo = 1f; hpTo = 0.3f;
					tremble = 0.015f;
				}
				else
				{
					var r = Ease( Seg( a, w + sw, end ) );
					handGoal[1] = new Vector3( 2f, 8f, 3f );
					poleGoal = new Vector3( 0f, -0.4f, 1f ).Normalized();
					handRate = 5f;
					leanTo = 0.45f * (1f - r); crouchTo = 1.7f * (1f - r); twistTo = 0.7f * (1f - r); szTo = 0.8f * (1f - r);
				}
				break;
			}
			case Act.Barge:
			{
				fast = true;
				if ( a < BargeWindup )
				{
					var p = Ease( Seg( a, 0f, BargeWindup ) );
					crouchTo = 1.3f * p; leanTo = 0.25f * p; hunchTo = 0.3f * p; hpTo = 0.3f * p; szTo = -0.6f * p;
					armLTo = -0.6f * p; armRTo = -0.6f * p; outLTo = 0.3f; outRTo = 0.3f;
					tremble = 0.02f * p;
				}
				else if ( a < BargeWindup + BargeRun )
				{
					// Head down, shoulder first.
					var run = a - BargeWindup;
					leanTo = 0.55f; hunchTo = 0.45f; hpTo = 0.45f; crouchTo = 0.7f + 0.2f * MathF.Sin( run * 14f ); szTo = 0.9f;
					armLTo = 0.6f + 0.4f * MathF.Sin( run * 7f ); armRTo = 0.6f - 0.4f * MathF.Sin( run * 7f ); outLTo = 0.5f; outRTo = 0.5f;
					twistTo = 0.15f * MathF.Sin( run * 7f );
				}
				else
				{
					// Pulling up, stumbling.
					var r = Seg( a, BargeWindup + BargeRun, BargeWindup + BargeRun + 0.9f );
					leanTo = -0.2f * (1f - r); crouchTo = 0.5f * (1f - r); rollTo = 0.15f * MathF.Sin( r * 9f ) * (1f - r); armLTo = 1f * (1f - r); outLTo = 1f * (1f - r); armRTo = 0.8f * (1f - r); outRTo = 1f * (1f - r);
				}
				break;
			}
			case Act.Short:
			{
				fast = true;
				var s = FreeHand;
				var x = s == 0 ? -1f : 1f;
				var fire = ShortPlunge + ShortWarn;
				var down = Ease( Seg( a, 0f, ShortPlunge ) ) * (1f - Ease( Seg( a, fire + 0.4f, fire + ShortClear ) ));
				if ( s == 0 ) ikLTo = down > 0.05f ? 1f : 0f; else ikRTo = down > 0.05f ? 1f : 0f;
				handGoal[s] = new Vector3( x * 2.4f, MathX.Lerp( 9f, 1f, Ease( Seg( a, 0f, ShortPlunge ) ) ), 5.5f );
				handRate = 14f;
				crouchTo = 2.3f * down; leanTo = 0.5f * down; hunchTo = 0.3f * down; twistTo = -0.2f * x * down;
				outLTo = s == 0 ? 0f : 1f * down; outRTo = s == 1 ? 0f : 1f * down;
				tremble = a < ShortPlunge ? 0f : a < fire ? 0.01f + 0.04f * Seg( a, ShortPlunge, fire ) : 0.08f * MathF.Exp( -(a - fire) * 3f );
				if ( a >= fire ) hpTo = -0.4f * MathF.Exp( -(a - fire) * 2f ); else hpTo = 0.3f * down;
				break;
			}
			case Act.Release:
			{
				fast = true;
				var s = FreeHand;
				var x = s == 0 ? -1f : 1f;
				if ( s == 0 ) ikLTo = a < ReleaseSmash + 0.5f ? 1f : 0f; else ikRTo = a < ReleaseSmash + 0.5f ? 1f : 0f;
				var belt = new Vector3( x * 2.6f, HipY + 0.8f, 1.2f );
				var high = new Vector3( x * 2f, 17.5f, 2.5f );
				var floor = new Vector3( x * 1.6f, 2.4f, 6f );
				if ( a < 0.35f ) { handGoal[s] = belt; handRate = 10f; hunchTo = 0.25f; crouchTo = 0.3f; hpTo = 0.35f; }
				else if ( a < ReleaseSmash - 0.25f ) { var e = Ease( Seg( a, 0.35f, ReleaseSmash - 0.25f ) ); handGoal[s] = belt.Lerp( high, e ); handRate = 10f; leanTo = -0.2f * e; hpTo = -0.25f * e; }
				else if ( a < ReleaseSmash ) { var e = In( Seg( a, ReleaseSmash - 0.25f, ReleaseSmash ) ); handGoal[s] = high.Lerp( floor, e ); handRate = 30f; leanTo = 0.5f * e; crouchTo = 1.5f * e; hunchTo = 0.3f * e; }
				else { var r = Ease( Seg( a, ReleaseSmash + 0.3f, ReleaseSmash + 0.9f ) ); handGoal[s] = floor; handRate = 6f; leanTo = 0.5f * (1f - r); crouchTo = 1.5f * (1f - r); hunchTo = 0.3f * (1f - r); }
				break;
			}
			case Act.Leap:
			{
				fast = true;
				var h = a - hopStart;
				if ( h < LeapCrouch )
				{
					var p = Ease( Seg( h, 0f, LeapCrouch ) );
					crouchTo = 2.4f * p; leanTo = 0.35f * p; hunchTo = 0.2f * p; hpTo = -0.2f * p;
					armLTo = -0.9f * p; armRTo = -0.9f * p; outLTo = 0.4f; outRTo = 0.4f;
					tremble = 0.02f * p;
				}
				else if ( h < LeapCrouch + LeapAir )
				{
					// Up and over: arms high, then reaching down for the landing.
					var u = Seg( h, LeapCrouch, LeapCrouch + LeapAir );
					armLTo = MathX.Lerp( 2.6f, 1.2f, u ); armRTo = MathX.Lerp( 2.4f, 1.2f, u ); outLTo = 0.6f; outRTo = 0.6f;
					hpTo = MathX.Lerp( -0.35f, 0.3f, u ); leanTo = MathX.Lerp( -0.1f, 0.3f, u );
				}
				else
				{
					var since = h - LeapCrouch - LeapAir;
					var hold = 1f - Ease( Seg( since, 0.25f, LeapRecover ) );
					crouchTo = 2.5f * hold; leanTo = 0.45f * hold; hunchTo = 0.3f * hold; hpTo = 0.35f * hold;
					if ( HasJarHand ) { ikLTo = since < 0.6f ? 1f : 0f; handGoal[0] = new Vector3( -3.2f, 2.2f, 4.2f ); handRate = 14f; }
					armRTo = -0.3f * hold; outRTo = 0.9f * hold;
					tremble = 0.05f * MathF.Exp( -since * 5f );
				}
				break;
			}
			case Act.Grab:
			{
				fast = true;
				ikLTo = a < GrabReach + 1.1f || grabbed is not null ? 1f : 0f;
				if ( grabbed is not null )
				{
					// Up in front of its porthole, squeezing, peering at them.
					var since = a - MathF.Max( grabbedAt, GrabReach );
					var raise = Ease( Seg( since, 0f, 0.8f ) );
					handGoal[0] = new Vector3( -1.4f, 9f, 6f ).Lerp( new Vector3( -0.6f, 14.6f, 5.2f ), raise ) + new Vector3( 0.08f * MathF.Sin( a * 31f ), 0.08f * MathF.Sin( a * 27f ), 0f );
					handRate = 8f;
					leanTo = 0.05f; hpTo = 0.2f; hyTo = -0.12f; twistTo = 0.1f; armRTo = 0.4f; outRTo = 0.3f;
					tremble = 0.01f;
				}
				else if ( a < GrabReach )
				{
					// The lunge.
					var e = Ease( Seg( a, 0f, GrabReach ) );
					handGoal[0] = ToDiver( aim + Vector3.Up * 1f );
					handRate = 6f + 8f * e;
					leanTo = 0.6f * e; hunchTo = 0.4f * e; crouchTo = 2.6f * e; szTo = 1.3f * e; twistTo = -0.3f * e; hpTo = 0.35f * e; armRTo = -0.4f * e; outRTo = 0.6f * e;
				}
				else
				{
					// Missed (or thrown): the hand down on the sand, then up.
					var r = Ease( Seg( a, GrabReach + 0.4f, GrabReach + 1.1f ) );
					handGoal[0] = new Vector3( -2.4f, 2f, 6f );
					handRate = 18f;
					leanTo = 0.5f * (1f - r); crouchTo = 1.6f * (1f - r); hunchTo = 0.3f * (1f - r); szTo = 1f * (1f - r);
				}
				break;
			}
			case Act.Swipe:
			{
				fast = true;
				// One arm hauled back and out to its side, then a flat backhand across the front, low.
				var arm = SwipeArm;
				var side = arm == 1 ? 1f : -1f;
				var w = SwipeWindup;
				var sw = SwipeSwing;
				var end = w + sw + SwipeRecover;
				if ( arm == 1 ) { ikRTo = a < end - 0.2f ? 1f : 0f; poleTo = ikRTo; } else ikLTo = a < end - 0.2f ? 1f : 0f;
				Vector3 Mirror( Vector3 v ) => new( v.X * side, v.Y, v.Z );
				if ( a < w )
				{
					var p = Ease( Seg( a, 0f, w ) );
					handGoal[arm] = Mirror( new Vector3( 6.5f, 9.5f, -2.5f ) );
					poleGoal = Mirror( new Vector3( 0.7f, -0.2f, -0.7f ) ).Normalized();
					handRate = 12f;
					twistTo = -0.55f * side * p; crouchTo = 0.8f * p; leanTo = 0.1f * p; szTo = -0.3f * p;
				}
				else if ( a < w + sw )
				{
					var e = Seg( a, w, w + sw );
					var phi = MathX.Lerp( 1.5f, -1.4f, e * e * (3f - 2f * e) ) * side;
					var dir = new Vector3( MathF.Sin( phi ), 0f, MathF.Cos( phi ) );
					handGoal[arm] = dir * 6.5f + new Vector3( 0f, 8f, 0f );
					poleGoal = (dir * 0.9f + Vector3.Down * 0.3f).Normalized();
					handRate = 26f;
					twistTo = MathX.Lerp( -0.55f, 0.6f, e ) * side; crouchTo = 1.1f; leanTo = 0.3f; szTo = 0.6f; hpTo = 0.2f;
				}
				else
				{
					var r = Ease( Seg( a, w + sw, end ) );
					handGoal[arm] = Mirror( new Vector3( -2.5f, 8.5f, 4f ) ).Lerp( Mirror( new Vector3( 3f, 8f, 2f ) ), r );
					poleGoal = new Vector3( 0f, -0.4f, 1f ).Normalized();
					handRate = 6f;
					twistTo = 0.6f * side * (1f - r); crouchTo = 1.1f * (1f - r); leanTo = 0.3f * (1f - r);
				}
				break;
			}
			case Act.Anchor:
			{
				fast = true;
				// Wound back over its shoulder, hurled overarm, then hauled in hand over fist.
				var h = FreeHand;
				var side = h == 1 ? 1f : -1f;
				if ( h == 1 ) ikRTo = 1f; else ikLTo = 1f;
				var back = new Vector3( 3.2f * side, 15f, -3.4f );
				var hurl = new Vector3( 1.6f * side, 12f, 6.5f );
				var haul = new Vector3( 2.8f * side, 9f, 1f );
				if ( a < AnchorWindup )
				{
					var p = Ease( Seg( a, 0f, AnchorWindup * 0.8f ) );
					handGoal[h] = haul.Lerp( back, p );
					handRate = 10f;
					twistTo = -0.4f * side * p; leanTo = -0.12f * p; hpTo = -0.1f * p; crouchTo = 0.3f * p;
				}
				else if ( a < AnchorWindup + 0.3f )
				{
					handGoal[h] = hurl;
					handRate = 28f;
					twistTo = 0.4f * side; leanTo = 0.25f; szTo = 0.5f; hpTo = 0.2f;
				}
				else
				{
					// Hauling: the hand yanks back in beats.
					var yank = 0.5f + 0.5f * MathF.Sin( a * 12f );
					handGoal[h] = hurl.Lerp( haul, reelStart >= 0f ? 0.4f + 0.6f * yank : 0.2f );
					handRate = 14f;
					leanTo = -0.18f; crouchTo = 0.6f; twistTo = -0.2f * side * yank; tremble = reelStart >= 0f ? 0.02f : 0f;
				}
				break;
			}
			case Act.Pound:
			{
				fast = true;
				ikLTo = ikRTo = a < PoundHit + 0.6f ? 1f : 0f;
				var up = new Vector3( 1.4f, 19.5f, 1.2f );
				var down = new Vector3( 1.9f, 1.6f, 5.5f );
				if ( a < PoundHit - 0.25f )
				{
					var e = Ease( Seg( a, 0f, PoundHit - 0.35f ) );
					handGoal[0] = new Vector3( -up.X, up.Y, up.Z ); handGoal[1] = up;
					handRate = 5f + 4f * e;
					leanTo = -0.18f * e; crouchTo = 0.3f * e; hpTo = -0.3f * e; szTo = -0.4f * e;
					tremble = 0.02f * e;
				}
				else if ( a < PoundHit )
				{
					var e = In( Seg( a, PoundHit - 0.25f, PoundHit ) );
					handGoal[0] = new Vector3( -up.X, up.Y, up.Z ).Lerp( new Vector3( -down.X, down.Y, down.Z ), e ); handGoal[1] = up.Lerp( down, e );
					handRate = 30f;
					leanTo = 0.55f * e; crouchTo = 2.2f * e; hunchTo = 0.45f * e; hpTo = 0.35f * e; szTo = 0.5f * e;
				}
				else
				{
					var r = Ease( Seg( a, PoundHit + 0.4f, PoundHit + 1.2f ) );
					handGoal[0] = new Vector3( -down.X, down.Y, down.Z ); handGoal[1] = down;
					handRate = 6f;
					leanTo = 0.55f * (1f - r); crouchTo = 2.2f * (1f - r); hunchTo = 0.45f * (1f - r); hpTo = 0.35f * (1f - r);
					tremble = 0.05f * MathF.Exp( -(a - PoundHit) * 4f );
				}
				break;
			}
			case Act.Dead:
			{
				fast = true;
				if ( !deathFeetSet ) { deathFeetSet = true; deathFoot[0] = foot[0]; deathFoot[1] = foot[1]; }
				ShowHeldJar( false );
				if ( d < DeathRear )
				{
					// Rears back, arms flung up.
					var e = Ease( d / DeathRear );
					leanTo = -0.35f * e; hpTo = -0.5f * e; armLTo = 2.7f; armRTo = 2.5f; outLTo = 0.9f; outRTo = 0.9f; crouchTo = 0.2f;
				}
				else if ( d < DeathClutch )
				{
					// Clutches its helmet, reeling.
					ikLTo = ikRTo = 1f;
					handGoal[0] = new Vector3( -2.1f, 15.2f, 0.7f );
					handGoal[1] = new Vector3( 2.1f, 15.2f, 0.7f );
					handRate = 9f;
					leanTo = -0.15f; rollTo = 0.15f * MathF.Sin( d * 4f ); hyTo = 0.3f * MathF.Sin( d * 6f ); hpTo = -0.2f; crouchTo = 0.3f;
				}
				else
				{
					// Down on its knees, slumped, one hand propping it up; then it swells, its head tipping back.
					kneelTo = 1f;
					ikLTo = 1f;
					handGoal[0] = new Vector3( -3f, 0.9f, 4.6f );
					handRate = 6f;
					armRTo = 0.3f; outRTo = 0.2f;
					var swell = Ease( Seg( d, DeathSlump, DeathBurst ) );
					puffTo = swell;
					leanTo = 0.35f * (1f - swell) + 0.05f; hunchTo = 0.4f * (1f - swell); hpTo = 0.45f - 0.95f * swell;
					tremble = 0.015f + 0.05f * swell;
					hyTo = 0.12f * MathF.Sin( t * 23f ) * swell;
				}
				break;
			}
		}

		// Covering a weak spot with a hand while it rests.
		if ( act == Act.Walk && GuardIndex >= 0 && armGone[guardArm] == 0 )
		{
			if ( guardArm == 0 ) ikLTo = 1f; else ikRTo = 1f;
			handGoal[guardArm] = GuardGoal( GuardIndex, guardArm );
			handRate = 12f;
			hunchTo += 0.15f;
		}

		// ---- Springs ----
		var freq = fast ? 4.5f : 2.4f;
		var damp = fast ? 0.55f : 0.65f;
		SmoothKit.Spring( ref lean, ref leanV, leanTo, freq, damp, dt );
		SmoothKit.Spring( ref hunch, ref hunchV, hunchTo, freq, damp, dt );
		SmoothKit.Spring( ref twist, ref twistV, twistTo, freq, damp, dt );
		SmoothKit.Spring( ref roll, ref rollV, rollTo, freq, damp, dt );
		SmoothKit.Spring( ref crouch, ref crouchV, crouchTo, fast ? 5f : 2.5f, damp, dt );
		SmoothKit.Spring( ref shiftX, ref shiftXV, sxTo, 2.4f, 0.8f, dt );
		SmoothKit.Spring( ref shiftZ, ref shiftZV, szTo, fast ? 3.5f : 2f, 0.7f, dt );
		SmoothKit.Spring( ref headPitch, ref headPitchV, hpTo, fast ? 5f : 3f, 0.6f, dt );
		SmoothKit.Spring( ref headYaw, ref headYawV, hyTo, 4f, 0.6f, dt );
		SmoothKit.Spring( ref armL, ref armLV, armLTo, fast ? 4.5f : 2.4f, damp, dt );
		SmoothKit.Spring( ref armR, ref armRV, armRTo, fast ? 4.5f : 2.4f, damp, dt );
		SmoothKit.Spring( ref outL, ref outLV, outLTo, fast ? 4.5f : 2.4f, damp, dt );
		SmoothKit.Spring( ref outR, ref outRV, outRTo, fast ? 4.5f : 2.4f, damp, dt );
		// Down on its knees: it drops, the last of the way at once (the knees hit the sand).
		kneel = kneelTo > kneel ? MathF.Min( 1f, kneel + dt * MathX.Lerp( 0.6f, 4f, kneel ) * 1.3f ) : MathF.Max( 0f, kneel - dt );
		puff = MathX.Lerp( puff, puffTo, 1f - MathF.Exp( -10f * dt ) );
		for ( var s = 0; s < 2; s++ ) ikW[s] = Mathf.MoveToward( ikW[s], s == 0 ? ikLTo : ikRTo, dt * 4f );
		poleW = Mathf.MoveToward( poleW, poleTo, dt * 4f );

		// ---- The body over the feet ----
		var feet = new Vector3[2];
		for ( var s = 0; s < 2; s++ )
		{
			feet[s] = act == Act.Stomp && s == StompFoot ? stompPlant : foot[s];
			if ( dead && deathFeetSet )
			{
				// Kneeling: the boots end up behind the knees, toes dug in.
				var behind = deathFoot[s] - forward * 3.4f;
				behind = behind with { Y = GroundAt( behind ) + 0.9f };
				foot[s] = deathFoot[s].Lerp( behind, kneel );
				feet[s] = foot[s];
			}
		}
		var mid = (feet[0] + feet[1]) * 0.5f;
		canvasMat?.SetShaderParameter( GroundName, ground );
		canvasDarkMat?.SetShaderParameter( GroundName, ground );
		if ( canvasMat is not null ) { carve?.Mirror( canvasMat, GroundName, ground ); carve?.Mirror( canvasDarkMat, GroundName, ground ); }
		var stepping = MathF.Max( stepT[0] < 1f ? MathF.Sin( stepT[0] * MathF.PI ) : 0f, stepT[1] < 1f ? MathF.Sin( stepT[1] * MathF.PI ) : 0f );
		bob = MathX.Lerp( bob, stepping * 0.35f, 1f - MathF.Exp( -10f * dt ) );
		var swellScale = 1f + 0.34f * puff;
		var pelvis = new Vector3( mid.X, GlobalPosition.Y + HipY - 0.35f + bob - crouch - kneel * 3.9f - LegDrop, mid.Z ) + right * shiftX + forward * shiftZ;
		body.GlobalTransform = new Transform3D( basis * Basis.FromScale( Vector3.One * swellScale ), pelvis - Vector3.Up * HipY * swellScale );
		var shake = tremble > 0f ? new Vector3( MathF.Sin( t * 41f ), MathF.Sin( t * 37f + 1f ), MathF.Sin( t * 47f + 2f ) ) * tremble : Vector3.Zero;
		chest.Rotation = new Vector3( -lean - hunch * 0.5f + shake.X, twist + shake.Y, roll + 0.04f * MathF.Sin( t * 0.9f ) + shake.Z );
		helmet.Rotation = new Vector3( -(headPitch + hunch * 0.6f) + shake.Z * 1.5f, headYaw + 0.08f * MathF.Sin( t * 0.5f ), shake.X );

		// Legs to the boots, knees forward; swelling, they puff out too.
		var girth = Basis.FromScale( new Vector3( 1f + 0.3f * puff, 1f, 1f + 0.3f * puff ) );
		for ( var s = 0; s < 2; s++ )
		{
			var hip = body.ToGlobal( new Vector3( s == 0 ? -HipX : HipX, HipY - 0.2f, 0f ) );
			if ( legGone[s] == 2 )
			{
				// Off at the knee: the thigh rests its stump on the sand.
				thighs[s].GlobalTransform = new Transform3D( DownAlong( (foot[s] - hip).SafeNormal(), forward ) * girth, hip );
				continue;
			}
			var bend = (forward + right * (s == 0 ? -0.15f : 0.15f)).Normalized();
			var (upper, lower) = Reach( hip, foot[s], Thigh, Shin, bend );
			var knee = hip + upper * Thigh;
			thighs[s].GlobalTransform = new Transform3D( DownAlong( upper, forward ) * girth, hip );
			shins[s].GlobalTransform = new Transform3D( DownAlong( lower, forward ) * girth, knee );
			var ankle = knee + lower * Shin;
			// The stomping boot tips its toe down as it rises; kneeling, the toes dig in.
			var pitch = (act == Act.Stomp && s == StompFoot ? -0.35f * lift : 0f) - 1.2f * kneel;
			if ( legGone[s] == 0 ) boots[s].GlobalTransform = new Transform3D( new Basis( right, pitch ) * basis, ankle + Vector3.Down * 0.15f );
		}

		// ---- Arms: hanging and swinging by angle, or reaching for a goal, blended ----
		var walkSwing = MathF.Sin( t * 2.2f ) * 0.2f * MathF.Abs( moving );
		if ( armGone[0] < 2 ) shoulders[0].Rotation = new Vector3( armL + walkSwing, 0f, -0.25f - outL );
		if ( armGone[1] < 2 ) shoulders[1].Rotation = new Vector3( armR - walkSwing, 0f, 0.25f + outR );
		if ( armGone[0] == 0 ) elbows[0].Rotation = new Vector3( 0.35f, 0f, 0f );
		if ( armGone[1] == 0 ) { elbows[1].Rotation = new Vector3( 0.4f, 0f, 0f ); netPole.Rotation = new Vector3( -0.9f + armR * 0.2f, 0f, 0f ); }
		var scale = ChestScale * swellScale;
		for ( var s = 0; s < 2; s++ )
		{
			if ( armGone[s] > 0 ) continue;
			if ( ikW[s] < 0.001f ) { handAt[s] = ToDiver( hands[s].GlobalPosition ); continue; }
			handAt[s] = handAt[s].Lerp( handGoal[s], 1f - MathF.Exp( -handRate * dt ) );
			var shoulder = shoulders[s].GlobalPosition;
			var side = s == 0 ? -right : right;
			var (upper, lower) = Reach( shoulder, FromDiver( handAt[s] ), UpperArm * scale, (Forearm + 0.6f) * scale, (side * 0.6f - forward * 0.5f + Vector3.Down * 0.6f).Normalized() );
			Blend( shoulders[s], DownAlong( upper, forward ), ikW[s] );
			Blend( elbows[s], DownAlong( lower, forward ), ikW[s] );
		}
		// The net pole: pointed where the move wants the hoop.
		if ( !HasNet ) { }
		else if ( poleW > 0.001f )
		{
			poleAt = poleAt.Lerp( poleGoal, 1f - MathF.Exp( -handRate * dt ) ).Normalized();
			Blend( netPole, Basis.LookingAt( DirFromDiver( poleAt ), MathF.Abs( poleAt.Y ) > 0.95f ? forward : Vector3.Up ), poleW );
		}
		else poleAt = ToDiver( GlobalPosition + (HoopAt - HandAt( 1 )) ).Normalized();

		// ---- The eye: it looks for the nearest player; it glows hot charging the flash, and swelling ----
		var charge = FlashCharging ? MathX.Clamp( a / FlashCharge, 0f, 1f ) : 0f;
		var flare = act == Act.Flash && a >= FlashCharge ? MathF.Max( 0f, 1f - (a - FlashCharge) * 2.5f ) : 0f;
		eyeGlow.EmissionEnergyMultiplier = (1.4f + charge * 8f + flare * 30f + puff * 6f) * (act == Act.Suffocate ? 0.25f + 0.2f * MathF.Sin( t * 13f ) : 1f);
		if ( glassPaint is not null ) glassPaint.EmissionEnergyMultiplier = 0.15f + charge * 3f + flare * 12f + (Enraged ? 0.2f + 0.15f * MathF.Sin( t * 3f ) : 0f) + puff * (2f + 1.5f * MathF.Sin( t * 18f ));
		if ( portLight is not null ) { portLight.LightEnergy = 2f + charge * 10f + flare * 40f + puff * 8f; portLight.OmniRange = 9f + flare * 30f; }
		if ( Nearest is { } prey && eyeBall is not null && !dead )
		{
			var local = helmet.GlobalBasis.Orthonormalized().Inverse() * (prey.RealPosition + Vector3.Up - eyeBall.GlobalPosition).Normalized();
			eyeBall.Position = new Vector3( MathX.Clamp( local.X, -0.5f, 0.5f ) * 0.35f, 0.1f + MathX.Clamp( local.Y, -0.5f, 0.5f ) * 0.3f, -2.35f );
		}
		// Cut hoses whip and vent.
		for ( var s = 0; s < 2; s++ )
			if ( ventSide[s] && Rng.Float() < 0.5f )
				GpuFx.Bubble( chest.ToGlobal( new Vector3( s == 0 ? -0.9f : 0.9f, 6.1f, 1.45f ) ) + Rng.InSphere( 0.3f ), Rng.Float( 0.08f, 0.2f ), 0f, Rng.Float( 0.8f, 1.6f ) );
		if ( act == Act.Walk && Rng.Float() < dt * 1.5f ) GpuFx.Bubble( PortholeAt + Vector3.Up * 2.5f, Rng.Float( 0.12f, 0.25f ), 0f, 2f );
	}

	static float Ease( float x ) => SmoothKit.Ease( x );

	/// <summary> In the air mid-leap (the boots hang). </summary>
	bool Airborne => act == Act.Leap && (float)sinceAct - hopStart >= LeapCrouch && (float)sinceAct - hopStart < LeapCrouch + LeapAir;

	/// <summary> How high the end of a leg rests above the sand: the boot's ankle, an ankle stump, or a knee stump. </summary>
	float FootY( int s ) => legGone[s] switch { 0 => AnkleY, 1 => 0.3f, _ => 0.6f };

	/// <summary> Turns a joint toward a basis by a weight (keeping its scale). </summary>
	static void Blend( Node3D joint, Basis goal, float weight )
	{
		var now = joint.GlobalBasis;
		// Kept uniform: a sheared parent would otherwise let the scale drift a little every frame (and Jolt refuses it).
		var scale = Vector3.One * ((now.Scale.X + now.Scale.Y + now.Scale.Z) / 3f);
		var from = now.Orthonormalized().GetRotationQuaternion();
		var to = goal.Orthonormalized().GetRotationQuaternion();
		joint.GlobalBasis = new Basis( from.Slerp( to, MathX.Clamp( weight, 0f, 1f ) ) ) * Basis.FromScale( scale );
	}
}
