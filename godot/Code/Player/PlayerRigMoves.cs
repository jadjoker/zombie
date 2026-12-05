using Godot;

/// <summary>
/// Third person poses for the robots' mouse 4 moves that had none: Hook-Bot's grapple (the free hand reaching along the
/// line), Eel-Bot's ride (superman along the flight) and Pinball-Bot's roll (tucked into a ball that rolls along the
/// ground), and the downed pose in co-op. The frame moves in
/// `MoveFrame`; the spine, head, arms and legs blend toward each move's pose in s&box character space.
/// </summary>
public partial class PlayerRig
{
	float rollBlend, slingBlend, zipBlend, rollAngle, rollHeading, downBlend;
	/// <summary> The spread roll: the body's turn relative to the glass ball, set as the roll starts (it turns with the ball after). </summary>
	Basis spreadOffset;
	bool spreadSet;
	/// <summary> The robot's size strapped in the glass ball (`--rolllooks` checks every hand and foot stays inside). </summary>
	public const float SpreadScale = 0.68f;
	float SpreadBlend => Jetpack.RollSpreads ? Ease( rollBlend ) : 0f;
	float TuckBlend => Jetpack.RollSpreads ? 0f : Ease( rollBlend );
	Vector3 lastFeet;

	/// <summary> For tests: where one of the rig's bones is in the world, and whether a move has put the gun away. </summary>
	public Vector3 BoneAt( string name ) => ready && bones.TryGetValue( name, out var b ) ? skeleton.GlobalTransform * skeleton.GetBoneGlobalPose( b ).Origin : controller.GlobalPosition;
	public bool GunPutAway => MoveHidesGun;

	/// <summary> 0 to 1 over a move's beat: up fast, then easing back down by `length` seconds after `at`. </summary>
	static float Kick( double at, float length, float rise = 0.06f )
	{
		var t = (float)(Clock.Now - at);
		if ( t < 0f || t > length ) return 0f;
		var k = 1f - t / length;
		return MathF.Min( 1f, t / rise ) * (1f - (1f - k) * (1f - k));
	}

	static float Ease( float t ) { t = MathX.Clamp( t, 0f, 1f ); return t * t * (3f - 2f * t); }

	/// <summary> Hides the gun while a move needs both hands (or there is nothing to hold it in). </summary>
	bool MoveHidesGun => downBlend > 0.3f || rollBlend > 0.3f;

	void MoveBlends( float dt )
	{
		// Downed (co-op): flat on its back, one arm up for help.
		downBlend = MathX.Approach( downBlend, controller.Downed ? 1f : 0f, dt * (controller.Downed ? 4f : 3f) );
		if ( jet is null ) return;
		var alive = survivor?.IsAlive ?? true;
		rollBlend = MathX.Approach( rollBlend, jet.Rolling && alive ? 1f : 0f, dt * (jet.Rolling ? 8f : 5f) );
		slingBlend = MathX.Approach( slingBlend, jet.Slinging && !controller.IsOnGround && alive ? 1f : 0f, dt * 7f );
		zipBlend = MathX.Approach( zipBlend, jet.Zipping ? 1f : 0f, dt * 12f );
	}

	/// <summary> The character frame for the moves: rolling, flying on the bungee, flat on its back. </summary>
	void MoveFrame( float dt, Basis yawRot, Vector3 feet, float hips, ref Basis rot, ref Vector3 pos )
	{
		MoveBlends( dt );
		// The way it travels, from where the feet went (a teleport or a shove counts as much as walking).
		var heading = ((feet - lastFeet) / MathF.Max( dt, 0.001f )).Flat();
		if ( heading.Length() > 30f ) heading = Vector3.Zero;
		lastFeet = feet;
		if ( downBlend > 0.001f )
		{
			// On its back along the way it faces, the pelvis on the sand, rocking a little as it crawls.
			var e = Ease( downBlend );
			var rock = MathF.Sin( (float)Clock.Now * 5f ) * 4f * MathX.Clamp( heading.Length(), 0f, 1f );
			var back = yawRot * new Angles( -78f, 0f, rock ).ToBasis();
			rot = new Basis( rot.GetRotationQuaternion().SafeSlerp( back.GetRotationQuaternion(), e ) );
			var pelvis = feet + Vector3.Up * MathX.Lerp( hips, 0.2f, e );
			pos = pelvis - rot * (Vector3.Up * hips);
		}
		if ( rollBlend > 0.001f )
		{
			// A ball about half a metre across the middle, rolling along the way it travels.
			const float radius = 0.5f, centre = 0.95f;
			if ( heading.Length() > 0.5f ) rollHeading = MathF.Atan2( -heading.X, -heading.Z ) * 180f / MathF.PI;
			else if ( rollBlend < 0.05f ) rollHeading = bodyYaw;
			rollAngle = (rollAngle + MathX.Deg( heading.Length() * dt / radius )) % 360f;
			var ball = new Angles( 0f, rollHeading, 0f ).ToBasis() * new Angles( 40f + rollAngle, 0f, 0f ).ToBasis();
			if ( Jetpack.RollSpreads && jet?.RollShellBasis is { } shell )
			{
				// Strapped in like Axel (user's ask): facing the way it rolls, arms out along the ball's axle and legs out to the glass in an X, turning
				// with the ball as it rolls.
				if ( !spreadSet )
				{
					var travel = controller.Velocity.Flat();
					if ( travel.Length() < 0.5f ) travel = -yawRot.Z;
					var start = Shapes.LookAt( travel.Normalized() );
					spreadOffset = shell.Inverse() * start;
					spreadSet = true;
				}
				ball = (shell * spreadOffset).Orthonormalized();
			}
			var e = Ease( rollBlend );
			rot = new Basis( rot.GetRotationQuaternion().SafeSlerp( ball.GetRotationQuaternion(), e ) );
			// Spread straight, the robot is taller than the ball: it shrinks to fit while it rolls (user's ask: a straight X).
			rot *= Basis.FromScale( Vector3.One * MathX.Lerp( 1f, SpreadScale, SpreadBlend ) );
			var middle = feet + Vector3.Up * MathX.Lerp( centre, Jetpack.RollCentresRobot ? Jetpack.ShellRadius - 0.16f : radius, e );
			pos = middle - rot * (Vector3.Up * (centre + 0.12f * SpreadBlend));   // spread: the X's middle (a little above the hips) in the ball's
		}
		else rollAngle = 0f;
		if ( jet is null || !jet.Rolling ) spreadSet = false;
		if ( slingBlend > 0.001f && controller.Velocity.Length() > 0.5f )
		{
			// Superman along the flight: head first, belly down.
			var dir = controller.Velocity.Normalized();
			var belly = Vector3.Down - dir * Vector3.Down.Dot( dir );
			if ( belly.Length() < 0.2f ) belly = -yawRot.Z;
			var superman = Basis.LookingAt( belly.Normalized(), dir );
			rot = new Basis( rot.GetRotationQuaternion().SafeSlerp( superman.GetRotationQuaternion(), Ease( slingBlend ) ) );
			pos = feet + Vector3.Up * hips - rot * (Vector3.Up * hips);
		}
	}

	/// <summary> The spine for the moves: hunched for the roll. </summary>
	Basis MoveSpine( Basis spineRot )
	{
		var pitch = 45f * TuckBlend;
		return MathF.Abs( pitch ) < 0.01f ? spineRot : SAng( pitch, 0f, 0f ) * spineRot;
	}

	/// <summary> The head tucks down into the roll. </summary>
	Basis MoveHead( Basis head ) => rollBlend > 0.001f ? SAng( 40f * TuckBlend, 0f, 0f ) * head : head;

	/// <summary> An arm's wrist target and elbow pole for the moves (character space, inches). </summary>
	void MoveArm( string s, float side, Vector3 shoulder, float reach, ref Vector3 wristRef, ref Vector3 poleRef )
	{
		var now = (float)Clock.Now;
		var wrist = wristRef; var pole = poleRef;
		void To( Vector3 dir, float amount, Vector3 bend, float w )
		{
			if ( w <= 0.001f ) return;
			wrist = wrist.Lerp( shoulder + dir.Normalized() * reach * amount, w );
			pole = pole.Normalized().Lerp( bend.Normalized(), w );
		}
		// Downed: the left arm raised for help, waving; the right on the chest.
		if ( downBlend > 0.001f )
		{
			if ( s == "L" ) To( new Vector3( 0.55f, side * 0.25f + 0.15f * MathF.Sin( now * 4f ), 0.8f ), 0.95f, new Vector3( -0.3f, side, 0f ), Ease( downBlend ) );
			else To( new Vector3( 0.6f, -side * 0.3f, -0.1f ), 0.5f, new Vector3( 0f, side, -0.5f ), Ease( downBlend ) );
		}
		// The grapple: the free hand reaching along the line.
		if ( s == "L" && zipBlend > 0.001f && jet is not null ) To( CharDir( jet.SurgeDirection ), 0.95f, new Vector3( 0f, side, -1f ), zipBlend );
		// The sling: one fist punched out ahead like a flying hero (the other keeps the gun).
		if ( s == "L" ) To( new Vector3( 0.3f, side * 0.2f, 1f ), 0.95f, new Vector3( -0.3f, side, 0f ), Ease( slingBlend ) );
		// The roll: hugging the knees.
		To( new Vector3( 0.7f, side * 0.15f, -0.75f ), 0.75f, new Vector3( 0f, side, 0.2f ), TuckBlend );
		// The spread roll: a straight X, arms out and up to the glass.
		To( new Vector3( 0f, side * 1f, 0.75f ), 0.99f, new Vector3( -1f, side * 0.3f, 0f ), SpreadBlend );
		wristRef = wrist; poleRef = pole;
	}

	/// <summary> A leg's ankle target and knee pole for the moves (character space, inches). </summary>
	void MoveLeg( string s, float side, Vector3 hip, float length, ref Vector3 ankleRef, ref Vector3 poleRef )
	{
		var now = (float)Clock.Now;
		var ankle = ankleRef; var pole = poleRef;
		void To( Vector3 target, Vector3 bend, float w )
		{
			if ( w <= 0.001f ) return;
			ankle = ankle.Lerp( target, w );
			pole = pole.Lerp( bend, w );
		}
		// Downed: one knee up, the other leg out.
		if ( downBlend > 0.001f )
			To( side > 0f ? hip + new Vector3( 8f, side * 2f, -length * 0.6f ) : hip + new Vector3( -1f, side * 3f, -length * 0.95f ), new Vector3( 30f, 0f, 0f ), Ease( downBlend ) );
		// The grapple: trailing straight behind along the line.
		To( hip + new Vector3( -3f, side * 1.2f, -length * 0.97f ), new Vector3( 30f, 0f, 0f ), zipBlend );
		// The sling: straight back, a little flutter.
		To( hip + new Vector3( -2f + MathF.Sin( now * 14f + side ) * 1.5f, side * 1.5f, -length * 0.96f ), new Vector3( 30f, 0f, 0f ), Ease( slingBlend ) );
		// The roll: knees tucked up to the chest.
		To( hip + new Vector3( 13f, side * 3f, -7f ), new Vector3( 30f, 0f, 20f ), TuckBlend );
		// The spread roll: a straight X, legs out and down to the glass.
		To( hip + new Vector3( 0f, side * length * 0.5f, -length * 0.85f ), new Vector3( 30f, side * 4f, 0f ), SpreadBlend );
		ankleRef = ankle; poleRef = pole;
	}

	/// <summary> The third person Pinball-Bot guns move like the ones in view: the flippers flick up, the plunger pulls. </summary>
	void PinballParts( PlayerWeapon weapon, Node3D root )
	{
		if ( weapon.Flippers ) PinballModels.PoseFlippers( root, weapon.FlipSwing( true ), weapon.FlipSwing( false ) );
		if ( weapon.Pinball ) PinballModels.PoseLauncher( root, weapon.SpringPull, weapon.Ammo, weapon.MagazineSize, weapon.TimeSinceShot );
	}
}
