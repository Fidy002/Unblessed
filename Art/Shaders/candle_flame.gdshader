// The flame of a candle and the light in the air around it, on a square. All measures in flame heights from the tip of the wick.
shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_test_disabled, depth_draw_never, cull_disabled;

uniform vec4 flame = vec4(1.0, 0.0, 1.0, 2.6); // strength, bend, stretch, half the width of the square

void fragment() {
	vec2 p = (UV - 0.5) * vec2(2.0, -2.0) * flame.w;
	float round_ = length(p - vec2(0.0, 0.4)) / (flame.w - 0.4);
	vec3 halo = vec3(1.0, 0.4, 0.11) * 0.26 * exp(-round_ * round_ * 7.0) * clamp(1.0 - round_, 0.0, 1.0);
	p.x -= flame.y * p.y * p.y;
	p.y /= flame.z;
	float t = clamp((p.y + 0.14) / 1.14, 0.0, 1.0);
	float wide = 0.44 * sqrt(t) * pow(1.0 - t, 0.85);
	float across = abs(p.x) / max(wide, 1e-3);
	float body = (1.0 - smoothstep(0.55, 1.0, across)) * step(0.0001, t) * step(t, 0.9999);
	float heart = (1.0 - smoothstep(0.0, 0.95, across)) * (1.0 - smoothstep(0.25, 0.95, t));
	vec3 color = mix(vec3(1.0, 0.3, 0.04), vec3(1.0, 0.86, 0.5), heart);
	color = mix(color, vec3(0.2, 0.28, 0.9), 0.6 * (1.0 - smoothstep(0.0, 0.2, t))); // blue at the foot
	float alpha = body * mix(0.35, 0.95, smoothstep(0.0, 0.3, t));
	ALBEDO = (color * alpha + halo) * flame.x;
	ALPHA = alpha * flame.x;
}
