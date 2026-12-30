// The circle itself, laid over whatever is seen there: stones, slopes and blades of grass alike.
// A box is drawn around every circle, and each pixel looks up which place of the world it shows. See Omens.cs.
shader_type spatial;
render_mode skip_vertex_transform, unshaded, blend_premul_alpha, cull_front, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;
#include "omen.gdshaderinc"
uniform sampler2D runes : filter_linear_mipmap, repeat_disable; // sixteen of them in a row

void vertex() {
	id = INSTANCE_ID;
	vec4 place = mark(0);
	float low = place.y, high = place.y, wide = edge_of(place, mark(1), mark(5)) + 0.02;
	for (int i = 0; i < AROUND; i += 2) {
		float rim = height(i);
		low = min(low, rim);
		high = max(high, rim);
	}
	vec3 at = vec3(place.x + VERTEX.x * 2.0 * wide, VERTEX.y > 0.0 ? high + 1.2 : low - 0.9, place.z + VERTEX.z * 2.0 * wide);
	VERTEX = (VIEW_MATRIX * vec4(at, 1.0)).xyz;
}

float line(float far, float wide, float blur) { return 1.0 - smoothstep(wide * 0.45, wide + blur, far); }
float net(vec2 lines, vec2 much, float wide, float blur, float blade) {
	return mix(clamp(line(lines.x, wide, blur) * much.x + line(lines.y, wide, blur) * much.y, 0.0, 1.0), 0.4, blade);
}

void fragment() {
	vec4 place = mark(0), time = mark(1), core_ = mark(2), rim_ = mark(3), look = mark(4), size = mark(5);
	vec3 core = core_.rgb, rim = rim_.rgb;
	float raw = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	view.xyz /= view.w;
	vec3 seen = (INV_VIEW_MATRIX * vec4(view.xyz, 1.0)).xyz;
	vec2 p = seen.xz - place.xz;
	float away = length(p), edge = edge_of(place, time, size), inside = edge - away, d = away / max(edge, 0.01);
	bool lane = time.w == LANE;
	if (lane) {
		vec2 way = vec2(sin(time.z), cos(time.z));
		float along = dot(p, way);
		d = along / edge;
		inside = min(min(along, edge - along), size.x - abs(abs(dot(p, vec2(way.y, -way.x))) - lane_bow(size, clamp(d, 0.0, 1.0))));
	}
	if (inside < 0.0) discard;

	float eye = -view.z, pixel = 2.0 * eye / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
	float turn = atan(p.x, p.y) / TAU;
	float ground = lane ? lane_height(d) : time.w == WAVE ? rim_height(turn) : mix(place.y, rim_height(turn), d);
	float over = seen.y - ground;
	// Not on heads and not on the bottom of a pit. Blades and boots catch its light, but no lines.
	float here = smoothstep(-0.9, -0.5, over) * (1.0 - smoothstep(0.6, 1.15, over)), blade = smoothstep(0.1, 0.3, over);

	float s = sin(time.z), c = cos(time.z);
	vec2 on = vec2(p.x * c - p.y * s, p.x * s + p.y * c) / TILE + rim_.w * vec2(7.3, 3.7);
	// From the distance and not from the neighbouring pixels: between blades of grass those are somewhere else entirely.
	float level = max(0.0, log2(pixel * TEXELS / TILE) + 0.5);
	vec3 lines = textureLod(pattern, on, level).rgb;
	float drift = textureLod(pattern, on * 0.6 + TIME * vec2(0.09, 0.06), level).b;
	float blur = 0.05 + clamp(pixel * 8.0, 0.0, 1.0), share = time.x, gone = time.y, dark = size.w;
	vec3 light = vec3(0.0);

	if (time.w == SIGN || lane) {
		float there = smoothstep(0.0, 0.08, share), last = smoothstep(0.78, 1.0, share);
		// It fills up from the middle, and is full in the moment it bursts.
		float torn = d + (lines.b - 0.5) * 0.22 * (1.0 - share) * clamp(d * 4.0, 0.0, 1.0);
		float full = 1.0 - smoothstep(share - 0.07, share + 0.03, torn), front = exp(-abs(torn - share) * 16.0) * (1.0 - last);
		float wide = mix(0.1, 0.24, share) + 0.14 * last, heat = 0.65 + 0.7 * drift;
		float open = net(lines.rg, look.xy, wide, blur, blade), heart = net(lines.rg, look.xy, wide * 0.4, blur, blade);
		float thick = max(0.055, pixel * 1.6), ring = 1.0 - smoothstep(thick, thick + max(0.02, pixel), inside), halo = exp(-inside * 6.0);
		light = rim * (ring * (1.3 + last) + halo * (0.3 + 0.5 * last) + front * 0.9 + full * (0.1 + 0.4 * last) * heat);
		light += rim * (open * heat * (0.12 + 1.25 * full)) + core * (heart * full * heat * (0.35 + 0.9 * last) + ring * 0.25);
		if (look.z > 0.0 && !lane) {
			// Carved along the edge; one after the other lights up.
			float band = min(0.34, edge * 0.24), up = (inside - 0.12) / band;
			float many = max(6.0, round(TAU * (edge - 0.12 - band * 0.5) / band)), at = fract(turn + time.z / TAU) * many;
			float rune = floor(fract(sin(floor(at) * 12.99 + rim_.w * 78.2) * 437.58) * 16.0);
			float cut = up > 0.0 && up < 1.0 ? textureLod(runes, vec2((rune + fract(at)) / 16.0, up), max(0.0, log2(pixel * 128.0 / band))).r : 0.0;
			float lit = smoothstep(0.0, 0.6, share * (many + 1.0) - floor(at));
			light += (rim * 0.35 + core * (lit * (0.8 + last))) * (cut * look.z * (1.0 - blade));
		}
		light *= there;
		dark *= there * (0.55 + 0.45 * full) * (1.0 - 0.6 * blade);
	} else if (time.w == SCAR) {
		float heat = (1.0 - gone) * (1.0 - gone), flash = exp(-gone * 13.0), far = clamp(gone * 8.0, 0.0, 1.0), soft = smoothstep(0.0, 0.12, inside);
		float open = net(lines.rg, look.xy, 0.42 * heat + 0.04, blur, blade);
		light = mix(rim, core, heat * 0.7) * (open * heat * 1.7 * (0.6 + 0.8 * drift));
		light += core * (flash * (0.5 + 0.5 * lines.b)) + core * (exp(-abs(d - far) * 9.0) * (1.0 - far));
		light *= soft;
		dark *= (1.0 - gone) * soft * (1.0 - 0.6 * blade);
	} else {
		float trail = clamp(1.0 - inside / size.y, 0.0, 1.0), tail = clamp(1.0 - inside / (size.y * 3.5), 0.0, 1.0);
		trail *= trail;
		tail *= tail;
		float thick = max(0.09, pixel * 1.6), ring = 1.0 - smoothstep(thick, thick + max(0.05, pixel), inside);
		float open = net(lines.rg, look.xy, 0.1 + 0.3 * trail, blur, blade);
		light = rim * (ring * 1.5 + trail * 0.4 * (0.5 + drift) + open * tail * 1.2) + core * (ring * 0.6 + open * trail * 0.7);
		dark *= tail * (1.0 - 0.6 * blade);
	}
	here *= core_.w;
	ALBEDO = light * here;
	ALPHA = clamp(dark, 0.0, 1.0) * here;
	PREMUL_ALPHA_FACTOR = 1.0;
}
