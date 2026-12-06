using Godot;

/// <summary>
/// A slick of the alien fuel the oil rays and King R. Rockefeller IV leak (issue #64, the no dumping theme): a black
/// puddle with a rainbow sheen laid over the floor. Standing in it slows a player; a spark (<see cref="FlintFireball"/>,
/// the scrape of a Flint Flick, a shock ring, the burning arena edge) lights it, and fire runs on to every slick touching
/// it (<see cref="SpreadDelay"/> a hop), so one flick lights a whole trail. A burning slick burns a player standing in it
/// (and sets them on fire), then is burnt off. Hard caps: <see cref="Max"/> slicks (the oldest unlit one goes first) and
/// <see cref="MaxBurning"/> on fire at once, each with a set life.
///
/// Online: every copy lays its own slicks from the same acts (the host's and the joiners' rays do the same things at
/// nearly the same spots); only the host (or offline) hurts and slows players, so the slicks need no messages.
/// </summary>
public partial class OilSlick : Node3D
{
	public static readonly List<OilSlick> All = new();
	public const int Max = 48, MaxBurning = 16;
	public const float BurnTime = 5f, BurnDps = 14f, SpreadDelay = 0.3f, FadeTime = 1f;

	/// <summary> Tests: slicks laid, lit, the most on fire at once and in all, hurts and slows dealt. </summary>
	public static int Spilled, Lit, PeakBurning, PeakCount, BurnHits, Slows;

	public float Radius;
	float life, age, burnLeft, burnedFor, grow, check, fade = 1f;
	bool burning, spread, burnt;
	Node3D owner;
	ShaderMaterial paint;
	OmniLight3D light;
	readonly List<DiverFlame> flames = new();

	// Per player (by instance id, never the node: a static node reference outlives the scene), the last burn and slow.
	static readonly Dictionary<ulong, double> lastHurt = new(), lastCurse = new(), lastSlow = new();

	public bool Burning => burning;
	public static int BurningCount { get { var n = 0; foreach ( var s in All ) if ( s.burning ) n++; return n; } }

	/// <summary> Lays a slick of `radius` at a floor spot near `at` for `life` seconds (it spreads out over `grow` s). </summary>
	public static OilSlick Spill( Node3D owner, Vector3 at, float radius, float life, float grow = 0.5f )
	{
		if ( owner is null || !IsInstanceValid( owner ) || owner.GetTree()?.CurrentScene is not Node3D scene ) return null;
		// The cap: the oldest unlit slick goes (the oldest of all if every one is burning).
		while ( All.Count >= Max )
		{
			OilSlick old = null;
			foreach ( var s in All ) if ( !s.burning ) { old = s; break; }
			old ??= All[0];
			All.Remove( old );
			old.QueueFree();
		}
		var floor = Floor( scene, at );
		var slick = new OilSlick { Name = "Oil Slick", Radius = radius, life = life, grow = grow, owner = owner };
		scene.AddChild( slick );
		slick.GlobalPosition = at with { Y = floor };
		Spilled++;
		PeakCount = Math.Max( PeakCount, All.Count );
		return slick;
	}

	/// <summary> The floor under a point: the sand, or a deck or rock if one is higher there. </summary>
	static float Floor( Node3D context, Vector3 at )
	{
		var sand = Sculpt.GroundAt( at );
		var below = Sculpt.FloorBelow( context, at + Vector3.Up * 1.5f, 8f );
		if ( sand == float.MinValue ) return below;
		return below > sand + 0.05f && below < at.Y + 1.5f ? below : sand;
	}

	/// <summary> Lights every slick within `reach` of `at` (sparks landing). How many caught. </summary>
	public static int IgniteNear( Vector3 at, float reach )
	{
		var n = 0;
		for ( var i = All.Count - 1; i >= 0; i-- )
		{
			var s = All[i];
			if ( s.burning || s.burnt ) continue;
			var d = (s.GlobalPosition - at).Flat().Length();
			if ( d < s.Radius * s.Scale.X + reach && MathF.Abs( s.GlobalPosition.Y - at.Y ) < 2.5f && s.Ignite() ) n++;
		}
		return n;
	}

	/// <summary> Lights slicks a ring crossed this frame (a ring from `inner` to `outer` round `centre`). </summary>
	public static void IgniteRing( Vector3 centre, float inner, float outer )
	{
		for ( var i = All.Count - 1; i >= 0; i-- )
		{
			var s = All[i];
			if ( s.burning || s.burnt ) continue;
			var d = (s.GlobalPosition - centre).Flat().Length();
			var r = s.Radius * s.Scale.X;
			if ( d + r > inner && d - r < outer ) s.Ignite();
		}
	}

	/// <summary> All slicks laid by `owner` go (it died). </summary>
	public static void ClearFrom( Node3D owner )
	{
		for ( var i = All.Count - 1; i >= 0; i-- ) if ( All[i].owner == owner ) All[i].Dry();
	}

	/// <summary> Sets it alight (false at the cap of burning slicks, or if it is already burnt). </summary>
	public bool Ignite()
	{
		if ( burning || burnt ) return false;
		if ( BurningCount >= MaxBurning ) return false;
		burning = true;
		burnLeft = BurnTime;
		burnedFor = 0f;
		Lit++;
		PeakBurning = Math.Max( PeakBurning, BurningCount );
		var count = Math.Clamp( (int)(Radius * 1.4f), 1, 4 );
		for ( var i = 0; i < count; i++ )
		{
			var off = i == 0 ? Vector3.Zero : new Vector3( MathF.Cos( i * 2.4f ), 0f, MathF.Sin( i * 2.4f ) ) * Radius * 0.55f;
			flames.Add( DiverFlame.On( this, off, 0.28f + Radius * 0.08f, 3, quiet: true ) );
		}
		light = new OmniLight3D { Name = "Oil Fire", LightColor = new Color( 1f, 0.55f, 0.18f ), LightEnergy = 1.4f, OmniRange = Radius * 2.2f + 1.5f, ShadowEnabled = false, Position = Vector3.Up * 0.6f };
		AddChild( light );
		paint?.SetShaderParameter( "burn", 1f );
		if ( Rng.Float() < 0.35f ) Sfx.Play( "oil_ignite", GlobalPosition + Vector3.Up * 0.3f, 0.7f, Rng.Float( 0.9f, 1.15f ) );
		return true;
	}

	/// <summary> Gone at once (its owner died, or a test clears the floor). </summary>
	public void Dry() { All.Remove( this ); QueueFree(); }

	public override void _EnterTree() { if ( !All.Contains( this ) ) All.Add( this ); }

	public override void _ExitTree()
	{
		All.Remove( this );
		if ( All.Count == 0 ) { lastHurt.Clear(); lastCurse.Clear(); lastSlow.Clear(); }
	}

	const string Code = @"shader_type spatial;
render_mode cull_disabled, depth_draw_never, blend_mix;
uniform float seed = 0.0;
uniform float burn = 0.0;
uniform float fade = 1.0;
float h2( vec2 p ) { return fract( sin( dot( p, vec2( 127.1, 311.7 ) ) ) * 43758.5453 ); }
float n2( vec2 p ) { vec2 i = floor( p ); vec2 f = fract( p ); f = f * f * (3.0 - 2.0 * f);
	return mix( mix( h2( i ), h2( i + vec2( 1, 0 ) ), f.x ), mix( h2( i + vec2( 0, 1 ) ), h2( i + vec2( 1, 1 ) ), f.x ), f.y ); }
void fragment()
{
	vec2 p = UV * 2.0 - 1.0;
	float r = length( p );
	float a = atan( p.y, p.x );
	float edge = 0.82 + 0.09 * sin( a * 4.0 + seed ) + 0.05 * sin( a * 7.0 - seed * 1.7 );
	if ( r > edge ) discard;
	// Black fuel with a thin film rainbow over it that shifts as you move and as it swirls.
	float film = n2( p * 2.2 + vec2( seed, TIME * 0.05 ) ) * 2.5 + r * 1.6 + dot( VIEW, NORMAL ) * 2.0;
	vec3 rainbow = 0.5 + 0.5 * cos( 6.2831 * ( film + vec3( 0.0, 0.33, 0.67 ) ) );
	float sheen = smoothstep( 0.25, 0.9, n2( p * 3.0 - vec2( TIME * 0.04, seed ) ) ) * 0.55;
	vec3 col = mix( vec3( 0.015, 0.014, 0.02 ), rainbow * 0.55, sheen );
	// Burning: the fuel glows through orange in cracks.
	float cracks = smoothstep( 0.55, 0.85, n2( p * 5.0 + vec2( 0.0, -TIME * 0.8 ) ) );
	col = mix( col, vec3( 0.12, 0.05, 0.02 ), burn * 0.6 );
	ALBEDO = col;
	EMISSION = vec3( 1.0, 0.42, 0.08 ) * cracks * burn * 1.6;
	ROUGHNESS = 0.08;
	METALLIC = 0.2;
	SPECULAR = 0.9;
	ALPHA = smoothstep( edge, edge - 0.12, r ) * 0.93 * fade;
}";
	static readonly Shader SlickShader = ShaderPrep.Shared( Code );

	public override void _Ready()
	{
		// A small grid over the floor (it follows the sand's rise and fall), drawn with the oil shader.
		const int n = 6;
		var st = new SurfaceTool();
		st.Begin( Mesh.PrimitiveType.Triangles );
		var centre = GlobalPosition;
		for ( var i = 0; i <= n; i++ )
			for ( var j = 0; j <= n; j++ )
			{
				var u = i / (float)n;
				var v = j / (float)n;
				var local = new Vector3( (u * 2f - 1f) * Radius, 0f, (v * 2f - 1f) * Radius );
				var sand = Sculpt.GroundAt( centre + local );
				local.Y = (sand == float.MinValue || MathF.Abs( sand - centre.Y ) > 0.6f ? 0f : sand - centre.Y) + 0.05f;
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
		paint = new ShaderMaterial { Shader = SlickShader };
		paint.SetShaderParameter( "seed", (centre.X * 0.37f + centre.Z * 0.71f) % 6.283f );
		paint.SetShaderParameter( "burn", burning ? 1f : 0f );
		paint.SetMeta( "no_caustics", true );
		AddChild( new MeshInstance3D { Name = "Oil", Mesh = st.Commit(), MaterialOverride = paint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		if ( grow > 0f )
		{
			Scale = new Vector3( 0.25f, 1f, 0.25f );
			CreateTween().TweenProperty( this, "scale", Vector3.One, grow ).SetEase( Tween.EaseType.Out ).SetTrans( Tween.TransitionType.Cubic );
		}
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		if ( burning )
		{
			burnedFor += dt;
			burnLeft -= dt;
			// Fire runs on to the slicks it touches.
			if ( !spread && burnedFor > SpreadDelay )
			{
				spread = true;
				var reach = Radius * Scale.X + 0.4f;
				for ( var i = All.Count - 1; i >= 0; i-- )
				{
					var s = All[i];
					if ( s == this || s.burning || s.burnt ) continue;
					if ( (s.GlobalPosition - GlobalPosition).Flat().Length() < reach + s.Radius * s.Scale.X && MathF.Abs( s.GlobalPosition.Y - GlobalPosition.Y ) < 1.5f ) s.Ignite();
				}
			}
			var k = MathX.Clamp( burnLeft / 0.8f, 0f, 1f );
			foreach ( var f in flames ) if ( IsInstanceValid( f ) ) f.Boost = k;
			if ( light is not null ) light.LightEnergy = 1.4f * k * (0.85f + 0.15f * MathF.Sin( age * 17f ));
			if ( burnLeft <= 0f )
			{
				// Burnt off: the flames go out and the char fades.
				burning = false;
				burnt = true;
				foreach ( var f in flames ) if ( IsInstanceValid( f ) ) f.QueueFree();
				flames.Clear();
				light?.QueueFree();
				light = null;
				life = age + FadeTime;
			}
		}
		if ( age > life && !burning )
		{
			fade -= dt / FadeTime;
			paint?.SetShaderParameter( "fade", MathF.Max( 0f, fade ) );
			if ( fade <= 0f ) { Dry(); return; }
		}
		if ( Net.IsClient ) return;
		check -= dt;
		if ( check > 0f ) return;
		check = 0.2f;
		Hazard( 0.2f );
	}

	/// <summary> The host (or offline): a player standing in it is slowed, or (on fire) burnt and set alight. </summary>
	void Hazard( float step )
	{
		if ( burnt || fade < 0.5f ) return;
		var centre = GlobalPosition;
		var reach = Radius * Scale.X * 0.9f;
		var now = Clock.Now;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var feet = p.RealPosition;
			var up = feet.Y - centre.Y;
			if ( up > 1.2f || up < -0.8f || (feet - centre).Flat().Length() > reach + c.BodyRadius * 0.5f ) continue;
			var id = p.GetInstanceId();
			if ( burning )
			{
				// One slick at a time hurts a player (overlapping fires don't stack).
				if ( lastHurt.TryGetValue( id, out var hurt ) && now - hurt < step * 0.9f ) continue;
				lastHurt[id] = now;
				BurnHits++;
				p.Health?.OnDamage( new DamageInfo { Damage = BurnDps * step, Attacker = IsInstanceValid( owner ) ? owner : null, Position = feet + Vector3.Up * 0.3f, Origin = centre } );
				if ( !lastCurse.TryGetValue( id, out var cursed ) || now - cursed > 1.5f ) { lastCurse[id] = now; p.Afflictions?.Cursed( PlayerAfflictions.Curse.Burn ); }
			}
			else if ( !lastSlow.TryGetValue( id, out var slowed ) || now - slowed > 0.3f )
			{
				lastSlow[id] = now;
				Slows++;
				p.Afflictions?.Cursed( PlayerAfflictions.Curse.Oil );
			}
		}
	}
}

/// <summary>
/// A Flint Flick (issue #64, replaces the zap): a fireball the ray flicks off the alien flint in its tail. A direct hit
/// hurts and sets the player on fire (the burn affliction); wherever it bursts its sparks light any slick there. On a
/// joiner's copy it does no damage.
/// </summary>
public partial class FlintFireball : Node3D
{
	public static readonly List<FlintFireball> All = new();
	/// <summary> Tests: fireballs flicked, direct hits. </summary>
	public static int Flicked, Hits;
	/// <summary> The ball and its hit reach over the original (playtest: x3 on both the ray's and the king's). </summary>
	public const float Grow = 3f;
	/// <summary> How far from its middle it hits a player's body (with `Grow`). </summary>
	public static float HitRadius( float size ) => 0.45f * MathF.Sqrt( size ) * Grow;
	Vector3 velocity;
	float damage, size, age;
	Node3D owner;
	OmniLight3D light;
	static StandardMaterial3D core;

	public static FlintFireball Flick( Node3D owner, Vector3 from, Vector3 velocity, float damage, float size )
	{
		if ( owner?.GetTree()?.CurrentScene is not Node3D scene ) return null;
		var f = new FlintFireball { Name = "Flint Fireball", velocity = velocity, damage = damage, size = size, owner = owner };
		scene.AddChild( f );
		f.GlobalPosition = from;
		Flicked++;
		FlintSparks.Burst( scene, from, velocity.Normalized(), (int)(8 * MathF.Sqrt( size )), size );
		Sfx.Play( "torch_roar", from, 0.9f, 1.4f / MathF.Sqrt( size ) );
		return f;
	}

	public override void _Ready()
	{
		All.Add( this );
		core ??= Sculpt.Glow( new Color( 1f, 0.6f, 0.15f ), 3.2f );
		Sculpt.Blob( this, Vector3.Zero, Vector3.One * 0.16f * size * Grow, core, name: "Fireball Core" );
		DiverFlame.On( this, Vector3.Down * 0.1f * size * Grow, 0.22f * size * Grow, 3, quiet: true );
		light = new OmniLight3D { LightColor = new Color( 1f, 0.55f, 0.2f ), LightEnergy = 2f, OmniRange = 3f * MathF.Sqrt( size * Grow ), ShadowEnabled = false };
		AddChild( light );
	}

	public override void _ExitTree() => All.Remove( this );

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		var from = GlobalPosition;
		velocity += Vector3.Down * 2.5f * dt;   // a slow arc through the water
		var to = from + velocity * dt;
		light.LightEnergy = 1.6f + 0.6f * MathF.Sin( age * 31f );
		// A player in its path.
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive || p.Controller is not { } c ) continue;
			var chest = p.RealPosition + Vector3.Up * 1f;
			var seg = to - from;
			var t = MathX.Clamp( (chest - from).Dot( seg ) / MathF.Max( seg.LengthSquared(), 1e-5f ), 0f, 1f );
			if ( chest.DistanceTo( from + seg * t ) > HitRadius( size ) + c.BodyRadius ) continue;
			if ( damage > 0f )
			{
				Hits++;
				p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = IsInstanceValid( owner ) ? owner : null, Position = chest, Origin = from } );
				p.Afflictions?.Cursed( PlayerAfflictions.Curse.Burn );
			}
			Burst( chest );
			return;
		}
		var hit = Trace.Ray( this, from, to, Layers.World );
		var sand = Sculpt.GroundAt( to );
		if ( hit.Hit ) { Burst( hit.HitPosition ); return; }
		if ( sand != float.MinValue && to.Y < sand + 0.05f ) { Burst( to with { Y = sand } ); return; }
		if ( age > 2.2f ) { Burst( to ); return; }
		GlobalPosition = to;
	}

	void Burst( Vector3 at )
	{
		var scene = GetTree().CurrentScene as Node3D;
		FlintSparks.Burst( scene, at, Vector3.Up, (int)(14 * MathF.Sqrt( size )), size );
		// The sparks fall round where it burst: any slick there catches.
		var floor = Sculpt.GroundAt( at );
		OilSlick.IgniteNear( floor != float.MinValue && at.Y - floor < 3f ? at with { Y = floor } : at, 1.2f * MathF.Sqrt( size * Grow ) );
		Sfx.Play( "hit_world", at, 0.7f, 1.6f );
		QueueFree();
	}
}

/// <summary> A shower of flint sparks: tiny bright bits that fly out, fall and go out in half a second. </summary>
public partial class FlintSparks : Node3D
{
	readonly List<(MeshInstance3D Node, Vector3 Velocity)> bits = new();
	float age;
	static StandardMaterial3D spark;
	static readonly SphereMesh Bit = new() { Radius = 0.5f, Height = 1f, RadialSegments = 4, Rings = 2 };

	public static void Burst( Node3D scene, Vector3 at, Vector3 dir, int count, float size = 1f )
	{
		if ( scene is null ) return;
		spark ??= Sculpt.Glow( new Color( 1f, 0.8f, 0.35f ), 4f );
		var s = new FlintSparks { Name = "Flint Sparks", TopLevel = true };
		scene.AddChild( s );
		s.GlobalPosition = at;
		count = Math.Clamp( count, 3, 40 );
		for ( var i = 0; i < count; i++ )
		{
			var node = new MeshInstance3D { Name = "Spark", Mesh = Bit, MaterialOverride = spark, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Scale = Vector3.One * 0.035f * MathF.Sqrt( size ) };
			s.AddChild( node );
			s.bits.Add( (node, (dir * 1.5f + Rng.InSphere( 1f ) * 2.5f) * MathF.Sqrt( size )) );
		}
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		if ( age > 0.55f ) { QueueFree(); return; }
		for ( var i = 0; i < bits.Count; i++ )
		{
			var (node, v) = bits[i];
			v += Vector3.Down * 6f * dt;
			node.Position += v * dt;
			node.Scale = Vector3.One * 0.035f * (1f - age / 0.55f + 0.2f);
			bits[i] = (node, v);
		}
	}
}
