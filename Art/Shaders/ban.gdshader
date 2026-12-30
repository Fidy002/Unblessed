// The shell of a ban: a skin of light one can see through, with bands of writing that turn against each other. See Ban.cs.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

uniform sampler2D verse : filter_linear_mipmap, repeat_enable; // one line of it, see Tools/write_ban.py
uniform sampler2D pattern : filter_linear_mipmap, repeat_enable; // distance to the next crack, distance to the next vein, noise
uniform sampler2D depth_texture : hint_depth_texture, repeat_disable, filter_nearest;
uniform vec3 colour : source_color = vec3(0.42, 0.34, 1.0);
uniform float strength = 1.6;
uniform float wide = 5.4;   // metres, its radius
uniform float letters = 1.6; // metres, how tall the line is
uniform float apart = 3.0;  // metres from one band to the next
uniform float seam = 0.5;   // metres it glows where it meets something
uniform float gone = 0.0;   // 0: it holds, 1: nothing is left
uniform vec4 blow = vec4(0.0); // where it was struck, how hard
uniform float blow_age = 99.0;
uniform bool parted = false; // it hangs on six bells
uniform vec2 parts[6]; // which way each of them lies (degrees), how much of its part still burns

varying vec3 at;    // metres from its foot
varying vec3 there; // in the world

void vertex() {
	there = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	at = there - MODEL_MATRIX[3].xyz;
}

void fragment() {
	float turn = atan(-at.x, at.z), round_ = TAU * wide; // as Mathx.Way counts it
	float flat_ = clamp(length(at.xz) / wide, 0.0, 1.0);

	// One line above the other, every second one turning the other way. Whole verses only, so that it closes.
	float band = floor(at.y / apart), up = (at.y - band * apart) / letters;
	vec2 page = vec2(textureSize(verse, 0));
	float long_ = letters * page.x / page.y, often = max(1.0, round(round_ / long_));
	// Counted against the turn: to be read from outside. The far wall would show it from behind, so there is none on it.
	float around = -turn / TAU * often + TIME * 0.6 / round_ * often * (mod(band, 2.0) < 0.5 ? 1.0 : -1.0) + band * 0.37;
	vec2 wx = dFdx(vec2(at.x, at.z)), wy = dFdy(vec2(at.x, at.z));
	float grain = max(length(wx), length(wy)) / long_ * page.x; // the seam behind it must not show in the mipmaps
	float sign_ = FRONT_FACING && up > 0.0 && up < 1.0 ? textureLod(verse, vec2(around, 1.0 - up), max(0.0, log2(grain))).r : 0.0;
	sign_ *= smoothstep(0.35, 0.8, flat_);

	vec2 skin = vec2(turn / TAU * max(1.0, round(round_ / (apart * 1.6))), at.y / (apart * 1.6));
	float lod = max(0.0, log2(max(length(wx), length(wy)) / (apart * 1.6) * 512.0));
	float slow = textureLod(pattern, skin + vec2(0.0, -TIME * 0.02), lod).b, vein = textureLod(pattern, skin * 2.0 + vec2(0.0, TIME * 0.03), lod + 1.0).g;

	float edge = pow(1.0 - abs(dot(normalize(NORMAL), normalize(VIEW))), 3.0);
	float raw = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 back = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	float deep = -back.z / back.w + VERTEX.z;
	float meets = exp(-max(deep, 0.0) / seam);

	float burns = 1.0;
	if (parted) {
		// The part of the bell that lies this way.
		float nearest = 9.0, next = 9.0;
		for (int i = 0; i < 6; i++) {
			float off = abs(mod(turn - radians(parts[i].x) + PI, TAU) - PI);
			if (off < nearest) { next = nearest; nearest = off; burns = parts[i].y; }
			else next = min(next, off);
		}
		// Where two parts meet runs a line, so that they can be counted.
		meets = max(meets, exp(-(next - nearest) * wide * 0.5 / 0.6) * 0.7);
	}

	float much = 0.035 + 0.05 * slow + 0.10 * edge + smoothstep(0.25, 0.0, vein) * 0.05 + meets * 0.55 + sign_ * (0.45 + 0.35 * slow) * burns;
	much *= mix(0.45, 1.0, burns);

	// A ring runs out from where it is struck.
	float ring = distance(there, blow.xyz) - blow_age * 9.0;
	much += blow.w * exp(-ring * ring * 5.0) * exp(-blow_age * 3.5) * 1.6;

	// It burns away along its own noise, brightest at the edge of what is left.
	if (gone > 0.0) {
		float left = slow * 0.8 + 0.1 - gone * 1.15 + 0.12;
		much = left < 0.0 ? 0.0 : much * (1.0 + 2.0 * gone) + exp(-left * 26.0) * 1.8;
	}
	much *= clamp((-VERTEX.z - 0.3) / 1.2, 0.0, 1.0); // not into the lens
	ALBEDO = mix(colour, vec3(1.0), clamp(sign_ * 0.35 + meets * 0.2, 0.0, 0.6)) * (much * strength);
}
