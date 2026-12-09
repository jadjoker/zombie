using Godot;

/// <summary>
/// Port of the s&box Squilien: a floating jellyfish-squid. A squashed dome bell with glowing spots, big slanted alien
/// eyes that blink a little out of step, a frill of curved spines and a glowing crown; tentacles hang underneath as a
/// soft verlet chain. It swims like a real jellyfish (user's reference video): each stroke the bell squeezes tall and
/// narrow and pushes, then relaxes wide and flat with a jelly wobble (an underdamped spring), and the tentacles just
/// trail and sway slowly behind it, drawing in a little as the bell squeezes (they used to whip about). It keeps its distance, circling you in pulses,
/// and lobs ink balls (two in a row ink your view). Tentacle segments can be shot off; the bell is the body.
/// Numbers are the s&box ones (inches).
/// </summary>
public partial class Squilien : Creature
{
	public override bool OwnGore => true;   // its own full death burst (MobBurst)
	public override string Voice => "spot_squid";
	public float BellRadius = 22f;
	public int Tentacles = 6;
	public int TentacleSegments = 4;
	public float SegmentLength = 10f;
	public float TentacleRadius = 3.4f;
	public float PreferredDistance = 420f;
	public float HoverHeight = 150f;
	public float PulseInterval = 1.1f;
	public float PulseThrust = 240f;
	public float Drag = 1.4f;
	public float OrbitSpeed = 14f;
	public float MinAltitude = 60f;
	public float ThrowCooldown = 2.4f;
	public float ThrowRange = 1200f;
	public float InkSpeed = 750f;
	public float InkGravity = 300f;
	public float InkDamage = 5f;
	public float TentacleHealth = 12f;
	public float BellMultiplier = 1.1f;
	public float TentacleMultiplier = 0.12f;
	public float ChipChance = 0.35f;

	public float Hue = -1f;
	/// <summary> Tests pin the colour so model comparisons match run to run (-1: random). </summary>
	public static float TestHue = -1f;
	public int PulseCount;
	public static readonly List<Squilien> All = new();
	public Color BodyColor { get; private set; }
	static readonly float[] SquilienHues = { 0.92f, 0.78f, 0.58f, 0.48f, 0.01f };
	/// <summary> The tentacles: a paler tint of the bell, so they still read in the bell's shadow. </summary>
	public Color TentacleColor { get; private set; }
	Color ColourOf( Piece piece ) => piece.Index == 0 ? BodyColor : TentacleColor;
	public Color SpotColor { get; private set; }
	public Color GooColor { get; private set; }
	public Color InkColor { get; private set; }
	public override GibRecipe Gibs => GibRecipes.Jelly( BodyColor, SpotColor, GooColor, suckers: true );

	sealed class Piece
	{
		public int Index;
		public CreaturePart Go;
		public Node3D Skin;
		public MeshInstance3D Renderer;
		public float Radius;
		public float Health;
		public float Hurt;
		public bool Gone;
		public Vector3 Position;   // metres
		public Vector3 Velocity;   // s&box units/s
		public TimeSince Flash = 99f;
	}

	sealed class Tentacle
	{
		public float Angle;
		public float Phase;
		public readonly List<Piece> Pieces = new();
	}

	sealed class Eye
	{
		public string Name;
		public Node3D Go, Glint;
		public Vector3 Scale, GlintScale, RestAt, GlintAt;
		public float Closed;
		public float Start = -1f;
		public float Length = 0.16f;
	}

	Piece bell;
	readonly List<Eye> eyes = new();
	/// <summary> The glowing spots on the bell and where they sit with the bell at rest: they ride its squeeze and relax
	/// (user's ask: they sank in and popped out as it swam, being fixed to the bell while its skin changed shape). </summary>
	readonly List<(MeshInstance3D Dot, Transform3D At)> spotDots = new();
	const float SpotRestWide = 1f, SpotRestTall = 0.78f;
	float nextBlink;
	bool doubleBlinkPending;
	readonly List<Tentacle> tentacles = new();
	readonly List<Piece> all = new();
	Vector3 velocity;   // s&box units/s
	TimeUntil nextPulse;
	TimeUntil nextThrow;
	float orbitSign = 1f;
	int seenPulses;
	/// <summary> The bell's squeeze, 0 relaxed (wide and flat) to 1 squeezed (tall and narrow): a springy follower of `beat`, so it overshoots and wobbles like jelly. </summary>
	float squeeze, squeezeVel;
	TimeSince sinceStroke = 99f;
	Vector3 stroke;
	/// <summary> Tests: the widest and narrowest the bell has been (its width over its rest width). </summary>
	public float WidestBell = 0f, NarrowestBell = 9f;
	/// <summary> Tests: the fastest a tentacle segment has moved (m/s), to see they no longer whip. </summary>
	public float FastestTentacle;   // relative to the bell
	/// <summary> Tests: where each tentacle's tip is, from the bell's centre (metres). </summary>
	public IEnumerable<Vector3> TentacleTips()
	{
		foreach ( var t in tentacles )
		{
			var last = t.Pieces.LastOrDefault( p => !p.Gone );
			if ( last is not null ) yield return last.Position - GlobalPosition;
		}
	}
	TimeSince bleedTimer;

	public static Squilien Spawn( Node parent, Vector3 position, float maxHealth )
		=> Place( new Squilien { Name = "Squilien" }, parent, position, maxHealth );

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Cleanup()
	{
		foreach ( var piece in all ) if ( !piece.Gone && IsInstanceValid( piece.Go ) ) piece.Go.QueueFree();
	}

	protected override void Setup()
	{
		BeginSetup( 130f );
		if ( Hue < 0f ) Hue = TestHue >= 0f ? TestHue : Rng.Float();
		var hue = Hue;
		// A bright pastel body, so the black alien eyes and glowing spots read against it (it was near black, and the
		// whole creature was a dark blob in the murk).
		// Candy colours only (bubblegum, violet, sky blue, aqua, salmon): the old free hue also gave olive and brown.
		var bodyHue = SquilienHues[(int)(hue * SquilienHues.Length) % SquilienHues.Length] + (hue * SquilienHues.Length % 1f - 0.5f) * 0.04f;
		BodyColor = Shapes.Hsv( bodyHue, 0.62f, 0.96f );
		TentacleColor = Shapes.Hsv( bodyHue + 0.03f, 0.42f, 1f );
		SpotColor = Shapes.Glow( bodyHue + 0.5f, 2.2f );
		GooColor = Shapes.Hsv( bodyHue + 0.35f, 0.95f, 1f );
		InkColor = Shapes.Hsv( 0.76f, 0.75f, 0.28f );
		nextPulse = Rng.Float( 0.1f, PulseInterval );
		nextThrow = Rng.Float( 1f, ThrowCooldown + 1f );
		orbitSign = Rng.Float() < 0.5f ? -1f : 1f;
		seenPulses = PulseCount;
		Build( hue );
		// Built after this frame's update: pose it now, or its parts draw at full mesh size for a frame.
		_Process( 0.0 );
	}

	/// <summary> Which model set: the whole-body w3f (the user's pick, 12/8) unless `--aiparts` names another
	/// (`--aiparts orig`, or any folder that does not exist, gives the original sculpts). </summary>
	public static readonly string Parts = JunkCrab.AiParts != "" ? JunkCrab.AiParts : "w3h";

	static readonly Dictionary<string, PackedScene> models = new();

	static Node3D Model( string name )
	{
		if ( !models.TryGetValue( name, out var scene ) )
		{
			// Trial: Hunyuan3D-made parts (squilien_ai/<version>/) with `--aiparts <version>`, like the junk crab.
			var ai = $"res://assets/models/creatures/squilien_ai/{Parts}/{name}.fbx";
			models[name] = scene = GD.Load<PackedScene>( Parts != "" && ResourceLoader.Exists( ai ) ? ai : $"res://assets/models/creatures/squilien/{name}.fbx" );
		}
		return scene?.Instantiate<Node3D>();
	}

	void Build( float hue )
	{
		var random = new Random( (int)(hue * 100000f) + 7 );
		float Range( float a, float b ) => a + (float)random.NextDouble() * (b - a);

		bell = NewPart( "Squilien Bell", BellRadius, 0, "bell" );
		bell.Position = GlobalPosition;
		all.Add( bell );
		var bellGo = bell.Go;

		var spots = random.Next( 5, 8 );
		for ( var s = 0; s < spots; s++ )
		{
			var yaw = Range( 0f, 360f );
			var up = Range( 0.25f, 0.9f );
			var dirS = new Vector3( MathF.Cos( MathX.Rad( yaw ) ) * MathF.Sqrt( 1f - up * up ), MathF.Sin( MathX.Rad( yaw ) ) * MathF.Sqrt( 1f - up * up ), up ).Normalized();
			if ( dirS.X > 0.55f && dirS.Z < 0.5f ) continue;
			var dot = AddDot( bellGo, dirS, BellRadius, BellRadius * Range( 0.1f, 0.18f ), SpotColor );
			spotDots.Add( (dot, dot.Transform) );
		}

		foreach ( var side in new[] { -1f, 1f } )
		{
			var dirS = new Vector3( 0.82f, side * 0.52f, 0.14f ).Normalized();
			var eye = new Node3D { Name = "Eye" };
			bellGo.AddChild( eye );
			eye.Transform = new Transform3D( Shapes.LookAt( U.Sbox( dirS ) ), U.Sbox( dirS * BellRadius * 0.96f ) );
			var eyeName = side > 0f ? "eye_l" : "eye_r";
			// Whole-body models: the eyes go in that model's own sockets (and sized to them); the glint moves along.
			var moved = Vector3.Zero;
			if ( SlicePlacement( eyeName ) is Transform3D placed )
			{
				moved = placed.Origin - eye.Position;
				eye.Transform = placed;
			}
			var sliced = SliceModel( eyeName );
			var model = sliced ?? Model( eyeName );
			if ( model is not null )
			{
				if ( sliced is null ) model.Basis = new Basis( Vector3.Up, MathF.PI * 0.5f ) * Basis.FromScale( Vector3.One * 2.54f * BellRadius / 32f );
				eye.AddChild( model );
				foreach ( var mesh in model.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
					mesh.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color( 0.02f, 0.015f, 0.03f ), Roughness = 0.1f, Metallic = 0.3f };
			}
			var glint = AddDot( bellGo, (dirS + new Vector3( 0.02f, -side * 0.08f, 0.14f )).Normalized(), BellRadius * 1.04f, BellRadius * 0.05f, Shapes.Glow( Hue + 0.5f, 3f ), glow: true );
			glint.Position += moved;
			eyes.Add( new Eye { Name = eyeName, Go = eye, Glint = glint, Scale = eye.Scale, GlintScale = glint.Scale, RestAt = eye.Position, GlintAt = glint.Position } );
			nextBlink = (float)Clock.Now + Range( 1.5f, 4f );
		}

		// (No frill of spines round the bottom of the bell any more: user's ask 12/3.)
		var crown = Shapes.Part( bellGo, "Crown", new Vector3( -BellRadius * 0.15f, 0, BellRadius * 0.62f ), Shapes.Ellipsoid( 0.45f * BellRadius, 0.45f * BellRadius, 0.18f * BellRadius ), GooColor.Lerp( Colors.White, 0.35f ), glow: true );
		spotDots.Add( (crown, crown.Transform) );

		var count = Math.Clamp( Tentacles, 1, 7 );
		var segments = Math.Clamp( TentacleSegments, 1, 4 );
		for ( var t = 0; t < count; t++ )
		{
			var tentacle = new Tentacle { Angle = t * 360f / count + Range( -12f, 12f ), Phase = Range( 0f, 6.28f ) };
			var anchor = Anchor( tentacle );
			for ( var s = 0; s < segments; s++ )
			{
				var index = 1 + t * segments + s;
				var radius = TentacleRadius * MathX.Lerp( 1f, 0.55f, s / (float)Math.Max( 1, segments - 1 ) );
				var piece = NewPart( $"Squilien Tentacle {t}.{s}", radius, index, $"tentacle_{t}_{s}" );
				piece.Health = TentacleHealth;
				piece.Position = anchor + Vector3.Down * SegmentLength * (s + 1) * U.In;
				piece.Go.GlobalPosition = piece.Position;
				tentacle.Pieces.Add( piece );
				all.Add( piece );
			}
			tentacles.Add( tentacle );
		}
	}

	Piece NewPart( string name, float radius, int index, string slice )
	{
		var go = CreaturePart.Create( this, index, name, (index == 0 ? radius * 1.1f : radius * 1.3f) * U.In );
		GetTree().CurrentScene.AddChild( go );
		go.GlobalPosition = GlobalPosition;
		var skin = new Node3D { Name = "Skin" };
		go.AddChild( skin );
		var sliced = SliceModel( slice );
		var model = sliced ?? Model( index == 0 ? "bell" : "tentacle" );
		MeshInstance3D renderer;
		if ( model is not null )
		{
			if ( sliced is null ) model.Scale = Vector3.One / 0.64f;
			skin.AddChild( model );
			renderer = model.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().First();
			renderer.MaterialOverride = Shapes.Sheen( Shapes.Material( index == 0 ? BodyColor : TentacleColor, "jelly" ), 0.6f, index == 0 ? 0.4f : 0.6f );
		}
		else renderer = Shapes.Part( skin, "Sphere", Vector3.Zero, Vector3.One, BodyColor, skin: "jelly" );
		return new Piece { Index = index, Go = go, Skin = skin, Renderer = renderer, Radius = radius };
	}

	MeshInstance3D AddDot( Node3D parent, Vector3 dirS, float distance, float size, Color color, bool glow = true )
	{
		var dot = Shapes.Part( parent, "Spot", new Vector3( dirS.X, dirS.Y, dirS.Z * 0.75f ) * distance * 0.97f, Vector3.One, color, glow: glow );
		dot.Basis = Shapes.LookAt( U.Sbox( dirS ) ) * Basis.FromScale( new Vector3( size, size, size * 0.25f ) * 2f * U.In );
		return dot;
	}

	/// <summary> Tools (whole-body model slicing): every piece's model holder by file name, bell first. Slices made in
	/// these holders' space drop straight in (see <see cref="SliceModel"/>). </summary>
	public IEnumerable<(string Name, Node3D Node)> SliceHolders()
	{
		yield return ("bell", bell.Skin);
		foreach ( var e in eyes ) yield return (e.Name, e.Go);
		for ( var t = 0; t < tentacles.Count; t++ )
			for ( var s = 0; s < tentacles[t].Pieces.Count; s++ )
				yield return ($"tentacle_{t}_{s}", tentacles[t].Pieces[s].Skin);
	}

	/// <summary> Whole-body trial (`--aiparts` folder with bell.glb): the creature was made in one piece and cut into
	/// slices already in each holder's own space, so they go in untransformed. Tentacles beyond the sliced set reuse one. </summary>
	static Node3D SliceModel( string name )
	{
		if ( Parts == "" ) return null;
		var dir = $"res://assets/models/creatures/squilien_ai/{Parts}/";
		if ( !ResourceLoader.Exists( dir + "bell.glb" ) ) return null;
		var path = dir + name + ".glb";
		if ( !ResourceLoader.Exists( path ) && name.StartsWith( "tentacle_" ) )
			path = dir + $"tentacle_0_{name[^1]}.glb";
		if ( !ResourceLoader.Exists( path ) ) return null;
		if ( !models.TryGetValue( path, out var scene ) ) models[path] = scene = GD.Load<PackedScene>( path );
		return scene?.Instantiate<Node3D>();
	}

	/// <summary> Whole-body trial: where that model wants an eye (eyes.glb holds a marker per eye, in the bell's space). </summary>
	static Transform3D? SlicePlacement( string name )
	{
		if ( Parts == "" ) return null;
		var path = $"res://assets/models/creatures/squilien_ai/{Parts}/eyes.glb";
		if ( !ResourceLoader.Exists( path ) ) return null;
		if ( !models.TryGetValue( path, out var scene ) ) models[path] = scene = GD.Load<PackedScene>( path );
		var root = scene?.Instantiate<Node3D>();
		var marker = root?.FindChild( name, true, false ) as Node3D;
		Transform3D? at = marker?.Transform;
		root?.Free();
		return at;
	}

	Vector3 Anchor( Tentacle tentacle )
	{
		var local = new Angles( 0f, tentacle.Angle, 0f ).Forward * BellRadius * 0.55f * U.In + Vector3.Down * BellRadius * 0.4f * U.In;
		return GlobalPosition + GlobalBasis.Orthonormalized() * local;
	}

	// ---- Every frame ----

	void UpdateBlink()
	{
		if ( eyes.Count == 0 ) return;
		var now = (float)Clock.Now;
		if ( now >= nextBlink )
		{
			var odd = Rng.Float();
			var slow = odd < 0.2f ? Rng.Float() * 0.25f + 0.2f : 0f;
			var lag = odd is >= 0.2f and < 0.5f ? Rng.Float() * 0.25f + 0.1f : 0f;
			var lagged = Rng.Int( 0, eyes.Count - 1 );
			for ( var i = 0; i < eyes.Count; i++ )
			{
				eyes[i].Start = now + (i == lagged ? lag : 0f);
				eyes[i].Length = 0.16f + slow;
			}
			if ( !doubleBlinkPending && Rng.Float() < 0.2f ) { doubleBlinkPending = true; nextBlink = now + 0.35f + Rng.Float() * 0.2f; }
			else { doubleBlinkPending = false; nextBlink = now + (Rng.Float() < 0.15f ? 5f + Rng.Float() * 3f : 1.5f + Rng.Float() * 3.5f); }
		}
		foreach ( var e in eyes )
		{
			if ( !IsInstanceValid( e.Go ) ) continue;
			var k = e.Start < 0f ? 0f : (now - e.Start) / e.Length;
			e.Closed = k is < 0f or > 1f ? 0f : MathF.Sin( k * MathF.PI );
			e.Go.Scale = new Vector3( e.Scale.X, e.Scale.Y * MathX.Lerp( 1f, 0.06f, e.Closed ), e.Scale.Z );
			if ( IsInstanceValid( e.Glint ) ) e.Glint.Scale = e.GlintScale * MathF.Max( 0.001f, 1f - e.Closed );
		}
	}

	public override void _Process( double delta )
	{
		using var perfAll = Perf.Time( "Squilien total" );
		if ( health is null || bell is null ) return;
		var dt = (float)delta;
		if ( IsDead )
		{
			if ( timeSinceDeath > 1f ) QueueFree();
			return;
		}
		if ( !Frozen ) { using var perfThink = Perf.Time( "Squilien think" ); Think( dt ); }
		if ( diedLocally ) return;
		UpdateBlink();
		if ( !bell.Gone ) CreatureGore.BleedTrail( bell.Position + Vector3.Down * BellRadius * 0.4f * U.In, GooColor, health.Fraction, ref bleedTimer );
		if ( PulseCount != seenPulses ) { seenPulses = PulseCount; sinceStroke = 0f; }
		// The stroke: a quick squeeze (a quarter second), then a slow relax; the bell follows it on a soft spring.
		var t = (float)sinceStroke;
		var beat = t < StrokeTime ? Ease( t / StrokeTime ) : 1f - Ease( MathX.Clamp( (t - StrokeTime) / RelaxTime, 0f, 1f ) );
		var step = MathF.Min( dt, 1f / 30f );
		squeezeVel += ((beat - squeeze) * JellyStiffness - squeezeVel * JellyDamping) * step;
		squeeze += squeezeVel * step;
		PoseBody( dt );
	}

	/// <summary> Inches a second: no tentacle segment moves faster than this (a sudden turn of the bell used to fling them). </summary>
	const float MaxTentacleSpeed = 400f;
	/// <summary> How fast (per second) the tentacles take up the bell's speed: high enough that a stroke swings them, not flings them. </summary>
	const float TentacleDrag = 10f;
	const float StrokeTime = 0.25f, RelaxTime = 0.7f, JellyStiffness = 170f, JellyDamping = 7f;
	static float Ease( float k ) { k = MathX.Clamp( k, 0f, 1f ); return k * k * (3f - 2f * k); }

	void PoseBody( float frame )
	{
		var dt = MathF.Max( frame, 0.0001f );
		var s = squeeze;
		bell.Position = GlobalPosition;
		bell.Go.GlobalTransform = new Transform3D( GlobalBasis.Orthonormalized(), GlobalPosition );
		var r = BellRadius * (1f - 0.12f * bell.Hurt);
		// Relaxed: wide and flat. Squeezed: narrow and tall. The spring's overshoot is the jelly wobble.
		var wide = 1.1f - 0.3f * s;
		var tall = 0.68f + 0.3f * s;
		WidestBell = MathF.Max( WidestBell, wide );
		NarrowestBell = MathF.Min( NarrowestBell, wide );
		bell.Skin.Scale = Shapes.Ellipsoid( wide * r, wide * r, tall * r );
		Tint( bell );
		// The spots stretch and squash with the skin they are on (Godot axes: x and z across, y up).
		var shape = Basis.FromScale( new Vector3( wide / SpotRestWide, tall / SpotRestTall, wide / SpotRestWide ) * (r / BellRadius) );
		foreach ( var (dot, rest) in spotDots )
			if ( IsInstanceValid( dot ) ) dot.Transform = new Transform3D( shape * rest.Basis, shape * rest.Origin );
		// The eyes ride the surface too (only where they sit: their own shape is kept, and blinks scale them).
		foreach ( var e in eyes )
		{
			if ( IsInstanceValid( e.Go ) ) e.Go.Position = shape * e.RestAt;
			if ( IsInstanceValid( e.Glint ) ) e.Glint.Position = shape * e.GlintAt;
		}

		var time = (float)Clock.Now;
		var frameDt = MathF.Min( dt, 1f / 20f );
		const int substeps = 3;
		var h = frameDt / substeps;
		var bellRot = GlobalBasis.Orthonormalized();
		foreach ( var tentacle in tentacles )
		{
			var outward = (bellRot * new Angles( 0f, tentacle.Angle, 0f ).Forward).Flat().SafeNormal();
			var tangent = Vector3.Up.Cross( outward ).SafeNormal();
			for ( var step = 0; step < substeps; step++ )
			{
				var parent = Anchor( tentacle ) / U.In;   // work in inches like s&box
				for ( var i = 0; i < tentacle.Pieces.Count; i++ )
				{
					var piece = tentacle.Pieces[i];
					if ( piece.Gone ) break;
					var along = i / (float)Math.Max( 1, tentacle.Pieces.Count - 1 );
					var pos = piece.Position / U.In;
					var force = Vector3.Down * 220f;
					force += (parent + Vector3.Down * SegmentLength - pos) * MathX.Lerp( 110f, 45f, along );
					// A slow, soft sway that runs down the tentacle (no whipping), and a little drawing in as the bell squeezes.
					var wave = MathF.Sin( time * 1.1f - i * 0.7f + tentacle.Phase );
					force += tangent * wave * (10f + 22f * along);
					force += outward * MathF.Cos( time * 0.8f - i * 0.6f + tentacle.Phase * 1.3f ) * (6f + 10f * along);
					force -= outward * 35f * MathF.Max( 0f, squeeze ) * (0.3f + along);
					// Thick water that the bell carries along: drag pulls them toward the bell's own speed, so they hang under it
					// while it cruises and only swing out when it speeds up or slows (drag against still water streamed them out flat).
					var carried = velocity;
					var vel = carried + (piece.Velocity + force * h - carried) * MathF.Exp( -TentacleDrag * h );
					if ( vel.LengthSquared() > MaxTentacleSpeed * MaxTentacleSpeed ) vel = vel.Normalized() * MaxTentacleSpeed;
					var next = pos + vel * h;
					var offset = next - parent;
					if ( offset.LengthSquared() < 0.01f ) offset = Vector3.Down;
					next = parent + offset.Normalized() * SegmentLength;
					piece.Velocity = (next - pos) / h;
					if ( piece.Velocity.LengthSquared() > MaxTentacleSpeed * MaxTentacleSpeed ) piece.Velocity = piece.Velocity.Normalized() * MaxTentacleSpeed;
					FastestTentacle = MathF.Max( FastestTentacle, (piece.Velocity - velocity).Length() * U.In );
					piece.Position = next * U.In;
					parent = next;
				}
			}
			var previous = Anchor( tentacle );
			foreach ( var piece in tentacle.Pieces )
			{
				if ( piece.Gone ) break;
				var position = piece.Position;
				piece.Go.GlobalTransform = new Transform3D( Shapes.LookAt( position - previous ), (previous + position) * 0.5f );
				var pr = piece.Radius * (1f - 0.25f * piece.Hurt);
				piece.Skin.Scale = Shapes.Ellipsoid( SegmentLength * 0.62f, pr, pr );
				Tint( piece );
				previous = position;
			}
		}
	}

	void Tint( Piece piece )
	{
		var colour = ColourOf( piece );
		var baseColor = colour.Lerp( colour * 0.45f, piece.Hurt ) with { A = 1f };
		var flash = MathX.Clamp( 1f - piece.Flash / 0.1f, 0f, 1f );
		Shapes.Tint( piece.Renderer, baseColor.Lerp( Colors.White * 3f, flash ) );
	}

	// ---- Brain ----

	int TentaclesLeft => tentacles.Count( t => !t.Pieces[0].Gone );

	void Think( float dt )
	{
		var target = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		var strength = MathX.Lerp( 0.45f, 1f, TentaclesLeft / (float)Math.Max( 1, tentacles.Count ) );
		if ( nextPulse <= 0f )
		{
			nextPulse = PulseInterval * Rng.Float( 0.85f, 1.15f );
			PulseCount++;
			var goal = GlobalPosition + Vector3.Up * 30f * U.In;
			if ( target is not null )
			{
				var seen = Seen( target );
				var flat = (GlobalPosition - seen).Flat();
				if ( flat.IsNearlyZero() ) flat = Vector3.Forward;
				var around = flat.Normalized().Rotated( Vector3.Up, MathX.Rad( orbitSign * OrbitSpeed * PulseInterval * 2f ) );
				goal = seen + (around * PreferredDistance + Vector3.Up * HoverHeight) * U.In;
				// A wall between it and the player (the Abyss's maze, the wreck's decks): swim the navmesh's way round
				// instead of pushing into the rock (they were stuck behind walls, playtest 11/30).
				if ( Blocked( goal ) && (Route( seen ) ?? Detour( seen )) is { } via ) goal = OffTheRock( via );
			}
			stroke = (goal - GlobalPosition).SafeNormal() * PulseThrust * strength;
		}
		// The push comes through the squeeze, not in one frame (a one-frame kick yanked the tentacles).
		if ( sinceStroke < StrokeTime ) velocity += stroke * MathF.Min( dt, StrokeTime - (float)sinceStroke ) / StrokeTime;
		velocity *= MathF.Exp( -Drag * dt );
		velocity += Vector3.Down * 12f * dt;
		Move( dt );
		if ( target is not null )
		{
			var face = (target.WorldPosition - GlobalPosition).Flat();
			var tilt = MathX.Clamp( velocity.Length() / 300f, 0f, 1f ) * 15f;
			if ( !face.IsNearlyZero() )
			{
				var wanted = (Shapes.LookAt( face ) * new Angles( tilt, 0f, 0f ).ToBasis()).GetRotationQuaternion();
				GlobalBasis = new Basis( GlobalBasis.Orthonormalized().GetRotationQuaternion().SafeSlerp( wanted, MathX.Clamp( dt * 3f, 0f, 1f ) ) );
			}
			if ( nextThrow <= 0f ) TryThrow( target );
		}
	}

	bool Blocked( Vector3 goal ) => Trace.Sphere( this, BellRadius * 0.6f * U.In, GlobalPosition, goal, Layers.World ).Hit;

	Vector3 wasAt;
	double wasWhen;

	/// <summary>
	/// The path's corners hug the rock, and a bell that clips it there hung on it for good: the way on from a blocked
	/// line is out from the face it hits, and after a second without getting anywhere, straight off it.
	/// </summary>
	Vector3 OffTheRock( Vector3 via )
	{
		var tr = Trace.Sphere( this, BellRadius * 0.8f * U.In, GlobalPosition, via, Layers.World );
		var stuck = false;
		if ( GlobalPosition.DistanceTo( wasAt ) > 1.2f ) { wasAt = GlobalPosition; wasWhen = Clock.Now; }
		else stuck = Clock.Now - wasWhen > 1.0;
		if ( stuck )
		{
			wasWhen = Clock.Now - 0.4;   // (another try soon)
			var off = tr.Hit && tr.Normal.LengthSquared() > 0.5f ? tr.Normal : (GlobalPosition - via).SafeNormal();
			return GlobalPosition + off * 2.5f + (via - GlobalPosition).SafeNormal().Cross( Vector3.Up ) * Rng.Float( -3f, 3f ) + Vector3.Up * Rng.Float( 0f, 1.2f );
		}
		return tr.Hit && !tr.StartedSolid && tr.Normal.LengthSquared() > 0.5f ? tr.HitPosition.Lerp( via, 0.5f ) + tr.Normal * 1.4f : via;
	}

	/// <summary> In the Abyss: the route map's way round the maze, at its hover height. </summary>
	Vector3? Route( Vector3 to )
	{
		if ( ChaseMap.Waypoint( GlobalPosition, to ) is not { } via ) return null;
		Detours++;
		return via + Vector3.Up * MathF.Min( HoverHeight * U.In, 1.6f );
	}

	/// <summary> The next turn of the navmesh's path to the player, raised off the floor as far as the room allows. </summary>
	Vector3? Detour( Vector3 to )
	{
		// From the floor under each: the nearest navmesh to a swimmer up by a wall could be the far side of it.
		Vector3 Floor( Vector3 p ) { var down = Trace.Ray( this, p, p + Vector3.Down * 20f, Layers.World ); return Nav.Closest( this, down.Hit ? down.HitPosition : p ); }
		var path = Nav.Path( this, Floor( GlobalPosition ), Floor( to ) );
		if ( path is null || path.Length < 2 ) return null;
		foreach ( var corner in path )
		{
			if ( (corner - GlobalPosition).Flat().Length() < 1.5f ) continue;
			var rise = MathF.Min( HoverHeight * U.In, 1.6f );
			var up = Trace.Ray( this, corner + Vector3.Up * 0.3f, corner + Vector3.Up * (rise + 0.8f), Layers.World );
			if ( up.Hit ) rise = MathF.Max( 0.4f, up.HitPosition.Y - corner.Y - 0.8f );
			Detours++;
			return corner + Vector3.Up * rise;
		}
		return null;
	}

	/// <summary> Tests: how often a Squilien swam round a wall. </summary>
	public static int Detours;

	void Move( float dt )
	{
		var position = GlobalPosition;
		var stepV = velocity * U.In * dt;
		if ( !stepV.IsNearlyZero() )
		{
			var tr = Trace.Sphere( this, BellRadius * 0.8f * U.In, position, position + stepV + stepV.Normalized() * 20f * U.In, Layers.World );
			if ( tr.Hit && !tr.StartedSolid )
			{
				velocity -= tr.Normal * velocity.Dot( tr.Normal ) * 1.6f;
				stepV = velocity * U.In * dt;
			}
		}
		var ground = Trace.Ray( this, position, position + Vector3.Down * 500f * U.In, Layers.World );
		if ( ground.Hit && (position.Y - ground.HitPosition.Y) / U.In < MinAltitude )
			velocity = velocity.WithY( MathF.Max( velocity.Y, 80f ) );
		foreach ( var other in All )
		{
			if ( other == this || other.IsDead ) continue;
			var away = (position - other.GlobalPosition) / U.In;
			var distance = away.Length();
			if ( distance < 90f && distance > 0.01f ) velocity += away / distance * (90f - distance) * 4f * dt;
		}
		GlobalPosition = position + stepV;
	}

	void TryThrow( PlayerSurvivor target )
	{
		var basis = GlobalBasis.Orthonormalized();
		var origin = GlobalPosition + (Vector3.Down * BellRadius * 0.3f + (-basis.Z) * BellRadius * 0.8f) * U.In;
		var aim = target.WorldPosition + Vector3.Up * 45f * U.In;
		var distance = (aim - origin).Length() / U.In;
		if ( distance > ThrowRange ) { nextThrow = 0.5f; return; }
		var sight = Trace.Ray( this, origin, aim, Layers.World );
		if ( sight.Hit ) { nextThrow = 0.4f; return; }
		var flight = distance / InkSpeed;
		var lead = target.Controller.Velocity.Flat() / U.In * flight * 0.6f;
		var launch = ((aim - origin) / U.In + lead).SafeNormal() * InkSpeed + Vector3.Up * 0.5f * InkGravity * flight;
		nextThrow = ThrowCooldown * Rng.Float( 0.8f, 1.2f );
		stroke = Vector3.Zero;   // a throw squeezes the bell but does not swim
		PulseCount++;
		InkBall.Spawn( origin, launch, InkGravity, InkColor, InkDamage, this );
		gore.GooBurst( origin, launch.SafeNormal(), InkColor, 4, 120f, 0.8f );
		throws++; lastThrowFrom = origin; lastThrow = launch;
	}

	// ---- Online: a joiner's copy throws the host's ink (only for show: the host's ball does the hurting) ----

	int throws, seenThrows = -1;
	Vector3 lastThrowFrom, lastThrow;

	public override void NetWrite( List<float> s )
	{
		s.Add( throws );
		s.Add( lastThrowFrom.X ); s.Add( lastThrowFrom.Y ); s.Add( lastThrowFrom.Z );
		s.Add( lastThrow.X ); s.Add( lastThrow.Y ); s.Add( lastThrow.Z );
	}

	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 7 ) return;
		var count = (int)s[0];
		if ( seenThrows >= 0 && count > seenThrows )
		{
			var from = new Vector3( s[1], s[2], s[3] );
			var launch = new Vector3( s[4], s[5], s[6] );
			stroke = Vector3.Zero;
			PulseCount++;
			InkBall.Spawn( from, launch, InkGravity, InkColor, 0f, this );
			gore?.GooBurst( from, launch.SafeNormal(), InkColor, 4, 120f, 0.8f );
		}
		seenThrows = count;
	}

	// ---- Getting shot ----

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;   // online: the host takes the hit and sends it
		if ( IsDead ) return;
		var piece = all.FirstOrDefault( p => p.Index == index );
		if ( piece is null || piece.Gone ) piece = bell;
		NoteShot( direction, position, origin );
		var isBell = piece == bell;
		var cut = false;
		float hurt;
		if ( isBell ) hurt = 1f - MathX.Clamp( (health.Current - damage * BellMultiplier) / MathF.Max( 1f, health.MaxHealth ), 0f, 1f );
		else
		{
			piece.Health -= damage;
			cut = piece.Health <= 0f;
			hurt = 1f - MathX.Clamp( piece.Health / MathF.Max( 1f, TentacleHealth ), 0f, 1f );
		}
		if ( cut ) CutLocal( piece.Index, direction, quiet: false );
		else if ( !Lethal( damage * (isBell ? BellMultiplier : TentacleMultiplier) ) ) Hit( piece, position, direction, Rng.Float() < ChipChance, hurt );   // a killing shot: the death burst covers it
		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = damage * (isBell ? BellMultiplier : TentacleMultiplier), Position = position, Origin = origin, Attacker = shooter } );
		var killed = wasAlive && IsDead;
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, isBell, scoreHit );
	}

	IEnumerable<(Tentacle Tentacle, int From)> Below( int index )
	{
		foreach ( var tentacle in tentacles )
		{
			var at = tentacle.Pieces.FindIndex( p => p.Index == index );
			if ( at >= 0 ) yield return (tentacle, at);
		}
	}

	void Hit( Piece piece, Vector3 position, Vector3 direction, bool chip, float hurt )
	{
		piece.Flash = 0f;
		piece.Hurt = MathF.Max( piece.Hurt, hurt );
		if ( !piece.Gone )
		{
			CreatureGore.AddWound( piece.Go, position, direction, BodyColor, GooColor, piece == bell ? BellRadius * 0.3f : piece.Radius * 1.1f );
			CreatureGore.Jiggle( piece.Skin, piece == bell ? 1.2f : 0.8f );
		}
		gore.GooBurst( position, -direction, GooColor, 6, 220f, 0.8f );
		gore.GooSpray( position, direction, 2, GooColor, 180f, 0.4f, 0.9f );
		if ( chip && !piece.Gone ) GibKit.Chips( Gibs, position, -direction, direction, MathF.Max( 0.1f, piece.Radius * 0.5f * U.In ), 1 );
	}

	void CutLocal( int index, Vector3 direction, bool quiet )
	{
		foreach ( var (tentacle, from) in Below( index ).ToList() )
		{
			if ( !quiet && !tentacle.Pieces[from].Gone )
			{
				var cut = tentacle.Pieces[from];
				var above = from > 0 ? tentacle.Pieces[from - 1] : null;
				var joint = above is not null ? above.Position : Anchor( tentacle );
				var outward = (cut.Position - joint).SafeNormal();
				if ( above is not null && !above.Gone ) CreatureGore.AddStump( above.Go, joint, outward, above.Radius * 1.2f, BodyColor, GooColor, 4f, Gibs );
				else if ( above is null && !bell.Gone ) CreatureGore.AddStump( bell.Go, joint, outward, TentacleRadius * 1.3f, BodyColor, GooColor, 4f, Gibs );
			}
			for ( var i = from; i < tentacle.Pieces.Count; i++ )
			{
				var piece = tentacle.Pieces[i];
				if ( piece.Gone ) continue;
				piece.Gone = true;
				if ( quiet ) { piece.Go.QueueFree(); continue; }
				if ( i == from ) Burst( piece, direction, 8, 0 );
				else Detach( piece, direction * Rng.Float( 30f, 90f ) );
			}
		}
	}

	void Burst( Piece piece, Vector3 direction, int drops, int blobs )
	{
		gore.GooBurst( piece.Position, direction, GooColor, drops, 280f, 1.1f );
		gore.GooSpray( piece.Position, direction, 3, GooColor, 220f, 0.5f, 1.2f );
		if ( blobs > 0 ) GibKit.Burst( Gibs, piece.Position, direction, MathF.Max( 0.08f, piece.Radius * 0.8f * U.In ), blobs + 1 );
		piece.Go.QueueFree();
	}

	void Detach( Piece piece, Vector3 push )
	{
		using var perf = Perf.Time( "detach" );
		Shapes.Tint( piece.Renderer, ColourOf( piece ).Lerp( ColourOf( piece ) * 0.45f, piece.Hurt ) with { A = 1f } );
		var holder = new Node3D { Name = "Squilien Piece" };
		GetTree().CurrentScene.AddChild( holder );
		holder.GlobalTransform = piece.Go.GlobalTransform;
		foreach ( var c in piece.Go.GetChildren().OfType<Node3D>().ToList() ) if ( c is not CollisionShape3D ) c.Reparent( holder, true );
		piece.Go.QueueFree();
		Gib.Attach( holder, gore, MathF.Max( 2f, piece.Radius ), 12f, 1.5f, (piece.Velocity * 0.4f + push) * U.In, GooColor );
		CreatureGore.Twitch( holder, Rng.Float( 2f, 4f ), 0.7f );
	}

	// ---- Death ----

	protected override void OnDied()
	{
		timeSinceDeath = 0f;
		RaiseKilled();
		DieLocal( lastShotDirection, lastShotPointBlank );
	}

	void DieLocal( Vector3 direction, bool overkill )
	{
		if ( diedLocally ) return;
		diedLocally = true;
		timeSinceDeath = 0f;
		if ( overkill ) CreatureGore.Overkill( bell.Position, direction, BodyColor, GooColor, 1.2f, Gibs );
		foreach ( var piece in all )
		{
			if ( piece.Gone ) continue;
			piece.Gone = true;
			if ( overkill && piece != bell && Rng.Float() < 0.5f ) { Burst( piece, direction, 4, 0 ); continue; }
			if ( piece == bell )
			{
				gore.GooBurst( piece.Position, direction, InkColor, 14, 260f, 1.6f );
				gore.GooSpray( piece.Position, Vector3.Down, 5, InkColor, 260f, 0.8f, 1.6f );
				Burst( piece, direction, 18, 3 );
			}
			else Detach( piece, (direction + Rng.OnSphere()).SafeNormal() * Rng.Float( 40f, 140f ) );
		}
	}
}

/// <summary> Port of s&box InkBall: a wobbling ball of ink lobbed in an arc; splats on what it hits and inks the player. </summary>
public partial class InkBall : MeshInstance3D
{
	Vector3 velocity;   // s&box units/s
	float gravity;
	Color color;
	float damage;
	Node attacker;
	TimeSince age;
	TimeSince lastDrip;
	const float Radius = 6f;

	public static void Spawn( Vector3 position, Vector3 velocity, float gravity, Color color, float damage, Node attacker )
	{
		Sfx.Play( "ink_throw", position, 0.7f, Rng.Float( 0.9f, 1.1f ) );
		var root = (Engine.GetMainLoop() as SceneTree)?.CurrentScene;
		var ball = new InkBall { Mesh = Shapes.Sphere, MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.2f }, velocity = velocity, gravity = gravity, color = color, damage = damage, attacker = attacker };
		root?.AddChild( ball );
		ball.GlobalPosition = position;
		ball.Scale = Vector3.One * Radius * 2f * U.In;
		ball.age = 0f;
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		if ( DevFlags.FreezeEnemies ) { age = age - dt; return; }
		if ( age > 5f ) { QueueFree(); return; }
		velocity += Vector3.Down * gravity * dt;
		var from = GlobalPosition;
		var to = from + velocity * U.In * dt;
		var tr = Trace.Sphere( this, Radius * U.In, from, to, global::Layers.World | global::Layers.Player );
		if ( tr.Hit ) { Splash( tr ); return; }
		GlobalPosition = to;
		var wobble = 1f + 0.15f * MathF.Sin( age * 30f );
		Scale = new Vector3( 2f - wobble, 1f, wobble ) * Radius * 2f * U.In;
		if ( lastDrip > 0.06f )
		{
			lastDrip = 0f;
			GooDroplet.Spawn( from, (velocity * 0.1f + Rng.InSphere( 30f )) * U.In, color, Rng.Float( 1f, 2f ) );
		}
	}

	void Splash( TraceResult tr )
	{
		var gore = GoreSystem.Get();
		var player = tr.Node as PlayerController;
		gore.GooBurst( tr.HitPosition, tr.Normal + velocity.SafeNormal() * -0.3f, color, 10, 200f, 1.2f );
		if ( player is not null )
		{
			var survivor = player.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" );
			if ( survivor is { IsAlive: true } )
			{
				if ( damage > 0f ) survivor.Health.OnDamage( new DamageInfo { Damage = damage, Attacker = attacker, Position = tr.HitPosition, Origin = tr.HitPosition - velocity.SafeNormal() * 50f * U.In } );
				survivor.Afflictions?.Inked();
			}
		}
		else
		{
			gore.GooSplat( tr.HitPosition, tr.Normal, Rng.Float( 1.2f, 1.8f ), color );
			gore.GooSpray( tr.HitPosition, -tr.Normal, 2, color, 120f, 0.4f, 0.8f );
		}
		QueueFree();
	}
}
