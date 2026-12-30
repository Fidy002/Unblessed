// The inner side of a banderole, seen across from the outer one.
shader_type spatial;
render_mode unshaded, blend_mix, cull_front, depth_draw_never, shadows_disabled, fog_disabled;

#define INSIDE
#include "res://Art/Shaders/ban_band.gdshaderinc"
