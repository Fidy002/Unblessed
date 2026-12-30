shader_type spatial;
render_mode skip_vertex_transform, unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;
#include "motes.gdshaderinc"
uniform vec3 cools = vec3(1.0, 0.45, 0.2);

void vertex() {
	VERTEX = mote(VERTEX.xy, MODEL_MATRIX[3].xyz, COLOR.rgb, INSTANCE_CUSTOM, VIEW_MATRIX);
	NORMAL = vec3(0.0, 0.0, 1.0);
	dense = COLOR.a;
	gone = INSTANCE_CUSTOM.w;
	dye = unpack(INSTANCE_CUSTOM.z);
}

void fragment() {
	vec4 c = texture(picture, UV);
	ALBEDO = c.rgb * c.a * mix(tint.rgb, tint.rgb * cools, gone) * dye * strength * dense;
}
