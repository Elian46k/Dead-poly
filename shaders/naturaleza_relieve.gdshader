shader_type spatial;
render_mode cull_disabled;
#include "res://shaders/naturaleza.gdshaderinc"

// Solo para materiales con mapa de normales (cortezas).
uniform sampler2D relieve : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float fuerza_relieve : hint_range(0.0, 2.0) = 0.0;

void fragment() {
	vec4 t = texture(textura, UV);
	if (recorte > 0.0 && t.a < recorte) discard;
	ALBEDO = color_base(t.rgb, COLOR.rgb);
	NORMAL = normalize(mix(NORMAL, (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz, normal_arriba));
	NORMAL_MAP = texture(relieve, UV).rgb;
	NORMAL_MAP_DEPTH = fuerza_relieve;
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
}
