using System;
using Godot;

namespace DeadPoly;

/// <summary>
/// Cronómetro de la partida, zombis eliminados, munición y pantalla de Game Over.
/// Se pierde al agotarse el tiempo o al morir.
/// </summary>
[GlobalClass]
public partial class Partida : CanvasLayer
{
	[Export] public Jugador Jugador { get; set; }
	[Export] public GestorZombis Zombis { get; set; }
	/// <summary>Segundos de partida.</summary>
	[Export] public float Duracion { get; set; } = 120f;
	/// <summary>Con menos segundos que estos, el cronómetro se pone rojo.</summary>
	[Export] public float Aviso { get; set; } = 15f;
	/// <summary>Espera tras morir, para que se vea la caída.</summary>
	[Export] public float EsperaMuerte { get; set; } = 1.8f;

	public float Restante { get; private set; }
	public bool Terminada { get; private set; }

	private static readonly Color Claro = new("fff4dc"), Rojo = new("ff5a45");
	private Label _tiempo, _bajas, _arma, _municion;

	public override void _Ready()
	{
		Layer = 2;
		ProcessMode = ProcessModeEnum.Always; // el Game Over funciona con el juego en pausa
		Restante = Duracion;

		_tiempo = Texto(44, Control.LayoutPreset.TopRight, 16, 60);
		_bajas = Texto(20, Control.LayoutPreset.TopRight, 74, 30);
		_arma = Texto(20, Control.LayoutPreset.BottomRight, -104, 30);
		_municion = Texto(34, Control.LayoutPreset.BottomRight, -76, 48);

		Jugador.ArmaCambiada += MostrarArma;
		Jugador.Muerto += AlMorir;
		Zombis.EliminadosCambiado += MostrarBajas;
		MostrarArma();
		MostrarBajas(Zombis.Eliminados);
		MostrarTiempo();
	}

	/// <summary>Etiqueta alineada al borde derecho de la pantalla.</summary>
	private Label Texto(int tamano, Control.LayoutPreset esquina, float arriba, float alto)
	{
		var texto = new Label { HorizontalAlignment = HorizontalAlignment.Right };
		texto.SetAnchorsPreset(esquina);
		texto.OffsetLeft = -372; texto.OffsetRight = -32;
		texto.OffsetTop = arriba; texto.OffsetBottom = arriba + alto;
		Estilo(texto, tamano, Claro);
		AddChild(texto);
		return texto;
	}

	private static void Estilo(Label texto, int tamano, Color color)
	{
		texto.AddThemeFontSizeOverride("font_size", tamano);
		texto.AddThemeColorOverride("font_color", color);
		texto.AddThemeColorOverride("font_outline_color", new Color("2a211d"));
		texto.AddThemeConstantOverride("outline_size", Math.Max(6, tamano / 5));
	}

	public override void _Process(double delta)
	{
		if (Terminada || Jugador.EstaMuerto) return;
		Restante = Math.Max(Restante - (float)delta, 0f);
		MostrarTiempo();
		if (Restante <= 0f) Terminar("¡Se acabó el tiempo!");
	}

	private void MostrarTiempo()
	{
		int segundos = Mathf.CeilToInt(Restante);
		_tiempo.Text = $"{segundos / 60}:{segundos % 60:00}";
		_tiempo.AddThemeColorOverride("font_color", Restante <= Aviso ? Rojo : Claro);
	}

	private void MostrarBajas(int bajas) => _bajas.Text = $"Zombies: {bajas}";

	private void MostrarArma()
	{
		var arma = Jugador.ArmaActual;
		_arma.Text = arma?.Nombre ?? "";
		_municion.Text = arma == null ? ""
			: Jugador.Recargando ? "Recargando…"
			: arma.Cargador > 0 ? $"{Jugador.Balas} / {arma.Cargador}" : "∞";
	}

	private void AlMorir() =>
		GetTree().CreateTimer(EsperaMuerte, processAlways: false).Timeout += () => Terminar("Los zombies te han atrapado");

	private void Terminar(string motivo)
	{
		if (Terminada) return;
		Terminada = true;
		GetTree().Paused = true;

		var fondo = new ColorRect { Name = "GameOver", Color = new Color(0.06f, 0.03f, 0.03f, 0.78f) };
		fondo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(fondo);
		var centro = new CenterContainer();
		centro.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		fondo.AddChild(centro);
		var columna = new VBoxContainer();
		columna.AddThemeConstantOverride("separation", 14);
		centro.AddChild(columna);

		void Linea(string contenido, int tamano, Color color)
		{
			var texto = new Label { Text = contenido, HorizontalAlignment = HorizontalAlignment.Center };
			Estilo(texto, tamano, color);
			columna.AddChild(texto);
		}
		int bajas = Zombis.Eliminados;
		Linea("GAME OVER", 88, Rojo);
		Linea(motivo, 26, Claro);
		Linea(bajas == 1 ? "Eliminaste 1 zombie" : $"Eliminaste {bajas} zombies", 38, new Color("ffd257"));

		var boton = new Button { Text = "Jugar de nuevo", SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
		boton.AddThemeFontSizeOverride("font_size", 26);
		boton.CustomMinimumSize = new Vector2(260, 60);
		boton.Pressed += Reiniciar;
		columna.AddChild(boton);
	}

	private void Reiniciar()
	{
		GetTree().Paused = false;
		GetTree().ReloadCurrentScene();
	}
}
