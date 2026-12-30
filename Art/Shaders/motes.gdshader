shader_type spatial;
render_mode skip_vertex_transform, cull_disabled, depth_draw_never, shadows_disabled, specular_disabled, diffuse_lambert_wrap;
#include "motes.gdshaderinc"
uniform sampler2D depth_texture : hint_depth_texture, repeat_disable, filter_nearest;
uniform float soft = 0.4;
uniform float clear = 0.0; // how much light from behind comes through

void vertex() {
	VERTEX = mote(VERTEX.xy, MODEL_MATRIX[3].xyz, COLOR.rgb, INSTANCE_CUSTOM, VIEW_MATRIX);
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz + vec3(0.0, 0.0, 0.6));
	dense = COLOR.a;
	gone = INSTANCE_CUSTOM.w;
	dye = unpack(INSTANCE_CUSTOM.z);
}

void fragment() {
	vec4 c = texture(picture, UV);
	float raw = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	float room = clamp((VERTEX.z - behind.z / behind.w) / max(soft, 0.001), 0.0, 1.0);
	ALBEDO = c.rgb * tint.rgb * dye;
	ALPHA = c.a * tint.a * dense * room;
	ROUGHNESS = 1.0;
	BACKLIGHT = ALBEDO * clear;
}
