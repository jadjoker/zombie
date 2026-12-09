using Godot;

/// <summary> A creature that takes bullets per body part (s&box ICreature). </summary>
public interface ICreature
{
	bool IsDead { get; }
	void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit );
}

/// <summary>
/// One shootable piece of a creature (s&box CreaturePart): a body on the creature layer, so bullets and melee find it
/// while the player walks through (the player only collides with the world).
/// </summary>
public partial class CreaturePart : StaticBody3D, IShootable
{
	public Node3D Creature;
	public int Index;
	public CollisionShape3D Collider;
	new ICreature Owner => Creature as ICreature;   // hides Node.Owner on purpose (the s&box name)

	/// <summary> Every creature part in the scene. </summary>
	public static readonly List<CreaturePart> All = new();
	public override void _EnterTree() => All.Add( this );
	public override void _ExitTree() => All.Remove( this );

	public Node ShotOwner => Creature;
	public bool IsDead => Creature is null || !IsInstanceValid( Creature ) || (Owner?.IsDead ?? true);

	public static CreaturePart Create( Node3D creature, int index, string name, float radius )
	{
		var part = new CreaturePart { Name = name, Creature = creature, Index = index, CollisionLayer = Layers.Creature, CollisionMask = 0 };
		part.Collider = new CollisionShape3D { Shape = new SphereShape3D { Radius = radius } };
		part.AddChild( part.Collider );
		return part;
	}

	public void ReceiveShot( float damage, Node3D hitPart, Vector3 direction, Vector3 position, Vector3 origin, Node attacker, bool scoreHit )
	{
		if ( Creature is null || !IsInstanceValid( Creature ) ) return;
		if ( attacker is not null && !IsInstanceValid( attacker ) ) attacker = null;   // its player left (online)
		var shooter = (attacker as PlayerController)?.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" ) ?? attacker as PlayerSurvivor;
		Owner?.ReceiveShot( Index, damage, direction, position, origin, shooter, scoreHit );
	}
}

/// <summary>
/// Port of the s&box Bloober: a snake made of spotted blobs that floats and slithers through the air. Its spots sit
/// flat most of the time and puff out into spikes like a pufferfish (taking less damage while puffed). It darts in to
/// bite, then peels away; a few bites in a row poison you with venom.
///
/// Chunking: every body segment has its own health. Shoot one off and it bursts, and the tail behind it drops as
/// loose pieces you can keep shooting, while the rest of the snake keeps coming, shorter. The head is the weak spot:
/// its health is the whole creature's. Sizes and speeds are the s&box ones in inches.
/// </summary>
public partial class Bloober : Creature
{
	public override bool OwnGore => true;   // its own full death burst (MobBurst)
	public override string Voice => "spot_bloober";
	Blinker blinks;
	/// <summary> The eyes' blinker, made when the first eye is built. </summary>
	Blinker Blinks => blinks ??= Blinker.Add( this );

	public int SegmentCount = 9;
	public float HeadRadius = 13f;
	public float TailRadius = 5f;
	public float Stretch = 1.25f;
	public float Spacing = 0.72f;

	public float MoveSpeed = 170f;
	public float TurnRate = 2.6f;
	public float WiggleDegrees = 40f;
	public float WiggleRate = 2.4f;
	public float MinAltitude = 28f;
	public float AimHeight = 50f;

	public float BiteRange = 95f;
	public float BiteReach = 40f;
	public float BiteDamage = 10f;
	public float BiteCooldown = 1.4f;
	public float LungeSpeed = 560f;
	public float LungeTime = 0.3f;
	public float RetreatTime = 0.75f;

	public float SegmentHealth = 28f;
	public float HeadMultiplier = 2.2f;
	public float BodyMultiplier = 0.25f;
	public float ChipChance = 0.4f;

	public Vector2 PuffEvery = new( 7f, 12f );
	public float PuffDuration = 1.8f;
	public float PuffSize = 1.3f;
	public float PuffDamageScale = 0.5f;
	public float PuffWhenHurtChance = 0.2f;

	public float Hue = -1f;
	/// <summary> Tests: the same colour every run (portraits), and a held pose (no swim wave, bank or bite) for dumping the
	/// body to slice a whole-body model against. </summary>
	public static float TestHue = -1f;
	public static bool StillPose;
	/// <summary> One of a six-pack's eels (issue #63): smaller, weaker bite (set before it is built). </summary>
	public bool Small;
	/// <summary> The six-pack ring it is stuck through (and its loop), until the ring is shot off. </summary>
	public SixPack Pack;
	public int Slot;
	public bool Packed => Pack is not null && IsInstanceValid( Pack ) && !Pack.Broken;
	public bool Puffed;
	public bool Biting;
	public int GoneMask;

	public Color BodyColor { get; private set; }
	public Color SpotColor { get; private set; }
	public Color GooColor { get; private set; }
	public override GibRecipe Gibs => GibRecipes.Jelly( BodyColor, SpotColor, GooColor, suckers: false );


	/// <summary> All live Bloobers (s&box Scene.GetAllComponents). </summary>
	public static readonly List<Bloober> All = new();

	/// <summary> Turns the sculpted FBX so its face points along the body (checked against the eyes). </summary>
	public static Basis ModelFix = Basis.Identity;

	sealed class Spot
	{
		public MeshInstance3D Mesh;
		public Vector3 Dir;      // s&box local direction
		public float Phase;
	}

	sealed class Segment
	{
		public int Index;
		public CreaturePart Go;
		public Node3D Skin;
		public MeshInstance3D Renderer;
		public float Radius;
		public float Health;
		public float Hurt;
		public bool Gone;
		public Vector3 Position;
		public Vector3 Velocity;
		public TimeSince Flash = 99f;
		public float ColliderPuff = -1f;
		public Color Shade;
		public readonly List<Spot> Spots = new();
		public MeshInstance3D Mouth;
		// Sea serpent model (Tools/blender/bloober_serpent.py): the hinged jaw, side fins, last heading, bank.
		public Node3D Jaw;
		public readonly List<(Node3D Node, float Side)> SideFins = new();
		public Vector3 LastForward;
		public float Bank;
		public Basis SkinTurn = Basis.Identity;
	}

	enum Mode { Chase, Lunge, Retreat }

	readonly List<Segment> segments = new();
	Mode mode;
	TimeSince modeTime;

	// Online: a joiner's copy lunges and bites when the host's does.
	public override void NetWrite( List<float> s ) { s.Add( (int)mode ); s.Add( (float)modeTime ); s.Add( Biting ? 1f : 0f ); }
	public override void NetRead( ReadOnlySpan<float> s )
	{
		if ( s.Length < 3 ) return;
		var next = (Mode)(int)s[0];
		var changed = next != mode;
		mode = next;
		NetTimer( ref modeTime, s[1], changed );
		Biting = s[2] > 0.5f;
	}
	TimeSince timeSinceBite = 999f;
	/// <summary> A freed six-pack eel: time left racing to its spot round the player, and that spot's angle. </summary>
	float surroundLeft, surroundAngle;
	TimeSince timeSincePuff = 999f;
	TimeUntil nextPuff;
	Vector3 heading;
	Vector3 lungeDirection;
	bool bitThisLunge;
	float puff;
	float mouthOpen;
	float wigglePhase;
	TimeSince bleedTimer;


	/// <summary> Spawns a Bloober with this much health, facing a direction. </summary>
	public static Bloober Spawn( Node parent, Vector3 position, float maxHealth, Vector3? facing = null )
	{
		var b = new Bloober { Name = "Bloober" };
		Place( b, parent, position, maxHealth );
		if ( facing is { } f && f.Flat() != Vector3.Zero ) b.GlobalBasis = Shapes.LookAt( f.Flat() );
		return b;
	}

	protected override void Setup()
	{
		BeginSetup( 160f );
		if ( Hue < 0f ) Hue = TestHue >= 0f ? TestHue : Rng.Float();
		if ( Small ) MakeSmall();
		var hue = Hue;
		// Bright enough to pick out at a distance (it was near black: a dark smudge in the murk, hard to find).
		BodyColor = Shapes.Hsv( hue, 0.62f, 0.8f );
		SpotColor = Shapes.Glow( hue + 0.45f, 2.2f );
		GooColor = Shapes.Hsv( hue + 0.18f, 0.95f, 1f );

		heading = -GlobalBasis.Z;
		wigglePhase = hue * 20f;
		nextPuff = Rng.Float( PuffEvery.X, PuffEvery.Y );
		BuildBody( hue );
		// Built after this frame's update: pose it now, or its parts draw at full mesh size for a frame.
		_Process( 0.0 );
	}

	protected override void Track( bool add ) { if ( add ) All.Add( this ); else All.Remove( this ); }

	protected override void Cleanup()
	{
		foreach ( var segment in segments )
			if ( !segment.Gone && IsInstanceValid( segment.Go ) ) segment.Go.QueueFree();
	}

	static readonly Dictionary<string, PackedScene> models = new();

	/// <summary> True when the Blender sea serpent parts are present (they replace the old sculpts). Asked once: it was asked of the resource loader several times per segment per frame, the eels' main cost. </summary>
	static bool Serpent => serpent ??= ResourceLoader.Exists( "res://assets/models/creatures/bloober/serpent_head.glb" );
	static bool? serpent;

	static Node3D LoadSerpent( string name )
	{
		var key = "serpent_" + name;
		if ( !models.TryGetValue( key, out var scene ) )
			models[key] = scene = ResourceLoader.Exists( $"res://assets/models/creatures/bloober/{key}.glb" ) ? GD.Load<PackedScene>( $"res://assets/models/creatures/bloober/{key}.glb" ) : null;
		return scene?.Instantiate<Node3D>();
	}

	static Node3D LoadModel( string name )
	{
		if ( !models.TryGetValue( name, out var scene ) )
			models[name] = scene = ResourceLoader.Exists( $"res://assets/models/creatures/bloober/{name}.fbx" ) ? GD.Load<PackedScene>( $"res://assets/models/creatures/bloober/{name}.fbx" ) : null;
		return scene?.Instantiate<Node3D>();
	}

	void BuildBody( float hue )
	{
		var random = new Random( (int)(hue * 100000f) );
		float Range( float a, float b ) => a + (float)random.NextDouble() * (b - a);

		var count = Math.Clamp( SegmentCount, 2, 30 );
		var position = GlobalPosition;
		var back = GlobalBasis.Z;   // s&box -Forward
		var root = GetTree().CurrentScene;

		for ( var i = 0; i < count; i++ )
		{
			var t = i / (float)(count - 1);
			var radius = i == 0 ? HeadRadius : MathX.LerpUnclamped( HeadRadius * 0.95f, TailRadius, MathF.Pow( t, 0.8f ) ) * Range( 0.85f, 1.15f );
			if ( i > 0 ) position += back * (segments[i - 1].Radius + radius) * Spacing * U.In;

			var go = CreaturePart.Create( this, i, i == 0 ? "Bloober Head" : $"Bloober Segment {i}", radius * 1.1f * U.In );
			root.AddChild( go );
			go.GlobalTransform = new Transform3D( GlobalBasis.Orthonormalized(), position );

			// The sculpted skin, sized like the unit sphere it replaces.
			var skin = new Node3D { Name = "Skin" };
			go.AddChild( skin );
			// Bright and saturated from head to tail (it was 36% dark: a black eel in the murk), shading a little toward the tail.
			var shade = Shapes.Hsv( hue + t * 0.08f, 0.78f - t * 0.08f, 0.82f - t * 0.12f );
			MeshInstance3D renderer;
			Node3D jaw = null;
			var serpentModel = Serpent ? LoadSerpent( i == 0 ? "head" : i == count - 1 ? "tail" : $"segment{i % 2}" ) : null;
			var model = serpentModel is null ? LoadModel( i == 0 ? "head" : $"segment{i % 2}" ) : null;
			if ( serpentModel is not null )
			{
				// Unit sized (radius 0.5, facing -Z) like the sphere it replaces; the skin scale does the rest.
				skin.AddChild( serpentModel );
				var meshes = serpentModel.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().ToList();
				renderer = meshes.First( m => m.Name.ToString() is "Head" or "Tail" || m.Name.ToString().StartsWith( "Segment" ) );
				renderer.MaterialOverride = Shapes.Sheen( Shapes.Material( shade, "eelskin" ) );
				var finMaterial = FinMaterial( shade.Lightened( 0.35f ).Lerp( SpotColor, 0.3f ) );
				foreach ( var m in meshes )
				{
					var n = m.Name.ToString();
					if ( n == "Jaw" ) { m.MaterialOverride = renderer.MaterialOverride; jaw = m; }
					else if ( n.StartsWith( "Dorsal" ) || n.StartsWith( "Crest" ) || n.StartsWith( "Frill" ) || n.StartsWith( "TailFan" ) ) m.MaterialOverride = finMaterial;
				}
			}
			else if ( model is not null )
			{
				model.Basis = ModelFix * Basis.FromScale( Vector3.One * (1f / 0.64f) );
				skin.AddChild( model );
				renderer = model.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().First();
				renderer.MaterialOverride = Shapes.Sheen( Shapes.Material( shade, "eelskin" ) );
			}
			else
			{
				renderer = Shapes.Part( skin, "Sphere", Vector3.Zero, Vector3.One, shade, skin: "eelskin" );
			}

			var segment = new Segment { Index = i, Go = go, Skin = skin, Renderer = renderer, Radius = radius, Health = SegmentHealth, Position = position, Shade = shade, Jaw = jaw, LastForward = -GlobalBasis.Z };
			if ( serpentModel is not null && i == 1 ) AddSideFins( segment, shade.Lightened( 0.35f ).Lerp( SpotColor, 0.3f ) );
			ApplySlices( segment );

			var serpentBody = serpentModel is not null;
			var spots = serpentBody ? (i == 0 ? 0 : random.Next( 2, 5 )) : i == 0 ? 3 : random.Next( 3, 6 );
			for ( var s = 0; s < spots; s++ )
			{
				Vector3 dir;
				// The serpent wears its spots in a band along each flank (the old round body had them anywhere).
				if ( serpentBody ) dir = new Vector3( Range( -0.7f, 0.7f ), (s % 2 == 0 ? 1f : -1f) * Range( 0.75f, 1f ), Range( -0.15f, 0.45f ) );
				else
				{
					do dir = new Vector3( Range( -1f, 1f ), Range( -1f, 1f ), Range( -1f, 1f ) );
					while ( dir.LengthSquared() < 0.05f || (i == 0 && dir.Normalized().X > 0.2f) );
				}
				var spot = Shapes.Part( go, "Spot", Vector3.Zero, Vector3.One, SpotColor, glow: true, shadow: false );
				segment.Spots.Add( new Spot { Mesh = spot, Dir = dir.Normalized(), Phase = Range( 0f, 6.28f ) } );
			}

			if ( i == 0 ) BuildFace( segment );
			if ( i == count - 1 ) BuildTail( segment );
			segments.Add( segment );
		}
	}

	static StandardMaterial3D FinMaterial( Color color ) => new()
	{
		AlbedoColor = color with { A = 0.88f }, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.35f,
		CullMode = BaseMaterial3D.CullModeEnum.Disabled, RimEnabled = true, Rim = 0.6f,
	};

	/// <summary> A pair of side fins behind the head (they paddle as it swims). </summary>
	void AddSideFins( Segment segment, Color color )
	{
		var r = segment.Radius;
		var material = FinMaterial( color );
		foreach ( var side in new[] { 1f, -1f } )
		{
			if ( LoadSerpent( "fin" ) is not { } fin ) return;
			var pivot = new Node3D { Name = side > 0f ? "Side Fin L" : "Side Fin R" };   // own names: slices find them by path
			segment.Go.AddChild( pivot );
			pivot.Position = U.Sbox( r * 0.15f, side * r * 0.62f, -r * 0.2f );
			pivot.AddChild( fin );
			// The model spreads to its left (+Y in s&box); the right fin is the mirror image.
			fin.Scale = new Vector3( side, 1f, 1f ) * (r * 1.7f * U.In);
			foreach ( var m in fin.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() ) m.MaterialOverride = material;
			segment.SideFins.Add( (pivot, side) );
		}
	}

	void BuildTail( Segment tail )
	{
		if ( Serpent ) return;   // the serpent tail model has its own fan
		var r = tail.Radius;
		foreach ( var side in new[] { -1f, 1f } )
		{
			var fin = Shapes.Part( tail.Go, "Fin", new Vector3( -r * 1.5f, side * r * 0.5f, r * 0.2f ), Vector3.One, SpotColor.Lerp( BodyColor, 0.4f ) );
			fin.Basis = new Angles( -10f, side * 30f, 0f ).ToBasis() * Basis.FromScale( Shapes.Ellipsoid( 1.3f * r, 0.35f * r, 0.7f * r ) );
		}
	}

	void BuildFace( Segment head )
	{
		var r = head.Radius;
		if ( head.Jaw is not null )
		{
			// Whole-body model: its eyes are lenses cut to its own sockets, riding the head's skin (so they stay in the
			// sockets as it swims), each with a glowing slit; they blink with the rest.
			if ( SliceLens( head ) ) return;
			// Serpent head: the model has the jaw and teeth; just the glowing eyes in its sockets.
			foreach ( var side in new[] { -1f, 1f } )
			{
				var eyeAt = new Vector3( r * 0.98f, side * r * 0.37f, r * 0.3f );   // in the model's sockets
				var ball = Shapes.Part( head.Go, "Eye", eyeAt, Shapes.Ellipsoid( r * 0.17f ), new Color( 0.04f, 0.02f, 0.03f ) );
				EyeBalls.Add( ball );
				var k = r * 0.12f;
				var glow = Shapes.Part( head.Go, "Pupil", eyeAt + new Vector3( r * 0.12f, side * r * 0.05f, 0f ), Shapes.Ellipsoid( 0.3f * k, 1f * k, 0.75f * k ), SpotColor, glow: true );
				var k2 = r * 0.11f;
				var slit = Shapes.Part( head.Go, "Slit", eyeAt + new Vector3( r * 0.15f, side * r * 0.055f, 0f ), Shapes.Ellipsoid( 0.2f * k2, 0.18f * k2, 0.85f * k2 ), Colors.Black );
				Blinks.Eye( ball, glow, slit );
			}
			return;
		}
		foreach ( var side in new[] { -1f, 1f } )
		{
			var eyeAt = new Vector3( r * 0.75f * Stretch, side * r * 0.45f, r * 0.5f );
			var ball = Shapes.Part( head.Go, "Eye", eyeAt, Shapes.Ellipsoid( r * 0.22f ), new Color( 0.04f, 0.02f, 0.03f ) );
			var k = r * 0.14f;
			var glow = Shapes.Part( head.Go, "Pupil", eyeAt + new Vector3( r * 0.17f, side * r * 0.02f, 0f ), Shapes.Ellipsoid( 0.3f * k, 1f * k, 0.75f * k ), SpotColor, glow: true );
			var k2 = r * 0.13f;
			var slit = Shapes.Part( head.Go, "Slit", eyeAt + new Vector3( r * 0.21f, side * r * 0.02f, 0f ), Shapes.Ellipsoid( 0.2f * k2, 0.18f * k2, 0.85f * k2 ), Colors.Black );
			Blinks.Eye( ball, glow, slit );
		}
		head.Mouth = Shapes.Part( head.Go, "Mouth", Vector3.Zero, Vector3.One, new Color( 0.05f, 0f, 0.015f ) );

		var tooth = new Color( 0.92f, 0.88f, 0.76f );
		for ( var i = 0; i < 6; i++ )
		{
			var y = (i - 2.5f) / 2.5f * r * 0.42f;
			Fang( head, new Vector3( r * Stretch * 0.86f, y, -r * 0.02f ), new Angles( 0, 0, 0 ), r * (i is 0 or 5 ? 0.3f : 0.2f), tooth );
		}
		for ( var i = 0; i < 4; i++ )
		{
			var y = (i - 1.5f) / 1.5f * r * 0.32f;
			Fang( head, new Vector3( r * Stretch * 0.82f, y, -r * 0.3f ), new Angles( 180, 0, 0 ), r * 0.17f, tooth );
		}
	}

	void Fang( Segment head, Vector3 at, Angles angles, float length, Color color )
	{
		var dir = angles.ToBasis() * Vector3.Down;
		Shapes.AddSpindle( head.Go, "Fang", at, dir, Vector3.Back, length * 0.24f, length * 1.25f, 0f, 0.3f, color );
	}

	// ---- Every frame ----

	public override void _Process( double delta )
	{
		using var perfAll = Perf.Time( "Bloober total" );
		if ( health is null ) return;
		if ( IsDead )
		{
			if ( timeSinceDeath > 1f ) QueueFree();
			return;
		}
		if ( !Frozen ) { using var perfThink = Perf.Time( "Bloober think" ); Think( (float)delta ); }
		// Every 8th frame, brain on or off (a stunned one too): one in the sand or under the map goes back on top.
		if ( !Grabbed && !Puppet && (Engine.GetProcessFrames() + (ulong)GetInstanceId()) % 8 == 0 )
		{
			var at = GlobalPosition;
			var floor = Trace.Ray( this, at, at + Vector3.Down * 10f, Layers.World );
			if ( !floor.Hit || floor.StartedSolid ) GlobalPosition = OutOfFloor( at, LandLift );
		}
		if ( diedLocally ) return;

		var whole = 0;
		while ( whole < segments.Count && !segments[whole].Gone ) whole++;   // a cut drops everything behind it
		if ( whole > 0 ) CreatureGore.BleedTrail( segments[Rng.Int( 0, whole - 1 )].Position, GooColor, health.Fraction, ref bleedTimer );

		puff = MathX.Approach( puff, Puffed ? 1f : 0f, (float)delta * (Puffed ? 6f : 2.5f) );
		mouthOpen = MathX.Approach( mouthOpen, Biting ? 1f : 0f, (float)delta * (Biting ? 14f : 5f) );
		// Far from every player the body is posed every other frame (the eels were the dearest mob on the host, 0.18 ms each).
		bodyWait += (float)delta;
		if ( (Engine.GetProcessFrames() + (ulong)GetInstanceId()) % 2 == 0 && segments.Count > 0 && segments[0].Flash > 0.2f && FarFromPlayers() ) return;
		UpdateBody( bodyWait );
		bodyWait = 0f;
		Poses++;
	}

	/// <summary> Beyond this from every player its body is posed every other frame. </summary>
	public const float FarAway = 30f;
	float bodyWait;
	/// <summary> Tests: times its body was posed (the far ones skip frames). </summary>
	public int Poses;

	bool FarFromPlayers()
	{
		var at = GlobalPosition;
		foreach ( var p in PlayerSurvivor.All )
			if ( p.IsAlive && p.Controller is { } c && c.GlobalPosition.DistanceSquaredTo( at ) < FarAway * FarAway ) return false;
		return true;
	}

	void UpdateBody( float dt )
	{
		dt = MathF.Max( dt, 0.0001f );
		var puffScale = MathX.Lerp( 1f, PuffSize, Ease( puff ) );
		for ( var i = 0; i < segments.Count; i++ )
		{
			var segment = segments[i];
			if ( segment.Gone ) break;
			Vector3 position;
			Basis rotation;
			if ( i == 0 )
			{
				position = GlobalPosition;
				rotation = GlobalBasis.Orthonormalized();
			}
			else
			{
				var previous = segments[i - 1];
				var offset = segment.Position - previous.Position;
				if ( offset.LengthSquared() < 1e-8f ) offset = previous.Go.GlobalBasis.Z;
				var gap = (previous.Radius + segment.Radius) * Spacing * puffScale * U.In;
				position = previous.Position + offset.Normalized() * gap;
				// Never under the floor: a trailing segment dragged down a slope or over a crest rides up over it.
				var floor = global::Sculpt.GroundAt( position ) + segment.Radius * puffScale * 0.8f * U.In;
				if ( position.Y < floor ) position.Y = floor;
				rotation = Shapes.LookAt( previous.Position - position );
			}
			segment.Velocity = (position - segment.Position) / dt;
			segment.Position = position;
			segment.Go.GlobalTransform = new Transform3D( rotation, position );
			PoseSegment( segment, puffScale );
		}
	}

	void PoseSegment( Segment segment, float puffScale )
	{
		var r = segment.Radius * puffScale * (1f - 0.2f * segment.Hurt);
		var scale = Shapes.Ellipsoid( Stretch * r, r, r );
		if ( Serpent ) Swim( segment, scale );
		else segment.Skin.Scale = scale;

		var baseColor = segment.Shade.Lerp( segment.Shade * 0.45f, segment.Hurt );
		var flash = MathX.Clamp( 1f - segment.Flash / 0.1f, 0f, 1f );
		Shapes.Tint( segment.Renderer, (baseColor with { A = 1f }).Lerp( Colors.White * 3f, flash ) );

		var p = Ease( puff );
		var time = (float)Clock.Now;
		foreach ( var spot in segment.Spots )
		{
			if ( !IsInstanceValid( spot.Mesh ) ) continue;
			var breathe = 0.85f + 0.15f * MathF.Sin( time * 3f + spot.Phase );
			// Serpent sections are slimmer (0.8 x 0.76 of the radius across) and longer than the old spheres.
			var shape = Serpent ? new Vector3( Stretch * 1.15f, 0.8f, 0.76f ) : new Vector3( Stretch, 1f, 1f );
			var surface = new Vector3( spot.Dir.X * shape.X, spot.Dir.Y * shape.Y, spot.Dir.Z * shape.Z ) * r * MathX.Lerp( 0.97f, 1.12f, p );
			var thickness = MathX.Lerp( 0.1f, 0.85f, p ) * segment.Radius;
			var width = MathX.Lerp( (Serpent ? 0.22f : 0.32f) * breathe, 0.13f, p ) * segment.Radius;
			var local = new Transform3D( Shapes.LookAt( U.Sbox( spot.Dir ) ) * Basis.FromScale( new Vector3( width, width, thickness ) * 2f * U.In ), U.Sbox( surface ) );
			// Ride the swim wave and bank with the skin.
			spot.Mesh.Transform = Serpent ? new Transform3D( segment.SkinTurn, segment.Skin.Position ) * local : local;
		}

		if ( segment.Mouth is not null )
		{
			var open = Ease( mouthOpen );
			segment.Mouth.Position = U.Sbox( r * Stretch * 0.86f, 0f, -r * 0.2f );
			segment.Mouth.Scale = Shapes.Ellipsoid( 0.2f * r, 0.5f * r, MathX.Lerp( 0.07f, 0.45f, open ) * r );
		}

		if ( MathF.Abs( puffScale - segment.ColliderPuff ) > 0.05f && segment.Go.Collider?.Shape is SphereShape3D sphere )
		{
			segment.ColliderPuff = puffScale;
			sphere.Radius = segment.Radius * puffScale * 1.1f * U.In;
		}
	}

	/// <summary>
	/// Serpent motion on top of the follow-the-leader chain: a wave rolling down the body (bigger toward the tail,
	/// faster when swimming fast), banking into turns, the side fins paddling and the jaw breathing or biting.
	/// It only moves the skins, so hit spheres and gore stay put.
	/// </summary>
	void Swim( Segment segment, Vector3 scale )
	{
		var dt = MathF.Max( (float)GetProcessDeltaTime(), 0.0001f );
		var time = (float)Clock.Now;
		var last = Math.Max( 1, segments.Count - 1 );
		var t = segment.Index / (float)last;
		var speed = segment.Velocity.Length() / U.In;
		var rate = WiggleRate * (1.4f + MathX.Clamp( speed / 300f, 0f, 1.6f ));
		var phase = time * rate - segment.Index * 0.85f;
		var amplitude = segment.Radius * (0.05f + 0.22f * t * t) * (mode == Mode.Lunge ? 0.4f : 1f);
		var sway = StillPose ? 0f : MathF.Sin( phase ) * amplitude;
		var yaw = StillPose ? 0f : MathF.Cos( phase ) * (0.08f + 0.3f * t) * (segment.Index == last ? 1.6f : 1f);

		// Bank into turns: how fast this section's heading swings sideways.
		var forward = -segment.Go.GlobalBasis.Z;
		var turn = segment.LastForward.Cross( forward ).Dot( segment.Go.GlobalBasis.Y ) / dt;
		segment.LastForward = forward;
		segment.Bank = StillPose ? 0f : MathX.Lerp( segment.Bank, MathX.Clamp( -turn * 0.35f, -0.6f, 0.6f ), 1f - MathF.Exp( -4f * dt ) );

		var basis = new Basis( Vector3.Back, segment.Bank ) * new Basis( Vector3.Up, yaw );
		segment.SkinTurn = basis;
		segment.Skin.Transform = new Transform3D( basis * Basis.FromScale( scale ), U.Sbox( 0f, sway, 0f ) );

		if ( segment.Jaw is not null )
		{
			var breathe = 0.05f + 0.04f * MathF.Sin( time * 1.7f );
			var open = StillPose ? 0.05f : breathe + Ease( mouthOpen ) * 0.75f + (mode == Mode.Lunge ? 0.25f : 0f);
			segment.Jaw.Rotation = new Vector3( -MathX.Clamp( open, 0f, 0.85f ), 0f, 0f );
		}
		foreach ( var (fin, side) in segment.SideFins )
		{
			var paddle = MathF.Sin( time * rate * 1.6f ) * 0.45f + (Puffed ? 0.6f : 0f);
			fin.Rotation = new Vector3( 0f, side * (0.35f + 0.25f * MathF.Sin( time * rate * 1.6f + 1f )), side * paddle );
		}
	}

	static float Ease( float t ) => t * t * (3f - 2f * t);

	// ---- Whole-body model (Tools: whole.py slices one AI-made eel into this body's own meshes) ----

	/// <summary> Which whole-body model: `--aiparts` names one, else the default set ("" = the Blender serpent). </summary>
	public static readonly string Parts = JunkCrab.AiParts != "" ? JunkCrab.AiParts : "b2";
	static string PartsDir => $"res://assets/models/creatures/bloober_ai/{Parts}/";
	/// <summary> Tests: the head's eye balls (whole-body dumps place the new eyes against them). </summary>
	public readonly List<MeshInstance3D> EyeBalls = new();

	/// <summary> A mesh's slice name: its segment and its path under the segment (e.g. s0_Head, s0_Jaw, s1_Side Fin_Fin). </summary>
	static string SliceKey( int index, Node3D go, MeshInstance3D mesh ) => $"s{index}_" + go.GetPathTo( mesh ).ToString().Replace( "/", "_" ).Replace( " ", "-" );   // file names, no spaces

	/// <summary> Tools: every mesh a whole-body model replaces, by slice name (the procedural spots and eyes are not). </summary>
	public IEnumerable<(string Key, MeshInstance3D Mesh)> SliceMeshes()
	{
		for ( var i = 0; i < segments.Count; i++ )
			foreach ( var mi in Sliceable( segments[i].Go ) )
				yield return (SliceKey( i, segments[i].Go, mi ), mi);
	}

	static IEnumerable<MeshInstance3D> Sliceable( Node3D go ) => go.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>()
		.Where( m => !m.Name.ToString().StartsWith( "@" ) && m.Name.ToString() is not ("Spot" or "Eye" or "Pupil" or "Slit" or "Mouth" or "Fang" or "Lens" or "LensSlit") );   // the model's own meshes; spots and eyes are made in code

	static Mesh SliceMesh( string file )
	{
		var path = PartsDir + file + ".glb";
		if ( !ResourceLoader.Exists( path ) ) return null;
		if ( !models.TryGetValue( path, out var scene ) ) models[path] = scene = GD.Load<PackedScene>( path );
		var root = scene?.Instantiate<Node3D>();
		var mesh = root?.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>().FirstOrDefault()?.Mesh;
		root?.Free();
		return mesh;
	}

	/// <summary> Each of this segment's meshes takes its slice of the whole-body model (in that mesh's own space, so it
	/// drops in: the jaw still hinges, the fins keep their see-through skin, gore takes the same pieces). </summary>
	void ApplySlices( Segment segment )
	{
		if ( Parts == "" ) return;
		foreach ( var mi in Sliceable( segment.Go ).ToList() )
			if ( SliceMesh( SliceKey( segment.Index, segment.Go, mi ) ) is { } mesh )
			{
				// The slice has no material of its own: keep this mesh's (teeth, mouth) unless the code already set one.
				var material = mi.MaterialOverride is null ? mi.GetActiveMaterial( 0 ) : null;
				mi.Mesh = mesh;
				if ( material is not null ) mi.SetSurfaceOverrideMaterial( 0, material );
			}
		if ( SliceMesh( "eye_0" ) is null ) return;
		// The whole-body model's fins read small on its thicker, spikier body (user's ask: bigger, more noticeable fins).
		// The see-through sails and crest stand on top of its ridge, taller; the tail fan and side fins grow too.
		var up = segment.Go.GlobalBasis.Y.Normalized();
		foreach ( var mi in Sliceable( segment.Go ) )
		{
			var n = mi.Name.ToString();
			if ( n is "Dorsal" ) Grow( mi, up, FinGrow, upOnly: true );
			else if ( n is "Crest" || n.StartsWith( "Frill" ) ) Grow( mi, up, FinGrow * 0.85f, upOnly: true );
			else if ( n.StartsWith( "TailFan" ) ) Grow( mi, up, TailFanGrow, upOnly: false, toward: segment.Renderer.GlobalPosition );
			else continue;
			Glow( mi, segment.Shade.H );
		}
		foreach ( var (pivot, _) in segment.SideFins )
		{
			pivot.Scale = Vector3.One * SideFinGrow;
			foreach ( var m in pivot.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() ) Glow( m, segment.Shade.H );
		}
	}

	/// <summary> A fin lit from within a little, so it reads against the dark water from either side (unlit, its back
	/// face went near black). </summary>
	static void Glow( MeshInstance3D mi, float hue )
	{
		if ( mi.MaterialOverride is not StandardMaterial3D fin ) return;
		var bright = (StandardMaterial3D)fin.Duplicate();
		// The body's own hue, lighter and a touch toward cyan (the old pink-mixed fin colour went blue once saturated).
		var c = Color.FromHsv( hue + 0.04f, 0.6f, 0.95f );
		bright.AlbedoColor = c with { A = 0.9f };
		bright.EmissionEnabled = true;
		bright.Emission = c;
		bright.EmissionEnergyMultiplier = 0.3f;
		mi.MaterialOverride = bright;
	}

	const float FinGrow = 1.7f, TailFanGrow = 1.45f, SideFinGrow = 1.6f;

	/// <summary> Make a fin mesh bigger in place: taller along up from its lowest point (upOnly), or all over from its
	/// point nearest `toward` (the body it hangs off), so it stays rooted where it was. </summary>
	static void Grow( MeshInstance3D mi, Vector3 up, float k, bool upOnly, Vector3 toward = default )
	{
		if ( mi.Mesh is null || mi.GetParent() is not Node3D parent ) return;
		var toParent = parent.GlobalTransform.AffineInverse();
		var box = mi.Mesh.GetAabb();
		var corners = Enumerable.Range( 0, 8 ).Select( c => mi.Transform * box.GetEndpoint( c ) ).ToArray();   // parent space
		if ( upOnly )
		{
			var u = (toParent.Basis * up).Normalized();
			var p0 = corners.MinBy( c => c.Dot( u ) );
			// x' = x + (k - 1) ((x - p0) . u) u
			var b = new Basis( Vector3.Right + (k - 1f) * u.X * u, Vector3.Up + (k - 1f) * u.Y * u, Vector3.Back + (k - 1f) * u.Z * u );
			mi.Transform = new Transform3D( b, -(k - 1f) * p0.Dot( u ) * u ) * mi.Transform;
		}
		else
		{
			var at = toParent * toward;
			var p0 = corners.MinBy( c => c.DistanceSquaredTo( at ) );
			mi.Transform = new Transform3D( Basis.FromScale( Vector3.One * k ), p0 * (1f - k) ) * mi.Transform;
		}
	}

	/// <summary> The whole-body model's eyes: eye_0/eye_1 lenses and slit_0/slit_1 pupils in the head mesh's space. </summary>
	bool SliceLens( Segment head )
	{
		if ( Parts == "" ) return false;
		var lenses = new[] { SliceMesh( "eye_0" ), SliceMesh( "eye_1" ) };
		if ( lenses.Any( l => l is null ) ) return false;
		for ( var e = 0; e < 2; e++ )
		{
			var lens = new MeshInstance3D { Name = "Lens", Mesh = lenses[e], MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color( 0.02f, 0.015f, 0.03f ), Roughness = 0.1f, Metallic = 0.3f } };
			head.Renderer.AddChild( lens );
			MeshInstance3D slit = null;
			if ( SliceMesh( $"slit_{e}" ) is { } sm )
			{
				slit = new MeshInstance3D { Name = "LensSlit", Mesh = sm, MaterialOverride = new StandardMaterial3D { AlbedoColor = SpotColor, EmissionEnabled = true, Emission = SpotColor, EmissionEnergyMultiplier = 2.2f } };
				head.Renderer.AddChild( slit );
			}
			Blinks.Eye( lens, slit );
		}
		return true;
	}

	// ---- Brain ----

	void Think( float dt )
	{
		if ( Packed ) { Pack.Hold( this, dt ); return; }
		if ( nextPuff <= 0f && !Puffed ) StartPuff();
		if ( Puffed && timeSincePuff > PuffDuration ) Puffed = false;

		var target = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		var aim = target is null ? GlobalPosition + heading * 200f * U.In : Seen( target ) + Vector3.Up * AimHeight * U.In;
		var toAim = aim - GlobalPosition;
		var lost = segments.Count( s => s.Gone );
		var speed = MoveSpeed * (1f + 0.05f * lost) * (Puffed ? 0.7f : 1f) * U.In * HuntBoost( target );
		var now = (float)Clock.Now;

		switch ( mode )
		{
			case Mode.Chase:
			{
				// Steer round its flank while further off (Flank); the bite still goes by the player itself. A freed six-pack
				// eel first races to its own spot round the player.
				var spot = SurroundSpot( target, dt );
				var desired = spot is { } s ? (s - GlobalPosition).SafeNormal()
					: target is null ? toAim.SafeNormal() : (Approach( target ) + Vector3.Up * AimHeight * U.In - GlobalPosition).SafeNormal();
				if ( spot is not null ) speed *= SurroundBoost;
				var wiggle = MathF.Sin( now * WiggleRate + wigglePhase );
				var bob = MathF.Sin( now * WiggleRate * 0.5f + wigglePhase * 1.7f );
				var sway = spot is null ? 1f : 0.25f;   // racing to its spot: straight there
				desired = desired.Rotated( Vector3.Up, MathX.Rad( wiggle * WiggleDegrees * sway ) );
				desired = (desired + Vector3.Up * bob * 0.25f * sway).SafeNormal();
				heading = heading.Lerp( desired, MathX.Clamp( TurnRate * (spot is null ? 1f : 3f) * dt, 0f, 1f ) ).SafeNormal();
				Move( heading * speed, dt );
				if ( spot is null && target is not null && toAim.Length() < BiteRange * U.In && timeSinceBite > BiteCooldown )
				{
					mode = Mode.Lunge;
					modeTime = 0f;
					lungeDirection = toAim.SafeNormal();
					bitThisLunge = false;
					Biting = true;
				}
				break;
			}
			case Mode.Lunge:
			{
				heading = lungeDirection;
				Move( lungeDirection * LungeSpeed * U.In, dt );
				if ( !bitThisLunge && target is not null && (aim - GlobalPosition).Length() < (BiteReach + HeadRadius) * U.In )
				{
					bitThisLunge = true;
					Bite( target );
				}
				if ( modeTime > LungeTime )
				{
					mode = Mode.Retreat;
					modeTime = 0f;
					Biting = false;
					timeSinceBite = 0f;
					var side = Rng.Float() < 0.5f ? -1f : 1f;
					heading = (lungeDirection.Flat().SafeNormal().Rotated( Vector3.Up, MathX.Rad( side * Rng.Float( 100f, 150f ) ) ) + Vector3.Up * 0.35f).SafeNormal();
				}
				break;
			}
			case Mode.Retreat:
			{
				Move( heading * speed * 1.15f, dt );
				if ( modeTime > RetreatTime ) { mode = Mode.Chase; modeTime = 0f; }
				break;
			}
		}

		if ( heading != Vector3.Zero )
		{
			var from = GlobalBasis.Orthonormalized().GetRotationQuaternion();
			var to = Shapes.LookAt( heading ).GetRotationQuaternion();
			GlobalBasis = new Basis( from.SafeSlerp( to, MathX.Clamp( dt * 10f, 0f, 1f ) ) );
		}
	}

	public override float LandLift => (MinAltitude * 0.6f + HeadRadius) * U.In;

	void Move( Vector3 velocity, float dt )
	{
		var position = GlobalPosition;
		var direction = velocity.SafeNormal();

		var look = Trace.Sphere( this, HeadRadius * 0.8f * U.In, position, position + direction * 70f * U.In, Layers.World );
		if ( look.Hit && !look.StartedSolid )
		{
			var slide = (direction - look.Normal * direction.Dot( look.Normal ) + look.Normal * 0.6f + Vector3.Up * 0.4f).SafeNormal();
			heading = heading.Lerp( slide, MathX.Clamp( dt * 8f, 0f, 1f ) ).SafeNormal();
			velocity = slide * velocity.Length();
		}

		var ground = Trace.Ray( this, position, position + Vector3.Down * 400f * U.In, Layers.World );
		if ( ground.Hit && position.Y - ground.HitPosition.Y < (MinAltitude + HeadRadius) * U.In )
			velocity = velocity.WithY( MathF.Max( velocity.Y, 120f * U.In ) );

		foreach ( var other in All )
		{
			if ( other == this || other.IsDead ) continue;
			var away = position - other.GlobalPosition;
			var distance = away.Length() / U.In;
			var room = Small && other.Small ? 22f : 50f;
			if ( distance < room && distance > 0.01f )
				velocity += away.Normalized() * (room - distance) * 6f * U.In;
		}
		GlobalPosition = position + velocity * dt;
	}

	void Bite( PlayerSurvivor target )
	{
		Sfx.Play( "creature_attack", GlobalPosition, 0.8f, Rng.Float( 0.95f, 1.15f ) );
		target.Health?.OnDamage( new DamageInfo { Damage = BiteDamage, Attacker = this, Position = target.WorldPosition + Vector3.Up * AimHeight * U.In, Origin = GlobalPosition } );
		target.Afflictions?.Bitten();
	}

	void StartPuff()
	{
		Puffed = true;
		timeSincePuff = 0f;
		nextPuff = PuffDuration + Rng.Float( PuffEvery.X, PuffEvery.Y );
	}

	// ---- Getting shot ----

	public override void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( NetCreatures.Intercept( this, index, ref damage, direction, position, origin, shooter, scoreHit ) ) return;   // online: the host takes the hit and sends it
		if ( IsDead || segments.Count == 0 ) return;
		// Still in the six-pack's plastic: the first blow only snaps it (playtest).
		if ( Packed || Pack is { } p && IsInstanceValid( p ) && p.Guarding ) { if ( !Packed ) return; NoteShot( direction, position, origin ); Pack.FirstHit( direction, position, shooter, scoreHit ); return; }
		if ( index < 0 || index >= segments.Count || segments[index].Gone )
			index = segments.Where( s => !s.Gone ).OrderBy( s => s.Position.DistanceSquaredTo( position ) ).First().Index;

		NoteShot( direction, position, origin );
		var segment = segments[index];
		var amount = damage * (Puffed ? PuffDamageScale : 1f);
		var headshot = index == 0;

		var cut = false;
		float hurt;
		if ( headshot ) hurt = 1f - MathX.Clamp( (health.Current - amount * HeadMultiplier) / MathF.Max( 1f, health.MaxHealth ), 0f, 1f );
		else
		{
			segment.Health -= amount;
			cut = segment.Health <= 0f;
			hurt = 1f - MathX.Clamp( segment.Health / MathF.Max( 1f, SegmentHealth ), 0f, 1f );
		}

		if ( cut )
		{
			GoneMask |= TailMask( index );
			CutLocal( index, direction, quiet: false );
		}
		else
		{
			var chip = Rng.Float() < (headshot ? ChipChance * 0.6f : ChipChance);
			if ( !Lethal( amount * (headshot ? HeadMultiplier : BodyMultiplier) ) ) Hit( index, position, direction, chip, hurt );   // a killing shot: the death burst covers it
		}

		var wasAlive = !IsDead;
		health.OnDamage( new DamageInfo { Damage = amount * (headshot ? HeadMultiplier : BodyMultiplier), Position = position, Origin = origin, Attacker = shooter } );
		var killed = wasAlive && IsDead;
		if ( !killed && !Puffed && timeSincePuff > 4f && Rng.Float() < PuffWhenHurtChance ) StartPuff();
		if ( wasAlive && shooter is not null ) shooter.RewardHit( killed, headshot, scoreHit );
	}

	int TailMask( int from )
	{
		var mask = 0;
		for ( var i = from; i < segments.Count && i < CreatureGore.MaxMaskParts; i++ ) mask |= 1 << i;
		return mask;
	}

	void Hit( int index, Vector3 position, Vector3 direction, bool chip, float hurt )
	{
		var segment = segments[index];
		segment.Flash = 0f;
		segment.Hurt = MathF.Max( segment.Hurt, hurt );
		if ( !segment.Gone )
		{
			CreatureGore.AddWound( segment.Go, position, direction, BodyColor, GooColor, segment.Radius * 0.45f );
			CreatureGore.Jiggle( segment.Skin );
		}
		gore.GooBurst( position, -direction, GooColor, 6, 220f, 0.8f );
		gore.GooSpray( position, direction, 2, GooColor, 180f, 0.4f, 0.9f );
		if ( chip && !segment.Gone ) GibKit.Chips( Gibs, position, -direction, direction, segment.Radius * 0.6f * U.In, 1 );
	}

	void CutLocal( int index, Vector3 direction, bool quiet )
	{
		if ( index <= 0 || index >= segments.Count ) return;
		if ( !quiet && !segments[index].Gone )
		{
			var front = segments[index - 1];
			var cut = segments[index];
			var outward = (cut.Position - front.Position).SafeNormal();
			if ( !front.Gone ) CreatureGore.AddStump( front.Go, front.Position + outward * front.Radius * 0.85f * U.In, outward, front.Radius * 0.8f, BodyColor, GooColor, 6f, Gibs );
			if ( index + 1 < segments.Count && !segments[index + 1].Gone )
			{
				var tail = segments[index + 1];
				var back = (cut.Position - tail.Position).SafeNormal();
				CreatureGore.AddStump( tail.Go, tail.Position + back * tail.Radius * 0.85f * U.In, back, tail.Radius * 0.8f, BodyColor, GooColor, 2.5f, Gibs );
			}
		}
		for ( var i = index; i < segments.Count; i++ )
		{
			var segment = segments[i];
			if ( segment.Gone ) continue;
			segment.Gone = true;
			if ( quiet ) { segment.Go.QueueFree(); continue; }
			if ( i == index ) Burst( segment, direction, 14, 2 );
			else Detach( segment, direction * Rng.Float( 60f, 160f ) );
		}
	}

	void Burst( Segment segment, Vector3 direction, int drops, int blobs )
	{
		var position = segment.Position;
		gore.GooBurst( position, direction, GooColor, drops, 320f, 1.3f );
		gore.GooSpray( position, direction, 4, GooColor, 220f, 0.6f, 1.4f );
		if ( blobs > 0 ) GibKit.Burst( Gibs, position, direction, segment.Radius * 0.9f * U.In, blobs + 1 );
		segment.Go.QueueFree();
	}

	/// <summary> A segment comes loose and falls as a physics piece, spots and all (push in s&box units/s). </summary>
	void Detach( Segment segment, Vector3 push )
	{
		using var perf = Perf.Time( "detach" );
		var part = segment.Go;
		Shapes.Tint( segment.Renderer, BodyColor.Lerp( BodyColor * 0.45f, segment.Hurt ) with { A = 1f } );
		// Move the visible pieces onto a plain node and let the shootable part go.
		var piece = new Node3D { Name = "Piece" };
		GetTree().CurrentScene.AddChild( piece );
		piece.GlobalTransform = part.GlobalTransform;
		foreach ( var child in part.GetChildren().OfType<Node3D>().ToList() )
			if ( child is not CollisionShape3D ) child.Reparent( piece, true );
		part.QueueFree();
		var velocity = segment.Velocity * 0.4f + (push + Vector3.Up * Rng.Float( 40f, 120f )) * U.In;
		Gib.Attach( piece, gore, segment.Radius, 25f, 4f, velocity, GooColor );
		CreatureGore.Twitch( piece, Rng.Float( 3f, 5f ), 1.1f );
	}

	// ---- Death ----

	protected override void OnDied()
	{
		timeSinceDeath = 0f;
		RaiseKilled();
		DieLocal( lastShotDirection, quiet: false, lastShotPointBlank );
	}

	void DieLocal( Vector3 direction, bool quiet, bool overkill = false )
	{
		if ( diedLocally ) return;
		diedLocally = true;
		timeSinceDeath = 0f;
		if ( overkill && !quiet ) CreatureGore.Overkill( segments[0].Position, direction, BodyColor, GooColor, 1f, Gibs );
		foreach ( var segment in segments )
		{
			if ( segment.Gone ) continue;
			segment.Gone = true;
			if ( quiet ) { segment.Go.QueueFree(); continue; }
			if ( segment.Index == 0 ) Burst( segment, direction, Small ? 9 : 22, Small ? 1 : 3 );
			else if ( Rng.Float() < (overkill ? 0.7f : Small ? 0.12f : 0.25f) ) Burst( segment, direction, Small ? 4 : 8, 1 );
			else Detach( segment, (direction + Rng.InSphere( 0.8f )).SafeNormal() * Rng.Float( 60f, 180f ) );
		}
	}
}
