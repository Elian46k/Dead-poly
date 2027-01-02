using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>
/// Volumen de los efectos y sonidos de disparo y recarga del arma que lleva el jugador.
/// Crea los buses de audio al arrancar, con un limitador para que las ráfagas no saturen.
/// </summary>
[GlobalClass]
public partial class GestorSonido : Node
{
	public const string BusEfectos = "Efectos", BusDisparos = "Disparos",
		BusRecargas = "Recargas", BusExplosiones = "Explosiones";

	[Export] public Jugador Jugador { get; set; }

	[ExportGroup("Volumen")]
	[Export(PropertyHint.Range, "0,1,0.01")] public float VolumenGeneral { get; set; } = 0.8f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float VolumenDisparos { get; set; } = 0.7f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float VolumenRecargas { get; set; } = 0.8f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float VolumenExplosiones { get; set; } = 1f;

	[ExportGroup("Disparos")]
	/// <summary>Cuánto puede subir o bajar el tono de cada disparo (1 = siempre igual).</summary>
	[Export(PropertyHint.Range, "1,1.3,0.01")] public float VariacionTono { get; set; } = 1.07f;
	/// <summary>Disparos de un arma que pueden sonar a la vez; el siguiente corta al más viejo.</summary>
	[Export(PropertyHint.Range, "1,8,1")] public int MaximoVoces { get; set; } = 3;
	/// <summary>Segundos mínimos entre dos sonidos de disparo.</summary>
	[Export(PropertyHint.Range, "0,0.2,0.005")] public float MinimoEntreDisparos { get; set; } = 0.05f;

	private readonly Dictionary<Arma, AudioStreamPlayer> _disparos = new();
	private AudioStreamPlayer _recarga;
	private Arma _armaRecargando;
	private float _desdeDisparo = 1f;

	public override void _Ready()
	{
		CrearBus(BusEfectos, "Master");
		CrearBus(BusDisparos, BusEfectos);
		CrearBus(BusRecargas, BusEfectos);
		CrearBus(BusExplosiones, BusEfectos);
		AplicarVolumen();
		_recarga = new AudioStreamPlayer { Bus = BusRecargas };
		AddChild(_recarga);
		Jugador.Disparo += (_, _) => SonarDisparo(Jugador.ArmaActual);
	}

	// Los buses sobreviven a "Jugar de nuevo": solo se crean una vez.
	private static void CrearBus(string nombre, string destino)
	{
		if (AudioServer.GetBusIndex(nombre) >= 0) return;
		int i = AudioServer.BusCount;
		AudioServer.AddBus();
		AudioServer.SetBusName(i, nombre);
		AudioServer.SetBusSend(i, destino);
		if (nombre == BusEfectos) AudioServer.AddBusEffect(i, new AudioEffectHardLimiter { CeilingDb = -1f });
	}

	private void AplicarVolumen()
	{
		Volumen(BusEfectos, VolumenGeneral);
		Volumen(BusDisparos, VolumenDisparos);
		Volumen(BusRecargas, VolumenRecargas);
		Volumen(BusExplosiones, VolumenExplosiones);
	}

	private static void Volumen(string bus, float lineal) =>
		AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(bus), Mathf.LinearToDb(Math.Max(lineal, 0.0001f)));

	private void SonarDisparo(Arma arma)
	{
		if (arma?.SonidoDisparo == null || _desdeDisparo < MinimoEntreDisparos) return;
		_desdeDisparo = 0f;
		if (!_disparos.TryGetValue(arma, out var altavoz))
		{
			// El azar de tono va en el flujo para que cada voz tenga el suyo.
			var variado = new AudioStreamRandomizer { RandomPitch = VariacionTono, RandomVolumeOffsetDb = 1.5f };
			variado.AddStream(-1, arma.SonidoDisparo);
			altavoz = new AudioStreamPlayer { Stream = variado, Bus = BusDisparos, MaxPolyphony = MaximoVoces };
			AddChild(altavoz);
			_disparos[arma] = altavoz;
		}
		altavoz.Play();
	}

	public override void _Process(double delta)
	{
		_desdeDisparo += (float)delta;
		AplicarVolumen(); // así se puede ajustar con la partida en marcha

		// La recarga suena mientras dura; si se cambia de arma, se corta.
		var recargando = Jugador.Recargando && !Jugador.EstaMuerto ? Jugador.ArmaActual : null;
		if (recargando == _armaRecargando) return;
		if (recargando?.SonidoRecarga is { } sonido)
		{
			_recarga.Stream = sonido;
			// Se estira o encoge un poco si cambias "TiempoRecarga".
			_recarga.PitchScale = Math.Clamp((float)sonido.GetLength() / recargando.TiempoRecarga, 0.75f, 1.35f);
			_recarga.Play();
		}
		// Terminar con la misma arma en la mano deja que se oiga el último golpe.
		else if (Jugador.ArmaActual != _armaRecargando || Jugador.EstaMuerto) _recarga.Stop();
		_armaRecargando = recargando;
	}
}
