using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>
/// Reparte las armas por sitios libres al azar y va soltando más, casi siempre cerca del jugador,
/// hasta un máximo en el mapa.
/// </summary>
[GlobalClass]
public partial class GestorArmas : Node3D
{
	[Export] public Godot.Collections.Array<Arma> Armas { get; set; } = new();
	[Export] public Jugador Jugador { get; set; }
	[Export] public IslaPaisaje Paisaje { get; set; }
	[Export] public Naturaleza Naturaleza { get; set; }

	[ExportGroup("Frecuencia")]
	/// <summary>Segundos entre una aparición y la siguiente.</summary>
	[Export(PropertyHint.Range, "1,60,0.5")] public float IntervaloAparicion { get; set; } = 6f;
	/// <summary>Armas por el suelo a la vez en todo el mapa.</summary>
	[Export(PropertyHint.Range, "1,30,1")] public int MaximoEnMapa { get; set; } = 9;
	/// <summary>Con estas armas ya cerca del jugador no aparecen más.</summary>
	[Export(PropertyHint.Range, "1,10,1")] public int MaximoCerca { get; set; } = 3;

	[ExportGroup("Distancias (metros)")]
	[Export] public float DistanciaMinima { get; set; } = 6f;
	/// <summary>Las apariciones durante la partida caen entre la mínima y esta.</summary>
	[Export] public float RadioCerca { get; set; } = 16f;
	/// <summary>Alcance del reparto inicial. Un arma más lejos que esto puede reemplazarse.</summary>
	[Export] public float DistanciaMaxima { get; set; } = 30f;
	[Export] public float Separacion { get; set; } = 6f;

	private readonly List<ArmaSuelo> _enSuelo = new();
	private float _reloj;

	public override void _Ready()
	{
		// De salida hay una de cada, las dos primeras a mano.
		var barajadas = new List<Arma>(Armas);
		for (int i = barajadas.Count - 1; i > 0; i--)
		{
			int j = GD.RandRange(0, i);
			(barajadas[i], barajadas[j]) = (barajadas[j], barajadas[i]);
		}
		for (int i = 0; i < barajadas.Count && _enSuelo.Count < MaximoEnMapa; i++)
			Soltar(barajadas[i], i < 2 ? RadioCerca : DistanciaMaxima);
		_reloj = IntervaloAparicion;
	}

	public override void _Process(double delta)
	{
		if (Jugador.EstaMuerto || Armas.Count == 0 || (_reloj -= (float)delta) > 0f) return;
		_reloj = IntervaloAparicion;
		_enSuelo.RemoveAll(a => !IsInstanceValid(a) || a.IsQueuedForDeletion());

		var centro = Jugador.GlobalPosition;
		if (_enSuelo.FindAll(a => a.Position.DistanceTo(centro) <= RadioCerca).Count >= MaximoCerca) return;
		// Mapa lleno: se retira la más lejana, si ya se quedó atrás.
		if (_enSuelo.Count >= MaximoEnMapa)
		{
			var lejana = _enSuelo[0];
			foreach (var a in _enSuelo)
				if (a.Position.DistanceSquaredTo(centro) > lejana.Position.DistanceSquaredTo(centro)) lejana = a;
			if (lejana.Position.DistanceTo(centro) <= DistanciaMaxima) return;
			_enSuelo.Remove(lejana);
			lejana.QueueFree();
		}
		Soltar(LaMasEscasa(), RadioCerca);
	}

	/// <summary>Al azar entre las que menos ejemplares tienen por el suelo.</summary>
	private Arma LaMasEscasa()
	{
		var candidatas = new List<Arma>();
		int menos = int.MaxValue;
		foreach (var arma in Armas)
		{
			int n = _enSuelo.FindAll(a => a.Arma == arma).Count;
			if (n < menos) { menos = n; candidatas.Clear(); }
			if (n == menos) candidatas.Add(arma);
		}
		return candidatas[GD.RandRange(0, candidatas.Count - 1)];
	}

	private void Soltar(Arma arma, float radioMaximo)
	{
		if (BuscarSitio(radioMaximo) is not { } sitio)
		{
			GD.PushWarning($"GestorArmas: no hay sitio para {arma.Nombre}.");
			return;
		}
		var suelo = new ArmaSuelo { Name = arma.Nombre, Arma = arma, Position = sitio };
		AddChild(suelo, true);
		_enSuelo.Add(suelo);
	}

	private Vector3? BuscarSitio(float radioMaximo)
	{
		var centro = Jugador.GlobalPosition;
		for (int intento = 0; intento < 600; intento++)
		{
			// La raíz reparte por igual en toda la superficie, sin amontonar cerca del centro.
			float radio = MathF.Sqrt((float)GD.RandRange(DistanciaMinima * DistanciaMinima, radioMaximo * radioMaximo));
			float angulo = GD.Randf() * Mathf.Tau;
			var p = centro + new Vector3(Mathf.Cos(angulo), 0f, Mathf.Sin(angulo)) * radio;
			p.Y = Paisaje.AlturaSuelo;
			if (Paisaje.DistanciaAlBorde(p.X, p.Z) < 4f || Naturaleza.Ocupado(new Vector2(p.X, p.Z), 1.3f)) continue;
			// Si cuesta encontrar hueco se van acercando entre sí.
			float separacion = Separacion * (1f - intento / 600f);
			if (_enSuelo.Exists(a => IsInstanceValid(a) && a.Position.DistanceTo(p) < separacion)) continue;
			return p;
		}
		return null;
	}
}
