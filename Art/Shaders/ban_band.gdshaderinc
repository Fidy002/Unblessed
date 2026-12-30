// One banderole of a ban: a cloth of light that closes around it, with the verse on its outer side. The outer and the inner
// side are drawn one after the other (ban_band.gdshader, ban_band_inside.gdshader), so that the far wall never covers the near one.
// The mesh is a cylinder without caps: around it runs UV.x, down its side UV.y from 0 to a half.
uniform sampler2D verse : filter_linear_mipmap_anisotropic, repeat_enable; // one line of it, see Tools/write_ban.py
uniform sampler2D pattern : filter_linear_mipmap, repeat_enable; // distance to the next crack, distance to the next vein, noise
uniform sampler2D depth_texture : hint_depth_texture, repeat_disable, filter_nearest;
uniform vec3 colour : source_color = vec3(0.42, 0.34, 1.0);
uniform float strength = 1.6;
uniform float seam = 0.4;    // metres it glows where it meets something
uniform float grain = 3.0;   // metres, the size of its clouds
uniform float bow = 0.045;   // how far it bulges in the middle, in shares of its radius
uniform float ripple = 0.008; // how far it flutters, as well
uniform vec4 blow = vec4(0.0); // where the ban was struck, how hard
uniform float blow_age = 99.0;

instance uniform float verses = 1.0; // how often the verse runs around it. The more, the smaller the letters
instance uniform float gone = 0.0;   // 0: it holds, 1: nothing is left
instance uniform float seed = 0.0;   // so that no two are alike

varying vec3 there;    // in the world
varying float high;    // metres above its middle
varying float radius;

void vertex() {
	float side = UV.y * 4.0 - 1.0;
	radius = length(VERTEX.xz);
	high = VERTEX.y;
	VERTEX.xz *= 1.0 + bow * (1.0 - side * side) + ripple * sin(UV.x * TAU * 6.0 + TIME * 0.9 + seed * TAU + side * 0.8);
	there = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float around = TAU * radius;
	vec2 page = vec2(textureSize(verse, 0));
	float letters = around / verses * page.y / page.x; // metres, as tall as the line has to be to close without being stretched
	float up = high / letters + 0.5;
	float ink = texture(verse, vec2(UV.x * verses + seed, 1.0 - up)).r * step(0.0, up) * step(up, 1.0);

	vec2 skin = vec2(UV.x * max(1.0, round(around / grain)) + seed, high / grain);
	float slow = texture(pattern, skin + vec2(0.0, -TIME * 0.02)).b;
	float vein = smoothstep(0.25, 0.0, texture(pattern, skin * 2.0 + vec2(TIME * 0.015, 0.0)).g);

	// A bright hem, and a fine line within it.
	float hem = 1.0 - abs(UV.y * 4.0 - 1.0), wide = fwidth(hem);
	float rim = smoothstep(0.09 + wide, 0.0, hem), line = smoothstep(0.02 + wide, 0.0, abs(hem - 0.2));

	float raw = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 back = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	float meets = exp(-max(VERTEX.z - back.z / back.w, 0.0) / seam);

	// A ring runs out from where the ban is struck.
	float ring = distance(there, blow.xyz) - blow_age * 9.0;
	float flare = blow.w * exp(-ring * ring * 2.0) * exp(-blow_age * 2.5) * 1.6;

#ifdef INSIDE
	// No writing in here: it would be seen from behind.
	float body = 0.34 + 0.16 * slow;
	vec3 glow = colour * (0.10 + 0.22 * slow + 0.25 * vein + 1.1 * rim + 0.5 * line + 0.5 * meets + flare);
	float cover = body + 0.45 * rim + 0.2 * line + 0.3 * meets + 0.5 * flare;
#else
	float body = 0.30 + 0.16 * slow;
	vec3 glow = colour * (0.22 + 0.35 * slow + 0.35 * vein + 1.8 * rim + 0.8 * line + 0.7 * meets + 1.5 * flare);
	glow = mix(glow, mix(colour, vec3(1.0), 0.75) * (0.85 + 0.45 * slow), ink);
	float cover = body + 0.6 * rim + 0.3 * line + 0.65 * ink + 0.3 * meets + 0.6 * flare;
#endif

	// It burns away along its own noise, brightest at the edge of what is left.
	if (gone > 0.0) {
		float left = slow * 0.8 + 0.22 - gone * 1.15, burning = exp(-max(left, 0.0) * 26.0);
		glow += mix(colour, vec3(1.0), 0.4) * burning * 1.8;
		cover = left < 0.0 ? 0.0 : cover + burning;
	}
	ALBEDO = glow * strength;
	ALPHA = clamp(cover, 0.0, 1.0) * clamp((-VERTEX.z - 0.3) / 1.2, 0.0, 1.0); // not into the lens
}
