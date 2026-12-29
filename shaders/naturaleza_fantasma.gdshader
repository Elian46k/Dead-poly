shader_type spatial;
// Segunda pasada: el color, con la opacidad de cada instancia.
render_mode cull_disabled, blend_mix, depth_draw_never;
#include "res://shaders/naturaleza.gdshaderinc"

void fragment() {
	vec4 t = texture(textura, UV);
	if (recorte > 0.0 && t.a < recorte) discard;
	ALBEDO = color_base(t.rgb, COLOR.rgb);
	NORMAL = normalize(mix(NORMAL, (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz, normal_arriba));
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
	ALPHA = opacidad;
}
