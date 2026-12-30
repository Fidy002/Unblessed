// One blade of grass: where it stands, how the wind and passing bodies bend it, how it thins out with distance.
// The meshes (Meadow.cs) hold only the middle line of every blade. Its width is added here, so that a blade
// never gets thinner than a pixel and does not flicker far away.
shader_type spatial;
render_mode cull_disabled, skip_vertex_transform;

// By biome: rye, forest, heath, salt, ash, snow, shore. See Biomes.
uniform vec3 root[7] : source_color;
uniform vec3 lush[7] : source_color;
uniform vec3 dry[7] : source_color;
uniform vec3 dead[7] : source_color;
uniform vec3 afar[7] : source_color;
uniform vec3 bloom[7] : source_color;
global uniform sampler2D biome_map : filter_linear, repeat_disable;
global uniform sampler2D biome_map_more : filter_linear, repeat_disable;
global uniform vec2 biome_land;
uniform float come_from = 0.0;
uniform float thin_from = 28.0;
uniform float gone_at = 42.0;
// Between these every second blade goes and the others get wider instead (Meadow.cs leaves them out behind that).
uniform vec2 halved = vec2(18.0, 26.0);
uniform float windy = 1.0;
uniform float trodden = 1.25;
uniform float through = 0.8;
uniform float sheen = 0.16;
uniform vec2 wind = vec2(-1.1, 0.45);
uniform sampler2D trample : filter_linear, repeat_enable; // how far bodies push the grass aside, repeats every window
uniform sampler2D lattice : filter_linear, repeat_enable; // dice for the noise
uniform vec4 trample_window; // its middle (xy), 1 / its size (z)

varying vec3 body;
varying vec3 rooted;
varying vec3 blurred;
varying float far;
varying float high;

float hash(vec2 p) {
	vec3 q = fract(p.xyx * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	return textureLod(lattice, (i + f + 0.5) / 256.0, 0.0).r;
}

// Little light gets down between the blades.
float open(float up, float away) {
	return mix(mix(0.4, 1.0, smoothstep(0.0, 0.7, up)), 0.95, away);
}

// Bends an upright stem over by so many radians, more towards its tip. It keeps its length.
vec3 bend(vec3 stem, vec2 by, float up) {
	float much = length(by);
	vec2 way = by / max(much, 1e-4);
	float angle = min(much, 1.45) * (0.3 + 0.7 * up), s = sin(angle), c = cos(angle);
	float along = dot(stem.xz, way);
	vec2 beside = stem.xz - way * along;
	return vec3(beside.x, stem.y * c - along * s, beside.y) + vec3(way.x, 0.0, way.y) * (along * c + stem.y * s);
}

void vertex() {
	mat3 turn = mat3(MODEL_MATRIX);
	vec3 foot = (MODEL_MATRIX * vec4(CUSTOM0.x, 0.0, CUSTOM0.y, 1.0)).xyz;
	vec3 stem = turn * (VERTEX - vec3(CUSTOM0.x, 0.0, CUSTOM0.y));
	vec3 side = normalize(turn * CUSTOM1.xyz), face = normalize(turn * NORMAL);
	float tall = UV.y;
	vec2 at = foot.xz;
	float own = fract(CUSTOM0.z + hash(floor(MODEL_MATRIX[3].xz * 37.0)));
	vec3 view = CAMERA_POSITION_WORLD - foot;
	float away = length(view);
	view /= max(away, 1e-3);

	// It shrinks one blade after the other in the distance, and right before the lens.
	float grown = smoothstep(0.35, 1.2, away);
	grown *= smoothstep(0.0, 1.0, clamp((mix(thin_from, gone_at, own) - away) / 7.0 + 1.0, 0.0, 1.0));
	// The coarse blades of the distance come in while the fine ones go.
	if (come_from > 0.0) grown *= smoothstep(0.0, 1.0, clamp((away - come_from - own * 12.0) / 7.0, 0.0, 1.0));
	float second = CUSTOM1.w, fewer = smoothstep(halved.x, halved.y, away);
	grown *= 1.0 - second * fewer;
	// Most of those that are drawn are gone already where they stand.
	if (grown <= 0.0) VERTEX = vec3(0.0);
	else {
		float patches = noise(at / 21.0) * 0.62 + noise(at / 6.3 + 40.0) * 0.38;
		grown *= 0.78 + 0.44 * patches;

		// Gusts travel over the land; every blade trembles in them by itself.
		float gust = noise((at - wind * TIME * 6.5) / 17.0);
		gust = gust * gust * 0.8 + noise((at - wind * TIME * 4.0) / 4.7 + 90.0) * 0.24;
		float beat = TIME * (1.7 + own * 1.5) + own * 6.2832 + dot(at, vec2(0.9, 0.7)), tremble = 0.03 + 0.1 * gust;
		vec2 by = wind * (0.05 + 0.62 * gust + sin(beat) * tremble) + vec2(-wind.y, wind.x) * (sin(beat * 0.73 + 2.0) * tremble * 0.7);
		by *= windy;
		if (trample_window.z > 0.0) {
			vec2 out_ = abs(at - trample_window.xy) * trample_window.z;
			by += textureLod(trample, at * trample_window.z, 0.0).xy * ((1.0 - smoothstep(0.36, 0.47, max(out_.x, out_.y))) * trodden);
		}
		stem = bend(stem, by, tall) * grown;

		// Seen from the edge it turns a little towards the eye, otherwise half of all blades would be invisible.
		vec3 across = normalize(cross(vec3(0.0, 1.0, 0.0), view) + side * 0.02);
		float facing = dot(side, across);
		side = normalize(side + across * ((facing < 0.0 ? -1.0 : 1.0) * (1.0 - abs(facing)) * 0.7));
		float pixel = 2.0 * away / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
		float wide = abs(UV.x) * (1.0 + clamp((away - 12.0) / 40.0, 0.0, 1.0) * 1.1) * (1.0 + 0.8 * fewer) * clamp(grown * 3.0, 0.0, 1.0);
		wide = max(wide, pixel * 0.55 * step(1e-5, abs(UV.x)) * step(1e-3, grown));

		VERTEX = (VIEW_MATRIX * vec4(foot + stem + side * (wide * sign(UV.x)), 1.0)).xyz;
		// Lit mostly like the ground it covers: calm from afar, rounded from close by.
		NORMAL = normalize((VIEW_MATRIX * vec4(vec3(0.0, 1.0, 0.0) + (face * 0.5 + side * (sign(UV.x) * 0.35)) * (1.0 - 0.6 * clamp(away / 45.0, 0.0, 1.0)), 0.0)).xyz);

		far = smoothstep(60.0, 155.0, away); // the same for fine and coarse ones, so nobody sees them change
		vec4 zone = textureLod(biome_map, (at - biome_land.x) * biome_land.y, 0.0);
		vec2 more = textureLod(biome_map_more, (at - biome_land.x) * biome_land.y, 0.0).rg;
		// Each plant belongs to one of them.
		float pick = own;
		int kind = 0;
		for (int i = 0; i < 6; i++) {
			float share = i < 4 ? zone[i] : more[i - 4];
			if (pick < share) { kind = i + 1; break; }
			pick -= share;
		}
		float flower = step(1.5, CUSTOM0.w), dried = clamp(smoothstep(0.42, 0.86, patches + (own - 0.5) * 0.4) + CUSTOM0.w * (1.0 - flower), 0.0, 1.0);
		body = mix(lush[kind], dry[kind], dried);
		body = mix(body, dead[kind], step(0.94, fract(own * 7.31)) * 0.7);
		body = mix(body, bloom[kind], flower);
		rooted = root[kind];
		blurred = afar[kind];
		body *= 0.82 + 0.36 * fract(own * 13.7);
		high = tall;
	}
}

void fragment() {
	NORMAL = normalize(NORMAL);
	ALBEDO = mix(mix(rooted, body, smoothstep(0.0, 0.75, high)), blurred, far * 0.85);
	AO = open(high, far);
	SPECULAR = 0.0;
	ROUGHNESS = 1.0;
}

void light() {
	float shine = ATTENUATION * mix(open(high, far), 1.0, 0.35), front = clamp((dot(NORMAL, LIGHT) + 0.35) / 1.35, 0.0, 1.0);
	// A blade between the eye and a fire, or the low sun, glows.
	float behind = clamp(dot(-VIEW, normalize(LIGHT - NORMAL * 0.25)), 0.0, 1.0);
	DIFFUSE_LIGHT += LIGHT_COLOR * (shine * (front + behind * behind * behind * through * high) / PI);
	float gloss = pow(clamp(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0, 1.0), 28.0) * sheen * high;
	SPECULAR_LIGHT += LIGHT_COLOR * (shine * gloss * 0.25 / PI);
}
