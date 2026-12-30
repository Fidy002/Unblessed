// Letters hewn out of iron: worn at their edges, glowing below as if they lay in embers, and split by one cut.
shader_type canvas_item;

uniform vec4 low : source_color = vec4(1.0, 0.25, 0.05, 1.0);
uniform vec4 high : source_color = vec4(0.9, 0.86, 0.76, 1.0);
uniform float size = 100.0; // of the letters, in pixels. All measures below are in letter heights
uniform vec4 cut = vec4(0.0); // slope, height, width, and whether there is one
uniform float reveal = 1.0;

varying vec2 place; // where in the word, up is up. Each letter sways by its own transform, so this keeps still

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

void vertex() {
	place = vec2(VERTEX.x, -VERTEX.y) / size;
}

void fragment() {
	vec2 p = place;
	float rough = noise(p * 14.0) * 0.6 + noise(p * 37.0) * 0.4;
	float alpha = smoothstep(rough * 0.75, rough * 0.75 + 0.25, COLOR.a);
	alpha *= 1.0 - 0.75 * smoothstep(0.76, 0.86, noise(vec2(p.x * 5.0 + p.y * 3.0, p.y * 60.0)));
	float off = abs(p.y - cut.y - p.x * cut.x + (rough - 0.5) * 0.05), edge = cut.z * 0.5;
	float open = mix(1.0, smoothstep(edge, edge + 0.015, off), cut.w);
	float heat = cut.w * exp(-max(0.0, off - edge) * 14.0);
	vec3 color = mix(low.rgb, high.rgb, smoothstep(0.05, 0.7, clamp(p.y + 0.5, 0.0, 1.0) + (rough - 0.5) * 0.35));
	color = mix(color, vec3(1.0, 0.62, 0.25), heat * 0.85);
	COLOR = vec4(color, alpha * open * step(rough * 0.98, reveal));
}
