using Godot;

namespace DeadPoly;

/// <summary>Barra de vida en la esquina inferior izquierda.</summary>
[GlobalClass]
public partial class BarraVida : CanvasLayer
{
	[Export] public Jugador Jugador { get; set; }
	[Export] public Color ColorVida { get; set; } = new("d9604c");
	[Export] public Color ColorFondo { get; set; } = new("3b2f2acc");

	private ProgressBar _barra;
	private Label _texto;

	public override void _Ready()
	{
		_barra = new ProgressBar { ShowPercentage = false, MouseFilter = Control.MouseFilterEnum.Ignore };
		_barra.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
		_barra.OffsetLeft = 32; _barra.OffsetRight = 352;
		_barra.OffsetTop = -64; _barra.OffsetBottom = -32;
		_barra.AddThemeStyleboxOverride("background", Caja(ColorFondo));
		_barra.AddThemeStyleboxOverride("fill", Caja(ColorVida));
		AddChild(_barra);

		_texto = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
		};
		_texto.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_barra.AddChild(_texto);

		if (Jugador == null) return;
		Jugador.VidaCambiada += Mostrar;
		Mostrar(Jugador.VidaMaxima, Jugador.VidaMaxima);
	}

	private static StyleBoxFlat Caja(Color color)
	{
		var caja = new StyleBoxFlat { BgColor = color };
		caja.SetCornerRadiusAll(8);
		return caja;
	}

	private void Mostrar(int vida, int maxima)
	{
		_barra.MaxValue = maxima;
		_barra.Value = vida;
		_texto.Text = $"{vida} / {maxima}";
	}
}
