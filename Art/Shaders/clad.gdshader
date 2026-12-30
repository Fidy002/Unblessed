// A body made of up to four clean materials with sharp borders between them: engraved steel beside gold beside woven cloth.
// Where each lies comes from a map of distances to the borders, so a border is as sharp on a giant as on a small one. The materials
// are laid out on the body as it stood at rest, in metres, and not on its texture: they are fine everywhere and know no seams.
shader_type spatial;

uniform sampler2D zones : filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D relief : hint_normal, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D shade_map : hint_default_white, filter_linear_mipmap, repeat_disable;
uniform sampler2D glow_map : source_color, hint_default_black, filter_linear_mipmap, repeat_disable;
uniform sampler2D stuff_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D stuff_b : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D stuff_c : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D stuff_d : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D relief_a : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D relief_b : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D relief_c : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D relief_d : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 tint_a : source_color = vec4(1.0);
uniform vec4 tint_b : source_color = vec4(1.0);
uniform vec4 tint_c : source_color = vec4(1.0);
uniform vec4 tint_d : source_color = vec4(1.0);
uniform vec4 metal;
uniform vec4 dyed;
uniform vec4 span = vec4(0.6);
uniform vec4 rise;
uniform float bevel = 0.005;
uniform float reach = 0.015;
uniform float glow_strength = 5.0;
uniform float base_relief = 0.75;

instance uniform vec4 dye : source_color = vec4(1.0);
instance uniform vec4 glow_colour : source_color = vec4(1.0, 0.45, 0.15, 1.0);
instance uniform float glow = 1.0;
instance uniform float heat = 0.0; // 0 to 1: the whole thing glows, before it strikes

varying vec3 rest;
varying vec3 rest_normal;

void vertex() {
	rest = vec3(UV2, CUSTOM0.x);
	rest_normal = CUSTOM0.yzw;
}

void side(sampler2D colours, sampler2D reliefs, vec2 uv, vec2 dx, vec2 dy, float weight, inout vec3 colour, inout vec2 slope, inout float smoothness) {
	vec4 r = textureGrad(reliefs, uv, dx, dy);
	vec2 lean = r.xy * 2.0 - 1.0;
	slope = -lean / sqrt(max(1.0 - dot(lean, lean), 0.05)) * weight;
	smoothness += r.z * weight;
	colour += textureGrad(colours, uv, dx, dy).rgb * weight;
}

void stuff(sampler2D colours, sampler2D reliefs, vec3 tint, float dyes, float tile, vec3 p, vec3 n, vec3 px, vec3 py, out vec3 colour, out vec3 slope, out float smoothness) {
	vec3 w = pow(abs(n), vec3(8.0));
	w = max(w / (w.x + w.y + w.z) - 0.04, 0.0);
	w /= w.x + w.y + w.z;
	p /= tile; px /= tile; py /= tile;
	colour = vec3(0.0);
	smoothness = 0.0;
	vec2 x = vec2(0.0), y = vec2(0.0), z = vec2(0.0);
	if (w.x > 0.0) side(colours, reliefs, p.zy, px.zy, py.zy, w.x, colour, x, smoothness);
	if (w.y > 0.0) side(colours, reliefs, p.xz, px.xz, py.xz, w.y, colour, y, smoothness);
	if (w.z > 0.0) side(colours, reliefs, p.xy, px.xy, py.xy, w.z, colour, z, smoothness);
	colour *= tint * mix(vec3(1.0), dye.rgb, dyes);
	slope = vec3(y.x + z.x, x.y + z.y, x.x + y.y);
}

void pick(int i, vec3 p, vec3 n, vec3 px, vec3 py, out vec3 colour, out vec3 slope, out float smoothness) {
	if (i == 0) stuff(stuff_a, relief_a, tint_a.rgb, dyed.x, span.x, p, n, px, py, colour, slope, smoothness);
	else if (i == 1) stuff(stuff_b, relief_b, tint_b.rgb, dyed.y, span.y, p, n, px, py, colour, slope, smoothness);
	else if (i == 2) stuff(stuff_c, relief_c, tint_c.rgb, dyed.z, span.z, p, n, px, py, colour, slope, smoothness);
	else stuff(stuff_d, relief_d, tint_d.rgb, dyed.w, span.w, p, n, px, py, colour, slope, smoothness);
}

// The normal of a surface that rises by so much over one pixel to the side and one pixel along the other way, in metres.
vec3 bend(vec3 place, vec3 normal, vec2 slope) {
	vec3 px = dFdx(place), py = dFdy(place), rx = cross(py, normal), ry = cross(normal, px);
	float area = dot(px, rx);
	return normalize(abs(area) * normal - sign(area) * (slope.x * rx + slope.y * ry) + normal * 1e-12);
}

void fragment() {
	vec3 n = normalize(rest_normal), px = dFdx(rest), py = dFdy(rest);
	vec2 ux = dFdx(UV), uy = dFdy(UV);
	vec4 zone = texture(zones, UV);
	int first = 0, second = 1;
	if (zone.y > zone.x) { first = 1; second = 0; }
	if (zone.z > zone[first]) { second = first; first = 2; } else if (zone.z > zone[second]) second = 2;
	if (zone.w > zone[first]) { second = first; first = 3; } else if (zone.w > zone[second]) second = 3;

	float inside = (zone[first] - zone[second]) * reach; // metres to the nearest border
	float pixel = max(max(length(px), length(py)), 1e-6);
	float share = clamp(0.5 + 0.5 * inside / pixel, 0.0, 1.0);
	vec3 colour, slope;
	float smoothness, shade = 1.0, metallic = metal[first];
	pick(first, rest, n, px, py, colour, slope, smoothness);
	vec2 climb = vec2(dot(slope, px), dot(slope, py));
	if (inside < max(bevel, 0.012) + pixel) {
		if (share < 1.0) {
			vec3 colour2, slope2;
			float smoothness2;
			pick(second, rest, n, px, py, colour2, slope2, smoothness2);
			colour = mix(colour2, colour, share);
			metallic = mix(metal[second], metallic, share);
			smoothness = mix(smoothness2, smoothness, share);
			climb = mix(vec2(dot(slope2, px), dot(slope2, py)), climb, share);
		}
		// The higher one has a rounded edge. Its slope is measured over at least a texel and a half, or the texels would show in it.
		float height = rise[first] - rise[second], t = clamp(inside / bevel, 0.0, 1.0);
		vec2 texels = vec2(textureSize(zones, 0));
		float far_x = max(1.0, 1.5 / max(length(ux * texels), 1e-4)), far_y = max(1.0, 1.5 / max(length(uy * texels), 1e-4));
		vec4 zx = textureLod(zones, UV + ux * far_x, 0.0) - textureLod(zones, UV - ux * far_x, 0.0);
		vec4 zy = textureLod(zones, UV + uy * far_y, 0.0) - textureLod(zones, UV - uy * far_y, 0.0);
		vec2 away = vec2((zx[first] - zx[second]) / (2.0 * far_x), (zy[first] - zy[second]) / (2.0 * far_y)) * reach;
		// From far away the edge is narrower than a pixel and must not glitter.
		climb += away * (height * 0.75 * (1.0 - t * t) / bevel) * clamp(2.0 - pixel / bevel, 0.0, 1.0);
		// The lower one lies in the shade of the higher one, and a fine dark line parts them.
		if (height < 0.0) shade *= 1.0 - 0.6 * exp(-inside / 0.004);
		shade *= 1.0 - 0.45 * exp(-inside / 0.0009) * clamp(1.5 - pixel / 0.003, 0.0, 1.0);
	}

	vec2 painted = (texture(relief, UV).xy * 2.0 - 1.0) * base_relief;
	vec3 normal = normalize(TANGENT * painted.x + BINORMAL * painted.y + NORMAL * sqrt(max(1.0 - dot(painted, painted), 0.05)));
	// A giant's grooves are as much deeper as they are wider.
	float size = sqrt(length(cross(dFdx(VERTEX), dFdy(VERTEX))) / max(length(cross(px, py)), 1e-12));
	NORMAL = bend(VERTEX, normal, climb * size);

	float open = texture(shade_map, UV).r;
	ALBEDO = colour * shade * mix(0.72, 1.0, open);
	METALLIC = metallic;
	ROUGHNESS = 1.0 - smoothness;
	SPECULAR = 0.5;
	AO = mix(0.4, 1.0, open) * shade;
	AO_LIGHT_AFFECT = 0.3;
	// The painted glow is never quite black.
	EMISSION = max(texture(glow_map, UV).rgb - 0.04, 0.0) * glow_colour.rgb * (glow_strength * glow)
		+ glow_colour.rgb * heat * heat * (1.2 + 3.0 * pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.0));
}
