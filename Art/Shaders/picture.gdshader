// A picture that was filmed before nothing: its colours are already weighed by how solid they are.
shader_type canvas_item;
render_mode unshaded, blend_premul_alpha;

void fragment() {
	COLOR = texture(TEXTURE, UV);
}
