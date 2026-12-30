// Deep snow. The nets of SnowSheet.cs are lifted here to the height of the ground, plus the snow that lies there, plus what has been pressed
// down or heaped up (snow_tracks.glsl). Where there is none they stay hidden below the ground.
shader_type spatial;
render_mode skip_vertex_transform, cull_back;

global uniform sampler2D snow_land : filter_linear, repeat_disable; // height of the ground, depth of the untouched snow
uniform sampler2D tracks : filter_linear, repeat_enable, hint_default_black; // metres higher or lower; how churned up
uniform sampler2D grain : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec2 land = vec2(-495.0, 0.703125); // corner of the land, metres between two of its points
uniform vec2 middle; // of the nets
uniform vec2 focus; // around what they are finest
uniform vec2 track_middle;
uniform vec3 fresh : source_color = vec3(0.93, 0.95, 0.98);
uniform vec3 deep : source_color = vec3(0.62, 0.76, 0.93); // the light that comes through it
uniform float sparkle = 1.0;

const float WINDOW = 128.0, SPOT = 0.0625, PACKED = 0.045;

varying vec3 place;
varying vec2 slope; // of what it lies on
varying float bed_depth;
varying vec3 facet; // one crystal that may catch the light
varying float glitter;

// Height and depth, on the same triangles the ground is drawn with.
vec2 bed(vec2 at) {
	int last = textureSize(snow_land, 0).x - 1;
	vec2 g = clamp((at - land.x) / land.y, vec2(0.0), vec2(max(float(last) - 0.001, 0.0)));
	ivec2 i = ivec2(g);
	vec2 f = g - vec2(i);
	vec2 b = texelFetch(snow_land, i + ivec2(1, 0), 0).rg, c = texelFetch(snow_land, i + ivec2(0, 1), 0).rg;
	if (f.x + f.y < 1.0) {
		vec2 a = texelFetch(snow_land, i, 0).rg;
		return a + (b - a) * f.x + (c - a) * f.y;
	}
	vec2 d = texelFetch(snow_land, i + ivec2(1, 1), 0).rg;
	return d + (c - d) * (1.0 - f.x) + (b - d) * (1.0 - f.y);
}

vec2 moved(vec2 at) {
	vec2 off = abs(at - track_middle);
	return textureLod(tracks, at / WINDOW, 0.0).rg * (1.0 - smoothstep(57.0, 63.0, max(off.x, off.y)));
}

float surface(vec2 at, out float depth) {
	vec2 ground = bed(at);
	depth = ground.y;
	float high = max(depth + moved(at).x, min(depth, PACKED));
	return ground.x + high - 0.05 * (1.0 - smoothstep(0.0, 0.06, max(high, depth)));
}

void vertex() {
	vec2 at = VERTEX.xz + middle;
	float cell = UV.x;
	// Towards its edge a net becomes as coarse as the next one, so that no gap shows between them.
	vec2 off = abs(at - focus) / (cell * 128.0);
	at -= fract(at / (cell * 2.0)) * cell * 2.0 * smoothstep(0.55, 0.85, max(off.x, off.y));
	float depth;
	float high = surface(at, depth);
	// Far away it lies down flat on the ground, which is white there by itself.
	high -= smoothstep(215.0, 245.0, distance(at, focus)) * (depth + 0.1);
	place = vec3(at.x, high, at.y);
	const float e = 0.7;
	vec2 here = bed(at), x = bed(at + vec2(e, 0.0)), z = bed(at + vec2(0.0, e));
	slope = vec2(x.x + x.y - here.x - here.y, z.x + z.y - here.x - here.y) / e;
	bed_depth = depth;
	VERTEX = (VIEW_MATRIX * vec4(place, 1.0)).xyz;
	NORMAL = normalize((VIEW_MATRIX * vec4(-slope.x, 1.0, -slope.y, 0.0)).xyz);
}

float dice(vec2 p) {
	vec3 q = fract(p.xyx * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

void fragment() {
	vec2 at = place.xz, wide = max(abs(dFdx(at)), abs(dFdy(at)));
	float blur = max(wide.x, wide.y), away = length(VERTEX);
	vec2 here = moved(at);
	float e = clamp(blur, SPOT, 0.5);
	vec2 rise = vec2(moved(at + vec2(e, 0.0)).x - moved(at - vec2(e, 0.0)).x, moved(at + vec2(0.0, e)).x - moved(at - vec2(0.0, e)).x) / (2.0 * e);
	// Ripples of the wind where nobody has been, crumbs where somebody was.
	vec2 soft = texture(grain, at / 3.7).xy * 2.0 - 1.0, fine = texture(grain, at.yx / 0.43).xy * 2.0 - 1.0, crumbs = texture(grain, at / 0.9).xy * 2.0 - 1.0;
	vec2 small = soft * 0.2 + fine * (0.13 + 0.25 * here.y) + crumbs * 0.75 * here.y;
	vec3 normal = normalize(vec3(-slope.x - rise.x + small.x, 1.0, -slope.y - rise.y + small.y));
	NORMAL = normalize((VIEW_MATRIX * vec4(normal, 0.0)).xyz);

	float hollow = clamp(-here.x / 0.4, 0.0, 1.0), thin = 1.0 - smoothstep(0.02, 0.12, bed_depth + here.x);
	ALBEDO = mix(fresh, fresh * mix(vec3(1.0), deep, 0.55), max(hollow * 0.75, here.y * 0.18)) * (1.0 - 0.14 * thin * smoothstep(0.05, 0.2, bed_depth));
	AO = 1.0 - 0.38 * hollow;
	AO_LIGHT_AFFECT = 0.25;
	ROUGHNESS = 0.85;
	SPECULAR = 0.25;

	vec2 crystal = floor(at * 70.0);
	float a = dice(crystal) * 6.2832, lean = dice(crystal + 57.0) * 0.9;
	facet = normalize((VIEW_MATRIX * vec4(normalize(normal + vec3(cos(a) * lean, 0.0, sin(a) * lean)), 0.0)).xyz);
	glitter = sparkle * (1.0 - smoothstep(4.0, 16.0, away)) * step(0.8, dice(crystal + 19.0)) * (1.0 - 0.6 * here.y);
}

void light() {
	// Light gets into it and comes out again a little farther on, bluish.
	float straight = dot(NORMAL, LIGHT), front = clamp(straight, 0.0, 1.0), around = clamp((straight + 0.35) / 1.35, 0.0, 1.0);
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * mix(vec3(front), around * mix(deep, vec3(1.0), front), 0.45) / PI;
	vec3 half_way = normalize(LIGHT + VIEW);
	float gloss = pow(clamp(dot(NORMAL, half_way), 0.0, 1.0), 14.0) * 0.05 * front, glint = pow(clamp(dot(facet, half_way), 0.0, 1.0), 500.0) * glitter * 3.0;
	SPECULAR_LIGHT += LIGHT_COLOR * ATTENUATION * (gloss + glint) / PI;
}
