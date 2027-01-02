using Godot;

namespace DeadPoly;

/// <summary>
/// Pantalla de inicio: título arriba y botón PLAY abajo. La partida (mundo.tscn) no se carga
/// hasta pulsarlo, así que ni el cronómetro ni los zombis corren antes.
/// </summary>
[GlobalClass]
public partial class Inicio : Control
{
	[Export(PropertyHint.File, "*.tscn")] public string EscenaJuego { get; set; } = "res://scenes/mundo.tscn";
	[Export] public Texture2D Titulo { get; set; }
	[Export] public Texture2D IconoPlay { get; set; }
	[Export] public Font Fuente { get; set; }
	[Export] public Vector2 TamanoBoton { get; set; } = new(540, 190);

	private static readonly Color Contorno = new("3a2115");

	private Button _boton;
	private ColorRect _velo;
	private Tween _tween;
	private bool _encima, _saliendo;

	public override void _Ready()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		CrearFondo();
		CrearTitulo();
		CrearBoton();

		// Fundido a negro al salir.
		_velo = new ColorRect { Color = new Color(0f, 0f, 0f, 0f), MouseFilter = MouseFilterEnum.Ignore };
		AddChild(_velo);
		_velo.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

		_boton.GrabFocus();
	}

	private void CrearFondo()
	{
		TextureRect Capa(GradientTexture2D textura)
		{
			var capa = new TextureRect
			{
				Texture = textura, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore,
			};
			AddChild(capa);
			capa.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			return capa;
		}
		// Atardecer verdoso y un halo cálido detrás del título.
		Capa(new GradientTexture2D
		{
			Gradient = new Gradient { Offsets = new[] { 0f, 0.6f, 1f }, Colors = new[] { new Color("436a62"), new Color("2f4a3c"), new Color("1d2a1f") } },
			FillTo = new Vector2(0f, 1f), Width = 8, Height = 256,
		});
		Capa(new GradientTexture2D
		{
			Gradient = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { new Color(1f, 0.82f, 0.45f, 0.32f), new Color(1f, 0.82f, 0.45f, 0f) } },
			Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.35f), FillTo = new Vector2(0.5f, 0.95f),
			Width = 512, Height = 512,
		});
	}

	private void CrearTitulo()
	{
		var titulo = new TextureRect
		{
			Name = "Titulo", Texture = Titulo, MouseFilter = MouseFilterEnum.Ignore,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			TextureFilter = TextureFilterEnum.LinearWithMipmaps,
		};
		AddChild(titulo);
		// Proporcional a la pantalla: ocupa la parte de arriba sin llegar al botón.
		titulo.AnchorLeft = 0.08f; titulo.AnchorRight = 0.92f;
		titulo.AnchorTop = 0.05f; titulo.AnchorBottom = 0.68f;
	}

	private void CrearBoton()
	{
		_boton = new Button { Name = "Play", PivotOffset = TamanoBoton / 2f, MouseDefaultCursorShape = CursorShape.PointingHand };
		_boton.AddThemeStyleboxOverride("normal", Tabla(new Color("a86c40"), new Color("e0a96b"), 14));
		_boton.AddThemeStyleboxOverride("hover", Tabla(new Color("bd7d4a"), new Color("ffd28a"), 14));
		_boton.AddThemeStyleboxOverride("pressed", Tabla(new Color("8c5733"), new Color("c8905a"), 5));
		_boton.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		AddChild(_boton);
		_boton.AnchorLeft = _boton.AnchorRight = 0.5f;
		_boton.AnchorTop = _boton.AnchorBottom = 1f;
		_boton.OffsetLeft = -TamanoBoton.X / 2f; _boton.OffsetRight = TamanoBoton.X / 2f;
		_boton.OffsetTop = -TamanoBoton.Y - 70f; _boton.OffsetBottom = -70f;

		// El triángulo y el texto van uno al lado del otro, para que no se pisen.
		var fila = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
		fila.AddThemeConstantOverride("separation", 36);
		_boton.AddChild(fila);
		fila.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		fila.OffsetBottom = -10f; // centrado sobre la cara de la tabla, sin contar el canto

		float lado = TamanoBoton.Y * 0.74f;
		fila.AddChild(new TextureRect
		{
			Texture = IconoPlay, MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(lado, lado),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			TextureFilter = TextureFilterEnum.LinearWithMipmaps,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
		});

		var texto = new Label { Text = "PLAY", VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
		texto.AddThemeFontOverride("font", Fuente);
		texto.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(TamanoBoton.Y * 0.6f));
		texto.AddThemeColorOverride("font_color", new Color("fff1cf"));
		texto.AddThemeColorOverride("font_outline_color", Contorno);
		texto.AddThemeConstantOverride("outline_size", 22);
		texto.AddThemeColorOverride("font_shadow_color", new Color(Contorno, 0.6f));
		texto.AddThemeConstantOverride("shadow_offset_y", 8);
		texto.AddThemeConstantOverride("shadow_outline_size", 22);
		fila.AddChild(texto);

		_boton.MouseEntered += () => { _encima = true; Escalar(1.07f); };
		_boton.MouseExited += () => { _encima = false; Escalar(1f); };
		_boton.ButtonDown += () => Escalar(0.94f);
		_boton.ButtonUp += () => Escalar(_encima ? 1.07f : 1f);
		_boton.Pressed += Empezar;
	}

	/// <summary>Tabla de madera redondeada; "canto" es el grosor que se ve por debajo.</summary>
	private static StyleBoxFlat Tabla(Color madera, Color borde, int canto)
	{
		var caja = new StyleBoxFlat
		{
			BgColor = madera, BorderColor = borde,
			ShadowColor = Contorno, ShadowSize = 8, ShadowOffset = new Vector2(0f, canto),
		};
		caja.SetCornerRadiusAll(48);
		caja.SetBorderWidthAll(7);
		return caja;
	}

	private void Escalar(float escala)
	{
		if (_saliendo) return;
		_tween?.Kill();
		_tween = CreateTween();
		_tween.TweenProperty(_boton, "scale", Vector2.One * escala, 0.1).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		// Enter funciona aunque el botón haya perdido el foco.
		if (@event.IsActionPressed("ui_accept")) Empezar();
	}

	private void Empezar()
	{
		if (_saliendo) return;
		Escalar(0.94f);
		_saliendo = true;
		_boton.Disabled = true;
		_boton.AddThemeStyleboxOverride("disabled", _boton.GetThemeStylebox("pressed"));
		var salida = CreateTween();
		salida.TweenInterval(0.1);
		salida.TweenProperty(_velo, "color:a", 1f, 0.25);
		salida.TweenCallback(Callable.From(() => { GetTree().ChangeSceneToFile(EscenaJuego); }));
	}
}
