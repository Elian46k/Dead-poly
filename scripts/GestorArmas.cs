using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>Reparte las armas por sitios libres al azar, distintos en cada partida.</summary>
[GlobalClass]
public partial class GestorArmas : Node3D
{
	[Export] public Godot.Collections.Array<Arma> Armas { get; set; } = new();
	[Export] public Jugador Jugador { get; set; }
	[Export] public IslaPaisaje Paisaje { get; set; }
	[Export] public Naturaleza Naturaleza { get; set; }

	// La isla mide más de 300 m: más lejos no daría tiempo a encontrarlas en una partida.
	[Export] public float DistanciaMinima { get; set; } = 7f;
	[Export] public float DistanciaMaxima { get; set; } = 38f;
	[Export] public float Separacion { get; set; } = 12f;

	private readonly List<Vector3> _sitios = new();

	public override void _Ready()
	{
		foreach (var arma in Armas)
		{
			if (BuscarSitio() is not { } sitio)
			{
				GD.PushWarning($"GestorArmas: no hay sitio para {arma.Nombre}.");
				continue;
			}
			_sitios.Add(sitio);
			AddChild(new ArmaSuelo { Name = arma.Nombre, Arma = arma, Position = sitio });
		}
	}

	private Vector3? BuscarSitio()
	{
		var centro = Jugador.GlobalPosition;
		for (int intento = 0; intento < 600; intento++)
		{
			// La raíz reparte por igual en toda la superficie, sin amontonar cerca del centro.
			float radio = MathF.Sqrt((float)GD.RandRange(DistanciaMinima * DistanciaMinima, DistanciaMaxima * DistanciaMaxima));
			float angulo = GD.Randf() * Mathf.Tau;
			var p = centro + new Vector3(Mathf.Cos(angulo), 0f, Mathf.Sin(angulo)) * radio;
			p.Y = Paisaje.AlturaSuelo;
			if (Paisaje.DistanciaAlBorde(p.X, p.Z) < 4f || Naturaleza.Ocupado(new Vector2(p.X, p.Z), 1.3f)) continue;
			// Si cuesta encontrar hueco se van acercando entre sí.
			float separacion = Separacion * (1f - intento / 600f);
			if (_sitios.Exists(s => s.DistanceTo(p) < separacion)) continue;
			return p;
		}
		return null;
	}
}
