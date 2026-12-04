using Godot;

/// <summary>
/// The ally spider's lure laser (user's ask: better animation, more impact). One shot, posed every frame by
/// <see cref="SeaSpider"/> from its laser timer (host and puppets alike):
/// charge (an orb swells on the lure bulb, a ring spins in tight, motes stream in, a faint aim line flickers),
/// fire (a thick beam with a white core and running energy, a muzzle flash, a hard light),
/// impact (<see cref="SpiderLaserImpact"/>: flash, shockwave ring, sparks, bubbles), then it thins out.
/// The beam stops at a wall (traced at the moment it fires).
/// </summary>
public partial class SpiderLaser : Node3D
{
	public const float Charge = 0.55f, Fire = 0.32f, Recover = 0.3f;
	public const float Total = Charge + Fire + Recover;

	// Additive glow, bright down the middle of a shape and soft at its edges, with energy running along it.
	internal static readonly Shader GlowShader = new()
	{
		Code = @"shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, shadows_disabled;
uniform vec4 tint : source_color = vec4(0.3, 1.0, 0.9, 1.0);
uniform float strength = 3.0;
uniform float hot = 0.0;
uniform float flow = 0.0;
uniform float fade = 1.0;
void fragment() {
	float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
	float body = pow(facing, mix(1.4, 4.0, hot));
	float ripple = 1.0;
	if (flow > 0.0) {
		float t = TIME * flow;
		ripple = 0.65 + 0.35 * sin(UV.y * 40.0 - t * 40.0);
		ripple += 0.6 * smoothstep(0.9, 1.0, sin(UV.y * 7.0 - t * 16.0));
	}
	vec3 col = mix(tint.rgb, vec3(1.0), hot * 0.85);
	ALBEDO = col * strength;
	ALPHA = clamp(body * ripple * fade, 0.0, 1.0);
}",
	};

	static readonly CylinderMesh Tube = new() { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 12, Rings = 1 };
	static readonly SphereMesh Ball = new() { Radius = 1f, Height = 2f, RadialSegments = 14, Rings = 7 };
	static readonly TorusMesh Ring = new() { InnerRadius = 0.82f, OuterRadius = 1f, Rings = 24, RingSegments = 6 };
	const int Motes = 7;

	Node3D owner;
	Color color;
	MeshInstance3D orb, ring, aimLine, sheath, core, flare;
	readonly MeshInstance3D[] motes = new MeshInstance3D[Motes];
	OmniLight3D light;
	bool fired;
	Vector3 end;
	float spin;

	public static ShaderMaterial Glow( Color c, float strength, float hot = 0f, float flow = 0f )
	{
		var m = new ShaderMaterial { Shader = GlowShader };
		m.SetShaderParameter( "tint", c );
		m.SetShaderParameter( "strength", strength );
		m.SetShaderParameter( "hot", hot );
		m.SetShaderParameter( "flow", flow );
		return m;
	}

	static MeshInstance3D Piece( Node parent, Mesh mesh, ShaderMaterial m )
	{
		var p = new MeshInstance3D { Mesh = mesh, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true, Visible = false };
		parent.AddChild( p );
		return p;
	}

	public static SpiderLaser Create( Node3D owner, Color color )
	{
		var root = (Engine.GetMainLoop() as SceneTree)?.CurrentScene;
		var fx = new SpiderLaser { Name = "Spider Laser", owner = owner, color = color };
		root?.AddChild( fx );
		fx.Build();
		Sfx.Play( Sfx.Pick( "ray_charge" ), owner.GlobalPosition, 0.75f, 1.25f );
		return fx;
	}

	void Build()
	{
		var bright = color.Lerp( Colors.White, 0.25f );
		orb = Piece( this, Ball, Glow( bright, 4f, 0.6f ) );
		ring = Piece( this, Ring, Glow( color, 3f ) );
		aimLine = Piece( this, Tube, Glow( color, 2f, 0f, 2f ) );
		sheath = Piece( this, Tube, Glow( color, 3.5f, 0f, 1f ) );
		core = Piece( this, Tube, Glow( color, 6f, 1f, 1f ) );
		flare = Piece( this, Ball, Glow( bright, 6f, 0.8f ) );
		for ( var i = 0; i < Motes; i++ ) motes[i] = Piece( this, Ball, Glow( bright, 4f, 0.5f ) );
		light = new OmniLight3D { LightColor = color.Lerp( Colors.White, 0.3f ), LightEnergy = 0f, OmniRange = 5f, ShadowEnabled = false, TopLevel = true };
		AddChild( light );
	}

	static void Fade( MeshInstance3D m, float fade ) => ((ShaderMaterial)m.MaterialOverride).SetShaderParameter( "fade", fade );

	/// <summary> A tube from a to b, this thick (m). </summary>
	static void Stretch( MeshInstance3D m, Vector3 a, Vector3 b, float radius )
	{
		var d = b - a;
		var length = d.Length();
		if ( length < 1e-4f || radius <= 1e-5f ) { m.Visible = false; return; }
		m.Visible = true;
		var basis = Shapes.LookAt( d ) * Basis.FromScale( new Vector3( radius, radius, length ) ) * new Basis( Vector3.Right, MathF.PI / 2f );
		m.GlobalTransform = new Transform3D( basis, a + d * 0.5f );
	}

	static void Place( MeshInstance3D m, Vector3 at, float radius, Basis? turn = null )
	{
		m.Visible = radius > 1e-5f;
		if ( m.Visible ) m.GlobalTransform = new Transform3D( (turn ?? Basis.Identity) * Basis.FromScale( Vector3.One * radius ), at );
	}

	static float Smooth( float x ) { x = Mathf.Clamp( x, 0f, 1f ); return x * x * (3f - 2f * x); }

	/// <summary> Poses the shot at time t since it began: from the lure bulb toward the aim point. </summary>
	public void Pose( Vector3 from, Vector3 aim, float t, float dt )
	{
		if ( t >= Total ) { QueueFree(); return; }
		var inch = U.In;
		spin += dt * (6f + 24f * Mathf.Clamp( t / Charge, 0f, 1f ));
		var dir = (aim - from).SafeNormal();
		if ( dir.LengthSquared() < 0.5f ) dir = Vector3.Forward;
		var facing = Shapes.LookAt( dir );
		var now = (float)Clock.Now;
		if ( t < Charge )
		{
			var k = t / Charge;
			var swell = Smooth( k );
			var flicker = 1f + 0.15f * MathF.Sin( now * 70f );
			Place( orb, from, (2f + 6f * swell) * inch * flicker );
			Fade( orb, 0.5f + 0.5f * swell );
			// The ring closes in on the orb as the shot builds, spinning faster.
			Place( ring, from + dir * 4f * inch, (22f - 15f * swell) * inch, facing * new Basis( Vector3.Right, MathF.PI / 2f ) * new Basis( Vector3.Up, spin ) );
			Fade( ring, Smooth( k * 3f ) * 0.9f );
			// Motes stream into the orb from all around.
			for ( var i = 0; i < Motes; i++ )
			{
				var u = (k * 2.2f + i / (float)Motes) % 1f;
				var a = i * 2.399f + now * 2f;
				var off = facing * new Vector3( MathF.Cos( a ), MathF.Sin( a ), -0.4f + 0.8f * (i % 2) ).Normalized();
				Place( motes[i], from + off * (34f * (1f - u * u)) * inch, (0.8f + 1.4f * u) * inch );
				Fade( motes[i], Smooth( u * 4f ) * (1f - Smooth( (u - 0.85f) * 6.6f )) );
			}
			// A faint, flickering aim line paints the target.
			var paint = Smooth( (k - 0.25f) * 2f ) * (MathF.Sin( now * 45f ) > -0.3f ? 1f : 0.3f);
			Stretch( aimLine, from, aim, 0.35f * inch );
			Fade( aimLine, 0.35f * paint );
			light.GlobalPosition = from;
			light.LightEnergy = 3.5f * swell;
			light.OmniRange = 3f + 2f * swell;
			sheath.Visible = core.Visible = flare.Visible = false;
			return;
		}
		aimLine.Visible = ring.Visible = false;
		foreach ( var m in motes ) m.Visible = false;
		if ( !fired ) FireNow( from, aim );
		var f = t - Charge;
		// Width: a fat snap as it fires, settling, then thinning away through the recover.
		var width = f < Fire ? 1f + 0.7f * MathF.Exp( -f * 22f ) + 0.08f * MathF.Sin( now * 90f ) : 1f - Smooth( (f - Fire) / Recover );
		var fade = f < Fire ? 1f : 1f - Smooth( (f - Fire) / Recover );
		Stretch( sheath, from, end, 5.5f * width * inch );
		Fade( sheath, 0.85f * fade );
		Stretch( core, from, end, 1.8f * width * inch );
		Fade( core, fade );
		// The muzzle: a flash that pops and settles into a hot bulb.
		var pop = 1f + 1.6f * MathF.Exp( -f * 14f );
		Place( orb, from, 8f * pop * width * inch );
		Fade( orb, fade );
		Place( flare, end, (7f + 3f * MathF.Sin( now * 50f )) * width * inch );
		Fade( flare, fade );
		light.GlobalPosition = from.Lerp( end, 0.35f );
		light.LightEnergy = (f < Fire ? 7f + 5f * MathF.Exp( -f * 12f ) : 7f) * fade;
		light.OmniRange = 7f;
	}

	void FireNow( Vector3 from, Vector3 aim )
	{
		fired = true;
		end = aim;
		var tr = Trace.Ray( owner, from, aim, Layers.World );
		if ( tr.Hit ) end = tr.HitPosition;
		Sfx.Play( Sfx.Pick( "ray_zap" ), from, 1f, 1.15f );
		Sfx.Play( Sfx.Pick( "eel_discharge" ), end, 0.8f, 1.3f );
		SpiderLaserImpact.Create( end, (end - from).SafeNormal(), color );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive ) continue;
			var d = (p.RealPosition - end).Length();
			if ( d < 9f ) p.Juice?.Shake( 0.35f * (1f - d / 9f) );
		}
	}
}

/// <summary> Where the spider's laser lands: a white flash, a shockwave ring, sparks thrown back, bubbles and a light. </summary>
public partial class SpiderLaserImpact : Node3D
{
	const float Life = 0.55f;
	const int Sparks = 12;
	static readonly BoxMesh Spark = new() { Size = Vector3.One };
	static readonly SphereMesh Ball = new() { Radius = 1f, Height = 2f, RadialSegments = 14, Rings = 7 };
	static readonly TorusMesh Ring = new() { InnerRadius = 0.86f, OuterRadius = 1f, Rings = 28, RingSegments = 6 };

	MeshInstance3D flash, wave;
	readonly MeshInstance3D[] sparks = new MeshInstance3D[Sparks];
	readonly Vector3[] velocity = new Vector3[Sparks];
	OmniLight3D light;
	Vector3 normal;
	float t;

	public static void Create( Vector3 at, Vector3 direction, Color color )
	{
		var root = (Engine.GetMainLoop() as SceneTree)?.CurrentScene;
		if ( root is null ) return;
		var fx = new SpiderLaserImpact { Name = "Spider Laser Impact", normal = -direction };
		root.AddChild( fx );
		fx.GlobalPosition = at;
		fx.Build( color );
		for ( var i = 0; i < 10; i++ ) WaterBubble.Create( at + Rng.InSphere( 0.25f ), Rng.Float( 0.2f, 0.6f ), Rng.Float( 0f, 0.1f ), Rng.Float( 0.5f, 1.1f ) );
	}

	MeshInstance3D Piece( Mesh mesh, ShaderMaterial m )
	{
		var p = new MeshInstance3D { Mesh = mesh, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
		AddChild( p );
		return p;
	}

	void Build( Color color )
	{
		var at = GlobalPosition;
		flash = Piece( Ball, SpiderLaser.Glow( color.Lerp( Colors.White, 0.5f ), 6f, 0.9f ) );
		wave = Piece( Ring, SpiderLaser.Glow( color, 4f ) );
		var spark = SpiderLaser.Glow( color.Lerp( Colors.White, 0.4f ), 5f, 0.3f );
		for ( var i = 0; i < Sparks; i++ )
		{
			sparks[i] = Piece( Spark, spark );
			velocity[i] = (normal * 1.1f + Rng.OnSphere() + Vector3.Up * 0.4f).SafeNormal() * Rng.Float( 4f, 9f );
			sparks[i].GlobalPosition = at;
		}
		light = new OmniLight3D { LightColor = color.Lerp( Colors.White, 0.4f ), LightEnergy = 10f, OmniRange = 6f, ShadowEnabled = false };
		AddChild( light );
		Pose( 0f );
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		t += dt;
		if ( t >= Life ) { QueueFree(); return; }
		for ( var i = 0; i < Sparks; i++ )
		{
			velocity[i] = velocity[i] * MathF.Exp( -4f * dt ) + Vector3.Down * 6f * dt;
			sparks[i].GlobalPosition += velocity[i] * dt;
		}
		Pose( dt );
	}

	void Pose( float dt )
	{
		var k = t / Life;
		var inch = U.In;
		var at = GlobalPosition;
		var flashK = Mathf.Clamp( t / 0.2f, 0f, 1f );
		flash.GlobalTransform = new Transform3D( Basis.FromScale( Vector3.One * (6f + 22f * MathF.Sqrt( flashK )) * inch ), at );
		((ShaderMaterial)flash.MaterialOverride).SetShaderParameter( "fade", 1f - flashK );
		flash.Visible = flashK < 1f;
		var ringBasis = Shapes.LookAt( normal ) * new Basis( Vector3.Right, MathF.PI / 2f );
		wave.GlobalTransform = new Transform3D( ringBasis * Basis.FromScale( Vector3.One * (8f + 42f * MathF.Sqrt( k )) * inch ), at + normal * 2f * inch );
		((ShaderMaterial)wave.MaterialOverride).SetShaderParameter( "fade", (1f - k) * (1f - k) );
		var sparkFade = 1f - k;
		((ShaderMaterial)sparks[0].MaterialOverride).SetShaderParameter( "fade", sparkFade );
		for ( var i = 0; i < Sparks; i++ )
		{
			var v = velocity[i];
			var speed = v.Length();
			if ( speed < 1e-3f ) continue;
			var stretch = MathF.Max( 1.5f, speed * 1.6f ) * inch;
			sparks[i].GlobalTransform = new Transform3D( Shapes.LookAt( v ) * Basis.FromScale( new Vector3( 0.6f * inch * sparkFade, 0.6f * inch * sparkFade, stretch ) ), sparks[i].GlobalPosition );
		}
		light.LightEnergy = 10f * (1f - k) * (1f - k);
	}
}
