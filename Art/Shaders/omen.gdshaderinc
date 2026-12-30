// What an attack makes of the ground. One row of marks for each place, filled by Omens.cs:
// four numbers of what it is and how it looks, then the height of the ground at 32 places around its edge, or along its way.
const int AROUND = 32; // Omens.Around
const float SIGN = 0.0; // something is going to come out of the ground here
const float SCAR = 1.0; // it has
const float WAVE = 2.0; // it runs outwards
const float PATH = 3.0; // it runs along a line
const int STEPS = 64;   // Omens.Steps

uniform sampler2D marks : filter_nearest, repeat_disable;
uniform sampler2D course : filter_nearest, repeat_disable; // Data/Grounds, one row for each of the four: spread, cover, open, glow
uniform vec4 lasts = vec4(1.0); // seconds each of those rows takes; the first one takes as long as the fuse
uniform sampler2D depth_texture : hint_depth_texture, repeat_disable, filter_nearest;
varying flat int id;

// place: its middle or its beginning, and how far it reaches
// time: how far the fuse has burnt (0 to 1), or seconds since it burst, or metres its front has run; metres per second; turn (radians); one of the four above
// tint: the light in its cracks, and a number of its own (0 to 1)
// size: half its width if it runs along a line; which of the grounds; how much of all this is seen
vec4 mark(int i) { return texelFetch(marks, ivec2(i, id), 0); }
float height(int i) {
	vec4 four = texelFetch(marks, ivec2(4 + i / 4, id), 0);
	return four[i % 4];
}
// How far its torn edge may lie beside where it hurts, in metres.
float torn(vec4 place, vec4 time, vec4 size) { return time.w == WAVE ? min(0.2 * place.w, 1.4) : min(0.24 * (time.w == PATH ? size.x : place.w), 0.8); }
float edge_of(vec4 place, vec4 time) { return time.w == WAVE ? min(time.x, place.w) : place.w; }

// turn: 0 to 1, from +Z towards +X
float rim_height(float turn) {
	float at = fract(turn) * float(AROUND);
	int i = int(at) % AROUND;
	return mix(height(i), height((i + 1) % AROUND), fract(at));
}
float way_height(float along) {
	float at = clamp(along, 0.0, 1.0) * float(AROUND - 1);
	int i = min(int(at), AROUND - 2);
	return mix(height(i), height(i + 1), at - float(i));
}

// age: 0 to 1
vec4 at_age(float kind, float age) {
	float at = clamp(age, 0.0, 1.0) * float(STEPS - 1);
	int i = min(int(at), STEPS - 2), row = int(kind);
	return mix(texelFetch(course, ivec2(i, row), 0), texelFetch(course, ivec2(i + 1, row), 0), at - float(i));
}
