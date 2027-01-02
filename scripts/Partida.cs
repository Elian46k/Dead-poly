using System;
using Godot;

namespace DeadPoly;

/// <summary>
/// Cronómetro de la partida, zombis eliminados y pantalla de Game Over.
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

	[ExportGroup("Cuenta atrás")]
	/// <summary>Segundos antes de que arranquen el cronómetro y los zombis (0 = sin cuenta).</summary>
	[Export(PropertyHint.Range, "0,10,1")] public float CuentaAtras { get; set; } = 3f;
	[Export] public Font FuenteCuenta { get; set; }

	public float Restante { get; private set; }
	/// <summary>Segundos jugados, sin contar la cuenta atrás.</summary>
	public float Jugados => Duracion - Restante;
	public bool Terminada { get; private set; }

	private static readonly Color Claro = new("fff4dc"), Rojo = new("ff5a45");
	private Label _tiempo, _bajas, _cuenta;
	private float _falta;
	private Tween _latido;

	public override void _Ready()
	{
		Layer = 2;
		ProcessMode = ProcessModeEnum.Always; // el Game Over funciona con el juego en pausa
		Restante = Duracion;

		_tiempo = Texto(44, Control.LayoutPreset.TopRight, 16, 60);
		_bajas = Texto(20, Control.LayoutPreset.TopRight, 74, 30);

		Jugador.Muerto += AlMorir;
		Zombis.EliminadosCambiado += MostrarBajas;
		MostrarBajas(Zombis.Eliminados);
		MostrarTiempo();
		// Al reiniciar se recarga la escena, así que la cuenta atrás vuelve a salir.
		PrepararCuenta();
	}

	private void PrepararCuenta()
	{
		_falta = CuentaAtras;
		if (_falta <= 0f) return;
		Zombis.Activo = false;
		_cuenta = new Label
		{
			Name = "Cuenta", HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		Estilo(_cuenta, 240, new Color("ffd257"));
		if (FuenteCuenta != null) _cuenta.AddThemeFontOverride("font", FuenteCuenta);
		AddChild(_cuenta);
		_cuenta.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		Latir(Mathf.CeilToInt(_falta).ToString());
	}

	private void Latir(string texto)
	{
		if (_cuenta.Text == texto) return;
		_cuenta.Text = texto;
		_cuenta.PivotOffset = GetViewport().GetVisibleRect().Size / 2f;
		_cuenta.Scale = Vector2.One * 1.5f;
		_latido?.Kill();
		_latido = CreateTween();
		_latido.TweenProperty(_cuenta, "scale", Vector2.One, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	private void Contar(float dt)
	{
		// El primer fotograma tras cargar la escena puede venir muy largo.
		_falta -= Math.Min(dt, 0.1f);
		if (_falta > 0f)
		{
			Latir(Mathf.CeilToInt(_falta).ToString());
			return;
		}
		Zombis.Activo = true;
		Latir("¡YA!");
		var salida = CreateTween();
		salida.TweenInterval(0.6);
		salida.TweenProperty(_cuenta, "modulate:a", 0f, 0.3);
		salida.TweenCallback(Callable.From(_cuenta.QueueFree));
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
		if (_falta > 0f)
		{
			Contar((float)delta);
			return;
		}
		Restante = Math.Max(Restante - (float)delta, 0f);
		Zombis.Tiempo = Duracion - Restante;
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
