// Mist in the low places of the land. The map says how much of it lies where, and how high the ground is there. See Hollows.cs.
shader_type fog;

uniform sampler2D hollows : filter_linear, repeat_disable;
uniform sampler3D clouds : filter_linear, repeat_enable;
uniform vec4 colour : source_color = vec4(0.8, 0.72, 0.74, 1.0);
uniform float wide = 726.0; // metres the map covers
global uniform float mist_share; // how much of it the mood wants
uniform float thick = 0.04; // per metre
uniform float high = 1.6; // metres until it is a third as thick

void fog() {
	vec3 at = WORLD_POSITION;
	vec2 here = texture(hollows, at.xz / wide + 0.5).rg;
	DENSITY = 0.0;
	if (here.r > 0.0) {
		vec3 way = vec3(-0.2, 0.0, 0.05) * TIME;
		float cloud = texture(clouds, (at * vec3(1.0, 2.0, 1.0) - way) / 30.0).r * 0.65 + texture(clouds, (at * vec3(1.0, 1.6, 1.0) - way * 1.7) / 10.0).r * 0.35;
		DENSITY = thick * mist_share * here.r * smoothstep(0.32, 0.66, cloud) * exp(-abs(at.y - here.g) / high);
	}
	ALBEDO = colour.rgb;
}
