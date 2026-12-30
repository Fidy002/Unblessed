// The ground turned into something else, laid over whatever is seen there: stones, slopes, snow and grass alike, and lit like them.
// A box is drawn around every mark, and each pixel looks up which place of the world it shows. See Omens.cs.
shader_type spatial;
render_mode skip_vertex_transform, blend_mix, cull_front, depth_draw_never, depth_test_disabled, fog_disabled;
#include "omen.gdshaderinc"
uniform sampler2D normal_texture : hint_normal_roughness_texture, repeat_disable, filter_nearest;
uniform sampler2D pattern : filter_linear_mipmap, repeat_enable; // distance to the next crack, distance to the next vein, noise
// Tools/build_grounds.py, in the order of Element.cs.
uniform sampler2DArray colours : source_color, filter_linear_mipmap_anisotropic, repeat_enable; // and height
uniform sampler2DArray slopes : filter_linear_mipmap_anisotropic, repeat_enable; // slope, roughness, where it glows
const float metres[6] = { 3.6, 3.2, 4.4, 4.6, 3.6, 4.2 }; // until each of them repeats
const float bump[6] = { 1.2, 1.4, 1.1, 0.8, 1.0, 1.5 };
const float glows[6] = { 2.2, 0.15, 0.7, 0.3, 0.25, 0.22 };

void vertex() {
	id = INSTANCE_ID;
	vec4 place = mark(0), time = mark(1), size = mark(3);
	float low = place.y, high = place.y, more = torn(place, time, size) + 0.5;
	for (int i = 0; i < AROUND; i += 2) {
		float rim = height(i);
		low = min(low, rim);
		high = max(high, rim);
	}
	vec3 at = vec3(0.0, VERTEX.y > 0.0 ? high + 1.2 : low - 0.9, 0.0);
	if (time.w == PATH) {
		vec2 way = vec2(sin(time.z), cos(time.z));
		at.xz = place.xz + way * mix(-more, min(time.x, place.w) + more, VERTEX.z + 0.5) + vec2(way.y, -way.x) * (VERTEX.x * 2.0 * (size.x + more));
	} else at.xz = place.xz + VERTEX.xz * 2.0 * (edge_of(place, time) + more);
	VERTEX = (VIEW_MATRIX * vec4(at, 1.0)).xyz;
}

void fragment() {
	vec4 place = mark(0), time = mark(1), tint = mark(2), size = mark(3);
	float raw = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	view.xyz /= view.w;
	vec3 seen = (INV_VIEW_MATRIX * vec4(view.xyz, 1.0)).xyz;
	vec2 p = seen.xz - place.xz;
	float away = length(p), reach = place.w, rag = torn(place, time, size), inside, along = 0.0;
	bool path = time.w == PATH, wave = time.w == WAVE;
	if (path) { // from here on away is how far it is from the middle of its way
		vec2 way = vec2(sin(time.z), cos(time.z));
		along = dot(p, way);
		away = length(p - way * clamp(along, size.x, max(reach - size.x, size.x)));
		inside = size.x - away;
	} else inside = reach - away;
	if (inside < -rag - 0.45) discard;
	float ground = path ? way_height(along / reach) : mix(place.y, rim_height(atan(p.x, p.y) / TAU), min(away / max(edge_of(place, time), 0.01), 1.0));
	float over = seen.y - ground;
	if (over < -1.0 || over > 1.1) discard;

	vec3 base = normalize((INV_VIEW_MATRIX * vec4(textureLod(normal_texture, SCREEN_UV, 0.0).xyz * 2.0 - 1.0, 0.0)).xyz);
	// Not on heads and not on the bottom of a pit. What stands up out of the ground takes it on only where snow could lie on it: grass does, legs do not.
	float here = smoothstep(-1.0, -0.6, over) * (1.0 - smoothstep(0.7, 1.1, over)) * mix(1.0, smoothstep(0.35, 0.65, base.y), smoothstep(0.1, 0.28, over));

	// How much of the ground this pixel covers, from the distance and not from its neighbours: between blades of grass those are somewhere else entirely.
	float eye = -view.z, pixel = 2.0 * eye / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
	vec3 ray = normalize(seen - CAMERA_POSITION_WORLD);
	vec2 far = normalize(ray.xz + vec2(1e-4)), px = vec2(far.y, -far.x) * pixel, py = far * (pixel / clamp(abs(ray.y), 0.08, 1.0));

	// Large tongues, small ones, and crumbs.
	vec2 on = seen.xz + tint.w * vec2(37.0, 23.0);
	float large = textureGrad(pattern, on / 11.0, px / 11.0, py / 11.0).b, small = textureGrad(pattern, on.yx / 3.7, px.yx / 3.7, py.yx / 3.7).b;
	vec3 fine = textureGrad(pattern, seen.xz / 2.4, px / 2.4, py / 2.4).rgb;
	float edge = clamp((large - 0.5) * 2.6 + (small - 0.5) * 1.3 + (fine.b - 0.5) * 0.5, -1.0, 1.0);

	// How long ago it came by here. Its front is torn as well.
	float age = time.x;
	if (path) age = (time.x - along + edge * 1.1) / time.y;
	else if (wave) age = (time.x - away + edge * min(0.16 * time.x, 1.2)) / time.y;
	if (age < 0.0) discard;
	vec4 now = at_age(time.w, time.w == SIGN ? age : age / lasts[int(time.w)]);
	inside += edge * rag;
	if (path) inside -= size.x * (1.0 - now.r);
	else if (wave) inside -= 0.4 * rag; // no further than it hurts
	else inside -= reach * (1.0 - now.r);

	int which = int(size.y);
	float wide = metres[which];
	vec3 uv = vec3(seen.xz / wide, float(which));
	vec4 colour = textureGrad(colours, uv, px / wide, py / wide), slope = textureGrad(slopes, uv, px / wide, py / wide);
	// It grows and goes along its own relief: what stands high comes first and stays longest.
	float whole = smoothstep(0.0, 0.3, inside + (colour.a - 0.55) * 0.5) * smoothstep(0.0, 0.45, now.g * 1.45 - (1.0 - colour.a));
	// Cracks run on a little beyond it, and are left when the rest is gone.
	float crack = (1.0 - smoothstep(0.05, 0.13 + pixel * 8.0, fine.r)) * smoothstep(0.35, 0.6, small);
	if (which == 5) crack = max(crack, smoothstep(0.25, 0.7, slope.a));
	crack *= smoothstep(-0.45, 0.1, inside) * now.b * 0.85;

	vec3 bent = vec3(slope.r * 2.0 - 1.0, 0.0, slope.g * 2.0 - 1.0) * bump[which];
	if (wave) bent.xz += p / max(away, 0.1) * ((now.g - 0.3) * 0.7); // the ground is thrown up under its front
	vec3 normal = normalize(base * vec3(0.8, 1.0, 0.8) + bent * whole);
	float heat = which == 0 ? 0.6 + 0.9 * textureLod(pattern, seen.xz / 5.0 + TIME * vec2(0.07, 0.05), 2.0).b : 1.0;

	LIGHT_VERTEX = view.xyz;
	NORMAL = normalize((VIEW_MATRIX * vec4(normal, 0.0)).xyz);
	ALPHA = clamp(max(whole, crack), 0.0, 1.0) * here * size.z;
	ALBEDO = mix(vec3(0.012, 0.01, 0.009), colour.rgb, clamp(whole * 1.2 - crack * (which == 5 ? 0.6 : 0.0), 0.0, 1.0));
	ROUGHNESS = mix(0.95, slope.b, whole);
	SPECULAR = which == 3 ? 0.6 : 0.4;
	EMISSION = tint.rgb * (slope.a * slope.a * whole * now.a * glows[which] * heat * (wave ? 0.25 : 1.0));
}
