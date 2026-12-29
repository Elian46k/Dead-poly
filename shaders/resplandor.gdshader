shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;

// Resplandor de las armas del suelo: disco con aro que late, o haz vertical que se desvanece.
uniform vec4 color : source_color = vec4(1.0, 0.82, 0.34, 1.0);
uniform bool haz = false;

void fragment() {
	float latido = 0.5 + 0.5 * sin(TIME * 3.0);
	float alfa;
	float blanco;
	if (haz) {
		// En el cilindro sin tapas, UV.y va de 0 (arriba) a 0.5 (abajo).
		float h = clamp(1.0 - UV.y * 2.0, 0.0, 1.0);
		alfa = pow(1.0 - h, 2.0) * (0.32 + 0.12 * latido);
		blanco = 0.2;
	} else {
		float r = length(UV - 0.5) * 2.0;
		float aro = 1.0 - smoothstep(0.0, 0.09, abs(r - 0.52 - 0.05 * latido));
		alfa = pow(clamp(1.0 - r, 0.0, 1.0), 1.3) * 0.95 + aro * 0.75;
		blanco = 0.35 * aro + 0.45 * clamp(1.0 - r * 1.8, 0.0, 1.0);
	}
	ALBEDO = mix(color.rgb, vec3(1.0), blanco);
	ALPHA = clamp(alfa, 0.0, 1.0);
}
