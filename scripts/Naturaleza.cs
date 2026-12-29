using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>
/// Reparte árboles, arbustos, rocas, plantas y flores por la isla, pone colisión a troncos y
/// rocas y vuelve semitransparente lo que tape al jugador. Entre dos objetos cualesquiera queda siempre
/// "PasoMinimo" libre, así que no se forman muros ni rincones sin salida.
/// </summary>
[Tool]
[GlobalClass]
public partial class Naturaleza : Node3D
{
	private const string Modelos = "res://assets/naturaleza/modelos/";
	private const string Materiales = "res://assets/naturaleza/materiales/";

	[Export] public IslaPaisaje Paisaje { get; set; }
	[Export] public Node3D Jugador { get; set; }

	[ExportToolButton("Regenerar")] private Callable BotonRegenerar => Callable.From(Regenerar);

	[ExportGroup("Reparto")]
	/// <summary>0 = un reparto distinto en cada partida.</summary>
	[Export] public int Semilla { get; set; } = 21;
	/// <summary>Metros cuadrados por cada árbol, arbusto o roca (más = menos cantidad).</summary>
	[Export(PropertyHint.Range, "40,1000,5")] public float AreaPorArbol { get; set; } = 130f;
	[Export(PropertyHint.Range, "40,1000,5")] public float AreaPorArbusto { get; set; } = 150f;
	[Export(PropertyHint.Range, "40,2000,5")] public float AreaPorRoca { get; set; } = 380f;
	/// <summary>Plantas pequeñas y flores por metro cuadrado de hierba.</summary>
	[Export(PropertyHint.Range, "0,2,0.05")] public float DensidadPlantas { get; set; } = 0.45f;
	/// <summary>Variación de tamaño respecto a la escala real del modelo.</summary>
	[Export(PropertyHint.Range, "0,0.5,0.01")] public float VariacionEscala { get; set; } = 0.12f;

	[ExportGroup("Espacio libre (metros)")]
	/// <summary>Hueco mínimo entre dos árboles, arbustos o rocas. El jugador mide 0.7 de ancho y un zombi 0.8.</summary>
	[Export(PropertyHint.Range, "1,6,0.1")] public float PasoMinimo { get; set; } = 2.2f;
	[Export(PropertyHint.Range, "2,20,0.5")] public float SeparacionArboles { get; set; } = 7.5f;
	[Export] public float ClaroInicial { get; set; } = 5f;
	[Export] public float MargenCosta { get; set; } = 4f;

	[ExportGroup("Transparencia")]
	[Export(PropertyHint.Range, "0.05,1,0.01")] public float OpacidadMinima { get; set; } = 0.4f;
	/// <summary>Metros alrededor del jugador que deben quedar a la vista.</summary>
	[Export(PropertyHint.Range, "0.2,3,0.05")] public float RadioVisible { get; set; } = 0.7f;
	/// <summary>Cambio de opacidad por segundo.</summary>
	[Export(PropertyHint.Range, "0.5,20,0.5")] public float RapidezFundido { get; set; } = 4f;

	private enum Clase { Arbol, Arbusto, Roca, Planta }

	private sealed class Modelo
	{
		public Clase Clase;
		public Mesh Malla;
		public Transform3D Base; // del espacio de la malla a metros
		public Material[] Superficies;
		public Vector2 Centro;   // huella en el suelo, relativa al origen
		public float Radio, Alto;
		public Vector3[] Puntos; // muestras de la superficie, para saber si tapa al jugador
	}

	private sealed class Objeto
	{
		public Modelo Modelo;
		public Transform3D Sitio;
		public Vector2 Centro;
		public float Radio;
		public MeshInstance3D Nodo, Fantasma;
		public float Opacidad = 1f;
	}

	private const float Celda = 8f, Trozo = 24f, AlcanceVista = 15f;

	private readonly Dictionary<string, Modelo> _modelos = new();
	private readonly Dictionary<Material, Material> _fantasmas = new();
	private readonly Dictionary<(int, int), List<Objeto>> _rejilla = new();
	private readonly HashSet<Objeto> _fundidos = new();
	private readonly List<Objeto> _terminados = new();

	public int TotalArboles { get; private set; }
	public int TotalArbustos { get; private set; }
	public int TotalRocas { get; private set; }
	public int TotalPlantas { get; private set; }

	private static readonly string[] Palmeras = Serie("PalmTree", 5), Pinos = Serie("PineTree", 5),
		Robles = Serie("NormalTree", 5), Abedules = Serie("BirchTree", 5), Arces = Serie("MapleTree", 5),
		Secos = Serie("DeadTree", 10), Rocas = Serie("Rock", 5);
	private static readonly string[] Arbustos =
		{ "Bush", "Bush_Flowers", "Bush_Large", "Bush_Large_Flowers", "Bush_Small", "Bush_Small_Flowers" };
	private static readonly string[] Flores =
	{
		"Flower_1", "Flower_1_Clump", "Flower_2", "Flower_2_Clump", "Flower_3_Clump", "Flower_4_Clump",
		"Flower_5_Clump", "Petals_1", "Petals_2", "Petals_3", "Petals_4",
	};
	private static readonly string[] Hierbas =
		{ "Grass_Large", "Grass_Large_Extruded", "Grass_Small", "Plant_1", "Plant_2", "Plant_Flowers" };

	private static string[] Serie(string nombre, int cuantos)
	{
		var lista = new string[cuantos];
		for (int i = 0; i < cuantos; i++) lista[i] = $"{nombre}_{i + 1}";
		return lista;
	}

	public override void _Ready() => Regenerar();

	public void Regenerar()
	{
		foreach (var hijo in GetChildren()) hijo.QueueFree();
		_rejilla.Clear();
		_fundidos.Clear();
		TotalArboles = TotalArbustos = TotalRocas = TotalPlantas = 0;
		if (Paisaje == null || Paisaje.Limites.Size == Vector2.Zero)
		{
			GD.PushWarning("Naturaleza: falta el Paisaje o aún no está calculado.");
			return;
		}

		int semilla = Semilla != 0 ? Semilla : (int)(GD.Randi() & 0x7fffffff);
		var rng = new Random(semilla);
		var bosque = new FastNoiseLite { Seed = semilla, Frequency = 1f / 45f };
		var macizos = new FastNoiseLite { Seed = semilla + 1, Frequency = 1f / 9f };

		TotalArboles = Repartir(rng, AreaPorArbol, (p, suelo) => ElegirArbol(rng, bosque, p, suelo));
		TotalRocas = Repartir(rng, AreaPorRoca, (_, _) => Uno(rng, Rocas));
		TotalArbustos = Repartir(rng, AreaPorArbusto, (_, suelo) => suelo.Verde > 0.3f ? Uno(rng, Arbustos) : null);
		SembrarPlantas(rng, macizos);
	}

	private static string Uno(Random rng, string[] lista) => lista[rng.Next(lista.Length)];

	private string ElegirArbol(Random rng, FastNoiseLite bosque, Vector2 p, (float Costa, float Franja, float Verde) suelo)
	{
		if (suelo.Franja < Paisaje.AnchoArena) return Uno(rng, Palmeras);
		if (suelo.Franja < Paisaje.AnchoArena + Paisaje.TransicionArena) return null;
		if (rng.NextSingle() < (suelo.Verde < 0.3f ? 0.5f : 0.08f)) return Uno(rng, Secos);
		// Cada zona tiene una especie dominante, con algún ejemplar suelto de las demás.
		float n = bosque.GetNoise2D(p.X, p.Y) + (rng.NextSingle() - 0.5f) * 0.35f;
		return Uno(rng, n < -0.25f ? Pinos : n < 0.08f ? Robles : n < 0.32f ? Abedules : Arces);
	}

	/// <summary>Un candidato al azar por celda: reparto irregular pero sin amontonamientos.</summary>
	private int Repartir(Random rng, float area, Func<Vector2, (float Costa, float Franja, float Verde), string> elegir)
	{
		float lado = MathF.Sqrt(area);
		var zona = Paisaje.Limites;
		int total = 0;
		for (float z = zona.Position.Y; z < zona.End.Y; z += lado)
		for (float x = zona.Position.X; x < zona.End.X; x += lado)
		for (int intento = 0; intento < 3; intento++)
		{
			var p = new Vector2(x + rng.NextSingle() * lado, z + rng.NextSingle() * lado);
			var suelo = Paisaje.Suelo(p.X, p.Y);
			if (suelo.Costa < MargenCosta || elegir(p, suelo) is not { } nombre) continue;
			var modelo = Cargar(nombre);
			var sitio = Colocacion(rng, p);
			float escala = sitio.Basis.Scale.X;
			var centro = sitio * new Vector3(modelo.Centro.X, 0f, modelo.Centro.Y);
			var objeto = new Objeto
			{
				Modelo = modelo, Sitio = sitio, Radio = modelo.Radio * escala, Centro = new Vector2(centro.X, centro.Z),
			};
			if (!Cabe(objeto)) continue;
			Plantar(objeto, escala, rng);
			total++;
			break;
		}
		return total;
	}

	private Transform3D Colocacion(Random rng, Vector2 p)
	{
		float escala = 1f + (rng.NextSingle() * 2f - 1f) * VariacionEscala;
		return new Transform3D(new Basis(Vector3.Up, rng.NextSingle() * Mathf.Tau).Scaled(Vector3.One * escala),
			new Vector3(p.X, Paisaje.AlturaSuelo, p.Y));
	}

	private bool Cabe(Objeto nuevo)
	{
		var inicio = Jugador != null ? new Vector2(Jugador.Position.X, Jugador.Position.Z) : Vector2.Zero;
		if (nuevo.Centro.DistanceTo(inicio) < ClaroInicial + nuevo.Radio) return false;
		if (Paisaje.DistanciaAlBorde(nuevo.Centro.X, nuevo.Centro.Y) < PasoMinimo + nuevo.Radio) return false;
		foreach (var otro in Cercanos(nuevo.Centro, SeparacionArboles + PasoMinimo + 3f))
		{
			float d = nuevo.Centro.DistanceTo(otro.Centro);
			if (d < nuevo.Radio + otro.Radio + PasoMinimo) return false;
			if (nuevo.Modelo.Clase == Clase.Arbol && otro.Modelo.Clase == Clase.Arbol && d < SeparacionArboles) return false;
		}
		return true;
	}

	private void Plantar(Objeto objeto, float escala, Random rng)
	{
		var modelo = objeto.Modelo;
		objeto.Nodo = new MeshInstance3D { Mesh = modelo.Malla, Transform = objeto.Sitio * modelo.Base };
		for (int i = 0; i < modelo.Superficies.Length; i++)
			objeto.Nodo.SetSurfaceOverrideMaterial(i, modelo.Superficies[i]);
		float brillo = 0.9f + rng.NextSingle() * 0.2f;
		objeto.Nodo.SetInstanceShaderParameter("tinte", new Color(brillo, brillo, brillo));
		// Sin Owner: se regenera al cargar y no engorda el .tscn.
		AddChild(objeto.Nodo);

		var clave = Clave(objeto.Centro);
		if (!_rejilla.TryGetValue(clave, out var lista)) _rejilla[clave] = lista = new List<Objeto>();
		lista.Add(objeto);
		// Los arbustos no llevan colisión: se atraviesan.
		if (Engine.IsEditorHint() || modelo.Clase == Clase.Arbusto) return;

		float alto = modelo.Clase == Clase.Arbol ? 3f : Math.Max(modelo.Alto * escala, 1.2f);
		var cuerpo = new StaticBody3D
		{
			CollisionLayer = Zombi.CapaMundo,
			CollisionMask = 0,
			Position = new Vector3(objeto.Centro.X, objeto.Sitio.Origin.Y + alto * 0.5f, objeto.Centro.Y),
		};
		cuerpo.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = objeto.Radio, Height = alto } });
		AddChild(cuerpo);
	}

	/// <summary>Plantas y flores: sin colisión y en MultiMesh por trozos.</summary>
	private void SembrarPlantas(Random rng, FastNoiseLite macizos)
	{
		if (DensidadPlantas <= 0f) return;
		var zona = Paisaje.Limites;
		int porTrozo = Mathf.RoundToInt(Trozo * Trozo * DensidadPlantas);
		var grupos = new Dictionary<Modelo, List<Transform3D>>();
		for (float tz = zona.Position.Y; tz < zona.End.Y; tz += Trozo)
		for (float tx = zona.Position.X; tx < zona.End.X; tx += Trozo)
		{
			grupos.Clear();
			var centro = new Vector3(tx + Trozo * 0.5f, Paisaje.AlturaSuelo, tz + Trozo * 0.5f);
			for (int i = 0; i < porTrozo; i++)
			{
				var p = new Vector2(tx + rng.NextSingle() * Trozo, tz + rng.NextSingle() * Trozo);
				var suelo = Paisaje.Suelo(p.X, p.Y);
				if (suelo.Costa < MargenCosta || suelo.Franja < Paisaje.AnchoArena + Paisaje.TransicionArena * 0.5f) continue;
				// En tierra solo crecen matas sueltas; en la hierba, además, macizos de flores.
				bool hierba = suelo.Verde > 0.4f;
				float macizo = macizos.GetNoise2D(p.X, p.Y);
				if (rng.NextSingle() > (hierba ? 0.65f + macizo : 0.15f) || Ocupado(p, 0.15f)) continue;
				bool flor = hierba && rng.NextSingle() < 0.5f + macizo * 0.6f;
				var modelo = Cargar(Uno(rng, flor ? Flores : Hierbas));
				if (!grupos.TryGetValue(modelo, out var lista)) grupos[modelo] = lista = new List<Transform3D>();
				var sitio = Colocacion(rng, p);
				sitio.Origin -= centro;
				lista.Add(sitio * modelo.Base);
			}
			foreach (var (modelo, lista) in grupos)
			{
				var mm = new MultiMesh
				{
					TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
					Mesh = modelo.Malla,
					InstanceCount = lista.Count,
				};
				for (int k = 0; k < lista.Count; k++) mm.SetInstanceTransform(k, lista[k]);
				AddChild(new MultiMeshInstance3D
				{
					Multimesh = mm,
					Position = centro,
					MaterialOverride = modelo.Superficies[0], // todas tienen una sola superficie
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
				TotalPlantas += lista.Count;
			}
		}
	}

	// ---------------------------------------------------------------- Modelos

	private Modelo Cargar(string nombre)
	{
		if (_modelos.TryGetValue(nombre, out var modelo)) return modelo;
		var escena = GD.Load<PackedScene>($"{Modelos}{nombre}.fbx").Instantiate();
		var (nodo, xf) = BuscarMalla(escena, Transform3D.Identity);
		modelo = new Modelo
		{
			Clase = nombre.Contains("Tree") ? Clase.Arbol : nombre.StartsWith("Bush") ? Clase.Arbusto
				: nombre.StartsWith("Rock") ? Clase.Roca : Clase.Planta,
			Malla = nodo.Mesh,
			Base = xf,
		};
		modelo.Superficies = new Material[modelo.Malla.GetSurfaceCount()];
		for (int i = 0; i < modelo.Superficies.Length; i++)
		{
			// El FBX trae el nombre del material; Grass_Large viene sin material ni UV.
			string material = modelo.Malla.SurfaceGetMaterial(i)?.ResourceName;
			if (string.IsNullOrEmpty(material)) material = "Grass";
			modelo.Superficies[i] = GD.Load<Material>($"{Materiales}{material}.tres");
		}
		if (modelo.Malla.SurfaceGetArrays(0)[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil)
			modelo.Malla = ConUV(modelo.Malla, xf);
		if (modelo.Clase != Clase.Planta) Medir(modelo);
		escena.Free();
		return _modelos[nombre] = modelo;
	}

	private static (MeshInstance3D, Transform3D) BuscarMalla(Node n, Transform3D xf)
	{
		if (n is Node3D n3) xf *= n3.Transform;
		if (n is MeshInstance3D m) return (m, xf);
		foreach (var hijo in n.GetChildren())
			if (BuscarMalla(hijo, xf) is { Item1: not null } encontrado) return encontrado;
		return (null, xf);
	}

	/// <summary>La textura de hierba es un degradado vertical: basta con asignar V según la altura.</summary>
	private static ArrayMesh ConUV(Mesh malla, Transform3D xf)
	{
		var datos = malla.SurfaceGetArrays(0);
		var vertices = datos[(int)Mesh.ArrayType.Vertex].AsVector3Array();
		float alto = 0.01f;
		foreach (var v in vertices) alto = Math.Max(alto, (xf * v).Y);
		var uv = new Vector2[vertices.Length];
		for (int i = 0; i < uv.Length; i++)
			uv[i] = new Vector2(0.5f, 1f - Math.Clamp((xf * vertices[i]).Y / alto, 0.02f, 0.98f));
		datos[(int)Mesh.ArrayType.TexUV] = uv;
		var nueva = new ArrayMesh();
		nueva.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, datos);
		return nueva;
	}

	/// <summary>Huella circular (solo el tronco en los árboles) y muestras de la superficie.</summary>
	private static void Medir(Modelo modelo)
	{
		var min = new Vector2(float.MaxValue, float.MaxValue);
		var max = -min;
		var datos = modelo.Malla.SurfaceGetArrays(0); // superficie 0: tronco, roca o follaje del arbusto
		float cintura = modelo.Clase == Clase.Arbol ? 0.9f : 1.2f;
		foreach (var v in datos[(int)Mesh.ArrayType.Vertex].AsVector3Array())
		{
			var p = modelo.Base * v;
			modelo.Alto = Math.Max(modelo.Alto, p.Y);
			if (p.Y < 0.05f || p.Y > cintura) continue;
			min = min.Min(new Vector2(p.X, p.Z));
			max = max.Max(new Vector2(p.X, p.Z));
		}
		if (min.X > max.X) min = max = Vector2.Zero; // sin vértices a esa altura
		modelo.Centro = (min + max) * 0.5f;
		float radio = Math.Max(max.X - min.X, max.Y - min.Y) * 0.5f;
		modelo.Radio = modelo.Clase switch
		{
			Clase.Arbol => Math.Clamp(radio, 0.2f, 0.55f),
			Clase.Arbusto => radio * 0.85f, // las hojas del borde ceden un poco
			_ => radio * 0.95f,
		};

		const float paso = 0.35f;
		var puntos = new Dictionary<Vector3I, Vector3>();
		var caras = modelo.Malla.GetFaces();
		for (int i = 0; i < caras.Length; i += 3)
		{
			Vector3 a = modelo.Base * caras[i], b = modelo.Base * caras[i + 1], c = modelo.Base * caras[i + 2];
			float lado = MathF.Max(a.DistanceTo(b), MathF.Max(b.DistanceTo(c), c.DistanceTo(a)));
			int n = Math.Max(1, Mathf.CeilToInt(lado / paso));
			for (int u = 0; u <= n; u++)
			for (int w = 0; w <= n - u; w++)
			{
				var p = a + (b - a) * u / n + (c - a) * w / n;
				if (p.Y > 0.2f) puntos.TryAdd((Vector3I)(p / paso).Floor(), p);
			}
		}
		modelo.Puntos = new Vector3[puntos.Count];
		puntos.Values.CopyTo(modelo.Puntos, 0);
	}

	// --------------------------------------------------------------- Consultas

	private static (int, int) Clave(Vector2 p) => (Mathf.FloorToInt(p.X / Celda), Mathf.FloorToInt(p.Y / Celda));

	private IEnumerable<Objeto> Cercanos(Vector2 p, float radio)
	{
		var (x0, z0) = Clave(p - Vector2.One * radio);
		var (x1, z1) = Clave(p + Vector2.One * radio);
		for (int z = z0; z <= z1; z++)
		for (int x = x0; x <= x1; x++)
			if (_rejilla.TryGetValue((x, z), out var lista))
				foreach (var objeto in lista) yield return objeto;
	}

	/// <summary>Verdadero si un círculo de ese radio pisa la huella de un árbol, arbusto o roca.</summary>
	public bool Ocupado(Vector2 p, float radio)
	{
		foreach (var o in Cercanos(p, radio + 2f))
			if (o.Centro.DistanceTo(p) < o.Radio + radio) return true;
		return false;
	}

	/// <summary>Desvía un rumbo (horizontal) lo justo para pasar rozando el primer obstáculo.</summary>
	public Vector3 Rodear(Vector3 posicion, Vector3 rumbo, float radio, float alcance)
	{
		float rapidez = rumbo.Length();
		if (rapidez < 0.01f) return rumbo;
		var p = new Vector2(posicion.X, posicion.Z);
		var dir = new Vector2(rumbo.X, rumbo.Z) / rapidez;
		Objeto primero = null;
		float cerca = float.MaxValue;
		foreach (var o in Cercanos(p, alcance + 2f))
		{
			if (o.Modelo.Clase == Clase.Arbusto) continue; // se atraviesan
			var hacia = o.Centro - p;
			float avance = hacia.Dot(dir);
			float libre = o.Radio + radio;
			if (avance <= 0f || avance - libre > alcance || MathF.Abs(dir.Cross(hacia)) > libre || avance >= cerca) continue;
			cerca = avance;
			primero = o;
		}
		if (primero == null) return rumbo;
		var centro = primero.Centro - p;
		float distancia = Math.Max(centro.Length(), 0.01f);
		// Tangente al obstáculo por el lado hacia el que ya apuntaba.
		float lado = dir.Cross(centro) > 0f ? -1f : 1f;
		float angulo = MathF.Asin(Math.Min((primero.Radio + radio) / distancia, 1f));
		var nuevo = (centro / distancia).Rotated(lado * angulo) * rapidez;
		return new Vector3(nuevo.X, 0f, nuevo.Y);
	}

	// ----------------------------------------------------------- Transparencia

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint() || Jugador == null) return;
		if (GetViewport().GetCamera3D() is not { } camara) return;

		var pies = Jugador.GetGlobalTransformInterpolated().Origin;
		var vista = camara.GlobalTransform.AffineInverse();
		foreach (var o in Cercanos(new Vector2(pies.X, pies.Z), AlcanceVista))
			if (o.Opacidad >= 1f && Tapa(o, vista, pies, RadioVisible)) _fundidos.Add(o);

		float paso = RapidezFundido * (float)delta;
		foreach (var o in _fundidos)
		{
			// Margen extra para soltarlo: evita que parpadee justo en el borde.
			float meta = Tapa(o, vista, pies, RadioVisible + 0.25f) ? OpacidadMinima : 1f;
			o.Opacidad = Mathf.MoveToward(o.Opacidad, meta, paso);
			Fundir(o);
			if (o.Opacidad >= 1f) _terminados.Add(o);
		}
		foreach (var o in _terminados) _fundidos.Remove(o);
		_terminados.Clear();
	}

	/// <summary>¿Hay superficie del objeto entre la cámara y el cuerpo del jugador?</summary>
	private static bool Tapa(Objeto o, Transform3D vista, Vector3 pies, float radio)
	{
		var a = vista * (pies + Vector3.Up * 0.2f);
		var b = vista * (pies + Vector3.Up * 1.7f);
		var xf = vista * o.Sitio;
		float largo = b.Y - a.Y;
		if (MathF.Abs(xf.Origin.X - a.X) > 9f) return false;
		foreach (var punto in o.Modelo.Puntos)
		{
			var q = xf * punto;
			float dx = q.X - a.X;
			if (MathF.Abs(dx) > radio) continue;
			float t = largo > 0.01f ? Math.Clamp((q.Y - a.Y) / largo, 0f, 1f) : 0f;
			float dy = q.Y - Mathf.Lerp(a.Y, b.Y, t);
			// En espacio de cámara, mayor Z = más cerca de la cámara.
			if (dx * dx + dy * dy < radio * radio && q.Z > Mathf.Lerp(a.Z, b.Z, t) + 0.1f) return true;
		}
		return false;
	}

	private void Fundir(Objeto o)
	{
		if (o.Opacidad >= 1f)
		{
			o.Fantasma?.QueueFree();
			o.Fantasma = null;
			o.Nodo.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
			return;
		}
		if (o.Fantasma == null)
		{
			// El original se queda solo para la sombra; la copia dibuja la versión translúcida.
			o.Fantasma = new MeshInstance3D
			{
				Mesh = o.Modelo.Malla,
				Transform = o.Nodo.Transform,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			for (int i = 0; i < o.Modelo.Superficies.Length; i++)
				o.Fantasma.SetSurfaceOverrideMaterial(i, MaterialFantasma(o.Modelo.Superficies[i]));
			o.Fantasma.SetInstanceShaderParameter("tinte", o.Nodo.GetInstanceShaderParameter("tinte"));
			AddChild(o.Fantasma);
			o.Nodo.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
		}
		o.Fantasma.SetInstanceShaderParameter("opacidad", o.Opacidad);
	}

	private Material MaterialFantasma(Material original)
	{
		if (_fantasmas.TryGetValue(original, out var hecho)) return hecho;
		var fuente = (ShaderMaterial)original;
		ShaderMaterial Copia(string shader, int prioridad)
		{
			var m = new ShaderMaterial { Shader = GD.Load<Shader>(shader), RenderPriority = prioridad };
			foreach (var nombre in new[] { "textura", "tono", "saturacion", "recorte", "viento", "aleteo", "normal_arriba" })
				m.SetShaderParameter(nombre, fuente.GetShaderParameter(nombre));
			return m;
		}
		var profundidad = Copia("res://shaders/naturaleza_profundidad.gdshader", 0);
		profundidad.NextPass = Copia("res://shaders/naturaleza_fantasma.gdshader", 1);
		return _fantasmas[original] = profundidad;
	}
}
