using System;
using Godot;

namespace DeadPoly;

/// <summary>Cámara ortogonal inclinada que sigue a un objetivo; zoom con la rueda.</summary>
[GlobalClass]
public partial class CamaraIso : Camera3D
{
	[Export] public Node3D Objetivo { get; set; }
	[Export] public IslaPaisaje Paisaje { get; set; }

	/// <summary>Sol cuyas sombras se limitan a lo que abarca la cámara.</summary>
	[Export] public DirectionalLight3D Sol { get; set; }

	[ExportGroup("Vista")]
	/// <summary>Grados mirando hacia abajo (35.26 = isométrica clásica).</summary>
	[Export(PropertyHint.Range, "20,80,0.5")] public float Inclinacion { get; set; } = 35.26f;
	[Export(PropertyHint.Range, "0,360,1")] public float Giro { get; set; } = 45f;
	/// <summary>
	/// Metros de la cámara sobre el jugador. Al ser ortogonal no cambia el encuadre; debe bastar
	/// para que las copas de los árboles más altos no queden cortadas por el plano cercano.
	/// </summary>
	[Export(PropertyHint.Range, "4,60,0.5")] public float Altura { get; set; } = 16f;
	/// <summary>Altura del punto del jugador que queda en el centro.</summary>
	[Export] public float AlturaFoco { get; set; } = 0.9f;
	[Export(PropertyHint.Range, "1,30,0.5")] public float Suavizado { get; set; } = 8f;

	/// <summary>Metros extra del plano lejano: cubre el suelo y el agua bajo el punto mirado.</summary>
	[Export] public float MargenLejano { get; set; } = 5f;

	[ExportGroup("Zoom (metros de alto visibles)")]
	[Export] public float Alto { get; set; } = 11f;
	[Export] public float AltoMinimo { get; set; } = 7f;
	[Export] public float AltoMaximo { get; set; } = 16f;
	/// <summary>Factor por cada paso de rueda.</summary>
	[Export(PropertyHint.Range, "1.02,1.5,0.01")] public float PasoZoom { get; set; } = 1.12f;

	private Vector3 _foco;
	private float _temblor, _duracionTemblor, _fuerzaTemblor;

	/// <summary>Sacudida breve que se va apagando.</summary>
	public void Sacudir(float fuerza, float duracion)
	{
		if (fuerza <= 0f || (_temblor > 0f && fuerza < _fuerzaTemblor * _temblor / _duracionTemblor)) return;
		_fuerzaTemblor = fuerza;
		_temblor = _duracionTemblor = duracion;
	}
	private float Distancia => (Altura - AlturaFoco) / MathF.Sin(Mathf.DegToRad(Inclinacion));

	public override void _Ready()
	{
		Projection = ProjectionType.Orthogonal;
		KeepAspect = KeepAspectEnum.Height;
		Near = 0.05f;
		// La cámara se coloca cada fotograma: interpolarla además la haría temblar.
		PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		Size = Alto;
		if (Objetivo != null) _foco = Objetivo.GlobalPosition + Vector3.Up * AlturaFoco;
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
		if (Objetivo != null) _foco = _foco.Lerp(Objetivo.GetGlobalTransformInterpolated().Origin + Vector3.Up * AlturaFoco, t);
		// Límite para que el borde inferior de la pantalla no quede bajo el suelo.
		float tope = 2f * (Altura - 0.3f) / MathF.Cos(Mathf.DegToRad(Inclinacion));
		Size = Mathf.Lerp(Size, MathF.Min(Alto, tope), t);
		Colocar();

		// Se desplaza solo el encuadre, así no altera el seguimiento.
		_temblor = Math.Max(_temblor - (float)delta, 0f);
		float ahora = _temblor > 0f ? _fuerzaTemblor * _temblor / _duracionTemblor : 0f;
		HOffset = (float)GD.RandRange(-ahora, ahora);
		VOffset = (float)GD.RandRange(-ahora, ahora);
	}

	private void Colocar()
	{
		var rotacion = new Vector3(Mathf.DegToRad(-Inclinacion), Mathf.DegToRad(Giro), 0f);
		var base_ = Basis.FromEuler(rotacion);
		GlobalTransform = new Transform3D(base_, _foco + base_.Z * Distancia);

		// Plano lejano justo detrás de lo que asoma por arriba de la pantalla.
		float inclinacion = Mathf.DegToRad(Inclinacion);
		float lejos = Distancia + Size * 0.5f / MathF.Tan(inclinacion) + MargenLejano;
		if (MathF.Abs(lejos - Far) > 0.25f)
		{
			Far = lejos;
			if (Sol != null) Sol.DirectionalShadowMaxDistance = lejos;
		}

		if (Paisaje == null) return;
		// Radio en el suelo que cubre toda la pantalla (la inclinación alarga el fondo).
		var vista = GetViewport().GetVisibleRect().Size;
		float medioAncho = Size * 0.5f * vista.X / vista.Y;
		float medioFondo = Size * 0.5f / MathF.Sin(Mathf.DegToRad(Inclinacion));
		Paisaje.ActualizarVisibilidad(_foco, MathF.Sqrt(medioAncho * medioAncho + medioFondo * medioFondo));
	}
}
