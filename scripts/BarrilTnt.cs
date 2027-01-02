using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>
/// Barril de TNT: estorba el paso, y al recibir un disparo se infla, parpadea y estalla. Daña y
/// empuja a los zombis, hiere un poco al jugador si está pegado y prende a los barriles cercanos.
/// </summary>
[GlobalClass]
public partial class BarrilTnt : StaticBody3D
{
	public const string Grupo = "barriles_tnt";

	[ExportGroup("Explosión")]
	[Export(PropertyHint.Range, "1,12,0.1")] public float Radio { get; set; } = 4f;
	/// <summary>Daño en el centro; a partir de medio radio baja hasta la mitad en el borde.</summary>
	[Export] public int DanioZombi { get; set; } = 250;
	[Export(PropertyHint.Range, "0,10,0.1")] public float Empuje { get; set; } = 3.5f;
	[Export] public int DanioJugador { get; set; } = 15;
	/// <summary>El jugador solo se hiere si está más cerca que esto.</summary>
	[Export(PropertyHint.Range, "0,8,0.1")] public float RadioJugador { get; set; } = 2.5f;

	[ExportGroup("Tiempos")]
	/// <summary>Lo que tarda en estallar desde que se prende (se infla y parpadea).</summary>
	[Export(PropertyHint.Range, "0.1,2,0.05")] public float Aviso { get; set; } = 0.4f;
	/// <summary>Espera antes de prenderse cuando lo alcanza otra explosión.</summary>
	[Export(PropertyHint.Range, "0,2,0.05")] public float RetardoCadena { get; set; } = 0.15f;

	[ExportGroup("Efectos")]
	[Export] public AudioStream Sonido { get; set; }
	[Export] public Font Fuente { get; set; }
	/// <summary>Metros que tiembla la cámara.</summary>
	[Export(PropertyHint.Range, "0,1,0.01")] public float Sacudida { get; set; } = 0.18f;

	public Jugador Jugador { get; set; }
	public GestorZombis Zombis { get; set; }
	public bool Prendido { get; private set; }

	private static readonly StandardMaterial3D DestelloBlanco = Destello(new Color(1f, 1f, 1f, 0.5f)),
		DestelloRojo = Destello(new Color(1f, 0.15f, 0.05f, 0.55f));

	private Node3D _cuerpo;
	private readonly List<GeometryInstance3D> _mallas = new();
	private float _espera, _inflado, _brote;

	private static StandardMaterial3D Destello(Color color) => new()
	{
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		AlbedoColor = color,
	};

	public override void _Ready()
	{
		AddToGroup(Grupo);
		_cuerpo = GetNode<Node3D>("Cuerpo");
		_cuerpo.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		foreach (var nodo in _cuerpo.FindChildren("*", "MeshInstance3D", true, false))
			_mallas.Add((GeometryInstance3D)nodo);
		_cuerpo.Scale = Vector3.One * 0.01f; // brota al aparecer
		Explosion.Polvareda(GetParent(), GlobalPosition);
	}

	/// <summary>Lo prende; "retraso" es lo que tarda en empezar a inflarse.</summary>
	public void Detonar(float retraso = 0f)
	{
		if (Prendido) return;
		Prendido = true;
		_espera = retraso;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		if (_brote < 1f)
		{
			_brote = Math.Min(_brote + dt / 0.4f, 1f);
			float t = _brote - 1f;
			_cuerpo.Scale = Vector3.One * Math.Max(1f + 2.7f * t * t * t + 1.7f * t * t, 0.01f);
		}
		if (!Prendido || (_espera -= dt) > 0f) return;

		_inflado = Math.Min(_inflado + dt / Aviso, 1f);
		// Se hincha a lo ancho más que a lo alto, con un temblor.
		float hincha = _inflado * _inflado, temblor = MathF.Sin(_inflado * 45f) * 0.04f * _inflado;
		_cuerpo.Scale = new Vector3(1f + 0.35f * hincha + temblor, 1f + 0.15f * hincha - temblor, 1f + 0.35f * hincha + temblor);
		var destello = (int)(_inflado * 7f) % 2 == 0 ? DestelloBlanco : DestelloRojo;
		foreach (var malla in _mallas) malla.MaterialOverlay = destello;
		if (_inflado >= 1f) Estallar();
	}

	private void Estallar()
	{
		SetProcess(false);
		RemoveFromGroup(Grupo);
		CollisionLayer = 0;
		var centro = GlobalPosition;
		float lejos = Jugador != null ? Plana(Jugador.GlobalPosition - centro).Length() : 0f;

		Explosion.Estallar(GetParent(), centro, Radio, Fuente, Sonido, -Math.Clamp(lejos - 6f, 0f, 30f) * 0.7f);
		(GetViewport().GetCamera3D() as CamaraIso)?.Sacudir(Sacudida * Math.Clamp(1.4f - lejos / 20f, 0f, 1f), 0.35f);

		if (Zombis != null)
			foreach (var zombi in Zombis.Activos)
			{
				var d = Plana(zombi.GlobalPosition - centro);
				float distancia = d.Length();
				if (!zombi.Vivo || distancia > Radio) continue;
				float fuerza = 1f - 0.5f * Math.Clamp(distancia / Radio * 2f - 1f, 0f, 1f);
				var hacia = distancia > 0.05f ? d / distancia : Vector3.Forward;
				zombi.Explotar(Mathf.RoundToInt(DanioZombi * fuerza), hacia * (Empuje * fuerza));
			}
		if (Jugador != null && lejos <= RadioJugador) Jugador.RecibirDanio(DanioJugador);

		foreach (var nodo in GetTree().GetNodesInGroup(Grupo))
			if (nodo is BarrilTnt otro && Plana(otro.GlobalPosition - centro).Length() <= Radio)
				otro.Detonar(RetardoCadena);
		QueueFree();
	}

	private static Vector3 Plana(Vector3 v) => v with { Y = 0f };
}
