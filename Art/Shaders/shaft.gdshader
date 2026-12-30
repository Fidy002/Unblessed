// Light that falls on somebody from above, seen as a haze behind him: narrow at the top, wider and thinner towards the ground, soft at its sides.
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;

uniform vec3 tint : source_color = vec3(1.0, 0.94, 0.76);
uniform float share : hint_range(0.0, 1.0) = 0.0;

void fragment() {
	float across = (UV.x * 2.0 - 1.0) / mix(0.5, 0.95, UV.y);
	float side = clamp(1.0 - across * across, 0.0, 1.0);
	float rays = 0.88 + 0.07 * sin(across * 9.0 + TIME * 0.3) + 0.05 * sin(across * 21.0 - TIME * 0.45);
	ALBEDO = tint;
	ALPHA = side * side * rays * mix(0.95, 0.45, UV.y) * smoothstep(1.0, 0.85, UV.y) * share;
}
