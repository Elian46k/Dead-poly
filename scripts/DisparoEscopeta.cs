using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>Daño de la escopeta: un abanico de perdigones por cada disparo del jugador.</summary>
[GlobalClass]
public partial class DisparoEscopeta : Node
{
	[Export] public int Perdigones { get; set; } = 8;
	[Export] public int DanioPorPerdigon { get; set; } = 14;
	[Export] public float Alcance { get; set; } = 9f;
	/// <summary>Ángulo total del abanico, en grados.</summary>
	[Export] public float Apertura { get; set; } = 22f;
	/// <summary>Altura sobre los pies desde la que salen los perdigones.</summary>
	[Export] public float Altura { get; set; } = 0.9f;

	private Jugador _jugador;
	private readonly Queue<Vector3> _pendientes = new();

	public override void _Ready()
	{
		_jugador = GetParent<Jugador>();
		_jugador.Disparo += (_, direccion) => _pendientes.Enqueue(direccion);
	}

	// Las consultas de física se hacen en el paso de física.
	public override void _PhysicsProcess(double delta)
	{
		while (_pendientes.Count > 0) Disparar(_pendientes.Dequeue());
	}

	private void Disparar(Vector3 direccion)
	{
		direccion.Y = 0f;
		direccion = direccion.Normalized();
		var espacio = _jugador.GetWorld3D().DirectSpaceState;
		// Salen del cuerpo, no de la boca: así también alcanzan a un zombi pegado.
		var origen = _jugador.GlobalPosition + Vector3.Up * Altura;
		var impactos = new Dictionary<Zombi, int>();
		for (int i = 0; i < Perdigones; i++)
		{
			float t = Perdigones > 1 ? i / (Perdigones - 1f) - 0.5f : 0f;
			float angulo = Mathf.DegToRad(Apertura * t + (float)GD.RandRange(-1.5, 1.5));
			var consulta = PhysicsRayQueryParameters3D.Create(origen,
				origen + direccion.Rotated(Vector3.Up, angulo) * Alcance, Zombi.CapaMundo | Zombi.CapaZombis);
			var choque = espacio.IntersectRay(consulta);
			if (choque.Count > 0 && choque["collider"].AsGodotObject() is Zombi z)
				impactos[z] = impactos.GetValueOrDefault(z) + DanioPorPerdigon;
		}
		foreach (var (zombi, danio) in impactos) zombi.RecibirDanio(danio, direccion);
	}
}
