// Torn flesh, clots and scraps: wet lumps full of thick blood. The colours come from Data/Blood.tres.
shader_type spatial;
#include "blood.gdshaderinc"

uniform sampler2D colour_map : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_map : hint_roughness_g, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_map : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;

void fragment() {
	vec3 flesh = texture(colour_map, UV).rgb;
	float light = clamp(dot(flesh, vec3(0.3, 0.5, 0.2)) * 9.0, 0.0, 1.0); // sinews and fat stand out a little
	ALBEDO = mix(mix(blood_thick, blood_fresh, light), flesh, 0.3 * light);
	NORMAL_MAP = texture(normal_map, UV).rgb;
	NORMAL_MAP_DEPTH = 1.2;
	AO = mix(1.0, texture(orm_map, UV).r, 0.6);
	ROUGHNESS = blood_dull * 0.85;
	SPECULAR = blood_shine;
}
