// Thick blood on whatever is worn. How much of it lies where, and for how long, Drenched keeps in a coarse net; what it looks like comes
// from a pattern that fills space, so it runs on over every seam. See Tools/make_blood_pattern.py.
uniform bool blood_on = false;
uniform float blood_since = 0.0; // seconds since the net was written
uniform sampler3D blood_pattern : hint_default_white, filter_linear_mipmap, repeat_enable;
// These come from Data/Blood.tres, see BloodLook.
uniform vec3 blood_fresh : source_color = vec3(0.19, 0.03, 0.021);
uniform vec3 blood_thick : source_color = vec3(0.08, 0.015, 0.012);
uniform float blood_dull = 0.52;
uniform float blood_shine = 0.35;
uniform float blood_through = 0.6;
uniform float blood_stays = 10.0; // seconds
uniform float blood_gone = 18.0;

const float BLOOD_TILE = 0.4; // metres after which the pattern repeats: 128 places
const float BLOOD_OLDEST = 20.0; // as in Drenched

// What is left of it. cell: how much there was, and how old it was when the net was written.
float blood_left(vec2 cell) {
	return cell.x * (1.0 - smoothstep(blood_stays, blood_gone, cell.y * BLOOD_OLDEST + blood_since));
}

// Above zero: covered, and the higher the thicker.
float blood_deep(vec3 pattern, float much, float above) {
	return max(much * 1.07 - pattern.r, (above - pattern.b) * 0.8);
}

// Metres it stands out.
float blood_high(vec3 pattern, float deep) {
	float in_ = clamp(deep * 5.0, 0.0, 1.0);
	return sqrt(in_) * 0.0016 + in_ * pattern.g * 0.0042;
}

struct Blood {
	float cover; // 0 to 1
	float thick;
	float film; // 0 at its edge, 1 where nothing shows through any more
	vec2 slope; // how much it rises over one pixel to the side, and over one pixel along the other way
};

// p: the place at rest in metres, y up. much: what is left here. above: what is left a hand further up and runs down from there.
Blood blood_at(vec3 p, vec3 px, vec3 py, float much, float above) {
	float pixel = max(max(length(px), length(py)), 1e-6);
	float level = max(log2(pixel / (BLOOD_TILE / 128.0)), 0.0);
	// The slope is measured over at least one place of the pattern, or its grid would show.
	float far = max(1.0, 0.0028 / pixel);
	vec3 here = textureLod(blood_pattern, p / BLOOD_TILE, level).rgb;
	Blood b;
	float deep = blood_deep(here, much, above);
	float soft = clamp(pixel * 14.0, 0.025, 0.3);
	b.cover = smoothstep(-soft * 0.5, soft * 0.5, deep);
	b.thick = clamp(deep * 2.2, 0.0, 1.0) * (0.35 + 0.65 * here.g);
	b.film = smoothstep(0.0, 0.32, deep);
	b.slope = vec2(0.0);
	if (b.cover > 0.0) {
		float high = blood_high(here, deep);
		vec3 aside = textureLod(blood_pattern, (p + px * far) / BLOOD_TILE, level).rgb, along = textureLod(blood_pattern, (p + py * far) / BLOOD_TILE, level).rgb;
		b.slope = vec2(blood_high(aside, blood_deep(aside, much, above)) - high, blood_high(along, blood_deep(along, much, above)) - high) / far;
	}
	return b;
}

// The normal of a surface that rises by so much over one pixel to the side and one pixel along the other way.
vec3 blood_bend(vec3 px, vec3 py, vec3 normal, vec2 slope) {
	vec3 rx = cross(py, normal), ry = cross(normal, px);
	float area = dot(px, rx);
	return normalize(abs(area) * normal - sign(area) * (slope.x * rx + slope.y * ry) + normal * 1e-12);
}

// Little is left of the pattern below it, but metal stays a little metal and cloth keeps its folds.
vec3 blood_colour(vec3 below, Blood b) {
	vec3 stained = below * mix(vec3(1.0), blood_fresh / max(blood_fresh.r, 0.001), 0.85) * 0.6;
	vec3 lies = mix(blood_fresh, blood_thick, b.thick);
	return mix(below, mix(lies, stained, blood_through * (1.0 - b.film)), b.cover);
}

float blood_rough(float below, Blood b) {
	return mix(below, mix(mix(below, blood_dull, 0.6), blood_dull, b.film), b.cover);
}
