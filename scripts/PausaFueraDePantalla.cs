using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>
/// Hijo de un zombi o decorado: mientras no se ve en pantalla pausa sus animaciones y partículas,
/// y los nodos de "SoloVisible". El padre (movimiento, IA, física) sigue funcionando.
/// </summary>
[GlobalClass]
public partial class PausaFueraDePantalla : VisibleOnScreenNotifier3D
{
	/// <summary>Nodos con lógica puramente visual que también deben pararse.</summary>
	[Export] public Godot.Collections.Array<Node> SoloVisible { get; set; } = new();

	public bool EnPantalla { get; private set; }

	private readonly List<AnimationMixer> _animaciones = new();
	private readonly List<GpuParticles3D> _particulas = new();

	public override void _Ready()
	{
		Buscar(GetParent());
		ScreenEntered += () => Aplicar(true);
		ScreenExited += () => Aplicar(false);
		// Empieza pausado; el motor avisa en el primer fotograma si está a la vista.
		Callable.From(() => Aplicar(IsOnScreen())).CallDeferred();
	}

	private void Buscar(Node nodo)
	{
		if (nodo is AnimationMixer a && a.Active) _animaciones.Add(a);
		if (nodo is GpuParticles3D p) _particulas.Add(p);
		foreach (var hijo in nodo.GetChildren()) Buscar(hijo);
	}

	private void Aplicar(bool visible)
	{
		EnPantalla = visible;
		foreach (var a in _animaciones) a.Active = visible;
		foreach (var p in _particulas) p.SpeedScale = visible ? 1f : 0f;
		foreach (var n in SoloVisible) n.ProcessMode = visible ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
	}
}
