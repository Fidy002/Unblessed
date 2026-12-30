// What the ground shows of an attack on an area: a circle that fills until it bursts, or the front of a wave. See Shock.cs.
shader_type spatial;
render_mode unshaded, blend_add, cull_front, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;
uniform sampler2D depth_texture : hint_depth_texture, repeat_disable, filter_nearest;
uniform sampler2D pattern : filter_linear_mipmap, repeat_enable; // distance to the next crack, distance to the next vein, noise
uniform vec3 middle;
uniform vec3 core;
uniform vec3 rim;
uniform float edge = 1.0;
uniform float share = 0.0; // below 0: a wave
uniform float behind = 1.1;
uniform float strength = 1.0;
const float TILE = 2.4;

float line(float far, float wide, float blur) { return 1.0 - smoothstep(wide * 0.45, wide + blur, far); }

void fragment() {
	float raw = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	view.xyz /= view.w;
	vec3 seen = (INV_VIEW_MATRIX * vec4(view.xyz, 1.0)).xyz;
	vec2 p = seen.xz - middle.xz;
	float away = length(p), inside = edge - away, d = away / max(edge, 0.01), eye = -view.z;
	if (inside < 0.0) discard;
	float pixel = 2.0 * eye / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
	float over = seen.y - middle.y;
	float here = smoothstep(-0.9, -0.5, over) * (1.0 - smoothstep(0.6, 1.15, over)), blade = smoothstep(0.1, 0.3, over);
	vec2 place = p / TILE + middle.xz * 0.13;
	float level = max(0.0, log2(pixel * 512.0 / TILE) + 0.5);
	vec3 net = textureLod(pattern, place, level).rgb;
	float drift = textureLod(pattern, place * 0.6 + TIME * vec2(0.09, 0.06), level).b;
	float blur = 0.05 + clamp(pixel * 8.0, 0.0, 1.0);
	vec3 light;
	if (share >= 0.0) {
		float there = smoothstep(0.0, 0.08, share), last = smoothstep(0.78, 1.0, share);
		// It fills up from the middle, and is full in the moment it bursts.
		float torn = d + (net.b - 0.5) * 0.22 * (1.0 - share) * clamp(d * 4.0, 0.0, 1.0);
		float full = smoothstep(share + 0.03, share - 0.07, torn), front = exp(-abs(torn - share) * 16.0) * (1.0 - last);
		float wide = mix(0.1, 0.24, share) + 0.14 * last, heat = 0.65 + 0.7 * drift;
		float open = mix(line(net.r, wide, blur), 0.4, blade), heart = mix(line(net.r, wide * 0.4, blur), 0.4, blade);
		float thick = max(0.055, pixel * 1.6), ring = 1.0 - smoothstep(thick, thick + max(0.02, pixel), inside), halo = exp(-inside * 6.0);
		light = rim * (ring * (1.3 + last) + halo * (0.3 + 0.5 * last) + front * 0.9 + full * (0.1 + 0.4 * last) * heat);
		light += rim * (open * heat * (0.12 + 1.25 * full)) + core * (heart * full * heat * (0.35 + 0.9 * last) + ring * 0.25);
		light *= there;
	} else {
		float glow = exp(-inside / behind * 2.6), ring = exp(-inside * 7.0);
		light = rim * (glow * (0.35 + 0.9 * mix(line(net.r, 0.3, blur), 0.4, blade))) + core * (ring * 0.8 + glow * mix(line(net.r, 0.12, blur), 0.3, blade));
	}
	ALBEDO = light * here * strength;
}
