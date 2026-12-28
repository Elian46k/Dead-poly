using System;
using Godot;

namespace DeadPoly;

/// <summary>Soldado: WASD, Shift para correr, apunta con el ratón, dispara con clic izquierdo.</summary>
[GlobalClass]
public partial class Jugador : CharacterBody3D
{
	[Signal] public delegate void VidaCambiadaEventHandler(int vida, int maxima);
	[Signal] public delegate void DisparoEventHandler(Vector3 origen, Vector3 direccion);
	[Signal] public delegate void MuertoEventHandler();

	[ExportGroup("Movimiento")]
	[Export] public float Velocidad { get; set; } = 2.5f;
	[Export] public float VelocidadCorrer { get; set; } = 5f;
	[Export] public float RapidezGiro { get; set; } = 18f;
	/// <summary>Acelera las piernas para que no patinen.</summary>
	[Export] public float RitmoCaminar { get; set; } = 2f;
	[Export] public float RitmoCorrer { get; set; } = 2f;

	[ExportGroup("Arma")]
	/// <summary>Escena con el origen en la empuñadura y el cañón hacia +Z.</summary>
	[Export] public PackedScene ArmaInicial { get; set; }
	[Export] public string HuesoMano { get; set; } = "Fist.R";
	/// <summary>Empuñadura en la pose de apuntado, en unidades del modelo (ver art/construir.py).</summary>
	[Export] public Vector3 Agarre { get; set; } = new(-0.208f, 1.485f, 0.393f);
	[Export] public Vector3 Boca { get; set; } = new(0f, 0.119f, 0.999f);
	/// <summary>Disparos por segundo.</summary>
	[Export(PropertyHint.Range, "0.2,10,0.1")] public float Cadencia { get; set; } = 1.3f;
	[Export] public float DuracionFogonazo { get; set; } = 0.07f;

	[ExportGroup("Vida")]
	[Export] public int VidaMaxima { get; set; } = 100;

	/// <summary>La animación original acaba algo hundida; se sube el modelo al caer.</summary>
	[Export] public float AlzadoMuerte { get; set; } = 0.1f;

	public int Vida { get; private set; }
	public bool EstaMuerto => Vida <= 0;

	private static readonly string[] HuesosSuperiores =
	{
		"Abdomen", "Torso", "Neck", "Head", "Shoulder.L", "UpperArm.L", "LowerArm.L", "Fist.L",
		"Shoulder.R", "UpperArm.R", "LowerArm.R", "Fist.R",
	};

	private Node3D _modelo;
	private AnimationTree _arbol;
	private Node3D _boca;
	private Node3D _fogonazo;
	private float _enfriamiento, _tiempoFogonazo;
	private float _alturaArma = 0.85f;
	private string _estado = "quieto";

	public override void _Ready()
	{
		Vida = VidaMaxima;
		_modelo = GetNode<Node3D>("Modelo");
		var animador = (AnimationPlayer)_modelo.FindChild("AnimationPlayer", true, false);
		var esqueleto = (Skeleton3D)_modelo.FindChild("Skeleton3D", true, false);

		foreach (var nombre in new[] { "Idle_Gun", "Walk_Gun", "Run_Gun" })
			animador.GetAnimation(nombre).LoopMode = Animation.LoopModeEnum.Linear;

		Equipar(animador, esqueleto);
		CrearArbol(animador);
	}

	private void Equipar(AnimationPlayer animador, Skeleton3D esqueleto)
	{
		if (ArmaInicial == null) return;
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

		var mano = new BoneAttachment3D { Name = "ManoArma", BoneName = esqueleto.GetBoneName(hueso) };
		esqueleto.AddChild(mano);
		var arma = ArmaInicial.Instantiate<Node3D>();
		arma.Transform = esqueleto.GetBoneGlobalPose(hueso).AffineInverse() * new Transform3D(Basis.Identity, Agarre);
		mano.AddChild(arma);

		_boca = new Marker3D { Name = "Boca", Position = Boca };
		arma.AddChild(_boca);
		_fogonazo = CrearFogonazo();
		_boca.AddChild(_fogonazo);
		_alturaArma = (Agarre.Y + Boca.Y) * _modelo.Scale.Y;
		animador.Stop();
	}

	/// <summary>Estado (quieto/caminar/correr) -> ritmo -> disparo (solo tronco) -> muerte.</summary>
	private void CrearArbol(AnimationPlayer animador)
	{
		var arbol = new AnimationNodeBlendTree();
		static AnimationNodeAnimation Anim(string nombre) => new() { Animation = nombre };

		var estado = new AnimationNodeTransition { XfadeTime = 0.15f };
		var vida = new AnimationNodeTransition { XfadeTime = 0.15f };
		string[] estados = { "quieto", "caminar", "correr" };
		string[] animaciones = { "Idle_Gun", "Walk_Gun", "Run_Gun" };
		arbol.AddNode("estado", estado);
		for (int i = 0; i < estados.Length; i++)
		{
			estado.AddInput(estados[i]);
			arbol.AddNode(estados[i], Anim(animaciones[i]));
			arbol.ConnectNode("estado", i, estados[i]);
		}

		var disparo = new AnimationNodeOneShot { FadeInTime = 0.02f, FadeOutTime = 0.08f, FilterEnabled = true };
		var tiro = animador.GetAnimation("Shoot_Gun");
		for (int i = 0; i < tiro.GetTrackCount(); i++)
		{
			var ruta = tiro.TrackGetPath(i);
			var hueso = ruta.GetConcatenatedSubNames().ToString();
			if (Array.Exists(HuesosSuperiores, h => h == hueso || h.Replace('.', '_') == hueso))
				disparo.SetFilterPath(ruta, true);
		}

		arbol.AddNode("ritmo", new AnimationNodeTimeScale());
		arbol.AddNode("tiro", Anim("Shoot_Gun"));
		arbol.AddNode("disparo", disparo);
		arbol.AddNode("muerte", Anim("Death"));
		arbol.AddNode("vida", vida);
		vida.AddInput("vivo");
		vida.AddInput("muerto");

		arbol.ConnectNode("ritmo", 0, "estado");
		arbol.ConnectNode("disparo", 0, "ritmo");
		arbol.ConnectNode("disparo", 1, "tiro");
		arbol.ConnectNode("vida", 0, "disparo");
		arbol.ConnectNode("vida", 1, "muerte");
		arbol.ConnectNode("output", 0, "vida");

		_arbol = new AnimationTree { Name = "Arbol", TreeRoot = arbol };
		animador.GetParent().AddChild(_arbol);
		_arbol.AnimPlayer = _arbol.GetPathTo(animador);
		_arbol.Active = true;
		_arbol.Set("parameters/estado/transition_request", "quieto");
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
		// Tecla de prueba.
		if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.K })
			RecibirDanio(25);
	}

	public void RecibirDanio(int cantidad)
	{
		if (EstaMuerto || cantidad <= 0) return;
		Vida = Math.Max(Vida - cantidad, 0);
		EmitSignal(SignalName.VidaCambiada, Vida, VidaMaxima);
		if (!EstaMuerto) return;

		if (_fogonazo != null) _fogonazo.Visible = false;
		_arbol.Set("parameters/disparo/request", (int)AnimationNodeOneShot.OneShotRequest.Abort);
		_arbol.Set("parameters/ritmo/scale", 1f);
		_arbol.Set("parameters/vida/transition_request", "muerto");
		CreateTween().TweenProperty(_modelo, "position:y", _modelo.Position.Y + AlzadoMuerte, 1.2);
		EmitSignal(SignalName.Muerto);
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_enfriamiento = Math.Max(_enfriamiento - dt, 0f);
		if (_tiempoFogonazo > 0f && (_tiempoFogonazo -= dt) <= 0f && _fogonazo != null)
			_fogonazo.Visible = false;
		if (EstaMuerto) return;

		Apuntar(dt);
		if (Input.IsMouseButtonPressed(MouseButton.Left) && _enfriamiento <= 0f)
			Disparar();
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
		_enfriamiento = 1f / Cadencia;
		_arbol.Set("parameters/disparo/request", (int)AnimationNodeOneShot.OneShotRequest.Fire);
		if (_boca == null) return;
		_tiempoFogonazo = DuracionFogonazo;
		_fogonazo.Visible = true;
		_fogonazo.Rotation = new Vector3(0f, 0f, GD.Randf() * Mathf.Tau);
		// Aún no hay proyectiles ni daño: otros sistemas pueden escuchar esta señal.
		EmitSignal(SignalName.Disparo, _boca.GlobalPosition, _modelo.GlobalBasis.Z.Normalized());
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
		bool corriendo = Input.IsPhysicalKeyPressed(Key.Shift);
		float rapidez = corriendo ? VelocidadCorrer : Velocidad;

		var v = direccion * rapidez;
		v.Y = IsOnFloor() ? 0f : Velocity.Y + GetGravity().Y * (float)delta;
		Velocity = v;
		MoveAndSlide();

		if (!EstaMuerto) Animar(direccion, corriendo);
	}

	private void Animar(Vector3 direccion, bool corriendo)
	{
		bool moviendo = direccion != Vector3.Zero;
		string estado = !moviendo ? "quieto" : corriendo ? "correr" : "caminar";
		if (estado != _estado)
		{
			_estado = estado;
			_arbol.Set("parameters/estado/transition_request", estado);
		}
		float ritmo = !moviendo ? 1f : corriendo ? RitmoCorrer : RitmoCaminar;
		// Andando hacia atrás respecto a donde apunta, las piernas van al revés.
		if (moviendo && direccion.Dot(_modelo.GlobalBasis.Z.Normalized()) < -0.3f) ritmo = -ritmo;
		_arbol.Set("parameters/ritmo/scale", ritmo);
	}
}
