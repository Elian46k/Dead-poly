using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>
/// Zombi: camina hacia el objetivo (aunque no se vea) con un rumbo errático, se separa de los
/// demás, no sale de la isla, ataca de cerca, muere y vuelve al pool.
/// </summary>
[GlobalClass]
public partial class Zombi : CharacterBody3D
{
	public const uint CapaMundo = 1, CapaJugador = 2, CapaZombis = 4;

	[Signal] public delegate void RetiradoEventHandler(Zombi zombi);
	[Signal] public delegate void EliminadoEventHandler();

	[Export] public Node3D Objetivo { get; set; }
	[Export] public float Velocidad { get; set; } = 1.5f;
	[Export] public float DistanciaParada { get; set; } = 0.9f;

	[ExportGroup("Variante")]
	/// <summary>Multiplica la velocidad que se le da al aparecer.</summary>
	[Export] public float FactorVelocidad { get; set; } = 1f;
	/// <summary>Color que multiplica las texturas, para distinguir las variantes.</summary>
	[Export] public Color Tinte { get; set; } = Colors.White;

	[ExportGroup("Combate")]
	[Export] public int VidaMaxima { get; set; } = 100;
	[Export] public int Danio { get; set; } = 10;
	[Export] public float RangoAtaque { get; set; } = 1.15f;
	/// <summary>Segundos mínimos entre dos golpes de este zombi.</summary>
	[Export] public float IntervaloAtaque { get; set; } = 1f;
	/// <summary>Momento del golpe dentro de la animación de ataque.</summary>
	[Export] public float RetardoGolpe { get; set; } = 0.35f;

	[ExportGroup("Movimiento")]
	/// <summary>Desvío máximo del rumbo, en grados, cuando está lejos.</summary>
	[Export] public float Errante { get; set; } = 40f;
	[Export] public float RadioSeparacion { get; set; } = 1.3f;
	[Export] public float MargenCosta { get; set; } = 1.5f;

	[ExportGroup("Muerte")]
	[Export] public float EsperaCadaver { get; set; } = 3f;
	[Export] public float DuracionHundido { get; set; } = 1.5f;
	/// <summary>La animación original acaba hundida; se sube el modelo al caer.</summary>
	[Export] public float AlzadoMuerte { get; set; } = 0.13f;

	public IslaPaisaje Paisaje { get; set; }
	public Naturaleza Naturaleza { get; set; }
	/// <summary>Todos los zombis activos, para no amontonarse.</summary>
	public List<Zombi> Vecinos { get; set; }
	public int Vida { get; private set; }
	public bool Vivo => Vida > 0;

	// Un material teñido por original y color, compartido por todos los zombis de la variante.
	private static readonly Dictionary<(ulong, Color), Material> Tenidos = new();

	private Node3D _modelo;
	private AnimationPlayer _animador;
	private CollisionShape3D _forma;
	private Vector3 _baseModelo, _empuje, _vuelo;
	private float _suelo, _reloj, _fase1, _fase2, _espera, _golpe, _ataque, _aturdido, _muerto;

	public override void _Ready()
	{
		_modelo = GetNode<Node3D>("Modelo");
		_forma = GetNode<CollisionShape3D>("Forma");
		_animador = (AnimationPlayer)_modelo.FindChild("AnimationPlayer", true, false);
		_baseModelo = _modelo.Position;
		foreach (var nombre in new[] { "Walk_Zombie", "Idle_Zombie" })
			_animador.GetAnimation(nombre).LoopMode = Animation.LoopModeEnum.Linear;
		// El suelo es plano: no hace falta gravedad ni chocar contra él.
		MotionMode = MotionModeEnum.Floating;
		// Que resbale también al chocar de frente con un tronco.
		WallMinSlideAngle = 0f;
		if (Tinte != Colors.White) Tenir();
	}

	private void Tenir()
	{
		foreach (var nodo in _modelo.FindChildren("*", "MeshInstance3D", true, false))
		{
			var malla = (MeshInstance3D)nodo;
			for (int i = 0; i < malla.Mesh.GetSurfaceCount(); i++)
			{
				if (malla.Mesh.SurfaceGetMaterial(i) is not BaseMaterial3D original) continue;
				var clave = (original.GetInstanceId(), Tinte);
				if (!Tenidos.TryGetValue(clave, out var material))
				{
					var copia = (BaseMaterial3D)original.Duplicate();
					copia.AlbedoColor *= Tinte;
					Tenidos[clave] = material = copia;
				}
				malla.SetSurfaceOverrideMaterial(i, material);
			}
		}
	}

	/// <summary>Lo saca del pool en la posición dada (a ras de suelo).</summary>
	public void Activar(Vector3 posicion, float velocidad)
	{
		Vida = VidaMaxima;
		Velocidad = velocidad * FactorVelocidad;
		_suelo = posicion.Y;
		Position = posicion;
		Velocity = _empuje = _vuelo = Vector3.Zero;
		_espera = _golpe = _ataque = _aturdido = _muerto = 0f;
		_fase1 = GD.Randf() * Mathf.Tau;
		_fase2 = GD.Randf() * Mathf.Tau;
		_reloj = GD.Randf() * 10f;
		_modelo.Position = _baseModelo;
		CollisionLayer = CapaZombis;
		CollisionMask = CapaMundo | CapaJugador | CapaZombis;
		_forma.Disabled = false;
		Visible = true;
		ProcessMode = ProcessModeEnum.Inherit;
		_animador.Play("Walk_Zombie");
		_animador.Seek(GD.Randf() * 1.2f);
		ResetPhysicsInterpolation();
	}

	/// <summary>Lo guarda en el pool: ni se dibuja, ni se procesa, ni choca.</summary>
	public void Desactivar()
	{
		Vida = 0;
		Visible = false;
		_animador.Stop();
		ProcessMode = ProcessModeEnum.Disabled;
	}

	public void RecibirDanio(int cantidad, Vector3 direccion)
	{
		if (!Vivo || cantidad <= 0) return;
		Vida = Math.Max(Vida - cantidad, 0);
		_empuje = direccion * 2.5f;
		_golpe = 0f; // el impacto corta el ataque en curso
		if (Vivo)
		{
			_aturdido = 0.2f;
			_ataque = 0f;
			_animador.Play("Hit", 0.05);
			_animador.SpeedScale = 1.5f;
		}
		else Morir();
	}

	/// <summary>Daño de una explosión: sale despedido, y si muere vuela por los aires.</summary>
	public void Explotar(int cantidad, Vector3 direccion)
	{
		if (!Vivo) return;
		RecibirDanio(cantidad, direccion);
		if (!Vivo) _vuelo = direccion * 2.5f;
	}

	private void Morir()
	{
		_muerto = 0f;
		CollisionLayer = 0;
		CollisionMask = 0;
		_forma.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
		_animador.SpeedScale = 1f;
		_animador.Play("Death", 0.1);
		EmitSignal(SignalName.Eliminado);
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		if (!Vivo)
		{
			Hundirse(dt);
			return;
		}
		_reloj += dt;
		_espera = Math.Max(_espera - dt, 0f);
		_ataque = Math.Max(_ataque - dt, 0f);
		_aturdido = Math.Max(_aturdido - dt, 0f);

		var hacia = Objetivo != null ? Objetivo.GlobalPosition - GlobalPosition : Vector3.Zero;
		hacia.Y = 0f;
		float distancia = hacia.Length();
		var jugador = Objetivo as Jugador;
		bool presa = Objetivo != null && jugador is not { EstaMuerto: true };

		Atacar(dt, jugador, presa, distancia);

		// Rumbo: hacia la presa con un vaivén propio, que se apaga al acercarse.
		var deseada = Vector3.Zero;
		float vaiven = MathF.Sin(_reloj * 0.7f + _fase1) * 0.7f + MathF.Sin(_reloj * 1.9f + _fase2) * 0.3f;
		if (presa && distancia > DistanciaParada)
		{
			float peso = Math.Clamp((distancia - 1.5f) / 5f, 0f, 1f);
			deseada = (hacia / distancia).Rotated(Vector3.Up, Mathf.DegToRad(Errante) * vaiven * peso) * Velocidad;
		}
		else if (!presa) // sin presa, deambula despacio
			deseada = Vector3.Forward.Rotated(Vector3.Up, _fase1 + vaiven * 2f) * Velocidad * 0.35f;
		if (_ataque > 0f || _aturdido > 0f) deseada = Vector3.Zero;

		// Rodea troncos y rocas, salvo los que quedan detrás de la presa.
		if (Naturaleza != null)
			deseada = Naturaleza.Rodear(GlobalPosition, deseada, 0.5f, presa ? Math.Min(distancia, 2.5f) : 2.5f);

		var v = deseada + Separacion() * 1.6f;
		v = v.LimitLength(Velocidad * 1.2f) + _empuje;
		_empuje = _empuje.MoveToward(Vector3.Zero, 12f * dt);
		v = SinSalirDeLaIsla(v);
		v.Y = 0f;
		Velocity = v;
		MoveAndSlide();
		GlobalPosition = GlobalPosition with { Y = _suelo };

		var mirar = presa && distancia < 2.5f ? hacia : deseada;
		if (mirar.LengthSquared() > 0.01f)
		{
			float giro = Mathf.LerpAngle(Rotation.Y, Mathf.Atan2(mirar.X, mirar.Z), 1f - MathF.Exp(-6f * dt));
			Rotation = new Vector3(0f, giro, 0f);
		}
		Animar();
	}

	private void Atacar(float dt, Jugador jugador, bool presa, float distancia)
	{
		if (_golpe > 0f && (_golpe -= dt) <= 0f && distancia <= RangoAtaque + 0.25f)
			jugador?.RecibirDanio(Danio);
		if (!presa || distancia > RangoAtaque || _espera > 0f || _aturdido > 0f) return;
		_espera = IntervaloAtaque;
		_golpe = RetardoGolpe;
		_ataque = 0.7f;
		_animador.SpeedScale = 1.1f;
		_animador.Play("Attack", 0.1);
		_animador.Seek(0.0);
	}

	private Vector3 Separacion()
	{
		var suma = Vector3.Zero;
		if (Vecinos == null) return suma;
		foreach (var otro in Vecinos)
		{
			if (otro == this || !otro.Vivo) continue;
			var d = GlobalPosition - otro.GlobalPosition;
			d.Y = 0f;
			float largo = d.Length();
			if (largo < RadioSeparacion && largo > 0.001f)
				suma += d / largo * (1f - largo / RadioSeparacion);
		}
		return suma;
	}

	private Vector3 SinSalirDeLaIsla(Vector3 v)
	{
		if (Paisaje == null) return v;
		var p = GlobalPosition;
		if (Paisaje.DistanciaAlBorde(p.X + v.X * 0.3f, p.Z + v.Z * 0.3f) >= MargenCosta) return v;
		// Gradiente de la distancia a la costa: apunta hacia tierra adentro.
		var dentro = new Vector3(
			Paisaje.DistanciaAlBorde(p.X + 1f, p.Z) - Paisaje.DistanciaAlBorde(p.X - 1f, p.Z), 0f,
			Paisaje.DistanciaAlBorde(p.X, p.Z + 1f) - Paisaje.DistanciaAlBorde(p.X, p.Z - 1f)).Normalized();
		float fuera = MathF.Min(v.Dot(dentro), 0f);
		v -= dentro * fuera;
		if (Paisaje.DistanciaAlBorde(p.X, p.Z) < MargenCosta) v += dentro;
		return v;
	}

	private void Animar()
	{
		if (_ataque > 0f || _aturdido > 0f) return;
		var real = GetRealVelocity();
		float rapidez = new Vector2(real.X, real.Z).Length();
		string nombre = rapidez > 0.15f ? "Walk_Zombie" : "Idle_Zombie";
		if (_animador.CurrentAnimation != nombre) _animador.Play(nombre, 0.2);
		// La animación avanza más o menos 1 m/s a velocidad normal (más cuanto mayor es el zombi).
		_animador.SpeedScale = nombre == "Walk_Zombie" ? Math.Clamp(rapidez * 0.57f / _modelo.Scale.Y, 0.6f, 3f) : 1f;
	}

	private void Hundirse(float dt)
	{
		float antes = _muerto;
		_muerto += dt;
		// Sube un poco mientras cae; pasada la espera, se hunde bajo tierra.
		_modelo.Position = _baseModelo + Vector3.Up * (AlzadoMuerte * Math.Min(_muerto / 1.2f, 1f));
		if (_vuelo != Vector3.Zero)
		{
			// Lanzado por una explosión: describe un arco y resbala un poco.
			GlobalPosition += SinSalirDeLaIsla(_vuelo) * dt;
			_vuelo = _vuelo.MoveToward(Vector3.Zero, 11f * dt);
			_modelo.Position += Vector3.Up * MathF.Max(MathF.Sin(MathF.PI * _muerto / 0.55f), 0f) * 0.8f;
		}
		if (_muerto < EsperaCadaver) return;
		float t = (_muerto - EsperaCadaver) / DuracionHundido;
		_modelo.Position += Vector3.Down * t * 0.9f;
		if (t >= 1f && antes - EsperaCadaver < DuracionHundido)
			EmitSignal(SignalName.Retirado, this);
	}
}
