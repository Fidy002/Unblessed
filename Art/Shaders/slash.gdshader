// The light a blade leaves where it has cut. See BladeTrail.cs.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;
uniform sampler2D picture : source_color, filter_linear_mipmap, repeat_disable;

void fragment() {
	vec4 c = texture(picture, UV);
	ALBEDO = c.rgb * c.a * COLOR.rgb;
}
