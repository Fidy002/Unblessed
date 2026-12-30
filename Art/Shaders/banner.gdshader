// Heavy cloth with a woven pattern and a band of gold thread along both sides. It hangs from its upper edge and stirs in the wind.
shader_type spatial;
render_mode cull_disabled, diffuse_lambert_wrap;

uniform vec4 dye : source_color = vec4(0.72, 0.12, 0.1, 1.0);
uniform sampler2D weave : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D weave_relief : filter_linear_mipmap_anisotropic, repeat_enable; // slope, smoothness, height
uniform sampler2D gold : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D gold_relief : filter_linear_mipmap_anisotropic, repeat_enable;
uniform float repeats = 2.4; // per metre of the model
uniform float half_width = 0.55; // of the cloth, in metres of the model
uniform float band = 0.075;
uniform float windy = 1.0;

varying vec2 cloth;
varying vec3 right;
varying vec3 up;

void vertex() {
	cloth = VERTEX.xy;
	float low = clamp(-VERTEX.y / 2.75, 0.0, 1.0), own = dot(MODEL_MATRIX[3].xyz, vec3(1.7, 0.0, 2.3));
	// Only away from the wall, more towards the lower end.
	float swing = 0.5 + 0.5 * sin(TIME * 0.9 + own), ripple = sin(TIME * 2.3 + own + VERTEX.y * 3.1 + VERTEX.x * 2.0);
	VERTEX.z += windy * low * low * (0.02 + 0.07 * swing) + windy * low * 0.014 * (1.0 + ripple);
	NORMAL = normalize(NORMAL + vec3(-0.028, -0.043, 0.0) * (windy * low * cos(TIME * 2.3 + own + VERTEX.y * 3.1 + VERTEX.x * 2.0)) * NORMAL.z);
	right = (MODELVIEW_MATRIX * vec4(1.0, 0.0, 0.0, 0.0)).xyz;
	up = (MODELVIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz;
}

void fragment() {
	vec2 uv = cloth * repeats;
	float edge = half_width - band - abs(cloth.x), pixel = max(fwidth(cloth.x), 1e-5);
	float gilt = clamp(0.5 - edge / pixel, 0.0, 1.0);
	vec4 r = mix(texture(weave_relief, uv), texture(gold_relief, uv * 1.6), gilt);
	vec2 lean = r.xy * 2.0 - 1.0;
	ALBEDO = mix(texture(weave, uv).rgb * dye.rgb, texture(gold, uv * 1.6).rgb, gilt);
	// A fine dark line where the band is sewn on.
	ALBEDO *= 1.0 - 0.5 * exp(-abs(edge) / 0.004) * clamp(1.5 - pixel / 0.004, 0.0, 1.0);
	float front = FRONT_FACING ? 1.0 : -1.0;
	NORMAL = normalize(NORMAL * sqrt(max(1.0 - dot(lean, lean), 0.05)) + (normalize(right) * lean.x + normalize(up) * lean.y) * (front * 0.8));
	METALLIC = gilt * 0.8;
	ROUGHNESS = clamp(1.0 - r.z, 0.3, 1.0);
	BACKLIGHT = dye.rgb * 0.12 * (1.0 - gilt);
}
