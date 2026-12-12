using Godot;

/// <summary>
/// Downed and rebuilt (co-op, user's ask; friendslop #98 swapped hold-E revive for the `RebuildStation`). Online, a robot
/// whose health runs out while a teammate is still up goes down instead of dying: it goes floppy, no gun, enemies leave it
/// be (`IsAlive` is false), hits don't land. A teammate taps use (E, Y) to pick it up (`PlayerCarry`) and carries or throws
/// it onto this area's rebuild station, which rebuilds it in `RebuildStation.RebuildTime` with `RebuildStation.RebuildShare`
/// of its health (the Lifebuoy relic: twice as fast, 60%). It only counts if a teammate brought it there (carried, thrown
/// or shoved in the last `HelpWindow` seconds), not crawling in alone. No bleed-out: it waits for help, and a cleared wave
/// gets every downed robot up at full health. Offline, or with nobody left standing, or held by a creature (a stomach,
/// Davey's sink), it dies as before. Each machine downs and raises its own robot.
/// </summary>
public partial class PlayerSurvivor
{
	public const float PickUpRange = 2.4f;
	/// <summary> Down and waiting for a teammate (not dead, not up). </summary>
	public bool Downed { get; private set; }
	/// <summary> On the local downed robot: how far the station's rebuild has got (0 to 1). </summary>
	public float RebuildProgress { get; private set; }
	double helpedAt = -99;
	/// <summary> Dead for good this life (not up, not down). </summary>
	public bool IsDead => Health is not null && Health.IsDead;
	/// <summary> Is the player at this screen down. </summary>
	public static bool LocalDowned => Local is { Downed: true };
	/// <summary> Tests: robots gone down, and raised again (station, wave clear). </summary>
	public static int Downs, Revives;

	/// <summary> The local robot: the downed teammate in reach it can pick up. </summary>
	public PlayerSurvivor PickUpTarget { get; private set; }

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
		RunAwards.Mine.Downs++;
		RebuildProgress = 0f;
		helpedAt = -99;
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
		RebuildProgress = 0f;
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

	/// <summary> A teammate moved this downed robot (carried, thrown, shoved by a tool): it may be rebuilt for a while. </summary>
	void Helped() => helpedAt = Clock.Now;

	/// <summary> Each frame, the local robot: downed, waiting for the station; up, carrying or looking for someone to pick up. </summary>
	void DownedStep( float dt )
	{
		if ( Controller.IsRemote ) return;
		GhostDrone.LocalStep( this, dt );
		if ( Downed )
		{
			PickUpTarget = null;
			if ( CarriedBy is not null || flying ) Helped();
			// Nobody left to come: no point waiting it out.
			var anyoneUp = false;
			foreach ( var p in All ) if ( p != this && p.IsAlive ) { anyoneUp = true; break; }
			if ( !anyoneUp ) { GiveUp(); return; }
			// On the station's pad, brought by a teammate: the arms rebuild it.
			var onPad = RebuildStation.OnPad( Controller.GlobalPosition ) && Clock.Now - helpedAt < RebuildStation.HelpWindow;
			if ( onPad ) Helped();   // the clock keeps going while it is worked on
			RebuildProgress = onPad ? RebuildProgress + dt * Relics.RebuildSpeed() / RebuildStation.RebuildTime : 0f;
			if ( RebuildProgress >= 1f )
			{
				if ( AutoTest.Requested ) GD.Print( $"[autotest] down: {Controller.Name} rebuilt at the station" );
				GetUp( Relics.RebuildShare( RebuildStation.RebuildShare ) );
			}
			return;
		}
		PickUpTarget = null;
		DuoEmotes.LocalStep( this );
		if ( !IsAlive ) return;
		// A downed teammate in reach, to pick up.
		var best = PickUpRange;
		foreach ( var p in All )
		{
			if ( p == this || !p.Downed || p.IsDead || p.CarriedBy is not null ) continue;
			var d = p.RealPosition.DistanceTo( RealPosition );
			if ( d < best ) { best = d; PickUpTarget = p; }
		}
		CarryStep( dt );
	}

	void GiveUp()
	{
		DropCarry();
		Downed = false;
		Controller.Downed = false;
		if ( AutoTest.Requested ) GD.Print( $"[autotest] down: {Controller.Name} died, nobody left up" );
		Health.Kill();
	}

	/// <summary> A respawn or a new run: never come back down. </summary>
	void ClearDowned()
	{
		DropCarry();
		Downed = false;
		if ( Controller is not null ) Controller.Downed = false;
		PickUpTarget = null;
		RebuildProgress = 0f;
	}
}
