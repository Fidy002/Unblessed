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
uniform sampler2D ash_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable; // fine ash; under it the crust, and scree
uniform sampler2D ash_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D crust_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D crust_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D scree_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D scree_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D vary : filter_linear_mipmap, repeat_enable; // slow noise: which part of a picture, light and dark, what lies where, warm and cold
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
uniform vec4 metres_of = vec4(3.4, 3.8, 9.0, 4.5); // of forest, heath, salt and ash
uniform vec2 metres_ash = vec2(4.2, 3.7); // of its crust and its scree
uniform vec2 bump_ash = vec2(1.0, 1.1);
uniform vec2 calm = vec2(35.0, 220.0); // metres from the eye: from where on pictures lose their detail, and where nothing of it is left
uniform vec4 bump_of = vec4(1.1, 1.1, 1.0, 1.0);
uniform vec4 rough_of = vec4(0.95, 0.96, 0.62, 0.93);
uniform vec2 metres_more = vec2(5.0, 4.4); // of snow and shore
uniform vec2 bump_more = vec2(0.8, 1.0);
uniform vec2 rough_more = vec2(0.72, 0.94);
const float SEA = -20.0; // Coast.Sea
// Paths and rock, for rye, forest, heath, salt, ash, snow and shore.
const vec3 mud_tint[7] = { vec3(1.35, 1.1, 0.85), vec3(0.75, 0.68, 0.6), vec3(1.05, 0.88, 0.86), vec3(3.4, 3.5, 3.7), vec3(0.42, 0.42, 0.46), vec3(3.0, 3.35, 4.1), vec3(2.0, 1.75, 1.45) };
const vec3 rock_tint[7] = { vec3(0.95, 0.84, 0.7), vec3(0.5, 0.56, 0.5), vec3(0.72, 0.7, 0.78), vec3(2.6, 2.75, 3.0), vec3(0.3, 0.29, 0.32), vec3(0.75, 0.82, 0.95), vec3(0.85, 0.78, 0.68) };

// How much light and dark differ over many metres.
const float differ[7] = { 0.3, 0.35, 0.3, 0.1, 0.42, 0.06, 0.16 };

varying vec3 place;
varying float level; // 1 where the land is flat

void vertex() {
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	level = normalize(mat3(MODEL_MATRIX) * NORMAL).y;
	TANGENT = normalize(vec3(1.0, 0.0, 0.0) - NORMAL * NORMAL.x);
	BINORMAL = cross(NORMAL, TANGENT);
}

vec3 unpack(vec3 n, float much) {
	n.xy = (n.xy * 2.0 - 1.0) * much;
	return vec3(n.xy, sqrt(max(0.0, 1.0 - dot(n.xy / much, n.xy / much))));
}

// Every few metres another part of the picture, so that it is not seen to repeat. Where in it, here and in the next patch, and how far over to that one.
struct Cast { vec2 here; vec2 next; float over; };

vec4 pick(sampler2D what, vec2 at, vec2 px, vec2 py, Cast cast) {
	vec4 a = cast.over < 0.996 ? textureGrad(what, at + cast.here, px, py) : vec4(0.0);
	vec4 b = cast.over > 0.004 ? textureGrad(what, at + cast.next, px, py) : vec4(0.0);
	return mix(a, b, cast.over);
}

vec3 slant(sampler2D what, vec2 at, vec2 px, vec2 py, Cast cast, float much) {
	vec3 a = cast.over < 0.996 ? textureGrad(what, at + cast.here, px, py).rgb : vec3(0.0);
	vec3 b = cast.over > 0.004 ? textureGrad(what, at + cast.next, px, py).rgb : vec3(0.0);
	return unpack(mix(a, b, cast.over), much);
}

vec3 kinds(sampler2D what, vec2 at, vec2 px, vec2 py, Cast cast) {
	vec3 a = cast.over < 0.996 ? textureGrad(what, at + cast.here, px, py).rgb : vec3(0.0);
	vec3 b = cast.over > 0.004 ? textureGrad(what, at + cast.next, px, py).rgb : vec3(0.0);
	return mix(a, b, cast.over);
}

void fragment() {
	vec3 much = texture(paint, (place.xz - land.x) * land.y).rgb;
	much /= max(much.r + much.g + much.b, 1e-3);
	vec3 colour = vec3(0.0), normal = vec3(0.0), orm = vec3(0.0);
	vec4 zone = texture(biome_map, (place.xz - biome_land.x) * biome_land.y);
	vec2 more = texture(biome_map_more, (place.xz - biome_land.x) * biome_land.y).rg;
	float open = max(1.0 - dot(zone, vec4(1.0)) - more.r - more.g, 0.0);
	vec4 near_by = texture(vary, place.xz / 97.0);
	vec4 wide = texture(vary, vec2(place.x * 0.8 - place.z * 0.6, place.x * 0.6 + place.z * 0.8) / 410.0);
	float patch_ = near_by.r * 5.0, first = floor(patch_);
	Cast cast = Cast(fract(first * vec2(0.618, 0.381)), fract((first + 1.0) * vec2(0.618, 0.381)), smoothstep(0.35, 0.65, patch_ - first));
	// Outside of the ifs, inside the hardware would not know how fast the pictures shrink. Further off they shrink faster than they have to.
	float away = smoothstep(calm.x, calm.y, length(VERTEX)), close = 1.0 - away;
	vec2 px = dFdx(place.xz) * (1.0 + away * 7.0), py = dFdy(place.xz) * (1.0 + away * 7.0);
	vec2 a = place.xz / metres.x, b = place.xz / metres.y, c = place.xz / metres.z;
	vec2 ax = px / metres.x, ay = py / metres.x, bx = px / metres.y, by = py / metres.y, cx = px / metres.z, cy = py / metres.z;
	if (much.r > 0.004) {
		vec2 da = place.xz / metres_of.x, db = place.xz / metres_of.y, dc = place.xz / metres_of.z, dd = place.xz / metres_of.w;
		vec4 forest = zone.r > 0.004 ? pick(forest_colour, da, px / metres_of.x, py / metres_of.x, cast) : vec4(0.0);
		vec4 moor = zone.g > 0.004 ? pick(moor_colour, db, px / metres_of.y, py / metres_of.y, cast) : vec4(0.0);
		vec4 salt = zone.b > 0.004 ? pick(salt_colour, dc, px / metres_of.z, py / metres_of.z, cast) : vec4(0.0);
		// The crust is torn open where the wind has taken the ash; scree lies on slopes and in a few fields. Ash fills whatever is low in them.
		vec4 ash = vec4(0.0);
		vec3 made = vec3(0.0); // of fine ash, crust, scree
		vec2 ea = place.xz / metres_ash.x, eb = place.xz / metres_ash.y;
		if (zone.a > 0.004) {
			float bare = smoothstep(0.42, 0.66, near_by.g * 0.6 + wide.b * 0.4 + (1.0 - level) * 0.35);
			float stony = smoothstep(0.60, 0.78, near_by.b * 0.65 + wide.g * 0.35 + (1.0 - level) * 0.9);
			vec4 fine = pick(ash_colour, dd, px / metres_of.w, py / metres_of.w, cast);
			vec4 crust = bare > 0.004 ? pick(crust_colour, ea, px / metres_ash.x, py / metres_ash.x, cast) : vec4(0.0);
			vec4 scree = stony > 0.004 ? pick(scree_colour, eb, px / metres_ash.y, py / metres_ash.y, cast) : vec4(0.0);
			float crusty = smoothstep(-0.12, 0.12, crust.a + bare * 1.6 - 1.3) * step(0.004, bare);
			float strewn = smoothstep(-0.07, 0.07, scree.a + stony * 1.3 - 1.05) * step(0.004, stony);
			made = vec3((1.0 - crusty) * (1.0 - strewn), crusty * (1.0 - strewn), strewn);
			ash = fine * made.x + crust * made.y + scree * made.z;
		}
		vec2 de = place.xz / metres_more.x, df = place.xz / metres_more.y;
		vec4 snow = more.r > 0.004 ? pick(snow_colour, de, px / metres_more.x, py / metres_more.x, cast) : vec4(0.0);
		vec4 shore = more.g > 0.004 ? pick(shore_colour, df, px / metres_more.y, py / metres_more.y, cast) : vec4(0.0);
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
			vec3 m = kinds(heath_orm, a, ax, ay, cast);
			top += pick(heath_colour, a, ax, ay, cast).rgb * rye_tint * rye;
			if (close > 0.004) slope += slant(heath_normal, a, ax, ay, cast, bump.x) * rye;
			kind.x = mix(1.0, m.r, rye);
			kind.y += (1.0 - (1.0 - m.g) * smoothness.x) * rye;
		}
		if (part.r * close > 0.004) slope += slant(forest_normal, da, px / metres_of.x, py / metres_of.x, cast, bump_of.x) * part.r;
		if (part.g * close > 0.004) slope += slant(moor_normal, db, px / metres_of.y, py / metres_of.y, cast, bump_of.y) * part.g;
		if (part.b * close > 0.004) slope += slant(salt_normal, dc, px / metres_of.z, py / metres_of.z, cast, bump_of.z) * part.b;
		if (part.a * close > 0.004) {
			if (made.x > 0.004) slope += slant(ash_normal, dd, px / metres_of.w, py / metres_of.w, cast, bump_of.w) * part.a * made.x;
			if (made.y > 0.004) slope += slant(crust_normal, ea, px / metres_ash.x, py / metres_ash.x, cast, bump_ash.x) * part.a * made.y;
			if (made.z > 0.004) slope += slant(scree_normal, eb, px / metres_ash.y, py / metres_ash.y, cast, bump_ash.y) * part.a * made.z;
		}
		if (last.r * close > 0.004) slope += slant(snow_normal, de, px / metres_more.x, py / metres_more.x, cast, bump_more.x) * last.r;
		if (last.g * close > 0.004) slope += slant(shore_normal, df, px / metres_more.y, py / metres_more.y, cast, bump_more.y) * last.g;
		colour += top * much.r;
		normal += slope * much.r;
		orm += kind * much.r;
	}
	vec3 path = mud_tint[0] * open + mud_tint[1] * zone.r + mud_tint[2] * zone.g + mud_tint[3] * zone.b + mud_tint[4] * zone.a + mud_tint[5] * more.r + mud_tint[6] * more.g;
	vec3 crag = rock_tint[0] * open + rock_tint[1] * zone.r + rock_tint[2] * zone.g + rock_tint[3] * zone.b + rock_tint[4] * zone.a + rock_tint[5] * more.r + rock_tint[6] * more.g;
	if (much.g > 0.004) {
		vec3 m = kinds(mud_orm, b, bx, by, cast);
		colour += pick(mud_colour, b, bx, by, cast).rgb * path * much.g;
		if (close > 0.004) normal += slant(mud_normal, b, bx, by, cast, bump.y) * much.g;
		orm += vec3(m.r, 1.0 - (1.0 - m.g) * smoothness.y, 0.0) * much.g;
	}
	if (much.b > 0.004) {
		vec3 m = kinds(mud_orm, c, cx, cy, cast);
		colour += pick(mud_colour, c, cx, cy, cast).rgb * crag * much.b;
		if (close > 0.004) normal += slant(mud_normal, c, cx, cy, cast, bump.z) * much.b;
		orm += vec3(m.r, 1.0 - (1.0 - m.g) * smoothness.z, 0.0) * much.b;
	}
	// Lighter and darker, warmer and colder over many metres.
	float swing = differ[0] * open + differ[1] * zone.r + differ[2] * zone.g + differ[3] * zone.b + differ[4] * zone.a + differ[5] * more.r + differ[6] * more.g;
	colour *= 1.0 + ((near_by.g - 0.5) * 0.9 + (wide.g - 0.5) * 1.4) * swing;
	colour *= 1.0 + vec3(0.5, 0.05, -0.5) * (wide.a - 0.5) * swing;
	normal = mix(vec3(0.0, 0.0, 1.0), normal, close);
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
