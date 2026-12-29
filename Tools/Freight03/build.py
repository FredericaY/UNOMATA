"""Build the five Freight 03 master collections. Run in a fresh background Blender.
blender -b --factory-startup --python-exit-code 1 -P Tools/Freight03/build.py -- <empty output directory>
Coordinates in metres, source front -Y. Export a rotated copy to face Unity -Z.
"""
from pathlib import Path
from math import pi, sin, cos
import runpy
import sys
import bpy
import bmesh
from mathutils import Matrix, Vector

if not bpy.app.background or "--" not in sys.argv:
    raise RuntimeError("Run as a separate background process with an output directory.")
out = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
out.mkdir(parents=True, exist_ok=True)
if any(out.glob("*.blend")) or any(out.glob("*.fbx")):
    raise FileExistsError("Choose a fresh output directory. Existing masters are never overwritten.")
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'
palette = {
    "Porcelain": ("E7DDCF", .12, .39), "Bone": ("B4AC9F", .23, .44),
    "Armor": ("3D4653", .43, .42), "Gasket": ("171F2A", .10, .58),
    "Steel": ("76828C", .68, .34), "Deck": ("626570", .26, .51),
    "Jade": ("188B90", .23, .38), "Signal": ("66FFF4", .0, .31),
    "Ochre": ("F3A041", .08, .43)
}
materials = {}
for key, (hexcode, metallic, roughness) in palette.items():
    mat = bpy.data.materials.new(key)
    if mat.node_tree is None:
        mat.use_nodes = True
    node = mat.node_tree.nodes.get("Principled BSDF")
    rgb = tuple((n/255.)**2.2 for n in bytes.fromhex(hexcode)) + (1.,)
    node.inputs["Base Color"].default_value = mat.diffuse_color = rgb
    node.inputs["Metallic"].default_value = metallic
    node.inputs["Roughness"].default_value = roughness
    if key == "Signal":
        node.inputs["Emission Color"].default_value = rgb
        node.inputs["Emission Strength"].default_value = 2.4
    materials[key] = mat

def group(name, offset):
    global collection, origin
    collection = bpy.data.collections.new(name)
    scene.collection.children.link(collection)
    origin = Vector(offset)
    collection["base"] = list(origin)

def part(name, verts, faces, paint, radius=0):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    if radius:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=radius, segments=2 if radius >= .014 else 1,
                        affect='EDGES', clamp_overlap=True)
    bm.normal_update()
    # Box map in metres. Shared paints do not require an atlas.
    layer = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        k = max(range(3), key=lambda a: abs(f.normal[a]))
        for loop in f.loops:
            v = loop.vert.co
            loop[layer].uv = (v[(k+1)%3], v[(k+2)%3])
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(materials[paint])
    ob = bpy.data.objects.new(name, mesh)
    collection.objects.link(ob)
    mid = sum((v.co for v in mesh.vertices), Vector())/len(mesh.vertices)
    mesh.transform(Matrix.Translation(-mid))
    ob.location = origin + mid
    return ob

def slab(name, points, y, depth, paint, r=.008, axis="front"):
    # Outline on front (X,Z), top (X,Y) or end (Y,Z).
    n = len(points)
    def point(x,z,d):
        return (x,d,z) if axis=="front" else (x,z,d) if axis=="top" else (d,x,z)
    verts = [point(x,z,d) for d in (y-depth/2,y+depth/2) for x,z in points]
    faces = [tuple(range(n)), tuple(reversed(range(n,n*2)))]
    faces += [(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    return part(name, verts, faces, paint, r)

def rect(x,z,w,h,c=0):
    a,b,u,v = x-w/2,x+w/2,z-h/2,z+h/2
    return [(a,u),(b,u),(b,v),(a,v)] if not c else [
        (a+c,u),(b-c,u),(b,u+c),(b,v-c),(b-c,v),(a+c,v),(a,v-c),(a,u+c)]

def box(name,x,y,z,w,d,h,paint,r=.008,c=0):
    return slab(name, rect(x,z,w,h,c),y,d,paint,r)

def plate(x,z,w,h,y,paint,c=0,t=.012):
    slab("Inlay",rect(x,z,w,h,c),y,t,paint, min(t*.23,.003))

def bolt(x,y,z,s=.026):
    pts = [(x+s*cos(i*pi/3),z+s*sin(i*pi/3)) for i in range(6)]
    slab("Captive bolt",pts,y,.012,"Steel",.002)
    plate(x,z,s*.91,s*.25,y-.007,"Gasket",t=.004)

def badge(label,x,y,z,width,height,paint):
    font = bpy.data.curves.new("Marking", "FONT")
    font.body = label
    font.align_x = 'CENTER'
    font.align_y = 'CENTER'
    font.resolution_u = 3
    ob = bpy.data.objects.new(label, font)
    collection.objects.link(ob)
    deps = bpy.context.evaluated_depsgraph_get()
    mesh = bpy.data.meshes.new_from_object(ob.evaluated_get(deps))
    bpy.data.objects.remove(ob,do_unlink=True)
    bpy.data.curves.remove(font)
    pts = [v.co for v in mesh.vertices]
    lo,hi = [Vector((fn(p.x for p in pts),fn(p.y for p in pts))) for fn in (min,max)]
    mid = (lo+hi)/2
    verts = [(x+width*(p.x-mid.x)/(hi.x-lo.x),y,z+height*(p.y-mid.y)/(hi.y-lo.y)) for p in pts]
    part(label,verts,[tuple(p.vertices) for p in mesh.polygons],paint)
    bpy.data.meshes.remove(mesh)

def grille(x,z,w,h,y,count):
    plate(x,z,w,h,y,"Gasket",.035,.022)
    for i in range(count):
        plate(x,z-h/2+(i+.65)*h/count,w-.064,h/count*.46,y-.014,"Armor",t=.012)

def warning(x,y,z,count,scale):
    for i in range(count):
        a = x + (i-count/2)*scale
        slab("Caution",[(a,z),(a+.56*scale,z),(a+1.19*scale,z+scale),(a+.63*scale,z+scale)],
             y,.006,"Ochre",0)

def portal(half, height, left, right):
    return [(-half,0),(-half,height-left),(-half+left,height),
            (half-right,height),(half,height-right),(half,0)]

def gate_band(name, outer, inner, y, depth, paint, bevel):
    slab(name,portal(*outer)+portal(*inner)[::-1],y,depth,paint,bevel)

group("FreightGate", (0,2.4,0))
# Asymmetric 45-degree shoulders, recessed inner gasket, independent load shoes.
gate_band("Structural arch",(4,6,1.56,.88),(3.10,5.08,1.14,.58),0,.86,"Armor",.045)
gate_band("Inside return",(3.20,5.20,1.22,.64),(3.02,5.0,1.11,.54),0,.91,"Gasket",.023)
gate_band("Back liner",(3.47,5.46,1.31,.73),(3.16,5.14,1.18,.61),0,1.01,"Bone",.022)
for side in [-1,1]:
    gate_band("Ceramic surround",(3.94,5.94,1.52,.84),(3.33,5.32,1.24,.67),
              side*.47,.25,"Porcelain",.039)
    gate_band("Expansion gap",(3.835,5.835,1.475,.8),(3.82,5.82,1.47,.795),
              side*.595,.007,"Bone",0)
    for sign in [-1,1]:
        box("Seat",sign*3.545,side*.47,.36,.90,.36,.72,"Gasket",.023,.053)
        box("Ram housing",sign*3.55,side*.56,.87,.75,.25,.89,"Bone",.025,.09)
        box("Foot shield",sign*3.55,side*.63,.86,.64,.17,.77,"Porcelain",.017,.075)
        box("Interlock",sign*3.57,side*.599,2.06,.26,.06,1.06,"Armor",.011,.062)
        box("Guide",sign*3.57,side*.634,2.23,.079,.021,.48,"Signal",.004)
        for i in range(3):
            box("Indicator",sign*3.57,side*.635,1.72+i*.067,.09,.016,.029,"Steel",.002)
        box("Header channel",sign*1.62,side*.61,5.39,1.1,.082,.17,"Gasket",.009,.055)
        box("Docking light",sign*1.62,side*.656,5.391,.82,.022,.06,"Signal",.004)
        for z in [1.41,3.96]:
            box("Splice",sign*3.63,side*.598,z,.51,.008,.016,"Armor",.002)
        if side<0:
            warning(sign*3.55,-.721,.77,5,.086)
            for z in [.60,1.12]:
                for dx in [-.215,.215]:
                    bolt(sign*3.55+dx,-.726,z)
plate(0,5.62,1.95,.36,-.61,"Armor",.077,.045)
badge("CARGO    //    03",0,-.638,5.625,1.49,.149,"Porcelain")
for sign in [-1,1]:
    for k in range(3):
        box("Locking tooth",sign*3.02,0,.52+k*.23,.105,.48,.13,"Steel",.014)

group("DeckPlate", (0,-.3,0))
box("Subframe",0,0,-.134,4,4,.132,"Gasket",.012)
# Staggered keyway follows through adjacent panels.
p = [(-1.994,-1.994),(.83,-1.994),(.83,-1.65),(.98,-1.5),(.98,1.5),
     (.83,1.65),(.83,1.994),(-1.994,1.994)]
q = [(.844,-1.994),(1.994,-1.994),(1.994,1.994),(.844,1.994),
     (.844,1.656),(.994,1.506),(.994,-1.506),(.844,-1.656)]
for path in (p,q):
    slab("Load plate",path,-.038,.076,"Deck",.006,"top")
for y in [-1.78,1.78]:
    for x in [-1.78,1.75]:
        slab("Tie down",rect(x,y,.244,.104,.021),.001,.004,"Armor",.001,"top")
        slab("Grip",rect(x,y,.135,.039,.01),.003,.003,"Gasket",0,"top")
        for dx in [-.091,.091]:
            slab("Catch",rect(x+dx,y,.016,.042),.003,.003,"Steel",0,"top")
for i in range(5):
    slab("Gauge",rect(1.14,-1.33+i*.082,.079 if i==0 else .04,.017),.001,.002,"Bone",0,"top")

group("BayWall03",(-6,2.4,0))
box("Wall spine",0,0,3,4,.54,6,"Armor",.023)
box("Rear panel",0,.27,3.1,3.94,.10,5.67,"Gasket",.013,.18)
for x in [-1.79,1.79]:
    box("Shear rib",x,.335,3,.15,.11,5.89,"Armor",.018)
box("Skirt",0,-.246,.36,3.99,.32,.72,"Gasket",.013)
box("Upper skin",0,-.296,5.54,3.974,.225,.89,"Bone",.02)
def panel(path,y,depth,color):
    slab("Shell",path,y,depth,color,.013)
panel([(-1.988,.8),(.25,.8),(1.988,2.538),(1.988,5.074),(-1.988,5.074)],-.31,.208,"Porcelain")
panel([(.335,.80),(1.986,2.451),(1.986,.80)],-.295,.14,"Bone")
panel([(-1.988,.727),(.275,.727),(1.988,2.44),(1.988,2.51),(.247,.769),(-1.988,.769)],-.38,.055,"Jade")
panel([(-1.988,1.62),(.17,1.62),(1.988,3.438),(1.988,3.512),(.15,1.674),(-1.988,1.674)],-.414,.012,"Jade")
for x in [-1.74,1.74]:
    for z in [1.14,4.83,5.71]:
        bolt(x,-.417,z,.033)
for x in [-1.48,-.5,.5,1.48]:
    plate(x,.34,.90,.41,-.414,"Armor",.06,.026)
    for i in range(6):
        plate(x-.30+.12*i,.34,.046,.23,-.431,"Gasket",t=.009)

# Split octagonal stencil 03 with a continuous negative space.
half = [(.016,0),(.34,0),(.51,.17),(.51,1.44),(.34,1.61),(.016,1.61),
        (.016,1.327),(.157,1.327),(.207,1.277),(.207,.333),(.157,.283),(.016,.283)]
for sign in [-1,1]:
    slab("Stencil 0", [(-.935+sign*x,2.41+z) for x,z in half],-.42,.009,"Armor",.001)
three = [(0,.56),(0,.18),(.18,0),(.86,0),(1.04,.18),(1.04,.64),(.887,.804),
         (1.04,.954),(1.04,1.43),(.86,1.61),(.18,1.61),(0,1.43),(0,1.064),
         (.296,1.064),(.296,1.275),(.35,1.33),(.68,1.33),(.734,1.275),(.734,1.004),
         (.678,.948),(.388,.948),(.388,.67),(.678,.67),(.734,.614),(.734,.336),
         (.678,.28),(.35,.28),(.296,.334),(.296,.56)]
slab("Stencil 3",[(x-.26,z+2.41) for x,z in three],-.42,.009,"Armor",.001)
badge("TRANSFER    /    HEAVY  LIFT",-.344,-.423,4.356,2.22,.133,"Armor")
plate(-.333,4.57,2.245,.029,-.417,"Armor")
warning(-1.09,-.424,1.94,6,.12)
badge("MAX    80 T",.004,-.424,2.015,.89,.108,"Armor")

group("CargoStop",(-3.45,-.67,0))
# Fork pockets open straight through the shoe.
for x,w in [(-1.175,.45),(0,.94),(1.175,.45)]:
    box("Pallet shoe",x,0,.102,w,.84,.204,"Gasket",.018,.025)
    plate(x,.101,w-.094,.088,-.42,"Armor",.018)
box("Base extrusion",0,0,.32,2.78,.78,.275,"Armor",.025,.035)
box("Buffer core",0,0,.626,2.74,.76,.722,"Gasket",.033,.15)
box("Top pad",0,0,.966,1.96,.65,.104,"Steel",.017,.025)
for s in [-1,1]:
    slab("Crush cap",rect(0,.588,.904,.891,.146),1.209*s,.368,"Porcelain",.026,"end")
    slab("Isolation strap",rect(0,.589,.914,.904,.15),.976*s,.079,"Gasket",.012,"end")
    for face in [-1,1]:
        box("Restraint socket",s*1.21,face*.453,.52,.204,.02,.065,"Armor",.004,.018)
        box("Lock pin",s*1.21,face*.466,.52,.122,.011,.024,"Steel",.002)
    for z in [.38,.79]:
        slab("Lift recess",rect(0,z,.305,.081,.022),s*1.394,.01,"Armor",.002,"end")
for face in [-1,1]:
    box("Piston vent",0,face*.392,.428,1.86,.047,.26,"Gasket",.01)
    for i in range(21):
        box("Fin",-.84+i*.084,face*.421,.42,.035,.023,.21,"Armor",.004)
    box("Buffer face",0,face*.376,.773,1.887,.112,.428,"Porcelain",.015,.055)
    box("Receiver line",0,face*.437,.616,1.848,.01,.033,"Jade",.002)
    box("Receiver",-.646,face*.437,.872,.355,.016,.085,"Gasket",.004)
    box("Lamp",-.646,face*.448,.872,.287,.009,.034,"Signal",.002)
warning(.64,-.44,.698,5,.092)
badge("LIFT    /    B-12",-.469,-.442,.731,.695,.069,"Armor")

group("RelayCabinet",(3.15,-.2,0))
box("Plinth",0,0,.122,1.49,1.16,.244,"Gasket",.024,.063)
box("Core",0,0,1.18,1.412,1.045,2.098,"Armor",.046,.135)
box("Cap",0,0,2.10,1.49,1.132,.325,"Porcelain",.022,.115)
box("Insulator",0,0,1.924,1.451,1.112,.076,"Jade",.01)
for s in [-1,1]:
    slab("Side shield",rect(0,1.043,1.11,1.667,.118),s*.683,.108,"Bone",.02,"end")
    slab("Side inset",rect(0,1.145,.92,1.361,.08),s*.735,.058,"Porcelain",.014,"end")
    slab("Cooling",rect(.05,.774,.55,.37,.036),s*.766,.021,"Gasket",.004,"end")
    for i in range(6):
        slab("Louvers",rect(.05,.625+i*.058,.524,.026),s*.783,.021,"Steel",.004,"end")
    slab("Badge",rect(-.222,1.60,.337,.068,.015),s*.768,.016,"Jade",.002,"end")
    box("Service panel",-.103,s*.523,1.045,1.123,.103,1.657,"Porcelain",.02,.09)
    box("Power bus",.555,s*.531,1.05,.166,.13,1.68,"Steel",.009,.037)
    box("Recess",.557,s*.603,1.32,.091,.021,.744,"Gasket",.007)
    box("Indicator",.557,s*.616,1.461,.035,.019,.298,"Signal",.002)
    box("Lift socket",.413,s*.562,2.10,.41,.035,.087,"Gasket",.007,.019)
    for z in [.38,.65,1.77]:
        bolt(-.561,s*.581,z)
grille(-.089,.575,.792,.431,-.577,7)
plate(-.212,1.52,.66,.377,-.579,"Gasket",.038,.025)
plate(-.212,1.52,.589,.301,-.594,"Armor",.026)
badge("R   17",-.244,-.604,1.555,.401,.131,"Porcelain")
plate(-.371,1.423,.16,.024,-.605,"Signal")
plate(.242,1.37,.106,.44,-.58,"Armor",.024)
plate(.242,1.37,.045,.273,-.598,"Steel")
warning(-.32,-.586,.958,4,.058)
badge("HV   RELAY",.067,-.585,.981,.358,.061,"Armor")

# Studio lighting and camera for inspection of the editable master.
def aim(ob, target):
    ob.rotation_euler = (Vector(target)-ob.location).to_track_quat('-Z','Y').to_euler()
def studio(name,data,loc):
    ob = bpy.data.objects.new(name,data)
    scene.collection.objects.link(ob)
    ob.location=loc
    aim(ob,(-1,1,2.55))
    return ob

scene.world = bpy.data.worlds.new("Cool skylight")
scene.world.color = (.59,.66,.80)
scene.camera = studio("Catalogue",bpy.data.cameras.new("Overview"),(7,-24,10))
scene.camera.data.type = 'ORTHO'
scene.camera.data.ortho_scale = 15.6
for loc, power, color in [((-6,-7,10),2050,(1,.81,.62)), ((5,4,9),1700,(.56,.77,1))]:
    light = studio("Softbox",bpy.data.lights.new("Panel","AREA"),loc)
    light.data.energy = power
    light.data.color = color
    light.data.size = 6
for area in bpy.context.screen.areas:
    if area.type=="VIEW_3D":
        space = area.spaces.active
        space.region_3d.view_perspective = 'CAMERA'
        space.shading.color_type = "MATERIAL"
        space.shading.show_cavity = True
        space.overlay.show_overlays = False
scene.render.engine='CYCLES'
scene.cycles.samples=12
scene.cycles.use_denoising=True
scene.render.resolution_x=1600
scene.render.resolution_y=1000
scene.render.resolution_percentage=100
scene.render.filepath="//Freight03.png"
bpy.ops.wm.save_as_mainfile(filepath=str(out/"Freight03.blend"),compress=True)

runpy.run_path(str(Path(__file__).with_name("export.py")))
