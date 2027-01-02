using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>Aplica el daño del arma que lleva el jugador: un abanico de rayos por cada disparo.</summary>
[GlobalClass]
public partial class DisparoArma : Node
{
	/// <summary>Altura sobre los pies desde la que salen los perdigones.</summary>
	[Export] public float Altura { get; set; } = 0.9f;

	private Jugador _jugador;
	private readonly Queue<(Arma Arma, Vector3 Direccion)> _pendientes = new();

	public override void _Ready()
	{
		_jugador = GetParent<Jugador>();
		_jugador.Disparo += (_, direccion) => _pendientes.Enqueue((_jugador.ArmaActual, direccion));
	}

	// Las consultas de física se hacen en el paso de física.
	public override void _PhysicsProcess(double delta)
	{
		while (_pendientes.Count > 0)
		{
			var (arma, direccion) = _pendientes.Dequeue();
			Disparar(arma, direccion);
		}
	}

	private void Disparar(Arma arma, Vector3 direccion)
	{
		direccion.Y = 0f;
		direccion = direccion.Normalized();
		var espacio = _jugador.GetWorld3D().DirectSpaceState;
		// Salen del cuerpo, no de la boca: así también alcanzan a un zombi pegado.
		var origen = _jugador.GlobalPosition + Vector3.Up * Altura;
		var impactos = new Dictionary<Zombi, int>();
		for (int i = 0; i < arma.Perdigones; i++)
		{
			float t = arma.Perdigones > 1 ? i / (arma.Perdigones - 1f) - 0.5f : 0f;
			float angulo = Mathf.DegToRad(arma.Apertura * t + (float)GD.RandRange(-arma.Imprecision, arma.Imprecision));
			var consulta = PhysicsRayQueryParameters3D.Create(origen,
				origen + direccion.Rotated(Vector3.Up, angulo) * arma.Alcance, Zombi.CapaMundo | Zombi.CapaZombis);
			var choque = espacio.IntersectRay(consulta);
			if (choque.Count == 0) continue;
			var alcanzado = choque["collider"].AsGodotObject();
			if (alcanzado is Zombi z)
				impactos[z] = arma.DanioUnicoPorDisparo ? arma.Danio : impactos.GetValueOrDefault(z) + arma.Danio;
			else if (alcanzado is BarrilTnt barril)
				barril.Detonar();
		}
		foreach (var (zombi, danio) in impactos) zombi.RecibirDanio(danio, direccion * arma.Empuje);
	}
}
