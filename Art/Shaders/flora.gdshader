// Trees, straw and cloth. Their colours lie in the points of the mesh, in the alpha how far the wind moves them.
// Bark has a place on the picture, whatever is as thin as a leaf has none: there the light comes through.
shader_type spatial;
render_mode cull_disabled, specular_disabled;

uniform sampler2D bark : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec2 wind = vec2(-1.1, 0.45);
// A plant with a model for near and one for afar: from how many metres on its boughs change from one to the other, and until where.
// Then 1 for the near model, -1 for the far one, 0 for whatever has only one. Set by Grove.
uniform vec3 change = vec3(0.0, 1.0, 0.0);

varying float leaf;

void vertex() {
	vec3 foot = MODEL_MATRIX[3].xyz;
	// Every plant by its own distance, every bough at its own time (CUSTOM0.w): it flows into its simple shape (CUSTOM0.xyz is the way there),
	// and when it has arrived the far model takes over. Shadows go by the player's eye too, not by the light's.
	bool hidden = false;
	if (change.z != 0.0) {
		float away = clamp((distance(foot, MAIN_CAM_INV_VIEW_MATRIX[3].xyz) - change.x) / (change.y - change.x), 0.0, 1.0), arrives = mix(0.45, 1.0, CUSTOM0.w);
		if (change.z > 0.0) VERTEX += CUSTOM0.xyz * smoothstep(0.0, arrives, away);
		hidden = (away < arrives) != (change.z > 0.0);
	}
	vec3 at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	leaf = step(UV.x, -0.5);
	float own = fract(sin(dot(foot.xz, vec2(12.9898, 78.233))) * 43758.5453);
	// Gusts travel over the land, and every twig trembles in them.
	float gust = 0.5 + 0.5 * sin(dot(foot.xz, wind) * 0.045 - TIME * 0.9) * sin(dot(foot.xz, wind.yx) * 0.03 + TIME * 0.37);
	float beat = TIME * (1.1 + own * 0.5) + own * 6.2832;
	vec2 push = wind * (0.25 + 0.8 * gust + 0.28 * sin(beat)) + leaf * 0.22 * vec2(sin(TIME * 3.1 + at.x * 2.3 + at.y), sin(TIME * 2.7 + at.z * 2.1)) * (0.3 + gust);
	VERTEX += (vec4(push.x, 0.0, push.y, 0.0) * MODEL_MATRIX).xyz / max(dot(MODEL_MATRIX[1].xyz, MODEL_MATRIX[1].xyz), 1e-4) * COLOR.a;
	COLOR.rgb *= 0.86 + 0.28 * own;
	if (hidden) VERTEX = vec3(0.0); // all in one point: nothing is drawn
}

void fragment() {
	// A leaf is lit the same from both sides.
	if (!FRONT_FACING) NORMAL = mix(NORMAL, -NORMAL, leaf);
	vec3 colour = COLOR.rgb;
	if (leaf < 0.5) colour *= 0.55 + 1.6 * texture(bark, UV).r;
	else BACKLIGHT = colour * 0.55;
	ALBEDO = colour;
	ROUGHNESS = 1.0;
}
