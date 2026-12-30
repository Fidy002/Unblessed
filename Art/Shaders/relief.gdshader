// Stone. The mesh has the rounded shape of its blocks already where Tools/carve_stones.py was at work; what is finer than that,
// and all of it elsewhere, is followed along the line of sight into the picture. The low sun throws shadows into the joints.
shader_type spatial;

uniform vec4 tint : source_color = vec4(1.0);
uniform sampler2D colour_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_map : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable; // occlusion, roughness, metal
uniform sampler2D normal_map : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D relief_map : hint_default_black, filter_linear_mipmap, repeat_enable; // how deep it is: all of it, and what the mesh leaves out
uniform float tile = 1.0;
uniform float bump = 1.25;
uniform float depth = 0.0; // metres from the highest stone to the bottom of a joint
uniform float wear : hint_range(0.0, 1.0) = 0.0; // damp at the foot of a wall and in streaks below its top
uniform float vary : hint_range(0.0, 1.0) = 0.5; // no two stretches are quite alike, or one would see the picture repeat
global uniform vec3 sun_way; // towards it

const float FAR = 50.0; // metres; beyond them the normal map alone is enough

varying vec3 place;
varying float sunlit;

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
	float whole = COLOR.r, away = length(VERTEX), near = 1.0 - smoothstep(FAR * 0.7, FAR, away);
	sunlit = 1.0;
	if (depth > 0.0 && near > 0.0) {
		// A way along the surface in metres becomes one on the picture, however that lies on the mesh.
		vec3 n = normalize(NORMAL), px = dFdx(VERTEX), py = dFdy(VERTEX), rx = cross(py, n), ry = cross(n, px);
		float area = dot(px, rx);
		area = abs(area) < 1e-10 ? 1e-10 : area;
		float facing = max(dot(VIEW, n), 0.0);
		vec3 aside = n * dot(VIEW, n) - VIEW;
		// Offset limiting: at a flat angle the sight would slide endlessly far along the wall.
		vec2 travel = (dx * dot(aside, rx) + dy * dot(aside, ry)) / area * (depth / (facing + 0.45));
		travel *= min(1.0, 0.12 / max(length(travel), 1e-5));
		// Where one pixel covers more than the relief is deep there is nothing left to see.
		float seen = clamp(length(travel) / max(max(length(dx), length(dy)), 1e-6) * 0.5 - 0.5, 0.0, 1.0) * near;
		if (seen > 0.0) {
			int steps = int(mix(20.0, 8.0, facing));
			float layer = 1.0 / float(steps), at = 0.0, before = 0.0, under = 0.0, above = 0.0;
			for (int i = 0; i <= steps; i++) {
				vec2 r = textureGrad(relief_map, uv + travel * at, dx, dy).rg;
				under = mix(r.g, r.r, whole) - at;
				if (under <= 0.0) break;
				above = under;
				before = at;
				at += layer;
			}
			// Between the last point above the stone and the first one inside it.
			uv += travel * (clamp(mix(before, at, above / max(above - under, 1e-4)), 0.0, 1.0) * seen);
		}
		vec3 sun = (VIEW_MATRIX * vec4(sun_way, 0.0)).xyz;
		float high = dot(sun, n);
		if (high > 0.02) {
			vec3 along = sun - n * high;
			vec2 climb = (dx * dot(along, rx) + dy * dot(along, ry)) / area * (depth / max(high, 0.15));
			climb *= min(1.0, 0.16 / max(length(climb), 1e-5));
			vec2 r = textureGrad(relief_map, uv, dx, dy).rg;
			float low = mix(r.g, r.r, whole), most = 0.0;
			for (int i = 1; i <= 6; i++) {
				float up = low * float(i) / 7.0;
				r = textureGrad(relief_map, uv + climb * up, dx, dy).rg;
				most = max(most, low - up - mix(r.g, r.r, whole));
			}
			sunlit = 1.0 - clamp(most * 7.0 - 0.15, 0.0, 1.0) * near;
		}
	}

	float deep = depth > 0.0 ? textureGrad(relief_map, uv, dx, dy).r : 0.0;
	vec3 orm = textureGrad(orm_map, uv, dx, dy).rgb;
	vec3 colour = textureGrad(colour_map, uv, dx, dy).rgb * tint.rgb;
	vec2 wall = vec2(place.x + place.z * 0.7, place.y);
	colour *= 1.0 + vary * 0.36 * (noise(vec2(place.x + place.y * 0.8, place.z - place.y * 0.6) / 5.3) - 0.5);
	if (wear > 0.0) {
		float foot = mix(0.5, 1.0, clamp((wall.y - 0.05) / (0.6 + noise(vec2(wall.x * 0.8, 3.5))), 0.0, 1.0));
		float streak = 1.0 - 0.45 * clamp(noise(vec2(wall.x * 2.3, 11.5)) * 2.2 - 1.1, 0.0, 1.0) * clamp((wall.y - 1.5) / 4.0, 0.0, 1.0);
		colour *= mix(1.0, foot * streak, wear);
	}
	// Little of the sky reaches the bottom of a joint.
	ALBEDO = colour * mix(1.0, 0.35, deep);
	AO = orm.r * (1.0 - 0.5 * deep);
	ROUGHNESS = orm.g;
	METALLIC = orm.b;
	NORMAL_MAP = textureGrad(normal_map, uv, dx, dy).rgb;
	NORMAL_MAP_DEPTH = bump;
}

// Godot's own light, but for the shadows in the joints.
void light() {
	float shine = ATTENUATION * (LIGHT_IS_DIRECTIONAL ? sunlit : 1.0), nl = clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
	if (nl * shine > 0.0) {
		DIFFUSE_LIGHT += LIGHT_COLOR * (nl * shine / PI);
		vec3 h = normalize(LIGHT + VIEW), f0 = mix(vec3(0.04), ALBEDO, METALLIC);
		float nh = clamp(dot(NORMAL, h), 0.0, 1.0), nv = max(dot(NORMAL, VIEW), 1e-3), lh = clamp(dot(LIGHT, h), 0.0, 1.0);
		float a = max(ROUGHNESS * ROUGHNESS, 2e-3), a2 = a * a, d = nh * nh * (a2 - 1.0) + 1.0;
		float seen = 0.5 / max(mix(2.0 * nl * nv, nl + nv, a), 1e-4);
		vec3 f = f0 + (1.0 - f0) * pow(1.0 - lh, 5.0);
		SPECULAR_LIGHT += LIGHT_COLOR * f * (a2 / (PI * d * d) * seen * nl * shine * SPECULAR_AMOUNT);
	}
}
