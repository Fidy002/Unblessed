// Low flames of light along the edge of a circle, so that it is seen over high grass and from the side.
// Those of a wave are as high as one has to jump. See Omens.cs.
shader_type spatial;
render_mode skip_vertex_transform, unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
#include "omen.gdshaderinc"
varying vec2 on; // around (0 to 1), up (0 to 1)

void vertex() {
	id = INSTANCE_ID;
	vec4 place = mark(0), time = mark(1), size = mark(5);
	float edge = edge_of(place, time, size), s = sin(VERTEX.x * TAU), c = cos(VERTEX.x * TAU);
	vec3 at = vec3(place.x + s * edge, rim_height(VERTEX.x) + VERTEX.y * size.z, place.z + c * edge);
	if (time.w == LANE) {
		// Up along one side, across its end, and back along the other.
		float along = 1.0 - abs(1.0 - VERTEX.x * 2.0), side = (lane_bow(size, along) + size.x) * (VERTEX.x < 0.5 ? 1.0 : -1.0);
		vec2 way = vec2(sin(time.z), cos(time.z));
		at.xz = place.xz + way * (along * edge) + vec2(way.y, -way.x) * side;
		at.y = lane_height(along) + VERTEX.y * size.z;
	}
	on = VERTEX.xy;
	VERTEX = (VIEW_MATRIX * vec4(at, 1.0)).xyz;
}

void fragment() {
	vec4 place = mark(0), time = mark(1), core_ = mark(2), rim_ = mark(3), look = mark(4), size = mark(5);
	float up = on.y, eye = -VERTEX.z, pixel = 2.0 * eye / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
	// As often around as fits without a seam.
	float often = max(2.0, round((time.w == LANE ? 2.0 : TAU) * edge_of(place, time, size) / TILE)), high = size.z / TILE, now = TIME * look.w + rim_.w * 17.0;
	float level = max(0.0, log2(pixel * TEXELS / TILE));
	float slow = textureLod(pattern, vec2(on.x * often, up * high * 0.5 - now * 0.35), level).b;
	float fast = textureLod(pattern, vec2(on.x * often * 2.0 + 0.37, up * high - now * 0.8), level).b;
	float tongue = clamp((slow * 0.7 + fast * 0.7 - 0.15) - up, 0.0, 1.0);
	float body = (tongue * tongue * 2.2 + exp(-up * 9.0) * 0.45) * (1.0 - smoothstep(0.75, 1.0, up));

	float share = time.x, much = 1.4;
	if (time.w == SIGN || time.w == LANE) much = smoothstep(0.0, 0.08, share) * (0.45 + 0.35 * share + 0.8 * smoothstep(0.78, 1.0, share));
	else if (time.w == SCAR) much = clamp(1.0 - time.y * 5.0, 0.0, 1.0);

	float raw = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 back = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	much *= clamp((-back.z / back.w - eye) / 0.06, 0.0, 1.0) * clamp((eye - 0.5) / 1.5, 0.0, 1.0) * core_.w;
	ALBEDO = mix(rim_.rgb, core_.rgb, clamp(tongue * 1.1 - 0.15, 0.0, 1.0)) * (body * much);
}
