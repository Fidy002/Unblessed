// Where a ban ends: all but unseen between its banderoles, it only glows where it meets the ground and where it is struck. See Ban.cs.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

uniform sampler2D depth_texture : hint_depth_texture, repeat_disable, filter_nearest;
uniform vec3 colour : source_color = vec3(0.42, 0.34, 1.0);
uniform float strength = 1.6;
uniform float seam = 0.5;      // metres it glows where it meets something
uniform vec4 blow = vec4(0.0); // where it was struck, how hard
uniform float blow_age = 99.0;

instance uniform float gone = 0.0; // 0: it holds, 1: nothing is left

varying vec3 there; // in the world

void vertex() {
	there = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float raw = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 back = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	float much = exp(-max(VERTEX.z - back.z / back.w, 0.0) / seam) * 0.55;

	// It flares up around the blow, and a ring runs out from there.
	float off = distance(there, blow.xyz), ring = off - blow_age * 9.0;
	much += blow.w * (exp(-ring * ring * 5.0) * exp(-blow_age * 3.5) * 1.6 + exp(-off * off * 0.5) * exp(-blow_age * 6.0) * 0.6);

	much *= (1.0 - gone) * clamp((-VERTEX.z - 0.3) / 1.2, 0.0, 1.0); // not into the lens
	ALBEDO = colour * (much * strength);
}
