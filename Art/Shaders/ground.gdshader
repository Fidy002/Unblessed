// The ground between the arenas: heath, mud and rock, as much of each as World has painted there.
shader_type spatial;

uniform sampler2D paint : filter_linear_mipmap, repeat_disable; // heath, mud, rock
uniform vec2 land = vec2(-360.0, 0.0013888889); // its corner, 1 / its width
uniform sampler2D heath_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D heath_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D heath_orm : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D mud_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D mud_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D mud_orm : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 metres = vec3(4.3, 3.6, 13.0); // until each of them repeats
uniform vec3 bump = vec3(1.0, 1.3, 2.4);
uniform vec3 smoothness = vec3(0.26, 0.82, 0.35); // the most each of them can have
uniform vec3 mud_tint = vec3(0.95, 0.9, 0.86);
uniform vec3 rock_tint = vec3(0.5, 0.53, 0.6);

varying vec3 place;

void vertex() {
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	TANGENT = normalize(vec3(1.0, 0.0, 0.0) - NORMAL * NORMAL.x);
	BINORMAL = cross(NORMAL, TANGENT);
}

vec3 unpack(vec3 n, float much) {
	n.xy = (n.xy * 2.0 - 1.0) * much;
	return vec3(n.xy, sqrt(max(0.0, 1.0 - dot(n.xy / much, n.xy / much))));
}

void fragment() {
	vec3 much = texture(paint, (place.xz - land.x) * land.y).rgb;
	much /= max(much.r + much.g + much.b, 1e-3);
	vec3 colour = vec3(0.0), normal = vec3(0.0), orm = vec3(0.0);
	// Outside of these the hardware would not know how fast the pictures shrink.
	vec2 a = place.xz / metres.x, b = place.xz / metres.y, c = place.xz / metres.z;
	vec2 ax = dFdx(a), ay = dFdy(a), bx = dFdx(b), by = dFdy(b), cx = dFdx(c), cy = dFdy(c);
	if (much.r > 0.004) {
		vec3 m = textureGrad(heath_orm, a, ax, ay).rgb;
		colour += textureGrad(heath_colour, a, ax, ay).rgb * much.r;
		normal += unpack(textureGrad(heath_normal, a, ax, ay).rgb, bump.x) * much.r;
		orm += vec3(m.r, 1.0 - (1.0 - m.g) * smoothness.x, 0.0) * much.r;
	}
	if (much.g > 0.004) {
		vec3 m = textureGrad(mud_orm, b, bx, by).rgb;
		colour += textureGrad(mud_colour, b, bx, by).rgb * mud_tint * much.g;
		normal += unpack(textureGrad(mud_normal, b, bx, by).rgb, bump.y) * much.g;
		orm += vec3(m.r, 1.0 - (1.0 - m.g) * smoothness.y, 0.0) * much.g;
	}
	if (much.b > 0.004) {
		vec3 m = textureGrad(mud_orm, c, cx, cy).rgb;
		colour += textureGrad(mud_colour, c, cx, cy).rgb * rock_tint * much.b;
		normal += unpack(textureGrad(mud_normal, c, cx, cy).rgb, bump.z) * much.b;
		orm += vec3(m.r, 1.0 - (1.0 - m.g) * smoothness.z, 0.0) * much.b;
	}
	ALBEDO = colour;
	NORMAL_MAP = normalize(normal) * 0.5 + 0.5;
	AO = orm.r;
	ROUGHNESS = orm.g;
	METALLIC = 0.0;
}
