shader_type spatial;

// mapa: R = distancia al borde (m), G = ruido del borde (-1..1),
// B = ruido de manchas (0..1), A = ruido de tono (0..1).
// Lo genera IslaPaisaje.cs, que usa los mismos valores para sembrar el césped.
uniform sampler2D mapa : filter_linear, repeat_disable;
uniform vec2 mapa_origen;
uniform vec2 mapa_tamano = vec2(1.0);

uniform vec3 color_arena : source_color;
uniform vec3 color_arena_humeda : source_color;
uniform vec3 color_tierra : source_color;
uniform vec3 color_hierba : source_color;
uniform vec3 color_hierba_oscura : source_color;

uniform float ancho_arena = 12.0;
uniform float ancho_arena_humeda = 3.0;
uniform float transicion_arena = 5.0;
uniform float irregularidad_borde = 5.0;
uniform float cantidad_hierba = 0.55;
uniform float suavidad_hierba = 0.12;

varying vec3 pos_mundo;

void vertex() {
	pos_mundo = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec4 m = texture(mapa, (pos_mundo.xz - mapa_origen) / mapa_tamano);
	float d = m.r + m.g * irregularidad_borde;
	float medio = transicion_arena * 0.5;

	float tierra = smoothstep(ancho_arena - medio, ancho_arena + medio, d);
	float umbral = 1.0 - cantidad_hierba;
	float verde = smoothstep(umbral - suavidad_hierba, umbral + suavidad_hierba, m.b)
			* smoothstep(ancho_arena, ancho_arena + transicion_arena, d);

	vec3 arena = mix(color_arena_humeda, color_arena,
			smoothstep(ancho_arena_humeda * 0.5, ancho_arena_humeda * 1.5, m.r + m.g));
	vec3 hierba = mix(color_hierba_oscura, color_hierba, smoothstep(0.3, 0.7, m.a));
	vec3 color = mix(arena, color_tierra * (0.92 + 0.16 * m.a), tierra);
	ALBEDO = mix(color, hierba, verde);
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
}
