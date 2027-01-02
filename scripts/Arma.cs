using Godot;

namespace DeadPoly;

/// <summary>Datos de un arma (ver assets/armas). El daño se compara con los 100 de vida de un zombi.</summary>
[GlobalClass]
public partial class Arma : Resource
{
	[Export] public string Nombre { get; set; } = "Arma";
	/// <summary>Escena con el origen en la empuñadura y el cañón hacia +Z (ver art/construir_armas.py).</summary>
	[Export] public PackedScene Modelo { get; set; }
	/// <summary>Punta del cañón, en unidades del modelo.</summary>
	[Export] public Vector3 Boca { get; set; } = new(0f, 0.119f, 0.999f);
	/// <summary>Muñeca izquierda respecto a la empuñadura; en cero se deja la de la animación.</summary>
	[Export] public Vector3 ApoyoIzquierdo { get; set; }
	[Export] public Color ColorBrillo { get; set; } = new("ffd257");

	[ExportGroup("Disparo")]
	/// <summary>Disparos por segundo.</summary>
	[Export(PropertyHint.Range, "0.2,30,0.1")] public float Cadencia { get; set; } = 1.3f;
	/// <summary>Daño de cada bala o perdigón.</summary>
	[Export] public int Danio { get; set; } = 14;
	/// <summary>Cada zombi alcanzado recibe "Danio" una sola vez por disparo, le den los perdigones que le den.</summary>
	[Export] public bool DanioUnicoPorDisparo { get; set; }
	[Export] public int Perdigones { get; set; } = 1;
	/// <summary>Ángulo total del abanico, en grados.</summary>
	[Export] public float Apertura { get; set; }
	/// <summary>Desvío aleatorio máximo de cada bala, en grados.</summary>
	[Export] public float Imprecision { get; set; } = 1.5f;
	[Export] public float Alcance { get; set; } = 9f;
	/// <summary>Fuerza con la que retrocede el zombi alcanzado.</summary>
	[Export(PropertyHint.Range, "0,3,0.05")] public float Empuje { get; set; } = 1f;

	[ExportGroup("Cargador")]
	/// <summary>Disparos por cargador; 0 = no hace falta recargar.</summary>
	[Export] public int Cargador { get; set; }
	/// <summary>Segundos; la animación de recarga dura lo mismo.</summary>
	[Export(PropertyHint.Range, "0.1,10,0.01")] public float TiempoRecarga { get; set; } = 1.05f;

	[ExportGroup("Sonido")]
	[Export] public AudioStream SonidoDisparo { get; set; }
	[Export] public AudioStream SonidoRecarga { get; set; }
}
