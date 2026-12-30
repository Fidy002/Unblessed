// Mist that lies on the ground between the walls and drifts along. Where the fight is, in the middle, there is none.
shader_type fog;

uniform sampler3D clouds : filter_linear, repeat_enable;
uniform vec4 colour : source_color = vec4(0.8, 0.72, 0.74, 1.0);
global uniform float mist_share; // how much of it the mood wants
uniform float thick = 0.022; // per metre
uniform float high = 0.9; // metres until it is a third as thick
uniform float inner = 14.0;
uniform float outer = 60.0;

void fog() {
	vec3 at = WORLD_POSITION;
	vec3 way = vec3(-0.22, 0.02, 0.09) * TIME;
	float cloud = texture(clouds, (at * vec3(1.0, 2.2, 1.0) - way) / 26.0).r * 0.65 + texture(clouds, (at * vec3(1.0, 1.6, 1.0) - way * 1.7) / 9.0).r * 0.35;
	float away = length(at.xz - OBJECT_POSITION.xz);
	float there = smoothstep(inner, inner + 12.0, away) * (1.0 - smoothstep(outer - 4.0, outer + 4.0, away));
	DENSITY = thick * mist_share * smoothstep(0.4, 0.68, cloud) * exp(-max(at.y - OBJECT_POSITION.y, 0.0) / high) * there;
	ALBEDO = colour.rgb;
}
