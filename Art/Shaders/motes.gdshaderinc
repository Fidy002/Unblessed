// A flat thing that always faces the eye, or lies along its way if it flies fast. See Motes.cs.
uniform sampler2D picture : source_color, filter_linear_mipmap;
uniform vec4 tint : source_color = vec4(1.0);
uniform float strength = 1.0;
varying float dense;
varying float gone;
varying vec3 dye; // of this one alone

vec3 unpack(float packed) { return vec3(mod(packed, 256.0), mod(floor(packed / 256.0), 256.0), floor(packed / 65536.0)) / 255.0; }

vec3 mote(vec2 corner, vec3 middle, vec3 streak, vec4 own, mat4 view) {
	vec3 at = (view * vec4(middle, 1.0)).xyz;
	vec2 along = (view * vec4(streak, 0.0)).xy;
	float far = length(along);
	vec2 x, y;
	if (far > own.x * 0.2) {
		y = along / far;
		x = vec2(y.y, -y.x);
		return at + vec3(x * corner.x * own.x + y * corner.y * (own.x + far), 0.0);
	}
	float s = sin(own.y), c = cos(own.y);
	x = vec2(c, s);
	y = vec2(-s, c);
	return at + vec3((x * corner.x + y * corner.y) * own.x, 0.0);
}
