using System;
using System.Collections.Generic;
using Godot;

namespace DeadPoly;

/// <summary>Soldado: WASD, Shift para correr, apunta con el ratón, dispara con clic izquierdo, R recarga, Q o 1-9 cambian de arma.</summary>
[GlobalClass]
public partial class Jugador : CharacterBody3D
{
	[Signal] public delegate void VidaCambiadaEventHandler(int vida, int maxima);
	[Signal] public delegate void DisparoEventHandler(Vector3 origen, Vector3 direccion);
	[Signal] public delegate void MuertoEventHandler();
	/// <summary>Cambió el arma, sus balas o el estado de la recarga.</summary>
	[Signal] public delegate void ArmaCambiadaEventHandler();

	[ExportGroup("Movimiento")]
	/// <summary>Metros por segundo.</summary>
	[Export(PropertyHint.Range, "0.5,10,0.1")] public float Velocidad { get; set; } = 3f;
	[Export(PropertyHint.Range, "0.5,15,0.1")] public float VelocidadCorrer { get; set; } = 6.2f;
	/// <summary>Metros por segundo que se ganan cada segundo al arrancar o cambiar de rumbo.</summary>
	[Export(PropertyHint.Range, "5,200,1")] public float Aceleracion { get; set; } = 45f;
	[Export(PropertyHint.Range, "5,200,1")] public float Frenado { get; set; } = 60f;
	[Export] public float RapidezGiro { get; set; } = 18f;
	/// <summary>Parte de la velocidad que se conserva al abrirse paso entre zombis (1 = no frenan).</summary>
	[Export(PropertyHint.Range, "0.2,1,0.05")] public float PasoEntreZombis { get; set; } = 0.7f;

	[ExportGroup("Animación de las piernas")]
	/// <summary>
	/// Metros que avanza cada ciclo de piernas (dos pasos); salen de art/construir.py. Si los pies
	/// patinan hacia delante, bájalos; si corren en el sitio, súbelos.
	/// </summary>
	[Export(PropertyHint.Range, "0.3,5,0.001")] public float ZancadaCaminar { get; set; } = 1.096f;
	[Export(PropertyHint.Range, "0.3,6,0.001")] public float ZancadaCorrer { get; set; } = 1.941f;
	[Export(PropertyHint.Range, "0.3,5,0.001")] public float ZancadaLado { get; set; } = 1.142f;
	[Export(PropertyHint.Range, "0.3,6,0.001")] public float ZancadaCorrerLado { get; set; } = 1.705f;
	/// <summary>Rapidez con la que se funden reposo, caminar y correr, y giran las piernas.</summary>
	[Export(PropertyHint.Range, "4,40,1")] public float SuavidadAnimacion { get; set; } = 14f;
	/// <summary>Grados que se echa atrás el tronco al disparar.</summary>
	[Export(PropertyHint.Range, "0,20,0.5")] public float Retroceso { get; set; } = 7f;

	[ExportGroup("Arma")]
	[Export] public Arma ArmaInicial { get; set; }
	[Export] public string HuesoMano { get; set; } = "Fist.R";
	/// <summary>Empuñadura en la pose de apuntado, en unidades del modelo (ver art/construir.py).</summary>
	[Export] public Vector3 Agarre { get; set; } = new(-0.209f, 1.497f, 0.313f);
	[Export] public float DuracionFogonazo { get; set; } = 0.07f;

	[ExportGroup("Vida")]
	[Export] public int VidaMaxima { get; set; } = 100;

	/// <summary>La animación original acaba algo hundida; se sube el modelo al caer.</summary>
	[Export] public float AlzadoMuerte { get; set; } = 0.1f;

	public int Vida { get; private set; }
	public bool EstaMuerto => Vida <= 0;
	public Arma ArmaActual => _ranura?.Arma;
	public int Balas => _ranura?.Balas ?? 0;
	public bool Recargando => _recarga > 0f;

	// Impulso del retroceso, a 24 puntos por segundo.
	private static readonly float[] CurvaTiro = { 0.8f, 1f, 0.75f, 0.5f, 0.3f, 0.15f, 0.05f, 0f };

	private sealed class Ranura
	{
		public Arma Arma;
		public int Balas;
	}

	private readonly List<Ranura> _inventario = new();
	private Ranura _ranura;
	private float _recarga;
	private BoneAttachment3D _mano;
	private Transform3D _agarre; // de la mano a la empuñadura
	private Node3D _modeloArma, _apoyo;
	private Transform3D _apoyoBase;
	private readonly SphereShape3D _roce = new() { Radius = 0.6f };
	private TwoBoneIK3D _ik;
	private Node3D _modelo;
	private AnimationTree _arbol;
	private Node3D _boca;
	private Node3D _fogonazo;
	private float _enfriamiento, _tiempoFogonazo;
	private float _alturaArma = 0.85f;
	private PosturaSoldado _postura;
	private float _mezclaMover, _mezclaCorrer, _mezclaLado, _giroPiernas;
	private float _desdeTiro = 10f;
	private int _marcha; // 0 al frente, 1 atrás, 2 izquierda, 3 derecha
	// Rumbo de cada marcha respecto a donde se apunta, y si su ciclo va al derecho o al revés.
	private static readonly float[] RumboMarcha = { 0f, Mathf.Pi, Mathf.Pi / 2f, -Mathf.Pi / 2f };
	private static readonly float[] SentidoMarcha = { 1f, -1f, 1f, -1f };

	public override void _Ready()
	{
		Vida = VidaMaxima;
		// Que resbale en troncos y rocas aunque se les entre de frente.
		WallMinSlideAngle = 0f;
		_modelo = GetNode<Node3D>("Modelo");
		// Se gira cada fotograma: la interpolación de física solo debe tocar la posición del cuerpo.
		_modelo.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
		var animador = (AnimationPlayer)_modelo.FindChild("AnimationPlayer", true, false);
		var esqueleto = (Skeleton3D)_modelo.FindChild("Skeleton3D", true, false);

		foreach (var nombre in new[] { "Idle_Gun", "Walk_Gun", "Run_Gun", "WalkSide_Gun", "RunSide_Gun" })
			animador.GetAnimation(nombre).LoopMode = Animation.LoopModeEnum.Linear;

		PrepararMano(animador, esqueleto);
		CrearArbol(animador);
		if (ArmaInicial != null) Recoger(ArmaInicial);
	}

	private void PrepararMano(AnimationPlayer animador, Skeleton3D esqueleto)
	{
		// Se pone la pose de apuntado para calcular dónde queda el arma respecto a la mano.
		animador.Play("Idle_Gun");
		animador.Seek(0.0, true);
		// Según las opciones de importación, "Fist.R" puede llegar como "Fist_R".
		int hueso = esqueleto.FindBone(HuesoMano);
		if (hueso < 0) hueso = esqueleto.FindBone(HuesoMano.Replace('.', '_'));
		if (hueso < 0)
		{
			GD.PushError($"Jugador: no existe el hueso {HuesoMano}.");
			return;
		}

		_mano = new BoneAttachment3D { Name = "ManoArma", BoneName = esqueleto.GetBoneName(hueso) };
		esqueleto.AddChild(_mano);
		_agarre = esqueleto.GetBoneGlobalPose(hueso).AffineInverse() * new Transform3D(Basis.Identity, Agarre);
		_fogonazo = CrearFogonazo();
		_boca = new Marker3D { Name = "Boca" };
		_boca.AddChild(_fogonazo);
		_mano.AddChild(_boca);
		animador.Stop();
		// Va antes que el IK del brazo, para que este use la postura ya retocada.
		_postura = new PosturaSoldado { Name = "Postura", Modelo = _modelo };
		esqueleto.AddChild(_postura);
		CrearApoyo(esqueleto);
	}

	/// <summary>IK del brazo izquierdo: cada arma se sujeta por un sitio distinto.</summary>
	private void CrearApoyo(Skeleton3D esqueleto)
	{
		string Hueso(string nombre) => esqueleto.FindBone(nombre) >= 0 ? nombre : nombre.Replace('.', '_');
		_apoyo = new Marker3D { Name = "ApoyoIzquierdo" };
		_mano.AddChild(_apoyo);
		var codo = new Marker3D { Name = "CodoIzquierdo", Position = new Vector3(1.2f, 0.6f, 0.2f) };
		esqueleto.AddChild(codo);
		_ik = new TwoBoneIK3D { Name = "BrazoIzquierdo", SettingCount = 1, Active = false };
		esqueleto.AddChild(_ik);
		_ik.SetRootBoneName(0, Hueso("UpperArm.L"));
		_ik.SetMiddleBoneName(0, Hueso("LowerArm.L"));
		_ik.SetEndBoneName(0, Hueso("Fist.L"));
		_ik.SetTargetNode(0, _ik.GetPathTo(_apoyo));
		_ik.SetPoleNode(0, _ik.GetPathTo(codo));
	}

	/// <summary>Añade el arma al inventario (o le rellena el cargador) y la empuña.</summary>
	public void Recoger(Arma arma)
	{
		int i = _inventario.FindIndex(r => r.Arma == arma);
		if (i < 0)
		{
			i = _inventario.Count;
			_inventario.Add(new Ranura { Arma = arma });
		}
		_inventario[i].Balas = arma.Cargador;
		Empunar(i);
	}

	private void Empunar(int indice)
	{
		if (_mano == null || indice < 0 || indice >= _inventario.Count) return;
		_ranura = _inventario[indice];
		_recarga = 0f;
		_enfriamiento = 0.15f;
		_tiempoFogonazo = 0f;
		_fogonazo.Visible = false;

		var arma = _ranura.Arma;
		_modeloArma?.QueueFree();
		_modeloArma = arma.Modelo.Instantiate<Node3D>();
		_modeloArma.Transform = _agarre;
		_mano.AddChild(_modeloArma);
		_boca.Transform = _agarre * new Transform3D(Basis.Identity, arma.Boca);
		_apoyoBase = _agarre * new Transform3D(Basis.Identity, arma.ApoyoIzquierdo);
		_apoyo.Transform = _apoyoBase;
		_ik.Active = arma.ApoyoIzquierdo != Vector3.Zero;
		_alturaArma = (Agarre.Y + arma.Boca.Y) * _modelo.Scale.Y;
		if (arma.Cargador > 0 && _ranura.Balas <= 0) Recargar(); // se guardó vacía
		EmitSignal(SignalName.ArmaCambiada);
	}

	private void Recargar()
	{
		if (_ranura == null || Recargando || _ranura.Balas >= _ranura.Arma.Cargador) return;
		_recarga = _ranura.Arma.TiempoRecarga;
		EmitSignal(SignalName.ArmaCambiada);
	}

	/// <summary>
	/// (andar ↔ correr) x (al frente ↔ de lado), en fase -> ritmo según la velocidad real ->
	/// mezcla con el reposo -> muerte.
	/// </summary>
	private void CrearArbol(AnimationPlayer animador)
	{
		var arbol = new AnimationNodeBlendTree();
		static AnimationNodeAnimation Anim(string nombre) => new() { Animation = nombre };

		var vida = new AnimationNodeTransition { XfadeTime = 0.15f };
		arbol.AddNode("reposo", Anim("Idle_Gun"));
		arbol.AddNode("andar", Anim("Walk_Gun"));
		arbol.AddNode("correr", Anim("Run_Gun"));
		// "Sync": las dos zancadas avanzan a la vez aunque una no pese, y así no se desfasan.
		arbol.AddNode("frente", new AnimationNodeBlend2 { Sync = true });
		arbol.AddNode("andar_lado", Anim("WalkSide_Gun"));
		arbol.AddNode("correr_lado", Anim("RunSide_Gun"));
		arbol.AddNode("lado", new AnimationNodeBlend2 { Sync = true });
		arbol.AddNode("zancada", new AnimationNodeBlend2 { Sync = true });
		arbol.AddNode("ritmo", new AnimationNodeTimeScale());
		arbol.AddNode("mover", new AnimationNodeBlend2 { Sync = true });
		arbol.AddNode("muerte", Anim("Death"));
		arbol.AddNode("vida", vida);
		vida.AddInput("vivo");
		vida.AddInput("muerto");

		arbol.ConnectNode("frente", 0, "andar");
		arbol.ConnectNode("frente", 1, "correr");
		arbol.ConnectNode("lado", 0, "andar_lado");
		arbol.ConnectNode("lado", 1, "correr_lado");
		arbol.ConnectNode("zancada", 0, "frente");
		arbol.ConnectNode("zancada", 1, "lado");
		arbol.ConnectNode("ritmo", 0, "zancada");
		arbol.ConnectNode("mover", 0, "reposo");
		arbol.ConnectNode("mover", 1, "ritmo");
		arbol.ConnectNode("vida", 0, "mover");
		arbol.ConnectNode("vida", 1, "muerte");
		arbol.ConnectNode("output", 0, "vida");

		_arbol = new AnimationTree { Name = "Arbol", TreeRoot = arbol };
		animador.GetParent().AddChild(_arbol);
		_arbol.AnimPlayer = _arbol.GetPathTo(animador);
		_arbol.Active = true;
		_arbol.Set("parameters/vida/transition_request", "vivo");
		_arbol.Set("parameters/ritmo/scale", 1f);
	}

	private static Node3D CrearFogonazo()
	{
		var material = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(1f, 0.8f, 0.3f),
		};
		var raiz = new Node3D { Name = "Fogonazo", Visible = false };
		// Un cono central y cuatro lenguas abiertas, en unidades del modelo.
		for (int i = 0; i < 5; i++)
		{
			float largo = i == 0 ? 0.9f : 0.55f;
			var cono = new CylinderMesh
			{
				TopRadius = 0f, BottomRadius = i == 0 ? 0.2f : 0.11f, Height = largo,
				RadialSegments = 5, Rings = 0, Material = material,
			};
			var eje = new Node3D();
			if (i > 0) eje.Basis = new Basis(Vector3.Back, (i - 1) * Mathf.Pi / 2f) * new Basis(Vector3.Right, 0.7f);
			eje.AddChild(new MeshInstance3D
			{
				Mesh = cono,
				Position = new Vector3(0f, 0f, largo * 0.5f),
				RotationDegrees = new Vector3(90f, 0f, 0f),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
			raiz.AddChild(eje);
		}
		raiz.AddChild(new OmniLight3D
		{
			LightColor = new Color(1f, 0.7f, 0.35f), LightEnergy = 2f, OmniRange = 4f,
			Position = new Vector3(0f, 0f, 0.3f),
		});
		return raiz;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (EstaMuerto || @event is not InputEventKey { Pressed: true, Echo: false } tecla) return;
		switch (tecla.PhysicalKeycode)
		{
			case Key.K: RecibirDanio(25); break; // tecla de prueba
			case Key.R: Recargar(); break;
			case Key.Q when _inventario.Count > 1:
				Empunar((_inventario.IndexOf(_ranura) + 1) % _inventario.Count);
				break;
			case >= Key.Key1 and <= Key.Key9:
				int indice = (int)(tecla.PhysicalKeycode - Key.Key1);
				if (indice < _inventario.Count && _inventario[indice] != _ranura) Empunar(indice);
				break;
		}
	}

	public void RecibirDanio(int cantidad)
	{
		if (EstaMuerto || cantidad <= 0) return;
		Vida = Math.Max(Vida - cantidad, 0);
		EmitSignal(SignalName.VidaCambiada, Vida, VidaMaxima);
		if (!EstaMuerto) return;

		if (_fogonazo != null) _fogonazo.Visible = false;
		if (_ik != null) _ik.Active = false;
		if (_postura != null) _postura.Active = false;
		_arbol.Set("parameters/vida/transition_request", "muerto");
		CreateTween().TweenProperty(_modelo, "position:y", _modelo.Position.Y + AlzadoMuerte, 1.2);
		EmitSignal(SignalName.Muerto);
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		// Se conserva el retraso de hasta un fotograma para no perder cadencia en las armas rápidas.
		_enfriamiento = Math.Max(_enfriamiento - dt, -dt);
		if (_tiempoFogonazo > 0f && (_tiempoFogonazo -= dt) <= 0f && _fogonazo != null)
			_fogonazo.Visible = false;
		if (EstaMuerto) return;

		if (Recargando)
		{
			if ((_recarga -= dt) <= 0f)
			{
				_recarga = 0f;
				_ranura.Balas = _ranura.Arma.Cargador;
				EmitSignal(SignalName.ArmaCambiada);
			}
		}

		Apuntar(dt);
		Animar(dt);
		if (Input.IsMouseButtonPressed(MouseButton.Left) && _ranura != null && _enfriamiento <= 0f && !Recargando)
			Disparar();
		PosarArma(dt);
	}

	/// <summary>
	/// Retroceso y recarga. Al recargar, el arma baja y se ladea mientras la mano izquierda va a por
	/// el cargador; se calcula con la fracción hecha, así que dura lo mismo que "TiempoRecarga".
	/// </summary>
	private void PosarArma(float dt)
	{
		_desdeTiro += dt;
		float punto = _desdeTiro * 24f;
		int i = (int)punto;
		float golpe = i >= CurvaTiro.Length - 1 ? 0f : Mathf.Lerp(CurvaTiro[i], CurvaTiro[i + 1], punto - i);
		if (_postura != null) _postura.Retroceso = Mathf.DegToRad(Retroceso) * golpe;
		if (_modeloArma == null) return;

		float hecho = Recargando ? 1f - _recarga / _ranura.Arma.TiempoRecarga : 1f;
		// Entra y sale en el primer y último quinto.
		float peso = Mathf.SmoothStep(0f, 1f, Math.Clamp(Math.Min(hecho, 1f - hecho) * 5f, 0f, 1f));
		var ladeo = new Transform3D(Basis.FromEuler(new Vector3(0.75f, 0f, 0.6f) * peso), Vector3.Zero);
		_modeloArma.Transform = _agarre * ladeo.TranslatedLocal(new Vector3(0f, 0f, -0.1f * golpe));

		float tiron = MathF.Sin(Mathf.Pi * Math.Clamp((hecho - 0.2f) / 0.6f, 0f, 1f));
		var cargador = _agarre * new Transform3D(Basis.Identity, new Vector3(0.12f, -0.15f - 0.35f * tiron, 0.2f));
		_apoyo.Transform = _apoyoBase.InterpolateWith(cargador, peso);
	}

	private void Apuntar(float dt)
	{
		var camara = GetViewport().GetCamera3D();
		if (camara == null) return;
		var raton = GetViewport().GetMousePosition();
		// Plano a la altura del arma: el disparo pasa por debajo del cursor.
		var plano = new Plane(Vector3.Up, GlobalPosition.Y + _alturaArma);
		if (plano.IntersectsRay(camara.ProjectRayOrigin(raton), camara.ProjectRayNormal(raton)) is not { } punto)
			return;
		var hacia = punto - GlobalPosition;
		if (new Vector2(hacia.X, hacia.Z).LengthSquared() < 0.04f) return;
		float yaw = Mathf.Atan2(hacia.X, hacia.Z);
		var giro = _modelo.Rotation;
		giro.Y = Mathf.LerpAngle(giro.Y, yaw, 1f - MathF.Exp(-RapidezGiro * dt));
		_modelo.Rotation = giro;
	}

	private void Disparar()
	{
		var arma = _ranura.Arma;
		_enfriamiento += 1f / arma.Cadencia;
		_desdeTiro = 0f;
		// En las armas rápidas el fogonazo parpadea en vez de quedarse fijo.
		_tiempoFogonazo = Math.Min(DuracionFogonazo, 0.6f / arma.Cadencia);
		_fogonazo.Visible = true;
		_fogonazo.Rotation = new Vector3(0f, 0f, GD.Randf() * Mathf.Tau);
		// El daño lo aplica DisparoArma al escuchar esta señal.
		EmitSignal(SignalName.Disparo, _boca.GlobalPosition, _modelo.GlobalBasis.Z.Normalized());
		if (arma.Cargador <= 0) return;
		_ranura.Balas--;
		if (_ranura.Balas <= 0) Recargar();
		else EmitSignal(SignalName.ArmaCambiada);
	}

	public override void _PhysicsProcess(double delta)
	{
		var entrada = Vector2.Zero;
		if (!EstaMuerto)
		{
			if (Input.IsPhysicalKeyPressed(Key.A)) entrada.X -= 1;
			if (Input.IsPhysicalKeyPressed(Key.D)) entrada.X += 1;
			if (Input.IsPhysicalKeyPressed(Key.W)) entrada.Y -= 1;
			if (Input.IsPhysicalKeyPressed(Key.S)) entrada.Y += 1;
			entrada = entrada.Normalized();
		}

		float giro = GetViewport().GetCamera3D()?.GlobalRotation.Y ?? 0f;
		var direccion = new Vector3(entrada.X, 0f, entrada.Y).Rotated(Vector3.Up, giro);
		float rapidez = Input.IsPhysicalKeyPressed(Key.Shift) ? VelocidadCorrer : Velocidad;

		if (direccion != Vector3.Zero && ZombiDelante(direccion)) rapidez *= PasoEntreZombis;

		float cambio = (direccion != Vector3.Zero ? Aceleracion : Frenado) * (float)delta;
		var v = new Vector3(Velocity.X, 0f, Velocity.Z).MoveToward(direccion * rapidez, cambio);
		v.Y = IsOnFloor() ? 0f : Velocity.Y + GetGravity().Y * (float)delta;
		Velocity = v;
		MoveAndSlide();
	}

	/// <summary>
	/// Los zombis no bloquean al jugador (son ellos los que se apartan), solo lo frenan mientras
	/// empuja contra alguno.
	/// </summary>
	private bool ZombiDelante(Vector3 direccion)
	{
		var consulta = new PhysicsShapeQueryParameters3D
		{
			Shape = _roce,
			Transform = new Transform3D(Basis.Identity, GlobalPosition + Vector3.Up * 0.9f),
			CollisionMask = Zombi.CapaZombis,
		};
		foreach (var choque in GetWorld3D().DirectSpaceState.IntersectShape(consulta, 8))
			if (choque["collider"].AsGodotObject() is Zombi z && (z.GlobalPosition - GlobalPosition).Dot(direccion) > 0f)
				return true;
		return false;
	}

	/// <summary>
	/// Todo sale de la velocidad real (no de las teclas): mezcla, ritmo de las piernas y hacia dónde
	/// miran. Así no patinan al arrancar, al rozar un tronco o al moverse de lado.
	/// </summary>
	private void Animar(float dt)
	{
		var real = GetRealVelocity();
		var plana = new Vector2(real.X, real.Z);
		float avance = plana.Length();
		float suave = 1f - MathF.Exp(-SuavidadAnimacion * dt);

		_mezclaMover = Mathf.Lerp(_mezclaMover, Math.Clamp(avance / (Velocidad * 0.6f), 0f, 1f), suave);
		_mezclaCorrer = Mathf.Lerp(_mezclaCorrer,
			Math.Clamp((avance - Velocidad) / Math.Max(VelocidadCorrer - Velocidad, 0.1f), 0f, 1f), suave);

		float piernas = 0f;
		if (avance > 0.2f)
		{
			float rumbo = Mathf.Wrap(Mathf.Atan2(plana.X, plana.Y) - _modelo.Rotation.Y, -Mathf.Pi, Mathf.Pi);
			// Solo se cambia de marcha al pasarse con holgura, para que no dude. El paso lateral se
			// reserva para ir casi de lado: en las diagonales se camina recto.
			bool deLado = _marcha >= 2;
			float desvio = MathF.Abs(Mathf.AngleDifference(RumboMarcha[_marcha], rumbo));
			if (desvio > Mathf.DegToRad(deLado ? 40f : 53f))
			{
				bool porDelante = MathF.Abs(rumbo) <= Mathf.Pi / 2f;
				if (deLado) _marcha = porDelante ? 0 : 1;
				else if (MathF.Abs(MathF.Abs(rumbo) - Mathf.Pi / 2f) < Mathf.DegToRad(40f)) _marcha = rumbo > 0f ? 2 : 3;
				else _marcha = porDelante ? 0 : 1;
			}
			// Las piernas solo corrigen lo que falta desde esa marcha (unos 50° como mucho).
			piernas = Mathf.AngleDifference(RumboMarcha[_marcha], rumbo);
		}
		_mezclaLado = Mathf.Lerp(_mezclaLado, _marcha >= 2 ? 1f : 0f, suave);
		_giroPiernas = Mathf.Lerp(_giroPiernas, piernas, suave);
		if (_postura != null) _postura.GiroPiernas = _giroPiernas;

		// Con la mezcla a medias el paso es más corto, así que hay que darlo más deprisa.
		float zancada = Mathf.Lerp(
			Mathf.Lerp(ZancadaCaminar, ZancadaCorrer, _mezclaCorrer),
			Mathf.Lerp(ZancadaLado, ZancadaCorrerLado, _mezclaCorrer), _mezclaLado) * Math.Max(_mezclaMover, 0.6f);
		float ritmo = Math.Min(avance / zancada, 4.5f); // ciclos de 1 s, así que son ciclos por segundo
		_arbol.Set("parameters/mover/blend_amount", _mezclaMover);
		_arbol.Set("parameters/frente/blend_amount", _mezclaCorrer);
		_arbol.Set("parameters/lado/blend_amount", _mezclaCorrer);
		_arbol.Set("parameters/zancada/blend_amount", _mezclaLado);
		_arbol.Set("parameters/ritmo/scale", SentidoMarcha[_marcha] * ritmo);
	}
}
