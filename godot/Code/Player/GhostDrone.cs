using Godot;

/// <summary>
/// The ghost drone (friendslop, user's ask 12/11, #99): a downed robot's view pops out of its body as a little floating
/// drone, so being down isn't staring at the sand. It flies (move keys along the view, jump up, duck down) within
/// <see cref="Leash"/> of the body, pings with left click (the normal ping, from the drone) and beeps with right click
/// (four soft chirps, <see cref="BeepCooldown"/> apart so it can't be spammed). The body stays floppy where it lies, so a
/// teammate can still carry it to the rebuild station. Teammates see the drone with your name over it: its machine
/// sends where it is (`Net.SendDrone`, unreliable, 12 a second) and its beeps (`SendDroneBeep`). Online only, like downing.
/// </summary>
public partial class GhostDrone : Node3D
{
	public const float Speed = 6f, Leash = 25f, LaunchDelay = 0.8f, BeepCooldown = 0.9f, Size = 0.25f, SendEvery = 1f / 12f;
	/// <summary> Tests: beeps made here, beeps heard from another machine, positions heard. </summary>
	public static int Beeps, BeepsHeard, Heard;
	/// <summary> Tests: fly this way (x right, y up, z ahead of the view), and beep once. </summary>
	public static Vector3? TestFly;
	public static bool TestBeep;

	static readonly Dictionary<PlayerSurvivor, GhostDrone> drones = new();
	static readonly string[] BeepNames = { "drone_beep_1", "drone_beep_2", "drone_beep_3", "drone_beep_4" };
	static readonly Color Shell = new( 0.85f, 0.95f, 1f, 0.82f ), Eye = new( 0.4f, 0.9f, 1f ), Happy = new( 1f, 0.8f, 0.3f );

	PlayerSurvivor owner;
	Vector3 velocity, heardAt;
	float yaw, heardYaw, downFor, beepLeft, sendLeft, clock, flash;
	double heardTime = -10;
	int lastBeep = -1;
	Node3D model, rotor;
	StandardMaterial3D eyeMat, tipMat;
	Label3D tag;
	OmniLight3D lamp;

	/// <summary> Is it out and flying (on its own machine, or heard lately from the owner's). </summary>
	public bool Flying { get; private set; }

	public static GhostDrone Of( PlayerSurvivor s ) => s is not null && drones.TryGetValue( s, out var d ) && IsInstanceValid( d ) ? d : null;

	static GhostDrone Ensure( PlayerSurvivor s )
	{
		if ( Of( s ) is { } d ) return d;
		d = new GhostDrone { Name = "Ghost Drone", TopLevel = true, owner = s, Visible = false };
		drones[s] = d;
		(s.Controller.GetParent() ?? s.Controller).AddChild( d );
		return d;
	}

	public override void _ExitTree() { if ( owner is not null && drones.TryGetValue( owner, out var d ) && d == this ) drones.Remove( owner ); }

	public override void _Ready()
	{
		// A round little ghost: a pale see-through shell, one big glowing eye, a spinning rotor, an antenna and a wispy tail.
		var shell = new StandardMaterial3D { AlbedoColor = Shell, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, EmissionEnabled = true, Emission = Eye, EmissionEnergyMultiplier = 0.25f, Roughness = 0.3f };
		eyeMat = new StandardMaterial3D { AlbedoColor = Eye, EmissionEnabled = true, Emission = Eye, EmissionEnergyMultiplier = 2.5f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		tipMat = new StandardMaterial3D { AlbedoColor = Happy, EmissionEnabled = true, Emission = Happy, EmissionEnergyMultiplier = 2f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		var dark = new StandardMaterial3D { AlbedoColor = new Color( 0.12f, 0.15f, 0.2f ) };
		var wisp = new StandardMaterial3D { AlbedoColor = Eye with { A = 0.3f }, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		model = new Node3D();
		AddChild( model );
		void Part( Node3D to, Mesh mesh, Material m, Vector3 at, Basis? b = null ) =>
			to.AddChild( new MeshInstance3D { Mesh = mesh, MaterialOverride = m, Transform = new Transform3D( b ?? Basis.Identity, at ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		Part( model, new SphereMesh { Radius = 0.2f, Height = 0.36f }, shell, Vector3.Zero );
		Part( model, new SphereMesh { Radius = 0.09f, Height = 0.12f }, dark, new Vector3( 0f, 0.02f, -0.15f ) );                 // visor
		model.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.055f, Height = 0.08f }, MaterialOverride = eyeMat, Position = new Vector3( 0f, 0.02f, -0.2f ) } );
		Part( model, new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.012f, Height = 0.16f }, dark, new Vector3( 0.08f, 0.23f, 0.02f ), Basis.FromEuler( new Vector3( 0f, 0f, -0.3f ) ) );
		Part( model, new SphereMesh { Radius = 0.03f, Height = 0.06f }, tipMat, new Vector3( 0.11f, 0.31f, 0.02f ) );
		Part( model, new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.01f, Height = 0.32f, RadialSegments = 10, CapBottom = false }, wisp, new Vector3( 0f, -0.3f, 0.02f ) );
		rotor = new Node3D { Position = new Vector3( 0f, 0.19f, 0f ) };
		model.AddChild( rotor );
		Part( rotor, new BoxMesh { Size = new Vector3( 0.5f, 0.012f, 0.05f ) }, dark, Vector3.Zero );
		Part( rotor, new BoxMesh { Size = new Vector3( 0.05f, 0.012f, 0.5f ) }, dark, Vector3.Zero );
		tag = new Label3D { FontSize = 40, PixelSize = 0.0035f, OutlineSize = 10, Modulate = Eye, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Position = new Vector3( 0f, 0.5f, 0f ), NoDepthTest = true };
		AddChild( tag );
		lamp = new OmniLight3D { LightColor = Eye, LightEnergy = 0.8f, OmniRange = 6f, ShadowEnabled = false };
		AddChild( lamp );
	}

	// ---- The owner's machine ----

	/// <summary> Each frame, the local robot (`PlayerSurvivor.DownedStep`): out while downed, back in once up. </summary>
	public static void LocalStep( PlayerSurvivor s, float dt )
	{
		if ( s.Downed && !s.IsDead && Net.Online ) Ensure( s ).Fly( dt );
		else if ( Of( s ) is { } d ) { d.downFor = 0f; if ( d.Flying ) d.Land(); }
	}

	void Fly( float dt )
	{
		var c = owner.Controller;
		var body = c.GlobalPosition + Vector3.Up * 0.6f;
		downFor += dt;
		if ( !Flying )
		{
			if ( downFor < LaunchDelay ) return;   // a moment to see the fall first
			Flying = true;
			Visible = true;
			model.Visible = false;                 // your own: you look out of it
			tag.Visible = false;
			GlobalPosition = body;
			velocity = Vector3.Up * 3f;
			TeamPlay.Sparks( body, Eye );
			Sfx.Play( "drone_beep_4", body, 0.6f );
		}
		var look = c.EyeAngles;
		Vector3 wish;
		if ( TestFly is { } tf ) wish = look.Right * tf.X + Vector3.Up * tf.Y + look.Forward * tf.Z;
		else
		{
			var move = c.In.GetVector( "left", "right", "backward", "forward" );
			var rise = (c.In.Pressed( "jump" ) ? 1f : 0f) - (c.In.Pressed( "duck" ) ? 1f : 0f);
			wish = look.Right * move.X + look.Forward * move.Y + Vector3.Up * rise;
		}
		velocity = velocity.Lerp( wish.LimitLength( 1f ) * Speed, 1f - MathF.Exp( -5f * dt ) );
		var from = GlobalPosition;
		var next = from + velocity * dt;
		// On a leash to the body (it goes where a teammate carries it).
		var off = next - body;
		if ( off.Length() > Leash ) next = body + off.Normalized() * Leash;
		// Bumps into walls and the floor instead of going through.
		var tr = Trace.Sphere( c, Size, from, next, Layers.World, new Godot.Collections.Array<Rid> { c.GetRid() } );
		if ( tr.Hit && !tr.StartedSolid )
		{
			next = from + (next - from).Normalized() * MathF.Max( 0f, tr.Distance - 0.02f );
			velocity = velocity.Slide( tr.Normal );
		}
		GlobalPosition = next;
		yaw = look.Yaw;
		c.DroneView = new Transform3D( look.ToBasis(), GlobalPosition );
		// Left click pings from the drone (the camera is there), right click beeps.
		if ( c.In.JustPressed( "attack1" ) ) Pings.Place( c );
		beepLeft -= dt;
		if ( c.In.JustPressed( "attack2" ) || TestBeep ) { TestBeep = false; Beep(); }
		sendLeft -= dt;
		if ( sendLeft <= 0f ) { sendLeft = SendEvery; Net.Instance?.SendDrone( GlobalPosition, yaw ); }
	}

	void Beep()
	{
		if ( beepLeft > 0f ) return;
		beepLeft = BeepCooldown;
		var which = Rng.Int( 0, BeepNames.Length - 1 );
		if ( which == lastBeep ) which = (which + 1) % BeepNames.Length;
		lastBeep = which;
		Beeps++;
		RunAwards.Mine.Beeps++;
		PlayBeep( which );
		Net.Instance?.SendDroneBeep( which );
	}

	void PlayBeep( int which )
	{
		Sfx.Play( BeepNames[Math.Clamp( which, 0, BeepNames.Length - 1 )], GlobalPosition, 0.7f, Rng.Float( 0.95f, 1.08f ) );
		flash = 1f;
	}

	void Land()
	{
		Flying = false;
		Visible = false;
		if ( owner.Controller is { } c && IsInstanceValid( c ) ) c.DroneView = null;
		TeamPlay.Sparks( GlobalPosition, Eye );
	}

	// ---- Other machines ----

	/// <summary> Where a teammate's drone is (from its machine). </summary>
	public static void HeardAt( PlayerSurvivor s, Vector3 at, float yaw )
	{
		if ( s?.Controller is not { IsRemote: true } c || !s.Downed ) return;
		var d = Ensure( s );
		Heard++;
		d.heardAt = at;
		d.heardYaw = yaw;
		d.heardTime = Clock.Real;
		if ( d.Flying ) return;
		d.Flying = true;
		d.Visible = true;
		d.GlobalPosition = at;
		d.yaw = yaw;
		d.tag.Text = Net.PlayerName( c.PeerId );
		TeamPlay.Sparks( at, Eye );
	}

	public static void HeardBeep( PlayerSurvivor s, int which )
	{
		if ( Of( s ) is not { Flying: true } d ) return;
		BeepsHeard++;
		d.PlayBeep( which );
	}

	public override void _Process( double delta )
	{
		if ( !Flying ) return;
		var dt = (float)delta;
		clock += dt;
		if ( owner?.Controller is not { } c || !IsInstanceValid( c ) ) { QueueFree(); return; }
		if ( c.IsRemote )
		{
			// Gone quiet, or up again: it pops back into the body.
			if ( !owner.Downed || Clock.Real - heardTime > 1.5 ) { Flying = false; Visible = false; TeamPlay.Sparks( GlobalPosition, Eye ); return; }
			GlobalPosition = GlobalPosition.Lerp( heardAt, 1f - MathF.Exp( -12f * dt ) );
			yaw = Mathf.LerpAngle( Mathf.DegToRad( yaw ), Mathf.DegToRad( heardYaw ), 1f - MathF.Exp( -12f * dt ) ) * (180f / MathF.PI);
		}
		// Bobs, spins its rotor, wobbles when it beeps, the eye flashing gold.
		flash = MathF.Max( 0f, flash - dt * 2.5f );
		var wobble = flash * MathF.Sin( clock * 40f ) * 0.35f;
		model.Position = Vector3.Up * MathF.Sin( clock * 2.6f ) * 0.06f;
		model.Rotation = new Vector3( 0f, Mathf.DegToRad( yaw ), wobble );
		rotor.Rotation = new Vector3( 0f, clock * 25f, 0f );
		eyeMat.AlbedoColor = eyeMat.Emission = Eye.Lerp( Happy, flash );
		tipMat.EmissionEnergyMultiplier = 1f + 2f * MathF.Max( 0f, MathF.Sin( clock * 5f ) );
		lamp.LightEnergy = 0.8f + flash;
	}
}
