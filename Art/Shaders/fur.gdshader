// Thick fur, drawn as many layers one above the other, each a cut through all hairs at its height.
// FurCollar lays the skin and hands it over as a picture: one column for every root.
shader_type spatial;
render_mode cull_disabled, specular_disabled;
#include "blood.gdshaderinc"

uniform sampler2D roots : filter_nearest, repeat_disable;
uniform sampler2D strands : filter_linear_mipmap_anisotropic, repeat_enable; // height, shade, way of the lock
uniform vec3 bend; // where to the hairs are blown, as a share of their length
uniform vec4 deep : source_color = vec4(0.10, 0.075, 0.06, 1.0);
uniform vec4 middle : source_color = vec4(0.34, 0.27, 0.21, 1.0);
uniform vec4 tip : source_color = vec4(0.74, 0.67, 0.57, 1.0);
uniform float tile = 0.2;
uniform float lock_strength : hint_range(0.0, 0.1) = 0.045;
uniform float stand : hint_range(0.2, 2.0) = 0.85;
uniform float sheen : hint_range(0.0, 1.0) = 0.22;
uniform float through : hint_range(0.0, 2.0) = 0.6;
instance uniform vec4 veil : source_color = vec4(0.0); // lies over it, as solid as its alpha

varying vec3 along;
varying float height;
varying float soaked; // how much blood is in it
varying float wet;

void vertex() {
	int i = int(UV2.x + 0.5);
	float h = UV2.y;
	vec4 at = texelFetch(roots, ivec2(i, 0), 0);
	vec4 skin = texelFetch(roots, ivec2(i, 1), 0);
	soaked = skin.w;
	at.w *= 1.0 - 0.3 * soaked; // heavy with it the hairs lie down
	vec3 n = skin.xyz, comb = texelFetch(roots, ivec2(i, 2), 0).xyz;
	float breeze = sin(TIME * 1.7 + at.x * 9.0 + at.y * 5.0) * 0.6 + sin(TIME * 2.9 - at.z * 14.0) * 0.4;
	// It stands up at the root, lies down with the stroke and hangs a little.
	vec3 way = n * stand + comb * (0.45 + 0.5 * h) + (bend + comb * breeze * 0.05 + vec3(0.0, -0.22, 0.0)) * h;
	way += n * max(0.0, 0.3 - dot(way, n)); // never into the skin
	way = normalize(way);
	VERTEX = at.xyz + way * (h * at.w);
	NORMAL = n;
	along = (VIEW_MATRIX * vec4(way, 0.0)).xyz; // the cape never turns, so its space is that of the world
	height = h;
}

void fragment() {
	vec2 uv = UV / tile;
	vec2 dx = dFdx(uv) * 0.7, dy = dFdy(uv) * 0.7;
	float h = height;
	// The tips of a lock lean together.
	vec2 lean = textureGrad(strands, uv, dx, dy).ba * 2.0 - 1.0;
	vec4 hair = textureGrad(strands, uv - lean * (lock_strength * (1.0 + 1.2 * soaked) * h * h), dx, dy);
	if (h > 0.001 && hair.r < h) discard;
	float shade = hair.g;
	ALBEDO = mix(mix(deep.rgb, middle.rgb, clamp(h * 2.2, 0.0, 1.0)), tip.rgb, smoothstep(0.45, 0.95, h + (shade - 0.5) * 0.5)) * (0.7 + 0.6 * shade);
	wet = 0.0;
	if (blood_on && soaked > 0.004) {
		vec3 pattern = textureLod(blood_pattern, vec3(UV, 0.3) / BLOOD_TILE, 0.0).rgb;
		wet = smoothstep(-0.04, 0.06, soaked * 1.07 - pattern.r);
		ALBEDO = mix(ALBEDO, mix(blood_thick, blood_fresh, clamp(h * 0.9 + (shade - 0.5) * 0.4, 0.0, 1.0)), wet * 0.94);
	}
	AO = mix(0.22, 1.0, clamp(h * 1.25, 0.0, 1.0)); // between the hairs it is dark
	AO_LIGHT_AFFECT = 1.0;
	ROUGHNESS = 1.0;
	ALBEDO *= 1.0 - veil.a;
	EMISSION = veil.rgb * veil.a;
}

void light() {
	float front = clamp((dot(NORMAL, LIGHT) + 0.4) / 1.4, 0.0, 1.0);
	float behind = pow(clamp(dot(-VIEW, LIGHT), 0.0, 1.0), 3.0) * through * height; // its outline glows before a fire
	float across = dot(normalize(along), normalize(LIGHT + VIEW));
	float gloss = pow(clamp(1.0 - across * across, 0.0, 1.0), 24.0) * sheen * height * front * (1.0 - 0.85 * wet); // soaked hair sticks together and no longer shimmers
	if (wet > 0.0) {
		float shine = pow(clamp(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0, 1.0), 40.0) + pow(clamp(1.0 - across * across, 0.0, 1.0), 60.0) * 0.5;
		SPECULAR_LIGHT += LIGHT_COLOR * ATTENUATION * (shine * wet * height * front * 0.12 * blood_shine) * vec3(1.0, 0.55, 0.5);
	}
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * (front + behind + gloss) / PI;
}
