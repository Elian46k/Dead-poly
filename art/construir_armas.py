# Normaliza las armas recogibles, les pone texturas y exporta los .glb. No modifica los originales.
#   blender -b --disable-autoexec --python art/construir_armas.py -- [arma ...]
# Resultado: origen en la empuñadura, boca hacia -Y (+Z en Godot), en unidades del soldado
# (1 unidad = 0.548 m), igual que la escopeta de construir.py.
import bpy, math, os, sys, tempfile
import numpy as np
from mathutils import Matrix, Vector

ART = os.path.dirname(os.path.abspath(__file__))
MODELOS = os.path.join(ART, "..", "assets", "models")
LADO = 256          # píxeles de cada textura
METRO_UV = 0.5      # unidades del modelo que cubre una repetición

# giro: grados en Z para llevar el cañón a -Y (None = se calcula, para la que viene en diagonal).
# cabeceo: grados para nivelar el cañón (negativo levanta la boca).
# agarre: fracción (desde la boca, desde arriba) donde va la mano derecha.
ARMAS = {
    "desert_eagle": dict(archivo="desert_eagle.blend", giro=0, largo=0.72, agarre=(0.80, 0.50), materiales={
        "material": "acero", "material_7": "acero", "material_2": "madera",
        "material_4": "pavonado", "White": "pavonado"}),
    "recortada": dict(archivo="double_shotgun.blend", giro=0, largo=1.2, agarre=(0.86, 0.36), materiales={
        "material": "acero", "material_2": "pavonado"}),
    "gatling": dict(archivo="gatlin.blend", giro=0, largo=2.0, agarre=(0.98, 0.16), materiales={
        "material": "acero", "material_2": "polimero", "material_4": "pintura", "White": "pavonado"}),
    "aa12": dict(archivo="low-poly_aa-12.glb", giro=-90, largo=1.6, agarre=(0.65, 0.62), materiales={
        "Material": "polimero", "Material.002": "pintura", "Material.005": "acero",
        "Material.001": "laton", "Material.004": "laton", "Material.006": "acero",
        "Material.007": "pavonado", "Material.008": "pavonado", "material_0": "laton"}),
    "mp5": dict(archivo="mp5.glb", giro=None, cabeceo=-5, largo=1.35, agarre=(0.59, 0.55), materiales={}),
}


# ------------------------------------------------------------------ Texturas (se repiten sin costura)
def ruido(rng, fx, fy):
    """Ruido suave periódico: fx, fy = frecuencia máxima en cada eje."""
    f = np.fft.fft2(rng.standard_normal((LADO, LADO)))
    y = np.fft.fftfreq(LADO)[:, None] * LADO
    x = np.fft.fftfreq(LADO)[None, :] * LADO
    n = np.fft.ifft2(f * np.exp(-(x / fx) ** 2 - (y / fy) ** 2)).real
    return (n - n.mean()) / n.std()


def textura(nombre):
    """Devuelve color (sRGB), rugosidad y metal. U es el largo del arma.

    Sin mapa de normales: con él, el renderizador de compatibilidad de Godot deja píxeles del fondo."""
    rng = np.random.default_rng(sum(map(ord, nombre)))
    fino = rng.standard_normal((LADO, LADO))
    manchas = ruido(rng, 5, 5)
    rayas = ruido(rng, 3, 90)
    grano = ruido(rng, 60, 60)
    aranazos = np.clip(ruido(rng, 6, 110) - 2.1, 0, 1)

    def tono(base, brillo):
        return np.array(base)[None, None, :] * (1 + brillo)[..., None]

    if nombre == "acero":
        return tono((0.66, 0.68, 0.71), 0.06 * rayas + 0.05 * manchas + 0.3 * aranazos), 0.38 + 0.05 * rayas, 0.45
    if nombre == "pavonado":
        return tono((0.23, 0.25, 0.30), 0.09 * rayas + 0.10 * manchas + 0.9 * aranazos), 0.42 + 0.05 * manchas, 0.4
    if nombre == "laton":
        return tono((0.80, 0.60, 0.26), 0.06 * rayas + 0.08 * manchas), 0.35 + 0.05 * manchas, 0.5
    if nombre == "polimero":
        return tono((0.21, 0.22, 0.22), 0.10 * grano + 0.05 * manchas), 0.8 + 0.04 * grano, 0.0
    if nombre == "pintura":  # verde militar con desconchones que dejan ver el metal
        roto = np.clip((manchas + 0.7 * grano - 2.2) * 4, 0, 1)
        verde = tono((0.36, 0.40, 0.22), 0.07 * manchas + 0.03 * fino)
        metal = tono((0.58, 0.58, 0.57), 0.05 * fino)
        return verde * (1 - roto[..., None]) + metal * roto[..., None], 0.7 - 0.3 * roto, 0.35 * roto
    if nombre == "madera":
        v = np.arange(LADO)[:, None] / LADO
        veta = np.sin(2 * math.pi * (9 * v + 0.55 * ruido(rng, 2, 4)))
        poros = np.clip(ruido(rng, 5, 120) - 1.2, 0, 1)
        return tono((0.47, 0.26, 0.13), 0.20 * veta + 0.08 * rayas - 0.35 * poros), 0.6 + 0.05 * veta, 0.0
    raise KeyError(nombre)


def imagen(nombre, datos, color, carpeta):
    img = bpy.data.images.new(nombre, LADO, LADO)
    img.colorspace_settings.name = "sRGB" if color else "Non-Color"
    pixeles = np.ones((LADO, LADO, 4), np.float32)
    pixeles[..., :3] = np.clip(datos, 0, 1)
    img.pixels.foreach_set(pixeles.ravel())
    img.filepath_raw = os.path.join(carpeta, nombre + ".png")
    img.file_format = "PNG"
    img.save()
    return img


def material(nombre, carpeta):
    if nombre in bpy.data.materials:
        return bpy.data.materials[nombre]
    color, rugosidad, metal = textura(nombre)
    orm = np.ones((LADO, LADO, 3))
    orm[..., 1], orm[..., 2] = rugosidad, metal

    mat = bpy.data.materials.new(nombre)
    mat.use_nodes = True
    nodos, enlaces = mat.node_tree.nodes, mat.node_tree.links
    bsdf = next(n for n in nodos if n.type == "BSDF_PRINCIPLED")

    def nodo(sufijo, datos, es_color=False):
        n = nodos.new("ShaderNodeTexImage")
        n.image = imagen(f"{nombre}_{sufijo}", datos, es_color, carpeta)
        return n.outputs["Color"]

    enlaces.new(nodo("color", color, True), bsdf.inputs["Base Color"])
    separar = nodos.new("ShaderNodeSeparateColor")
    enlaces.new(nodo("orm", orm), separar.inputs["Color"])
    enlaces.new(separar.outputs["Green"], bsdf.inputs["Roughness"])
    enlaces.new(separar.outputs["Blue"], bsdf.inputs["Metallic"])
    return mat


# ------------------------------------------------------------------ Geometría
def proyectar_uv(malla):
    """Proyección de caja a escala constante, con U a lo largo del arma (sentido de la veta)."""
    uv = (malla.uv_layers.active or malla.uv_layers.new()).data
    for cara in malla.polygons:
        n = [abs(c) for c in cara.normal]
        for i in cara.loop_indices:
            p = malla.vertices[malla.loops[i].vertex_index].co / METRO_UV
            uv[i].uv = (p.x, p.z) if n[1] > max(n[0], n[2]) else (p.y, p.z) if n[0] > n[2] else (p.y, p.x)


def piezas_sueltas(malla):
    """Índice de pieza conexa de cada vértice (uniendo los que coinciden en posición)."""
    padre = {}

    def raiz(k):
        while padre.setdefault(k, k) != k:
            padre[k] = padre[padre[k]]
            k = padre[k]
        return k

    clave = [tuple(round(c, 4) for c in v.co) for v in malla.vertices]
    for a in malla.edges:
        padre[raiz(clave[a.vertices[0]])] = raiz(clave[a.vertices[1]])
    return [raiz(k) for k in clave]


def culata_de_madera(malla, mat_madera):
    """La recortada trae metal y culata en un solo material: la pieza que llega al final es madera."""
    pieza = piezas_sueltas(malla)
    fin = max(v.co.y for v in malla.vertices)
    culata = {pieza[v.index] for v in malla.vertices if v.co.y > fin - 0.02}
    malla.materials.append(mat_madera)
    for cara in malla.polygons:
        if pieza[cara.vertices[0]] in culata:
            cara.material_index = len(malla.materials) - 1


def construir(nombre, cfg, carpeta):
    ruta = os.path.join(ART, cfg["archivo"])
    if ruta.endswith(".glb"):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=ruta)
    else:
        bpy.ops.wm.open_mainfile(filepath=ruta, use_scripts=False)

    # Se hornean jerarquía, escalas y esqueleto en mallas sueltas.
    grafo = bpy.context.evaluated_depsgraph_get()
    nuevos = []
    for o in [o for o in bpy.data.objects if o.type == "MESH" and not o.name.startswith("Icosphere")]:
        malla = bpy.data.meshes.new_from_object(o.evaluated_get(grafo), preserve_all_data_layers=True, depsgraph=grafo)
        malla.transform(o.matrix_world)
        nuevos.append(bpy.data.objects.new(o.name, malla))
    for o in list(bpy.data.objects):
        if o not in nuevos:
            bpy.data.objects.remove(o)
    for o in nuevos:
        bpy.context.scene.collection.objects.link(o)
        o.select_set(True)
    bpy.context.view_layer.objects.active = nuevos[0]
    if len(nuevos) > 1:
        bpy.ops.object.join()
    arma = bpy.context.view_layer.objects.active
    arma.name = nombre
    malla = arma.data
    malla.name = nombre

    if cfg["giro"] is None:
        xy = np.array([v.co[:2] for v in malla.vertices])
        eje = np.linalg.svd(xy - xy.mean(0), full_matrices=False)[2][0]
        eje = eje if eje[0] > 0 else -eje          # el cañón mira hacia +X
        giro = -math.pi / 2 - math.atan2(eje[1], eje[0])
    else:
        giro = math.radians(cfg["giro"])
    malla.transform(Matrix.Rotation(math.radians(cfg.get("cabeceo", 0)), 4, "X") @ Matrix.Rotation(giro, 4, "Z"))

    def limites():
        p = np.array([v.co[:] for v in malla.vertices])
        return p.min(0), p.max(0)

    a, b = limites()
    malla.transform(Matrix.Scale(cfg["largo"] / (b[1] - a[1]), 4))
    a, b = limites()
    t, h = cfg["agarre"]
    malla.transform(Matrix.Translation((-(a[0] + b[0]) / 2, -(a[1] + t * (b[1] - a[1])), -(b[2] - h * (b[2] - a[2])))))

    if cfg["materiales"]:
        proyectar_uv(malla)
        for i, m in enumerate(malla.materials):
            malla.materials[i] = material(cfg["materiales"][m.name], carpeta)
        if nombre == "recortada":
            culata_de_madera(malla, material("madera", carpeta))

    a, b = limites()
    punta = [v.co for v in malla.vertices if v.co.y < a[1] + 0.02 * cfg["largo"]]
    alto = (max(c.z for c in punta) + min(c.z for c in punta)) / 2
    print(f"ARMA {nombre} boca_godot=(0, {alto:.3f}, {-a[1]:.3f}) alto={b[2] - a[2]:.3f} caras={len(malla.polygons)}")
    bpy.ops.object.select_all(action="DESELECT")
    arma.select_set(True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(MODELOS, nombre + ".glb"), export_format="GLB",
                              use_selection=True, export_animations=False, export_tangents=False)


pedidas = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
with tempfile.TemporaryDirectory() as carpeta:
    for nombre in pedidas or ARMAS:
        construir(nombre, ARMAS[nombre], carpeta)
