// A piece of gut: tubes along a row of points that Bowel moves. It lies in folds, is laced up in short bulges, torn
// at the ends, veined, smeared with blood. The blood is that of Data/Blood.tres.
shader_type spatial;
#include "blood.gdshaderinc"

const int COUNT = 40; // as in Bowel
uniform vec4 nodes[40]; // place, and how thick
uniform vec3 sides[40];
uniform float beat = 1.0; // how many of its own widths lie between two points
uniform vec3 flesh : source_color = vec3(0.36, 0.17, 0.14);
uniform vec3 pale : source_color = vec3(0.47, 0.32, 0.24); // fat
uniform vec3 vein : source_color = vec3(0.17, 0.045, 0.07);

varying vec3 tube; // around and along, in metres
varying float tight; // in the notches between two bulges
varying float torn;

vec3 curve(vec3 a, vec3 b, vec3 c, vec3 d, float t) {
	return 0.5 * (2.0 * b + (c - a) * t + (2.0 * a - 5.0 * b + 4.0 * c - d) * t * t + (3.0 * b - a - 3.0 * c + d) * t * t * t);
}

vec3 tangent(vec3 a, vec3 b, vec3 c, vec3 d, float t) {
	return 0.5 * ((c - a) + (4.0 * a - 10.0 * b + 8.0 * c - 2.0 * d) * t + (9.0 * b - 3.0 * a - 9.0 * c + 3.0 * d) * t * t);
}

// Its middle there, and the way across it.
vec3 middle(float along, out vec3 side, out vec3 other, out float thick) {
	int k = clamp(int(along), 0, COUNT - 2);
	float t = along - float(k);
	vec3 a = nodes[max(k - 1, 0)].xyz, b = nodes[k].xyz, c = nodes[k + 1].xyz, d = nodes[min(k + 2, COUNT - 1)].xyz;
	vec3 way = normalize(tangent(a, b, c, d, t) + vec3(0.0, 1e-6, 0.0));
	side = mix(sides[k], sides[k + 1], t);
	side = normalize(side - way * dot(side, way));
	other = cross(way, side);
	thick = mix(nodes[k].w, nodes[k + 1].w, t);
	float far = along * beat;
	vec2 off = vec2(sin(far * 1.25) + 0.4 * sin(far * 2.3 + 1.0), cos(far * 0.97) + 0.4 * sin(far * 1.9)) * 0.36;
	return curve(a, b, c, d, t) + (side * off.x + other * off.y) * thick;
}

void vertex() {
	float last = float(COUNT - 1), along = UV.y * last, turn = UV.x * TAU, far = along * beat;
	vec3 side, other, s2, o2;
	float thick, t2;
	vec3 at = middle(along, side, other, thick);
	vec3 way = normalize(middle(min(along + 0.06, last), s2, o2, t2) - middle(max(along - 0.06, 0.0), s2, o2, t2) + vec3(0.0, 1e-6, 0.0));
	side = normalize(side - way * dot(side, way));
	vec3 out_ = side * cos(turn) + cross(way, side) * sin(turn);
	// Short uneven bulges with notches between them, which do not run all the way around.
	float pulse = far * 2.35 + 0.8 * sin(far * 0.83) + 0.35 * sin(turn + far);
	float bulge = pow(abs(sin(pulse)), 0.55);
	tight = 1.0 - bulge;
	float ends = smoothstep(0.0, 0.7, along) * smoothstep(0.0, 0.7, last - along);
	torn = 1.0 - smoothstep(0.2, 2.2, min(along, last - along));
	float wide = 0.74 + 0.3 * bulge + 0.09 * sin(turn * 2.0 + far * 1.3) + 0.1 * sin(far * 0.5);
	VERTEX = at + out_ * thick * wide * mix(0.3, 1.0, ends);
	float steep = 0.55 * cos(pulse) * sign(sin(pulse)) * pow(max(abs(sin(pulse)), 0.15), -0.45) * 0.3 * 2.35 * 0.55;
	NORMAL = normalize(out_ - way * clamp(steep, -0.9, 0.9));
	tube = vec3(cos(turn) * 0.03, far * 0.04, sin(turn) * 0.03);
}

void fragment() {
	vec3 pattern = texture(blood_pattern, tube / 0.4).rgb, fine = texture(blood_pattern, tube.yzx / 0.15).rgb;
	float bloody = smoothstep(-0.05, 0.12, 0.4 + 0.25 * tight + 0.7 * torn - pattern.r);
	float fat = smoothstep(0.5, 0.8, pattern.g);
	// Thin branching veins: where the pattern crosses a level.
	float veins = 1.0 - smoothstep(0.0, 0.05 + fwidth(fine.g), abs(fine.g - 0.5));
	vec3 colour = mix(mix(flesh, pale, fat), vein, veins * 0.5 * (1.0 - fat * 0.6));
	colour *= 1.0 - 0.45 * tight;
	ALBEDO = mix(colour, mix(blood_fresh, blood_thick, clamp(tight + torn, 0.0, 1.0)), bloody * 0.88);
	AO = 1.0 - 0.6 * tight;
	AO_LIGHT_AFFECT = 0.6;
	vec3 vx = dFdx(VERTEX), vy = dFdy(VERTEX);
	float high = (fine.g * 0.4 + pattern.g * 0.6 + bloody * 0.35) * 0.0022;
	NORMAL = blood_bend(vx, vy, normalize(NORMAL), clamp(vec2(dFdx(high), dFdy(high)), vec2(-0.7 * length(vx)), vec2(0.7 * length(vy))));
	ROUGHNESS = mix(0.36, blood_dull, bloody);
	SPECULAR = 0.45;
}
