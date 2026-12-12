using Godot;

/// <summary>
/// Carry and throw a downed teammate (co-op, user's ask 12/11, issue #79). A downed robot goes floppy (`PlayerRig` gives
/// it a `RobotRagdoll` tied to where it is). A teammate beside it presses use (E, Y) to pick it up and takes it to the
/// `RebuildStation` (#98): it dangles in front of their chest and their guns are put away (`PlayerController.HandsFull`). Left click
/// throws it along the aim, use puts it down. Each machine moves its own robot: the carrier's machine says who it carries
/// and the throw (`Net.SendCarry`, `SendThrow`, to every machine), the downed robot's owner hangs it on the carrier and
/// flies the throw (`CarryMove`), and every other machine hangs its copy on the carrier too, so it never lags behind.
/// </summary>
public partial class PlayerSurvivor
{
	public const float ThrowSpeed = 11f, ThrowUp = 5f, CarryAhead = 0.6f, CarryDrop = 0.5f;
	/// <summary> On a downed robot: the teammate carrying it. </summary>
	public PlayerSurvivor CarriedBy { get; private set; }
	/// <summary> On a robot that is up: the downed teammate it carries. </summary>
	public PlayerSurvivor Carrying { get; private set; }
	/// <summary> The run's awards: who this robot last picked up, and when (`RebuildStation.Done`). </summary>
	public PlayerSurvivor LastCarried;
	public double LastCarriedAt;
	/// <summary> Tests: pick-ups, throws, put-downs, and throws that have landed. </summary>
	public static int Pickups, Throws, PutDowns, Landings;
	bool flying;
	float flyTime;
	/// <summary> Tests: carry this teammate / throw / put down, without the keys. </summary>
	public PlayerSurvivor TestPickUp;
	public bool TestThrow, TestPutDown;

	/// <summary> Where a carried robot's body (its controller) is held: in front of the carrier's chest. </summary>
	public Vector3 HoldPoint()
	{
		var c = Controller;
		var eye = c.EyeTransform;
		var ahead = (-eye.Basis.Z).Flat().SafeNormal();
		if ( ahead == Vector3.Zero ) ahead = Vector3.Forward;
		return eye.Origin + ahead * CarryAhead + Vector3.Down * CarryDrop;
	}

	/// <summary> Every machine: `carrier` (null: nobody) now carries this downed robot. </summary>
	public void SetCarried( PlayerSurvivor carrier )
	{
		if ( CarriedBy == carrier ) return;
		if ( CarriedBy is not null && IsInstanceValid( CarriedBy ) && CarriedBy.Carrying == this ) CarriedBy.Carried( null );
		CarriedBy = carrier;
		if ( carrier is not null )
		{
			if ( carrier.Carrying is not null && carrier.Carrying != this ) carrier.Carrying.SetCarried( null );
			carrier.Carried( this );
			flying = false;
			Sfx.Play( "octo_grab", Controller.GlobalPosition + Vector3.Up * 0.5f, 0.8f, 0.9f );
		}
		if ( !Controller.IsRemote ) Controller.MoveOverride = carrier is not null || flying ? CarryMove : Controller.MoveOverride == CarryMove ? null : Controller.MoveOverride;
	}

	void Carried( PlayerSurvivor downed )
	{
		Carrying = downed;
		Controller.HandsFull = downed is not null;
		if ( downed is not null ) { LastCarried = downed; LastCarriedAt = Clock.Now; }
	}

	/// <summary> Every machine: the carrier let go of this robot with this velocity (a throw, or zero to put it down). </summary>
	public void Thrown( Vector3 velocity )
	{
		var carrier = CarriedBy;
		SetCarried( null );
		if ( velocity.LengthSquared() > 1f )
		{
			Sfx.Play( "lure_throw", Controller.GlobalPosition + Vector3.Up * 0.5f, 1f, 0.8f );
			if ( carrier is not null && IsInstanceValid( carrier ) ) carrier.Juice?.Shake( 0.25f );
		}
		if ( Controller.IsRemote ) return;
		// The owner flies it: from where it was held, the throw's speed, until it lands.
		flying = velocity.LengthSquared() > 1f;
		flyTime = 0f;
		Controller.Velocity = velocity;
		Controller.MoveOverride = flying ? CarryMove : null;
	}

	/// <summary> This machine's robot is thrown about by a teammate's tool (`TeamPlay`): up, it takes the velocity and leaves the floor; downed, it tumbles like a throw. </summary>
	public void Shoved( Vector3 velocity )
	{
		var c = Controller;
		if ( c is null || c.IsRemote || CarriedBy is not null ) return;
		if ( Downed )
		{
			Helped();
			flying = true;
			flyTime = 0f;
			c.Velocity = velocity;
			c.MoveOverride = CarryMove;
			return;
		}
		c.PreventGrounding( 0.25f );
		c.Velocity = velocity;
	}

	/// <summary> The downed robot's own machine: hung on its carrier, or flying from a throw. </summary>
	bool CarryMove( float dt )
	{
		var c = Controller;
		if ( !Downed ) { flying = false; c.MoveOverride = null; return false; }
		if ( CarriedBy is { } carrier && IsInstanceValid( carrier ) )
		{
			c.GlobalPosition = carrier.HoldPoint();
			c.Velocity = carrier.Controller.Velocity;
			return true;
		}
		if ( !flying ) { c.MoveOverride = null; return false; }
		flyTime += dt;
		var v = c.Velocity;
		v.Y -= c.Gravity * dt;
		v /= 1f + 0.35f * dt;   // the water slows it a little
		c.Velocity = v;
		c.MoveAndSlide();
		// Bounced off a wall: lose most of it.
		if ( c.IsOnWall() ) c.Velocity = new Vector3( c.Velocity.X * 0.4f, c.Velocity.Y, c.Velocity.Z * 0.4f );
		if ( (c.IsOnFloor() && flyTime > 0.15f) || flyTime > 4f )
		{
			flying = false;
			Landings++;
			c.Velocity = Vector3.Zero;
			c.MoveOverride = null;
			Sfx.Play( "anchor_thud", c.GlobalPosition, 0.7f, 1.3f );
			if ( AutoTest.Requested ) GD.Print( $"[autotest] carry: {c.Name} landed after {flyTime:0.00} s" );
		}
		return true;
	}

	/// <summary> The local robot each frame: use beside a downed teammate picks it up; while carrying, click throws, use puts down. True while it carries. </summary>
	bool CarryStep( float dt )
	{
		if ( Carrying is { } held )
		{
			// It got up (rebuilt, a cleared wave), died, or we went down: let go.
			if ( !IsInstanceValid( held ) || !held.Downed || held.IsDead || !IsAlive ) { if ( IsInstanceValid( held ) ) LetGo( held, Vector3.Zero ); else Carried( null ); return false; }
			var keys = Controller.UseInputControls && !PauseMenu.IsOpen && !DevMenu.IsOpen;
			if ( TestThrow || (keys && Controller.In.JustPressed( "attack1" )) )
			{
				TestThrow = false;
				var aim = -Controller.EyeTransform.Basis.Z;
				LetGo( held, aim * ThrowSpeed + Vector3.Up * ThrowUp + Controller.Velocity.Flat() );
				Throws++;
				RunAwards.Mine.Throws++;
				if ( AutoTest.Requested ) GD.Print( $"[autotest] carry: {Controller.Name} threw {held.Controller.Name}" );
			}
			else if ( TestPutDown || (keys && Controller.In.JustPressed( "use" )) )
			{
				TestPutDown = false;
				LetGo( held, Vector3.Zero );
				PutDowns++;
			}
			return true;
		}
		if ( !IsAlive ) return false;
		var use = Controller.UseInputControls && !PauseMenu.IsOpen && !DevMenu.IsOpen && Controller.In.JustPressed( "use" );
		var target = TestPickUp ?? (use ? PickUpTarget : null);
		TestPickUp = null;
		if ( target is { Downed: true, IsDead: false, CarriedBy: null } )
		{
			Pickups++;
			target.SetCarried( this );
			Net.Instance?.SendCarry( target.Controller.NetPeer, Controller.NetPeer );
			if ( AutoTest.Requested ) GD.Print( $"[autotest] carry: {Controller.Name} picked up {target.Controller.Name}" );
			return true;
		}
		return false;
	}

	void LetGo( PlayerSurvivor held, Vector3 velocity )
	{
		held.Thrown( velocity );
		Net.Instance?.SendThrow( held.Controller.NetPeer, velocity );
		Carried( null );
	}

	/// <summary> Up, dead or gone: nobody carries it, and it carries nobody. </summary>
	void DropCarry()
	{
		if ( CarriedBy is not null ) SetCarried( null );
		if ( Carrying is not null && IsInstanceValid( Carrying ) ) Carrying.SetCarried( null );
		Carried( null );
		flying = false;
		if ( Controller is not null && Controller.MoveOverride == CarryMove ) Controller.MoveOverride = null;
	}

	/// <summary> Online: the robot with this peer id (this machine's own or a copy). </summary>
	public static PlayerSurvivor OfPeer( long peer )
	{
		foreach ( var p in All ) if ( p.Controller is { } c && c.NetPeer == peer ) return p;
		return null;
	}
}
