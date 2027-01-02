using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>
/// Estallido de dibujos animados: fogonazo, humo redondo, estrellas, astillas, onda en el suelo,
/// "¡BOOM!" y sonido. También sirve la polvareda pequeña con la que aparecen las cosas.
/// Se anima solo y se borra al terminar.
/// </summary>
public partial class Explosion : Node3D
{
	private sealed class Trozo
	{
		public Node3D Nodo;
		public Vector3 Velocidad, Giro;
		public float Gravedad, Tamano, Retraso, Vida;
		public bool Rebota;
	}

	// Mallas y materiales compartidos por todas las explosiones.
	private static readonly SphereMesh Bola = new() { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 6 };
	private static readonly BoxMesh Astilla = new() { Size = new Vector3(0.28f, 0.07f, 0.1f) };
	private static readonly ArrayMesh Estrella = CrearEstrella();
	private static readonly StandardMaterial3D Humo = Liso(new Color("f1ebe0")), HumoSombra = Liso(new Color("c9bfb2")),
		Fuego = Liso(new Color("ffb02e")), Amarillo = Liso(new Color("ffe14d"), true),
		Madera = Liso(new Color("9b4a2c")), MaderaClara = Liso(new Color("c98a4b"));

	private readonly List<Trozo> _trozos = new();
	private float _reloj, _duracion;
	private OmniLight3D _luz;
	private Node3D _onda;
	private Label3D _texto;
	private float _radio;

	private static StandardMaterial3D Liso(Color color, bool cartel = false) => new()
	{
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		AlbedoColor = color,
		CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		BillboardMode = cartel ? BaseMaterial3D.BillboardModeEnum.Enabled : BaseMaterial3D.BillboardModeEnum.Disabled,
		BillboardKeepScale = cartel,
	};

	private static ArrayMesh CrearEstrella()
	{
		var puntos = new List<Vector3>();
		Vector3 Punta(int i)
		{
			float a = i * Mathf.Pi / 5f, r = i % 2 == 0 ? 0.5f : 0.22f;
			return new Vector3(MathF.Sin(a) * r, MathF.Cos(a) * r, 0f);
		}
		for (int i = 0; i < 10; i++) puntos.AddRange(new[] { Vector3.Zero, Punta(i), Punta(i + 1) });
		var datos = new Godot.Collections.Array();
		datos.Resize((int)Mesh.ArrayType.Max);
		datos[(int)Mesh.ArrayType.Vertex] = puntos.ToArray();
		var malla = new ArrayMesh();
		malla.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, datos);
		return malla;
	}

	public static void Estallar(Node padre, Vector3 sitio, float radio, Font fuente, AudioStream sonido, float volumen)
	{
		var e = new Explosion { Name = "Explosion", _duracion = 1.4f, _radio = radio };
		padre.AddChild(e);
		e.GlobalPosition = sitio;
		var centro = Vector3.Up * 0.7f;

		e.Soltar(Bola, Fuego, centro, Vector3.Zero, 2.1f, 0.24f);
		for (int i = 0; i < 12; i++)
		{
			var hacia = Vector3.Right.Rotated(Vector3.Up, i * Mathf.Tau / 12f + GD.Randf() * 0.4f);
			e.Soltar(Bola, i % 3 == 0 ? HumoSombra : Humo, centro + hacia * 0.4f,
				hacia * (float)GD.RandRange(1.6, 3.4) + Vector3.Up * (float)GD.RandRange(0.3, 2.2),
				(float)GD.RandRange(0.7, 1.3), (float)GD.RandRange(0.7, 1.15), retraso: 0.04f);
		}
		for (int i = 0; i < 9; i++)
			e.Soltar(Estrella, Amarillo, centro, Direccion() * (float)GD.RandRange(3.5, 6.0),
				(float)GD.RandRange(0.35, 0.65), (float)GD.RandRange(0.55, 0.9), gravedad: 7f);
		for (int i = 0; i < 16; i++)
			e.Soltar(Astilla, i % 2 == 0 ? Madera : MaderaClara, centro, Direccion() * (float)GD.RandRange(3.0, 6.5),
				(float)GD.RandRange(0.7, 1.4), (float)GD.RandRange(0.9, 1.35), gravedad: 14f, rebota: true);

		e._onda = new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1f, Rings = 40, RingSegments = 4, Material = Humo },
			Position = Vector3.Up * 0.08f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		e.AddChild(e._onda);
		e._luz = new OmniLight3D { LightColor = new Color("ffb347"), OmniRange = radio * 1.8f, Position = centro };
		e.AddChild(e._luz);
		e._texto = new Label3D
		{
			Text = "¡BOOM!", Font = fuente, FontSize = 160, OutlineSize = 48, PixelSize = 0.007f,
			Modulate = new Color("ffd23f"), OutlineModulate = new Color("7a2313"),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, RenderPriority = 10,
			OutlineRenderPriority = 9, Position = Vector3.Up * 2.1f, Scale = Vector3.One * 0.01f,
		};
		e.AddChild(e._texto);

		if (sonido == null) return;
		var altavoz = new AudioStreamPlayer { Stream = sonido, VolumeDb = volumen, PitchScale = (float)GD.RandRange(0.9, 1.1) };
		e.AddChild(altavoz);
		altavoz.Play();
	}

	/// <summary>Anillo de polvo para que algo no aparezca de golpe.</summary>
	public static void Polvareda(Node padre, Vector3 sitio)
	{
		var e = new Explosion { Name = "Polvo", _duracion = 0.6f };
		padre.AddChild(e);
		e.GlobalPosition = sitio;
		for (int i = 0; i < 8; i++)
		{
			var hacia = Vector3.Right.Rotated(Vector3.Up, i * Mathf.Tau / 8f);
			e.Soltar(Bola, Humo, hacia * 0.4f + Vector3.Up * 0.15f, hacia * 1.6f + Vector3.Up * 0.4f, 0.45f, 0.5f);
		}
	}

	private static Vector3 Direccion()
	{
		float giro = GD.Randf() * Mathf.Tau, subida = (float)GD.RandRange(0.3, 1.2);
		return new Vector3(MathF.Cos(giro), subida, MathF.Sin(giro)).Normalized();
	}

	private void Soltar(Mesh malla, Material material, Vector3 sitio, Vector3 velocidad, float tamano, float vida,
		float gravedad = 0f, float retraso = 0f, bool rebota = false)
	{
		var nodo = new MeshInstance3D
		{
			Mesh = malla, MaterialOverride = material, Position = sitio, Visible = false,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		AddChild(nodo);
		_trozos.Add(new Trozo
		{
			Nodo = nodo, Velocidad = velocidad, Tamano = tamano, Vida = vida, Gravedad = gravedad,
			Retraso = retraso, Rebota = rebota,
			Giro = rebota ? new Vector3(GD.Randf(), GD.Randf(), GD.Randf()) * 14f : Vector3.Zero,
		});
	}

	// Los trozos se mueven cada fotograma: la interpolación de física no debe tocarlos.
	public override void _EnterTree() => PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_reloj += dt;
		foreach (var t in _trozos)
		{
			float edad = (_reloj - t.Retraso) / t.Vida;
			t.Nodo.Visible = edad is >= 0f and < 1f;
			if (!t.Nodo.Visible) continue;
			t.Velocidad.Y -= t.Gravedad * dt;
			if (t.Gravedad <= 0f) t.Velocidad *= MathF.Exp(-3.5f * dt); // el humo se frena
			var p = t.Nodo.Position + t.Velocidad * dt;
			if (t.Rebota && p.Y < 0.05f)
			{
				p.Y = 0.05f;
				t.Velocidad = new Vector3(t.Velocidad.X * 0.5f, -t.Velocidad.Y * 0.35f, t.Velocidad.Z * 0.5f);
				t.Giro *= 0.5f;
			}
			t.Nodo.Position = p;
			t.Nodo.Rotation += t.Giro * dt;
			// Crecen de golpe y encogen al final, sin transparencias.
			float talla = t.Tamano * Math.Min(edad * 7f, 1f) * Math.Min((1f - edad) * 2.2f, 1f);
			t.Nodo.Scale = Vector3.One * Math.Max(talla, 0.001f);
		}

		if (_luz != null) _luz.LightEnergy = 6f * Math.Max(1f - _reloj / 0.3f, 0f);
		if (_onda != null)
		{
			float avance = Math.Min(_reloj / 0.3f, 1f);
			float ancho = _radio * (1f - (1f - avance) * (1f - avance));
			_onda.Scale = new Vector3(Math.Max(ancho, 0.01f), 1f, Math.Max(ancho, 0.01f));
			_onda.Visible = _reloj < 0.35f;
		}
		if (_texto != null)
		{
			// Salta con rebote, se queda un momento y encoge.
			float entra = Math.Min(_reloj / 0.22f, 1f), sale = Math.Clamp((_reloj - 0.8f) / 0.25f, 0f, 1f);
			float rebote = 1f + 2.7f * MathF.Pow(entra - 1f, 3f) + 1.7f * MathF.Pow(entra - 1f, 2f);
			_texto.Scale = Vector3.One * Math.Max(rebote * (1f - sale), 0.01f);
			_texto.Position = Vector3.Up * (2.1f + _reloj * 0.4f);
			_texto.Visible = sale < 1f;
		}
		if (_reloj >= _duracion) QueueFree();
	}
}
