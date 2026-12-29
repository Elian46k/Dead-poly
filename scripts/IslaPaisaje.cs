using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace DeadPoly;

/// <summary>
/// Pinta la isla (arena, tierra, hierba) y siembra el césped por zonas.
/// Todo se calcula a partir del contorno real de la malla; el .glb no se modifica.
/// </summary>
[Tool]
[GlobalClass]
public partial class IslaPaisaje : Node3D
{
	[Export] public NodePath Isla { get; set; } = "../Isla";

	[ExportToolButton("Regenerar")] private Callable BotonRegenerar => Callable.From(Regenerar);

	[ExportGroup("Colores")]
	[Export] public Color ColorArena { get; set; } = new("e8d3a0");
	[Export] public Color ColorArenaHumeda { get; set; } = new("c2a774");
	[Export] public Color ColorTierra { get; set; } = new("a57c52");
	[Export] public Color ColorHierba { get; set; } = new("8fae4a");
	[Export] public Color ColorHierbaOscura { get; set; } = new("6c9440");

	[ExportGroup("Franjas (metros)")]
	[Export(PropertyHint.Range, "1,60,0.5")] public float AnchoArena { get; set; } = 14f;
	[Export(PropertyHint.Range, "0,10,0.5")] public float AnchoArenaHumeda { get; set; } = 3f;
	[Export(PropertyHint.Range, "0.5,20,0.5")] public float TransicionArena { get; set; } = 4f;
	[Export(PropertyHint.Range, "0,15,0.5")] public float IrregularidadBorde { get; set; } = 5f;

	[ExportGroup("Manchas de hierba")]
	[Export(PropertyHint.Range, "0,1,0.01")] public float CantidadHierba { get; set; } = 0.52f;
	[Export(PropertyHint.Range, "0.01,0.4,0.01")] public float SuavidadHierba { get; set; } = 0.06f;
	[Export(PropertyHint.Range, "5,80,1")] public float TamanoManchas { get; set; } = 22f;
	[Export] public int Semilla { get; set; } = 7;

	[ExportGroup("Césped")]
	/// <summary>Matas por metro cuadrado.</summary>
	[Export(PropertyHint.Range, "0,12,0.1")] public float Densidad { get; set; } = 4f;
	[Export] public Vector2 EscalaMinMax { get; set; } = new(0.7f, 1.35f);
	[Export(PropertyHint.Range, "0.05,1,0.01")] public float AlturaMata { get; set; } = 0.36f;
	[Export(PropertyHint.Range, "0,0.3,0.01")] public float VariacionColor { get; set; } = 0.1f;
	[Export(PropertyHint.Range, "4,64,1")] public float TamanoZona { get; set; } = 12f;
	/// <summary>Margen extra alrededor de la pantalla en el que se siguen mostrando zonas.</summary>
	[Export(PropertyHint.Range, "0,60,1")] public float MargenVisible { get; set; } = 1f;

	[ExportGroup("Viento")]
	[Export(PropertyHint.Range, "0,0.6,0.01")] public float FuerzaViento { get; set; } = 0.1f;
	[Export(PropertyHint.Range, "0,6,0.1")] public float VelocidadViento { get; set; } = 1.2f;
	[Export] public Vector2 DireccionViento { get; set; } = new(1f, 0.35f);

	public int TotalMatas { get; private set; }
	public int TotalZonas => _zonas.Count;
	public int ZonasVisibles { get; private set; }

	private const float TexelMetros = 0.35f;
	private const float MargenMapa = 2f;

	private sealed class Zona
	{
		public MultiMeshInstance3D Nodo;
		public Vector2 Centro;
		public bool Visible = true; // copia local: evita preguntar al motor cada fotograma
	}

	private readonly List<Zona> _zonas = new();
	private float[] _mapa; // RGBA por texel
	private int _ancho, _alto;
	private Vector2 _origen, _tamano;
	private float _alturaSuelo;

	/// <summary>Altura de la cara superior de la isla.</summary>
	public float AlturaSuelo => _alturaSuelo;

	/// <summary>Rectángulo (XZ) que contiene la isla.</summary>
	public Rect2 Limites => new(_origen, _tamano);

	public override void _Ready() => Regenerar();

	/// <summary>Terreno en un punto: metros a la costa, distancia con el borde irregular y cantidad de hierba (0..1).</summary>
	public (float Costa, float Franja, float Verde) Suelo(float x, float z)
	{
		if (DistanciaAlBorde(x, z) <= 0f) return (0f, 0f, 0f);
		var m = Muestrear(x, z);
		float franja = m.X + m.Y * IrregularidadBorde;
		return (m.X, franja, Verde(m.Z, franja));
	}

	// Misma fórmula que isla.gdshader.
	private float Verde(float mancha, float franja) =>
		Mathf.SmoothStep(1f - CantidadHierba - SuavidadHierba, 1f - CantidadHierba + SuavidadHierba, mancha)
		* Mathf.SmoothStep(AnchoArena, AnchoArena + TransicionArena, franja);

	/// <summary>Metros desde el punto hasta la costa; 0 si está fuera de la isla.</summary>
	public float DistanciaAlBorde(float x, float z)
	{
		if (_mapa == null || x < _origen.X || z < _origen.Y || x > _origen.X + _tamano.X || z > _origen.Y + _tamano.Y)
			return 0f;
		return Muestrear(x, z).X;
	}

	public void Regenerar()
	{
		var raiz = GetNodeOrNull(Isla);
		var malla = raiz == null ? null : BuscarMalla(raiz);
		if (malla == null)
		{
			GD.PushWarning("IslaPaisaje: no se encontró la malla de la isla.");
			return;
		}

		var bordes = Contorno(malla);
		CalcularMapa(bordes);
		AplicarSuelo(malla);
		Sembrar();
	}

	private static MeshInstance3D BuscarMalla(Node n)
	{
		if (n is MeshInstance3D m) return m;
		foreach (var hijo in n.GetChildren())
			if (BuscarMalla(hijo) is { } encontrado) return encontrado;
		return null;
	}

	/// <summary>Aristas de la cara superior que solo pertenecen a un triángulo.</summary>
	private List<(Vector2 A, Vector2 B)> Contorno(MeshInstance3D malla)
	{
		var caras = malla.Mesh.GetFaces();
		var xf = malla.GlobalTransform;
		for (int i = 0; i < caras.Length; i++) caras[i] = xf * caras[i];

		float cima = float.MinValue;
		foreach (var v in caras) cima = Math.Max(cima, v.Y);
		_alturaSuelo = cima;

		static (int, int) Clave(Vector3 v) => ((int)MathF.Round(v.X * 100f), (int)MathF.Round(v.Z * 100f));
		var aristas = new Dictionary<((int, int), (int, int)), (int Veces, Vector2 A, Vector2 B)>();
		for (int i = 0; i < caras.Length; i += 3)
		{
			if (caras[i].Y < cima - 0.01f || caras[i + 1].Y < cima - 0.01f || caras[i + 2].Y < cima - 0.01f)
				continue;
			for (int k = 0; k < 3; k++)
			{
				var a = caras[i + k];
				var b = caras[i + (k + 1) % 3];
				var ka = Clave(a);
				var kb = Clave(b);
				var clave = ka.CompareTo(kb) < 0 ? (ka, kb) : (kb, ka);
				aristas.TryGetValue(clave, out var previo);
				aristas[clave] = (previo.Veces + 1, new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));
			}
		}

		var bordes = new List<(Vector2, Vector2)>();
		foreach (var e in aristas.Values)
			if (e.Veces == 1) bordes.Add((e.A, e.B));
		return bordes;
	}

	private void CalcularMapa(List<(Vector2 A, Vector2 B)> bordes)
	{
		var min = new Vector2(float.MaxValue, float.MaxValue);
		var max = -min;
		foreach (var (a, b) in bordes)
		{
			min = min.Min(a).Min(b);
			max = max.Max(a).Max(b);
		}
		_origen = min - Vector2.One * MargenMapa;
		_tamano = max - min + Vector2.One * MargenMapa * 2f;
		_ancho = Mathf.CeilToInt(_tamano.X / TexelMetros);
		_alto = Mathf.CeilToInt(_tamano.Y / TexelMetros);
		_mapa = new float[_ancho * _alto * 4];

		var borde = Ruido(Semilla, 1f / 11f, 3);
		var manchas = Ruido(Semilla + 1, 1f / TamanoManchas, 4);
		var tono = Ruido(Semilla + 2, 1f / 7f, 2);

		Parallel.For(0, _alto, y =>
		{
			for (int x = 0; x < _ancho; x++)
			{
				var p = _origen + new Vector2((x + 0.5f) / _ancho, (y + 0.5f) / _alto) * _tamano;
				float mejor = float.MaxValue;
				bool dentro = false;
				foreach (var (a, b) in bordes)
				{
					var ab = b - a;
					float t = Math.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
					mejor = Math.Min(mejor, p.DistanceSquaredTo(a + ab * t));
					if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < a.X + (p.Y - a.Y) / ab.Y * ab.X)
						dentro = !dentro;
				}
				int i = (y * _ancho + x) * 4;
				_mapa[i] = dentro ? MathF.Sqrt(mejor) : 0f;
				_mapa[i + 1] = Math.Clamp(borde.GetNoise2D(p.X, p.Y) * 1.8f, -1f, 1f);
				_mapa[i + 2] = Math.Clamp(0.5f + manchas.GetNoise2D(p.X, p.Y) * 0.9f, 0f, 1f);
				_mapa[i + 3] = Math.Clamp(0.5f + tono.GetNoise2D(p.X, p.Y) * 0.9f, 0f, 1f);
			}
		});
	}

	private static FastNoiseLite Ruido(int semilla, float frecuencia, int octavas) => new()
	{
		Seed = semilla,
		Frequency = frecuencia,
		NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
		FractalOctaves = octavas,
	};

	private void AplicarSuelo(MeshInstance3D malla)
	{
		var bytes = new byte[_mapa.Length * sizeof(float)];
		Buffer.BlockCopy(_mapa, 0, bytes, 0, bytes.Length);
		var imagen = Image.CreateFromData(_ancho, _alto, false, Image.Format.Rgbaf, bytes);
		imagen.Convert(Image.Format.Rgbah);

		var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/isla.gdshader") };
		mat.SetShaderParameter("mapa", ImageTexture.CreateFromImage(imagen));
		mat.SetShaderParameter("mapa_origen", _origen);
		mat.SetShaderParameter("mapa_tamano", _tamano);
		mat.SetShaderParameter("color_arena", ColorArena);
		mat.SetShaderParameter("color_arena_humeda", ColorArenaHumeda);
		mat.SetShaderParameter("color_tierra", ColorTierra);
		mat.SetShaderParameter("color_hierba", ColorHierba);
		mat.SetShaderParameter("color_hierba_oscura", ColorHierbaOscura);
		mat.SetShaderParameter("ancho_arena", AnchoArena);
		mat.SetShaderParameter("ancho_arena_humeda", AnchoArenaHumeda);
		mat.SetShaderParameter("transicion_arena", TransicionArena);
		mat.SetShaderParameter("irregularidad_borde", IrregularidadBorde);
		mat.SetShaderParameter("cantidad_hierba", CantidadHierba);
		mat.SetShaderParameter("suavidad_hierba", SuavidadHierba);
		malla.MaterialOverride = mat;
	}

	/// <summary>Lectura bilineal del mapa, igual que la que hace la GPU.</summary>
	private Vector4 Muestrear(float x, float z)
	{
		float fx = Math.Clamp((x - _origen.X) / _tamano.X * _ancho - 0.5f, 0f, _ancho - 1.001f);
		float fy = Math.Clamp((z - _origen.Y) / _tamano.Y * _alto - 0.5f, 0f, _alto - 1.001f);
		int x0 = (int)fx, y0 = (int)fy;
		Vector4 T(int px, int py)
		{
			int i = (py * _ancho + px) * 4;
			return new Vector4(_mapa[i], _mapa[i + 1], _mapa[i + 2], _mapa[i + 3]);
		}
		return T(x0, y0).Lerp(T(x0 + 1, y0), fx - x0)
			.Lerp(T(x0, y0 + 1).Lerp(T(x0 + 1, y0 + 1), fx - x0), fy - y0);
	}

	private void Sembrar()
	{
		foreach (var zona in _zonas) zona.Nodo.QueueFree();
		_zonas.Clear();
		TotalMatas = 0;
		if (Densidad <= 0f) return;

		var mata = CrearMata();
		var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/cesped.gdshader") };
		material.SetShaderParameter("fuerza_viento", FuerzaViento);
		material.SetShaderParameter("velocidad_viento", VelocidadViento);
		material.SetShaderParameter("direccion_viento", DireccionViento);

		float paso = 1f / MathF.Sqrt(Densidad);
		int porLado = Mathf.Max(1, Mathf.RoundToInt(TamanoZona / paso));
		paso = TamanoZona / porLado;
		int zx = Mathf.CeilToInt(_tamano.X / TamanoZona);
		int zz = Mathf.CeilToInt(_tamano.Y / TamanoZona);

		var transformadas = new List<Transform3D>();
		var colores = new List<Color>();
		for (int j = 0; j < zz; j++)
		for (int i = 0; i < zx; i++)
		{
			transformadas.Clear();
			colores.Clear();
			var esquina = _origen + new Vector2(i, j) * TamanoZona;
			var centro = esquina + Vector2.One * (TamanoZona * 0.5f);
			var rng = new Random(Semilla * 73856093 ^ i * 19349663 ^ j * 83492791);

			for (int b = 0; b < porLado; b++)
			for (int a = 0; a < porLado; a++)
			{
				float x = esquina.X + (a + rng.NextSingle()) * paso;
				float z = esquina.Y + (b + rng.NextSingle()) * paso;
				var m = Muestrear(x, z);

				// Nunca dentro de la arena.
				float d = m.X + m.Y * IrregularidadBorde;
				if (d < AnchoArena + TransicionArena * 0.6f || m.X < 1f) continue;
				float verde = Verde(m.Z, d);
				// Borde de la mancha: las matas se van aclarando en lugar de cortarse.
				float presencia = (verde - 0.5f) * 2f;
				if (presencia <= 0f || rng.NextSingle() > presencia + 0.15f) continue;

				float escala = Mathf.Lerp(EscalaMinMax.X, EscalaMinMax.Y, rng.NextSingle())
					* Mathf.Lerp(0.65f, 1f, Math.Min(presencia, 1f));
				var giro = new Basis(Vector3.Up, rng.NextSingle() * Mathf.Tau)
					.Scaled(Vector3.One * escala);
				// Posición local a la zona, para que su caja envolvente sea pequeña.
				transformadas.Add(new Transform3D(giro,
					new Vector3(x - centro.X, 0f, z - centro.Y)));

				var color = ColorHierbaOscura.Lerp(ColorHierba, Mathf.SmoothStep(0.3f, 0.7f, m.W));
				float brillo = 1f + (rng.NextSingle() * 2f - 1f) * VariacionColor;
				float calidez = (rng.NextSingle() * 2f - 1f) * VariacionColor * 0.5f;
				var lineal = color.SrgbToLinear();
				colores.Add(new Color(lineal.R * (brillo + calidez), lineal.G * brillo,
					lineal.B * (brillo - calidez)));
			}
			if (transformadas.Count == 0) continue;

			var mm = new MultiMesh
			{
				TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
				UseColors = true,
				Mesh = mata,
				InstanceCount = transformadas.Count,
			};
			for (int k = 0; k < transformadas.Count; k++)
			{
				mm.SetInstanceTransform(k, transformadas[k]);
				mm.SetInstanceColor(k, colores[k]);
			}
			var nodo = new MultiMeshInstance3D
			{
				Name = $"Zona_{i}_{j}",
				Multimesh = mm,
				MaterialOverride = material,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Position = new Vector3(centro.X, _alturaSuelo, centro.Y),
				ExtraCullMargin = 1f,
			};
			// Sin Owner: se regenera al cargar y no engorda el .tscn.
			AddChild(nodo);
			_zonas.Add(new Zona { Nodo = nodo, Centro = centro });
			TotalMatas += transformadas.Count;
		}
		ZonasVisibles = _zonas.Count;
	}

	/// <summary>Mata low poly: cinco hojas triangulares abiertas en abanico.</summary>
	private ArrayMesh CrearMata()
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		var rng = new Random(3);
		const int hojas = 5;
		for (int h = 0; h < hojas; h++)
		{
			float angulo = h * Mathf.Tau / hojas + rng.NextSingle() * 0.6f;
			var fuera = new Vector3(MathF.Cos(angulo), 0f, MathF.Sin(angulo));
			var lado = new Vector3(-fuera.Z, 0f, fuera.X) * 0.07f;
			var raiz = fuera * (h == 0 ? 0f : 0.07f);
			float alto = AlturaMata * (h == 0 ? 1f : 0.6f + rng.NextSingle() * 0.35f);
			var punta = raiz + fuera * alto * 0.35f + Vector3.Up * alto;

			st.SetUV(new Vector2(0, 0)); st.AddVertex(raiz - lado);
			st.SetUV(new Vector2(1, 0)); st.AddVertex(raiz + lado);
			st.SetUV(new Vector2(0.5f, 1)); st.AddVertex(punta);
		}
		st.GenerateNormals();
		return st.Commit();
	}

	/// <summary>Oculta las zonas que quedan fuera del radio alrededor del punto mirado.</summary>
	public void ActualizarVisibilidad(Vector3 foco, float radio)
	{
		float alcance = radio + MargenVisible + TamanoZona * 0.71f;
		var f = new Vector2(foco.X, foco.Z);
		int visibles = 0;
		foreach (var zona in _zonas)
		{
			bool ver = zona.Centro.DistanceSquaredTo(f) <= alcance * alcance;
			if (zona.Visible != ver) zona.Nodo.Visible = zona.Visible = ver;
			if (ver) visibles++;
		}
		ZonasVisibles = visibles;
	}
}
