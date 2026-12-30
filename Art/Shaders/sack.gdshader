// Sackcloth with something painted on it. The first texture coordinates are metres on the cloth, the second lay the picture on it.
shader_type spatial;

uniform vec4 tint : source_color = vec4(1.0);
uniform sampler2D weave : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D weave_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D picture : source_color, hint_default_transparent, filter_linear_mipmap_anisotropic, repeat_disable;
uniform float span = 0.2; // metres until the weave repeats

void fragment() {
	vec2 uv = UV / span;
	float threads = 0.55 + 0.9 * texture(weave, uv).r;
	vec4 paint = texture(picture, UV2);
	ALBEDO = mix(tint.rgb, paint.rgb, paint.a * 0.95) * threads;
	NORMAL_MAP = texture(weave_normal, uv).rgb;
	NORMAL_MAP_DEPTH = 0.7;
	ROUGHNESS = 0.92;
	SPECULAR = 0.25;
}
