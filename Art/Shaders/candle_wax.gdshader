// The wax of the title letters, and their wicks. Brings its own light, so the title looks the same whatever stands in the arena:
// a pale one from above, and the candle flames, which also shine through the wax close to the wick. See WaxTitle.
shader_type spatial;
render_mode unshaded, cull_back;

uniform vec4 tone : source_color = vec4(0.93, 0.9, 0.83, 1.0);
uniform vec4 moonlight : source_color = vec4(1.2, 1.24, 1.32, 1.0);
uniform vec4 fill : source_color = vec4(0.17, 0.17, 0.2, 1.0);
uniform vec4 fire : source_color = vec4(1.0, 0.52, 0.2, 1.0);
uniform vec4 through : source_color = vec4(1.0, 0.33, 0.08, 1.0); // glow inside the wax
uniform float gloss_share = 0.35;
uniform vec4 flames[3]; // place, strength

varying vec3 place;
varying vec3 way;

void vertex() {
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	way = mat3(MODEL_MATRIX) * NORMAL;
}

float shine(vec3 n, vec3 l, vec3 e, float sharp) {
	return pow(clamp(dot(n, normalize(l + e)), 0.0, 1.0), sharp);
}

void fragment() {
	vec3 n = normalize(way), e = normalize(CAMERA_POSITION_WORLD - place);
	vec3 moon = normalize(vec3(-0.45, 0.8, 0.75)); // from the upper left
	vec3 light = fill.rgb * (1.0 + 0.5 * n.y) + moonlight.rgb * clamp((dot(n, moon) + 0.3) / 1.3, 0.0, 1.0);
	vec3 gloss = moonlight.rgb * shine(n, moon, e, 55.0), within = vec3(0.0);
	for (int k = 0; k < 3; k++) {
		vec3 to = flames[k].xyz - place;
		float far = length(to);
		to /= max(far, 1e-4);
		float reach = flames[k].w / (1.0 + far * far * 70.0);
		light += fire.rgb * 1.7 * reach * clamp((dot(n, to) + 0.45) / 1.45, 0.0, 1.0);
		gloss += fire.rgb * reach * shine(n, to, e, 40.0);
		within += through.rgb * flames[k].w * exp(-far * 13.0);
	}
	vec3 color = tone.rgb * light + gloss * gloss_share + within;
	color += moonlight.rgb * 0.12 * pow(1.0 - clamp(dot(n, e), 0.0, 1.0), 3.0);
	ALBEDO = 1.0 - exp(-1.35 * color);
}
