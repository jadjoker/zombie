// Port of the s&box fx_water shader: the open sea. Moving swell (shared with the CPU so floaters ride it) and wave
// normals from a height field. From above the surface is lit by the engine, so it reflects the level's real sky
// (day or night) with proper fresnel and catches the real sun; foam rides the crests and froths round anything poking
// through. From below: a bright circular window overhead and a dark mirror outside it. Maths in s&box space (inches).
shader_type spatial;
// depth_draw_always: reading the depth texture puts the water in the transparent pass, which doesn't write depth, so
// the outline pass (stylize_compute, after transparents) saw the stilts' edges under the surface (user's ask).
render_mode cull_disabled, specular_schlick_ggx, depth_draw_always;

uniform float wave_time = 0.0;
// The blue hole (issue #35, after the Great Blue Hole of Belize): a circle of near-black deep blue where the diving
// board points, ringed by pale reef water, with the rest of the lagoon a lighter turquoise. s&box inches; radius 0 = off.
uniform vec2 hole_center = vec2(0.0);
uniform float hole_radius = 0.0;
// Step 8: the scene depth behind the water, for foam where it meets the stilts, the dock and anything floating.
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;
// What's behind the surface, seen through the shallows (bent by the waves, fading into the murk with depth).
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap, repeat_disable;
const float IN = 0.0254;

vec2 sb2(vec3 w) { return vec2(-w.z, -w.x) / IN; }
vec3 sb3(vec3 v) { return vec3(-v.z, -v.x, v.y) / IN; }
// s&box direction back to a Godot world direction.
vec3 gd3(vec3 v) { return vec3(-v.y, v.z, -v.x); }

// One wave train, crests sharpened and troughs flattened like real swell (exp of a sine; 1 at a crest, -0.57 in a
// trough, averaging 0). Speed from deep water physics: w = sqrt(g k), g in inches, slowed a little for the mood.
float wave(vec2 p, vec2 dir, float k, float t) {
	float w = sqrt(386.0 * k) * 0.8;
	return (exp(1.2 * (sin(dot(p, dir) * k + t * w) - 1.0)) - 0.42) / 0.58;
}

// The swell the mesh moves with, in inches (WaterWaves.Height on the CPU must match). Crests stay under the pier's
// deck (18 inches up): 2.14 x 6.2 = 13.3 at the very most.
float swell(vec2 p, float t) {
	float h = wave(p, vec2(0.80, 0.60), 0.0060, t) * 1.00;
	h += wave(p, vec2(-0.50, 0.87), 0.0097, t) * 0.58;
	h += wave(p, vec2(0.96, -0.28), 0.0150, t) * 0.34;
	h += wave(p, vec2(0.30, -0.95), 0.0235, t) * 0.22;
	return h * 6.2;
}

float hash21(vec2 p) {
	p = fract(mod(p, 289.0) * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float vnoise2(vec2 p) {
	// The hash wraps the cell index first: far out the hash ran out of float precision and whole runs of cells got the
	// same value (blocky squares in the foam and glow, there before this pass too).
	vec2 f = fract(p);
	vec2 i = floor(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash21(i), hash21(i + vec2(1, 0)), f.x), mix(hash21(i + vec2(0, 1)), hash21(i + vec2(1, 1)), f.x), f.y);
}

// The full surface for shading (inches): the swell, two short chop trains too small for the mesh, and wind ripples.
float height(vec2 p, float t) {
	float h = swell(p, t);
	h += wave(p, vec2(-0.86, -0.50), 0.041, t) * 1.3;
	h += wave(p, vec2(0.62, 0.78), 0.067, t) * 0.7;
	h += wave(p, vec2(-0.2, 0.98), 0.11, t) * 0.35;
	// Wind chop as more small trains from scattered directions (value noise here showed its grid as squares in the shine).
	h += sin(dot(p, vec2(0.17, 0.98)) * 0.16 + t * 4.6) * 0.22;
	h += sin(dot(p, vec2(0.91, -0.41)) * 0.21 + t * 5.3) * 0.16;
	h += sin(dot(p, vec2(-0.71, 0.70)) * 0.27 + t * 6.0) * 0.12;
	h += sin(dot(p, vec2(-0.37, -0.93)) * 0.34 + t * 6.8) * 0.09;
	return h;
}

// The alien sea (playtest): the water drifts between deep purple, blue and green in broad slow patches.
vec3 alien_mix(vec2 p, float t, vec3 purple, vec3 blue, vec3 green) {
	float u = vnoise2(p * 0.0016 + vec2(t * 0.020, -t * 0.015));
	float v = vnoise2(p * 0.0011 - vec2(t * 0.013, t * 0.018) + vec2(7.3, 2.1));
	vec3 col = mix(purple, blue, smoothstep(0.25, 0.75, u));
	return mix(col, green, smoothstep(0.4, 0.82, v));
}

// Thin glowing veins drifting through it (bioluminescence): bright where a noise field crosses its middle.
float veins(vec2 p, float t) {
	float a = 1.0 - abs(vnoise2(p * 0.010 + vec2(t * 0.05, -t * 0.03)) * 2.0 - 1.0);
	float b = 1.0 - abs(vnoise2(p * 0.023 - vec2(t * 0.07, t * 0.04) + vec2(3.7, 9.1)) * 2.0 - 1.0);
	return pow(a, 14.0) * 0.8 + pow(b, 18.0) * 0.5;
}

varying vec3 world_pos;

void vertex() {
	vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	VERTEX.y += swell(sb2(w), wave_time) * IN;
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// Deep under it, the sea is the sky's own surface window: the flat square's underside and its edges read as a square
	// in the sky (user's ask 12/3), so it shows from below only within a few metres of the surface.
	if (CAMERA_POSITION_WORLD.y < world_pos.y - 4.0) discard;
	vec2 p = sb2(world_pos);
	float t = wave_time;
	vec3 to_cam = sb3(CAMERA_POSITION_WORLD - world_pos);
	float dist = length(to_cam);
	vec3 view = to_cam / max(dist, 0.001);
	bool above = view.z > 0.0;

	float e = 4.0;
	float h0 = height(p, t);
	float dx = height(p + vec2(e, 0.0), t) - h0;
	float dy = height(p + vec2(0.0, e), t) - h0;
	vec3 n = normalize(vec3(-dx * 2.6, -dy * 2.6, e));
	n = normalize(mix(n, vec3(0, 0, 1), clamp(dist / 9000.0, 0.0, 1.0)));

	if (above) {
		// Fine ripples on top so close water isn't glassy.
		vec2 rp = mat2(vec2(0.6, 0.8), vec2(-0.8, 0.6)) * p * 0.55 + vec2(t * 1.1, t * 0.8);
		float r0 = vnoise2(rp);
		float rx = vnoise2(rp + vec2(0.08, 0.0)) - r0;
		float ry = vnoise2(rp + vec2(0.0, 0.08)) - r0;
		float near = 1.0 - clamp(dist / 2500.0, 0.0, 1.0);
		n = normalize(n + vec3(-rx, -ry, 0.0) * 1.2 * near);
		float ndv = clamp(dot(n, view), 0.0, 1.0);
		// How high this point rides on the swell: 0 in a trough, 1 on a big crest.
		float sw = swell(p, t) / 6.2;
		float crest = clamp(sw * 0.45 + 0.3, 0.0, 1.0);
		vec3 deep = alien_mix(p, t, vec3(0.03, 0.007, 0.06), vec3(0.005, 0.018, 0.065), vec3(0.004, 0.045, 0.032));
		vec3 shallow = alien_mix(p, t, vec3(0.24, 0.07, 0.4), vec3(0.05, 0.17, 0.44), vec3(0.06, 0.42, 0.22));
		vec3 glow = alien_mix(p * 1.7, t, vec3(0.62, 0.22, 1.0), vec3(0.2, 0.5, 1.0), vec3(0.3, 1.0, 0.45));
		float inside = 0.0;
		if (hole_radius > 0.0) {
			float d = length(p - hole_center) / hole_radius + (vnoise2(p * 0.004) - 0.5) * 0.12;
			inside = 1.0 - smoothstep(0.82, 1.0, d);
			float rim = smoothstep(0.8, 0.98, d) * (1.0 - smoothstep(1.02, 1.35, d));
			float lagoon = smoothstep(1.0, 1.6, d);
			// Lagoon: the same colours a little brighter over the reef. Rim: a glowing ring where the reef nearly breaks the surface.
			deep = mix(deep, deep * 1.8 + vec3(0.01), lagoon);
			shallow = mix(shallow, shallow * 1.35, lagoon);
			deep = mix(deep, glow * 0.3, rim * 0.7);
			shallow = mix(shallow, glow * 0.6, rim * 0.7);
			// The hole: a much darker version of the colours round it, still faintly glowing.
			deep = mix(deep, deep * 0.22, inside);
			shallow = mix(shallow, shallow * 0.2, inside);
		}
		vec3 body = mix(deep, shallow, crest * 0.45);
		// The scene behind the surface: how much water lies between it and us (inches).
		float scene_d = texture(depth_tex, SCREEN_UV).r;
		vec4 sv = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene_d, 1.0);
		float behind = (-sv.z / sv.w - -VERTEX.z) / IN;
		// See-through shallows: the scene under the surface, bent by the waves, tinted and lost to the murk within
		// a few feet (looking straight down you see further than at a glance). Only where the bent sample is still
		// under the water, so nothing above the surface smears into it.
		vec2 bend = n.xy * 0.035 * near;
		vec2 ruv = clamp(SCREEN_UV + vec2(bend.x, -bend.y), vec2(0.0), vec2(1.0));
		vec4 rv = INV_PROJECTION_MATRIX * vec4(ruv * 2.0 - 1.0, texture(depth_tex, ruv).r, 1.0);
		float rbehind = (-rv.z / rv.w - -VERTEX.z) / IN;
		if (rbehind < 0.0) { ruv = SCREEN_UV; rbehind = behind; }
		float path = max(rbehind, 0.0) / max(ndv, 0.25);
		vec3 seen = textureLod(screen_tex, ruv, 0.0).rgb * mix(vec3(0.5, 0.75, 0.9), shallow * 2.0, 0.4);
		float clear = exp(-path / 26.0) * (1.0 - inside) * near;
		body = mix(body, seen, clear * 0.85);
		// Crest foam: whitecaps on the tallest crests, torn into streaks, and spray where the chop stacks on top.
		float foam_noise = vnoise2(p * 0.12 + t * 0.3) * 0.6 + vnoise2(p * 0.35 - t * 0.4) * 0.4;
		float foam = smoothstep(1.15, 1.75, sw + foam_noise * 0.7 - 0.15) * 0.75;
		foam += smoothstep(13.0, 17.0, h0 + foam_noise * 4.0) * 0.35;
		// Contact foam: a frothy band where something pokes through the surface, a fainter fringe further out.
		float froth = vnoise2(p * 0.18 + vec2(t * 0.5, -t * 0.35)) * 0.6 + vnoise2(p * 0.5 - t * 0.6) * 0.4;
		float contact = (1.0 - smoothstep(0.0, 5.0 + froth * 6.0, behind)) * step(0.0, behind) * smoothstep(0.35, 0.7, froth + 0.2);
		contact += (1.0 - smoothstep(4.0, 16.0, behind)) * step(0.0, behind) * smoothstep(0.62, 0.8, froth) * 0.4;
		foam = clamp(max(foam, contact * 0.65), 0.0, 1.0);
		ALBEDO = mix(body, vec3(0.78, 0.82, 0.84), foam);
		ROUGHNESS = mix(0.03 + (1.0 - near) * 0.05, 0.8, foam);
		METALLIC = 0.0;
		SPECULAR = mix(0.5, 0.2, foam);
		// Light scattered through the thin tops of crests facing away from us (the bright green-blue band real swell
		// shows), a soft glow of the water's own colour, and the drifting veins (dimmer down the hole).
		float lit = (1.0 - foam) * (1.0 - inside * 0.75) * (1.0 - clear * 0.6);
		float sss = pow(crest, 2.0) * pow(1.0 - ndv, 2.0);
		EMISSION = shallow * sss * 1.2 * lit + shallow * 0.07 * lit + glow * veins(p, t) * 0.5 * lit;
		NORMAL = normalize((VIEW_MATRIX * vec4(gd3(n), 0.0)).xyz);
	} else {
		vec3 sun_dir = normalize(vec3(0.45, 0.25, 0.85));
		vec3 sun_col = vec3(1.0, 0.93, 0.78);
		float cosi = clamp(dot(vec3(-n.xy, -n.z), -view), 0.0, 1.0);
		float window = smoothstep(0.60, 0.72, cosi);
		float shimmer = clamp(height(p * 1.6, t * 1.5) / 16.0 + 0.5, 0.0, 1.0);
		vec3 tint = alien_mix(p, t, vec3(0.5, 0.3, 0.95), vec3(0.25, 0.55, 0.95), vec3(0.3, 0.9, 0.6));
		vec3 sky_through = mix(tint * 0.55, mix(tint, vec3(0.9), 0.35), clamp(shimmer * 0.9, 0.0, 1.0));
		float sun_glow = pow(clamp(dot(refract(-view, -n, 0.75), sun_dir), 0.0, 1.0), 18.0);
		sky_through += sun_col * sun_glow * 1.6;
		vec3 mirror = tint * 0.09 + tint * 0.06 * shimmer;
		vec3 col = mix(mirror, sky_through, window);
		float rim = 1.0 - abs(cosi - 0.66) * 14.0;
		col += tint * max(rim, 0.0) * 0.55 + tint * veins(p, t) * 0.35;
		// From below it glows on its own (unlit look): no albedo or reflections, just the emission.
		ALBEDO = vec3(0.0);
		ROUGHNESS = 1.0;
		SPECULAR = 0.0;
		EMISSION = col;
	}
	ALPHA = 1.0;
}
