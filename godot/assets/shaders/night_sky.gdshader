// The sky over the dock (user's ask: a well made skybox): a deep night with two layers of stars, a galaxy band with
// dark dust lanes, a faint aurora low on one side, a ringed gas giant and a moon where the level's light comes from.
// Underwater (camera under surface_y) it is the level's murk gradient (the same maths as Godot's procedural sky)
// with the view up to the surface, rays and far ridges on it (under()).
// No TIME, so the reflection map only rebuilds when a setting changes.
shader_type sky;

uniform vec3 murk_top = vec3(0.3, 0.5, 0.6);
uniform vec3 murk_horizon = vec3(0.1, 0.3, 0.4);
uniform vec3 murk_ground = vec3(0.08, 0.24, 0.32);
uniform vec3 murk_bottom = vec3(0.02, 0.07, 0.1);
uniform float murk_curve = 0.25;
uniform float surface_y = 812.8;
// The horizon blends into the level's haze.
uniform vec3 haze = vec3(0.06, 0.12, 0.16);
uniform vec3 planet_dir = vec3(-0.78, 0.19, 0.58);
uniform float planet_radius = 0.06;   // half the old 0.12 (user's ask)

float hash13(vec3 p) {
	uvec3 q = uvec3(ivec3(floor(p)) + ivec3(100000));
	q *= uvec3(1597334673u, 3812015801u, 2798796415u);
	uint n = (q.x ^ q.y ^ q.z) * 1597334673u;
	return float(n) * (1.0 / 4294967295.0);
}

float noise3(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = mix(mix(hash13(i), hash13(i + vec3(1, 0, 0)), f.x), mix(hash13(i + vec3(0, 1, 0)), hash13(i + vec3(1, 1, 0)), f.x), f.y);
	float b = mix(mix(hash13(i + vec3(0, 0, 1)), hash13(i + vec3(1, 0, 1)), f.x), mix(hash13(i + vec3(0, 1, 1)), hash13(i + vec3(1, 1, 1)), f.x), f.y);
	return mix(a, b, f.z);
}

float fbm(vec3 p) {
	float s = 0.0, a = 0.5;
	for (int i = 0; i < 5; i++) { s += noise3(p) * a; p = p * 2.03 + vec3(1.7, 9.2, 3.1); a *= 0.5; }
	return s;
}

// One layer of stars: a star in some cells of a grid round the sky, a round soft dot, a few brighter than the rest.
vec3 stars(vec3 d, float scale, float density, float size, float bright) {
	vec3 p = d * scale;
	vec3 c = floor(p);
	if (hash13(c) > density) return vec3(0.0);
	vec3 at = normalize(c + vec3(hash13(c + 11.0), hash13(c + 23.0), hash13(c + 37.0)) * 0.5 + 0.25) * scale;
	float k = smoothstep(size, 0.0, length(p - at));
	float b = 0.25 + pow(hash13(c + 51.0), 5.0) * bright;
	float temp = hash13(c + 73.0);
	vec3 tint = temp < 0.3 ? vec3(0.75, 0.85, 1.25) : temp > 0.85 ? vec3(1.25, 0.9, 0.7) : vec3(1.0);
	return tint * k * k * b;
}

vec3 murk(vec3 d) {
	float v = acos(clamp(d.y, -1.0, 1.0));
	if (d.y >= 0.0) {
		float c = 1.0 - v / (PI * 0.5);
		return mix(murk_horizon, murk_top, clamp(1.0 - pow(1.0 - c, 1.0 / murk_curve), 0.0, 1.0));
	}
	float c = (v - PI * 0.5) / (PI * 0.5);
	return mix(murk_ground, murk_bottom, clamp(1.0 - pow(1.0 - c, 1.0 / 0.02), 0.0, 1.0));
}

// Underwater (user's ask: a skybox down here too): what lies past the fog. The surface overhead as a bright rippled
// window (Snell's window, about 49 degrees round straight up) with the moon smeared in it and a bright rim, a dark
// mirror outside it, light rays fanning down, two ranges of ridges and spires on the horizon, a dark deep with a few
// glowing specks. All on top of the level's murk gradient, so the colours stay the level's own.
vec3 under(vec3 d, vec3 light, bool lit) {
	vec3 base = murk(d);
	float up = d.y;
	float az = atan(d.x, d.z);
	vec3 col = base;
	// Outside the window the surface is a mirror of the dark below.
	col *= mix(1.0, 0.8, smoothstep(0.1, 0.6, up));
	// Light rays fanning down from the surface, fading toward the horizon.
	float rays = pow(noise3(vec3(az * 9.0, 0.0, 2.0)), 3.0) + 0.6 * pow(noise3(vec3(az * 23.0, 0.0, 5.0)), 3.0);
	col += mix(murk_top, vec3(0.7, 0.95, 1.0), 0.3) * rays * smoothstep(0.02, 0.6, up) * 0.35;
	// The window: the sky through rippling water, brightest in the middle, a bright rim where it bends hardest.
	float win = smoothstep(0.63, 0.69, up);
	vec2 q = d.xz / max(up, 0.3) * 2.5;
	float rip = fbm(vec3(q, 0.5)) + fbm(vec3(q * 3.1, 2.0)) * 0.4;
	vec3 surf = mix(murk_top * 1.1, vec3(0.6, 0.88, 1.0), 0.25) * (0.3 + rip * rip * 1.4) * (0.75 + up * 0.4);
	if (lit) {
		vec3 L = normalize(vec3(light.x * 0.7, max(light.y, 0.25) * 1.2, light.z * 0.7));
		float s = max(dot(d, L), 0.0);
		surf += vec3(1.0, 0.97, 0.9) * (pow(s, 90.0) * (1.2 + rip) + pow(s, 10.0) * 0.25);
	}
	col = mix(col, surf, win);
	col += mix(murk_top, vec3(0.8, 1.0, 1.0), 0.4) * exp(-pow((up - 0.665) / 0.02, 2.0)) * 0.3;
	// Ridges far off on the horizon: a hazy far range and a darker near one, spires and kelp spikes along them.
	for (int k = 0; k < 2; k++) {
		float fk = float(k);
		float ridge = 0.02 + fbm(vec3(az * (1.4 + fk), fk * 7.0, 1.0)) * (0.16 + fk * 0.06);
		ridge += pow(noise3(vec3(az * (11.0 + fk * 9.0), fk, 3.0)), 7.0) * (0.22 + fk * 0.1);
		float hill = smoothstep(ridge + 0.006, ridge - 0.006, up) * step(-0.25, up);
		vec3 shade = mix(base, murk_bottom, 0.35 + fk * 0.3);
		col = mix(col, shade, hill * (0.55 + fk * 0.25));
	}
	// A purple-teal glow along the horizon, the alien water's own colours.
	col += vec3(0.07, 0.02, 0.11) * exp(-abs(up) * 9.0);
	// The deep below: darker, with a few faint glowing specks drifting in it.
	if (up < 0.0) {
		col = mix(col, murk_bottom * 0.45, smoothstep(0.0, 0.6, -up));
		col += stars(d, 160.0, 0.04, 0.35, 2.0) * vec3(0.3, 0.8, 0.95) * smoothstep(0.08, 0.5, -up) * 0.45;
	}
	return col;
}

vec3 night(vec3 d, vec3 light, bool moon) {
	float up = max(d.y, 0.0);
	vec3 horizon = mix(vec3(0.045, 0.07, 0.12), haze, 0.45);
	vec3 col = mix(horizon, vec3(0.012, 0.018, 0.055), smoothstep(0.0, 0.3, up));
	col = mix(col, vec3(0.004, 0.005, 0.02), smoothstep(0.25, 0.95, up));
	if (d.y < 0.0) return mix(horizon, horizon * 0.3, smoothstep(0.0, 0.25, -d.y));

	// The galaxy: a soft band across the sky, clumpy, crossed by dark dust lanes.
	vec3 gn = normalize(vec3(0.42, 0.5, -0.76));
	float g = dot(d, gn);
	float band = exp(-g * g * 18.0);
	float clump = fbm(d * 3.2);
	float lanes = smoothstep(0.42, 0.62, fbm(d * 6.5 + 4.0)) * exp(-g * g * 60.0);
	vec3 milky = mix(vec3(0.11, 0.07, 0.2), vec3(0.07, 0.15, 0.22), fbm(d * 1.6 + 9.0));
	col += milky * band * (0.25 + clump * 1.1) * (1.0 - lanes * 0.85);
	float rich = band * (0.6 + clump);

	// An aurora low over one side: teal curtains with violet tops, swaying in height along the horizon.
	float az = atan(d.x, d.z);
	float side = smoothstep(0.2, 1.0, cos(az - 2.3));
	float sway = fbm(vec3(az * 2.2, 0.0, 3.3));
	float rays = 0.55 + 0.45 * noise3(vec3(az * 42.0, 0.5, 1.0));
	float h = up / (0.12 + sway * 0.22);
	float curtain = smoothstep(0.0, 0.15, h) * exp(-h * 2.2) * rays * side;
	col += mix(vec3(0.02, 0.32, 0.3), vec3(0.22, 0.06, 0.32), smoothstep(0.3, 1.2, h)) * curtain * 0.55;

	// Stars: a dense faint layer (thicker in the galaxy) and a few bright ones, dimmed near the horizon.
	vec3 s = stars(d, 320.0, 0.05 + rich * 0.12, 0.5, 2.0) * 0.6 + stars(d, 110.0, 0.035, 0.28, 6.0);
	float extinct = smoothstep(0.0, 0.18, up);

	// The gas giant, banded purple and amber, lit from behind into a thick crescent, a rim of atmosphere, and rings.
	vec3 P = normalize(planet_dir);
	vec3 T = normalize(cross(P, vec3(0.0, 1.0, 0.0)));
	vec3 B = cross(T, P);
	float r = planet_radius;
	float x = dot(d, T) / r, y = dot(d, B) / r;
	float rr = x * x + y * y;
	vec3 axis = normalize(B * 0.78 + T * 0.32 - P * 0.55);
	vec3 sunward = normalize(T * 0.85 + B * 0.2 + P * 0.55);
	float front = dot(d, P);
	float disc = front > 0.0 ? smoothstep(1.0, 0.97, rr) : 0.0;
	vec3 body = vec3(0.0);
	if (disc > 0.0) {
		vec3 n = normalize(x * T + y * B - sqrt(max(1.0 - rr, 0.0)) * P);
		float lat = dot(n, axis);
		float bands = sin(lat * 19.0 + fbm(n * 3.0) * 4.0) * 0.5 + 0.5;
		vec3 surf = mix(vec3(0.42, 0.22, 0.55), vec3(0.85, 0.52, 0.32), bands);
		surf = mix(surf, vec3(0.95, 0.85, 0.7), smoothstep(0.75, 0.95, fbm(n * 7.0)) * 0.5);
		float lit = smoothstep(-0.05, 0.35, dot(n, sunward));
		float limb = pow(1.0 - sqrt(max(1.0 - rr, 0.0)), 3.0);
		body = surf * (lit * 1.1 + 0.03) + vec3(0.35, 0.55, 1.0) * limb * lit * 0.8;
	}
	float halo = front > 0.0 && rr > 1.0 ? exp(-(sqrt(rr) - 1.0) * 9.0) * smoothstep(-0.4, 0.8, dot(normalize(x * T + y * B), normalize(T))) : 0.0;
	col += vec3(0.25, 0.4, 0.9) * halo * 0.18;
	col = mix(col + s * extinct, body, disc);
	// Rings: where the view ray crosses the ring plane through the planet, behind it hidden by the disc.
	float denom = dot(d, axis);
	if (abs(denom) > 0.0005 && front > 0.0) {
		float t = dot(P, axis) / denom;
		if (t > 0.0) {
			float rho = length(d * t - P) / r;
			float ring = smoothstep(1.35, 1.42, rho) * (1.0 - smoothstep(2.25, 2.4, rho));
			ring *= 0.45 + 0.55 * (sin(rho * 38.0) * 0.5 + 0.5) * (1.0 - smoothstep(1.78, 1.84, rho) * (1.0 - smoothstep(1.86, 1.92, rho)));
			float behind_planet = disc > 0.0 && t > 1.0 - sqrt(max(1.0 - rr, 0.0)) * r ? 1.0 : 0.0;
			col = mix(col, vec3(0.8, 0.7, 0.6) * 0.75, ring * 0.75 * (1.0 - behind_planet));
		}
	}

	// The moon, where the level's light comes from: a pale cratered disc and a soft halo.
	if (moon) {
		vec3 L = normalize(light);
		vec3 mt = normalize(cross(L, vec3(0.0, 1.0, 0.0)));
		vec3 mb = cross(mt, L);
		float mr = 0.035;
		float mx = dot(d, mt) / mr, my = dot(d, mb) / mr;
		float m2 = mx * mx + my * my;
		float mfront = dot(d, L);
		if (mfront > 0.0) {
			float mdisc = smoothstep(1.0, 0.9, m2);
			vec3 mn = vec3(mx, my, sqrt(max(1.0 - m2, 0.0)));
			float craters = fbm(mn * 5.0 + 2.0);
			vec3 moonc = vec3(0.85, 0.88, 0.95) * (1.7 - smoothstep(0.45, 0.7, craters) * 0.6);
			col = mix(col, moonc, mdisc);
			float ang = acos(clamp(mfront, -1.0, 1.0));
			col += vec3(0.5, 0.6, 0.85) * (exp(-ang * 30.0) * 0.25 + exp(-ang * 6.0) * 0.05);
		}
	}
	return col;
}

void sky() {
	vec3 d = normalize(EYEDIR);
	if (!AT_CUBEMAP_PASS && POSITION.y < surface_y) COLOR = under(d, LIGHT0_DIRECTION, LIGHT0_ENABLED);
	else COLOR = night(d, LIGHT0_DIRECTION, LIGHT0_ENABLED);
}
