// Común a las tres variantes: opaca, profundidad y fantasma.
// Las tres deben mover los vértices exactamente igual.
uniform sampler2D textura : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 tono : source_color = vec3(1.0);
uniform float saturacion : hint_range(0.0, 1.5) = 1.0;
// 0 = superficie maciza (corteza, roca); si no, umbral de recorte de la hoja.
uniform float recorte : hint_range(0.0, 1.0) = 0.0;
// Metros que se mece a un metro o más de altura.
uniform float viento : hint_range(0.0, 0.3) = 0.0;
// 1 = la luz trata la hoja como si mirase hacia arriba: evita caras negras.
uniform float normal_arriba : hint_range(0.0, 1.0) = 0.0;

instance uniform float opacidad : instance_index(0) = 1.0;
instance uniform vec3 tinte : source_color, instance_index(1) = vec3(1.0);

void vertex() {
	vec3 mundo = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float base = MODEL_MATRIX[3].y;
	float peso = viento * clamp(mundo.y - base, 0.0, 1.0);
	mundo.x += peso * sin(TIME * 1.5 + mundo.x * 0.6 + mundo.z * 0.4);
	mundo.z += peso * 0.6 * sin(TIME * 1.9 + mundo.z * 0.7);
	VERTEX = (inverse(MODEL_MATRIX) * vec4(mundo, 1.0)).xyz;
}

vec3 color_base(vec3 c, vec3 instancia) {
	float gris = dot(c, vec3(0.2126, 0.7152, 0.0722));
	return max(mix(vec3(gris), c, saturacion), 0.0) * tono * instancia * tinte;
}
