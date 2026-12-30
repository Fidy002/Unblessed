// The sky of every mood: clear blue with white clouds at noon; at dawn a red glow behind the mountains and torn clouds lit from below. Daylight.cs sets it.
// The sun is the first DirectionalLight3D of the scene, the haze at the foot has the colour of its fog.
shader_type sky;

uniform vec4 zenith : source_color = vec4(0.05, 0.06, 0.115, 1.0);
uniform vec4 cold : source_color = vec4(0.17, 0.17, 0.25, 1.0);
uniform vec3 glow = vec3(0.62, 0.075, 0.03);
uniform vec3 core = vec3(1.5, 0.48, 0.12);
uniform vec3 halo = vec3(0.0); // around the sun
uniform vec3 disc = vec3(0.0); // the sun itself
uniform float high : hint_range(0.05, 1.0) = 0.3;
uniform float wide : hint_range(0.05, 1.0) = 0.4;
uniform vec4 cloud : source_color = vec4(0.12, 0.11, 0.15, 1.0);
uniform vec4 cloud_shade : source_color = vec4(0.12, 0.11, 0.15, 1.0); // where they are thick
uniform float cloud_depth : hint_range(0.0, 1.0) = 0.6;
uniform vec3 lit = vec3(0.8, 0.17, 0.06);
uniform float cover : hint_range(0.0, 1.0) = 0.55;
uniform float drift = 0.006;
uniform vec4 haze : source_color = vec4(0.21, 0.155, 0.16, 1.0);
// What the shadows are filled with: from above, from the sides, from below.
uniform vec4 fill_above : source_color = vec4(0.3, 0.33, 0.44, 1.0);
uniform vec4 fill_side : source_color = vec4(0.33, 0.27, 0.29, 1.0);
uniform vec4 fill_below : source_color = vec4(0.14, 0.11, 0.105, 1.0);

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }

float value(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + 1.0), f.x), f.y);
}

float fbm(vec2 p) {
	float sum = 0.0, size = 0.5;
	for (int i = 0; i < 5; i++) {
		sum += value(p) * size;
		p = vec2(1.6 * p.x + 1.2 * p.y, -1.2 * p.x + 1.6 * p.y) + 7.3;
		size *= 0.5;
	}
	return sum;
}

void sky() {
	vec3 dir = normalize(EYEDIR);
	if (AT_CUBEMAP_PASS) {
		COLOR = dir.y > 0.0 ? mix(fill_side.rgb, fill_above.rgb, dir.y) : mix(fill_side.rgb, fill_below.rgb, -dir.y);
	} else {
		float up = clamp(dir.y, 0.0, 1.0);
		vec2 sun = normalize(LIGHT0_DIRECTION.xz + vec2(1e-4, 0.0));
		vec2 level = dir.xz / max(length(dir.xz), 1e-4);
		// Straight above there is no side any more.
		float beside = clamp(mix(0.5, dot(level, sun) * 0.5 + 0.5, clamp(length(dir.xz) * 3.0, 0.0, 1.0)), 0.0, 1.0);
		float around = pow(beside, 1.0 / wide), near = pow(beside, 6.0 / wide);
		float red = around * exp(-up / high), orange = near * exp(-up / (high * 0.55));
		vec3 sky = mix(cold.rgb, zenith.rgb, sqrt(up)) + glow * red + core * orange;
		float facing = max(dot(dir, normalize(LIGHT0_DIRECTION)), 0.0);
		sky += halo * (pow(facing, 8.0) * 0.2 + pow(facing, 120.0) * 0.6) + disc * smoothstep(0.99988, 0.99996, facing);

		// Long banks that lie across the way to the sun.
		vec2 plane = dir.xz / (up + 0.16);
		plane = vec2(dot(plane, sun) * 1.7, dot(plane, vec2(-sun.y, sun.x)) * 0.75) + TIME * drift * vec2(0.4, 1.0);
		float thick = fbm(plane + fbm(plane * 1.7) * 0.7);
		float there = smoothstep(0.72 - cover * 0.5, 0.98 - cover * 0.4, thick);
		// Thin edges burn, thick middles stay dark.
		float dense = smoothstep(0.35, 0.8, thick);
		float below = (around * 0.45 + near) * exp(-up / (high * 1.6)) * mix(1.3, 0.25, dense);
		vec3 bank = mix(mix(cloud.rgb, cloud_shade.rgb, dense), zenith.rgb, up * cloud_depth) + lit * below;
		sky = mix(sky, bank, there * 0.85 * clamp(dir.y * 9.0, 0.0, 1.0));
		COLOR = mix(haze.rgb, sky, smoothstep(0.0, 0.09, dir.y));
	}
}
