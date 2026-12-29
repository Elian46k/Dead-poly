shader_type spatial;
// Primera pasada del objeto semitransparente: solo escribe profundidad, para que
// después se mezcle una única capa y no se acumulen las hojas unas sobre otras.
render_mode cull_disabled, unshaded, blend_mix, depth_draw_always, shadows_disabled;
#include "res://shaders/naturaleza.gdshaderinc"

void fragment() {
	if (recorte > 0.0 && texture(textura, UV).a < recorte) discard;
	ALBEDO = vec3(0.0);
	ALPHA = 0.0;
}
