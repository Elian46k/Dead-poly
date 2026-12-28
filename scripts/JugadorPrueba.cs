using Godot;

namespace DeadPoly;

/// <summary>Cápsula de prueba de 1.80 m: WASD relativo a la cámara, Shift para correr.</summary>
[GlobalClass]
public partial class JugadorPrueba : CharacterBody3D
{
	[Export] public float Velocidad { get; set; } = 5f;
	[Export] public float VelocidadCorrer { get; set; } = 12f;

	public override void _PhysicsProcess(double delta)
	{
		var entrada = Vector2.Zero;
		if (Input.IsPhysicalKeyPressed(Key.A)) entrada.X -= 1;
		if (Input.IsPhysicalKeyPressed(Key.D)) entrada.X += 1;
		if (Input.IsPhysicalKeyPressed(Key.W)) entrada.Y -= 1;
		if (Input.IsPhysicalKeyPressed(Key.S)) entrada.Y += 1;
		entrada = entrada.Normalized();

		float giro = GetViewport().GetCamera3D()?.GlobalRotation.Y ?? 0f;
		var direccion = new Vector3(entrada.X, 0f, entrada.Y).Rotated(Vector3.Up, giro);
		float rapidez = Input.IsPhysicalKeyPressed(Key.Shift) ? VelocidadCorrer : Velocidad;

		var v = direccion * rapidez;
		v.Y = IsOnFloor() ? 0f : Velocity.Y + GetGravity().Y * (float)delta;
		Velocity = v;
		MoveAndSlide();
	}
}
