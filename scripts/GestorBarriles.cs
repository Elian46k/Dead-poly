using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>
/// A partir de cierto momento de la partida reparte barriles de TNT por distintos lados, unos
/// cerca del jugador y otros más lejos, sin encimarse con armas, árboles, rocas ni otros barriles.
/// </summary>
[GlobalClass]
public partial class GestorBarriles : Node3D
{
	[Export] public PackedScene Barril { get; set; }
	[Export] public Jugador Jugador { get; set; }
	[Export] public IslaPaisaje Paisaje { get; set; }
	[Export] public Naturaleza Naturaleza { get; set; }
	[Export] public GestorZombis Zombis { get; set; }
	[Export] public Partida Partida { get; set; }

	[ExportGroup("Cantidad")]
	/// <summary>Segundos jugados a los que aparecen los primeros (30 = cronómetro en 1:30).</summary>
	[Export(PropertyHint.Range, "0,600,1")] public float SegundoInicio { get; set; } = 30f;
	[Export(PropertyHint.Range, "0,20,1")] public int AlEmpezar { get; set; } = 1;
	[Export(PropertyHint.Range, "1,120,0.5")] public float Intervalo { get; set; } = 20f;
	[Export(PropertyHint.Range, "0,30,1")] public int MaximoEnMapa { get; set; } = 5;
	/// <summary>Barriles como mucho dentro de "RadioCerca".</summary>
	[Export(PropertyHint.Range, "0,10,1")] public int MaximoCerca { get; set; } = 3;

	[ExportGroup("Distancias (metros)")]
	[Export] public float DistanciaMinima { get; set; } = 5f;
	[Export] public float RadioCerca { get; set; } = 13f;
	/// <summary>Los lejanos caen hasta aquí; uno que quede más atrás puede reemplazarse.</summary>
	[Export] public float DistanciaMaxima { get; set; } = 32f;
	[Export(PropertyHint.Range, "0,60,0.5")] public float SeparacionBarriles { get; set; } = 25f;
	[Export] public float SeparacionArmas { get; set; } = 4f;

	private readonly List<BarrilTnt> _barriles = new();
	private float _reloj;
	private bool _empezado, _tocaCerca = true;

	public override void _Process(double delta)
	{
		if (Barril == null || Jugador.EstaMuerto || Partida.Jugados < SegundoInicio) return;
		if (!_empezado)
		{
			_empezado = true;
			for (int i = 0; i < AlEmpezar; i++) Aparecer();
			_reloj = Intervalo;
			return;
		}
		if ((_reloj -= (float)delta) > 0f) return;
		// Si no hubo hueco se reintenta enseguida, sin perder el turno.
		_reloj = Aparecer() ? Intervalo : 1f;
	}

	private bool Aparecer()
	{
		_barriles.RemoveAll(b => !IsInstanceValid(b) || b.IsQueuedForDeletion());
		var centro = Jugador.GlobalPosition;
		if (_barriles.Count >= MaximoEnMapa)
		{
			// Lleno: solo se mueve uno que haya quedado muy atrás.
			var lejano = _barriles.Find(b => b.Position.DistanceTo(centro) > DistanciaMaxima && !b.Prendido);
			if (lejano == null) return true;
			_barriles.Remove(lejano);
			lejano.QueueFree();
		}

		// Alterna cerca y lejos, sin pasarse de los que caben cerca.
		bool cerca = _tocaCerca && _barriles.FindAll(b => b.Position.DistanceTo(centro) <= RadioCerca).Count < MaximoCerca;
		_tocaCerca = !_tocaCerca;
		if (BuscarSitio(cerca ? DistanciaMinima : RadioCerca, cerca ? RadioCerca : DistanciaMaxima) is not { } sitio) return false;

		var barril = Barril.Instantiate<BarrilTnt>();
		barril.Jugador = Jugador;
		barril.Zombis = Zombis;
		barril.Position = sitio;
		AddChild(barril, true);
		_barriles.Add(barril);
		return true;
	}

	private Vector3? BuscarSitio(float desde, float hasta)
	{
		var centro = Jugador.GlobalPosition;
		// De los seis lados alrededor del jugador, primero los que tienen menos barriles.
		var ocupacion = new int[6];
		foreach (var b in _barriles)
			ocupacion[Sector(b.Position - centro)]++;
		var limites = Paisaje.Limites;
		for (int intento = 0; intento < 1500; intento++)
		{
			Vector3 p;
			if (intento < 300)
			{
				float angulo = GD.Randf() * Mathf.Tau;
				float radio = MathF.Sqrt((float)GD.RandRange(desde * desde, hasta * hasta));
				var d = new Vector3(Mathf.Cos(angulo), 0f, Mathf.Sin(angulo)) * radio;
				int sector = Sector(d);
				if (intento < 150 && Array.Exists(ocupacion, n => n < ocupacion[sector])) continue;
				p = centro + d;
			}
			else
			{
				// Con tanta separación puede no caber en esa franja: vale cualquier punto de la isla.
				p = new Vector3(limites.Position.X + GD.Randf() * limites.Size.X, 0f, limites.Position.Y + GD.Randf() * limites.Size.Y);
				if (p.DistanceTo(centro with { Y = 0f }) < DistanciaMinima) continue;
			}
			p.Y = Paisaje.AlturaSuelo;
			if (Paisaje.DistanciaAlBorde(p.X, p.Z) < 3f || Naturaleza.Ocupado(new Vector2(p.X, p.Z), 1f)) continue;
			if (Cerca(ArmaSuelo.Grupo, p, SeparacionArmas) || Cerca(BarrilTnt.Grupo, p, SeparacionBarriles)) continue;
			bool zombi = false;
			foreach (var z in Zombis.Activos)
				zombi |= z.GlobalPosition.DistanceSquaredTo(p) < 2.25f;
			if (!zombi) return p;
		}
		return null;
	}

	private static int Sector(Vector3 d) => (int)Mathf.PosMod(MathF.Atan2(d.Z, d.X) / (Mathf.Tau / 6f), 6f) % 6;

	private bool Cerca(string grupo, Vector3 p, float distancia)
	{
		foreach (var nodo in GetTree().GetNodesInGroup(grupo))
			if (nodo is Node3D n && !n.IsQueuedForDeletion() && n.GlobalPosition.DistanceTo(p) < distancia) return true;
		return false;
	}
}
