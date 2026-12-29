"""Re-export the saved collections in an isolated background session.
blender -b --factory-startup ArtSource/Freight03/Freight03.blend -P Tools/Freight03/export.py -- <empty output directory>
"""
from pathlib import Path
from math import pi
import sys
import bpy
from mathutils import Matrix, Vector

if not bpy.app.background or "--" not in sys.argv:
    raise RuntimeError("Export a copy with Blender in background mode.")
out = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
out.mkdir(parents=True, exist_ok=True)
scene = bpy.context.scene
parts = ("FreightGate", "DeckPlate", "BayWall03", "CargoStop", "RelayCabinet")
for name in parts:
    if (out/(name+".fbx")).exists():
        raise FileExistsError("Choose a fresh directory. Existing models are never overwritten.")
    col = scene.collection.children.get(name)
    if not col or "base" not in col or not col.objects:
        raise ValueError("Missing master collection or base: "+name)
    if col.children or any(ob.type != "MESH" for ob in col.objects):
        raise ValueError("Use top-level meshes inside "+name)

# Keep the authored pieces in the blend. Only consolidate disposable export copies.
for name in parts:
    col = scene.collection.children[name]
    deps = bpy.context.evaluated_depsgraph_get()
    bpy.ops.object.select_all(action="DESELECT")
    copies = []
    for ob in col.objects:
        evaluated = ob.evaluated_get(deps)
        mesh = bpy.data.meshes.new_from_object(evaluated, depsgraph=deps)
        new = bpy.data.objects.new("Export", mesh)
        scene.collection.objects.link(new)
        new.data.transform(Matrix.Rotation(pi,4,'Z') @ Matrix.Translation(-Vector(col["base"])) @ evaluated.matrix_world)
        copies.append(new)
        new.select_set(True)
    bpy.context.view_layer.objects.active = copies[0]
    bpy.ops.object.join()
    export = copies[0]
    export.name = export.data.name = col.name
    bpy.context.view_layer.update()
    if export.data.validate(verbose=True) or not export.data.uv_layers:
        raise ValueError("Invalid mesh or missing UVs: "+col.name)
    print("KIT",col.name,len(copies),tuple(round(v,4) for v in export.dimensions),len(export.data.polygons))
    bpy.ops.export_scene.fbx(filepath=str(out/(col.name+".fbx")), use_selection=True, axis_forward="-Z",
                            axis_up="Y",apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
                            use_triangles=True, bake_anim=False, object_types={'MESH'},use_custom_props=False)
    bpy.data.objects.remove(export, do_unlink=True)
