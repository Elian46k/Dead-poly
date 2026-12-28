# Crea las animaciones de zombi y exporta los .glb a partir de las copias de art/.
#   blender -b --disable-autoexec --python art/construir_zombis.py
import bpy, math, os
from mathutils import Vector, Matrix

ART = os.path.dirname(os.path.abspath(__file__))
MODELOS = os.path.join(ART, "..", "assets", "models")
BRAZOS = ["Shoulder.L", "UpperArm.L", "LowerArm.L", "Fist.L",
          "Shoulder.R", "UpperArm.R", "LowerArm.R", "Fist.R"]


def construir(copia, salida, ladeo):
    bpy.ops.wm.open_mainfile(filepath=os.path.join(ART, copia))
    escena = bpy.context.scene
    arm = bpy.data.objects["CharacterArmature"]
    cuerpo = bpy.data.objects["Body"]
    ad = arm.animation_data_create()
    huesos = arm.pose.bones

    def actualizar():
        bpy.context.view_layer.update()

    def girar(nombre, giro):
        """Gira el hueso desde su postura actual, en el espacio de la armadura."""
        pb = huesos[nombre]
        m = (giro @ pb.matrix.to_3x3()).to_4x4()
        m.translation = pb.head.copy()
        pb.matrix = m
        actualizar()

    def apuntar(nombre, direccion):
        pb = huesos[nombre]
        reposo = pb.bone.matrix_local.to_3x3()
        q = reposo.col[1].rotation_difference(direccion.normalized())
        m = (q.to_matrix() @ reposo).to_4x4()
        m.translation = pb.head.copy()
        pb.matrix = m
        actualizar()

    def crear(nombre, origen, inclinacion):
        ini, fin = map(int, bpy.data.actions[origen].frame_range)
        poses = []
        for f in range(ini, fin + 1):
            ad.action = bpy.data.actions[origen]
            escena.frame_set(f)
            base = {b.name: b.matrix_basis.copy() for b in huesos}
            ad.action = None
            for b in huesos:
                b.matrix_basis = Matrix.Identity(4) if b.name in BRAZOS else base[b.name]
            actualizar()
            fase = math.tau * (f - ini) / (fin - ini)
            girar("Abdomen", Matrix.Rotation(math.radians(inclinacion), 3, "X"))
            girar("Torso", Matrix.Rotation(math.radians(5 * math.sin(fase)), 3, "Y"))
            girar("Head", Matrix.Rotation(math.radians(12 * ladeo + 4 * math.sin(fase)), 3, "Y"))
            # Brazos extendidos al frente (-Y), a distinta altura y con las manos caídas.
            for lado, s, alto in (("L", 1, 0.02), ("R", -1, -0.14)):
                sube = alto + 0.07 * math.sin(fase + s)
                apuntar("UpperArm." + lado, Vector((0.12 * s, -1.0, sube - 0.08)))
                apuntar("LowerArm." + lado, Vector((-0.04 * s, -1.0, sube + 0.08)))
                apuntar("Fist." + lado, Vector((0.0, -0.8, -0.6)))
            poses.append({b.name: b.matrix_basis.copy() for b in huesos})

        accion = bpy.data.actions.new(nombre)
        accion.use_fake_user = True
        ad.action = accion
        previos = {}
        for i, pose in enumerate(poses):
            for b in huesos:
                loc, rot, esc = pose[b.name].decompose()
                if b.name in previos:
                    rot.make_compatible(previos[b.name])
                previos[b.name] = rot
                b.rotation_mode = "QUATERNION"
                b.location, b.rotation_quaternion, b.scale = loc, rot, esc
                for ruta in ("location", "rotation_quaternion", "scale"):
                    b.keyframe_insert(ruta, frame=ini + i)
        ad.action = None

    crear("Walk_Zombie", "Walk", 14)
    crear("Idle_Zombie", "Idle", 9)

    # Un solo material con colores por vértice: 1 llamada de dibujo por zombi en vez de 8.
    malla = cuerpo.data
    colores = [tuple(m.diffuse_color) for m in malla.materials]
    capa = malla.color_attributes.new("Color", "FLOAT_COLOR", "CORNER")
    for p in malla.polygons:
        for li in p.loop_indices:
            capa.data[li].color = colores[p.material_index]
        p.material_index = 0
    mat = bpy.data.materials.new("Zombi")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 0.9
    nodo = mat.node_tree.nodes.new("ShaderNodeVertexColor")
    nodo.layer_name = "Color"
    mat.node_tree.links.new(nodo.outputs["Color"], bsdf.inputs["Base Color"])
    malla.materials.clear()
    malla.materials.append(mat)
    for m in list(cuerpo.modifiers):
        if m.type == "NODES":
            cuerpo.modifiers.remove(m)

    usar = {"Walk_Zombie": "Walk_Zombie", "Idle_Zombie": "Idle_Zombie",
            "Death": "Death", "Punch": "Attack", "RecieveHit": "Hit"}
    for a in list(bpy.data.actions):
        if a.name not in usar:
            bpy.data.actions.remove(a)
    for a in bpy.data.actions:
        a.name = usar[a.name]
    for b in huesos:
        b.matrix_basis = Matrix.Identity(4)
    bpy.ops.export_scene.gltf(filepath=os.path.join(MODELOS, salida), export_format="GLB",
                              export_animation_mode="ACTIONS", export_force_sampling=True)


construir("zombie_male_copia.blend", "zombi_hombre.glb", 1)
construir("zombie_female_copia.blend", "zombi_mujer.glb", -1)
