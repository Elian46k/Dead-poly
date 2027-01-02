using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>
/// Hace aparecer zombis en tandas fuera de la vista y los reutiliza (pooling). La dificultad sigue
/// las curvas según los segundos jugados, que le va diciendo Partida.
/// </summary>
[GlobalClass]
public partial class GestorZombis : Node3D
{
	[Signal] public delegate void EliminadosCambiadoEventHandler(int eliminados);

	[Export] public Godot.Collections.Array<TipoZombi> Tipos { get; set; } = new();
	[Export] public Jugador Jugador { get; set; }
	[Export] public IslaPaisaje Paisaje { get; set; }
	[Export] public Naturaleza Naturaleza { get; set; }

	[ExportGroup("Dificultad (x = segundos jugados)")]
	/// <summary>Zombis vivos como mucho en cada momento.</summary>
	[Export] public Curve MaximoVivos { get; set; }
	/// <summary>Segundos entre dos tandas.</summary>
	[Export] public Curve IntervaloTandas { get; set; }

	[ExportGroup("Tandas")]
	[Export(PropertyHint.Range, "1,20,1")] public int TamanoTanda { get; set; } = 5;
	/// <summary>Segundos desde que se activa hasta la primera tanda.</summary>
	[Export] public float PrimeraTanda { get; set; } = 1f;
	/// <summary>Tope en escena contando los cadáveres; es también el tamaño del pool.</summary>
	[Export(PropertyHint.Range, "0,200,1")] public int MaximoSimultaneos { get; set; } = 65;

	[ExportGroup("Aparición")]
	[Export] public float DistanciaMinima { get; set; } = 10f;
	[Export] public float DistanciaMaxima { get; set; } = 24f;
	/// <summary>Un zombi fuera de pantalla más lejos que esto vuelve al pool.</summary>
	[Export] public float DistanciaReciclaje { get; set; } = 45f;
	[Export] public float VelocidadMinima { get; set; } = 0.8f;
	[Export] public float VelocidadMaxima { get; set; } = 2f;
	/// <summary>Píxeles de margen para considerar que un punto está fuera de la pantalla.</summary>
	[Export] public float MargenPantalla { get; set; } = 120f;

	public IReadOnlyList<Zombi> Activos => _activos;
	public int Creados { get; private set; }
	public int Eliminados { get; private set; }
	/// <summary>Mientras sea falso no aparece ninguno (cuenta atrás).</summary>
	public bool Activo { get; set; } = true;
	/// <summary>Segundos jugados, para leer las curvas.</summary>
	public float Tiempo { get; set; }
	public int Vivos
	{
		get
		{
			int n = 0;
			foreach (var z in _activos)
				if (z.Vivo) n++;
			return n;
		}
	}
	public int MaximoActual => MaximoVivos != null ? Mathf.RoundToInt(MaximoVivos.Sample(Tiempo)) : 15;

	private readonly List<Zombi> _activos = new();
	private readonly List<Stack<Zombi>> _pool = new();
	private readonly Dictionary<Zombi, int> _tipoDe = new();
	private float _reloj, _revision;

	public override void _Ready()
	{
		_reloj = PrimeraTanda;
		for (int i = 0; i < Tipos.Count; i++) _pool.Add(new Stack<Zombi>());
		if (Tipos.Count == 0) return;
		// Se crean todos al principio para que no haya tirones, repartidos como al final de la partida.
		float final = IntervaloTandas?.MaxDomain ?? 120f, total = 0f;
		foreach (var t in Tipos) total += t.PesoEn(final);
		for (int i = 0; i < Tipos.Count; i++)
			for (int n = Mathf.CeilToInt(MaximoSimultaneos * Tipos[i].PesoEn(final) / Math.Max(total, 0.01f)); n > 0; n--)
				_pool[i].Push(Crear(i));
	}

	private Zombi Crear(int tipo)
	{
		var zombi = Tipos[tipo].Escena.Instantiate<Zombi>();
		zombi.Name = $"Zombi{Creados++}";
		zombi.Objetivo = Jugador;
		zombi.Paisaje = Paisaje;
		zombi.Naturaleza = Naturaleza;
		zombi.Vecinos = _activos;
		zombi.Retirado += Retirar;
		zombi.Eliminado += () => EmitSignal(SignalName.EliminadosCambiado, ++Eliminados);
		AddChild(zombi);
		zombi.Desactivar();
		_tipoDe[zombi] = tipo;
		return zombi;
	}

	private void Retirar(Zombi zombi)
	{
		if (!_activos.Remove(zombi)) return;
		zombi.Desactivar();
		_pool[_tipoDe[zombi]].Push(zombi);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (Jugador == null || Tipos.Count == 0) return;
		_revision -= (float)delta;
		if (_revision <= 0f)
		{
			_revision = 1f;
			Reciclar();
		}
		if (!Activo || Jugador.EstaMuerto) return;
		_reloj -= (float)delta;
		if (_reloj > 0f) return;
		_reloj = IntervaloTandas?.Sample(Tiempo) ?? 5f;
		int hueco = Math.Min(MaximoActual - Vivos, MaximoSimultaneos - _activos.Count);
		for (int i = Math.Min(TamanoTanda, hueco); i > 0; i--)
			Aparecer();
	}

	private void Aparecer()
	{
		if (BuscarSitio() is not { } sitio) return;
		int tipo = ElegirTipo();
		// Si no queda libre de ese tipo se usa otro que ya pueda salir, antes que crear uno nuevo.
		for (int i = 0, otro = tipo; i < Tipos.Count && _pool[tipo].Count == 0; i++, otro = (otro + 1) % Tipos.Count)
			if (_pool[otro].Count > 0 && Tipos[otro].PesoEn(Tiempo) > 0f) tipo = otro;
		var zombi = _pool[tipo].Count > 0 ? _pool[tipo].Pop() : Crear(tipo);
		_activos.Add(zombi);
		zombi.Activar(sitio, (float)GD.RandRange(VelocidadMinima, VelocidadMaxima));
	}

	/// <summary>Al azar, según el peso de cada tipo en este momento.</summary>
	private int ElegirTipo()
	{
		float total = 0f;
		foreach (var t in Tipos) total += t.PesoEn(Tiempo);
		float azar = GD.Randf() * total;
		for (int i = 0; i < Tipos.Count; i++)
			if ((azar -= Tipos[i].PesoEn(Tiempo)) < 0f) return i;
		return 0;
	}

	private Vector3? BuscarSitio()
	{
		var centro = Jugador.GlobalPosition;
		for (int intento = 0; intento < 30; intento++)
		{
			float angulo = GD.Randf() * Mathf.Tau;
			float radio = (float)GD.RandRange(DistanciaMinima, DistanciaMaxima);
			var p = centro + new Vector3(Mathf.Cos(angulo), 0f, Mathf.Sin(angulo)) * radio;
			if (Paisaje != null)
			{
				if (Paisaje.DistanciaAlBorde(p.X, p.Z) < 2f) continue;
				p.Y = Paisaje.AlturaSuelo;
			}
			if (Naturaleza != null && Naturaleza.Ocupado(new Vector2(p.X, p.Z), 0.6f)) continue;
			if (EnPantalla(p) || _activos.Exists(z => z.GlobalPosition.DistanceSquaredTo(p) < 1.5f)) continue;
			return p;
		}
		return null;
	}

	/// <summary>Verdadero si los pies o la cabeza caen dentro de la pantalla (con margen).</summary>
	public bool EnPantalla(Vector3 pies)
	{
		var camara = GetViewport().GetCamera3D();
		if (camara == null) return false;
		var vista = GetViewport().GetVisibleRect().Grow(MargenPantalla);
		return vista.HasPoint(camara.UnprojectPosition(pies))
			|| vista.HasPoint(camara.UnprojectPosition(pies + Vector3.Up * 1.8f));
	}

	private void Reciclar()
	{
		float limite = DistanciaReciclaje * DistanciaReciclaje;
		for (int i = _activos.Count - 1; i >= 0; i--)
		{
			var z = _activos[i];
			if (z.Vivo && z.GlobalPosition.DistanceSquaredTo(Jugador.GlobalPosition) > limite && !EnPantalla(z.GlobalPosition))
				Retirar(z);
		}
	}
}
