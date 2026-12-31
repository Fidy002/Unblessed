// All of drenched.gdshader and drenched_carried.gdshader.
#include "blood.gdshaderinc"

#ifdef CARRIED
#include "carried.gdshaderinc"
#else
uniform vec4 tint : source_color = vec4(1.0);
uniform sampler2D colour_map : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_map : hint_roughness_g, filter_linear_mipmap_anisotropic, repeat_enable; // occlusion, roughness, metal
uniform sampler2D normal_map : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 orm = vec3(1.0);
uniform float bump = 1.0;
#endif

uniform sampler3D blood_cells : filter_linear, repeat_disable;
uniform vec3 blood_from; // the corner of the net, in the space of the mesh
uniform vec3 blood_room = vec3(1.0); // and how large it is
uniform float blood_metres = 1.0; // one unit of the mesh
uniform bool bends = false; // it has bones: the mesh no longer knows how it was at rest, so that is looked up
uniform sampler2D rest_map : filter_nearest, repeat_disable;

varying vec3 rest;

void vertex() {
	rest = bends ? texelFetch(rest_map, ivec2(VERTEX_ID % 256, VERTEX_ID / 256), 0).xyz : VERTEX;
}

void fragment() {
#ifdef CARRIED
	vec2 kind;
	vec3 colour = carried(rest, COLOR.r, kind), stuff = vec3(1.0, kind), normal = NORMAL;
#else
	vec3 stuff = texture(orm_map, UV).rgb * orm, colour = texture(colour_map, UV).rgb * tint.rgb;
	vec2 lean = (texture(normal_map, UV).xy * 2.0 - 1.0) * bump;
	vec3 normal = normalize(TANGENT * lean.x + BINORMAL * lean.y + NORMAL * sqrt(max(1.0 - dot(lean, lean), 0.0)));
#endif
	vec3 px = dFdx(rest) * blood_metres, py = dFdy(rest) * blood_metres, vx = dFdx(VERTEX), vy = dFdy(VERTEX);
	SPECULAR = 0.5;
	if (blood_on) {
		// In the pose at rest his arms are stretched out: there down is towards the hand.
		bool arm = bends && abs(rest.x) > 0.27 && rest.y > 1.4;
		vec3 up = arm ? vec3(-sign(rest.x), 0.0, 0.0) : vec3(0.0, 1.0, 0.0);
		vec3 cell = (rest - blood_from) / blood_room;
		float much = blood_left(textureLod(blood_cells, cell, 0.0).rg);
		float above = bends ? blood_left(textureLod(blood_cells, cell + up * 0.11 / blood_room, 0.0).rg) : 0.0;
		if (max(much, above) > 0.004) {
			vec3 p = rest * blood_metres;
			Blood b = arm ? blood_at(vec3(p.y, -abs(p.x), p.z), vec3(px.y, -sign(p.x) * px.x, px.z), vec3(py.y, -sign(p.x) * py.x, py.z), much, above) : blood_at(p, px, py, much, above);
			colour = blood_colour(colour, b);
			SPECULAR = mix(SPECULAR, blood_shine, b.cover);
			stuff.g = blood_rough(stuff.g, b);
			stuff.b *= 1.0 - b.cover * mix(0.5, 0.97, b.film);
			stuff.r = mix(stuff.r, 1.0, b.cover * b.thick * 0.6);
			normal = normalize(mix(normal, NORMAL, b.cover * b.thick * 0.6)); // it fills the weave
			normal = blood_bend(vx, vy, normal, b.slope);
		}
	}
	NORMAL = normal;
	ALBEDO = colour;
	AO = stuff.r;
	ROUGHNESS = stuff.g;
	METALLIC = stuff.b;
}
