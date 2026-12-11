using Godot;

/// <summary>
/// Leaking alien barrels (issue #59, the No Dumping theme, #58): glowing alien drums dumped on the sea floor, each lying
/// in a puddle of toxic goo (<see cref="GooPuddle"/>), from stage 2 (the wreck site) on. A mob that swims through the goo
/// mutates (<see cref="Mutation"/>). Shoot a barrel and it bursts: it hurts the enemies round it, but leaves a bigger,
/// fresh puddle where it lay. Laid on open sand off the spawn points, stations, keys and arrival; sea mines keep off
/// them. Spots come from a fixed seed per area, so every machine lays the same ones; a burst is sent to everyone.
/// </summary>
public partial class AlienBarrel : Node3D
{
	public const int PerArea = 6;
	/// <summary> Shots it takes (damage) before it bursts. </summary>
	public const float Toughness = 60f;
	/// <summary> The burst: damage to every enemy with a part this near (m). </summary>
	public const float BurstDamage = 150f, BurstRadius = 6f;
	/// <summary> Kept this far from a spawn point, a station, the middle, the arrival, a key and each other (m). </summary>
	const float KeepSpawn = 12f, KeepStation = 12f, KeepMiddle = 14f, KeepArrival = 18f, KeepKey = 8f, KeepApart = 16f, KeepJunk = 8f;
	public static readonly List<AlienBarrel> All = new();
	/// <summary> Tests: how many burst. </summary>
	public static int Bursts;

	public int Key;
	public GooPuddle Puddle;
	/// <summary> Where it lies on the floor. </summary>
	public Vector3 Floor;
	public bool Burst => burst;
	public Vector3 Centre => body is not null && IsInstanceValid( body ) ? body.GlobalPosition : GlobalPosition + Vector3.Up * 0.4f;

	bool burst;
	float hurt;
	bool standing;
	Node3D body;
	AlienBarrelShell shell;

	public override void _EnterTree() => All.Add( this );
	public override void _ExitTree() => All.Remove( this );

	/// <summary> Clears the barrels and puddles and, from the wreck site on, lays this area's. Call before the sea mines. </summary>
	public static void Lay( Node3D level )
	{
		Clear();
		if ( level is null || SeaTerrain.Area < SeaTerrain.Wreck || !SeaTerrain.Active ) return;
		var random = new Random( 5959 + SeaTerrain.Area * 101 );
		var placed = new List<Vector3>();
		for ( var k = 0; k < PerArea; k++ )
		{
			if ( FindSpot( level, random, placed ) is not { } spot ) continue;
			placed.Add( spot );
			Make( level, spot, SeaTerrain.Area * 100 + k, (float)random.NextDouble() );
		}
		GD.Print( $"[barrels] {All.Count} alien barrels laid in area {SeaTerrain.Area}" );
	}

	public static void Clear()
	{
		foreach ( var b in All.ToList() ) { b.GetParent()?.RemoveChild( b ); b.QueueFree(); }
		foreach ( var p in GooPuddle.All.ToList() ) { p.GetParent()?.RemoveChild( p ); p.QueueFree(); }
	}

	/// <summary> Where the barrels and their puddles are (the sea mines and eel beds keep off them). </summary>
	public static IEnumerable<Vector3> Spots => GooPuddle.All.Select( p => p.GlobalPosition );

	/// <summary> A barrel lying in its puddle at a floor spot (tests and the dev menu too). </summary>
	public static AlienBarrel Make( Node3D level, Vector3 floor, int key, float look = 0.3f )
	{
		var barrel = new AlienBarrel { Name = "Alien Barrel", Key = key, Floor = floor, standing = look < 0.3f };
		barrel.Position = level.ToLocal( floor );
		barrel.Rotation = new Vector3( 0f, look * 977f % MathF.Tau, 0f );
		level.AddChild( barrel );
		barrel.Puddle = GooPuddle.Make( level, floor, GooPuddle.LeakRadius, false );
		return barrel;
	}

	static float R( Random r, float a, float b ) => a + (float)r.NextDouble() * (b - a);

	static Vector3? FindSpot( Node3D level, Random random, List<Vector3> placed )
	{
		var keepOff = level.GetTree().GetNodesInGroup( "spawn_point" ).OfType<Node3D>().Select( n => (n.GlobalPosition, KeepSpawn) ).ToList();
		keepOff.AddRange( level.GetTree().GetNodesInGroup( "buy_station" ).OfType<Node3D>().Select( n => (n.GlobalPosition, KeepStation) ) );
		keepOff.AddRange( placed.Select( p => (p, KeepApart) ) );
		if ( SeaTerrain.Area == SeaTerrain.Wreck ) keepOff.Add( (AreaTwo.ArrivalFlat, KeepArrival) );
		if ( SeaTerrain.Area == SeaTerrain.Globe ) keepOff.Add( (Atlantis.Arrival, KeepArrival) );
		if ( SeaTerrain.Area == SeaTerrain.Caves ) keepOff.AddRange( AbyssKeys.Spots.Select( k => (k, KeepKey) ) );
		keepOff.AddRange( JunkPile.All.Where( GodotObject.IsInstanceValid ).Select( j => (j.GlobalPosition, KeepJunk) ) );   // #61: off the junk piles (laid first, seeded too)
		keepOff.AddRange( DumpingSigns.All.Where( GodotObject.IsInstanceValid ).Select( s => (s.GlobalPosition, 3.5f) ) );   // #60: off the sunken signs and their trash
		for ( var tries = 0; tries < 160; tries++ )
		{
			Vector3 at;
			if ( SeaTerrain.Area == SeaTerrain.Globe )
				at = Atlantis.Polar( random.NextDouble() < 0.4 ? R( random, 21f, 23f ) : R( random, 48.5f, 51.5f ), R( random, 0f, 360f ), Atlantis.CanalFloorY );
			else if ( SeaTerrain.Area == SeaTerrain.Caves )
			{
				at = Abyss.Polar( R( random, Abyss.HubRadius + 4f, Abyss.Rings[3] - 5f ), R( random, 0f, 360f ) );
				if ( Abyss.InWall( at, 3f ) ) continue;
				if ( AbyssProps.Solids.Any( s => s.Centre.Flat().DistanceTo( at.Flat() ) < s.Reach + 2.5f ) ) continue;
				at.Y = SeaTerrain.HeightAt( at );
			}
			else
			{
				var angle = R( random, 0f, MathF.Tau );
				var radius = MathF.Sqrt( R( random, KeepMiddle * KeepMiddle, 60f * 60f ) );
				at = new Vector3( MathF.Cos( angle ) * radius, 0f, MathF.Sin( angle ) * radius );
				if ( SeaTerrain.Area == SeaTerrain.Wreck && AreaTwo.OnPlain( at, 6f ) ) continue;   // not on the wreck
				at.Y = SeaTerrain.HeightAt( at );
			}
			if ( keepOff.Any( o => o.Item1.Flat().DistanceTo( at.Flat() ) < o.Item2 ) ) continue;
			if ( OpenSand( level, at ) is not { } floor ) continue;
			return at with { Y = floor };
		}
		return null;
	}

	/// <summary> The floor height under a spot (the canal floor in Atlantis, the sand elsewhere). </summary>
	public static float SandAt( Vector3 at ) => SeaTerrain.Area == SeaTerrain.Globe ? Atlantis.CanalFloorY : SeaTerrain.HeightAt( at );

	/// <summary> Open sand: the floor is the sand, nearly level round the puddle, nothing solid over it. </summary>
	static float? OpenSand( Node3D level, Vector3 at )
	{
		var sand = SandAt( at );
		var floor = Sculpt.FloorBelow( level, at with { Y = sand + 3f }, 6f );
		if ( MathF.Abs( floor - sand ) > 0.3f ) return null;
		if ( Trace.Ray( level, at with { Y = floor + 0.3f }, at with { Y = floor + 3f }, Layers.World | Layers.Plant ).Hit ) return null;
		var from = at with { Y = floor + 1.2f };
		if ( Trace.Sphere( level, 1.1f, from, from + Vector3.Up * 0.05f, Layers.World | Layers.Plant ).StartedSolid ) return null;
		if ( SeaTerrain.Area != SeaTerrain.Globe )
			for ( var k = 0; k < 8; k++ )
			{
				var a = k / 8f * MathF.Tau;
				if ( MathF.Abs( SeaTerrain.HeightAt( at + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * 2.4f ) - sand ) > 0.6f ) return null;
			}
		return floor;
	}

	// ---- The look ----

	static StandardMaterial3D metal, rim, band, goo, cap;

	static void Paints()
	{
		metal ??= Sculpt.Paint( new Color( 0.56f, 0.4f, 0.78f ), 0.45f, 0.15f );
		rim ??= Sculpt.Paint( new Color( 0.3f, 0.22f, 0.45f ), 0.5f, 0.2f );
		cap ??= Sculpt.Paint( new Color( 0.47f, 0.33f, 0.66f ), 0.45f, 0.15f );
		band ??= Sculpt.Glow( new Color( 0.45f, 1f, 0.3f ), 2.4f );
		goo ??= Sculpt.Glow( new Color( 0.4f, 1f, 0.25f ), 3f );
	}

	public override void _Ready()
	{
		Paints();
		const float length = 1.35f, radius = 0.46f;
		body = new Node3D { Name = "Drum" };
		AddChild( body );
		// Lying on its side, half sunk and rolled a little; or standing, tipped over a bit.
		if ( standing ) body.Transform = new Transform3D( new Basis( Vector3.Right, 0.18f ) * new Basis( Vector3.Forward, 0.12f ), Vector3.Up * (length * 0.5f - 0.08f) );
		else body.Transform = new Transform3D( new Basis( Vector3.Forward, MathF.PI * 0.5f - 0.1f ) * new Basis( Vector3.Up, 0.6f ), Vector3.Up * (radius - 0.1f) );
		var half = length * 0.5f;
		Sculpt.Limb( body, Vector3.Down * half, Vector3.Up * half, radius, radius, metal, "Body" );
		// Rolled rims at each end (2 cm proud of the ends: 5 mm, they flickered, #27) and two ribs, a glowing hazard band round the middle.
		foreach ( var s in new[] { -1f, 1f } ) Sculpt.Limb( body, Vector3.Up * s * (half - 0.05f), Vector3.Up * s * (half + 0.02f), radius * 1.07f, radius * 1.07f, rim, "Rim" );
		foreach ( var y in new[] { -0.3f, 0.3f } ) Sculpt.Limb( body, Vector3.Up * (y - 0.025f), Vector3.Up * (y + 0.025f), radius * 1.04f, radius * 1.04f, rim, "Rib" );
		Sculpt.Limb( body, Vector3.Up * -0.11f, Vector3.Up * 0.11f, radius * 1.015f, radius * 1.015f, band, "Band" );
		// The lids, a bung, and the alien mark (three glowing dots round an eye) on its side.
		Sculpt.Blob( body, Vector3.Up * half, new Vector3( radius * 1.9f, 0.08f, radius * 1.9f ), cap, null, "Lid" );
		Sculpt.Blob( body, Vector3.Down * half, new Vector3( radius * 1.9f, 0.08f, radius * 1.9f ), cap, null, "Lid" );
		Sculpt.Limb( body, new Vector3( 0.2f, half, 0.1f ), new Vector3( 0.2f, half + 0.06f, 0.1f ), 0.06f, 0.06f, rim, "Bung" );
		var side = new Vector3( 0f, 0.3f, 0f );
		for ( var k = 0; k < 3; k++ )
		{
			var a = k / 3f * MathF.Tau + 0.3f;
			var on = new Vector3( MathF.Cos( a ) * 0.13f, MathF.Sin( a ) * 0.13f + 0.02f, 0f );
			Sculpt.Blob( body, new Vector3( on.X, on.Y, radius * 1.0f ) + Vector3.Down * 0.02f, new Vector3( 0.09f, 0.09f, 0.04f ), goo, null, "Mark" );
		}
		Sculpt.Blob( body, new Vector3( 0f, 0.02f, radius * 1.01f ), new Vector3( 0.11f, 0.07f, 0.03f ), rim, null, "Mark Eye" );
		// The leak: a split in the side with goo welling out and running down to the sand.
		var split = new Vector3( radius * 0.95f, -0.25f, 0.1f );
		Sculpt.Blob( body, split, new Vector3( 0.06f, 0.22f, 0.12f ), goo, null, "Split" );
		var drip = body.Transform * split;
		Sculpt.Limb( this, drip, new Vector3( drip.X * 1.15f, 0.02f, drip.Z * 1.15f ), 0.06f, 0.11f, goo, "Leak" );
		var light = new OmniLight3D { Name = "Glow", LightColor = new Color( 0.45f, 1f, 0.35f ), LightEnergy = 0.6f, OmniRange = 3.5f, ShadowEnabled = false };
		AddChild( light );
		light.Position = Vector3.Up * 0.9f;

		// What shots hit.
		shell = new AlienBarrelShell { Name = "Shell", Barrel = this, CollisionLayer = Layers.Creature, CollisionMask = 0 };
		shell.AddChild( new CollisionShape3D { Shape = new CylinderShape3D { Radius = radius + 0.06f, Height = length + 0.08f } } );
		body.AddChild( shell );
	}

	/// <summary> A shot landed (this machine's): enough and it bursts. </summary>
	public void Hit( float damage, PlayerController shooter )
	{
		if ( burst ) return;
		hurt += damage;
		Fx.ImpactWorld( Centre, Vector3.Up );
		Sfx.Play( "mine_tink", Centre, 0.5f, Rng.Float( 0.55f, 0.7f ) );
		if ( hurt >= Toughness ) DoBurst( shooter, false );
	}

	/// <summary> Everyone: another machine burst this barrel. </summary>
	public static void BurstNet( int key, PlayerController by )
	{
		foreach ( var b in All ) if ( b.Key == key && !b.burst ) { b.DoBurst( by, true ); return; }
	}

	/// <summary>
	/// It bursts: a green blast and a splash of goo, the enemies round it hurt (once, where it started: a joiner's own
	/// shot asks the host), and a fresh, bigger puddle where it lay.
	/// </summary>
	public void DoBurst( PlayerController shooter, bool fromNet )
	{
		if ( burst ) return;
		if ( !fromNet && Net.Connected && shooter is not { IsRemote: true } ) Net.Instance?.SendBarrel( Key );
		burst = true;
		Bursts++;
		var at = Centre;
		shell.CollisionLayer = 0;
		var scene = GetTree().CurrentScene;
		AlienBlast.Spawn( scene, at, 1.7f );
		Sfx.Play( "barrel_burst", at, 1f, Rng.Float( 0.9f, 1.1f ) );
		Splash( scene, at );
		if ( !fromNet ) PlayerPerks.HurtCreatures( at, BurstRadius, BurstDamage, shooter );
		else if ( Net.IsHost ) { using var counts = NetCreatures.OwnerRuns( shooter ); PlayerPerks.HurtCreatures( at, BurstRadius, BurstDamage, shooter ); }
		// The old puddle goes; a fresh one, bigger and brighter, spreads where it lay.
		if ( Puddle is not null && IsInstanceValid( Puddle ) ) Puddle.QueueFree();
		Puddle = GooPuddle.Make( GetParent<Node3D>(), Floor, GooPuddle.FreshRadius, true );
		QueueFree();
	}

	/// <summary> Blobs of goo thrown out of the burst, falling and shrinking away. </summary>
	static void Splash( Node scene, Vector3 at )
	{
		Paints();
		for ( var k = 0; k < 14; k++ )
		{
			var blob = new MeshInstance3D { Name = "Goo", Mesh = GooPuddle.Blob, MaterialOverride = goo };
			scene.AddChild( blob );
			blob.GlobalPosition = at;
			var size = Rng.Float( 0.12f, 0.3f );
			blob.Scale = Vector3.One * size;
			var a = Rng.Float( 0f, MathF.Tau );
			var to = at + new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * Rng.Float( 1.5f, 4f );
			var tween = blob.CreateTween().SetParallel();
			tween.TweenProperty( blob, "global_position:x", to.X, 0.7f ).SetEase( Tween.EaseType.Out ).SetTrans( Tween.TransitionType.Quad );
			tween.TweenProperty( blob, "global_position:z", to.Z, 0.7f ).SetEase( Tween.EaseType.Out ).SetTrans( Tween.TransitionType.Quad );
			tween.TweenProperty( blob, "global_position:y", at.Y + Rng.Float( 0.6f, 1.6f ), 0.3f ).SetEase( Tween.EaseType.Out );
			tween.Chain().TweenProperty( blob, "global_position:y", SandAt( to ) + 0.05f, 0.4f ).SetEase( Tween.EaseType.In );
			tween.Chain().TweenProperty( blob, "scale", Vector3.Zero, 0.8f );
			tween.Chain().TweenCallback( Callable.From( blob.QueueFree ) );
		}
	}
}

/// <summary> The body of an alien barrel that shots hit (a glow bulb's kind of target: no blood). </summary>
public partial class AlienBarrelShell : GlowBulb
{
	public AlienBarrel Barrel;
	public override void ReceiveShot( float damage, Node3D hitPart, Vector3 direction, Vector3 position, Vector3 origin, Node attacker, bool scoreHit )
	{
		if ( IsDead || Barrel is null || !IsInstanceValid( Barrel ) ) return;
		Barrel.Hit( damage, attacker as PlayerController ?? (attacker as PlayerSurvivor)?.Controller );
	}
}

/// <summary>
/// A puddle of toxic alien goo on the sea floor, under a leaking barrel or left where one burst (bigger and brighter).
/// The host (or offline) mutates any mob that swims through it (<see cref="Mutation"/>).
/// </summary>
public partial class GooPuddle : Node3D
{
	public static readonly List<GooPuddle> All = new();
	public const float LeakRadius = 2.1f, FreshRadius = 3.4f;
	/// <summary> A mob this high over the goo or lower (m) is in it. </summary>
	public const float Reach = 3f;
	public float Radius;
	public bool Fresh;
	float check;

	public override void _EnterTree() => All.Add( this );
	public override void _ExitTree() => All.Remove( this );

	const string Code = @"shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
uniform vec4 goo : source_color = vec4( 0.4, 1.0, 0.25, 1.0 );
uniform float fresh = 0.0;
uniform float seed = 0.0;
void fragment()
{
	vec2 p = UV * 2.0 - 1.0;
	float r = length( p );
	float a = atan( p.y, p.x );
	float edge = 0.8 + 0.08 * sin( a * 5.0 + seed ) + 0.06 * sin( a * 9.0 - seed * 2.0 ) + 0.02 * sin( a * 3.0 + TIME * 0.7 );
	if ( r > edge ) discard;
	float swirl = sin( r * 16.0 - TIME * 1.8 + sin( a * 3.0 + TIME * 0.6 ) * 1.6 ) * 0.5 + 0.5;
	float core = 1.0 - r / edge;
	vec3 col = mix( goo.rgb * 0.45, goo.rgb * 1.35, swirl * 0.45 + core * 0.55 );
	col += vec3( 0.25, 0.1, 0.4 ) * smoothstep( 0.75, 1.0, r / edge );
	ALBEDO = col * ( 1.0 + fresh * 0.5 );
	ALPHA = smoothstep( edge, edge - 0.1, r ) * 0.92;
}";
	static readonly Shader PuddleShader = ShaderPrep.Shared( Code );
	static StandardMaterial3D bubble;
	public static readonly SphereMesh Blob = new() { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 4 };

	/// <summary> A puddle at a floor spot, the mesh laid over the sand. </summary>
	public static GooPuddle Make( Node3D level, Vector3 floor, float radius, bool fresh )
	{
		var puddle = new GooPuddle { Name = fresh ? "Fresh Goo" : "Goo Puddle", Radius = radius, Fresh = fresh };
		puddle.Position = level.ToLocal( floor );
		level.AddChild( puddle );
		return puddle;
	}

	readonly List<(MeshInstance3D Node, float Phase, Vector3 At)> bubbles = new();

	public override void _Ready()
	{
		// A grid over the sand (it follows the floor's rise and fall), drawn with the swirling goo shader.
		const int n = 10;
		var st = new SurfaceTool();
		st.Begin( Mesh.PrimitiveType.Triangles );
		var centre = GlobalPosition;
		for ( var i = 0; i <= n; i++ )
			for ( var j = 0; j <= n; j++ )
			{
				var u = i / (float)n;
				var v = j / (float)n;
				var local = new Vector3( (u * 2f - 1f) * Radius, 0f, (v * 2f - 1f) * Radius );
				local.Y = AlienBarrel.SandAt( centre + local ) - centre.Y + (Fresh ? 0.06f : 0.04f);
				st.SetUV( new Vector2( u, v ) );
				st.SetNormal( Vector3.Up );
				st.AddVertex( local );
			}
		for ( var i = 0; i < n; i++ )
			for ( var j = 0; j < n; j++ )
			{
				var a = i * (n + 1) + j;
				var b = a + n + 1;
				st.AddIndex( a ); st.AddIndex( b ); st.AddIndex( a + 1 );
				st.AddIndex( a + 1 ); st.AddIndex( b ); st.AddIndex( b + 1 );
			}
		var material = new ShaderMaterial { Shader = PuddleShader };
		material.SetShaderParameter( "fresh", Fresh ? 1f : 0f );
		material.SetShaderParameter( "seed", (centre.X * 0.37f + centre.Z * 0.71f) % 6.283f );
		AddChild( new MeshInstance3D { Name = "Goo", Mesh = st.Commit(), MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		AddChild( new OmniLight3D { Name = "Goo Glow", LightColor = new Color( 0.4f, 1f, 0.3f ), LightEnergy = Fresh ? 0.7f : 0.4f, OmniRange = Radius * 1.4f, ShadowEnabled = false, Position = Vector3.Up * 0.6f } );
		// Bubbles rising out of it.
		bubble ??= Sculpt.Glow( new Color( 0.55f, 1f, 0.45f ), 1.6f );
		var count = Fresh ? 7 : 4;
		for ( var k = 0; k < count; k++ )
		{
			var a = k * 2.399963f;
			var at = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ) * Radius * (0.2f + 0.5f * ((k * 0.618f) % 1f));
			at.Y = AlienBarrel.SandAt( centre + at ) - centre.Y;
			var node = new MeshInstance3D { Name = "Bubble", Mesh = Blob, MaterialOverride = bubble, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			AddChild( node );
			bubbles.Add( (node, k * 0.37f, at) );
		}
		if ( Fresh )
		{
			// It spreads out from the burst.
			Scale = new Vector3( 0.3f, 1f, 0.3f );
			CreateTween().TweenProperty( this, "scale", Vector3.One, 0.8f ).SetEase( Tween.EaseType.Out ).SetTrans( Tween.TransitionType.Cubic );
		}
	}

	float time;

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		time += dt;
		// Bubbles: up 1.6 m in 2.2 s, shrinking, then again from the goo.
		for ( var i = 0; i < bubbles.Count; i++ )
		{
			var (node, phase, at) = bubbles[i];
			var u = (time / 2.2f + phase) % 1f;
			node.Position = at + new Vector3( MathF.Sin( time * 2f + phase * 9f ) * 0.06f, u * 1.6f, 0f );
			node.Scale = Vector3.One * (0.12f * (1f - u * 0.7f));
		}
		// The goo: the host's (or offline) mobs that swim through it mutate. Joiners get it in the snapshots.
		if ( Net.IsClient ) return;
		check -= dt;
		if ( check > 0f ) return;
		check = 0.15f;
		var centre = GlobalPosition;
		var reach = Radius * Scale.X * 0.9f;
		var list = Creature.Everyone;
		for ( var i = list.Count - 1; i >= 0; i-- )
		{
			var c = list[i];
			if ( c.Mutated || c.IsDead || !c.IsEnemy ) continue;
			var p = c.GlobalPosition;
			if ( p.Y - centre.Y > Reach || p.Y < centre.Y - 1.5f ) continue;
			var dx = p.X - centre.X;
			var dz = p.Z - centre.Z;
			if ( dx * dx + dz * dz > reach * reach ) continue;
			Mutation.Apply( c );
		}
	}
}
