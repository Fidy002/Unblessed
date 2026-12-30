// A rough sea. Long waves move the mesh, short ones and ripples only the light on it. Sea.cs carries the mesh along with the eye.
// Near the island it grows shallow: the waves lie down there, break along the beach and turn to foam at the rocks.
shader_type spatial;
render_mode depth_draw_always, cull_disabled, diffuse_burley, specular_schlick_ggx;

global uniform sampler2D sea_map : filter_linear, repeat_disable; // how high the ground is; metres beyond the edge of the island
global uniform vec2 biome_land;
uniform sampler2D foam : filter_linear_mipmap_anisotropic, repeat_enable; // lace, how thick it lies, slope of the ripples
uniform vec3 deep : source_color = vec3(0.045, 0.125, 0.15);
uniform vec3 thin : source_color = vec3(0.2, 0.42, 0.41); // where light comes through
uniform vec3 white : source_color = vec3(0.86, 0.89, 0.9);
uniform vec3 haze : source_color = vec3(0.6, 0.68, 0.76);
uniform float gone_at = 870.0; // metres; there it has become one with the sky
uniform vec4 rings[24]; // where somebody has stirred it: x, z, seconds ago, strength

const float SEA = -20.0; // Coast.Sea
const int WAVES = 6;
// Which way, metres from crest to crest, metres high.
const vec4 wave[WAVES] = { vec4(-0.92, 0.39, 63.0, 0.95), vec4(-0.62, 0.78, 37.0, 0.55), vec4(-0.99, -0.14, 23.0, 0.32), vec4(-0.4, 0.92, 13.5, 0.17), vec4(-0.8, -0.6, 8.3, 0.1), vec4(-0.96, 0.28, 5.1, 0.055) };

varying vec3 rest; // where this drop would lie in a calm
varying float height;

// Ground below, and distance to the edge.
vec2 below(vec2 at) {
	vec2 uv = (at - biome_land.x) * biome_land.y;
	vec2 b = textureLod(sea_map, clamp(uv, 0.002, 0.998), 0.0).rg;
	vec2 off = abs(uv - 0.5) * 2.0;
	return max(off.x, off.y) > 0.99 ? vec2(SEA - 6.0, max(b.g, 60.0)) : b;
}

// The breakers come in along the beach: how high, and in g how much of the crest is foam.
vec2 breaker(float off, float depth, vec2 at) {
	float bent = sin(at.x * 0.05) * 2.2 + sin(at.y * 0.063 + 1.7) * 2.0;
	float phase = fract((off + bent) / 19.0 + TIME * 0.145);
	// Steep in front, long behind.
	float crest = smoothstep(0.0, 0.7, phase) * (1.0 - smoothstep(0.8, 1.0, phase));
	float where_ = smoothstep(0.02, 0.5, depth) * (1.0 - smoothstep(1.6, 4.0, depth));
	return vec2(crest * where_ * 0.34, smoothstep(0.62, 0.85, phase) * (1.0 - smoothstep(0.93, 1.0, phase)) * where_);
}

void vertex() {
	vec3 at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	at.y = SEA;
	rest = at;
	vec2 b = below(at.xz);
	float depth = SEA - b.r, calm = mix(0.04, 1.0, smoothstep(0.6, 6.0, depth)), away = distance(at.xz, CAMERA_POSITION_WORLD.xz);
	vec3 off = vec3(0.0);
	for (int i = 0; i < 4; i++) {
		float k = TAU / wave[i].z, own = wave[i].w * calm * (1.0 - smoothstep(wave[i].z * 4.0, wave[i].z * 7.0, away)); // farther away the mesh is too coarse for it
		float turn = k * dot(wave[i].xy, at.xz) - sqrt(9.81 * k) * TIME;
		off += vec3(wave[i].x * cos(turn) * 0.75, sin(turn), wave[i].y * cos(turn) * 0.75) * own;
	}
	if (depth < 5.0 && depth > -0.5) off.y += breaker(b.g, depth, at.xz).x;
	height = off.y;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(at + off, 1.0)).xyz;
	NORMAL = vec3(0.0, 1.0, 0.0);
}

void fragment() {
	vec2 at = rest.xz, b = below(at);
	float depth = SEA + height - b.r, away = length(VERTEX);
	if (depth < 0.0) discard;
	float calm = mix(0.12, 1.0, smoothstep(0.6, 6.0, depth));

	// All the waves once more, for the light.
	vec2 slope = vec2(0.0);
	float crest = 0.0;
	for (int i = 0; i < WAVES; i++) {
		float k = TAU / wave[i].z, own = wave[i].w * calm * (1.0 - smoothstep(wave[i].z * 25.0, wave[i].z * 60.0, away));
		float turn = k * dot(wave[i].xy, at) - sqrt(9.81 * k) * TIME;
		slope += wave[i].xy * (k * own * cos(turn));
		crest += k * own * sin(turn);
	}
	vec4 one = texture(foam, at / 11.0 + vec2(0.021, -0.013) * TIME), two = texture(foam, at.yx / 6.3 + vec2(-0.027, 0.018) * TIME), wide = texture(foam, at / 47.0 - vec2(0.006, 0.004) * TIME);
	float fine = 1.0 - smoothstep(60.0, 320.0, away);
	slope += ((one.ba - 0.5) + (two.ab - 0.5) * 0.8) * mix(0.25, 0.75, fine) * mix(0.45, 1.0, calm) + (wide.ba - 0.5) * 0.5;

	// Foam: on the crests, in streaks on the open water, at the rocks, along the beach.
	float lace = max(one.r, two.r * 0.8), thick = wide.g;
	float much = smoothstep(0.3, 0.62, crest + (thick - 0.5) * 0.45);
	much = max(much, smoothstep(0.6, 0.85, thick) * 0.35);
	float beach = 1.0 - smoothstep(3.0, 5.0, depth);
	float surge = 0.5 + 0.5 * sin(TIME * 0.85 + at.x * 0.06 + at.y * 0.05 + thick * 5.0);
	float rocks = (1.0 - smoothstep(1.0, mix(5.0, 11.0, surge), b.g + 1.2)) * (1.0 - beach) * step(-6.0, b.g);
	much = max(much, rocks * mix(0.7, 1.2, surge));
	if (beach > 0.0) {
		vec2 roll = breaker(b.g, depth - height, at);
		much = max(much, (roll.y * 1.15 + roll.x * 0.9) * beach);
		much = max(much, (1.0 - smoothstep(0.02, 0.2, depth)) * beach * 0.95);
	}
	if (away < 60.0)
		for (int i = 0; i < rings.length(); i++) {
			if (rings[i].w <= 0.0) continue;
			vec2 to = at - rings[i].xy;
			float far = length(to), edge = 0.25 + rings[i].z * 1.5, left = rings[i].w * max(0.0, 1.0 - rings[i].z / 2.2);
			if (left <= 0.0 || far > edge + 0.9) continue;
			float band = (far - edge) * 6.5;
			slope += to / max(far, 0.05) * sin(band) * exp(-band * band * 0.16) * left * 0.9;
			much = max(much, left * 0.9 * exp(-band * band * 0.35) + left * (1.0 - smoothstep(0.0, 0.7, far)) * (1.0 - rings[i].z));
		}
	float froth = clamp(smoothstep(1.0 - clamp(much, 0.0, 1.0), 1.25 - clamp(much, 0.0, 1.0) * 0.55, lace * 0.75 + 0.3 * one.g + 0.25 * much), 0.0, 1.0);
	froth = mix(froth, clamp(much, 0.0, 1.0) * 0.55, smoothstep(120.0, 420.0, away));

	vec3 normal = normalize(vec3(-slope.x, 1.0, -slope.y));
	NORMAL = normalize((VIEW_MATRIX * vec4(normal, 0.0)).xyz);
	float light = clamp(0.25 + height * 0.3 + crest * 0.5, 0.0, 1.0) * 0.55 + (1.0 - smoothstep(0.3, 5.0, depth)) * 0.6;
	float sky = smoothstep(gone_at * 0.42, gone_at, away);
	ALBEDO = mix(mix(deep, thin, clamp(light, 0.0, 1.0)), white, froth) * (1.0 - sky);
	EMISSION = haze * sky;
	ROUGHNESS = mix(mix(0.07, 0.3, smoothstep(40.0, 500.0, away)), 0.95, froth);
	SPECULAR = mix(0.5, 0.1, froth) * (1.0 - sky);
	METALLIC = 0.0;
	ALPHA = clamp(max(1.0 - exp(-depth * 1.15), froth * 0.95), 0.0, 1.0) * smoothstep(0.0, 0.06, depth);
}
