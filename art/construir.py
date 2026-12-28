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


def brazo(lado, mano, dir_puno, codo, torsion):
    """IK analítica de dos huesos hasta dejar el centro del puño en 'mano'."""
    dir_puno = dir_puno.normalized()
    muneca = mano - dir_puno * 0.14
    hombro = huesos["UpperArm." + lado].head.copy()
    l1 = huesos["UpperArm." + lado].bone.length
    l2 = huesos["LowerArm." + lado].bone.length
    v = muneca - hombro
    dist = min(v.length, (l1 + l2) * 0.999)
    if v.length > l1 + l2:
        print("AVISO brazo", lado, "no alcanza:", round(v.length - l1 - l2, 3))
    eje = v.normalized()
    a = (l1 * l1 - l2 * l2 + dist * dist) / (2 * dist)
    alto = math.sqrt(max(l1 * l1 - a * a, 0.0))
    polo = codo - eje * codo.dot(eje)
    pos_codo = hombro + eje * a + polo.normalized() * alto
    apuntar("UpperArm." + lado, pos_codo - hombro)
    apuntar("LowerArm." + lado, muneca - huesos["LowerArm." + lado].head)
    apuntar("Fist." + lado, dir_puno, torsion)


def postura(base, inclinacion, retroceso=0.0):
    """Aplica piernas de 'base' y coloca el tronco y los brazos con el arma."""
    ad.action = None
    for b in huesos:
        b.matrix_basis = base[b.name]
    for n in SUPERIOR:
        huesos[n].matrix_basis = Matrix.Identity(4)
    actualizar()
    inc = math.radians(inclinacion - 7.0 * retroceso)
    cabeceo = Matrix.Rotation(inc, 3, "X")          # + inclina hacia delante (-Y)
    yaw = math.radians(GIRO_TORSO)
    girar("Abdomen", Matrix.Rotation(yaw * 0.4, 3, "Z") @ Matrix.Rotation(inc * 0.6, 3, "X"))
    girar("Torso", cabeceo @ Matrix.Rotation(yaw, 3, "Z"))
    girar("Neck", Matrix.Rotation(inc * 0.4, 3, "X") @ Matrix.Rotation(yaw * 0.3, 3, "Z"))
    girar("Head", Matrix.Rotation(inc * 0.3, 3, "X"))

    pecho = huesos["Torso"].head.copy()
    sube = math.radians(16.0 * retroceso)
    direccion = Vector((0.0, -math.cos(sube), math.sin(sube)))
    empunadura = pecho + EMPUNADURA + Vector((0.0, 0.13 * retroceso, 0.04 * retroceso))
    corredera = empunadura + direccion * CORREDERA + Vector((0.0, 0.0, -0.03))
    brazo("R", empunadura, direccion + Vector((0.25, 0, -0.25)), Vector((-1, 0.4, -0.7)), math.radians(90))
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
            loc, rot, esc = pose[b.name].decompose()
            if b.name in previos:
                rot.make_compatible(previos[b.name])
            previos[b.name] = rot
            b.rotation_mode = "QUATERNION"
            b.location, b.rotation_quaternion, b.scale = loc, rot, esc
            for ruta in ("location", "rotation_quaternion", "scale"):
                b.keyframe_insert(ruta, frame=f)
    ad.action = None


def locomocion(origen, inclinacion):
    ini, fin = map(int, bpy.data.actions[PREFIJO + origen].frame_range)
    fuente = {f: bases(origen, f) for f in range(ini, fin + 1)}
    crear(origen + "_Gun", list(fuente), lambda f: postura(fuente[f], inclinacion))


locomocion("Idle", 3)
locomocion("Walk", 7)
locomocion("Run", 15)
quieto = bases("Idle", 1)
CURVA = {0: 0.0, 1: 0.8, 2: 1.0, 3: 0.75, 4: 0.5, 5: 0.3, 6: 0.15, 7: 0.05, 8: 0.0}
crear("Shoot_Gun", list(CURVA), lambda f: postura(quieto, 3, CURVA[f]))

# Punto de agarre de la pose de reposo, ya en coordenadas de Godot (x, z, -y).
emp, _ = postura(quieto, 3)
print("AGARRE_GODOT", emp.x, emp.z, -emp.y)

# La muerte es la original; solo se le acorta el nombre.
bpy.data.actions[PREFIJO + "Death"].name = "Death"
usar = {"Idle_Gun", "Walk_Gun", "Run_Gun", "Shoot_Gun", "Death"}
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
