// Clotted blood: soft dark lumps with a skin on them. The colours come from Data/Blood.tres.
shader_type spatial;
#include "blood.gdshaderinc"

varying vec3 place;

void vertex() {
	place = VERTEX * 0.09 + float(INSTANCE_ID) * vec3(0.37, 0.11, 0.23);
}

void fragment() {
	vec3 pattern = texture(blood_pattern, place).rgb, fine = texture(blood_pattern, place.zxy * 2.7).rgb;
	ALBEDO = mix(blood_thick * 0.9, blood_fresh * 1.15, clamp(pattern.g * 0.5 + fine.g * 0.35, 0.0, 1.0));
	vec3 vx = dFdx(VERTEX), vy = dFdy(VERTEX);
	float high = (pattern.g * 0.6 + fine.g * 0.4) * 0.0025;
	NORMAL = blood_bend(vx, vy, normalize(NORMAL), clamp(vec2(dFdx(high), dFdy(high)), vec2(-0.7 * length(vx)), vec2(0.7 * length(vy))));
	ROUGHNESS = blood_dull;
	SPECULAR = blood_shine * 0.7;
}
