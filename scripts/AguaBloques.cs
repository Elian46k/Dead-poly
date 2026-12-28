using System;
using Godot;

namespace DeadPoly;

/// <summary>
/// Al arrancar el juego trocea el plano de agua en bloques, para que solo se dibujen los que
/// entran en pantalla, y descarta los que quedan enteros bajo la isla.
/// En el editor el nodo sigue siendo el plano original.
/// </summary>
[GlobalClass]
public partial class AguaBloques : MeshInstance3D
{
	[Export] public IslaPaisaje Paisaje { get; set; }
	[Export(PropertyHint.Range, "10,130,1")] public float TamanoBloque { get; set; } = 26f;

	public int Bloques { get; private set; }

	// Diferido: el mapa de distancias de la isla se genera en el _Ready de Paisaje.
	public override void _Ready() => Callable.From(Trocear).CallDeferred();

	private void Trocear()
	{
		if (Mesh is not PlaneMesh plano) return;
		int lado = Mathf.Max(1, Mathf.CeilToInt(plano.Size.X / TamanoBloque));
		var tamano = plano.Size / lado;
		// Misma densidad de triángulos que el plano original.
		float paso = plano.Size.X / (plano.SubdivideWidth + 1);
		int cortes = Mathf.Max(0, Mathf.RoundToInt(tamano.X / paso) - 1);
		var bloque = new PlaneMesh
		{
			Size = tamano, SubdivideWidth = cortes, SubdivideDepth = cortes, Material = plano.Material,
		};
		float radio = tamano.Length() * 0.5f;

		for (int j = 0; j < lado; j++)
		for (int i = 0; i < lado; i++)
		{
			var centro = new Vector3((i + 0.5f) * tamano.X - plano.Size.X * 0.5f, 0f,
				(j + 0.5f) * tamano.Y - plano.Size.Y * 0.5f);
			var mundo = ToGlobal(centro);
			// Todo el bloque queda bajo tierra, que es opaca y más alta que las olas.
			if (Paisaje != null && Paisaje.DistanciaAlBorde(mundo.X, mundo.Z) > radio + 1f) continue;

			AddChild(new MeshInstance3D
			{
				Name = $"Agua_{i}_{j}",
				Mesh = bloque,
				Position = centro,
				CastShadow = ShadowCastingSetting.Off,
				// Las olas mueven los vértices en el shader: la caja debe incluirlas.
				CustomAabb = new Aabb(new Vector3(-tamano.X, -0.5f, -tamano.Y) * new Vector3(0.5f, 1f, 0.5f),
					new Vector3(tamano.X, 1f, tamano.Y)),
			});
			Bloques++;
		}
		Mesh = null;
	}
}
