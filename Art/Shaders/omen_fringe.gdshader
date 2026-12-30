// Low flames of light along the edge of a circle, so that it is seen over high grass and from the side.
// Those of a wave are as high as one has to jump.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
uniform sampler2D pattern : filter_linear_mipmap, repeat_enable;
uniform vec3 middle;
uniform vec3 core;
uniform vec3 rim;
uniform float edge = 1.0;
uniform float share = 0.0;
uniform float behind = 1.1;
uniform float strength = 1.0;
varying float up;
varying float around;

void vertex() {
	up = VERTEX.y + 0.5;
	around = UV.x;
}

void fragment() {
	float turns = max(1.0, round(TAU * edge / 1.6));
	float a = texture(pattern, vec2(around * turns, up * 0.35 - TIME * 0.55)).b, b = texture(pattern, vec2(around * turns * 2.0 + 0.3, up * 0.5 - TIME * 0.9)).b;
	float flame = clamp((a * 0.65 + b * 0.35) * 1.5 - up * 1.05, 0.0, 1.0), foot = exp(-up * 7.0);
	float much = share < 0.0 ? 1.0 : smoothstep(0.0, 0.1, share) * (0.35 + 0.5 * share);
	ALBEDO = (rim * (flame * 1.1 + foot * 0.5) + core * (flame * flame * 0.8)) * much * strength;
}
