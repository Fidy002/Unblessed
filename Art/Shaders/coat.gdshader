// A second material over a skin: wax that runs down it, patches of bark, iron or gold, fur and feathers.
// Everything is laid out on the body as it stood at rest (the models carry that in UV2 and CUSTOM0), so the layer moves with
// the skin instead of swimming over it. Fur is many skins one above the other: Coats.Wear hangs one material for each on the last.
shader_type spatial;

// The skin, see skin.gdshader.
uniform sampler2D colour_map : source_color, hint_default_white, filter_linear_mipmap_anisotropic;
uniform sampler2D normal_map : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D orm_map : hint_default_white, filter_linear_mipmap;
uniform sampler2D glow_map : source_color, hint_default_black, filter_linear_mipmap;
uniform float rough = 1.0;
uniform float metal = 1.0;
uniform float glow_strength = 5.0;

uniform sampler2D coat_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable; // alpha: its height
uniform float tile = 2.5; // times a metre
uniform bool drips = false; // runs down from above
uniform float flow = 0.03; // of the drops
uniform float thick = 0.01; // metres
uniform float relief = 0.004; // metres
uniform float coat_metal = 0.0;
uniform float dull = 0.2; // smoothness of its depths, and of its heights
uniform float shine = 0.5;
uniform float flesh = 0.0; // how much it takes on the colour of the skin
uniform float hair = 0.0; // metres, 0: none
uniform vec4 sheen : source_color = vec4(0.0, 0.0, 0.0, 1.0); // at a flat angle
uniform vec3 embers = vec3(0.0); // the glow in its depths
uniform float ember_height = 0.3;
uniform float top = 1.9; // metres above its origin where the skin ends
uniform float shell = 0.0; // how far out this layer of hair lies, 0 to 1

instance uniform vec3 tint = vec3(1.0); // linear
instance uniform vec4 glow_colour : source_color = vec4(1.0, 0.45, 0.15, 1.0);
instance uniform float heat = 0.0; // 0 to 1: the whole thing glows, before it strikes
instance uniform vec3 coat_tint = vec3(1.0); // linear
instance uniform vec4 coat_seed = vec4(0.0, 0.0, 0.0, 0.5); // where on it what lies; w: how much of it

varying vec3 rest;
varying vec3 rest_normal;

float hash(vec3 p) {
	p = fract(p * 0.3183099 + 0.1) * 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1)), f.x), f.y), f.z);
}

// How much of the layer lies here (x, 0 to 1) and how thick it is there (y, 0 to 1). high: the height in its picture.
vec2 shape(vec3 p, float high, vec4 seed, float time) {
	vec3 q = p + seed.xyz;
	float on, deep;
	if (drips) {
		// Poured over it from above. Each run has its own place around the body and gets its own distance down.
		float down = top - p.y;
		vec2 around = q.xz + (noise(q * 5.0) - 0.5) * 0.03;
		float narrow = noise(vec3(around * 26.0, 3.7)), wide = noise(vec3(around * 7.0, 9.1));
		float reach = seed.w * top * (0.06 + 0.6 * wide * wide + 1.5 * narrow * narrow * narrow);
		float left = reach - down;
		on = smoothstep(0.0, 0.022, left);
		// It gathers in a drop at the lower end, and new beads keep creeping down.
		float drop = exp(-abs(left - 0.022) * 34.0) * smoothstep(0.25, 0.7, narrow);
		// Every bead keeps to a lane of its own, or the noise would draw it out into a line.
		vec2 lane = around * 24.0, in_lane = (fract(lane) - 0.5) * 2.0;
		float own = hash(vec3(floor(lane), 5.3)), way = fract(time * flow * (0.5 + own) + own * 7.0);
		float fall = (down - way * seed.w * top) * 45.0;
		float creep = exp(-fall * fall) * clamp(1.0 - dot(in_lane, in_lane), 0.0, 1.0) * step(0.5, own) * clamp(4.0 * way, 0.0, 1.0) * clamp(4.0 - 4.0 * way, 0.0, 1.0);
		deep = clamp(0.38 + 0.25 * narrow + 0.45 * drop + 0.4 * creep, 0.0, 1.0);
	} else {
		float where = noise(q * 3.1) * 0.6 + noise(q * 7.3) * 0.27 + noise(q * 19.0) * 0.13;
		on = smoothstep(0.0, 0.045, where + (high - 0.5) * 0.16 - mix(0.78, 0.22, seed.w));
		deep = 0.55 + 0.45 * high;
	}
	return vec2(on, on * deep);
}

vec4 picture(vec3 p, vec3 n, vec3 px, vec3 py, vec4 seed) {
	vec3 w = pow(abs(n), vec3(8.0));
	w /= w.x + w.y + w.z;
	p = p * tile + seed.xyz;
	px *= tile; py *= tile;
	return textureGrad(coat_map, p.zy, px.zy, py.zy) * w.x + textureGrad(coat_map, p.xz, px.xz, py.xz) * w.y + textureGrad(coat_map, p.xy, px.xy, py.xy) * w.z;
}

// Hair must not be blended between directions, so each spot takes the one it faces most.
vec4 strand(vec3 p, vec3 n, vec3 px, vec3 py, vec4 seed) {
	n = abs(n);
	p = p * tile + seed.xyz;
	px *= tile * 0.5; py *= tile * 0.5;
	if (n.x > n.y && n.x > n.z) return textureGrad(coat_map, p.zy, px.zy, py.zy);
	if (n.y > n.z) return textureGrad(coat_map, p.xz, px.xz, py.xz);
	return textureGrad(coat_map, p.xy, px.xy, py.xy);
}

// The normal of a surface that rises by so much over one pixel to the side and one pixel along the other way, in metres.
vec3 bend(vec3 place, vec3 normal, float slope_x, float slope_y) {
	vec3 px = dFdx(place), py = dFdy(place), rx = cross(py, normal), ry = cross(normal, px);
	float area = dot(px, rx);
	return normalize(abs(area) * normal - sign(area) * (slope_x * rx + slope_y * ry) + normal * 1e-12);
}

void vertex() {
	rest = vec3(UV2, CUSTOM0.x);
	rest_normal = CUSTOM0.yzw;
	if (shell > 0.0 && IN_SHADOW_PASS) {
		// The skin alone throws the shadow: this layer shrinks to nothing. Never write POSITION here, not even in one branch:
		// the engine then takes it for every pass, and the body is gone.
		VERTEX = vec3(0.0);
	} else {
		// The picture is left out: it is far finer than the points are. Hair is drawn down by its weight.
		vec2 here = shape(rest, 0.5, coat_seed, TIME);
		if (shell <= 0.0) VERTEX += NORMAL * (here.y * thick);
		else VERTEX += (NORMAL * shell + normalize(inverse(mat3(MODEL_MATRIX)) * vec3(0.0, -1.0, 0.0)) * (0.6 * shell * shell)) * (hair * here.x);
	}
}

void fragment() {
	vec4 orm = texture(orm_map, UV);
	float bare = orm.a; // no coat grows on linen, iron and wax
	vec3 n = normalize(rest_normal), px = dFdx(rest), py = dFdy(rest), smooth_normal = NORMAL;
	vec2 painted = texture(normal_map, UV).xy * 2.0 - 1.0;
	vec3 normal = normalize(TANGENT * painted.x + BINORMAL * painted.y + NORMAL * sqrt(max(1.0 - dot(painted, painted), 0.0)));
	vec3 colour = texture(colour_map, UV).rgb * tint, glow = texture(glow_map, UV).rgb * glow_strength;
	vec3 takes = coat_tint * mix(vec3(1.0), tint, flesh);
	float roughness = orm.g * rough, metallic = orm.b * metal, open = orm.r;

	if (hair > 0.0) {
		vec4 look = strand(rest, n, px, py, coat_seed);
		float grown = shape(rest, 0.5, coat_seed, TIME).x * bare;
		if (shell > 0.0 && look.a * grown < shell) discard;
		// Little light reaches the roots. Feathers shimmer and moss is furred with light where one looks along them.
		float up = shell > 0.0 ? shell : look.a * 0.25;
		vec3 glint = sheen.rgb * pow(1.0 - clamp(dot(smooth_normal, VIEW), 0.0, 1.0), 3.0);
		colour = mix(colour, look.rgb * takes * mix(0.3, 1.35, up) + glint * up, grown);
		metallic *= 1.0 - grown;
		roughness = mix(roughness, 1.0 - mix(dull, shine, up), grown);
		open = mix(open, mix(0.35, 1.0, up), grown);
		glow *= 1.0 - grown;
		// Feathers and cushions of moss have a surface of their own, thin hair has none.
		vec3 lies = smooth_normal;
		if (relief > 0.0) lies = bend(VERTEX, smooth_normal, (strand(rest + px, n, px, py, coat_seed).a - look.a) * relief, (strand(rest + py, n, px, py, coat_seed).a - look.a) * relief);
		normal = normalize(mix(normal, lies, grown));
	} else {
		vec4 look = picture(rest, n, px, py, coat_seed);
		vec2 here = shape(rest, look.a, coat_seed, TIME) * bare;
		if (here.x > 0.001) {
			// The slope of its surface, measured one pixel to the side and one pixel along the other way.
			float right = picture(rest + px, n, px, py, coat_seed).a, above = picture(rest + py, n, px, py, coat_seed).a;
			float height = here.y * thick + look.a * relief;
			float slope_x = shape(rest + px, right, coat_seed, TIME).y * bare * thick + right * relief - height;
			float slope_y = shape(rest + py, above, coat_seed, TIME).y * bare * thick + above * relief - height;
			vec3 bent = bend(VERTEX, smooth_normal, slope_x, slope_y);
			normal = normalize(mix(normal, bent, here.x));

			float worn = smoothstep(0.3, 0.65, look.a);
			colour = mix(colour, look.rgb * takes + sheen.rgb * pow(1.0 - clamp(dot(bent, VIEW), 0.0, 1.0), 3.0), here.x);
			metallic = mix(metallic, coat_metal * worn, here.x);
			roughness = mix(roughness, 1.0 - mix(dull, shine, worn), here.x);
			open = mix(open, 0.7 + 0.3 * look.a, here.x);
			glow *= 1.0 - here.x;
			if (embers.r > 0.0) {
				// Embers breathe, every place at its own pace.
				float breath = noise(rest * 5.0 + coat_seed.xyz + vec3(0.0, TIME * -0.35, 0.0));
				float deep = 1.0 - smoothstep(0.0, ember_height, look.a);
				glow += embers * (deep * deep * here.x * mix(0.15, 1.6, breath * breath));
			}
		}
		// The skin right beside it lies in its shade.
		colour *= 1.0 - 1.8 * here.x * (1.0 - here.x);
	}
	ALBEDO = colour;
	NORMAL = normal;
	METALLIC = metallic;
	ROUGHNESS = roughness;
	AO = open;
	EMISSION = glow + glow_colour.rgb * heat * heat * (1.2 + 3.0 * pow(1.0 - clamp(dot(normal, VIEW), 0.0, 1.0), 2.0));
}
