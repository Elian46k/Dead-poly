using Godot;

namespace DeadPoly;

/// <summary>
/// Base para los zombis: caminan hacia el objetivo aunque estén fuera de pantalla.
/// Añadirle un hijo PausaFueraDePantalla para no animar lo que no se ve.
/// </summary>
[GlobalClass]
public partial class Zombi : CharacterBody3D
{
	[Export] public Node3D Objetivo { get; set; }
	[Export] public float Velocidad { get; set; } = 1.5f;
	[Export] public float DistanciaParada { get; set; } = 1f;

	public override void _PhysicsProcess(double delta)
	{
		var hacia = Vector3.Zero;
		if (Objetivo != null)
		{
			hacia = Objetivo.GlobalPosition - GlobalPosition;
			hacia.Y = 0f;
		}
		var v = hacia.Length() > DistanciaParada ? hacia.Normalized() * Velocidad : Vector3.Zero;
		v.Y = IsOnFloor() ? 0f : Velocity.Y + GetGravity().Y * (float)delta;
		Velocity = v;
		if (hacia.LengthSquared() > 0.01f)
			Rotation = new Vector3(0f, Mathf.Atan2(hacia.X, hacia.Z), 0f);
		MoveAndSlide();
	}
}
