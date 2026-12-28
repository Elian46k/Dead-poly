using System;
using Godot;

namespace DeadPoly;

/// <summary>Cámara ortogonal inclinada que sigue a un objetivo; zoom con la rueda.</summary>
[GlobalClass]
public partial class CamaraIso : Camera3D
{
	[Export] public Node3D Objetivo { get; set; }
	[Export] public IslaPaisaje Paisaje { get; set; }

	[ExportGroup("Vista")]
	/// <summary>Grados mirando hacia abajo (35.26 = isométrica clásica).</summary>
	[Export(PropertyHint.Range, "20,80,0.5")] public float Inclinacion { get; set; } = 35.26f;
	[Export(PropertyHint.Range, "0,360,1")] public float Giro { get; set; } = 45f;
	[Export(PropertyHint.Range, "10,200,1")] public float Distancia { get; set; } = 50f;
	[Export(PropertyHint.Range, "1,30,0.5")] public float Suavizado { get; set; } = 8f;

	[ExportGroup("Zoom (metros de alto visibles)")]
	[Export] public float Alto { get; set; } = 15f;
	[Export] public float AltoMinimo { get; set; } = 7f;
	[Export] public float AltoMaximo { get; set; } = 30f;
	/// <summary>Factor por cada paso de rueda.</summary>
	[Export(PropertyHint.Range, "1.02,1.5,0.01")] public float PasoZoom { get; set; } = 1.12f;

	private Vector3 _foco;

	public override void _Ready()
	{
		Projection = ProjectionType.Orthogonal;
		KeepAspect = KeepAspectEnum.Height;
		Near = 0.5f;
		Far = Distancia * 4f;
		Size = Alto;
		if (Objetivo != null) _foco = Objetivo.GlobalPosition;
		Colocar();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventMouseButton { Pressed: true } boton) return;
		if (boton.ButtonIndex == MouseButton.WheelUp) Alto /= PasoZoom;
		else if (boton.ButtonIndex == MouseButton.WheelDown) Alto *= PasoZoom;
		else return;
		Alto = Mathf.Clamp(Alto, AltoMinimo, AltoMaximo);
	}

	public override void _Process(double delta)
	{
		float t = 1f - MathF.Exp(-Suavizado * (float)delta);
		if (Objetivo != null) _foco = _foco.Lerp(Objetivo.GetGlobalTransformInterpolated().Origin, t);
		Size = Mathf.Lerp(Size, Alto, t);
		Colocar();
	}

	private void Colocar()
	{
		var rotacion = new Vector3(Mathf.DegToRad(-Inclinacion), Mathf.DegToRad(Giro), 0f);
		var base_ = Basis.FromEuler(rotacion);
		GlobalTransform = new Transform3D(base_, _foco + base_.Z * Distancia);

		if (Paisaje == null) return;
		// Radio en el suelo que cubre toda la pantalla (la inclinación alarga el fondo).
		var vista = GetViewport().GetVisibleRect().Size;
		float medioAncho = Size * 0.5f * vista.X / vista.Y;
		float medioFondo = Size * 0.5f / MathF.Sin(Mathf.DegToRad(Inclinacion));
		Paisaje.ActualizarVisibilidad(_foco, MathF.Sqrt(medioAncho * medioAncho + medioFondo * medioFondo));
	}
}
