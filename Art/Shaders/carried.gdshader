// The colours of what the classes have with them. drenched_carried.gdshader is the same with blood on it.
shader_type spatial;
#include "carried.gdshaderinc"

varying vec3 place;

void vertex() { place = VERTEX; }

void fragment() {
	vec2 stuff;
	ALBEDO = carried(place, COLOR.r, stuff);
	ROUGHNESS = stuff.x;
	METALLIC = stuff.y;
}
