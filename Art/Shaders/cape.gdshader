// Heavy wool without any shine. The colour of whoever wears it is multiplied over it, a weave of fine threads lies on top.
shader_type spatial;
render_mode cull_disabled;
#include "blood.gdshaderinc"

uniform sampler2D colour : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D relief : hint_normal, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D weave : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D weave_relief : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 tint : source_color = vec4(0.64, 0.62, 0.59, 1.0);
uniform vec2 threads = vec2(8.0, 12.0);
uniform float depth = 0.8;
instance uniform vec4 dye : source_color = vec4(1.0);

uniform sampler2D blood_cloth : filter_linear, repeat_disable; // the outer side of the cloth, and below it the inner one
const float WIDE = 49.0, HIGH = 35.0; // points of the cloth, see CapeCloth.Sheet

varying flat float inner;

void vertex() {
	inner = VERTEX_ID >= int(WIDE * HIGH) ? 1.0 : 0.0;
}

vec2 cloth(vec2 uv) {
	uv = clamp(uv, vec2(0.0), vec2(1.0));
	return texture(blood_cloth, vec2((uv.x * (WIDE - 1.0) + 0.5) / WIDE, (uv.y * (HIGH - 1.0) + 0.5) / (HIGH * 2.0) + inner * 0.5)).rg;
}

void fragment() {
	vec4 c = texture(colour, UV);
	float seen = ALPHA; // less than 1 while he fades before the eye
	ALPHA = c.a * seen;
	ALPHA_SCISSOR_THRESHOLD = 0.5 * seen;
	ALBEDO = c.rgb * tint.rgb * dye.rgb * min(texture(weave, UV * threads).rgb * 2.0, vec3(2.0));
	vec2 large = (texture(relief, UV).xy * 2.0 - 1.0) * depth, fine = texture(weave_relief, UV * threads).xy * 2.0 - 1.0;
	vec2 both = large + fine;
	NORMAL = normalize(TANGENT * both.x + BINORMAL * both.y + NORMAL * sqrt(max(1.0 - min(dot(both, both), 0.95), 0.05)));
	ROUGHNESS = 0.95;
	SPECULAR = 0.0;
	if (blood_on) {
		float much = blood_left(cloth(UV)), above = blood_left(cloth(UV - vec2(0.0, 0.085)));
		vec3 p = vec3(UV.x * 0.9, -UV.y * 1.3, inner * 0.17);
		Blood b = blood_at(p, vec3(dFdx(UV) * vec2(0.9, -1.3), 0.0), vec3(dFdy(UV) * vec2(0.9, -1.3), 0.0), much, above);
		ALBEDO = blood_colour(ALBEDO, b);
		ROUGHNESS = blood_rough(ROUGHNESS, b);
		SPECULAR = blood_shine * b.cover;
		NORMAL = blood_bend(dFdx(VERTEX), dFdy(VERTEX), NORMAL, b.slope);
	}
}
