// Común a las tres variantes: opaca, profundidad y fantasma.
// Las tres deben mover los vértices exactamente igual.
uniform sampler2D textura : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 tono : source_color = vec3(1.0);
uniform float saturacion : hint_range(0.0, 1.5) = 1.0;
// 0 = superficie maciza (corteza, roca); si no, umbral de recorte de la hoja.
uniform float recorte : hint_range(0.0, 1.0) = 0.0;
// Metros que se mece a un metro o más de altura.
uniform float viento : hint_range(0.0, 0.3) = 0.0;
// Metros que tiembla cada hoja por su cuenta, además del vaivén de la copa.
uniform float aleteo : hint_range(0.0, 0.2) = 0.0;
// 1 = la luz trata la hoja como si mirase hacia arriba: evita caras negras.
uniform float normal_arriba : hint_range(0.0, 1.0) = 0.0;

instance uniform float opacidad : instance_index(0) = 1.0;
instance uniform vec3 tinte : source_color, instance_index(1) = vec3(1.0);

void vertex() {
	vec3 mundo = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float base = MODEL_MATRIX[3].y;
	float altura = clamp(mundo.y - base, 0.0, 1.0);
	float peso = viento * altura;
	vec3 p = mundo; // posición en reposo: las fases no dependen del propio movimiento
	mundo.x += peso * sin(TIME * 1.5 + p.x * 0.6 + p.z * 0.4);
	mundo.z += peso * 0.6 * sin(TIME * 1.9 + p.z * 0.7);
	// Ráfagas que recorren la isla: el temblor crece y se calma, sin pararse del todo.
	float rafaga = 0.65 + 0.35 * sin(TIME * 0.7 - p.x * 0.12 - p.z * 0.05);
	// Onda corta (1-2 m): las hojas vecinas se mueven distinto y la copa no va en bloque.
	mundo += aleteo * altura * rafaga * vec3(
			sin(TIME * 2.9 + p.y * 3.7 + p.z * 4.3),
			sin(TIME * 3.4 + p.x * 4.1 + p.z * 3.1),
			sin(TIME * 2.6 + p.x * 3.3 + p.y * 4.6));
	VERTEX = (inverse(MODEL_MATRIX) * vec4(mundo, 1.0)).xyz;
}

vec3 color_base(vec3 c, vec3 instancia) {
	float gris = dot(c, vec3(0.2126, 0.7152, 0.0722));
	return max(mix(vec3(gris), c, saturacion), 0.0) * tono * instancia * tinte;
}
