shader_type spatial;
render_mode cull_back;

uniform vec3 color_agua : source_color = vec3(0.08, 0.42, 0.55);
// Suma máxima de las tres olas = altura. Con el plano en y = 0.2 el agua
// se mueve entre 0.0 y 0.4: no asoma bajo la isla ni la inunda.
uniform float altura : hint_range(0.0, 0.2) = 0.2;
uniform float velocidad = 1.0;
// Exagera la inclinación de cada faceta solo en la luz, no en la geometría.
uniform float relieve = 6.0;

float ola(vec2 p, vec2 dir, float longitud, float rapidez) {
	return sin((dot(p, normalize(dir)) + TIME * velocidad * rapidez) * TAU / longitud);
}

void vertex() {
	vec2 p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
	VERTEX.y += altura * (0.5 * ola(p, vec2(1.0, 0.3), 22.0, 4.0)
			+ 0.3 * ola(p, vec2(-0.4, 1.0), 14.0, 3.0)
			+ 0.2 * ola(p, vec2(0.7, -0.8), 9.0, 2.5));
}

void fragment() {
	// Una normal por triángulo: aspecto low poly facetado.
	vec3 cara = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
	vec3 n = mat3(INV_VIEW_MATRIX) * cara;
	n.xz *= relieve;
	NORMAL = normalize(mat3(VIEW_MATRIX) * n);
	ALBEDO = color_agua;
	ROUGHNESS = 0.25;
}
