using System;
using Godot;

namespace DeadPoly;

/// <summary>Un tipo de zombi y desde cuándo se mezcla con los demás (ver GestorZombis).</summary>
[GlobalClass]
public partial class TipoZombi : Resource
{
	[Export] public PackedScene Escena { get; set; }
	/// <summary>Segundos de partida a partir de los que puede aparecer.</summary>
	[Export(PropertyHint.Range, "0,600,1")] public float DesdeSegundo { get; set; }
	/// <summary>Segundos que tarda en alcanzar su peso completo, para que entre poco a poco.</summary>
	[Export(PropertyHint.Range, "0,120,1")] public float SegundosEntrada { get; set; }
	/// <summary>Frecuencia relativa frente a los otros tipos.</summary>
	[Export(PropertyHint.Range, "0,5,0.05")] public float Peso { get; set; } = 1f;

	public float PesoEn(float segundo)
	{
		if (segundo < DesdeSegundo) return 0f;
		return SegundosEntrada <= 0f ? Peso : Peso * Math.Min((segundo - DesdeSegundo) / SegundosEntrada, 1f);
	}
}
