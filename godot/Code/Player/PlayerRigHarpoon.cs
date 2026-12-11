using Godot;

/// <summary>
/// The Hook-Bot in third person: its left hand is a hook (`HookHand`, user's ask 12/11, worn on the forearm whatever it
/// holds, the robot's own hand folded away by `HookWrist`); the barrels break open with the reload as in first person
/// (`HarpoonModel.PoseGun`), and the left arm follows the same swings as the view (`SwingPose`), down at the side while
/// the reload's shells go in.
/// </summary>
public partial class PlayerRig
{
	readonly List<Node> hookAttachments = new();
	HookWrist hookWrist;
	bool hookOn;

	/// <summary> The hook on the left forearm (Hook-Bot), or the robot's own hand. </summary>
	void SetHookHand( bool on )
	{
		if ( on == hookOn || skeleton is null ) return;
		hookOn = on;
		foreach ( var a in hookAttachments ) if ( IsInstanceValid( a ) ) a.QueueFree();
		hookAttachments.Clear();
		if ( hookWrist is not null && IsInstanceValid( hookWrist ) ) hookWrist.QueueFree();
		hookWrist = null;
		if ( !on ) return;
		hookWrist = new HookWrist { Name = "Hook Wrist" };
		skeleton.AddChild( hookWrist );
		HookHand.OnArm( skeleton, K, hookAttachments );
	}

	/// <summary> View space (metres: X right, Y up, -Z ahead of the eye) to the aim's s&box space (inches: X ahead, Y left, Z up). </summary>
	static Vector3 ViewToAim( Vector3 v ) => new Vector3( -v.Z, -v.X, v.Y ) * (39.37f * 0.85f);

	void HarpoonParts( PlayerWeapon weapon, Node3D root, Vector3 pivot, Basis aimS, ref Vector3? gripL )
	{
		HarpoonModel.PoseGun( root, weapon );
		var (at, _) = HarpoonModel.SwingPose( weapon );
		var p = weapon.ReloadPhase;
		var away = weapon.IsReloading && p > 0.12f && p < 0.88f;
		// From the eye to the upper chest, where the aim's pivot is. Out, the swing is laid along the real aim (the eye's), not
		// the body's clamped and damped aim, so the hook goes through what the crosshair is on, as the strike does
		// (`PlayerMelee` traces from the eye in third person).
		var gripChar = pivot + aimS * new Vector3( 4f, 11f, -16f );   // the hook down at the side
		if ( !away )
		{
			var eye = controller.EyeAngles.ToBasis();
			gripChar = Char( rigRoot.GlobalTransform * U.Sbox( pivot ) + eye * (at * 0.85f + new Vector3( 0.025f, 0.23f, 0.05f )) );
		}
		gripL = gripChar;
	}
}
