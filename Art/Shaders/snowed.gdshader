// Stone, rock and wood from elsewhere, brought to the colours of this land and snowed in. The picture only says how much lighter or darker and how
// rough a place is; its colour comes from "aim", so pieces of different origin go together. Snow lies on whatever looks up, and is blown
// against the foot of everything, up from the snow that really lies there (Snow.cs). It is the same snow, lit the same way.
shader_type spatial;

uniform vec4 aim : source_color = vec4(0.38, 0.4, 0.45, 1.0); // its colour on the whole
uniform sampler2D colour_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_map : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable; // occlusion, roughness, metal
uniform sampler2D normal_map : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D height_map : hint_default_white, filter_linear_mipmap, repeat_enable; // white: the highest
uniform sampler2D grain_map : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable; // fine stone, the same on all of them
uniform sampler2D snow_map : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 mean = vec3(0.2); // of the picture, linear
uniform float hue : hint_range(0.0, 1.0) = 0.25; // how much of its own colours it keeps. Moss keeps nothing
uniform float contrast : hint_range(0.0, 2.0) = 0.9;
uniform float rough : hint_range(0.0, 1.0) = 0.8; // on the whole
uniform float rough_mean = 0.75; // of the picture
uniform float shade : hint_range(0.0, 1.0) = 0.7; // how much of its occlusion counts; 0 if the picture has none
uniform float metal : hint_range(0.0, 1.0) = 0.0;
uniform float bump = 1.0;
uniform float grain : hint_range(0.0, 1.0) = 0.3;
uniform float grain_metres = 1.7;
uniform float tile = 1.0;
uniform float depth = 0.0; // metres from the highest stone to the bottom of a joint
uniform float snow_line : hint_range(-1.0, 1.5) = 0.6; // how far it has to look up to carry snow: 1 straight up, 0 upright. Above 1.3: never
uniform float drift = 0.55; // metres the snow is blown up at its foot
global uniform sampler2D snow_land : filter_linear, repeat_disable; // height of the ground, depth of the snow on it
global uniform vec2 biome_land;

const vec3 FRESH = vec3(0.93, 0.95, 0.98), DEEP = vec3(0.62, 0.76, 0.93); // Art/Land/Snow.tres
const float FAR = 40.0; // metres; beyond them no depth is pretended

varying vec3 place;
varying float white;

float hash(vec2 p) {
	vec3 q = fract(p.xyx * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + 1.0), f.x), f.y);
}

void vertex() {
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	UV *= tile;
}

void fragment() {
	vec2 uv = UV, dx = dFdx(uv), dy = dFdy(uv);
	vec3 n = normalize(NORMAL);
	float near = 1.0 - smoothstep(FAR * 0.6, FAR, length(VERTEX)), deep = 0.0;
	if (depth > 0.0 && near > 0.0) {
		// As in relief.gdshader: a way along the surface in metres becomes one on the picture.
		vec3 px = dFdx(VERTEX), py = dFdy(VERTEX), rx = cross(py, n), ry = cross(n, px);
		float area = dot(px, rx), facing = max(dot(VIEW, n), 0.0);
		area = abs(area) < 1e-10 ? 1e-10 : area;
		vec3 aside = n * dot(VIEW, n) - VIEW;
		vec2 travel = (dx * dot(aside, rx) + dy * dot(aside, ry)) / area * (depth * near / (facing + 0.45));
		travel *= min(1.0, 0.05 / max(length(travel), 1e-5));
		int steps = int(mix(20.0, 8.0, facing));
		float layer = 1.0 / float(steps), at = 0.0, before = 0.0, under = 0.0, above = 0.0;
		for (int i = 0; i <= steps; i++) {
			under = 1.0 - textureGrad(height_map, uv + travel * at, dx, dy).r - at;
			if (under <= 0.0) break;
			above = under;
			before = at;
			at += layer;
		}
		uv += travel * clamp(mix(before, at, above / max(above - under, 1e-4)), 0.0, 1.0);
		deep = (1.0 - textureGrad(height_map, uv, dx, dy).r) * near;
	}

	const vec3 eye = vec3(0.2126, 0.7152, 0.0722);
	vec3 seen = textureGrad(colour_map, uv, dx, dy).rgb, orm = textureGrad(orm_map, uv, dx, dy).rgb;
	float light = dot(seen, eye) / dot(mean, eye);
	vec3 own = seen / max(dot(seen, eye), 1e-3) * dot(mean, eye) / mean;
	float moss = smoothstep(1.02, 1.2, own.g / max(own.r, 1e-3));
	own = mix(vec3(1.0), clamp(own, vec3(0.5), vec3(1.8)), hue * (1.0 - moss));
	vec3 colour = aim.rgb * own * pow(clamp(light, 0.05, 4.0), contrast);
	colour *= 1.0 + 0.25 * (noise(vec2(place.x + place.y * 0.8, place.z - place.y * 0.6) / 5.3) - 0.5); // no two stretches are quite alike
	colour *= 1.0 - 0.45 * deep;

	vec3 bumps = textureGrad(normal_map, uv, dx, dy).xyz * 2.0 - 1.0;
	bumps.xy *= bump;
	bumps.z = sqrt(max(1.0 - dot(bumps.xy, bumps.xy), 0.05));
	mat3 to_world = mat3(INV_VIEW_MATRIX);
	vec3 plain = normalize(to_world * n), normal = normalize(to_world * (normalize(TANGENT) * bumps.x + normalize(BINORMAL) * bumps.y + n * bumps.z));
	// The grain lies on the side it mostly looks to.
	vec3 side = abs(plain), way = sign(plain);
	vec2 on = (side.y > side.x && side.y > side.z ? place.xz : side.x > side.z ? place.zy : place.xy) / grain_metres;
	vec2 fine = (texture(grain_map, on).xy * 2.0 - 1.0) * grain;
	normal = normalize(normal + (side.y > side.x && side.y > side.z ? vec3(fine.x, 0.0, fine.y) : side.x > side.z ? vec3(0.0, fine.y, fine.x) : vec3(fine.x, fine.y, 0.0)));

	// ---------- snow ----------
	vec2 points = vec2(textureSize(snow_land, 0));
	vec2 land = texture(snow_land, ((place.xz - biome_land.x) * biome_land.y * (points - 1.0) + 0.5) / points).rg;
	float ragged = noise(place.xz / 1.3 + place.y * 0.4) * 0.6 + noise(place.zx / 0.27 + place.y) * 0.4;
	float up = mix(plain.y, normal.y, 0.45) + (ragged - 0.5) * 0.3;
	float lies = smoothstep(snow_line - 0.07, snow_line + 0.07, up);
	// In the joints and lees at the foot it holds higher up.
	float high = (place.y - land.x - land.y) / max(drift * (0.25 + 1.2 * ragged), 1e-3) - (normal.y - plain.y) * 0.8;
	float foot = drift > 0.0 ? (1.0 - smoothstep(0.75, 1.0, high)) * smoothstep(-0.35, 0.0, plain.y) : 0.0;
	white = max(lies, foot);
	vec2 soft = texture(snow_map, place.xz / 1.9).xy * 2.0 - 1.0;
	vec3 laid = normalize(mix(plain, vec3(0.0, 1.0, 0.0), 0.25) + vec3(soft.x, 0.0, soft.y) * 0.3);
	normal = normalize(mix(normal, laid, white));
	NORMAL = normalize(mat3(VIEW_MATRIX) * normal);

	ALBEDO = mix(min(colour, vec3(0.9)), FRESH, white);
	AO = mix(mix(1.0, orm.r, shade) * (1.0 - 0.4 * deep), 1.0, white * 0.85);
	AO_LIGHT_AFFECT = 0.2;
	ROUGHNESS = mix(clamp(rough + (orm.g - rough_mean) * 0.7, 0.3, 1.0), 0.85, white);
	METALLIC = orm.b * metal * (1.0 - white);
	SPECULAR = mix(0.5, 0.25, white);
}

// Godot's own light on stone; into snow it goes a little and comes out bluish, see snow.gdshader.
void light() {
	float straight = dot(NORMAL, LIGHT), nl = clamp(straight, 0.0, 1.0), around = clamp((straight + 0.35) / 1.35, 0.0, 1.0);
	vec3 through = mix(vec3(nl), around * mix(DEEP, vec3(1.0), nl), 0.45 * white);
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * through / PI;
	if (nl > 0.0) {
		vec3 h = normalize(LIGHT + VIEW), f0 = mix(vec3(0.08 * SPECULAR_AMOUNT), ALBEDO, METALLIC);
		float nh = clamp(dot(NORMAL, h), 0.0, 1.0), nv = max(dot(NORMAL, VIEW), 1e-3), lh = clamp(dot(LIGHT, h), 0.0, 1.0);
		float a = max(ROUGHNESS * ROUGHNESS, 2e-3), a2 = a * a, d = nh * nh * (a2 - 1.0) + 1.0;
		vec3 f = f0 + (1.0 - f0) * pow(1.0 - lh, 5.0);
		SPECULAR_LIGHT += LIGHT_COLOR * ATTENUATION * f * (a2 / (PI * d * d) * (0.5 / max(mix(2.0 * nl * nv, nl + nv, a), 1e-4)) * nl);
	}
}
