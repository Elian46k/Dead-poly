# Genera las animaciones con escopeta y exporta los .glb. Trabaja sobre las copias de art/.
#   blender -b --disable-autoexec --python art/construir.py
import bpy, math, os
from mathutils import Vector, Matrix

ART = os.path.dirname(os.path.abspath(__file__))
MODELOS = os.path.join(ART, "..", "assets", "models")
PREFIJO = "CharacterArmature|CharacterArmature|"

# Pose de apuntado, en unidades del modelo (Z arriba, el frente es -Y).
LARGO_ARMA = 1.45                              # 0.80 m con el soldado a 1.80 m
EMPUNADURA = Vector((-0.20, -0.34, -0.02))     # mano derecha, relativa al pecho
CORREDERA = 0.62                               # distancia a la mano izquierda
GIRO_TORSO = -35.0                             # adelanta el hombro izquierdo

SUPERIOR = ["Abdomen", "Torso", "Neck", "Head", "Shoulder.L", "UpperArm.L", "LowerArm.L",
            "Fist.L", "Shoulder.R", "UpperArm.R", "LowerArm.R", "Fist.R"]

bpy.ops.wm.open_mainfile(filepath=os.path.join(ART, "soldado_copia.blend"))
escena = bpy.context.scene
arm = bpy.data.objects["CharacterArmature"]
ad = arm.animation_data
huesos = arm.pose.bones


def actualizar():
    bpy.context.view_layer.update()


def bases(accion, frame):
    ad.action = bpy.data.actions[PREFIJO + accion]
    escena.frame_set(frame)
    return {b.name: b.matrix_basis.copy() for b in huesos}


def girar(nombre, rot):
    """Orienta el hueso: rotación 'rot' (espacio armadura) aplicada a su reposo."""
    pb = huesos[nombre]
    m = (rot @ pb.bone.matrix_local.to_3x3()).to_4x4()
    m.translation = pb.head.copy()
    pb.matrix = m
    actualizar()


def apuntar(nombre, direccion, torsion=0.0):
    pb = huesos[nombre]
    reposo = pb.bone.matrix_local.to_3x3()
    d = direccion.normalized()
    q = reposo.col[1].rotation_difference(d)
    girar(nombre, Matrix.Rotation(torsion, 3, d) @ q.to_matrix())


def brazo(lado, mano, dir_puno, codo, torsion, ladeo=None):
    """IK analítica de dos huesos hasta dejar el centro del puño en 'mano'.

    'ladeo' gira el puño ya orientado: como el arma cuelga rígida del derecho, así la sigue exacta."""
    ladeo = ladeo or Matrix.Identity(3)
    dir_puno = dir_puno.normalized()
    muneca = mano - (ladeo @ dir_puno) * 0.14
    hombro = huesos["UpperArm." + lado].head.copy()
    l1 = huesos["UpperArm." + lado].bone.length
    l2 = huesos["LowerArm." + lado].bone.length
    v = muneca - hombro
    dist = min(v.length, (l1 + l2) * 0.999)
    if v.length > l1 + l2 * 1.05:
        print("AVISO brazo", lado, "no alcanza:", round(v.length - l1 - l2, 3))
    eje = v.normalized()
    a = (l1 * l1 - l2 * l2 + dist * dist) / (2 * dist)
    alto = math.sqrt(max(l1 * l1 - a * a, 0.0))
    polo = codo - eje * codo.dot(eje)
    pos_codo = hombro + eje * a + polo.normalized() * alto
    apuntar("UpperArm." + lado, pos_codo - hombro)
    apuntar("LowerArm." + lado, muneca - huesos["LowerArm." + lado].head)
    puno = huesos["Fist." + lado]
    q = puno.bone.matrix_local.to_3x3().col[1].rotation_difference(dir_puno)
    girar("Fist." + lado, ladeo @ Matrix.Rotation(torsion, 3, dir_puno) @ q.to_matrix())


def rot(grados, eje):
    return Matrix.Rotation(math.radians(grados), 3, eje)


def postura(base, inclinacion, arma_pos=Vector((0, 0, 0))):
    """Aplica piernas de 'base' y coloca el tronco y los brazos con el arma.

    inclinacion: + hacia delante. El tronco va firme, sin torsión ni alabeo. arma_pos desplaza el
    arma y arrastra a las dos manos a la vez para que no se suelten."""
    ad.action = None
    for b in huesos:
        b.matrix_basis = base[b.name]
    for n in SUPERIOR:
        huesos[n].matrix_basis = Matrix.Identity(4)
    actualizar()
    yaw = GIRO_TORSO
    girar("Abdomen", rot(yaw * 0.4, "Z") @ rot(inclinacion * 0.6, "X"))
    girar("Torso", rot(inclinacion, "X") @ rot(yaw, "Z"))
    # Cuello y cabeza compensan: la mirada se queda al frente.
    girar("Neck", rot(inclinacion * 0.4, "X") @ rot(GIRO_TORSO * 0.3, "Z"))
    girar("Head", rot(inclinacion * 0.15, "X"))

    pecho = huesos["Torso"].head.copy()
    ladeo = Matrix.Identity(3)
    direccion = Vector((0.0, -1.0, 0.0))
    empunadura = pecho + EMPUNADURA + arma_pos
    corredera = empunadura + direccion * CORREDERA + Vector((0.0, 0.0, -0.03))
    brazo("R", empunadura, Vector((0.25, -1.0, -0.25)), Vector((-1, 0.4, -0.7)), math.radians(90), ladeo)
    brazo("L", corredera + Vector((0.05, 0, -0.04)), Vector((-0.75, -0.6, 0.1)), Vector((0.8, 0.2, -1)), math.radians(-60))
    return empunadura, direccion


def crear(nombre, frames, pose_de_frame):
    poses = []
    for f in frames:
        pose_de_frame(f)
        poses.append({b.name: b.matrix_basis.copy() for b in huesos})
    accion = bpy.data.actions.new(nombre)
    accion.use_fake_user = True
    ad.action = accion
    previos = {}
    for f, pose in zip(frames, poses):
        for b in huesos:
            loc, q, esc = pose[b.name].decompose()
            if b.name in previos:
                q.make_compatible(previos[b.name])
            previos[b.name] = q
            b.rotation_mode = "QUATERNION"
            b.location, b.rotation_quaternion, b.scale = loc, q, esc
            for ruta in ("location", "rotation_quaternion", "scale"):
                b.keyframe_insert(ruta, frame=f)
    ad.action = None


# ------------------------------------------------------------------ Zancada
# Los ciclos de andar y correr duran lo mismo (1 s) y van en fase, así se pueden mezclar.
# Mientras un pie apoya, retrocede a velocidad constante: "zancada / apoyo" es justo lo que avanza
# el cuerpo en un ciclo (ver ZancadaCaminar y ZancadaCorrer en Jugador.cs), y así no patina.
CUADROS = 24
# La cadera ni gira ni se ladea: lo único que se mueve en ella es un leve bote vertical.
ANDAR = dict(zancada=0.80, apoyo=0.40, alza=0.20, hundido=0.095, bote=0.012, inclinacion=8.0,
             arma_bote=0.006, punta=20.0)
CORRER = dict(zancada=0.85, apoyo=0.24, alza=0.40, hundido=0.12, bote=0.025, inclinacion=22.0,
              arma_bote=0.014, punta=35.0)
# Paso lateral: saltitos cortos con los pies abiertos ("centro"), que se acercan pero no se cruzan.
LADO_ANDAR = dict(zancada=0.50, apoyo=0.24, alza=0.15, hundido=0.095, bote=0.012, inclinacion=8.0,
                  arma_bote=0.006, punta=0.0, centro=0.36)
LADO_CORRER = dict(zancada=0.56, apoyo=0.18, alza=0.24, hundido=0.12, bote=0.022, inclinacion=14.0,
                   arma_bote=0.012, punta=0.0, centro=0.38)
LARGO_ESCALA = 0.5481  # metros por unidad del modelo


def reposo(nombre):
    return huesos[nombre].bone.head_local.copy()


def colocar(nombre, posicion, giro=None):
    pb = huesos[nombre]
    m = ((giro or Matrix.Identity(3)) @ pb.bone.matrix_local.to_3x3()).to_4x4()
    m.translation = posicion
    pb.matrix = m
    actualizar()


def pierna(lado, tobillo):
    """IK de cadera a tobillo, con la rodilla hacia delante."""
    muslo, espinilla = "UpperLeg." + lado, "LowerLeg." + lado
    v1 = reposo(espinilla) - reposo(muslo)
    v2 = reposo("Foot." + lado) - reposo(espinilla)
    l1, l2 = v1.length, v2.length
    cadera = huesos[muslo].head.copy()
    v = tobillo - cadera
    dist = min(v.length, (l1 + l2) * 0.999)
    eje = v.normalized()
    a = (l1 * l1 - l2 * l2 + dist * dist) / (2 * dist)
    alto = math.sqrt(max(l1 * l1 - a * a, 0.0))
    polo = Vector((0.0, -1.0, 0.0))
    polo -= eje * polo.dot(eje)
    rodilla = cadera + eje * a + polo.normalized() * alto
    girar(muslo, v1.rotation_difference(rodilla - cadera).to_matrix())
    girar(espinilla, v2.rotation_difference(cadera + eje * dist - rodilla).to_matrix())
    return cadera + eje * dist, v.length - (l1 + l2)


def trayectoria(p, fase):
    """Tobillo (avance en -Y, altura) y cabeceo del pie en la fase 0..1 de su ciclo."""
    z, d, medio = reposo("Foot.L").z, p["apoyo"], p["zancada"] / 2
    if fase < d:
        return -medio + p["zancada"] * fase / d, z, 0.0
    u = (fase - d) / (1 - d)
    u2, u3 = u * u, u * u * u
    pendiente = p["zancada"] * (1 - d) / d * 0.3
    y = (2 * u3 - 3 * u2 + 1) * medio + (u3 - 2 * u2 + u) * pendiente \
        + (-2 * u3 + 3 * u2) * -medio + (u3 - u2) * pendiente
    return y, z + p["alza"] * math.sin(math.pi * u ** 0.85), p["punta"] * math.sin(2 * math.pi * u)


def plantar(hundido, pies):
    """Cadera quieta y de frente, y las piernas hasta cada pie (avance, altura, cabeceo, lado).

    Sin "lado", cada pie va justo bajo su cadera y solo se mueve adelante y atrás."""
    ad.action = None
    for b in huesos:
        b.matrix_basis = quieto[b.name]
    huesos["Hips"].matrix_basis = Matrix.Identity(4)
    actualizar()
    colocar("Body", reposo("Body") + Vector((0.0, 0.0, -hundido)))
    for lado, pie in zip("LR", pies):
        y, z, punta = pie[:3]
        x = pie[3] if len(pie) > 3 else reposo("UpperLeg." + lado).x
        tobillo = Vector((x, y + reposo("Foot." + lado).y, z))
        llega, falta = pierna(lado, tobillo)
        if falta > 0.005:
            print("AVISO pierna", lado, "no alcanza:", round(falta, 3))
        colocar("Foot." + lado, llega, rot(punta, "X"))
    return {b.name: b.matrix_basis.copy() for b in huesos}


def zancada(p, cuadro):
    fase = cuadro / CUADROS % 1.0
    bote = -math.cos(4 * math.pi * (fase - p["apoyo"] / 2))    # abajo a medio apoyo
    base = plantar(p["hundido"] - p["bote"] * bote,
                   [trayectoria(p, fase), trayectoria(p, (fase + 0.5) % 1.0)])
    rebote = -math.cos(4 * math.pi * (fase - p["apoyo"] / 2 - 0.08))  # el arma va algo retrasada
    postura(base, p["inclinacion"], Vector((0.0, 0.0, p["arma_bote"] * rebote)))


def paso_lateral(p, cuadro):
    """Avanza hacia +X (la izquierda del soldado); hacia la derecha se reproduce al revés."""
    fase = cuadro / CUADROS % 1.0
    bote = -math.cos(4 * math.pi * (fase - p["apoyo"] / 2))
    pies = []
    for signo, desfase in ((1, 0.0), (-1, 0.5)):
        # La misma trayectoria que al andar, pero de lado en vez de adelante.
        recorrido, z, _ = trayectoria(p, (fase + desfase) % 1.0)
        pies.append((0.0, z, 0.0, signo * p["centro"] - recorrido))
    base = plantar(p["hundido"] - p["bote"] * bote, pies)
    postura(base, p["inclinacion"], Vector((0.0, 0.0, p["arma_bote"] * bote)))
    return pies[0][3] - pies[1][3]


def respirar(f):
    aire = math.sin(2 * math.pi * (f - ini) / (fin - ini))
    postura(parado, 3 + 1.0 * aire, Vector((0.0, 0.0, 0.01 * aire)))


ini, fin = map(int, bpy.data.actions[PREFIJO + "Idle"].frame_range)
quieto = bases("Idle", ini)
# El reposo usa las mismas piernas que la zancada, para que al fundirlos nada se desplace de lado.
parado = plantar(0.04, [(0.0, reposo("Foot.L").z, 0.0)] * 2)
crear("Idle_Gun", list(range(ini, fin + 1)), respirar)
for nombre, p in (("Walk_Gun", ANDAR), ("Run_Gun", CORRER)):
    crear(nombre, list(range(CUADROS + 1)), lambda f, p=p: zancada(p, f))
    print("ZANCADA", nombre, round(p["zancada"] / p["apoyo"] * LARGO_ESCALA, 3), "m por ciclo")
for nombre, p in (("WalkSide_Gun", LADO_ANDAR), ("RunSide_Gun", LADO_CORRER)):
    separacion = []
    crear(nombre, list(range(CUADROS + 1)), lambda f, p=p: separacion.append(paso_lateral(p, f)))
    print("ZANCADA", nombre, round(p["zancada"] / p["apoyo"] * LARGO_ESCALA, 3), "m por ciclo")
    print("SEPARACION", nombre, round(min(separacion) * LARGO_ESCALA, 3), "m minima entre pies")

# Punto de agarre de la pose de reposo, ya en coordenadas de Godot (x, z, -y).
emp, _ = postura(parado, 3)
print("AGARRE_GODOT", emp.x, emp.z, -emp.y)

# La muerte es la original; solo se le acorta el nombre.
bpy.data.actions[PREFIJO + "Death"].name = "Death"
usar = {"Idle_Gun", "Walk_Gun", "Run_Gun", "WalkSide_Gun", "RunSide_Gun", "Death"}

# La pelvis venía pesada en parte a los muslos y se ladeaba con cada paso: por encima de la
# ingle esos pesos pasan a "Body", que no gira.
malla = bpy.data.objects["Body"]
grupos = {g.name: g for g in malla.vertex_groups}
a_armadura = arm.matrix_world.inverted() @ malla.matrix_world
for v in malla.data.vertices:
    quitar = min(max(((a_armadura @ v.co).z - 0.70) / 0.20, 0.0), 1.0)
    for nombre in ("UpperLeg.L", "UpperLeg.R"):
        peso = next((g.weight for g in v.groups if g.group == grupos[nombre].index), 0.0)
        if peso * quitar > 0.0:
            grupos[nombre].add([v.index], peso * (1 - quitar), "REPLACE")
            grupos["Body"].add([v.index], peso * quitar, "ADD")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ART, "soldado_rig.blend"), copy=True)
for a in list(bpy.data.actions):
    if a.name not in usar:
        bpy.data.actions.remove(a)
ad.action = None
for b in huesos:
    b.matrix_basis = Matrix.Identity(4)
bpy.ops.export_scene.gltf(filepath=os.path.join(MODELOS, "soldado.glb"), export_format="GLB",
                          export_animation_mode="ACTIONS", export_force_sampling=True)

# --- Escopeta: origen en la empuñadura, boca hacia -Y, tamaño final ---
bpy.ops.wm.open_mainfile(filepath=os.path.join(ART, "escopeta_copia.blend"))
arma = bpy.data.objects["weapon_shotgun_a_weapon_shotgun_a_0"]
mundo = arma.matrix_world.copy()
largo = max((mundo @ v.co).y for v in arma.data.vertices) - min((mundo @ v.co).y for v in arma.data.vertices)
k = LARGO_ARMA / largo
arma.data.transform(Matrix.Scale(k, 4) @ Matrix.Translation((0, -3.9, -1.0)) @ mundo)
arma.matrix_world = Matrix.Identity(4)
arma.name = "Escopeta"
for o in list(bpy.data.objects):
    if o != arma:
        bpy.data.objects.remove(o)
punta = min(v.co.y for v in arma.data.vertices)
canon = [v.co for v in arma.data.vertices if v.co.y < punta + 0.05]
print("BOCA_GODOT", 0.0, (max(c.z for c in canon) + min(c.z for c in canon)) / 2, -punta)
bpy.ops.export_scene.gltf(filepath=os.path.join(MODELOS, "escopeta.glb"), export_format="GLB",
                          export_animations=False)
