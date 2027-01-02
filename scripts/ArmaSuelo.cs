using System;
using Godot;

namespace DeadPoly;

/// <summary>Arma por recoger: gira y flota sobre un resplandor; se coge al pasar por encima.</summary>
[GlobalClass]
public partial class ArmaSuelo : Area3D
{
	[Export] public Arma Arma { get; set; }
	/// <summary>Largo en metros con el que se muestra; exagerado para que se distinga desde la cámara.</summary>
	[Export] public float LargoMinimo { get; set; } = 0.8f;
	[Export] public float LargoMaximo { get; set; } = 1.35f;
	[Export] public float Altura { get; set; } = 0.95f;
	[Export] public float Vaiven { get; set; } = 0.12f;
	/// <summary>Vueltas por segundo.</summary>
	[Export] public float Giro { get; set; } = 0.3f;
	[Export] public float RadioRecogida { get; set; } = 0.9f;

	private const float MetrosPorUnidad = 0.5481f; // escala del soldado

	public const string Grupo = "armas_suelo";

	private Node3D _soporte;
	private float _reloj;

	public override void _Ready()
	{
		AddToGroup(Grupo);
		CollisionLayer = 0;
		CollisionMask = Zombi.CapaJugador;
		AddChild(new CollisionShape3D
		{
			Shape = new CylinderShape3D { Radius = RadioRecogida, Height = 2f },
			Position = Vector3.Up,
		});
		BodyEntered += AlEntrar;

		_reloj = GD.Randf() * 10f;
		_soporte = new Node3D { Name = "Soporte", PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
		AddChild(_soporte);
		var modelo = Arma.Modelo.Instantiate<Node3D>();
		_soporte.AddChild(modelo);
		// Se centra para que gire sobre sí misma y no sobre la empuñadura.
		var caja = Medir(modelo, Transform3D.Identity) ?? new Aabb(Vector3.Zero, Vector3.One);
		float largo = Math.Clamp(caja.Size.Z * MetrosPorUnidad * 1.4f, LargoMinimo, LargoMaximo);
		float escala = largo / caja.Size.Z;
		modelo.Transform = new Transform3D(Basis.FromScale(Vector3.One * escala), -caja.GetCenter() * escala);

		CrearResplandor();
		Mover();
	}

	private static Aabb? Medir(Node nodo, Transform3D padre)
	{
		Aabb? total = null;
		if (nodo is Node3D n) padre *= n.Transform;
		if (nodo is MeshInstance3D m) total = padre * m.GetAabb();
		foreach (var hijo in nodo.GetChildren())
			if (Medir(hijo, padre) is { } otra) total = total?.Merge(otra) ?? otra;
		return total;
	}

	private void CrearResplandor()
	{
		var shader = GD.Load<Shader>("res://shaders/resplandor.gdshader");
		MeshInstance3D Pieza(Mesh malla, bool haz, float altura)
		{
			var material = new ShaderMaterial { Shader = shader };
			material.SetShaderParameter("color", Arma.ColorBrillo);
			material.SetShaderParameter("haz", haz);
			return new MeshInstance3D
			{
				Mesh = malla, MaterialOverride = material, Position = Vector3.Up * altura,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
		}
		AddChild(Pieza(new PlaneMesh { Size = Vector2.One * 2.6f }, false, 0.04f));
		AddChild(Pieza(new CylinderMesh
		{
			TopRadius = 0.75f, BottomRadius = 0.62f, Height = 1.3f, RadialSegments = 24, Rings = 0,
			CapTop = false, CapBottom = false,
		}, true, 0.69f));
		AddChild(new OmniLight3D
		{
			LightColor = Arma.ColorBrillo, LightEnergy = 1.6f, OmniRange = 2.6f, Position = Vector3.Up * 0.35f,
		});
	}

	public override void _Process(double delta)
	{
		_reloj += (float)delta;
		Mover();
	}

	private void Mover()
	{
		_soporte.Position = Vector3.Up * (Altura + MathF.Sin(_reloj * 2.2f) * Vaiven);
		_soporte.Rotation = new Vector3(0f, _reloj * Giro * Mathf.Tau, 0f);
	}

	private void AlEntrar(Node3D cuerpo)
	{
		if (cuerpo is not Jugador { EstaMuerto: false } jugador) return;
		jugador.Recoger(Arma);
		QueueFree();
	}
}
