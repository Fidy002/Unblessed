#[compute]
#version 450
// Moves the snow. The picture holds for every spot how much higher or lower it lies than untouched (metres), and how churned up it is.
// It works on tiles of 16 x 16 spots, only where something happens. The picture repeats, so its window can move without copying. See SnowTracks.cs.
layout(local_size_x = 16, local_size_y = 16) in;

layout(set = 0, binding = 0, rg16f) uniform image2D tracks;
layout(set = 0, binding = 1, rg16f) uniform image2D spare;
layout(set = 0, binding = 2) uniform sampler2D land; // height of the ground, depth of the untouched snow
struct Stamp {
	vec4 from; // where, and its radius
	vec4 to;   // where, and its kind
	vec4 push; // xy: which way the snow goes, up to 1. z: how wide the rim is. w: the share of the snow that ends up there
	vec4 more; // strength, how deep (share), dice, inner radius of a wave
};
layout(set = 0, binding = 3, std430) readonly buffer Stamps { Stamp stamps[]; };
struct Tile { ivec2 at; uvec2 mask; }; // counted over the whole land; which stamps touch it
layout(set = 0, binding = 4, std430) readonly buffer Tiles { Tile tiles[]; };
layout(set = 0, binding = 5, std430) buffer Moved { uvec2 moved[]; }; // for each stamp: snow taken, and the sum of the places for it

layout(push_constant, std430) uniform Order {
	int job, first_tile, first_stamp, cells; // cells: of the land, along one side
	float cell, corner, fade, least; // metres between two points of the land; where it begins
} order;

const int CARVE = 0, HEAP = 1, SLIDE = 2, KEEP = 3, CLEAR = 4;
const int BODY = 0, CRATER = 1, WAVE = 2;
const float SPOT = 0.0625, FINE = 4096.0;
const float PACKED = 0.045; // metres that stay under every boot
const float STEEP = 1.5;    // it holds up to there, then it slides

ivec2 spot(ivec2 at) { return at & 2047; }

float dice(vec2 p) {
	vec3 q = fract(p.xyx * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}
float noise(vec2 p) {
	vec2 i = floor(p), f = p - i;
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(dice(i), dice(i + vec2(1, 0)), f.x), mix(dice(i + vec2(0, 1)), dice(i + vec2(1, 1)), f.x), f.y);
}

// The same triangles the ground is drawn with.
vec2 bed(vec2 at) {
	vec2 g = clamp((at - order.corner) / order.cell, vec2(0.0), vec2(float(order.cells) - 0.001));
	ivec2 i = ivec2(g);
	vec2 f = g - vec2(i);
	vec2 b = texelFetch(land, i + ivec2(1, 0), 0).rg, c = texelFetch(land, i + ivec2(0, 1), 0).rg;
	if (f.x + f.y < 1.0) {
		vec2 a = texelFetch(land, i, 0).rg;
		return a + (b - a) * f.x + (c - a) * f.y;
	}
	vec2 d = texelFetch(land, i + ivec2(1, 1), 0).rg;
	return d + (c - d) * (1.0 - f.x) + (b - d) * (1.0 - f.y);
}

float lowest(float deep) { return -max(deep - PACKED, 0.0); }

// Metres from its line, how far along, and the way out of it.
float beside(Stamp s, vec2 at, out float along, out vec2 way) {
	vec2 line = s.to.xz - s.from.xz;
	along = clamp(dot(at - s.from.xz, line) / max(dot(line, line), 1e-6), 0.0, 1.0);
	vec2 off = at - s.from.xz - line * along;
	float far = length(off);
	way = off / max(far, 1e-4);
	return far;
}

// How much of the moved snow belongs here.
float room(Stamp s, vec2 at, float far, vec2 way) {
	float beyond = (far - s.from.w) / s.push.z;
	if (beyond < 0.0 || beyond > 1.0) return 0.0;
	float hump = smoothstep(0.0, 0.18, beyond) * (1.0 - beyond) * (1.0 - beyond);
	// It lies in clumps, not in a smooth ring.
	float clumps = 0.35 + 2.6 * noise(at * 5.0 + s.more.z * 91.0) * noise(at * 13.0 - s.more.z * 37.0);
	return hump * clumps * max(0.0, 1.0 + 1.6 * dot(way, s.push.xy));
}

bool touches(Tile tile, int i) { return (tile.mask[i >> 5] & (1u << (i & 31))) != 0u; }

void carve(Tile tile, ivec2 here, vec2 at) {
	vec2 now = imageLoad(tracks, spot(here)).rg, ground = bed(at);
	float top = ground.x + ground.y, low = lowest(ground.y);
	float ragged = (noise(at * 9.0) - 0.5) * 0.24;
	bool changed = false;
	for (int i = 0; i < 64; i++) {
		if (!touches(tile, i)) continue;
		Stamp s = stamps[order.first_stamp + i];
		float along, r = s.from.w, taken = 0.0;
		vec2 way;
		float far = beside(s, at, along, way), torn = far * (1.0 + ragged);
		int kind = int(s.to.w);
		if (kind == BODY && torn < r) {
			// Round below, as a body is.
			float under = mix(s.from.y, s.to.y, along) - sqrt(r * r - torn * torn);
			taken = max(0.0, now.x - max(under - top, low)) * s.more.x;
		} else if (kind == CRATER && torn < r) {
			float x = torn / r;
			taken = max(0.0, now.x - low * min(1.0, s.more.y * 1.5 * (1.0 - x * x))) * s.more.x;
		} else if (kind == WAVE && far < r && far >= s.more.w) {
			taken = max(0.0, now.x - low) * s.more.y * (0.5 + noise(at * 3.0)) * s.more.x;
		}
		if (taken > 0.0) {
			now.x -= taken;
			now.y = max(now.y, min(1.0, taken * 12.0));
			changed = true;
			atomicAdd(moved[order.first_stamp + i].x, uint(taken * FINE));
		}
		float place = room(s, at, far, way);
		if (place > 0.0) atomicAdd(moved[order.first_stamp + i].y, uint(place * FINE));
	}
	if (changed) imageStore(tracks, spot(here), vec4(now, 0.0, 0.0));
}

void heap(Tile tile, ivec2 here, vec2 at) {
	vec2 now = imageLoad(tracks, spot(here)).rg;
	bool changed = false;
	for (int i = 0; i < 64; i++) {
		if (!touches(tile, i)) continue;
		uvec2 all = moved[order.first_stamp + i];
		if (all.x == 0u || all.y == 0u) continue;
		Stamp s = stamps[order.first_stamp + i];
		float along;
		vec2 way;
		float far = beside(s, at, along, way), place = room(s, at, far, way);
		if (place <= 0.0) continue;
		float more = float(all.x) / float(all.y) * place * s.push.w;
		// The higher it is already, the more of it rolls off again.
		more = min(more, 0.35) * (1.0 - smoothstep(0.15, 0.75, now.x));
		now.x += more;
		now.y = max(now.y, min(1.0, more * 40.0));
		changed = true;
	}
	if (changed) imageStore(tracks, spot(here), vec4(now, 0.0, 0.0));
}

// Walls that are too steep give way: as much as one side loses the other gets.
void slide(ivec2 here) {
	vec2 now = imageLoad(tracks, spot(here)).rg;
	const ivec2 sides[4] = ivec2[4](ivec2(1, 0), ivec2(-1, 0), ivec2(0, 1), ivec2(0, -1));
	float flow = 0.0, most = STEEP * SPOT, churned = 0.0;
	for (int i = 0; i < 4; i++) {
		vec2 there = imageLoad(tracks, spot(here + sides[i])).rg;
		float off = there.x - now.x, loose = off - clamp(off, -most, most);
		flow += loose * 0.2 + off * 0.004;
		if (loose > 0.0) churned = max(churned, there.y);
	}
	now.x += flow;
	now.y = max(now.y, churned * min(1.0, abs(flow) * 60.0));
	imageStore(spare, spot(here), vec4(now, 0.0, 0.0));
}

void main() {
	Tile tile = tiles[order.first_tile + int(gl_WorkGroupID.x)];
	ivec2 here = tile.at * 16 + ivec2(gl_LocalInvocationID.xy);
	vec2 at = (vec2(here) + 0.5) * SPOT;
	if (order.job == CARVE) carve(tile, here, at);
	else if (order.job == HEAP) heap(tile, here, at);
	else if (order.job == SLIDE) slide(here);
	else if (order.job == KEEP) imageStore(tracks, spot(here), imageLoad(spare, spot(here)));
	else if (order.job == CLEAR) imageStore(tracks, spot(here), vec4(0.0));
	else {
		// New snow fills it, slowly.
		vec2 now = imageLoad(tracks, spot(here)).rg * order.fade;
		now.x = sign(now.x) * max(0.0, abs(now.x) - order.least);
		imageStore(tracks, spot(here), vec4(now, 0.0, 0.0));
	}
}
