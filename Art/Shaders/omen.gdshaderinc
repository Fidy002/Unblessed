// What the ground shows of an attack on an area. One row of marks for every circle, filled by Omens.cs:
// six numbers of what it is and how it looks, then the height of the ground at 32 places around its edge.
const int AROUND = 32; // Omens.Around
const float SIGN = 0.0;  // it warns
const float SCAR = 1.0;  // it has burst
const float WAVE = 2.0;  // it runs outwards
const float LANE = 3.0;  // something is going to fly along here
const float TILE = 2.4;  // metres one repetition of the pattern covers
const float TEXELS = 512.0; // of the pattern

uniform sampler2D marks : filter_nearest, repeat_disable;
uniform sampler2D pattern : filter_linear_mipmap, repeat_enable; // distance to the next crack, distance to the next vein, noise
uniform sampler2D depth_texture : hint_depth_texture, repeat_disable, filter_nearest;
varying flat int id;

// place: middle, and how far it reaches: nothing is drawn beyond that, and nobody is hurt there
// time: how far the fuse has burnt (0 to 1), how long ago it burst (0 to 1), turn (radians), one of the four above
// core: colour, strength. rim: colour, a number of its own (0 to 1). look: cracks, veins, runes, how much the fringe flickers
// size: front of a wave (m), how deep it glows behind it (m); of a lane: half its width, how far its way swings out; height of the fringe (m), how much it darkens the ground
vec4 mark(int i) { return texelFetch(marks, ivec2(i, id), 0); }
float edge_of(vec4 place, vec4 time, vec4 size) { return time.w == WAVE ? size.x : place.w; }
float height(int i) {
	vec4 four = texelFetch(marks, ivec2(6 + i / 4, id), 0);
	return four[i % 4];
}

// turn: 0 to 1, from +Z towards +X
float rim_height(float turn) {
	float at = fract(turn) * float(AROUND);
	int i = int(at) % AROUND;
	return mix(height(i), height((i + 1) % AROUND), fract(at));
}

// Of a lane: how high the ground is after such a share of it, and how far from its middle line things fly there.
float lane_height(float along) {
	float at = clamp(along, 0.0, 1.0) * float(AROUND - 1);
	int i = min(int(at), AROUND - 2);
	return mix(height(i), height(i + 1), at - float(i));
}
float lane_bow(vec4 size, float along) { return size.y * 2.0 * along * sqrt(clamp(1.0 - along * along, 0.0, 1.0)); }
