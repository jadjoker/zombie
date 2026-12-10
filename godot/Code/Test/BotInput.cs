using Godot;

/// <summary>
/// Tests: a player's buttons held by the test itself (in place of the keyboard), so a test can walk the robot with real
/// movement and collisions. <see cref="Move"/> is the movement stick (y forward); steer by setting the player's yaw.
/// </summary>
public sealed class BotInput : PlayerInput
{
	public Vector2 Move;
	public bool Jump;
	ulong jumpFrame;
	public override bool Pressed( string action ) => action == "jump" && Jump;
	public override bool JustPressed( string action )
	{
		if ( action != "jump" || !Jump ) return false;
		var f = Engine.GetPhysicsFrames();
		if ( jumpFrame == 0 ) jumpFrame = f;
		return f == jumpFrame;
	}
	public override bool JustReleased( string action ) => false;
	public override Vector2 GetVector( string negX, string posX, string negY, string posY ) => Move;
	public void TapJump() { Jump = true; jumpFrame = 0; }
	public void Release() { Jump = false; jumpFrame = 0; }
}
