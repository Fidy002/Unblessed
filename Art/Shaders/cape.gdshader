// Heavy wool without any shine. The colour of whoever wears it is multiplied over it, a weave of fine threads lies on top.
shader_type spatial;
render_mode cull_disabled, specular_disabled;

uniform sampler2D colour : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D relief : hint_normal, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D weave : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D weave_relief : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 tint : source_color = vec4(0.64, 0.62, 0.59, 1.0);
uniform vec2 threads = vec2(8.0, 12.0);
uniform float depth = 0.8;
instance uniform vec4 dye : source_color = vec4(1.0);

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
}
