using Godot;

/// <summary>
/// Downed and revived (co-op, user's ask). Online, a robot whose health runs out while a teammate is still up goes
/// down instead of dying: it lies on its back and crawls (`PlayerController.Downed`), no gun, enemies leave it be
/// (`IsAlive` is false), hits don't land, and it bleeds out after <see cref="BleedOutTime"/> unless a teammate holds use
/// (E, Y) beside it for <see cref="ReviveTime"/> (the bleed-out pauses while they do). Revived, it gets up with
/// <see cref="ReviveShare"/> of its health. A cleared wave gets every downed robot up at full health. Offline, or with
/// nobody left standing, or held by a creature (a stomach, Davey's sink), it dies as before.
/// Each machine downs and raises its own robot; the reviver's machine runs the hold and tells the owner (`Net.SendRevive`).
/// </summary>
public partial class PlayerSurvivor
{
	public const float BleedOutTime = 30f, ReviveTime = 3f, ReviveRange = 2.4f, ReviveShare = 0.35f;
	/// <summary> Down and waiting for a teammate (not dead, not up). </summary>
	public bool Downed { get; private set; }
	/// <summary> Seconds until it bleeds out (the owner's count). </summary>
	public float BleedLeft { get; private set; }
	/// <summary> On a downed robot: how far a teammate's revive has got (0 to 1), while one is at it. </summary>
	public float BeingRevived => Clock.Now - reviveSeenAt < 0.35 ? reviveShown : 0f;
	float reviveShown;
	double reviveSeenAt = -9;
	/// <summary> Dead for good this life (not up, not down). </summary>
	public bool IsDead => Health is not null && Health.IsDead;
	/// <summary> Is the player at this screen down. </summary>
	public static bool LocalDowned => Local is { Downed: true };
	/// <summary> Tests: robots gone down, raised by a teammate, bled out. </summary>
	public static int Downs, Revives, BleedOuts;

	/// <summary> The local robot's revive in hand: the teammate it is reviving and how far it has got. </summary>
	public PlayerSurvivor ReviveTarget { get; private set; }
	public float ReviveProgress { get; private set; }
	float reviveSendTimer;
	/// <summary> Tests: hold use without the keyboard. </summary>
	public bool TestHoldUse;

	/// <summary> Health just ran out: true if it goes down instead of dying (Health.OnDamage asks). </summary>
	public bool TryGoDown()
	{
		if ( Downed || Controller is null || Controller.IsRemote || !Net.Online ) return false;
		if ( Controller.Scripted || DaveyLocker.Active || DockHouse.Diving ) return false;
		var teammateUp = false;
		foreach ( var p in All ) if ( p != this && p.IsAlive ) { teammateUp = true; break; }
		if ( !teammateUp ) return false;
		DropCarry();
		Downed = true;
		Downs++;
		BleedLeft = BleedOutTime;
		Health.Current = 0f;
		Controller.Downed = true;
		Afflictions?.Clear();
		Sfx.Play( "death", Controller.GlobalPosition + Vector3.Up * 0.5f, 0.6f, 1.25f );
		Juice?.Shake( 0.8f );
		Controls.Rumble( 0.8f );
		if ( AutoTest.Requested ) GD.Print( $"[autotest] down: {Controller.Name} is down" );
		return true;
	}

	/// <summary> Back up with this share of full health (the owner's machine; a remote robot is asked through its owner). </summary>
	public void Revive( float share )
	{
		if ( Controller.IsRemote ) { Net.Instance?.SendRevive( Controller.PeerId, share ); return; }
		GetUp( share );
	}

	void GetUp( float share )
	{
		if ( !Downed ) return;
		DropCarry();
		Downed = false;
		Controller.Downed = false;
		Health.Current = MathF.Max( 1f, Health.MaxHealth * MathX.Clamp( share, 0.05f, 1f ) );
		reviveShown = 0f;
		Revives++;
		Sfx.Play( "heal", Controller.GlobalPosition + Vector3.Up, 0.9f, 1.1f );
		Juice?.Shake( 0.3f );
		if ( AutoTest.Requested ) GD.Print( $"[autotest] down: {Controller.Name} is back up at {Health.Current:0}" );
	}

	/// <summary> Remote robots: down or up as their owner says. </summary>
	public void SetDownedRemote( bool down )
	{
		if ( down == Downed || !Controller.IsRemote ) return;
		if ( !down ) DropCarry();
		Downed = down;
		Controller.Downed = down;
		if ( down ) Sfx.Play( "death", Controller.GlobalPosition + Vector3.Up * 0.5f, 0.6f, 1.25f );
	}

	/// <summary> Online: a teammate's revive on this robot, as far as it has got (shown on the downed screen). </summary>
	public void RevivingSeen( float progress ) { reviveShown = progress; reviveSeenAt = Clock.Now; }

	/// <summary> Each frame, the local robot: bleeding out while down, or reviving a downed teammate beside it. </summary>
	void DownedStep( float dt )
	{
		if ( Controller.IsRemote ) return;
		if ( Downed )
		{
			ReviveTarget = null;
			ReviveProgress = 0f;
			if ( BeingRevived <= 0f && CarriedBy is null ) BleedLeft -= dt;   // a teammate reviving or carrying it holds the clock
			// Nobody left to come: no point waiting it out.
			var anyoneUp = false;
			foreach ( var p in All ) if ( p != this && p.IsAlive ) { anyoneUp = true; break; }
			if ( BleedLeft <= 0f || !anyoneUp )
			{
				if ( AutoTest.Requested ) GD.Print( $"[autotest] down: bleeding out: left {BleedLeft:0.0}, anyone up {anyoneUp}; {string.Join( ", ", All.Select( p => $"{p.Controller.Name} dead {p.IsDead} downed {p.Downed} hp {p.Health?.Current:0}" ) )}" );
				BleedOut();
			}
			return;
		}
		// Carrying a downed teammate (or just picked one up): no reviving with full hands.
		if ( CarryStep( dt ) ) { ReviveTarget = null; ReviveProgress = 0f; return; }
		if ( !IsAlive ) { ReviveTarget = null; ReviveProgress = 0f; return; }
		// A downed teammate in reach: hold use to bring them back.
		PlayerSurvivor near = null;
		var best = ReviveRange;
		foreach ( var p in All )
		{
			if ( p == this || !p.Downed || p.IsDead ) continue;
			var d = p.RealPosition.DistanceTo( RealPosition );
			if ( d < best ) { best = d; near = p; }
		}
		if ( near != ReviveTarget ) ReviveProgress = 0f;
		ReviveTarget = near;
		var holding = TestHoldUse || (Controller.UseInputControls && Controller.In.Pressed( "use" ) && !PauseMenu.IsOpen && !DevMenu.IsOpen);
		if ( near is null || !holding ) { ReviveProgress = 0f; return; }
		ReviveProgress = MathF.Min( 1f, ReviveProgress + dt * Relics.ReviveSpeed( Controller ) / ReviveTime );
		reviveSendTimer -= dt;
		if ( reviveSendTimer <= 0f && near.Controller.IsRemote ) { reviveSendTimer = 0.1f; Net.Instance?.SendReviving( near.Controller.PeerId, ReviveProgress ); }
		if ( ReviveProgress >= 1f )
		{
			if ( AutoTest.Requested ) GD.Print( $"[autotest] down: {Controller.Name} revived {near.Controller.Name}" );
			near.Revive( Relics.ReviveShare( Controller, ReviveShare ) );
			ReviveProgress = 0f;
			AddPoints( 100 );
		}
	}

	void BleedOut()
	{
		DropCarry();
		Downed = false;
		Controller.Downed = false;
		BleedOuts++;
		if ( AutoTest.Requested ) GD.Print( $"[autotest] down: {Controller.Name} bled out" );
		Health.Kill();
	}

	/// <summary> A respawn or a new run: never come back down. </summary>
	void ClearDowned()
	{
		DropCarry();
		Downed = false;
		if ( Controller is not null ) Controller.Downed = false;
		ReviveTarget = null;
		ReviveProgress = 0f;
		reviveShown = 0f;
	}
}
