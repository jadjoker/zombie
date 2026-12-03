using Godot;

/// <summary>
/// Phase 2's air line (user's ask: the fight's big interactive piece): a ribbed hose from a red and white buoy at the surface
/// down to a brass coupling on the Diver's tank, ringed in weak-spot green. It comes down (<see cref="LineDrop"/>), clunks home and
/// keeps the split suit full. Shot hard enough (<see cref="CouplingShare"/> of its health) the coupling blows: the line whips up
/// and away, the suit vents and it panics, then suffocates; then the line comes down again. In phase 3 it is torn away for good.
/// Also the bubble geysers (<see cref="DiverGeyser"/>) that burst from the sand once the tank has split.
/// </summary>
public partial class DeepDiver
{
	public const int CouplingIndex = 11, PanelIndex = 12;
	public float LineDrop = 1.8f, GeyserEvery = 8f;
	const int LineSegs = 16;
	/// <summary> 0 none, 1 coming down, 2 plugged in, 3 whipping away. </summary>
	int lineState;
	float lineT;
	Node3D lineRoot, coupling;
	MeshInstance3D[] lineMesh;
	MeshInstance3D buoy, couplingGlow;
	CreaturePart couplingPart;
	Vector3 buoyAt, looseEnd, looseVel;
	bool buoySet;
	TimeUntil nextGeyser = 4f;
	public static int Geysers, GeyserLaunches;
	public Vector3 CouplingAt => coupling is not null && IsInstanceValid( coupling ) ? coupling.GlobalPosition : ChestAt - Forward * 3f + Vector3.Up * 2f;
	public int LineState => lineState;

	float SurfaceAt => MathF.Max( (Sea.SurfaceY ?? ground + 70f) - 0.6f, ground + 35f );

	void BuildLine()
	{
		if ( lineRoot is not null ) return;
		lineRoot = new Node3D { Name = "Diver Air Line" };
		GetTree().CurrentScene.AddChild( lineRoot );
		var hose = Sculpt.Paint( new Color( 0.16f, 0.15f, 0.12f ), 0.7f );
		var band = Sculpt.Paint( new Color( 0.85f, 0.7f, 0.2f ), 0.5f );
		var mesh = new CylinderMesh { TopRadius = 0.32f, BottomRadius = 0.32f, Height = 1f, RadialSegments = 10, Rings = 1 };
		lineMesh = new MeshInstance3D[LineSegs];
		for ( var i = 0; i < LineSegs; i++ )
		{
			lineMesh[i] = new MeshInstance3D { Name = "Line", Mesh = mesh, MaterialOverride = i % 4 == 0 ? band : hose };
			lineRoot.AddChild( lineMesh[i] );
		}
		buoy = new MeshInstance3D { Name = "Buoy", Mesh = new SphereMesh { Radius = 1.6f, Height = 3.2f, RadialSegments = 20, Rings = 10 }, MaterialOverride = Sculpt.Paint( new Color( 0.85f, 0.15f, 0.1f ), 0.5f ) };
		lineRoot.AddChild( buoy );
		SmoothKit.Ball( buoy, Vector3.Zero, new Vector3( 3.4f, 0.8f, 3.4f ), Sculpt.Paint( new Color( 0.95f, 0.93f, 0.88f ), 0.5f ), null, "Buoy Band" );
		// The coupling on the tank's back.
		var tank = chest?.GetNodeOrNull<Node3D>( "Tank" );
		if ( tank is not null )
		{
			coupling = Sculpt.Joint( tank, new Vector3( 0f, 1.1f, 1.5f ), "Air Coupling" );
			SmoothKit.Ball( coupling, Vector3.Zero, new Vector3( 1.1f, 1.1f, 0.9f ), BrassPaint( 0.05f ), null, "Coupling" );
			couplingGlow = new MeshInstance3D { Name = "Coupling Ring", Mesh = new TorusMesh { InnerRadius = 0.5f, OuterRadius = 0.72f, Rings = 24, RingSegments = 8 }, MaterialOverride = Sculpt.Glow( new Color( 0.4f, 1f, 0.3f ), 3f ) };
			coupling.AddChild( couplingGlow );
			couplingGlow.Rotation = new Vector3( MathF.PI / 2f, 0f, 0f );
			couplingGlow.Position = Vector3.Back * 0.35f;
			coupling.Visible = false;
		}
	}

	/// <summary> The line comes down from the buoy (host; joiners follow the state). </summary>
	void ConnectLine()
	{
		if ( LineGone ) return;
		BuildLine();
		lineState = 1;
		lineT = 0f;
		couplingTaken = 0f;
		Say( "AN AIR LINE COMES DOWN: SHOOT THE GREEN COUPLING" );
		Sfx.Play( "hull_groan", CouplingAt, 1f, 1.4f );
	}

	void PlugIn()
	{
		lineState = 2;
		LinesBack++;
		if ( !Puppet ) LineOn = true;
		Sfx.Play( "shield_block", CouplingAt, 1.4f, 0.5f );
		Sfx.Play( "diver_hiss", CouplingAt, 1f, 0.6f );
		if ( coupling is not null && couplingPart is null && !Puppet )
		{
			couplingPart = CreaturePart.Create( this, CouplingIndex, "Diver Air Coupling", 1.1f );
			coupling.AddChild( couplingPart );
		}
	}

	/// <summary> The coupling blown (shot) or torn away: the line whips up and away. </summary>
	void CutLine( bool forGood )
	{
		if ( lineState == 0 && !forGood ) return;
		var from = CouplingAt;
		if ( lineState is 1 or 2 ) { lineState = 3; lineT = 0f; looseEnd = from; looseVel = Vector3.Up * 9f - Forward * 5f; }
		LineOn = false;
		if ( couplingPart is not null && IsInstanceValid( couplingPart ) ) couplingPart.QueueFree();
		couplingPart = null;
		if ( forGood ) { LineGone = true; return; }
		LinesCut++;
		Say( "THE AIR LINE IS CUT: HE'S DROWNING" );
		Sfx.Play( "shield_break", from, 1.2f, 0.8f );
		Sfx.Play( "diver_hiss", from, 1.6f, 0.8f );
		DiverAirBurst.Spawn( GetTree().CurrentScene, from, 2.2f, 0.7f );
		DiverVent.Sparkle( from, -Forward, 14 );
		if ( !Puppet && act is Act.Walk or Act.Stomp or Act.Jar or Act.Flash or Act.Short or Act.Release or Act.Pound ) { ReleaseScooped(); Begin( Act.Stagger ); }
	}

	/// <summary> Dev menu and tests: blow the coupling. </summary>
	public void CutAirLine() { if ( !Puppet && LineOn ) CutLine( false ); }

	/// <summary> Phase 3: the line torn off and the buoy cut loose. </summary>
	void TearLine()
	{
		if ( LineGone ) return;
		CutLine( true );
		Sfx.Play( "shield_break", CouplingAt, 1f, 0.6f );
	}

	/// <summary> Each frame (host and joiners): the line's curve from the buoy down to the coupling, the coupling's glow. </summary>
	void UpdateLine( float dt )
	{
		if ( lineRoot is null || !IsInstanceValid( lineRoot ) ) return;
		var t = (float)Clock.Now;
		// The buoy drifts after it at the surface, bobbing.
		var over = (GlobalPosition - Forward * 8f) with { Y = SurfaceAt };
		if ( !buoySet ) { buoyAt = over; buoySet = true; }
		buoyAt = buoyAt.Lerp( over, 1f - MathF.Exp( -0.4f * dt ) );
		if ( LineGone ) buoyAt += new Vector3( 1.5f, 0f, 0.8f ) * dt;
		buoy.GlobalPosition = buoyAt + Vector3.Up * 0.3f * MathF.Sin( t * 1.3f );
		buoy.Visible = Phase >= 2 && !(LineGone && lineState == 0);
		if ( coupling is not null && IsInstanceValid( coupling ) )
		{
			coupling.Visible = lineState is 1 or 2;
			if ( couplingGlow is not null && couplingGlow.MaterialOverride is StandardMaterial3D g ) g.EmissionEnergyMultiplier = lineState == 2 ? 2.5f + 1.5f * MathF.Sin( t * 6f ) : 1f;
		}
		Vector3 end;
		switch ( lineState )
		{
			case 1:
				lineT += dt;
				end = buoyAt.Lerp( CouplingAt, Ease( MathF.Min( 1f, lineT / LineDrop ) ) );
				if ( lineT >= LineDrop && !Puppet ) PlugIn();
				break;
			case 2: end = CouplingAt; break;
			case 3:
				lineT += dt;
				looseVel += (buoyAt - looseEnd).SafeNormal() * 14f * dt;
				looseEnd += looseVel * dt;
				end = looseEnd;
				if ( Rng.Float() < 0.6f ) GpuFx.Bubble( looseEnd + Rng.InSphere( 0.4f ), Rng.Float( 0.1f, 0.3f ), 0f, Rng.Float( 0.8f, 1.5f ) );
				if ( lineT > 3f || looseEnd.Y > buoyAt.Y - 2f ) lineState = 0;
				break;
			default:
				foreach ( var m in lineMesh ) m.Visible = false;
				return;
		}
		// A sagging curve, swaying in the current.
		var top = buoyAt + Vector3.Down * 1.2f;
		var bend = (top + end) * 0.5f + new Vector3( 3f * MathF.Sin( t * 0.6f ), 0f, 2.5f * MathF.Cos( t * 0.45f ) ) - Forward * 6f;
		var prev = end;
		for ( var i = 0; i < LineSegs; i++ )
		{
			var u = (i + 1) / (float)LineSegs;
			var p = (1f - u) * (1f - u) * end + 2f * (1f - u) * u * bend + u * u * top;
			var axis = p - prev;
			var length = axis.Length();
			var m = lineMesh[i];
			m.Visible = length > 0.01f;
			if ( m.Visible ) m.GlobalTransform = new Transform3D( new Basis( new Quaternion( Vector3.Up, axis / length ) ) * Basis.FromScale( new Vector3( 1f, length + 0.1f, 1f ) ), (prev + p) * 0.5f );
			prev = p;
		}
	}

	/// <summary> Host: bubble geysers burst near players once the tank has split. </summary>
	void Geyser()
	{
		if ( Puppet || !TankSplit || act is Act.Arrive or Act.Dead || nextGeyser > 0f ) return;
		nextGeyser = GeyserEvery * MathX.Lerp( 1.3f, 0.65f, Pressure ) * Rng.Float( 0.8f, 1.2f );
		var count = 0;
		foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive ) count++;
		if ( count == 0 ) return;
		var pick = Rng.Int( 0, count - 1 );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || pick-- > 0 ) continue;
			var at = Sculpt.InBounds( p.RealPosition + Rng.InSphere( 4f ).Flat() );
			DiverGeyser.Spawn( GetTree().CurrentScene, at with { Y = GroundAt( at ) }, this, true, 0f );
			Geysers++;
			break;
		}
	}

	/// <summary> Tests: no geysers for a while. </summary>
	public void HoldGeysers( float seconds ) => nextGeyser = seconds;

	void CleanupLine()
	{
		if ( lineRoot is not null && IsInstanceValid( lineRoot ) ) lineRoot.QueueFree();
		lineRoot = null;
		if ( shortMesh is not null ) foreach ( var m in shortMesh ) if ( IsInstanceValid( m ) ) m.QueueFree();
		shortMesh = null;
		foreach ( var g in DiverGeyser.All.ToList() ) if ( g.Owner_ == this ) g.QueueFree();
	}
}

/// <summary>
/// A bubble geyser from the split tank's vents under the sand: a trickle of bubbles and a glowing ring for <see cref="Warn"/>,
/// then a burst that throws anyone on it high up (a hit, and a ride: players can use it to jump the trawl or reach the
/// coupling). The host's are real; joiners get copies from the snapshot.
/// </summary>
public partial class DiverGeyser : Node3D
{
	public static readonly List<DiverGeyser> All = new();
	public const float Warn = 1.3f, Life = 2.6f, Radius = 3f, Damage = 8f, Launch = 20f;
	public DeepDiver Owner_ { get; private set; }
	public float Age => age;
	float age;
	bool real, burst;
	MeshInstance3D ring;
	static TorusMesh ringMesh;
	static StandardMaterial3D ringMat;

	public static DiverGeyser Spawn( Node parent, Vector3 at, DeepDiver owner, bool real, float age )
	{
		var g = new DiverGeyser { Name = "Diver Geyser", Owner_ = owner, real = real, age = age };
		parent.AddChild( g );
		g.GlobalPosition = at;
		return g;
	}

	public override void _EnterTree() => All.Add( this );
	public override void _ExitTree() => All.Remove( this );

	public override void _Ready()
	{
		ringMesh ??= new TorusMesh { InnerRadius = Radius - 0.3f, OuterRadius = Radius, Rings = 36, RingSegments = 4 };
		ringMat ??= Sculpt.Glow( new Color( 0.6f, 0.95f, 1f ), 2.5f );
		ring = new MeshInstance3D { Name = "Ring", Mesh = ringMesh, MaterialOverride = ringMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild( ring );
		ring.Position = Vector3.Up * 0.1f;
		ring.Scale = new Vector3( 1f, 0.3f, 1f );
		Sfx.Play( "bubbles", GlobalPosition, 1f, 0.6f );
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		age += dt;
		var at = GlobalPosition;
		if ( age < Warn )
		{
			var k = age / Warn;
			ring.Scale = new Vector3( 0.4f + 0.6f * k, 0.3f, 0.4f + 0.6f * k ) * (1f + 0.05f * MathF.Sin( age * 30f ));
			if ( Rng.Float() < 0.3f + 0.6f * k ) GpuFx.Bubble( at + Rng.InSphere( Radius * 0.8f ).Flat() + Vector3.Up * 0.2f, Rng.Float( 0.08f, 0.2f ), 0f, Rng.Float( 0.5f, 1f ) );
			if ( Rng.Float() < 0.2f * k ) GpuFx.SandPuff( at + Rng.InSphere( Radius * 0.6f ).Flat(), Vector3.Up * Rng.Float( 1f, 3f ), new Color( 0.55f, 0.52f, 0.42f ), Rng.Float( 25f, 40f ), 1f );
			return;
		}
		if ( !burst )
		{
			burst = true;
			ring.Visible = false;
			Sfx.Play( "bubble_burst", at, 1.4f, 0.6f );
			Sfx.Play( "diver_hiss", at, 1f, 0.5f );
			DiverAirBurst.Spawn( GetTree().CurrentScene, at + Vector3.Up * 2f, Radius * 0.9f, 0.7f );
			SeaStir.Blast( at, 1f );
			if ( real )
				foreach ( var p in PlayerSurvivor.All )
				{
					if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
					var off = (p.RealPosition - at).Flat();
					if ( off.Length() > Radius || p.RealPosition.Y - at.Y > 5f ) continue;
					DeepDiver.GeyserLaunches++;
					p.Health?.OnDamage( new DamageInfo { Damage = Damage, Attacker = Owner_, Position = p.RealPosition, Origin = at } );
					DeepDiver.Knock( c, Vector3.Up * Launch + off.SafeNormal() * 2f );
				}
		}
		// The column.
		for ( var i = 0; i < 3; i++ ) GpuFx.Bubble( at + Rng.InSphere( Radius * 0.5f ).Flat() + Vector3.Up * Rng.Float( 0f, 10f ), Rng.Float( 0.2f, 0.5f ), 0f, Rng.Float( 0.8f, 1.5f ) );
		if ( age >= Life ) QueueFree();
	}
}
