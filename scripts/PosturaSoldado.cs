using Godot;

namespace DeadPoly;

/// <summary>
/// Retoca la pose ya animada: orienta las piernas hacia donde se camina mientras el tronco sigue
/// apuntando, y añade el retroceso de los disparos sin cortar la animación en curso.
/// </summary>
public partial class PosturaSoldado : SkeletonModifier3D
{
	/// <summary>El modelo del soldado: sus ejes marcan el arriba y el lado.</summary>
	public Node3D Modelo { get; set; }
	/// <summary>Radianes de las piernas respecto a la dirección a la que se apunta.</summary>
	public float GiroPiernas { get; set; }
	/// <summary>Radianes que se echa atrás el tronco.</summary>
	public float Retroceso { get; set; }

	public override void _ProcessModificationWithDelta(double delta)
	{
		var esqueleto = GetSkeleton();
		var aEsqueleto = (Modelo.GlobalBasis.Inverse() * esqueleto.GlobalBasis).Orthonormalized().Inverse();
		var arriba = (aEsqueleto * Vector3.Up).Normalized();

		// La raíz arrastra piernas y pies; el abdomen deshace el giro para no mover el arma.
		Girar(esqueleto, "Bone", new Basis(arriba, GiroPiernas), true);
		Girar(esqueleto, "Abdomen", new Basis(arriba, -GiroPiernas), false);
		if (Retroceso > 0f)
			Girar(esqueleto, "Torso", new Basis((aEsqueleto * Vector3.Right).Normalized(), -Retroceso), false);
	}

	private static void Girar(Skeleton3D esqueleto, string nombre, Basis giro, bool sobreElOrigen)
	{
		int hueso = esqueleto.FindBone(nombre);
		if (hueso < 0) return;
		var pose = esqueleto.GetBoneGlobalPose(hueso);
		pose.Basis = giro * pose.Basis;
		if (sobreElOrigen) pose.Origin = giro * pose.Origin;
		esqueleto.SetBoneGlobalPose(hueso, pose);
	}
}
