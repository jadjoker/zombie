using Godot;

/// <summary>
/// Goo splatted on the visor by close kills (user's ask 12/3: the old flat tinted stickers looked childish). One
/// full-screen shader draws every splat as a wet, see-through layer: a lobed splat with a thick heart and thrown specks,
/// two drips that run down the lens and end in a fat bead, the world bent and blurred through it, tinted by how thick it
/// is, a dark meniscus round the edge and a glossy highlight. It thins as it dries rather than fading. The splats lag
/// behind how you turn and move, then stick. Splats come from <see cref="PlayerAfflictions.Splattered"/>.
/// </summary>
public partial class LensGoo : ColorRect
{
	public const int Max = 24;
	const int Stride = 9;

	PlayerSurvivor player;
	ShaderMaterial material;
	readonly float[] data = new float[Max * Stride];
	readonly Dictionary<float, (Vector2 Offset, Vector2 Velocity)> motion = new();
	readonly HashSet<float> alive = new();
	readonly List<float> gone = new();
	Angles lastEye;
	bool hasLastEye;
	int lastCount = -1;

	public static LensGoo Create( PlayerSurvivor player )
	{
		var goo = new LensGoo { player = player, Name = "Lens Goo", MouseFilter = MouseFilterEnum.Ignore, Color = Colors.White, Visible = false };
		goo.SetAnchorsPreset( LayoutPreset.FullRect );
		return goo;
	}

	public override void _Ready()
	{
		material = new ShaderMaterial { Shader = ShaderPrep.Shared( Code ) };
		Material = material;
	}

	static float Key( PlayerAfflictions.ScreenDrip d ) => d.Born * 1000f + d.X;

	public override void _Process( double delta )
	{
		var afflictions = player?.Afflictions;
		var count = afflictions is null || DevFlags.HideHud || PlayerSurvivor.LocalDead ? 0 : Math.Min( afflictions.Drips.Count, Max );
		Visible = count > 0;
		if ( count == 0 )
		{
			motion.Clear();
			hasLastEye = false;
			if ( lastCount != 0 ) material.SetShaderParameter( "count", 0 );
			lastCount = 0;
			return;
		}
		Move( afflictions, (float)delta );

		var now = (float)Clock.Now;
		var scale = Size.Y / 1080f;   // drip sizes are 1080p px
		var drips = afflictions.Drips;
		var first = drips.Count - count;
		for ( var i = 0; i < count; i++ )
		{
			var drip = drips[first + i];
			var moved = motion.TryGetValue( Key( drip ), out var m ) ? m.Offset : Vector2.Zero;
			var o = i * Stride;
			data[o] = drip.X / 100f * Size.X + moved.X;
			data[o + 1] = drip.Y / 100f * Size.Y + moved.Y;
			data[o + 2] = drip.Size * 0.75f * scale;
			data[o + 3] = now - drip.Born;
			data[o + 4] = drip.Color.R;
			data[o + 5] = drip.Color.G;
			data[o + 6] = drip.Color.B;
			data[o + 7] = drip.Slide / 100f * Size.Y;   // how fast its drips run (px/s)
			data[o + 8] = Key( drip ) % 97f * 0.1031f;   // its shape: fixed while it slides about
		}
		material.SetShaderParameter( "drops", data );
		material.SetShaderParameter( "count", count );
		material.SetShaderParameter( "view", Size );
		material.SetShaderParameter( "life", PlayerAfflictions.DripLife );
		lastCount = count;
	}

	/// <summary> The goo lags behind how you turn and move: turning drags it the other way, moving sideways or up pushes it opposite, rushing forward spreads it out. </summary>
	void Move( PlayerAfflictions afflictions, float dt )
	{
		var controller = player?.Controller;
		if ( controller is null || dt <= 0f ) return;
		var eye = controller.EyeAngles;
		var yawRate = hasLastEye ? Mathf.Wrap( eye.Yaw - lastEye.Yaw, -180f, 180f ) / dt : 0f;      // + turning left
		var pitchRate = hasLastEye ? (eye.Pitch - lastEye.Pitch) / dt : 0f;                           // + looking down
		lastEye = eye; hasLastEye = true;
		// How we move, in the camera's frame (m/s): the dive moves us by script, not by velocity.
		var velocity = DockHouse.Diving ? DockHouse.DiveVelocity * U.In : controller.Velocity;
		var basis = controller.Camera.GlobalBasis;
		var right = velocity.Dot( basis.X );
		var up = velocity.Dot( basis.Y );
		var forward = velocity.Dot( -basis.Z );
		var scale = Size.Y / 1080f;
		var center = Size * 0.5f;

		alive.Clear();
		foreach ( var drip in afflictions.Drips )
		{
			var key = Key( drip );
			alive.Add( key );
			var (offset, vel) = motion.TryGetValue( key, out var m ) ? m : (Vector2.Zero, Vector2.Zero);
			var at = new Vector2( drip.X / 100f * Size.X, drip.Y / 100f * Size.Y ) + offset;
			var accel = new Vector2( yawRate * 2.2f, -pitchRate * 2.2f ) * scale
				+ new Vector2( -right, up ) * 26f * scale
				+ (at - center).Normalized() * MathF.Max( 0f, forward ) * 9f * scale;
			vel += accel * dt;
			vel *= MathF.Exp( -5f * dt );   // thick: it creeps, then sticks
			offset += vel * dt;
			offset = offset.LimitLength( 220f * scale );
			motion[key] = (offset, vel);
		}
		gone.Clear();
		foreach ( var key in motion.Keys ) if ( !alive.Contains( key ) ) gone.Add( key );
		foreach ( var key in gone ) motion.Remove( key );
	}

	const string Code = @"
shader_type canvas_item;
render_mode unshaded;
uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;
uniform vec2 view = vec2(1920.0, 1080.0);
uniform int count = 0;
uniform float life = 2.6;
// Per splat: x, y, radius (px), age (s), goo r, g, b, run speed (px/s), shape seed.
uniform float drops[216];

float h1(float n) { return fract(sin(n) * 43758.5453); }
// A soft dome: 1 at the middle, 0 at radius r.
float dome(vec2 d, float r) { return max(0.0, 1.0 - dot(d, d) / (r * r)); }
// A splat's ragged outline: the radius wobbles with the angle.
float lobes(float a, float s) {
	return 1.0 + 0.17 * sin(3.0 * a + s * 6.1) + 0.11 * sin(5.0 * a + s * 11.7) + 0.07 * sin(8.0 * a + s * 3.3) + 0.05 * sin(13.0 * a + s * 17.0);
}

void fragment() {
	vec2 p = UV * view;
	float h = 0.0;
	vec3 tint = vec3(0.0);
	for (int i = 0; i < 24; i++) {
		if (i >= count) break;
		int o = i * 9;
		vec2 at = vec2(drops[o], drops[o + 1]);
		float r = drops[o + 2];
		float age = drops[o + 3];
		vec3 colour = vec3(drops[o + 4], drops[o + 5], drops[o + 6]);
		float s = drops[o + 8];
		float run = max(0.0, age - 0.18) * drops[o + 7] * 0.7;   // how far its drips have run (px)
		at.y += run * 0.12;                                      // the splat sags a little
		vec2 d = p - at;
		if (abs(d.x) > r * 2.0 || d.y < -r * 2.0 || d.y > r * 2.0 + run * 1.3) continue;
		float pop = clamp(age / 0.07, 0.55, 1.0);
		float rr = r * pop;
		float dry = clamp(1.0 - (age - 0.6) / max(life - 0.6, 0.01), 0.0, 1.0);
		// The splat, ragged, with a thick heart off to one side.
		float m = dome(d, rr * lobes(atan(d.y, d.x + 0.0001), s));
		m += 0.6 * dome(d - (vec2(h1(s + 1.0), h1(s + 2.0)) - 0.5) * rr * 0.5, rr * 0.55);
		// Specks thrown out round it.
		for (int k = 0; k < 5; k++) {
			float fk = float(k);
			float an = h1(s * 3.0 + fk) * 6.2832;
			vec2 c = vec2(cos(an), sin(an)) * rr * (1.1 + 0.7 * h1(s * 5.0 + fk));
			m += dome(d - c, rr * (0.06 + 0.1 * h1(s * 9.0 + fk)));
		}
		// Two drips running down the lens: a thinning line ending in a fat bead.
		for (int k = 0; k < 2; k++) {
			float fk = float(k);
			float x0 = (h1(s * 13.0 + fk) - 0.5) * rr * 1.1;
			float len = run * (0.6 + 0.6 * h1(s * 17.0 + fk));
			float w = rr * (0.09 + 0.07 * h1(s * 19.0 + fk));
			float y0 = rr * 0.35;
			float t = clamp((d.y - y0) / max(len, 0.001), 0.0, 1.0);
			float wob = sin(t * 3.0 + s) * w * 0.6;
			m += dome(d - vec2(x0 + wob, y0 + t * len), w * mix(1.0, 0.6, t));
			m += 0.9 * dome(d - vec2(x0 + sin(3.0 + s) * w * 0.6, y0 + len), w * 1.5 * min(1.0, len / max(w, 0.001)));
		}
		m *= dry;   // drying thins it
		h += m;
		tint += colour * m;
	}
	// The surface: its slope in screen px (y down), steeper at the edges (before the discard, which spoils slopes).
	vec2 g = vec2(dFdx(h) / dFdx(p.x), dFdy(h) / dFdy(p.y)) * 24.0 * view.y / 1080.0;
	if (h < 0.002) discard;
	vec3 goo = tint / h;
	float cover = smoothstep(0.02, 0.1, h);
	float thick = min(h, 1.6);
	vec3 n = normalize(vec3(-g, 1.0));
	// The world through it: bent by the surface, blurred and darkened where it is thick, tinted by the goo.
	vec3 seen = textureLod(screen, SCREEN_UV - n.xy * 0.03, 1.0 + 2.0 * thick).rgb;
	float absorb = clamp(0.3 + 0.7 * thick, 0.0, 1.0);
	vec3 col = seen * mix(vec3(1.0), goo, absorb) * (1.0 - 0.3 * thick) + goo * 0.18 * thick;
	// The meniscus: a dark rim where it thins to the edge.
	col *= 1.0 - 0.5 * (1.0 - smoothstep(0.03, 0.3, h));
	// Wet gloss: a sharp highlight from above left and a soft sheen.
	vec3 l = normalize(vec3(-0.45, -0.6, 0.65));
	float spec = pow(max(dot(reflect(-l, n), vec3(0.0, 0.0, 1.0)), 0.0), 48.0);
	float sheen = pow(max(dot(n, l), 0.0), 4.0);
	col += vec3(1.0) * spec * 0.85 + goo * sheen * 0.12;
	COLOR = vec4(col, cover);
}";
}
