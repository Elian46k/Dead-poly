using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>
/// Reparte las armas por sitios libres, bien separadas y alternando los tipos, y va soltando más
/// hasta un máximo. Siempre deja alguna al alcance del jugador.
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
	/// <summary>Segundos sin ninguna al alcance antes de poner una.</summary>
	[Export(PropertyHint.Range, "0,10,0.5")] public float EsperaSinArmas { get; set; } = 0f;

	[ExportGroup("Distancias (metros)")]
	[Export] public float DistanciaMinima { get; set; } = 6f;
	/// <summary>El "alcance": las apariciones durante la partida caen entre la mínima y esta.</summary>
	[Export] public float RadioCerca { get; set; } = 16f;
	/// <summary>Alcance del reparto inicial. Un arma más lejos que esto puede reemplazarse.</summary>
	[Export] public float DistanciaMaxima { get; set; } = 38f;
	/// <summary>Nunca hay dos armas a menos de esto.</summary>
	[Export(PropertyHint.Range, "0,40,0.5")] public float SeparacionMinima { get; set; } = 15f;
	/// <summary>Nunca hay dos del mismo tipo a menos de esto.</summary>
	[Export(PropertyHint.Range, "0,80,0.5")] public float SeparacionMismoTipo { get; set; } = 30f;
	[Export] public float SeparacionBarriles { get; set; } = 3f;

	private readonly List<ArmaSuelo> _enSuelo = new();
	private readonly List<Arma> _turnos = new(); // la primera es la que lleva más sin salir
	private float _reloj, _sinArmas;

	public override void _Ready()
	{
		_turnos.AddRange(Armas);
		for (int i = _turnos.Count - 1; i > 0; i--)
		{
			int j = GD.RandRange(0, i);
			(_turnos[i], _turnos[j]) = (_turnos[j], _turnos[i]);
		}
		// De salida, una a mano y las demás repartidas.
		for (int i = 0; i < Armas.Count && _enSuelo.Count < MaximoEnMapa; i++)
			if (BuscarSitio(i == 0 ? RadioCerca : DistanciaMaxima, true) is { } sitio) Soltar(sitio);
		_reloj = IntervaloAparicion;
	}

	public override void _Process(double delta)
	{
		if (Jugador.EstaMuerto || Armas.Count == 0) return;
		_enSuelo.RemoveAll(a => !IsInstanceValid(a) || a.IsQueuedForDeletion());
		var centro = Jugador.GlobalPosition;
		int cerca = _enSuelo.FindAll(a => a.Position.DistanceTo(centro) <= RadioCerca).Count;

		_sinArmas = cerca == 0 ? _sinArmas + (float)delta : 0f;
		if (cerca == 0 && _sinArmas >= EsperaSinArmas)
		{
			_sinArmas = 0f;
			PonerAlAlcance();
			_reloj = IntervaloAparicion; // cuenta como la aparición de este turno
		}

		if ((_reloj -= (float)delta) > 0f) return;
		_reloj = IntervaloAparicion;
		if (cerca >= MaximoCerca) return;
		if (BuscarSitio(RadioCerca, true) is not { } sitio)
		{
			_reloj = 1f; // sin hueco a la distancia exigida: se reintenta pronto
			return;
		}
		if (_enSuelo.Count >= MaximoEnMapa && !RetirarLejana(DistanciaMaxima)) return;
		Soltar(sitio);
	}

	/// <summary>Si no cabe respetando las distancias, retira las lejanas que estorben.</summary>
	private void PonerAlAlcance()
	{
		var sitio = BuscarSitio(RadioCerca, true) ?? BuscarSitio(RadioCerca, false);
		if (sitio is not { } p) return;
		for (int i = _enSuelo.Count - 1; i >= 0; i--)
			if (_enSuelo[i].Position.DistanceTo(p) < SeparacionMinima) Retirar(_enSuelo[i]);
		if (_enSuelo.Count >= MaximoEnMapa) RetirarLejana(RadioCerca);
		Soltar(p);
	}

	private bool RetirarLejana(float minima)
	{
		var centro = Jugador.GlobalPosition;
		ArmaSuelo lejana = null;
		foreach (var a in _enSuelo)
			if (a.Position.DistanceTo(centro) > minima &&
				(lejana == null || a.Position.DistanceSquaredTo(centro) > lejana.Position.DistanceSquaredTo(centro)))
				lejana = a;
		if (lejana != null) Retirar(lejana);
		return lejana != null;
	}

	private void Retirar(ArmaSuelo arma)
	{
		_enSuelo.Remove(arma);
		arma.RemoveFromGroup(ArmaSuelo.Grupo);
		arma.QueueFree();
	}

	/// <summary>La que lleva más tiempo sin salir de las que no tienen otra igual cerca.</summary>
	private Arma Elegir(Vector3 sitio)
	{
		var mejor = _turnos[0];
		float mejorDistancia = -1f;
		foreach (var arma in _turnos)
		{
			float distancia = float.MaxValue;
			foreach (var a in _enSuelo)
				if (a.Arma == arma) distancia = Math.Min(distancia, a.Position.DistanceTo(sitio));
			if (distancia >= SeparacionMismoTipo) return arma;
			if (distancia > mejorDistancia) (mejor, mejorDistancia) = (arma, distancia);
		}
		return mejor;
	}

	private void Soltar(Vector3 sitio)
	{
		var arma = Elegir(sitio);
		_turnos.Remove(arma);
		_turnos.Add(arma);
		var suelo = new ArmaSuelo { Name = arma.Nombre, Arma = arma, Position = sitio };
		AddChild(suelo, true);
		_enSuelo.Add(suelo);
	}

	private Vector3? BuscarSitio(float radioMaximo, bool separadas)
	{
		var centro = Jugador.GlobalPosition;
		for (int intento = 0; intento < 400; intento++)
		{
			// La raíz reparte por igual en toda la superficie, sin amontonar cerca del centro.
			float radio = MathF.Sqrt((float)GD.RandRange(DistanciaMinima * DistanciaMinima, radioMaximo * radioMaximo));
			float angulo = GD.Randf() * Mathf.Tau;
			var p = centro + new Vector3(Mathf.Cos(angulo), 0f, Mathf.Sin(angulo)) * radio;
			p.Y = Paisaje.AlturaSuelo;
			if (Paisaje.DistanciaAlBorde(p.X, p.Z) < 4f || Naturaleza.Ocupado(new Vector2(p.X, p.Z), 1.3f)) continue;
			if (separadas && _enSuelo.Exists(a => a.Position.DistanceTo(p) < SeparacionMinima)) continue;
			bool barril = false;
			foreach (var nodo in GetTree().GetNodesInGroup(BarrilTnt.Grupo))
				barril |= ((Node3D)nodo).GlobalPosition.DistanceTo(p) < SeparacionBarriles;
			if (!barril) return p;
		}
		return null;
	}
}
