// A drop of light that flies: white inside, soft at its rim, a little weaker towards its end. Whoever shot it sees it from behind.
shader_type spatial;
render_mode unshaded, blend_add, cull_back, depth_draw_never, shadows_disabled;

uniform vec3 tint : source_color = vec3(0.35, 0.62, 1.0);
uniform float strength = 2.2;

varying vec3 place;

void vertex() {
	place = VERTEX / 0.075;
	// Pointed at its end, round ahead, and never quite still.
	VERTEX.xy *= mix(0.55, 1.0, smoothstep(-1.0, 0.45, place.z)) * (1.0 + 0.07 * sin(TIME * 19.0 + place.z * 5.0));
}

void fragment() {
	float middle = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	float soft = middle * middle * mix(0.75, 1.0, smoothstep(-1.0, 0.3, place.z));
	ALBEDO = mix(tint, vec3(1.0), smoothstep(0.55, 0.95, middle)) * soft * strength;
}
