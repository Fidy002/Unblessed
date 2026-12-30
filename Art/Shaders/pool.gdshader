// Light that lies on the ground under somebody. It has no edge: it thins out unevenly and stirs a little.
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;

uniform vec3 tint : source_color = vec3(1.0, 0.6, 0.28);
uniform float share : hint_range(0.0, 1.0) = 0.0;

float spot(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float cloud(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(spot(i), spot(i + vec2(1, 0)), f.x), mix(spot(i + vec2(0, 1)), spot(i + vec2(1, 1)), f.x), f.y);
}

void fragment() {
	vec2 at = UV * 2.0 - 1.0;
	float uneven = cloud(at * 2.3 + TIME * 0.11) * 0.6 + cloud(at * 5.1 - TIME * 0.17) * 0.4;
	float left = clamp(1.0 - length(at) * (0.95 + 0.5 * (uneven - 0.3)), 0.0, 1.0);
	left *= smoothstep(1.0, 0.7, length(at));
	ALBEDO = mix(tint, vec3(1.0, 0.93, 0.8), left * left * 0.6);
	ALPHA = pow(left, 1.15) * share * (0.94 + 0.06 * sin(TIME * 1.7));
}
