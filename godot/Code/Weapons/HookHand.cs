using Godot;

/// <summary>
/// The Hook-Bot's left hand is an iron hook (user's ask 12/11: a classic pirate's, in place of the cutlass): a leather cuff
/// with brass bands on the wrist, a short iron shank, the hook curling over with a sharp point. Built in its swing frame
/// (`HarpoonModel.SwordBasis`: +Y out of the cuff, the hook's inside toward -Z), its origin `Reach` out from the wrist.
/// First person `SwordArm` puts it on the view's wrist and swings it; on the third person rig and the picker's tank it is
/// worn on the forearm (`OnArm`) and `HookWrist` folds the robot's own hand away, whatever the robot is holding.
/// </summary>
public static class HookHand
{
	/// <summary> From the wrist to the hook's origin, along +Y (metres). </summary>
	public const float Reach = 0.06f;
	static readonly Color Iron = new( 0.32f, 0.34f, 0.37f ), Leather = new( 0.36f, 0.21f, 0.11f ), Brass = new( 0.8f, 0.64f, 0.3f );

	/// <summary> The hook (metres, times `s`), its cuff on the wrist at y = -Reach. </summary>
	public static Node3D Build( Node parent, string name, float s )
	{
		var root = new Node3D { Name = name };
		parent.AddChild( root );
		var iron = GunKit.Paint( Iron, 0.3f, 0.85f );
		var shine = GunKit.Paint( new Color( 0.78f, 0.8f, 0.84f ), 0.18f, 0.9f );
		var leather = GunKit.Paint( Leather, 0.7f );
		var brass = GunKit.Paint( Brass, 0.3f, 0.8f );
		Vector3 P( float y, float z ) => new Vector3( 0f, y, z ) * s;
		// The cuff over the wrist, brass bands at both ends and a rivet ring.
		Sculpt.Limb( root, P( -Reach - 0.035f, 0f ), P( -Reach + 0.03f, 0f ), 0.036f * s, 0.032f * s, leather, "Cuff" );
		foreach ( var y in new[] { -Reach - 0.03f, -Reach + 0.026f } )
			Sculpt.Limb( root, P( y - 0.005f, 0f ), P( y + 0.005f, 0f ), 0.038f * s, 0.038f * s, brass, "Band" );
		for ( var i = 0; i < 6; i++ )
		{
			var a = i / 6f * MathF.Tau;
			GunKit.Ball( root, new Vector3( MathF.Cos( a ) * 0.034f, -Reach, MathF.Sin( a ) * 0.034f ) * s, 0.005f * s, brass );
		}
		// The cap the shank comes out of, and the shank.
		Sculpt.Limb( root, P( -Reach + 0.03f, 0f ), P( -Reach + 0.045f, 0f ), 0.027f * s, 0.016f * s, iron, "Cap" );
		Sculpt.Limb( root, P( -Reach + 0.04f, 0f ), P( 0.06f, 0f ), 0.011f * s, 0.01f * s, iron, "Shank" );
		// The hook: over the top and down toward -Z, thinning to a point that turns back up.
		const float r = 0.048f;
		var centre = new Vector2( 0.06f, -r );   // (y, z)
		var prev = P( 0.06f, 0f );
		const int n = 12;
		for ( var i = 1; i <= n; i++ )
		{
			var t = i / (float)n;
			var a = t * MathX.Rad( 215f );
			var next = P( centre.X + MathF.Sin( a ) * r, centre.Y + MathF.Cos( a ) * r );
			var r0 = MathX.Lerp( 0.01f, 0.0022f, (i - 1) / (float)n ) * s;
			var r1 = MathX.Lerp( 0.01f, 0.0022f, t ) * s;
			Sculpt.Limb( root, prev, next, r0, r1, i < n - 2 ? iron : shine, "Hook" );
			prev = next;
		}
		return root;
	}

	/// <summary> Wears the hook on the left forearm of a robot model (rig or picker), its cuff where the wrist is. </summary>
	public static void OnArm( Skeleton3D skeleton, Transform3D k, List<Node> into, float s = 1f )
	{
		var lower = skeleton.FindBone( "lower_L" );
		var hand = skeleton.FindBone( "hand_L" );
		if ( lower < 0 || hand < 0 ) return;
		// The wrist in character inches from the forearm bone's rest (the rig's root to char space, as `GearOn` takes it).
		var rigLower = (k * skeleton.GetBoneGlobalRest( lower )).Origin;
		var rigHand = (k * skeleton.GetBoneGlobalRest( hand )).Origin;
		var toChar = new Basis( new Vector3( 0, 0, -1 ), new Vector3( -1, 0, 0 ), new Vector3( 0, 1, 0 ) ).Transposed();
		var wrist = toChar * (rigHand - rigLower) / U.In;
		if ( PlayerRig.GearOn( skeleton, k, "lower_L", wrist, into ) is not { } at ) return;
		at.Name = "Hook Hand";
		// Down the forearm, its inside toward the robot's front.
		var along = wrist.Normalized();
		var ahead = new Vector3( 1f, 0f, 0f );
		var inside = (ahead - along * ahead.Dot( along )).Normalized();
		var y = along;
		var z = -inside;
		var hook = Build( at, "Hook", s / U.In );
		hook.Basis = new Basis( y.Cross( z ), y, z );
		hook.Position = along * (Reach / U.In * s);
	}
}

/// <summary> Folds the robot's own left hand away after the animation, so the hook on the forearm is all there is. </summary>
public partial class HookWrist : SkeletonModifier3D
{
	int hand = -1;

	public override void _ProcessModificationWithDelta( double delta )
	{
		var skeleton = GetSkeleton();
		if ( skeleton is null ) return;
		if ( hand < 0 ) hand = skeleton.FindBone( "hand_L" );
		if ( hand >= 0 ) skeleton.SetBonePoseScale( hand, Vector3.One * 0.001f );
	}
}

/// <summary>
/// The hook's yank (the third swing, user's ask 12/11): a light enemy the hook catches is dragged in to the robot's feet,
/// fast, and let go dazed (the harpoon's reel, `GrabbedBody`, at `HookFx.YankSpeed` for at most `YankTime`).
/// </summary>
public partial class HookYank : Node
{
	PlayerWeapon weapon;
	PlayerController owner;
	GrabbedBody held;
	float time;

	/// <summary> Hooks `c` in if it can be dragged (a light enemy this machine runs, not a boss). </summary>
	public static bool Try( PlayerWeapon weapon, PlayerController owner, Creature c )
	{
		if ( c is null || !IsInstanceValid( c ) || c.IsDead || !c.IsEnemy || !c.Pullable || c.Puppet || c.Grabbed || HookFx.IsBoss( c ) ) return false;
		var chest = Chest( owner );
		var y = new HookYank { Name = "Hook Yank", weapon = weapon, owner = owner };
		y.held = GrabbedBody.Grab( weapon, owner, c, c.GlobalPosition.DistanceTo( chest ) );
		y.held.StunOnLand = HookFx.YankStun;
		owner.GetTree().CurrentScene.AddChild( y );
		HookFx.Yanks++;
		return true;
	}

	static Vector3 Chest( PlayerController owner ) => (owner.Camera is { } cam && !owner.IsRemote ? cam.GlobalPosition : owner.EyeTransform.Origin) + Vector3.Down * 0.55f;

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		if ( !IsInstanceValid( owner ) || held is null || !IsInstanceValid( held ) || !held.IsHeld || held.Victim is null || !IsInstanceValid( held.Victim ) || held.Victim.IsDead ) { QueueFree(); return; }
		time += dt;
		var chest = Chest( owner );
		var toward = held.Centre - chest;
		var d = MathF.Max( 0.01f, toward.Length() );
		held.Distance = MathX.Approach( MathF.Min( held.Distance, d + 0.5f ), HookFx.YankStop, HookFx.YankSpeed * dt );
		var point = chest + toward / d * held.Distance;
		point.Y = MathF.Max( point.Y, chest.Y - 0.25f );
		held.HoldAt( point, dt );
		if ( !IsInstanceValid( held ) || !held.IsHeld ) { QueueFree(); return; }
		if ( (held.Distance <= HookFx.YankStop + 0.02f && d < HookFx.YankStop + 0.8f) || time > HookFx.YankTime )
		{
			HookFx.Yanked++;
			held.Release( toward.SafeNormal() * -1.5f + Vector3.Down );
			QueueFree();
		}
	}

	public override void _ExitTree()
	{
		if ( held is not null && IsInstanceValid( held ) && held.IsHeld ) held.Release( Vector3.Down );
	}
}
