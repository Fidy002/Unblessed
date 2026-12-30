// The ground between the arenas: what grows, mud and rock, as much of each as Ground has painted there. What it is made of depends on the biome.
shader_type spatial;

uniform sampler2D paint : filter_linear_mipmap, repeat_disable; // heath, mud, rock
uniform vec2 land = vec2(-360.0, 0.0013888889); // its corner, 1 / its width
uniform sampler2D heath_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D heath_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D heath_orm : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D forest_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable; // in alpha its height
uniform sampler2D forest_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D moor_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D moor_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D salt_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D salt_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D ash_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D ash_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D snow_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D snow_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D shore_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D shore_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
global uniform sampler2D biome_map_more : filter_linear, repeat_disable; // snow, shore
global uniform sampler2D biome_map : filter_linear, repeat_disable; // forest, heath, salt, ash; the rest is rye
global uniform vec2 biome_land;
global uniform sampler2D snow_land : filter_linear, repeat_disable; // height of the ground, depth of the snow on it. See Snow.cs
uniform sampler2D mud_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D mud_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D mud_orm : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 metres = vec3(4.3, 3.6, 13.0); // until each of them repeats
uniform vec3 bump = vec3(1.0, 1.3, 2.4);
uniform vec3 smoothness = vec3(0.26, 0.82, 0.35); // the most each of them can have
uniform vec3 rye_tint = vec3(1.7, 1.25, 0.82);
uniform vec4 metres_of = vec4(3.4, 3.8, 9.0, 6.5); // of forest, heath, salt and ash
uniform vec4 bump_of = vec4(1.1, 1.1, 1.0, 1.0);
uniform vec4 rough_of = vec4(0.95, 0.96, 0.62, 0.93);
uniform vec2 metres_more = vec2(5.0, 4.4); // of snow and shore
uniform vec2 bump_more = vec2(0.8, 1.0);
uniform vec2 rough_more = vec2(0.72, 0.94);
const float SEA = -20.0; // Coast.Sea
// Paths and rock, for rye, forest, heath, salt, ash, snow and shore.
const vec3 mud_tint[7] = { vec3(1.35, 1.1, 0.85), vec3(0.75, 0.68, 0.6), vec3(1.05, 0.88, 0.86), vec3(3.4, 3.5, 3.7), vec3(0.42, 0.42, 0.46), vec3(3.0, 3.35, 4.1), vec3(2.0, 1.75, 1.45) };
const vec3 rock_tint[7] = { vec3(0.95, 0.84, 0.7), vec3(0.5, 0.56, 0.5), vec3(0.72, 0.7, 0.78), vec3(2.6, 2.75, 3.0), vec3(0.3, 0.29, 0.32), vec3(0.75, 0.82, 0.95), vec3(0.85, 0.78, 0.68) };

varying vec3 place;

void vertex() {
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	TANGENT = normalize(vec3(1.0, 0.0, 0.0) - NORMAL * NORMAL.x);
	BINORMAL = cross(NORMAL, TANGENT);
}

vec3 unpack(vec3 n, float much) {
	n.xy = (n.xy * 2.0 - 1.0) * much;
	return vec3(n.xy, sqrt(max(0.0, 1.0 - dot(n.xy / much, n.xy / much))));
}

void fragment() {
	vec3 much = texture(paint, (place.xz - land.x) * land.y).rgb;
	much /= max(much.r + much.g + much.b, 1e-3);
	vec3 colour = vec3(0.0), normal = vec3(0.0), orm = vec3(0.0);
	vec4 zone = texture(biome_map, (place.xz - biome_land.x) * biome_land.y);
	vec2 more = texture(biome_map_more, (place.xz - biome_land.x) * biome_land.y).rg;
	float open = max(1.0 - dot(zone, vec4(1.0)) - more.r - more.g, 0.0);
	// Outside of these the hardware would not know how fast the pictures shrink.
	vec2 a = place.xz / metres.x, b = place.xz / metres.y, c = place.xz / metres.z;
	vec2 ax = dFdx(a), ay = dFdy(a), bx = dFdx(b), by = dFdy(b), cx = dFdx(c), cy = dFdy(c);
	if (much.r > 0.004) {
		vec2 da = place.xz / metres_of.x, db = place.xz / metres_of.y, dc = place.xz / metres_of.z, dd = place.xz / metres_of.w;
		vec2 px = dFdx(place.xz), py = dFdy(place.xz);
		vec4 forest = zone.r > 0.004 ? textureGrad(forest_colour, da, px / metres_of.x, py / metres_of.x) : vec4(0.0);
		vec4 moor = zone.g > 0.004 ? textureGrad(moor_colour, db, px / metres_of.y, py / metres_of.y) : vec4(0.0);
		vec4 salt = zone.b > 0.004 ? textureGrad(salt_colour, dc, px / metres_of.z, py / metres_of.z) : vec4(0.0);
		vec4 ash = zone.a > 0.004 ? textureGrad(ash_colour, dd, px / metres_of.w, py / metres_of.w) : vec4(0.0);
		vec2 de = place.xz / metres_more.x, df = place.xz / metres_more.y;
		vec4 snow = more.r > 0.004 ? textureGrad(snow_colour, de, px / metres_more.x, py / metres_more.x) : vec4(0.0);
		vec4 shore = more.g > 0.004 ? textureGrad(shore_colour, df, px / metres_more.y, py / metres_more.y) : vec4(0.0);
		// Where two meet the higher one covers the lower: a ragged border, not a haze.
		float rye = open;
		vec4 part = zone * (0.25 + vec4(forest.a, moor.a, salt.a, ash.a));
		vec2 last = more * (0.25 + vec2(snow.a, shore.a));
		last *= last * last;
		rye *= 0.75;
		part *= part * part;
		rye *= rye * rye;
		float all = max(rye + part.r + part.g + part.b + part.a + last.r + last.g, 1e-5);
		last /= all;
		part /= all;
		rye /= all;
		vec3 top = forest.rgb * part.r + moor.rgb * part.g + salt.rgb * part.b + ash.rgb * part.a + snow.rgb * last.r + shore.rgb * last.g, slope = vec3(0.0), kind = vec3(1.0, dot(part, rough_of) + dot(last, rough_more), 0.0);
		if (rye > 0.004) {
			vec3 m = textureGrad(heath_orm, a, ax, ay).rgb;
			top += textureGrad(heath_colour, a, ax, ay).rgb * rye_tint * rye;
			slope += unpack(textureGrad(heath_normal, a, ax, ay).rgb, bump.x) * rye;
			kind.x = mix(1.0, m.r, rye);
			kind.y += (1.0 - (1.0 - m.g) * smoothness.x) * rye;
		}
		if (part.r > 0.004) slope += unpack(textureGrad(forest_normal, da, px / metres_of.x, py / metres_of.x).rgb, bump_of.x) * part.r;
		if (part.g > 0.004) slope += unpack(textureGrad(moor_normal, db, px / metres_of.y, py / metres_of.y).rgb, bump_of.y) * part.g;
		if (part.b > 0.004) slope += unpack(textureGrad(salt_normal, dc, px / metres_of.z, py / metres_of.z).rgb, bump_of.z) * part.b;
		if (part.a > 0.004) slope += unpack(textureGrad(ash_normal, dd, px / metres_of.w, py / metres_of.w).rgb, bump_of.w) * part.a;
		if (last.r > 0.004) slope += unpack(textureGrad(snow_normal, de, px / metres_more.x, py / metres_more.x).rgb, bump_more.x) * last.r;
		if (last.g > 0.004) slope += unpack(textureGrad(shore_normal, df, px / metres_more.y, py / metres_more.y).rgb, bump_more.y) * last.g;
		colour += top * much.r;
		normal += slope * much.r;
		orm += kind * much.r;
	}
	vec3 path = mud_tint[0] * open + mud_tint[1] * zone.r + mud_tint[2] * zone.g + mud_tint[3] * zone.b + mud_tint[4] * zone.a + mud_tint[5] * more.r + mud_tint[6] * more.g;
	vec3 crag = rock_tint[0] * open + rock_tint[1] * zone.r + rock_tint[2] * zone.g + rock_tint[3] * zone.b + rock_tint[4] * zone.a + rock_tint[5] * more.r + rock_tint[6] * more.g;
	if (much.g > 0.004) {
		vec3 m = textureGrad(mud_orm, b, bx, by).rgb;
		colour += textureGrad(mud_colour, b, bx, by).rgb * path * much.g;
		normal += unpack(textureGrad(mud_normal, b, bx, by).rgb, bump.y) * much.g;
		orm += vec3(m.r, 1.0 - (1.0 - m.g) * smoothness.y, 0.0) * much.g;
	}
	if (much.b > 0.004) {
		vec3 m = textureGrad(mud_orm, c, cx, cy).rgb;
		colour += textureGrad(mud_colour, c, cx, cy).rgb * crag * much.b;
		normal += unpack(textureGrad(mud_normal, c, cx, cy).rgb, bump.z) * much.b;
		orm += vec3(m.r, 1.0 - (1.0 - m.g) * smoothness.z, 0.0) * much.b;
	}
	// The sea has just been here. Only at the beach: elsewhere low ground is as dry as any.
	float wet = (1.0 - smoothstep(SEA + 0.25, SEA + 1.1, place.y)) * smoothstep(0.2, 0.6, more.g);
	colour *= mix(1.0, 0.5, wet);
	orm.g = mix(orm.g, 0.3, wet * 0.85);
	normal = mix(normal, vec3(0.0, 0.0, 1.0), wet * 0.6);
	ALBEDO = min(colour, vec3(0.92));
	NORMAL_MAP = normalize(normal) * 0.5 + 0.5;
	AO = orm.r;
	ROUGHNESS = orm.g;
	METALLIC = 0.0;
	// Close by the snow itself lies on top (snow.gdshader). From afar only its colour is left.
	vec2 points = vec2(textureSize(snow_land, 0));
	float white = smoothstep(0.03, 0.16, texture(snow_land, ((place.xz - biome_land.x) * biome_land.y * (points - 1.0) + 0.5) / points).g);
	ALBEDO = mix(ALBEDO, vec3(0.85, 0.89, 0.95), white);
	NORMAL_MAP = mix(NORMAL_MAP, vec3(0.5, 0.5, 1.0), white * 0.8);
	AO = mix(AO, 1.0, white);
	ROUGHNESS = mix(ROUGHNESS, 0.85, white);
}
