// A piece of gut: a tube along a row of points that Bowel moves. It bulges, is torn at both ends, wet and bloody.
shader_type spatial;

const int COUNT = 40; // as in Bowel
uniform vec4 nodes[40]; // place, and how thick
uniform vec3 sides[40];
uniform vec3 flesh : source_color = vec3(0.70, 0.36, 0.32);
uniform vec3 pale : source_color = vec3(0.80, 0.58, 0.48);
uniform vec3 blood : source_color = vec3(0.45, 0.008, 0.012);
uniform sampler3D blood_pattern : hint_default_white, filter_linear_mipmap, repeat_enable;

varying vec3 tube; // around and along, in metres

vec3 curve(vec3 a, vec3 b, vec3 c, vec3 d, float t) {
	return 0.5 * (2.0 * b + (c - a) * t + (2.0 * a - 5.0 * b + 4.0 * c - d) * t * t + (3.0 * b - a - 3.0 * c + d) * t * t * t);
}

vec3 tangent(vec3 a, vec3 b, vec3 c, vec3 d, float t) {
	return 0.5 * ((c - a) + (4.0 * a - 10.0 * b + 8.0 * c - 2.0 * d) * t + (9.0 * b - 3.0 * a - 9.0 * c + 3.0 * d) * t * t);
}

void vertex() {
	float along = UV.y * float(COUNT - 1), turn = UV.x * TAU;
	int k = min(int(along), COUNT - 2);
	float t = along - float(k);
	vec3 a = nodes[max(k - 1, 0)].xyz, b = nodes[k].xyz, c = nodes[k + 1].xyz, d = nodes[min(k + 2, COUNT - 1)].xyz;
	vec3 way = normalize(tangent(a, b, c, d, t) + vec3(0.0, 1e-6, 0.0));
	vec3 side = mix(sides[k], sides[k + 1], t);
	side = normalize(side - way * dot(side, way));
	vec3 out_ = side * cos(turn) + cross(way, side) * sin(turn);
	// It is laced up unevenly, like every gut.
	float bulge = 0.88 + 0.17 * pow(abs(sin(along * 1.9 + 0.7 * sin(along * 0.83))), 0.6) + 0.06 * sin(turn * 2.0 + along * 2.3);
	float ends = smoothstep(0.0, 0.9, along) * smoothstep(0.0, 0.9, float(COUNT - 1) - along);
	float thick = mix(nodes[k].w, nodes[k + 1].w, t) * bulge * mix(0.25, 1.0, ends);
	VERTEX = curve(a, b, c, d, t) + out_ * thick;
	NORMAL = out_;
	tube = vec3(cos(turn) * 0.03, along * 0.04, sin(turn) * 0.03);
}

void fragment() {
	vec3 pattern = texture(blood_pattern, tube / 0.4).rgb, fine = texture(blood_pattern, tube.yzx / 0.17).rgb;
	float ends = min(UV.y, 1.0 - UV.y) * 39.0;
	float bloody = smoothstep(-0.03, 0.05, 0.42 + 0.6 * (1.0 - smoothstep(0.0, 2.5, ends)) - pattern.r);
	float veins = smoothstep(0.62, 0.9, fine.g);
	ALBEDO = mix(mix(flesh, pale, pattern.g * 0.7), blood, max(bloody * 0.9, veins * 0.35));
	ROUGHNESS = mix(0.24, 0.16, bloody);
	SPECULAR = 0.6;
	// Light goes a little way into it.
	BACKLIGHT = flesh * 0.25;
}
