using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>Hace aparecer zombis en tandas fuera de la vista y los reutiliza (pooling).</summary>
[GlobalClass]
public partial class GestorZombis : Node3D
{
	[Signal] public delegate void EliminadosCambiadoEventHandler(int eliminados);

	[Export] public Godot.Collections.Array<PackedScene> Tipos { get; set; } = new();
	[Export] public Jugador Jugador { get; set; }
	[Export] public IslaPaisaje Paisaje { get; set; }
	[Export] public Naturaleza Naturaleza { get; set; }

	[ExportGroup("Tandas")]
	/// <summary>Zombis en escena a la vez, contando los cadáveres que aún no se han retirado.</summary>
	[Export(PropertyHint.Range, "0,200,1")] public int MaximoSimultaneos { get; set; } = 30;
	[Export] public int TamanoTanda { get; set; } = 6;
	[Export] public float PrimeraTanda { get; set; } = 2f;
	[Export] public float IntervaloTanda { get; set; } = 5f;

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

	private readonly List<Zombi> _activos = new();
	private readonly List<Stack<Zombi>> _pool = new();
	private readonly Dictionary<Zombi, int> _tipoDe = new();
	private float _reloj, _revision;
	private int _turno;

	public override void _Ready()
	{
		_reloj = PrimeraTanda;
		for (int i = 0; i < Tipos.Count; i++) _pool.Add(new Stack<Zombi>());
		if (Tipos.Count == 0) return;
		// Se crean todos al principio para que no haya tirones durante la partida.
		for (int i = 0; i < MaximoSimultaneos; i++)
			_pool[i % Tipos.Count].Push(Crear(i % Tipos.Count));
	}

	private Zombi Crear(int tipo)
	{
		var zombi = Tipos[tipo].Instantiate<Zombi>();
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
		if (Jugador.EstaMuerto) return;
		_reloj -= (float)delta;
		if (_reloj > 0f) return;
		_reloj = IntervaloTanda;
		for (int i = 0; i < TamanoTanda && _activos.Count < MaximoSimultaneos; i++)
			Aparecer();
	}

	private void Aparecer()
	{
		if (BuscarSitio() is not { } sitio) return;
		int tipo = _turno++ % Tipos.Count; // alterna hombres y mujeres
		// Si no queda libre de ese tipo se usa otro antes que crear uno nuevo.
		for (int i = 0; i < Tipos.Count && _pool[tipo].Count == 0; i++) tipo = (tipo + 1) % Tipos.Count;
		var zombi = _pool[tipo].Count > 0 ? _pool[tipo].Pop() : Crear(tipo);
		_activos.Add(zombi);
		zombi.Activar(sitio, (float)GD.RandRange(VelocidadMinima, VelocidadMaxima));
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
