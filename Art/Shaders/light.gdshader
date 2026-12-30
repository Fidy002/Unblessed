// Light that is added to what lies behind it, seen from both sides. How much of it is written in the colour of its corners.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;
instance uniform vec3 shine = vec3(1.0);

void fragment() { ALBEDO = COLOR.rgb * shine; }
