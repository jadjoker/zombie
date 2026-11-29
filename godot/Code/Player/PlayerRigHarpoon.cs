using Godot;

/// <summary>
/// The Hook-Bot's harpoon shotgun and cutlass in third person: the barrels break open with the reload as in first person
/// (`HarpoonModel.PoseGun`), and the left hand holds a cutlass that follows the same swings as the view (`SwingPose`),
/// put away at the side while the hand reloads.
/// </summary>
public partial class PlayerRig
{
	Node3D worldCutlass;

	/// <summary> View space (metres: X right, Y up, -Z ahead of the eye) to the aim's s&box space (inches: X ahead, Y left, Z up). </summary>
	static Vector3 ViewToAim( Vector3 v ) => new Vector3( -v.Z, -v.X, v.Y ) * (39.37f * 0.85f);

	void HarpoonParts( PlayerWeapon weapon, Node3D root, Vector3 pivot, Basis aimS, ref Vector3? gripL )
	{
		HarpoonModel.PoseGun( root, weapon );
		if ( worldCutlass is null || !IsInstanceValid( worldCutlass ) )
		{
			worldCutlass = HarpoonModel.BuildCutlass( rigRoot, "World Cutlass", 1.5f );
			worldCutlass.TopLevel = true;
		}
		var (at, rot) = HarpoonModel.SwingPose( weapon );
		var p = weapon.ReloadPhase;
		var away = weapon.IsReloading && p > 0.12f && p < 0.88f;
		// From the eye to the upper chest, where the aim's pivot is.
		var gripChar = pivot + aimS * (ViewToAim( at ) + new Vector3( -2f, -1f, 9f ));
		if ( away ) gripChar = pivot + aimS * new Vector3( 4f, 11f, -16f );   // the hand down at the side, the sword sheathed
		// Out, the cutlass and its swing are laid along the real aim (the eye's), not the body's clamped and damped aim, so the blade
		// goes through what the crosshair is on, as the strike does (`PlayerMelee` traces from the eye in third person).
		var eye = controller.EyeAngles.ToBasis();
		var gripWorld = rigRoot.GlobalTransform * U.Sbox( gripChar );
		if ( !away )
		{
			gripWorld = rigRoot.GlobalTransform * U.Sbox( pivot ) + eye * (at * 0.85f + new Vector3( 0.025f, 0.23f, 0.05f ));
			gripChar = Char( gripWorld );
		}
		gripL = gripChar;
		Vector3 World( Vector3 dirView ) => !away ? (eye * dirView).Normalized() : (rigRoot.GlobalBasis * U.Sbox( aimS * ViewToAim( dirView ) )).Normalized();
		var basis = HarpoonModel.SwordBasis( World( rot.Y ), World( -rot.Z ) );
		worldCutlass.GlobalTransform = new Transform3D( basis, gripWorld );
		worldCutlass.Visible = !away;
	}
}
