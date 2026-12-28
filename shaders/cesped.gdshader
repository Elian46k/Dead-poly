shader_type spatial;
render_mode cull_disabled;

uniform float fuerza_viento = 0.18;
uniform float velocidad_viento = 1.6;
uniform vec2 direccion_viento = vec2(1.0, 0.35);
uniform float escala_rafagas = 9.0;

varying vec3 color_mata;

void vertex() {
	vec3 base = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	vec2 dir = normalize(direccion_viento);
	float fase = dot(base.xz, dir) / escala_rafagas - TIME * velocidad_viento;
	float rafaga = sin(fase * TAU * 0.5) * 0.65
			+ sin(fase * 7.3 + base.x * 1.7 + base.z * 2.3) * 0.35;
	// UV.y = 0 en la raíz y 1 en la punta: la raíz no se mueve.
	float peso = UV.y * UV.y;
	vec3 empuje = vec3(dir.x, 0.0, dir.y) * (rafaga + 0.4) * fuerza_viento * peso;
	// El empuje está en mundo; se lleva al espacio de la mata (rotada y escalada).
	VERTEX += inverse(mat3(MODEL_MATRIX)) * empuje;
	// Color por instancia; la punta algo más clara que la base.
	color_mata = COLOR.rgb * mix(0.8, 1.35, UV.y);
}

void fragment() {
	ALBEDO = color_mata;
	// Normal hacia arriba: el césped se ilumina igual que el suelo, sin caras negras.
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
}
