// Flesh, and whatever grew on it, as it was painted. Every wearer has its own tint. Coats lay a second material over it, see coat.gdshader.
shader_type spatial;

uniform sampler2D colour_map : source_color, hint_default_white, filter_linear_mipmap_anisotropic;
uniform sampler2D normal_map : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D orm_map : hint_default_white, filter_linear_mipmap; // occlusion, roughness, metal; alpha: 1 where there is bare skin
uniform sampler2D glow_map : source_color, hint_default_black, filter_linear_mipmap;
uniform float rough = 1.0;
uniform float metal = 1.0;
uniform float glow_strength = 5.0;

instance uniform vec3 tint = vec3(1.0); // linear
instance uniform vec4 glow_colour : source_color = vec4(1.0, 0.45, 0.15, 1.0);
instance uniform float heat = 0.0; // 0 to 1: the whole thing glows, before it strikes

void fragment() {
	vec4 orm = texture(orm_map, UV);
	ALBEDO = texture(colour_map, UV).rgb * tint;
	NORMAL_MAP = texture(normal_map, UV).xyz;
	AO = orm.r;
	ROUGHNESS = orm.g * rough;
	METALLIC = orm.b * metal;
	EMISSION = texture(glow_map, UV).rgb * glow_strength
		+ glow_colour.rgb * heat * heat * (1.2 + 3.0 * pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.0));
}
