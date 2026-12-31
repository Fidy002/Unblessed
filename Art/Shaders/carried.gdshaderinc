// What the classes have with them, see Tools/build_dummy_weapons.py: those models have no picture, but each part of them has a grey of its own.
// Here every grey gets a colour, with how rough it is, and wears off a little.
uniform vec3 white : source_color = vec3(0.5);
uniform vec3 strike : source_color = vec3(0.5);
uniform vec3 edge : source_color = vec3(0.5);
uniform vec3 grip : source_color = vec3(0.2);
uniform vec3 dark : source_color = vec3(0.05);
// Of white, strike, edge and grip. The dark is dull and no metal.
uniform vec4 rough = vec4(0.6);
uniform vec4 metal = vec4(0.0);
uniform float grain = 60.0; // spots to a metre
uniform float worn : hint_range(0.0, 1.0) = 0.35;

float spot(vec3 p) { return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453); }

float cloud(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(spot(i), spot(i + vec3(1, 0, 0)), f.x), mix(spot(i + vec3(0, 1, 0)), spot(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(spot(i + vec3(0, 0, 1)), spot(i + vec3(1, 0, 1)), f.x), mix(spot(i + vec3(0, 1, 1)), spot(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

// at: in the space of the mesh. c: the grey there. stuff: roughness and metal.
vec3 carried(vec3 at, float c, out vec2 stuff) {
	vec3 tone = dark;
	stuff = vec2(0.9, 0.0);
	if (c > 0.72) { tone = white; stuff = vec2(rough.x, metal.x); }
	else if (c > 0.51) { tone = strike; stuff = vec2(rough.y, metal.y); }
	else if (c > 0.33) { tone = edge; stuff = vec2(rough.z, metal.z); }
	else if (c > 0.18) { tone = grip; stuff = vec2(rough.w, metal.w); }
	float n = cloud(at * grain) * 0.5 + cloud(at * grain * 2.3) * 0.3 + cloud(at * grain * 6.0) * 0.2;
	stuff.x = clamp(stuff.x + (n - 0.5) * 0.35 * worn, 0.05, 1.0);
	return tone * mix(1.0, 0.45 + 1.1 * n, worn);
}
