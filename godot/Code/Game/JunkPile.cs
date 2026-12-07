using Godot;

/// <summary>
/// Junk piles (issue #61, the No Dumping theme #58): mounds of alien trash on the sea floor in areas 1 and 2. A sludge
/// mound stuck with tires, trash bags and crates, solid on World (shots stop, players and enemies take cover, the
/// navmesh goes round). Each shot wears it down: at every quarter of its health the top layer of junk sheds off and the
/// mound sinks, until only a flat stain is left. Laid from one fixed seed per area before the navmesh, so every machine
/// has the same piles; online the host owns their health (joiners send their hits, the host sends the stages).
/// The navmesh is not baked again when a pile is gone: enemies still walk round the stain.
/// </summary>
public partial class JunkPile : StaticBody3D, IShootable
{
	/// <summary> How many piles in area 1 (the basin) and area 2 (the wreck site). </summary>
	public const int BasinCount = 7, WreckCount = 9;
	public const float MaxHealth = 900f;
	/// <summary> Stages: 0 whole, 1 to 3 worn down, 4 gone (a stain). One per quarter of the health. </summary>
	public const int Gone = 4;
	/// <summary> The mound's base radius and height (whole). </summary>
	public const float Radius = 2.3f, Height = 2.5f;
	/// <summary> Keep-offs (m, flat). </summary>
	const float KeepSpawn = 9f, KeepStation = 8f, KeepApart = 16f, KeepMiddle = 11f;

	public static readonly List<JunkPile> All = new();
	/// <summary> Pieces shed by every pile since the level loaded (for tests). </summary>
	public static int Shed;

	public int Id;
	public int Stage { get; private set; }
	public float Health { get; private set; } = MaxHealth;
	public Node ShotOwner => this;
	public bool IsDead => Stage >= Gone;

	readonly List<Piece> pieces = new();
	MeshInstance3D mound;
	CollisionShape3D moundShape, filler;
	float wobble, hitSound;
	Random random;

	sealed class Piece
	{
		public Node3D Node;
		public CollisionShape3D Shape;
		public int Drop;   // the stage it sheds at
		public Vector3 Size;
	}

	// ---- Laying them out ----

	/// <summary>
	/// Clears the last area's piles and lays this area's (areas 1 and 2 only). Call before the navmesh bake.
	/// </summary>
	public static void Lay( Node3D level )
	{
		foreach ( var old in level.GetChildren().Where( c => c.Name.ToString() == "Junk Piles" ).ToList() ) { level.RemoveChild( old ); old.Free(); }
		All.Clear();
		Shed = 0;
		var area = SeaTerrain.Area;
		if ( !SeaTerrain.Active || area is not (1 or 2) ) return;
		var root = new JunkRoot { Name = "Junk Piles" };
		level.AddChild( root );
		var random = new Random( 6100 + area );
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);

		var keepOff = level.GetTree().GetNodesInGroup( "spawn_point" ).OfType<Node3D>().Select( n => (n.GlobalPosition, KeepSpawn) ).ToList();
		keepOff.AddRange( level.GetTree().GetNodesInGroup( "buy_station" ).OfType<Node3D>().Select( n => (n.GlobalPosition, KeepStation) ) );
		keepOff.Add( (Vector3.Zero, KeepMiddle) );   // the dive's landing
		keepOff.AddRange( DumpingSigns.All.Where( GodotObject.IsInstanceValid ).Select( s => (s.GlobalPosition, Radius + 2.5f) ) );   // the sunken signs (#60)
		if ( area == 1 ) keepOff.Add( (AreaTwo.TeleporterNear, 8f) );
		if ( AlienSaucer.Placed ) keepOff.Add( (AlienSaucer.Centre, AlienSaucer.KeepRadius + Radius) );   // the crashed saucer (#75)
		if ( area == 2 ) keepOff.Add( (AreaTwo.ArrivalFlat, 14f) );
		var count = area == 1 ? BasinCount : WreckCount;
		var reach = area == 1 ? 62f : 82f;
		var laid = new List<Vector3>();
		int noPlain = 0, noKeep = 0, noApart = 0, noSlope = 0, noSolid = 0;
		for ( var tries = 0; tries < 400 && laid.Count < count; tries++ )
		{
			var angle = R( 0f, MathF.Tau );
			var radius = MathF.Sqrt( R( 14f * 14f, reach * reach ) );
			var at = new Vector3( MathF.Cos( angle ) * radius, 0f, MathF.Sin( angle ) * radius );
			if ( area == 2 && AreaTwo.OnPlain( at, 5f ) ) { noPlain++; continue; }
			if ( keepOff.Any( o => o.Item1.Flat().DistanceTo( at.Flat() ) < o.Item2 ) ) { noKeep++; continue; }
			if ( laid.Any( l => l.Flat().DistanceTo( at.Flat() ) < KeepApart ) ) { noApart++; continue; }
			// Fairly level ground under the whole mound.
			var low = float.MaxValue; var high = float.MinValue;
			for ( var k = 0; k < 9; k++ )
			{
				var p = k == 8 ? at : at + new Vector3( MathF.Cos( k * MathF.Tau / 8f ), 0f, MathF.Sin( k * MathF.Tau / 8f ) ) * Radius;
				var h = SeaTerrain.HeightAt( p );
				low = MathF.Min( low, h ); high = MathF.Max( high, h );
			}
			if ( high - low > 1.8f ) { noSlope++; continue; }
			at.Y = low;
			// Nothing solid there already (rocks, cliffs, solid plants, props).
			// Balls a metre across, clear of the ground, over the middle and round the foot.
			var solid = false;
			for ( var k = 0; k < 9 && !solid; k++ )
			{
				var p = k == 8 ? at : at + new Vector3( MathF.Cos( k * MathF.Tau / 8f ), 0f, MathF.Sin( k * MathF.Tau / 8f ) ) * (Radius - 0.4f);
				var ball = p with { Y = SeaTerrain.HeightAt( p ) + 1.3f };
				solid = Trace.Sphere( level, 0.9f, ball, ball + Vector3.Up * 0.05f, Layers.World | Layers.Plant ).StartedSolid;
			}
			if ( solid ) { noSolid++; continue; }
			laid.Add( at );
		}
		for ( var k = 0; k < laid.Count; k++ )
		{
			var pile = new JunkPile { Name = $"Junk Pile {k}", Id = k, CollisionLayer = Layers.World, CollisionMask = 0 };
			pile.SetMeta( VegetationColliders.RockMeta, true );   // swimmers caught inside are lifted out over it
			root.AddChild( pile );
			pile.GlobalTransform = new Transform3D( new Basis( Vector3.Up, R( 0f, MathF.Tau ) ), laid[k] );
			pile.Build( new Random( 6100 + area * 100 + k ) );
			All.Add( pile );
		}
		GD.Print( $"[junk] {All.Count} junk piles in area {area} (turned down: {noPlain} plain, {noKeep} kept off, {noApart} too close, {noSlope} slope, {noSolid} solid)" );
	}

	// ---- The look ----

	static readonly Dictionary<string, StandardMaterial3D> mats = new();
	static StandardMaterial3D Mat( string key, Color c, float rough = 0.85f, float metal = 0f, float glow = 0f )
	{
		if ( mats.TryGetValue( key, out var m ) && IsInstanceValid( m ) ) return m;
		// The scanned sets (12/6, the ship's texture pass carried over): wood and crates, tin, steel, the sludge.
		m = key switch
		{
			"wood" => ShipTextures.Scanned( ShipTextures.Planks, new Color( 1f, 0.85f, 0.7f ), 0.6f ),
			"wood_dark" => ShipTextures.Scanned( ShipTextures.DarkWood, new Color( 0.85f, 0.7f, 0.6f ), 0.5f ),
			"alien_crate" => ShipTextures.Scanned( ShipTextures.Plates, AlienCrate.Lightened( 0.3f ), 0.6f, metal: 0.5f ),
			"hub" => ShipTextures.Scanned( ShipTextures.Scratched, Colors.White, 0.3f, metal: 0.7f ),
			"sludge" => ShipTextures.Scanned( ShipTextures.Mud, new Color( 0.55f, 0.52f, 0.42f ), 1.5f ),
			_ when key.StartsWith( "can" ) => ShipTextures.Scanned( ShipTextures.Scratched, c.Lightened( 0.2f ), 0.25f, metal: 0.6f ),
			_ => null,
		};
		m ??= new StandardMaterial3D
		{
			AlbedoColor = c, Roughness = rough, Metallic = metal,
			EmissionEnabled = glow > 0f, Emission = c, EmissionEnergyMultiplier = glow,
		};
		mats[key] = m;
		return m;
	}

	static readonly Color Sludge = new( 0.27f, 0.25f, 0.2f ), Rubber = new( 0.09f, 0.09f, 0.1f ), Hub = new( 0.55f, 0.56f, 0.58f );
	static readonly Color Wood = new( 0.52f, 0.36f, 0.2f ), WoodDark = new( 0.36f, 0.24f, 0.13f );
	static readonly Color AlienCrate = new( 0.2f, 0.42f, 0.45f ), Goo = new( 0.4f, 1f, 0.28f );
	static readonly Color[] BagColours = { new( 0.1f, 0.1f, 0.12f ), new( 0.16f, 0.24f, 0.14f ), new( 0.3f, 0.18f, 0.38f ), new( 0.12f, 0.12f, 0.16f ) };

	float Rf( float a, float b ) => a + (float)random.NextDouble() * (b - a);

	void Build( Random rng )
	{
		random = rng;
		mound = new MeshInstance3D { Name = "Mound", MaterialOverride = Mat( "sludge", Sludge, 0.95f ) };
		AddChild( mound );
		moundShape = new CollisionShape3D { Name = "Mound Shape" };
		AddChild( moundShape );
		// A stain of goo round the foot of it.
		AddChild( new MeshInstance3D
		{
			Name = "Stain", Mesh = new CylinderMesh { TopRadius = Radius + 0.6f, BottomRadius = Radius + 0.6f, Height = 0.04f, RadialSegments = 14 },
			MaterialOverride = Mat( "stain", new Color( 0.2f, 0.3f, 0.12f ), 0.6f ), Position = Vector3.Up * 0.03f,
		} );
		SetMound( 1f );
		// The navmesh baker reads the mound as a shell, not a solid, and found floor inside it (room under the peak). A
		// plate inside the mound leaves too little headroom. Off once the mound sinks (it would stick out).
		filler = new CollisionShape3D { Name = "Filler", Shape = new CylinderShape3D { Radius = 1.3f, Height = 0.3f }, Position = Vector3.Up * 0.95f };
		AddChild( filler );

		// Layers of junk from the bottom up: the top layer sheds first (stage 1), the bottom one last (stage 4).
		var layers = new[] { (Y: 0.25f, Ring: 1.9f, Count: 9, Drop: 4), (Y: 0.95f, Ring: 1.4f, Count: 7, Drop: 3), (Y: 1.6f, Ring: 0.9f, Count: 5, Drop: 2), (Y: 2.2f, Ring: 0.35f, Count: 3, Drop: 1) };
		foreach ( var layer in layers )
		{
			var turn = Rf( 0f, MathF.Tau );
			for ( var k = 0; k < layer.Count; k++ )
			{
				var a = turn + k * MathF.Tau / layer.Count + Rf( -0.3f, 0.3f );
				var r = layer.Ring * Rf( 0.8f, 1.1f );
				var at = new Vector3( MathF.Cos( a ) * r, layer.Y + Rf( -0.08f, 0.1f ), MathF.Sin( a ) * r );
				var roll = random.NextDouble();
				var piece = roll < 0.36 ? Tires( at, a ) : roll < 0.68 ? Bag( at ) : Crate( at, a );
				piece.Drop = layer.Drop;
				pieces.Add( piece );
			}
		}
		// Litter stuck all over the mound between the big pieces: cans, bottles, planks.
		for ( var k = 0; k < 22; k++ )
		{
			var y = Rf( 0.15f, 2.15f );
			var a = Rf( 0f, MathF.Tau );
			var r = 0.3f + (Radius - 0.3f) * (1f - y / Height) - 0.04f;
			var bit = Litter( new Vector3( MathF.Cos( a ) * r, y, MathF.Sin( a ) * r ), a );
			bit.Drop = y > 1.9f ? 1 : y > 1.3f ? 2 : y > 0.7f ? 3 : 4;
			pieces.Add( bit );
		}
	}

	static readonly Color[] CanColours = { new( 0.75f, 0.12f, 0.1f ), new( 0.7f, 0.72f, 0.75f ), new( 0.15f, 0.35f, 0.7f ), new( 0.9f, 0.7f, 0.15f ) };

	Piece Litter( Vector3 at, float around )
	{
		var node = new Node3D { Name = "Litter", Position = at, Rotation = new Vector3( Rf( -1.2f, 1.2f ), around + Rf( -1f, 1f ), Rf( -1.2f, 1.2f ) ) };
		var roll = random.NextDouble();
		Vector3 size;
		if ( roll < 0.4 )
		{
			var c = CanColours[random.Next( CanColours.Length )];
			node.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.08f, Height = 0.22f, RadialSegments = 8 }, MaterialOverride = Mat( "can" + c.ToHtml(), c, 0.35f, 0.6f ) } );
			size = new Vector3( 0.16f, 0.22f, 0.16f );
		}
		else if ( roll < 0.65 )
		{
			var glass = Mat( "bottle", new Color( 0.2f, 0.55f, 0.3f ), 0.15f, 0f, 0.25f );
			node.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.08f, Height = 0.26f, RadialSegments = 8 }, MaterialOverride = glass } );
			node.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.07f, Height = 0.14f, RadialSegments = 8 }, MaterialOverride = glass, Position = Vector3.Up * 0.2f } );
			size = new Vector3( 0.16f, 0.4f, 0.16f );
		}
		else
		{
			size = new Vector3( Rf( 0.7f, 1.2f ), 0.06f, Rf( 0.14f, 0.2f ) );
			node.AddChild( new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = random.NextDouble() < 0.5 ? Mat( "wood", Wood ) : Mat( "wood_dark", WoodDark ) } );
		}
		AddChild( node );
		// Too small to matter as cover: its shape is off until it falls (then it tumbles on it).
		var shape = new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Disabled = true };
		node.AddChild( shape );
		return new Piece { Node = node, Shape = shape, Size = size };
	}

	/// <summary> The sludge mound at `scale` of its full height (a cone too steep for the navmesh to cap). </summary>
	void SetMound( float scale )
	{
		var h = MathF.Max( 0.05f, Height * scale );
		var mesh = new CylinderMesh { TopRadius = 0.25f * scale + 0.05f, BottomRadius = Radius, Height = h, RadialSegments = 11, Rings = 2 };
		mound.Mesh = mesh;
		mound.Position = Vector3.Up * h * 0.5f;
		moundShape.Position = mound.Position;
		moundShape.Shape = mesh.CreateConvexShape();
		moundShape.Disabled = scale <= 0.05f;
	}

	Piece Tires( Vector3 at, float around )
	{
		var node = new Node3D { Name = "Tires", Position = at };
		// Flat stacks of one to three, or one leaning on its side.
		var leaning = random.NextDouble() < 0.4;
		var count = leaning ? 1 : random.Next( 1, 4 );
		const float outer = 0.46f, inner = 0.2f, tube = 0.22f;
		for ( var k = 0; k < count; k++ )
		{
			var tire = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = inner, OuterRadius = outer, Rings = 16, RingSegments = 8 }, MaterialOverride = Mat( "rubber", Rubber, 0.7f ), Position = Vector3.Up * k * tube * 0.95f, Scale = new Vector3( 1f, 1.15f, 1f ) };
			node.AddChild( tire );
			if ( k == count - 1 && random.NextDouble() < 0.5 )
				tire.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = inner + 0.02f, BottomRadius = inner + 0.02f, Height = 0.05f, RadialSegments = 10 }, MaterialOverride = Mat( "hub", Hub, 0.4f, 0.7f ) } );
		}
		node.Rotation = leaning ? new Vector3( Rf( 1.0f, 1.4f ), around, Rf( -0.2f, 0.2f ) ) : new Vector3( Rf( -0.25f, 0.25f ), Rf( 0f, MathF.Tau ), Rf( -0.25f, 0.25f ) );
		AddChild( node );
		var height = count * tube;
		var shape = new CollisionShape3D { Shape = new CylinderShape3D { Radius = outer, Height = MathF.Max( height, tube ) }, Position = Vector3.Up * (height * 0.5f - tube * 0.5f) };
		node.AddChild( shape );
		return new Piece { Node = node, Shape = shape, Size = new Vector3( outer * 2f, height, outer * 2f ) };
	}

	Piece Bag( Vector3 at )
	{
		var node = new Node3D { Name = "Bag", Position = at, Rotation = new Vector3( Rf( -0.4f, 0.4f ), Rf( 0f, MathF.Tau ), Rf( -0.4f, 0.4f ) ) };
		var colour = BagColours[random.Next( BagColours.Length )];
		var mat = Mat( "bag" + colour.ToHtml(), colour, 0.35f, 0.1f );
		var size = Rf( 0.42f, 0.55f );
		node.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = size, Height = size * 1.5f, RadialSegments = 10, Rings = 6 }, MaterialOverride = mat, Scale = new Vector3( 1f, 1f, Rf( 0.8f, 1f ) ) } );
		// The tied neck.
		node.AddChild( new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.02f, Height = 0.2f, RadialSegments = 6 }, MaterialOverride = mat, Position = Vector3.Up * size * 0.82f } );
		// Some leak alien goo.
		if ( random.NextDouble() < 0.4 )
			node.AddChild( new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.12f, Height = 0.16f, RadialSegments = 8, Rings = 4 }, MaterialOverride = Mat( "goo", Goo, 0.3f, 0f, 1.6f ), Position = new Vector3( size * 0.7f, -size * 0.2f, 0f ) } );
		AddChild( node );
		var shape = new CollisionShape3D { Shape = new SphereShape3D { Radius = size * 0.85f } };
		node.AddChild( shape );
		return new Piece { Node = node, Shape = shape, Size = Vector3.One * size * 2f };
	}

	Piece Crate( Vector3 at, float around )
	{
		var alien = random.NextDouble() < 0.4;
		var s = new Vector3( Rf( 0.75f, 1.05f ), Rf( 0.6f, 0.9f ), Rf( 0.7f, 1.0f ) );
		var node = new Node3D { Name = alien ? "Alien Crate" : "Crate", Position = at, Rotation = new Vector3( Rf( -0.35f, 0.35f ), around + Rf( -0.6f, 0.6f ), Rf( -0.35f, 0.35f ) ) };
		node.AddChild( new MeshInstance3D { Mesh = new BoxMesh { Size = s }, MaterialOverride = alien ? Mat( "alien_crate", AlienCrate, 0.5f, 0.5f ) : Mat( "wood", Wood ) } );
		if ( alien )
		{
			// A glowing band and a hazard lid.
			node.AddChild( new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3( s.X + 0.02f, 0.1f, s.Z + 0.02f ) }, MaterialOverride = Mat( "goo", Goo, 0.3f, 0f, 1.6f ) } );
			node.AddChild( new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3( s.X * 0.6f, 0.04f, s.Z * 0.6f ) }, MaterialOverride = Mat( "hazard", new Color( 0.95f, 0.75f, 0.1f ), 0.6f ), Position = Vector3.Up * s.Y * 0.5f } );
		}
		else
		{
			// Planks: dark battens round it.
			var batten = Mat( "wood_dark", WoodDark );
			foreach ( var y in new[] { -0.32f, 0.32f } )
				node.AddChild( new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3( s.X + 0.04f, 0.09f, s.Z + 0.04f ) }, MaterialOverride = batten, Position = Vector3.Up * s.Y * y } );
			node.AddChild( new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3( 0.09f, s.Y + 0.02f, s.Z + 0.04f ) }, MaterialOverride = batten } );
		}
		AddChild( node );
		var shape = new CollisionShape3D { Shape = new BoxShape3D { Size = s } };
		node.AddChild( shape );
		return new Piece { Node = node, Shape = shape, Size = s };
	}

	// ---- Hits and breaking ----

	public void ReceiveShot( float damage, Node3D hitPart, Vector3 direction, Vector3 position, Vector3 origin, Node attacker, bool scoreHit )
	{
		if ( IsDead ) return;
		var normal = -direction.Normalized();
		Fx.ImpactWorld( position, normal );
		if ( hitSound <= 0f ) { hitSound = 0.08f; Sfx.Play( "hit_world", position, 0.6f, Rng.Float( 0.8f, 1f ) ); }
		wobble = 1f;
		if ( Net.IsClient ) { Net.Instance?.SendPileHit( Id, damage ); return; }   // the host keeps the health
		Damage( damage );
	}

	/// <summary> The host (or offline): takes `damage` off and sheds a layer at each quarter. </summary>
	public void Damage( float damage )
	{
		if ( IsDead || damage <= 0f ) return;
		Health = MathF.Max( 0f, Health - damage );
		var stage = Math.Min( Gone, (int)MathF.Floor( (1f - Health / MaxHealth) * Gone + 0.0001f ) );
		if ( stage > Stage ) { SetStage( stage ); JunkRoot.SendSoon(); }
	}

	/// <summary> Wears the pile down to `stage` (more junk off, the mound lower); online the joiners follow the host's. </summary>
	public void SetStage( int stage )
	{
		if ( stage <= Stage ) return;
		Stage = Math.Min( stage, Gone );
		if ( Net.IsClient ) Health = MathF.Min( Health, MaxHealth * (1f - (float)Stage / Gone) );
		foreach ( var piece in pieces.Where( p => p.Drop <= Stage && IsInstanceValid( p.Node ) ).ToList() )
		{
			ShedPiece( piece );
			pieces.Remove( piece );
		}
		filler.Disabled = true;
		SetMound( Stage >= Gone ? 0.02f : 1f - Stage * 0.2f );
		var centre = GlobalPosition + Vector3.Up * Height * 0.5f;
		Sfx.Play( "rock_crumble", centre, Stage >= Gone ? 1f : 0.8f, Rng.Float( 0.9f, 1.1f ) );
		for ( var k = 0; k < 5; k++ ) Fx.ImpactWorld( centre + new Vector3( Rng.Float( -1.5f, 1.5f ), Rng.Float( -1f, 1f ), Rng.Float( -1.5f, 1.5f ) ), Vector3.Up );
		if ( Stage >= Gone ) CollisionLayer = 0;
	}

	/// <summary> A piece of junk falls off: loose, tumbling down the mound and settling, then it fades. </summary>
	void ShedPiece( Piece piece )
	{
		Shed++;
		var level = GetParent()?.GetParent() as Node3D;
		if ( level is null ) { piece.Node.QueueFree(); return; }
		var xf = piece.Node.GlobalTransform;
		var body = new JunkBit { Name = "Junk Bit", CollisionLayer = Layers.Debris, CollisionMask = Layers.World, GravityScale = 0.45f, LinearDamp = 1.2f, AngularDamp = 1.5f, Mass = 8f };
		piece.Node.GetParent().RemoveChild( piece.Node );
		piece.Node.Transform = Transform3D.Identity;
		body.AddChild( piece.Node );
		// Its collider moves up onto the body (a rigid body's shapes must be its own children).
		piece.Shape.GetParent().RemoveChild( piece.Shape );
		piece.Shape.Disabled = false;
		body.AddChild( piece.Shape );
		body.Transform = level.GlobalTransform.AffineInverse() * xf;
		level.AddChild( body );
		body.AddCollisionExceptionWith( this );   // it starts inside the mound
		var outward = (xf.Origin - GlobalPosition).Flat();
		outward = outward.LengthSquared() < 0.01f ? new Vector3( Rng.Float( -1f, 1f ), 0f, Rng.Float( -1f, 1f ) ).Normalized() : outward.Normalized();
		body.LinearVelocity = outward * Rng.Float( 2f, 3.5f ) + Vector3.Up * Rng.Float( 1.5f, 3f );
		body.AngularVelocity = new Vector3( Rng.Float( -3f, 3f ), Rng.Float( -3f, 3f ), Rng.Float( -3f, 3f ) );
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		hitSound -= dt;
		if ( wobble <= 0f ) return;
		wobble = MathF.Max( 0f, wobble - dt * 4f );
		// A shiver through the loose junk when hit.
		var t = (float)Time.GetTicksMsec() * 0.05f;
		foreach ( var piece in pieces )
			if ( IsInstanceValid( piece.Node ) ) piece.Node.GetChild<Node3D>( 0 ).Position = new Vector3( MathF.Sin( t + piece.Node.Position.X * 7f ), 0f, MathF.Cos( t * 1.3f + piece.Node.Position.Z * 5f ) ) * 0.04f * wobble;
	}

	// ---- Online ----

	/// <summary> The host's stage for each pile, in order. </summary>
	public static byte[] NetList() => All.Select( p => (byte)p.Stage ).ToArray();

	public static void ApplyList( int area, byte[] stages )
	{
		if ( area != SeaTerrain.Area ) return;
		for ( var k = 0; k < Math.Min( stages.Length, All.Count ); k++ )
			if ( IsInstanceValid( All[k] ) ) All[k].SetStage( stages[k] );
	}

	public static void HitRemote( int id, float damage )
	{
		if ( id >= 0 && id < All.Count && IsInstanceValid( All[id] ) ) All[id].Damage( damage );
	}
}

/// <summary> Holds the area's piles; on the host it sends their stages to the joiners (at once on a change, and every 2 s). </summary>
public partial class JunkRoot : Node3D
{
	static bool dirty;
	float timer;
	public static void SendSoon() => dirty = true;

	public override void _Process( double delta )
	{
		if ( !Net.IsHost || !Net.Connected ) return;
		timer -= (float)delta;
		if ( !dirty && timer > 0f ) return;
		dirty = false;
		timer = 2f;
		Net.Instance?.SendPileList( SeaTerrain.Area, JunkPile.NetList() );
	}
}

/// <summary> A piece of junk shed from a pile: tumbles down, settles, and shrinks away after a while. </summary>
public partial class JunkBit : RigidBody3D
{
	float age;
	const float Life = 9f, FadeTime = 1.5f;

	public override void _PhysicsProcess( double delta )
	{
		age += (float)delta;
		if ( age < Life - FadeTime ) return;
		var s = MathF.Max( 0.01f, (Life - age) / FadeTime );
		foreach ( var child in GetChildren().OfType<Node3D>() ) if ( child is not CollisionShape3D ) child.Scale = Vector3.One * s;
		if ( age >= Life ) QueueFree();
	}
}
