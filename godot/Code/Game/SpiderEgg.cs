using Godot;

/// <summary>
/// The ally spider is earned (user's ask 12/4): a robot starts without one, and a spider egg is hidden somewhere in the
/// area, tucked in against rocks, kelp or wreckage away from the middle (<see cref="FindSpot"/> scores spots by how
/// shut in they are). It gives itself away with a slow heartbeat (heard within about 20 m), a soft teal glow and the
/// odd bubble. A robot without a spider that walks up to it starts the hatching (<see cref="EggNest"/>): it rocks,
/// cracks three times, bursts, and the spider unfolds out of the shell and grows to full size
/// (<see cref="SeaSpider.StartHatch"/>); from then on that robot keeps its spider (<see cref="AllyCommander.Unlocked"/>).
/// While any robot is still without one a new egg is hidden (in co-op each robot finds its own; and in every new area
/// until it is found). Online the host places it and hatches it; joiners build it from the wave state
/// (<see cref="Pack"/>) and ask the host with <see cref="Net.RequestEgg"/>. Test `--egg`.
/// </summary>
public static class SpiderEgg
{
	public static readonly Color Teal = Shapes.Hsv( 0.47f, 0.7f, 1f );
	/// <summary> How close (m, across the floor) a robot must come to wake it. </summary>
	public const float Reach = 1.7f;
	/// <summary> No egg nearer the area's middle than this (m). </summary>
	public const float MinFromMiddle = 30f;
	public const float HeartbeatRange = 22f;

	public static EggNest Current { get; private set; }
	/// <summary> Which egg this is (each new one counts up; joiners rebuild on a new number). </summary>
	public static int Number { get; private set; }
	/// <summary> 0 none, 1 hidden, 2 hatching, 3 hatched. </summary>
	public static int State => Current is null || !GodotObject.IsInstanceValid( Current ) ? 0 : Current.Phase;
	/// <summary> The last placement's hiding score (rays that hit something close round it; tests). </summary>
	public static float LastScore { get; private set; }
	static int area = -1;
	static ulong tickFrame = ulong.MaxValue;
	static TimeUntil placeIn;
	static long finder;

	public static bool Enabled => !AllyCommander.Off && !AllyCommander.StartWithAlly;

	/// <summary> A robot with no spider yet (and none hatching for it). </summary>
	public static bool Lacks( PlayerController c ) =>
		c is not null && GodotObject.IsInstanceValid( c ) && !AllyCommander.HasAlly( c ) && !SeaSpider.All.Any( s => s.IsAlly && !s.IsDead && s.OwnerPlayer == c );

	/// <summary> Every robot's commander calls this each frame; it runs once a frame. </summary>
	public static void Tick( PlayerController any )
	{
		var frame = Engine.GetProcessFrames();
		if ( frame == tickFrame ) return;
		tickFrame = frame;
		if ( Current is not null && !GodotObject.IsInstanceValid( Current ) ) Current = null;
		if ( area != SeaTerrain.Area )
		{
			// A new area: the old egg (or its shell) stays behind with the old area.
			area = SeaTerrain.Area;
			Clear();
			placeIn = 4f;
		}
		if ( !Enabled || Net.IsClient || placeIn > 0f ) return;
		if ( Current is not null && Current.Phase != 3 ) return;
		if ( Current is not null && Current.SinceHatched < 6f ) return;
		if ( !PlayerSurvivor.All.Any( p => Lacks( p.Controller ) ) ) return;
		if ( Nav.Region is null || Nav.Closest( any, any.GlobalPosition ) == Vector3.Zero ) return;
		placeIn = 5f;   // tried again in a while if no spot came up
		if ( FindSpot( any ) is { } spot ) Place( any.GetTree().CurrentScene, spot.At, spot.Yaw, Number + 1, 1 );
	}

	static void Clear()
	{
		if ( Current is not null && GodotObject.IsInstanceValid( Current ) ) Current.QueueFree();
		Current = null;
	}

	static void Place( Node scene, Vector3 at, float yaw, int number, int phase )
	{
		Clear();
		Number = number;
		Current = new EggNest { Name = "Spider Egg" };
		scene.AddChild( Current );
		Current.GlobalPosition = at;
		Current.Rotation = new Vector3( 0f, yaw, 0f );
		Current.Phase = phase;
		if ( phase == 3 ) Current.ShowHatched();
		if ( phase == 1 && Lacks( PlayerSurvivor.Local?.Controller ) ) GameHud.Announce( "A spider egg is hidden somewhere near. Listen for its heartbeat", Teal );
		GD.Print( $"[egg] egg {number} at ({at.X:0.0}, {at.Y:0.0}, {at.Z:0.0}), {at.Flat().Length():0} m out, hidden {LastScore:0.0}" );
	}

	/// <summary>
	/// The hiding place: random navmesh spots past <see cref="MinFromMiddle"/>, on the robots' island, scored by how many
	/// short rays out from it hit rock, plants or wreckage (and a roof overhead), with a little luck. Host only.
	/// </summary>
	public static (Vector3 At, float Yaw)? FindSpot( PlayerController near )
	{
		var half = SeaTerrain.HalfSize - 12f;
		var centre = Middle;
		// Reachable from the area's middle (the robots may still be up on the dock).
		var start = Nav.Closest( near, centre );
		var keys = AbyssArea.Active ? AbyssKeys.Spots : null;
		(Vector3 At, float Score, float Yaw)? best = null;
		// Inside the ship: spots straight off the navmesh piece joined to the start. A nearest-point search per try costs
		// 2 ms on the wreck's navmesh, and with the "joined up?" check per spot that froze the ship for seconds. Outside,
		// a random spot on the seabed and the nearest navmesh to it (the island check is cached, so it's cheap there too).
		var inShip = SeaTerrain.Area == SeaTerrain.Wreck && AreaTwo.ShipLevel;
		for ( var i = 0; i < 160; i++ )
		{
			Vector3 p;
			if ( inShip )
			{
				if ( Nav.RandomIslandSpot( start ) is not { } spot ) return null;
				p = spot;
			}
			else
			{
				var guess = centre + new Vector3( Rng.Float( -half, half ), 0f, Rng.Float( -half, half ) );
				guess.Y = SeaTerrain.HeightAt( guess.X, guess.Z );
				p = Nav.Closest( near, guess );
				if ( p == Vector3.Zero || p.Flat().DistanceTo( guess.Flat() ) > 1.5f ) continue;
			}
			if ( (p - centre).Flat().Length() < MinFromMiddle ) continue;
			if ( PlayerSurvivor.All.Any( s => s.RealPosition.DistanceTo( p ) < 25f ) ) continue;
			if ( keys is not null && keys.Any( k => k.Flat().DistanceTo( p.Flat() ) < 8f ) ) continue;
			if ( TreasureChest.All.Any( c => c.GlobalPosition.DistanceTo( p ) < 5f ) ) continue;
			if ( Teleporter.Current is { } pad && GodotObject.IsInstanceValid( pad ) && pad.GlobalPosition.Flat().DistanceTo( p.Flat() ) < 12f ) continue;
			var (score, open) = Hidden( near, p );
			score += Rng.Float( 0f, 2f );
			if ( best is not null && score <= best.Value.Score ) continue;
			if ( !inShip && !Nav.SameIsland( start, p ) ) continue;
			best = (p, score, open);
		}
		if ( best is null ) return null;
		var b = best.Value;
		if ( Nav.Path( near, start, b.At ) is not { Length: > 0 } path || path[^1].DistanceTo( b.At ) > 1.5f ) return null;
		LastScore = b.Score;
		return (b.At, b.Yaw);
	}

	/// <summary> How shut in a spot is: of 16 rays out (at two heights) and one up, how many hit something close. Also the most open way (yaw), which the egg faces. </summary>
	public static (float Score, float OpenYaw) Hidden( Node3D context, Vector3 at )
	{
		var score = 0f;
		var openYaw = 0f;
		var openBest = -1f;
		for ( var k = 0; k < 8; k++ )
		{
			var a = k / 8f * MathF.Tau;
			var dir = new Vector3( MathF.Sin( a ), 0f, MathF.Cos( a ) );
			var free = 0f;
			foreach ( var h in new[] { 0.4f, 1.1f } )
			{
				var from = at + Vector3.Up * h;
				var hit = Trace.Ray( context, from, from + dir * 3.5f, Layers.World | Layers.Plant );
				if ( hit.Hit ) score += 1f - 0.5f * hit.Fraction;
				free += hit.Hit ? hit.Fraction : 1f;
			}
			if ( free > openBest ) { openBest = free; openYaw = a; }
		}
		var up = Trace.Ray( context, at + Vector3.Up * 0.5f, at + Vector3.Up * 8f, Layers.World | Layers.Plant );
		if ( up.Hit ) score += 3f;
		return (score, openYaw);
	}

	/// <summary> A robot here walked up to it (only a robot without a spider wakes it). </summary>
	public static void Touch( PlayerController by )
	{
		if ( State != 1 || !Lacks( by ) ) return;
		if ( Net.IsClient ) { Net.Instance?.RequestEgg( Number ); return; }
		Hatch( by );
	}

	/// <summary> The host (or offline): the egg starts hatching, and at the burst a spider comes out for `by`. </summary>
	public static void Hatch( PlayerController by )
	{
		if ( State != 1 || by is null ) return;
		finder = by.NetPeer;
		var egg = Current;
		egg.Begin( by, () =>
		{
			if ( !GodotObject.IsInstanceValid( by ) || !GodotObject.IsInstanceValid( egg ) ) return;
			if ( AllyCommander.Of( by ) is { } commander ) commander.Unlocked = true;
			var spider = SeaSpider.Spawn( by.GetTree().CurrentScene, egg.GlobalPosition + Vector3.Up * 0.05f, 100000f, ally: true, owner: by );
			spider.GlobalBasis = new Basis( Vector3.Up, egg.Rotation.Y );
			spider.StartHatch();
			GD.Print( $"[egg] hatched for {by.Name}" );
		} );
	}

	/// <summary> The area's middle on the floor (the wreck site's is its sand plain; inside the ship, where the robots come in). </summary>
	public static Vector3 Middle
	{
		get
		{
			if ( SeaTerrain.Area == SeaTerrain.Wreck && AreaTwo.ShipLevel ) return ShipWreck.World( ShipWreck.ArriveLocal );
			var c = SeaTerrain.Area == SeaTerrain.Wreck ? new Vector3( SeaTerrain.PlainCentre.X, 0f, SeaTerrain.PlainCentre.Y ) : Vector3.Zero;
			return c with { Y = SeaTerrain.HeightAt( c.X, c.Z ) };
		}
	}

	/// <summary> Tests: the egg's place. </summary>
	public static Vector3? Where => Current is not null && GodotObject.IsInstanceValid( Current ) ? Current.GlobalPosition : null;

	/// <summary> The host's wave state: number, place, yaw, state, area, finder (peer id in two 16 bit halves). </summary>
	public static IEnumerable<float> Pack()
	{
		var at = Where ?? Vector3.Zero;
		var yaw = Current is not null && GodotObject.IsInstanceValid( Current ) ? Current.Rotation.Y : 0f;
		var s = new List<float> { Number, at.X, at.Y, at.Z, yaw, State, SeaTerrain.Area };
		NetCreatures.WritePeer( s, finder );
		return s;
	}

	/// <summary> A joiner: the host's egg. </summary>
	public static void Apply( float[] s, int i )
	{
		if ( s.Length < i + 9 ) return;
		int number = (int)s[i], state = (int)s[i + 5], where = (int)s[i + 6];
		finder = NetCreatures.ReadPeer( s, i + 7 );
		if ( where != SeaTerrain.Area || state == 0 ) return;
		var at = new Vector3( s[i + 1], s[i + 2], s[i + 3] );
		if ( number != Number || Current is null || !GodotObject.IsInstanceValid( Current ) )
		{
			if ( PlayerSurvivor.Local?.Controller is not { } me ) return;
			Place( me.GetTree().CurrentScene, at, s[i + 4], number, state == 1 ? 1 : 3 );
			return;
		}
		if ( state >= 2 && Current.Phase == 1 ) Current.Begin( NetCreatures.PlayerOf( finder ), null );
	}
}

/// <summary>
/// The egg itself: a speckled pale shell half sunk in a ring of pebbles, held by a few strands of silk, a teal glow
/// through it that beats like a heart. Hatching: it rocks harder and harder, cracks three times (glowing seams), then
/// the top bursts off in shards with a flash and a cloud of bubbles, and the bottom of the shell stays as a cup.
/// </summary>
public partial class EggNest : Node3D
{
	public const float Radius = 0.34f;
	public const float BurstAt = 2.4f;
	static readonly float[] CrackTimes = { 0.5f, 1.15f, 1.8f };
	public int Phase = 1;
	public float SinceHatched => Phase == 3 ? hatchT - BurstAt : 0f;
	public float HatchTime => hatchT;

	Node3D egg, top;
	MeshInstance3D whole, cup;
	readonly List<Node3D> cracks = new();
	OmniLight3D glow;
	float beat, hatchT, wobble;
	TimeUntil nextBeat = 0.5f, nextBubble = 1f;
	PlayerController by;
	Action burst;
	readonly List<(Node3D Node, Vector3 Velocity, Vector3 Spin)> shards = new();

	static readonly SphereMesh ShardMesh = new() { Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 5 };
	static StandardMaterial3D shell, speckle, glowSpot, seam, pebble, silk;
	static void Paints()
	{
		if ( shell is not null ) return;
		shell = new StandardMaterial3D { AlbedoColor = new Color( 0.93f, 0.92f, 0.82f ), Roughness = 0.5f, CullMode = BaseMaterial3D.CullModeEnum.Disabled, EmissionEnabled = true, Emission = new Color( 0.75f, 0.95f, 0.9f ), EmissionEnergyMultiplier = 0.25f };
		speckle = new StandardMaterial3D { AlbedoColor = new Color( 0.5f, 0.6f, 0.55f ), Roughness = 0.7f };
		glowSpot = new StandardMaterial3D { AlbedoColor = SpiderEgg.Teal, EmissionEnabled = true, Emission = SpiderEgg.Teal, EmissionEnergyMultiplier = 1.2f };
		seam = new StandardMaterial3D { AlbedoColor = SpiderEgg.Teal, EmissionEnabled = true, Emission = SpiderEgg.Teal, EmissionEnergyMultiplier = 4f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		pebble = new StandardMaterial3D { AlbedoColor = new Color( 0.36f, 0.34f, 0.32f ), Roughness = 0.95f };
		silk = new StandardMaterial3D { AlbedoColor = new Color( 0.85f, 0.95f, 0.95f, 0.35f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.4f };
	}

	public override void _Ready()
	{
		Paints();
		var random = new Random( (int)(GetInstanceId() % int.MaxValue) );
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		// A ring of pebbles round it, half in the sand.
		for ( var i = 0; i < 9; i++ )
		{
			var a = i / 9f * MathF.Tau + R( -0.2f, 0.2f );
			var size = R( 0.07f, 0.14f );
			AddChild( new MeshInstance3D
			{
				Name = "Pebble", Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 12, Rings = 6 }, MaterialOverride = pebble,
				Position = new Vector3( MathF.Cos( a ) * 0.55f, size * 0.15f, MathF.Sin( a ) * 0.55f ),
				Basis = new Basis( Vector3.Up, R( 0f, MathF.Tau ) ) * Basis.FromScale( new Vector3( size * 1.3f, size * 0.6f, size ) ),
			} );
		}
		// The egg, leaning a little, sunk a little.
		egg = new Node3D { Name = "Egg", Position = new Vector3( 0f, Radius * 0.75f, 0f ), Rotation = new Vector3( R( -0.12f, 0.12f ), 0f, R( -0.12f, 0.12f ) ) };
		AddChild( egg );
		// Whole, one smooth shell; once hatched only the bottom is left as a cup.
		cup = new MeshInstance3D { Name = "Cup", Mesh = new SphereMesh { Radius = Radius, Height = Radius, IsHemisphere = true, RadialSegments = 20, Rings = 6 }, MaterialOverride = shell, Rotation = new Vector3( MathF.PI, 0f, 0f ), Visible = false };
		egg.AddChild( cup );
		top = new Node3D { Name = "Top" };
		egg.AddChild( top );
		whole = new MeshInstance3D { Name = "Shell", Mesh = new SphereMesh { Radius = Radius, Height = Radius * 2f, RadialSegments = 24, Rings = 14 }, MaterialOverride = shell };
		egg.AddChild( whole );
		// The top half is a bit taller than the bottom: an egg, not a ball.
		whole.Mesh = EggMesh();
		// Speckles, some of them glowing.
		for ( var i = 0; i < 22; i++ )
		{
			var a = R( 0f, MathF.Tau );
			var up = R( -0.75f, 0.9f );
			var onTop = up > 0f;
			var n = new Vector3( MathF.Cos( a ) * MathF.Sqrt( 1f - up * up ), up, MathF.Sin( a ) * MathF.Sqrt( 1f - up * up ) );
			var p = n * Radius;
			if ( onTop ) p.Y *= 1.5f;
			var size = R( 0.025f, 0.05f );
			var dot = new MeshInstance3D { Name = "Speckle", Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 6, Rings = 3 }, MaterialOverride = i % 3 == 0 ? glowSpot : speckle, Position = p * 0.985f };
			dot.Basis = Shapes.LookAt( n ) * Basis.FromScale( new Vector3( size, size, size * 0.3f ) );
			(onTop ? top : egg).AddChild( dot );
		}
		// Three cracks on the dome, hidden until they open: zigzags of glowing seam.
		for ( var c = 0; c < CrackTimes.Length; c++ )
		{
			var crack = new Node3D { Name = $"Crack {c + 1}", Visible = false };
			top.AddChild( crack );
			var a0 = c / 3f * MathF.Tau + R( -0.4f, 0.4f );
			var prev = Vector2.Zero;
			for ( var k = 0; k < 5; k++ )
			{
				var a = a0 + (k % 2 == 0 ? 0.16f : -0.16f);
				var up = 0.15f + k * 0.16f;
				var n = new Vector3( MathF.Cos( a ) * MathF.Sqrt( 1f - up * up ), up, MathF.Sin( a ) * MathF.Sqrt( 1f - up * up ) );
				var p = n * Radius * 1.01f;
				p.Y *= 1.5f;
				crack.AddChild( new MeshInstance3D { Name = "Seam", Mesh = new BoxMesh { Size = new Vector3( 0.014f, 0.13f, 0.012f ) }, MaterialOverride = seam, Position = p, Basis = Shapes.LookAt( n ) * new Basis( Vector3.Forward, k % 2 == 0 ? 0.6f : -0.6f ) } );
			}
			cracks.Add( crack );
		}
		// A few strands of silk holding it.
		for ( var i = 0; i < 4; i++ )
		{
			var a = i / 4f * MathF.Tau + R( 0f, 0.6f );
			var foot = new Vector3( MathF.Cos( a ) * 0.75f, 0.02f, MathF.Sin( a ) * 0.75f );
			var hold = new Vector3( MathF.Cos( a ) * Radius * 0.85f, Radius * 1.05f, MathF.Sin( a ) * Radius * 0.85f );
			var d = hold - foot;
			AddChild( new MeshInstance3D
			{
				Name = "Silk", Mesh = new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 5, Rings = 1 }, MaterialOverride = silk, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Transform = new Transform3D( Shapes.LookAt( d ) * new Basis( Vector3.Right, MathF.PI * 0.5f ) * Basis.FromScale( new Vector3( 0.004f, d.Length(), 0.004f ) ), (foot + hold) * 0.5f ),
			} );
		}
		glow = new OmniLight3D { Name = "Glow", LightColor = SpiderEgg.Teal, LightEnergy = 0.6f, OmniRange = 3.2f, ShadowEnabled = false, Position = new Vector3( 0f, Radius * 2.6f, 0f ) };
		AddChild( glow );
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		var now = (float)Clock.Now;
		beat = MathF.Max( 0f, beat - dt * 2.2f );
		if ( Phase == 1 )
		{
			// The heartbeat: a swell of light and a little throb, heard close by.
			if ( nextBeat <= 0f )
			{
				nextBeat = 1.45f;
				beat = 1f;
				if ( PlayerSurvivor.Local is { } listener && listener.RealPosition.DistanceTo( GlobalPosition ) < SpiderEgg.HeartbeatRange )
					Sfx.Play( "egg_heartbeat", GlobalPosition + Vector3.Up * 0.4f, 0.9f );
			}
			if ( nextBubble <= 0f )
			{
				nextBubble = Rng.Float( 1.8f, 3.5f );
				WaterBubble.Create( GlobalPosition + Vector3.Up * (Radius * 2.1f) + Rng.InSphere( 0.12f ), Rng.Float( 0.04f, 0.09f ), 0f, Rng.Float( 2f, 3.5f ) );
			}
			egg.Scale = Vector3.One * (1f + 0.035f * beat);
			glow.LightEnergy = 0.5f + 1.1f * beat;
			glowSpot.EmissionEnergyMultiplier = 1f + 2.5f * beat;
			// The robot at this screen (a joiner's screen asks the host).
			if ( PlayerSurvivor.Local is { IsAlive: true } me )
			{
				var at = me.RealPosition;
				if ( at.Flat().DistanceTo( GlobalPosition.Flat() ) < SpiderEgg.Reach && MathF.Abs( at.Y - GlobalPosition.Y ) < 2.2f ) SpiderEgg.Touch( me.Controller );
			}
			return;
		}
		if ( Phase == 2 ) Hatching( dt, now );
		else if ( Phase == 3 )
		{
			hatchT += dt;
			glow.LightEnergy = MathF.Max( 0f, MathX.Lerp( 5f, 0f, (hatchT - BurstAt) / 3f ) );
		}
		Shards( dt );
	}

	/// <summary> Starts the hatching (`then` runs at the burst: the host spawns the spider there). </summary>
	public void Begin( PlayerController finder, Action then )
	{
		if ( Phase != 1 ) return;
		Phase = 2;
		hatchT = 0f;
		by = finder;
		burst = then;
		Sfx.Play( "egg_crack", GlobalPosition + Vector3.Up * 0.4f, 0.6f, 1.2f );
	}

	void Hatching( float dt, float now )
	{
		var before = hatchT;
		hatchT += dt;
		// Rocks harder and harder, with a hop now and then.
		var k = MathX.Clamp( hatchT / BurstAt, 0f, 1f );
		wobble += dt * (6f + 16f * k);
		var amp = 0.04f + 0.3f * k * k;
		top.Position = Vector3.Up * MathF.Max( 0f, MathF.Sin( wobble * 0.5f ) ) * 0.03f * k;
		egg.Rotation = new Vector3( MathF.Sin( wobble ) * amp, 0f, MathF.Sin( wobble * 1.3f + 1f ) * amp * 0.7f );
		egg.Scale = Vector3.One * (1f + 0.04f * MathF.Sin( wobble * 2f ) * k);
		glow.LightEnergy = 1f + 3f * k + 1.5f * MathF.Max( 0f, MathF.Sin( now * 20f ) ) * k;
		glowSpot.EmissionEnergyMultiplier = 2f + 4f * k;
		for ( var c = 0; c < CrackTimes.Length; c++ )
			if ( before < CrackTimes[c] && hatchT >= CrackTimes[c] )
			{
				cracks[c].Visible = true;
				Sfx.Play( "egg_crack", GlobalPosition + Vector3.Up * 0.4f, 0.9f, 1f - 0.08f * c );
				for ( var i = 0; i < 3; i++ ) Shard( egg.GlobalPosition + Vector3.Up * Radius * 1.3f + Rng.InSphere( 0.12f ), 0.5f + 0.2f * c, 0.6f );
			}
		if ( hatchT >= BurstAt ) Burst();
	}

	void Burst()
	{
		Phase = 3;
		var at = egg.GlobalPosition + Vector3.Up * Radius;
		top.Visible = false;
		whole.Visible = false;
		cup.Visible = true;
		egg.Rotation = Vector3.Zero;
		egg.Scale = Vector3.One;
		for ( var i = 0; i < 12; i++ ) Shard( at + Rng.InSphere( 0.15f ) + Vector3.Up * 0.2f, 1.6f, 1f );
		for ( var i = 0; i < 22; i++ ) WaterBubble.Create( at + Rng.InSphere( 0.35f ), Rng.Float( 0.06f, 0.18f ), Rng.Float( 0f, 0.25f ), Rng.Float( 1f, 2.2f ) );
		for ( var i = 0; i < 10; i++ )
		{
			var a = i / 10f * MathF.Tau;
			GpuFx.SandPuff( GlobalPosition + Vector3.Up * 0.1f, new Vector3( MathF.Cos( a ), 0.3f, MathF.Sin( a ) ) * 1.4f, new Color( 0.75f, 0.7f, 0.58f ), 26f, 1.6f );
		}
		Sfx.Play( "egg_hatch", at, 1f );
		if ( by is not null && by == PlayerSurvivor.Local?.Controller ) GameHud.Announce( $"Your spider hatched! Press {Controls.Label( "command" )} to command it", SpiderEgg.Teal );
		else GameHud.Announce( "A spider hatched", SpiderEgg.Teal );
		burst?.Invoke();
		burst = null;
	}

	/// <summary> The shader warmup: every crack showing. </summary>
	public void PoseCracked() { foreach ( var c in cracks ) c.Visible = true; }

	/// <summary> The shader warmup: burst, shards and all. </summary>
	public void PoseHatched() { Phase = 2; hatchT = BurstAt; Burst(); }

	/// <summary> Joined after it hatched: only the cup of the shell is left. </summary>
	public void ShowHatched()
	{
		Phase = 3;
		hatchT = BurstAt + 10f;
		if ( top is not null ) top.Visible = false;
		if ( whole is not null ) { whole.Visible = false; cup.Visible = true; }
	}

	/// <summary> A sphere stretched 1.5x above its middle (matching the speckles and cracks laid on it). </summary>
	static ArrayMesh eggMesh;
	static ArrayMesh EggMesh()
	{
		if ( eggMesh is not null ) return eggMesh;
		var arrays = new SphereMesh { Radius = Radius, Height = Radius * 2f, RadialSegments = 24, Rings = 14 }.GetMeshArrays();
		var verts = (Vector3[])arrays[(int)Mesh.ArrayType.Vertex];
		var normals = (Vector3[])arrays[(int)Mesh.ArrayType.Normal];
		for ( var i = 0; i < verts.Length; i++ )
			if ( verts[i].Y > 0f ) { verts[i].Y *= 1.5f; normals[i] = new Vector3( normals[i].X, normals[i].Y / 1.5f, normals[i].Z ).Normalized(); }
		arrays[(int)Mesh.ArrayType.Vertex] = verts;
		arrays[(int)Mesh.ArrayType.Normal] = normals;
		eggMesh = new ArrayMesh();
		eggMesh.AddSurfaceFromArrays( Mesh.PrimitiveType.Triangles, arrays );
		return eggMesh;
	}

	void Shard( Vector3 at, float speed, float size )
	{
		var node = new MeshInstance3D
		{
			Name = "Shell Shard", Mesh = ShardMesh, MaterialOverride = shell,
			Scale = new Vector3( Rng.Float( 0.035f, 0.07f ), 0.012f, Rng.Float( 0.03f, 0.06f ) ) * size,
		};
		AddChild( node );
		node.GlobalPosition = at;
		var v = (Rng.InSphere( 1f ) + Vector3.Up * 1.2f).Normalized() * speed * Rng.Float( 0.6f, 1.2f );
		shards.Add( (node, v, Rng.InSphere( 9f )) );
	}

	void Shards( float dt )
	{
		var floor = GlobalPosition.Y + 0.02f;
		for ( var i = 0; i < shards.Count; i++ )
		{
			var (node, v, spin) = shards[i];
			if ( !IsInstanceValid( node ) ) continue;
			if ( v == Vector3.Zero ) continue;
			// Slow, sinking through water.
			v += Vector3.Down * 3f * dt;
			v *= MathF.Exp( -2.2f * dt );
			var p = node.GlobalPosition + v * dt;
			if ( p.Y <= floor + 0.01f ) { p.Y = floor + 0.01f; v = Vector3.Zero; }
			node.GlobalPosition = p;
			if ( v != Vector3.Zero ) node.Rotation += spin * dt;
			shards[i] = (node, v, spin);
		}
	}
}
