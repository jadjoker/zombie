using Godot;

/// <summary>
/// What breaks open on the Deep Diver, made to fit underwater (user's ask: no fire under the sea). A <see cref="DiverVent"/> is
/// one of three: an electric short (a shorted lamp or fitting: arcs that crackle and jump, a flickering cold light, fizzing
/// bubbles), an air leak (a burst tank or hose: a roaring jet of air and bubbles), or hot metal (a torn plate glowing red-hot,
/// boiling the water off it). <see cref="DiverAirBurst"/> replaces the fireballs: a ball of air that blows out, wobbles and
/// rises. <see cref="DiverSlag"/> replaces the burning oil: hot slag on the sand that glows, boils and burns whoever stands in it.
/// </summary>
public partial class DiverVent : Node3D
{
	public enum Kind { Short, Air, Hot }

	Kind kind;
	float size, flare, beat;
	OmniLight3D light;
	// Short: the arc's segments, laid out again every flicker (made once, moved after).
	readonly List<MeshInstance3D> arcs = new();
	float nextArc;
	// Hot: the glowing patch.
	MeshInstance3D glow;
	StandardMaterial3D glowMat;
	static StandardMaterial3D arcMat;
	static CylinderMesh arcMesh;
	TimeSince sinceBubble;

	public static DiverVent On( Node3D parent, Vector3 local, float size, Kind kind, Vector3? outward = null )
	{
		var v = new DiverVent { Name = $"Diver {kind}", size = size, kind = kind };
		parent.AddChild( v );
		v.Position = local;
		// The parent's scale should not squash it.
		var s = parent.GlobalBasis.Scale;
		v.Scale = new Vector3( 1f / MathF.Max( 0.01f, s.X ), 1f / MathF.Max( 0.01f, s.Y ), 1f / MathF.Max( 0.01f, s.Z ) );
		var dir = (outward ?? (v.GlobalPosition - parent.GlobalPosition)).SafeNormal();
		if ( dir == Vector3.Zero ) dir = Vector3.Up;
		v.GlobalBasis = UpAlong( dir );
		switch ( kind )
		{
			case Kind.Short:
				arcMat ??= new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color( 0.75f, 0.95f, 1f ), EmissionEnabled = true, Emission = new Color( 0.5f, 0.85f, 1f ), EmissionEnergyMultiplier = 4f };
				arcMesh ??= new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 5, Rings = 1 };
				for ( var i = 0; i < 10; i++ )
				{
					var m = new MeshInstance3D { Name = "Arc", Mesh = arcMesh, MaterialOverride = arcMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
					v.AddChild( m );
					v.arcs.Add( m );
				}
				v.light = new OmniLight3D { LightColor = new Color( 0.55f, 0.8f, 1f ), LightEnergy = 0f, OmniRange = 3f * size, ShadowEnabled = false };
				Sfx.Play( "eel_discharge", v.GlobalPosition, 0.9f, 1.1f );
				break;
			case Kind.Air:
				v.light = null;
				Sfx.Play( "diver_hiss", v.GlobalPosition, 1.2f, 0.8f );
				break;
			default:
				v.glowMat = new StandardMaterial3D { AlbedoColor = new Color( 1f, 0.35f, 0.08f ), EmissionEnabled = true, Emission = new Color( 1f, 0.4f, 0.1f ), EmissionEnergyMultiplier = 2.5f, Roughness = 0.4f };
				// A torn split, not a disc: a dark scorched rim round a narrow glowing gash.
				var scorch = Sculpt.Paint( new Color( 0.1f, 0.07f, 0.06f ), 0.9f );
				SmoothKit.Ball( v, Vector3.Zero, new Vector3( size * 0.75f, size * 0.08f, size * 0.4f ), scorch, null, "Scorch" ).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
				v.glow = SmoothKit.Ball( v, Vector3.Up * 0.03f * size, new Vector3( size * 0.55f, size * 0.1f, size * 0.14f ), v.glowMat, Basis.FromEuler( new Vector3( 0f, Rng.Float( -0.4f, 0.4f ), 0f ) ), "Red Hot" );
				v.glow.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
				v.light = new OmniLight3D { LightColor = new Color( 1f, 0.45f, 0.15f ), LightEnergy = 0.6f * size, OmniRange = 2.2f * size, ShadowEnabled = false, Position = Vector3.Up * 0.4f * size };
				Sfx.Play( "fry_sizzle", v.GlobalPosition, 0.8f, 0.8f );
				break;
		}
		if ( v.light is not null ) v.AddChild( v.light );
		v.beat = Rng.Float( 0f, 10f );
		return v;
	}

	/// <summary> A big surge (the diver dying). </summary>
	public void Flare() => flare = 1f;

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		var t = (float)Clock.Now + beat;
		flare = MathF.Max( 0f, flare - dt * 0.5f );
		var big = 1f + flare;
		var up = GlobalBasis.Y.Normalized();
		switch ( kind )
		{
			case Kind.Short:
			{
				nextArc -= dt;
				if ( nextArc > 0f ) break;
				// Crackles in bursts: on for a flicker, off for a breath.
				var on = Rng.Float() < 0.55f + 0.4f * flare;
				nextArc = on ? Rng.Float( 0.04f, 0.09f ) : Rng.Float( 0.08f, 0.35f );
				foreach ( var a in arcs ) a.Visible = false;
				light.LightEnergy = on ? Rng.Float( 1.2f, 2.4f ) * size * big : 0f;
				if ( !on ) break;
				// Two jagged arcs jumping out from the break and back.
				var used = 0;
				for ( var k = 0; k < 2; k++ )
				{
					var end = GlobalPosition + (up * Rng.Float( 0.3f, 0.9f ) + Rng.InSphere( 0.8f )) * size * big;
					var from = GlobalPosition;
					for ( var s = 1; s <= 5 && used < arcs.Count; s++ )
					{
						var to = s == 5 ? end : GlobalPosition.Lerp( end, s / 5f ) + Rng.InSphere( 0.18f * size );
						Segment( arcs[used++], from, to, 0.035f * size );
						from = to;
					}
				}
				Sparkle( GlobalPosition, up, 3 );
				if ( Rng.Float() < 0.3f ) Sfx.Play( "eel_discharge", GlobalPosition, 0.35f, Rng.Float( 1.3f, 1.7f ) );
				break;
			}
			case Kind.Air:
				if ( sinceBubble < 0.05f ) break;
				sinceBubble = 0f;
				// A roaring jet of air: pale silt-white streaks blown out, and bubbles that boil up off it.
				var pulse = 0.7f + 0.3f * MathF.Sin( t * 9f );
				for ( var i = 0; i < 2; i++ )
					GpuFx.SandPuff( GlobalPosition + Rng.InSphere( 0.15f * size ), (up * Rng.Float( 6f, 10f ) * pulse + Rng.InSphere( 1.2f )) * big, new Color( 0.82f, 0.92f, 0.95f, 0.6f ), Rng.Float( 10f, 18f ) * size, Rng.Float( 0.5f, 0.9f ) );
				for ( var i = 0; i < 3; i++ )
					GpuFx.Bubble( GlobalPosition + up * Rng.Float( 0f, 2.2f ) * size * big + Rng.InSphere( 0.4f * size ), Rng.Float( 0.08f, 0.22f ) * MathF.Sqrt( size ), 0f, Rng.Float( 0.9f, 1.8f ) );
				break;
			default:
			{
				// Glows and dims like a coal in a draught; the water boils off it.
				var heat = 0.75f + 0.25f * MathF.Sin( t * 2.3f ) + 0.1f * MathF.Sin( t * 7.1f ) + flare;
				glowMat.EmissionEnergyMultiplier = 2.5f * heat;
				light.LightEnergy = 0.6f * size * heat;
				if ( sinceBubble < 0.08f ) break;
				sinceBubble = 0f;
				for ( var i = 0; i < 2; i++ )
					GpuFx.Bubble( GlobalPosition + up * 0.1f + Rng.InSphere( 0.45f * size ).Flat(), Rng.Float( 0.05f, 0.14f ), 0f, Rng.Float( 0.6f, 1.2f ) );
				if ( Rng.Float() < 0.4f ) GpuFx.SandPuff( GlobalPosition + up * 0.3f * size, Vector3.Up * Rng.Float( 1.5f, 2.5f ) + Rng.InSphere( 0.3f ), new Color( 0.75f, 0.8f, 0.82f, 0.35f ), Rng.Float( 8f, 14f ) * size, Rng.Float( 1.2f, 2f ) );
				break;
			}
		}
	}

	static Basis UpAlong( Vector3 along )
	{
		var y = along.Normalized();
		var x = y.Cross( MathF.Abs( y.Y ) < 0.95f ? Vector3.Up : Vector3.Right ).Normalized();
		return new Basis( x, y, x.Cross( y ) );
	}

	static void Segment( MeshInstance3D m, Vector3 a, Vector3 b, float radius )
	{
		var d = b - a;
		var len = d.Length();
		if ( len < 1e-4f ) { m.Visible = false; return; }
		m.Visible = true;
		var y = d / len;
		var x = y.Cross( MathF.Abs( y.Y ) < 0.95f ? Vector3.Up : Vector3.Right ).Normalized();
		var z = x.Cross( y );
		m.GlobalTransform = new Transform3D( new Basis( x * radius, y * len, z * radius ), (a + b) * 0.5f );
	}

	/// <summary> Bright blue-white sparks off a short (they flash out and die). </summary>
	public static void Sparkle( Vector3 at, Vector3 dir, int count )
	{
		for ( var i = 0; i < count; i++ )
			GooDroplet.Spawn( at, (dir + Rng.InSphere( 1f )).SafeNormal() * Rng.Float( 3f, 7f ), i % 2 == 0 ? new Color( 0.85f, 0.97f, 1f ) : new Color( 0.45f, 0.8f, 1f ), Rng.Float( 0.25f, 0.5f ), 0.35f );
	}
}

/// <summary> A ball of air blown out of the suit: clear wobbling shells that swell, rise and break into bubbles, a flash, a silt cloud. </summary>
public partial class DiverAirBurst : Node3D
{
	const string AirCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, fog_disabled, shadows_disabled;
instance uniform float life = 0.0;
instance uniform float seed = 0.0;
float h3( vec3 p ) { return fract( sin( dot( p, vec3( 127.1, 311.7, 74.7 ) ) ) * 43758.5453 ); }
float vnoise( vec3 p )
{
	vec3 i = floor( p ); vec3 f = fract( p ); f = f * f * (3.0 - 2.0 * f);
	return mix( mix( mix( h3( i ), h3( i + vec3(1,0,0) ), f.x ), mix( h3( i + vec3(0,1,0) ), h3( i + vec3(1,1,0) ), f.x ), f.y ),
	            mix( mix( h3( i + vec3(0,0,1) ), h3( i + vec3(1,0,1) ), f.x ), mix( h3( i + vec3(0,1,1) ), h3( i + vec3(1,1,1) ), f.x ), f.y ), f.z );
}
void vertex()
{
	float n = vnoise( VERTEX * 2.5 + seed + vec3( 0.0, -TIME * 2.0, 0.0 ) );
	VERTEX += NORMAL * (n - 0.5) * 0.25;
}
void fragment()
{
	// A bubble: clear in the middle, a bright rim, a highlight; fading as it breaks up.
	float rim = pow( 1.0 - clamp( dot( NORMAL, VIEW ), 0.0, 1.0 ), 2.5 );
	float fade = 1.0 - smoothstep( 0.5, 1.0, life );
	vec3 c = mix( vec3( 0.55, 0.85, 1.0 ), vec3( 1.0 ), rim );
	ALBEDO = c * (rim * 0.9 + 0.05) * fade;
	ALPHA = 1.0;
}";
	static ShaderMaterial mat;
	readonly List<(MeshInstance3D Shell, float Grow)> shells = new();
	float radius, life, delay, age;
	bool popped;
	OmniLight3D light;

	public static DiverAirBurst Spawn( Node parent, Vector3 at, float radius, float life, float delay = 0f )
	{
		mat ??= new ShaderMaterial { Shader = ShaderPrep.Shared( AirCode ) };
		var f = new DiverAirBurst { Name = "Diver Air Burst", radius = radius, life = life, delay = delay };
		parent.AddChild( f );
		f.GlobalPosition = at;
		var mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 24, Rings = 12 };
		for ( var i = 0; i < 3; i++ )
		{
			var shell = new MeshInstance3D { Name = "Air Shell", Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
			f.AddChild( shell );
			shell.Position = Rng.InSphere( radius * 0.3f );
			shell.SetInstanceShaderParameter( "seed", Rng.Float( 0f, 20f ) );
			f.shells.Add( (shell, Rng.Float( 0.45f, 0.8f )) );
		}
		f.light = new OmniLight3D { LightColor = new Color( 0.75f, 0.9f, 1f ), LightEnergy = 0f, OmniRange = radius * 3f, ShadowEnabled = false };
		f.AddChild( f.light );
		return f;
	}

	public override void _Process( double delta )
	{
		age += (float)delta;
		var t = (age - delay) / life;
		if ( t < 0f ) return;
		if ( t >= 1f ) { QueueFree(); return; }
		if ( !popped )
		{
			popped = true;
			Sfx.Play( "bubble_burst", GlobalPosition, 1.4f, 0.5f );
			for ( var i = 0; i < (int)(radius * 12f); i++ ) GpuFx.Bubble( GlobalPosition + Rng.InSphere( radius ), Rng.Float( 0.15f, 0.5f ), Rng.Float( 0f, 0.4f ), Rng.Float( 1.2f, 2.6f ) );
			for ( var i = 0; i < 16; i++ ) GpuFx.SandPuff( GlobalPosition, Rng.OnSphere() * Rng.Float( 6f, 12f ) * MathF.Sqrt( radius ), new Color( 0.7f, 0.78f, 0.8f, 0.5f ), Rng.Float( 30f, 60f ) * radius / 6f, Rng.Float( 1.2f, 2f ) );
		}
		var grow = 1f - MathF.Pow( 1f - t, 3f );
		foreach ( var (shell, g) in shells )
		{
			shell.Visible = true;
			shell.Scale = Vector3.One * MathF.Max( 0.05f, radius * g * (0.3f + 0.7f * grow) );
			shell.SetInstanceShaderParameter( "life", t );
		}
		// Air rises, fast.
		Position += Vector3.Up * radius * 1.2f * (float)delta;
		light.LightEnergy = 3f * (1f - t) * (1f - t) * MathF.Sqrt( radius );
		if ( Rng.Float() < 0.6f ) GpuFx.Bubble( GlobalPosition + Rng.OnSphere() * radius * grow * 0.7f, Rng.Float( 0.1f, 0.3f ), 0f, Rng.Float( 0.8f, 1.6f ) );
	}
}

/// <summary> Hot slag out of the burst tank on the sand: a glowing lump that boils the water and burns anyone standing in it. </summary>
public partial class DiverSlag : Node3D
{
	float life, left, radius, burn, tick;
	Node3D owner;
	StandardMaterial3D hot;
	OmniLight3D light;
	TimeSince sinceBubble;

	public static void Drop( Node parent, Vector3 at, float life, float radius, float burn, Node3D owner )
	{
		var s = new DiverSlag { Name = "Diver Slag", life = life, left = life, radius = radius, burn = burn, owner = owner };
		parent.AddChild( s );
		var floor = Sculpt.FloorBelow( s, at + Vector3.Up * 1f, 4f );
		s.GlobalPosition = new Vector3( at.X, floor + 0.05f, at.Z );
		s.hot = new StandardMaterial3D { AlbedoColor = new Color( 0.9f, 0.3f, 0.06f ), EmissionEnabled = true, Emission = new Color( 1f, 0.38f, 0.08f ), EmissionEnergyMultiplier = 2.2f, Roughness = 0.5f };
		var crust = Sculpt.Paint( new Color( 0.12f, 0.09f, 0.08f ), 0.9f );
		SmoothKit.Ball( s, Vector3.Up * 0.05f, new Vector3( radius * 0.9f, 0.18f, radius * 0.8f ), s.hot, null, "Slag" ).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		for ( var i = 0; i < 3; i++ )
			SmoothKit.Ball( s, Rng.InSphere( radius * 0.4f ).Flat() + Vector3.Up * 0.12f, new Vector3( radius * 0.35f, 0.12f, radius * 0.3f ), crust, null, "Crust" );
		s.light = new OmniLight3D { LightColor = new Color( 1f, 0.45f, 0.15f ), LightEnergy = 0.8f, OmniRange = radius * 2.5f, ShadowEnabled = false, Position = Vector3.Up * 0.5f };
		s.AddChild( s.light );
		Sfx.Play( "fry_sizzle", s.GlobalPosition, 0.5f, 1.1f );
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		left -= dt;
		if ( left <= 0f ) { QueueFree(); return; }
		var cool = MathF.Min( 1f, left / (life * 0.6f) );
		hot.EmissionEnergyMultiplier = 2.2f * cool * (0.85f + 0.15f * MathF.Sin( (float)Clock.Now * 3f + radius ));
		light.LightEnergy = 0.8f * cool;
		if ( sinceBubble > 0.15f / MathF.Max( 0.2f, cool ) )
		{
			sinceBubble = 0f;
			GpuFx.Bubble( GlobalPosition + Rng.InSphere( radius * 0.6f ).Flat() + Vector3.Up * 0.2f, Rng.Float( 0.05f, 0.15f ), 0f, Rng.Float( 0.7f, 1.3f ) );
		}
		if ( burn <= 0f ) return;
		tick += dt;
		if ( tick < 0.25f ) return;
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive ) continue;
			if ( (p.RealPosition - GlobalPosition).Flat().Length() > radius || MathF.Abs( p.RealPosition.Y - GlobalPosition.Y ) > 1.5f ) continue;
			p.Health?.OnDamage( new DamageInfo { Damage = burn * tick * cool, Attacker = IsInstanceValid( owner ) ? owner : null, Position = p.RealPosition + Vector3.Up * 0.3f, Origin = GlobalPosition } );
		}
		tick = 0f;
	}
}
