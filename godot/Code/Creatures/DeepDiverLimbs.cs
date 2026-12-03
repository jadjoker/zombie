using Godot;

/// <summary>
/// The Deep Diver's arms and legs break off in pieces (user's ask): shot enough, a forearm tears off at the elbow (the hand
/// and, on the right, the net with it), an arm at the shoulder, a boot at the ankle, a leg at the knee. Each piece falls as a
/// sinking gib with a torn end, and the stump left on the diver gets a real torn end (<see cref="GibKit.Stump"/>) that jets
/// goo hard and keeps spurting for the rest of the fight. Losing the net stops Net Sweep, losing the left hand stops the jars;
/// a boot off, it plants on the ankle stump; a leg off at the knee, it kneels on that thigh and limps. The host decides from
/// the damage (<see cref="ForearmShare"/> and the rest, shares of its health shot into that piece); joiners get the breaks
/// in the snapshot. Thighs only come off in the death burst.
/// </summary>
public partial class DeepDiver
{
	/// <summary> How much of each arm is gone (0 whole, 1 off at the elbow, 2 off at the shoulder) and each leg (0 whole, 1 the boot, 2 off at the knee). </summary>
	readonly int[] armGone = new int[2], legGone = new int[2];
	/// <summary> Damage shot into each piece: [side, forearm / upper arm / boot / shin]. </summary>
	readonly float[,] limbTaken = new float[2, 4];
	public float ForearmShare = 0.035f, UpperArmShare = 0.05f, BootShare = 0.03f, ShinShare = 0.05f;
	public static int LimbsLost;
	public int ArmGone( int side ) => armGone[side];
	public int LegGone( int side ) => legGone[side];
	public bool HasNet => armGone[1] == 0;
	public bool HasJarHand => armGone[0] == 0;
	/// <summary> Walking slows as it loses its legs. </summary>
	float Limp => 1f - 0.14f * (legGone[0] + legGone[1]);
	/// <summary> How far the pelvis drops for what is gone from the legs (kneeling on a thigh, standing on an ankle stump). </summary>
	float LegDrop
	{
		get
		{
			var drop = 0f;
			for ( var s = 0; s < 2; s++ ) drop = MathF.Max( drop, legGone[s] == 2 ? HipY - 0.55f - Thigh - 0.6f : legGone[s] == 1 ? AnkleY - 0.3f : 0f );
			return drop;
		}
	}

	const int SegForearm = 0, SegUpperArm = 1, SegBoot = 2, SegShin = 3;

	static float ToSegment( Vector3 p, Vector3 a, Vector3 b )
	{
		var ab = b - a;
		var t = ab.LengthSquared() < 1e-6f ? 0f : MathX.Clamp( (p - a).Dot( ab ) / ab.LengthSquared(), 0f, 1f );
		return p.DistanceTo( a + ab * t );
	}

	/// <summary> The piece of an arm or leg a hit landed on (side, segment), or side -1 (a thigh, or nothing left there). </summary>
	(int Side, int Seg) LimbAt( int index, Vector3 p )
	{
		var best = (-1, -1);
		var bestD = 2.4f;
		void Try( int side, int seg, Vector3 a, Vector3 b ) { var d = ToSegment( p, a, b ); if ( d < bestD ) { bestD = d; best = (side, seg); } }
		for ( var s = 0; s < 2; s++ )
		{
			if ( index == ArmIndex )
			{
				if ( armGone[s] == 0 ) Try( s, SegForearm, elbows[s].GlobalPosition, hands[s].GlobalPosition );
				if ( armGone[s] < 2 ) Try( s, SegUpperArm, shoulders[s].GlobalPosition, elbows[s].GlobalPosition );
			}
			else if ( index is LegIndex or BootIndex )
			{
				if ( legGone[s] == 0 ) Try( s, SegBoot, boots[s].GlobalPosition + Vector3.Up * 0.3f, boots[s].ToGlobal( new Vector3( 0f, 0.3f, -1.5f ) ) );
				if ( legGone[s] < 2 ) Try( s, SegShin, shins[s].GlobalPosition, shins[s].ToGlobal( Vector3.Down * (Shin - 0.4f) ) );
			}
		}
		return best;
	}

	/// <summary> Host: damage into an arm or leg piece; enough and it breaks off. </summary>
	void HurtLimb( int index, Vector3 position, float damage )
	{
		if ( Puppet || IsDead || index is not (ArmIndex or LegIndex or BootIndex) ) return;
		var (side, seg) = LimbAt( index, position );
		if ( side < 0 ) return;
		limbTaken[side, seg] += damage;
		var share = seg switch { SegForearm => ForearmShare, SegUpperArm => UpperArmShare, SegBoot => BootShare, _ => ShinShare };
		if ( limbTaken[side, seg] >= health.MaxHealth * share ) Sever( side, seg );
	}

	/// <summary> Tests and the dev menu: break a piece off now. </summary>
	public void BreakLimb( int side, int seg ) => Sever( side, seg );

	/// <summary> A piece tears off: it falls as a gib with a torn end, the stump left jets goo and keeps spurting. </summary>
	void Sever( int side, int seg )
	{
		if ( body is null || act == Act.Dead ) return;
		WoundPaint();
		Node3D piece, stumpOn;
		Vector3 joint, outward;
		float radius;
		Node3D extra = null;
		switch ( seg )
		{
			case SegForearm:
				if ( armGone[side] >= 1 ) return;
				piece = elbows[side]; stumpOn = shoulders[side]; radius = 1.05f;
				joint = piece.GlobalPosition; outward = -piece.GlobalBasis.Y.Normalized();
				armGone[side] = 1;
				break;
			case SegUpperArm:
				if ( armGone[side] >= 2 ) return;
				piece = shoulders[side]; stumpOn = chest; radius = 1.3f;
				joint = piece.GlobalPosition; outward = (piece.GlobalPosition - chest.ToGlobal( new Vector3( 0f, 1.6f, 0f ) )).SafeNormal();
				armGone[side] = 2;
				break;
			case SegBoot:
				if ( legGone[side] >= 1 ) return;
				piece = boots[side]; stumpOn = shins[side]; radius = 0.95f;
				outward = -shins[side].GlobalBasis.Y.Normalized();
				joint = shins[side].ToGlobal( Vector3.Down * (Shin - 0.3f) );
				legGone[side] = 1;
				break;
			default:
				if ( legGone[side] >= 2 ) return;
				piece = shins[side]; stumpOn = thighs[side]; radius = 1.15f;
				outward = -thighs[side].GlobalBasis.Y.Normalized();
				joint = piece.GlobalPosition;
				if ( legGone[side] == 0 ) extra = boots[side];
				legGone[side] = 2;
				break;
		}
		if ( piece is null || !IsInstanceValid( piece ) || stumpOn is null || !IsInstanceValid( stumpOn ) ) return;
		LimbsLost++;
		var arm = seg is SegForearm or SegUpperArm;
		var fling = (outward * 5f + (joint - GlobalPosition).Flat().SafeNormal() * 6f + Vector3.Up * (arm ? 9f : 5f) + Rng.InSphere( 2f ));
		// The torn end on the piece, then it falls.
		GibKit.CapPiece( Gibs, piece, joint, -outward, radius );
		var g = Detach( piece, fling, radius * 1.2f, arm ? 40f : 60f, seg == SegBoot ? GibKind.Armour : GibKind.Shell );
		if ( g is not null )
		{
			var jet = new GooJet { Color = Goo, Lifetime = 3f, Strength = 1.2f };
			piece.AddChild( jet );
			jet.GlobalTransform = new Transform3D( Basis.LookingAt( -outward, MathF.Abs( outward.Y ) > 0.95f ? Forward : Vector3.Up ), joint );
		}
		if ( extra is not null && IsInstanceValid( extra ) ) Detach( extra, fling * 0.8f + Rng.InSphere( 2f ), 1.2f, 120f, GibKind.Armour );
		// The stump: a torn end that jets hard, then keeps spurting in beats (a gash that never stops).
		var stump = GibKit.Stump( Gibs, stumpOn, joint, outward, radius, 12f );
		var surge = new GooJet { Color = Goo, Lifetime = 6f, Strength = 2.4f };
		stumpOn.AddChild( surge );
		surge.GlobalTransform = new Transform3D( Basis.LookingAt( outward, MathF.Abs( outward.Y ) > 0.95f ? Forward : Vector3.Up ), joint );
		var pin = Pin( stumpOn, joint, outward, "Stump Bleed" );
		holes.Add( new Hole { At = pin, Age = 0f, Life = 999f, Gash = true } );
		// The tear itself.
		gore?.GooBurst( joint, outward, Goo, 50, 650f, 3.5f );
		gore?.GooBurst( joint, -outward, Goo, 20, 400f, 3f );
		GibKit.Chips( Gibs, joint, outward, -outward, 0.3f, 4, 1.6f );
		for ( var i = 0; i < 14; i++ ) GpuFx.Bubble( joint + Rng.InSphere( 0.8f ), Rng.Float( 0.1f, 0.3f ), 0f, Rng.Float( 1f, 2f ) );
		Sfx.Play( "gib", joint, 1.3f, 0.6f );
		Sfx.Play( "trident_flesh", joint, 1.2f, 0.5f );
		Sfx.Play( "hull_groan", PortholeAt, 1.4f, 0.75f );
		ShakeNear( joint, 0.35f, 40f );
		if ( seg == SegForearm && side == 0 ) ShowHeldJar( false );
		Say( arm ? (seg == SegForearm && side == 1 ? "ITS NET ARM IS OFF" : "ITS ARM IS OFF") : seg == SegBoot ? "ITS BOOT IS OFF" : "ITS LEG IS OFF" );
		if ( !Puppet ) { ReleaseScooped(); Begin( Act.Stagger ); }
		_ = stump;
	}

	/// <summary> The snapshot's limb bits: two per arm and leg. </summary>
	int LimbBits => armGone[0] << 4 | armGone[1] << 6 | legGone[0] << 8 | legGone[1] << 10;

	void ReadLimbs( int flags )
	{
		for ( var s = 0; s < 2; s++ )
		{
			var arm = (flags >> (4 + 2 * s)) & 3;
			if ( arm > armGone[s] ) Sever( s, arm == 1 ? SegForearm : SegUpperArm );
			var leg = (flags >> (8 + 2 * s)) & 3;
			if ( leg > legGone[s] ) Sever( s, leg == 1 ? SegBoot : SegShin );
		}
	}
}
