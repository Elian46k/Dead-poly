shader_type spatial;
render_mode cull_disabled;
#include "res://shaders/naturaleza.gdshaderinc"

void fragment() {
	vec4 t = texture(textura, UV);
	if (recorte > 0.0 && t.a < recorte) discard;
	ALBEDO = color_base(t.rgb, COLOR.rgb);
	NORMAL = normalize(mix(NORMAL, (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz, normal_arriba));
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
}
