// The corners of the picture are a little darker than its middle.
shader_type canvas_item;
render_mode unshaded;
uniform float strength : hint_range(0.0, 1.0) = 0.28;

void fragment() {
	vec2 off = (UV - 0.5) * strength * 3.0;
	// Half a grey of noise, or one would see rings in the dark.
	float grain = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715)))) - 0.5;
	COLOR = vec4(0.0, 0.0, 0.0, 1.0 - pow(max(1.0 - dot(off, off), 0.0), 0.6) + grain / 255.0);
}
