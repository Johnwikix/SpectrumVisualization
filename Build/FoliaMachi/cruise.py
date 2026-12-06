"""Aurelia, the Ocean Cruise stage. Run in Blender with -- <raw-output-directory>.

build() leaves the model in the active scene. preview(name, directory) renders a
Cycles reference through one of four inspection cameras. All design dimensions
and actor pivots below use MCH4 metres (+X bow, +Y up, +Z starboard).
"""
from collections import defaultdict
from contextlib import contextmanager
from math import atan2, cos, hypot, pi, sin, sqrt, tau
from pathlib import Path
import json
import sys

import bpy
import numpy as np
from mathutils import Vector

UP = Vector((0, 1, 0))
AZIMUTH, ELEVATION = .56, .35
STEAM = [(-6.35, 7.32, -.38), (-6.35, 7.32, .38)]
ACTORS = [
    ("Actor_ShipSwell", 7, (0, 0, 0)),
    ("Actor_Radar_0", 3, (6.02, 7.45, .86)),
    ("Actor_Radar_1", 3, (6.04, 7.85, -.64)),
    ("Actor_Flag_Bow", 4, (12.63, 2.55, 0)),
    ("Actor_Flag_Stern", 4, (-12.74, 2.25, 0)),
]


def z_up(p):
    return (p[0], -p[2], p[1])


def lin(hex_rgb):
    s = np.array(list(bytes.fromhex(hex_rgb)), dtype=float) / 255
    return np.where(s <= .04045, s / 12.92, ((s + .055) / 1.055) ** 2.4).tolist()


AUDIO_WINDOW_KIND = 19
SPECTRUM_COLUMNS = 19
WINDOW_MATERIALS = {
    "Cabin amber": ("edbf82", .48, (.66, .34, .13)),
    "Cabin ivory": ("f3dec0", .48, (.70, .56, .34)),
    "Cabin moon": ("bfd2de", .48, (.33, .45, .54)),
    "Cabin curtain": ("b9ab91", .75, (.052, .035, .023)),
    "Gallery dim": ("b78960", .51, (.060, .036, .020)),
    "Porthole lamp": ("5e94a5", .48, (.033, .045, .062)),
}


def palette():
    materials = {}

    def add(name, rgb, rough=.35, metal=0., kind=0, glow=None, band=-1, **extra):
        mat = bpy.data.materials.new(name)
        color = lin(rgb)
        spec = dict(name=name, color=color, roughness=rough, metalness=metal,
                    kind=kind, emission=glow, gain=1., cells=None, sign_slot=None,
                    overlay_band=None, neon_band=band)
        spec.update(extra)
        mat["machi"] = json.dumps(spec)
        mat.diffuse_color = (*color, 1)
        bs = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        for key, value in [("Base Color", (*color, 1)), ("Roughness", rough), ("Metallic", metal)]:
            bs.inputs[key].default_value = value
        if kind == 13:
            bs.inputs["Coat Weight"].default_value = .72
        if kind == 1:
            bs.inputs["Transmission Weight"].default_value = .93
            bs.inputs["IOR"].default_value = 1.49
        if glow:
            bs.inputs["Emission Color"].default_value = (*glow, 1)
            bs.inputs["Emission Strength"].default_value = 1
        if kind in (17, 18):
            water_shader(mat, bs, kind == 17)
        materials[name] = mat

    add("OceanWater", "09243d", .04, kind=17)
    add("PoolWater", "2095b0", .025, kind=18)
    add("Antifouling", "7a1c1c", .38)
    add("Boot topping", "141920", .25, kind=13)
    add("Midnight hull", "123449", .22, kind=13)
    add("Porcelain enamel", "eee9da", .22, kind=13)
    add("Ivory fascia", "f9f3df", .27, kind=13)
    add("Lagoon enamel", "187c82", .24, kind=13)
    add("Polished brass", "ce9c59", .24, .76)
    add("Stainless", "b2c8cc", .25, .83)
    add("Propeller bronze", "ae7842", .31, .78)
    add("Graphite", "181e28", .28, .7)
    add("Teak", "7b5638", .58, kind=14)
    add("Honey teak", "b78960", .51, kind=14)
    add("Deck caulk", "5e4939", .68)
    add("Ocean glazing", "8cb8cc", .085, kind=1)
    add("Balcony glass", "bad8d5", .055, kind=1)
    add("Privacy glass", "c1d4c4", .34, kind=1)
    add("Wheelhouse glass", "5e94a5", .095, kind=1)
    add("Cabin recess", "283d46", .68)
    add("Curtain", "b9ab91", .75)
    add("Tender vermilion", "d93f1d", .23, kind=13)
    add("Safety saffron", "f6a342", .32)
    add("Canvas cream", "fff1cf", .74)
    add("Canvas jade", "438f92", .71)
    add("Canvas coral", "ca5d46", .71)
    add("Basin mosaic", "1b6f8a", .26)
    add("Ceramic aqua", "5cb8b7", .22)
    add("Pool light", "80eced", .18, kind=11, glow=(.2, 1.8, 2.2))
    add("Amber cove", "ffd791", .25, kind=11, glow=(1.8, .96, .32), band=0)
    add("Bar opal", "ffcc87", .23, kind=11, glow=(1.75, .83, .32), band=1)
    add("Ice neon", "a7ffff", .2, kind=11, glow=(.28, 2.3, 2.8), band=2)
    add("Landmark neon", "ffda94", .2, kind=11, glow=(2.3, 1.2, .38), band=7)
    for name, (rgb, roughness, glow) in WINDOW_MATERIALS.items():
        add(name, rgb, roughness, kind=AUDIO_WINDOW_KIND, glow=glow)
    add("Sidelight green", "18ee66", .16, kind=11, glow=(.05, 2.5, .35))
    add("Sidelight red", "ff2222", .16, kind=11, glow=(2.65, .035, .025))
    add("Opal lamp", "fff1ce", .2, kind=11, glow=(2.1, 1.72, .98))
    add("Lyrics", "173846", .26, kind=2, cells=[150, 60])
    add("Ticker", "123942", .26, kind=6, cells=[220, 14])
    add("Title", "21434a", .25, kind=7, sign_slot="title_board", overlay_band=0)
    add("Artist", "21434a", .25, kind=7, sign_slot="artist_board", overlay_band=1)
    for name, slot in [("Crest", "funnel_crest"), ("Lido sign", "deck_sign"), ("Draft", "plimsoll")]:
        add(name, "d5b47a", .34, kind=5, sign_slot=slot)
    return materials


def water_shader(mat, bs, ocean):
    # Object-space ripples for the static Cycles preview.
    tree = mat.node_tree
    node, link = tree.nodes.new, tree.links.new
    tex = node("ShaderNodeTexCoord")
    stretch = node("ShaderNodeVectorMath")
    stretch.operation = "MULTIPLY"
    stretch.inputs[1].default_value = (1.0, 2.8, 1.0)
    link(tex.outputs["Object"], stretch.inputs[0])
    ripple = node("ShaderNodeTexNoise")
    ripple.inputs["Scale"].default_value = 1.65 if ocean else 6.
    ripple.inputs["Detail"].default_value = 2.5
    ripple.inputs["Roughness"].default_value = .48
    link(stretch.outputs[0], ripple.inputs[0])
    bump = node("ShaderNodeBump")
    bump.inputs["Strength"].default_value = .23 if ocean else .12
    bump.inputs["Distance"].default_value = .044 if ocean else .015
    link(ripple.outputs["Fac"], bump.inputs["Height"])
    link(bump.outputs[0], bs.inputs["Normal"])
    bs.inputs["IOR"].default_value = 1.333
    bs.inputs["Base Color"].default_value = (.068, .36, .44, 1) if ocean else (.32, .81, .88, 1)
    bs.inputs["Transmission Weight"].default_value = .82 if ocean else .94
    if ocean:
        # Preserve visibility of the screws through the single ocean interface.
        # The world shader supplies deep-water radiance to rays that miss the hull.
        clear = node("ShaderNodeBsdfRefraction")
        clear.inputs["Color"].default_value = (.75,.90,.94,1)
        clear.inputs["IOR"].default_value = 1.333
        clear.inputs["Roughness"].default_value = .04
        link(bump.outputs[0],clear.inputs["Normal"])
        surface = node("ShaderNodeMixShader")
        surface.inputs[0].default_value = .34
        link(bs.outputs[0],surface.inputs[1])
        link(clear.outputs[0],surface.inputs[2])
        # Approximate skylight transmission on shadow rays. Viewing rays always
        # refract, so the bulb and propellers each have a single optical image.
        shadow = node("ShaderNodeMixShader")
        light_path = node("ShaderNodeLightPath")
        through = node("ShaderNodeBsdfTransparent")
        through.inputs[0].default_value = (.66,.84,.88,1)
        link(light_path.outputs["Is Shadow Ray"],shadow.inputs[0])
        link(surface.outputs[0],shadow.inputs[1])
        link(through.outputs[0],shadow.inputs[2])
        link(shadow.outputs[0],next(n for n in tree.nodes if n.type=="OUTPUT_MATERIAL").inputs[0])


def circle(n):
    return [(cos(tau*i/n), sin(tau*i/n)) for i in range(n)]


def rounded(x0, x1, z0, z1, rx, rz=None, steps=8):
    rz = rx if rz is None else rz
    rx, rz = min(rx, (x1-x0)*.499), min(rz, (z1-z0)*.499)
    pts = []
    for i, (x, z) in enumerate(((x1-rx, z1-rz), (x0+rx, z1-rz),
                                 (x0+rx, z0+rz), (x1-rx, z0+rz))):
        for j in range(steps+1):
            a = (i+j/steps)*pi/2
            pts.append((x+rx*cos(a), z+rz*sin(a)))
    return pts


class Geometry:
    """Accumulate shared topology per assembly, retaining flat/smooth face boundaries."""
    def __init__(self, collection, materials):
        self.collection, self.materials = collection, materials
        self.transform = None
        self.window_count = 0
        self.window_id = None
        self.window_cell = 0
        self.reset()

    def reset(self):
        self.verts, self.faces, self.ids, self.smooth, self.uv = [], [], [], [], {}
        self.slots = {}

    @contextmanager
    def frame(self, origin, yaw, heel=0):
        prev = self.transform
        cy,sy,ch,sh = cos(yaw),sin(yaw),cos(heel),sin(heel)
        def place(p):
            x, y, z = p
            y,z = ch*y-sh*z,sh*y+ch*z
            q = (origin[0]+cy*x+sy*z, origin[1]+y,
                 origin[2]-sy*x+cy*z)
            return prev(q) if prev else q
        self.transform = place
        try:
            yield
        finally:
            self.transform = prev

    def points(self, pts):
        base = len(self.verts)
        self.verts.extend(z_up(self.transform(p) if self.transform else p) for p in pts)
        return base

    @contextmanager
    def audio_window(self, cell=0):
        previous_id, previous_cell = self.window_id, self.window_cell
        self.window_count += 1
        self.window_id = self.window_count
        self.window_cell = cell
        try:
            yield
        finally:
            self.window_id, self.window_cell = previous_id, previous_cell

    def face(self, ids, mat, smooth=False, uv=None):
        if mat in WINDOW_MATERIALS:
            if self.window_id is None:
                raise ValueError(f"No fixture ID assigned to {mat}")
            # Authoring UV transports the window ID and optional spectrum cell to the packer.
            uv = [(self.window_id, self.window_cell)] * len(ids)
        if uv is not None:
            self.uv[len(self.faces)] = uv
        self.faces.append(tuple(ids))
        self.ids.append(self.slots.setdefault(mat, len(self.slots)))
        self.smooth.append(smooth)

    def finish(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.verts, [], self.faces)
        for m in self.slots:
            mesh.materials.append(self.materials[m])
        mesh.polygons.foreach_set("material_index", np.array(self.ids, dtype=np.int32))
        mesh.polygons.foreach_set("use_smooth", np.array(self.smooth, dtype=bool))
        if self.uv:
            data = mesh.uv_layers.new(name="Display UV", do_init=False).data
            for i, uvs in self.uv.items():
                for loop, uv in zip(mesh.polygons[i].loop_indices, uvs):
                    data[loop].uv = uv
        mesh.update()
        ob = bpy.data.objects.new(name, mesh)
        self.collection.objects.link(ob)
        self.reset()
        return ob

    def skin(self, rings, mat, smooth=True, caps=True):
        # Rings face the direction of travel; all side quads wind outwards.
        n = len(rings[0])
        base = self.points(p for row in rings for p in row)
        for j in range(len(rings)-1):
            m = mat[j] if isinstance(mat, list) else mat
            for i in range(n):
                a, b = base+j*n+i, base+j*n+(i+1)%n
                self.face((a, b, b+n, a+n), m, smooth)
        if caps:
            end = base+(len(rings)-1)*n
            self.face(range(base+n-1, base-1, -1), mat[0] if isinstance(mat, list) else mat)
            self.face(range(end, end+n), mat[-1] if isinstance(mat, list) else mat)

    def loft(self, layers, mat, smooth=True, caps=True):
        self.skin([[(x, y, z) for x, z in reversed(contour)] for y, contour in layers],
                  mat, smooth, caps)

    def slab(self, contour, y0, y1, mat):
        self.loft([(y0, contour), (y1, contour)], mat, False)

    def box(self, p, size, mat):
        x, y, z = p
        a, b, c = (v*.5 for v in size)
        self.slab([(x-a,z-c),(x+a,z-c),(x+a,z+c),(x-a,z+c)], y-b, y+b, mat)

    def pipe(self, path, r, mat, sides=10, closed=False, caps=True):
        path = list(map(Vector, path))
        n = len(path)
        tangents = []
        for i in range(n):
            prev = path[(i-1)%n] if i or closed else path[0]
            nxt = path[(i+1)%n] if i+1<n or closed else path[-1]
            tangents.append(((path[i]-prev).normalized()+(nxt-path[i]).normalized()).normalized())
        ref = min((Vector(a) for a in ((1,0,0),(0,1,0),(0,0,1))),
                  key=lambda a: max(abs(t.dot(a)) for t in tangents))
        rings = []
        for p, t in zip(path, tangents):
            u = t.cross(ref).normalized()
            v = t.cross(u)
            rings.append([p+r*(u*c+v*s) for c,s in circle(sides)])
        self.skin(rings+[rings[0]] if closed else rings, mat, caps=caps and not closed)

    def rod(self, a, b, r, mat, sides=10):
        self.pipe([a, b], r, mat, sides)

    def disc(self, x, y, z, radius, height, mat, sides=24):
        outline = [(x+radius*c, z+radius*s) for c,s in circle(sides)]
        self.loft([(y-height*.5, outline), (y+height*.5, outline)], mat)

    def ring(self, p, radius, wire, mat, n=36, sides=8, plane="xz"):
        x,y,z = p
        path = [(x+radius*c, y, z+radius*s) if plane == "xz" else
                (x+radius*c, y+radius*s, z) for c,s in circle(n)]
        self.pipe(path, wire, mat, sides, True)

    def oval(self, p, size, mat, n=28, belts=12):
        x,y,z = p
        a,b,c = size
        rings = []
        for i in range(1, belts):
            v = pi*i/belts
            rings.append([(x+a*sin(v)*u, y-b*cos(v), z-c*sin(v)*w) for u,w in circle(n)])
        skin_start = len(self.verts)
        self.skin(rings, mat, caps=False)
        for pole, reverse in [(y-b, True), (y+b, False)]:
            # Share the latitude vertices with the curved skin at the poles.
            base = skin_start if reverse else skin_start+(len(rings)-1)*n
            tip = self.points([(x,pole,z)])
            for i in range(n):
                a0, a1 = base+i, base+(i+1)%n
                self.face((tip,a1,a0) if reverse else (tip,a0,a1),mat,True)

    def screen(self, p, w, h, mat):
        x,y,z = p
        a = self.points([(x-w/2,y-h/2,z),(x+w/2,y-h/2,z),
                         (x+w/2,y+h/2,z),(x-w/2,y+h/2,z)])
        self.face(range(a,a+4), mat, uv=[(0,0),(1,0),(1,1),(0,1)])


WHITE, NAVY, BRASS = "Porcelain enamel", "Midnight hull", "Polished brass"
IVORY, STEEL, DARK = "Ivory fascia", "Stainless", "Graphite"
GLASS, TEAK, HONEY = "Balcony glass", "Teak", "Honey teak"

# Hull lines and the near-field sea ------------------------------------------------

def smooth(t):
    t = min(1., max(0., t))
    return t*t*(3-2*t)


def beam(x):
    # An elliptical afterbody, parallel midbody and long, concave clipper entry.
    if x < -8:
        return 2.85*sqrt(max(.07, 1-((x+8)/5.55)**2))
    if x < 5:
        return 2.85
    t = min(1., (x-5)/8.2)
    return .018+2.832*(1-t*t*(2.48-1.48*t))


def sheer(x):
    return 1.36+.57*smooth((x-7)/6.2)+.10*smooth((-x-8)/2)-.96*smooth((-x-10.1)/2.70)


def hull_point(x,y,side):
    bilge = np.interp(y, [-1.75,-1.68,-1.54,-1.3,-.95,-.55,-.15,.24,1.12,2],
                      [.045,.34,.59,.78,.88,.93,.959,.978,.993,1])
    rake = smooth((x-7)/6.2)*max(0.,1.93-y)*.38
    skeg = smooth((-x-6.8)/6.2)*max(0.,.40-y)*.75
    # Cut the afterbody back to a fine central skeg between the two screw discs.
    runout = 1-.93*smooth((-x-8.1)/3.27)*smooth((.12-y)/1.04)
    return (x-rake+skeg, y, side*beam(x)*bilge*runout)


def ocean(g):
    # A regular patch carries the hull and its wake. Each outer ring spends
    # its vertices around the perimeter instead of extending thin rows across
    # the whole ocean. This resolves offshore swell at the 28 mm lens as well.
    cells,rings,step,reach = 128,96,.22,188.
    line = cells+1
    axis = (np.arange(line)-cells/2)*step
    g.points((x,0,z) for z in axis for x in axis)
    def quad(a,b,c,d,parity):
        pair = ((a,b,d),(b,c,d)) if parity%2 else ((a,b,c),(a,c,d))
        for tri in pair:
            g.face(tri,"OceanWater",True)
    for row in range(cells):
        for col in range(cells):
            a = row*line+col
            quad(a,a+line,a+line+1,a+1,row+col)
    edge = ([(i,0) for i in range(cells)] + [(cells,i) for i in range(cells)] +
            [(cells-i,cells) for i in range(cells)] + [(0,cells-i) for i in range(cells)])
    inner = [z*line+x for x,z in edge]
    directions = np.asarray(edge)*(2/cells)-1
    ray_length = np.linalg.norm(directions,axis=1)
    i = np.arange(rings+1)
    radii = axis[-1]+step*i+(reach-axis[-1]-step*rings)*(i/rings)**3
    widths = np.maximum(np.diff(radii,prepend=radii[0]),np.diff(radii,append=radii[-1]))
    center_pitch = np.full(line*line,step)
    center_pitch[inner] = np.maximum(step,widths[0]*ray_length)
    pitches = [center_pitch]
    for ring,radius in enumerate(radii[1:],1):
        base = g.points((x,0,z) for x,z in radius*directions)
        outer = range(base,base+len(edge))
        for j in range(len(edge)):
            k = (j+1)%len(edge)
            quad(inner[j],inner[k],outer[k],outer[j],ring+j)
        pitches.append(np.maximum(2*radius/cells,widths[ring]*ray_length))
        inner = outer
    mesh = g.finish("Sea • open water and ship wake").data
    pitch = np.concatenate(pitches)
    corners = read_attribute(mesh.loops,"vertex_index",1,np.int32).ravel()
    uv = np.zeros((len(corners),2),dtype=np.float32)
    uv[:,0] = pitch[corners]/64
    mesh.uv_layers.new(name="Ocean sampling").data.foreach_set("uv",uv.ravel())


def inset_port(g, x0,x1,y0,y1,side, mat, tunnel=False):
    # Bridge the shell patch to a circular reveal. The glazing physically sits
    # inside the shell; the hole remains open through the original plating.
    x,y = (x0+x1)/2,(y0+y1)/2
    radius = .115 if tunnel else .058
    cs = circle(24)
    rings = []
    for level in range(5):
        pts = []
        for c,s in cs:
            if level == 0:
                k = 1/max(abs(c),abs(s))
                xx,yy = x+(x1-x)*c*k,y+(y1-y)*s*k
                if not tunnel:
                    yy = .38+(yy-.38)*(sheer(xx)-.38)/(sheer(x)-.38)
            else:
                rr = radius*(1.23,1.12,.91,.88)[level-1]
                xx,yy = x+rr*c,y+rr*s
            xx,yy,zz = hull_point(xx,yy,side)
            pts.append((xx,yy,zz+side*(0,.003,.013,.006,-.035)[level]))
        rings.append(pts if side>0 else pts[::-1])
    base = g.points(p for r in rings for p in r)
    for j,m in enumerate((mat,BRASS if not tunnel else DARK,BRASS if not tunnel else DARK,DARK)):
        for i in range(24):
            a,b = base+j*24+i,base+j*24+(i+1)%24
            g.face((a,b,b+24,a+24),m, j<1)
    g.face(range(base+96,base+120),"Wheelhouse glass" if not tunnel else DARK)
    if tunnel:
        for d in (-.064,0,.064):
            h = sqrt(.09**2-d*d)
            a,b = (Vector(hull_point(x+d,y+v,side)) for v in (-h,h))
            g.rod(a,b,.011,STEEL,8)
    else:
        # Overlap the aperture behind the plating so oblique rays still see the diffuser.
        lamp = []
        for dx, dy in ((-.105,-.105),(.105,-.105),(.105,.105),(-.105,.105)):
            xx,yy,zz = hull_point(x+dx,y+dy,side)
            lamp.append((xx,yy,zz-side*.070))
        a = g.points(lamp if side>0 else lamp[::-1])
        with g.audio_window():
            g.face(range(a,a+4),"Porthole lamp")


def railing(g,path,height=.22,spacing=.38,metal=STEEL,closed=False):
    path = list(map(Vector,path))
    if closed:
        path.append(path[0])
    for k,r in ((.38,.0065),(.70,.0065),(1.,.013)):
        g.pipe([p+UP*height*k for p in (path[:-1] if closed else path)],r,metal,
               8,closed)
    # Arc-length spacing also works on closely sampled curved rail paths.
    total = sum((b-a).length for a,b in zip(path,path[1:]))
    marks = np.linspace(0,total,max(2,round(total/spacing)+1))
    length,i = 0.,0
    for a,b in zip(path,path[1:]):
        dist = (b-a).length
        while i<len(marks) and marks[i]<=length+dist+1e-6:
            if not closed or i<len(marks)-1:
                p = a.lerp(b, float((marks[i]-length)/dist))
                g.rod(p,p+UP*height,.0135,metal,8)
            i+=1
        length+=dist


def hull(g):
    xs = list(np.linspace(-13.,13.2,107))
    def ys(x):
        top = sheer(x)
        return [-1.75,-1.71,-1.68,-1.62,-1.54,-1.43,-1.3,-1.14,-.95,-.80,
                -.50,-.34,-.15,.05,.24,.38, .38+(top-.38)*.23,
                .38+(top-.38)*.46,.38+(top-.38)*.66,.38+(top-.38)*.82,top]
    for side in (-1,1):
        grid = [[hull_point(x,y,side) for y in ys(x)] for x in xs]
        base = g.points(p for col in grid for p in col)
        stride = len(grid[0])
        for i,(x0,x1) in enumerate(zip(xs,xs[1:])):
            x = (x0+x1)/2
            for j in range(stride-1):
                m = ("Antifouling" if j<12 else "Boot topping" if j<14 else
                     NAVY if j<19 else WHITE)
                port = -9.9<x<8.0 and i%2==0 and j in (15,17)
                tunnel = i==95 and j==9
                if port or tunnel:
                    # Portholes are on the parallel sheer, avoiding stepped transom patches.
                    y0,y1 = ys(x)[j:j+2]
                    inset_port(g,x0,x1,y0,y1,side,m,tunnel)
                    continue
                a = base+i*stride+j
                ids = (a,a+stride,a+stride+1,a+1)
                g.face(ids if side>0 else ids[::-1],m,True)
        for frac,r,m in ((.82,.018,BRASS),(.98,.026,WHITE),(.94,.012,"Amber cove")):
            g.pipe([hull_point(x, .38+(sheer(x)-.38)*frac,side) for x in xs],
                   r,m,10)
    for i,x in enumerate(xs):
        if i:
            l,r = xs[i-1],x
            for upper in (False,True):
                ya,yb = (sheer(l),sheer(r)) if upper else (-1.75,-1.75)
                pts = [hull_point(l,ya,-1),hull_point(l,ya,1),
                       hull_point(r,yb,1),hull_point(r,yb,-1)]
                a = g.points(pts if upper else pts[::-1])
                g.face(range(a,a+4),TEAK if upper else "Antifouling")
    for x in (xs[0],xs[-1]):
        levels = ys(x)
        for j,(a,b) in enumerate(zip(levels,levels[1:])):
            pts = [hull_point(x,a,-1),hull_point(x,b,-1),hull_point(x,b,1),hull_point(x,a,1)]
            k = g.points(pts if x>0 else pts[::-1])
            g.face(range(k,k+4),TEAK if x<0 and j>=14 else
                   ("Antifouling" if j<12 else "Boot topping" if j<14 else WHITE))
    g.oval((12.15,-.92,0),(1.40,.70,.48),"Antifouling",60,28)
    g.finish("Shell plating • glazed scuttles, waterline and bulb")


def propeller(g,x,y,z, radius, small=False):
    metal = "Propeller bronze"
    n = 6 if small else 14
    for blade in range(5):
        rings = []
        for j in range(n+1):
            t = j/n
            ang = tau*blade/5+.67*t
            span = radius*(.17+.82*t)
            chord = radius*(.07+.28*sin(pi*t)**.65+.035*t)
            rr = []
            for c,s in circle(10):
                pitch = .82-.47*t
                offset = chord*c
                rr.append((x+offset*sin(pitch)+.019*radius*s,
                           y+span*cos(ang)-offset*cos(pitch)*sin(ang),
                           z+span*sin(ang)+offset*cos(pitch)*cos(ang)))
            rings.append(rr[::-1])
        # Span direction rotates; orient each foil section against its local tangent.
        v = [Vector(p) for p in rings[0][:3]]
        if (v[1]-v[0]).cross(v[2]-v[0]).dot(Vector(rings[-1][0])-v[0])<0:
            rings = [r[::-1] for r in rings]
        g.skin(rings,metal)
    g.oval((x,y,z),(radius*.39,radius*.19,radius*.19),metal,22,12)


def ground_tackle(g):
    for side in (-1,1):
        z = side*1.05
        g.rod((-11.43,-1.12,z),(-9.05,-.83,z*.77),.065,STEEL,20)
        propeller(g,-11.30,-1.12,z,.54)
        for dz in (-.32,.32):
            g.rod((-10.87,-1.05,z),(-10.06,-.54,z+dz),.061,"Antifouling",12)
        rudder = [(-12.17,z-.035),(-11.54,z-.064),(-11.41,z),(-11.54,z+.064),(-12.17,z+.035)]
        g.loft([(-1.64,rudder),(-.63,[(a+.09,b) for a,b in rudder])],"Antifouling")
        # Cant the hawse plate and anchor to match the pronounced bow flare.
        x = 10.4
        p = hull_point(x,1.22,side)
        along = side*(Vector(hull_point(x+.02,1.22,side))-Vector(hull_point(x-.02,1.22,side)))
        up = Vector(hull_point(x,1.24,side))-Vector(hull_point(x,1.20,side))
        yaw = atan2(-along.z,along.x)
        heel = atan2(up.x*sin(yaw)+up.z*cos(yaw),up.y)
        with g.frame(p,yaw,heel):
            g.loft([(-.16,rounded(-.31,.31,-.032,.038,.05)),
                    (.16,rounded(-.29,.29,-.032,.038,.05))],DARK)
            g.rod((-.10,.15,.065),(.08,-.17,.089),.033,STEEL)
            g.pipe([(-.13,-.10,.09),(-.10,-.19,.11),(.075,-.22,.11),
                    (.22,-.15,.11),(.23,-.065,.10)],.036,STEEL,12)
            for xx in (-.14,.23):
                g.oval((xx,-.088,.103),(.045,.082,.027),STEEL)
            for j in range(5):
                g.ring((-.11-j*.015,.18+j*.043,.068),.032,.008,BRASS,12,6,"xy")
    g.finish("Engineering • shafts, pitched screws, rudders and anchors")

# Accommodation, tender stations and terraced stern --------------------------------

def furniture_chair(g,x,y,z,yaw=0):
    with g.frame((x,y,z),yaw):
        for a in (-.052,.052):
            g.pipe([(a,.008,.040),(a,.081,.027),(a,.090,-.048),
                    (a,.16,-.066)],.007,STEEL,7)
            g.rod((a,.083,-.036),(a,.008,-.058),.007,STEEL,7)
        g.box((0,.088,0),(.116,.019,.102),"Canvas cream")
        g.box((0,.132,-.057),(.118,.070,.014),"Canvas jade")


def cafe_table(g,x,y,z,r=.077,h=.12,lamp=False):
    g.disc(x,y+.008,z,r*.52,.016,DARK,12)
    g.rod((x,y+.01,z),(x,y+h,z),r*.12,STEEL,8)
    g.disc(x,y+h,z,r,.014,HONEY,18)
    if lamp:
        g.rod((x,y+h,z),(x,y+h+.065,z),.010,BRASS,8)
        g.oval((x,y+h+.081,z),(.039,.033,.039),"Opal lamp",14,7)


def stairs(g,start,end,width,steps):
    a,b = Vector(start),Vector(end)
    delta = b-a
    run = hypot(delta.x,delta.z)
    with g.frame(a,atan2(-delta.z,delta.x)):
        for i in range(steps):
            s = (i+.5)/steps*run
            yy = (i+1)/steps*delta.y
            g.box((s,yy-.039,0),(run/steps+.008,.078,width),WHITE)
            g.box((s,yy+.006,0),(run/steps-.003,.012,width+.009),HONEY)
        for side in (-1,1):
            z = side*(width/2-.012)
            railing(g,[(0,.02,z),(run,delta.y+.02,z)],.19,.30)


def marina(g):
    deck = rounded(-13.,-11.80,-1.48,1.48,.26,.30)
    g.slab(deck,.48,.54,HONEY)
    for i in range(19):
        z = (i-9)*.142
        g.box((-12.46,.543,z),(.91,.006,.007),"Deck caulk")
    for side in (-1,1):
        stairs(g,(-12.70,.54,side*1.07),(-10.67,sheer(-10.67)+.02,side*1.83),.46,12)
        for x in (-12.49,-11.92):
            p = hull_point(x,.45,side)
            g.oval((p[0],.40,p[2]+side*.03),(.11,.22,.103),DARK,18,10)
        railing(g,[(-12.8,.54,side*1.29),(-12.3,.54,side*1.44)],.20)
    for i in range(7):
        x = -11.72+.18*i
        g.box((x,sheer(x)+.012,0),(.095,.024,1.55),HONEY)
    g.finish("Marina • bathing platform and twin transom stairs")


def tender(g,x,side):
    z = side*2.48
    with g.frame((x,1.60,z),0 if side==1 else pi):
        # Rounded tender shell, rubbing strake, cabin and crowned canopy share stations.
        layers = [(-.113,.68,.10),(-.096,.83,.16),(-.045,.89,.254),(.065,.90,.273),
                  (.090,.89,.273),(.12,.84,.254),(.135,.74,.225),
                  (.254,.61,.177),(.284,.55,.153),(.301,.44,.124)]
        rings = [(h, rounded(-a,a,-b,b,a*.40,b*.92,6)) for h,a,b in layers]
        g.loft(rings,["Tender vermilion","Tender vermilion","Tender vermilion",DARK,
                      "Safety saffron","Tender vermilion","Wheelhouse glass",
                      "Safety saffron","Tender vermilion"])
        for s in (-1,1):
            # Narrow demi-hulls land on the cradle either side of the tunnel.
            g.oval((-.008,-.111,s*.126),(.784,.087,.085),"Tender vermilion",24,9)
            for j in range(7):
                u = -.53+j*.17
                g.rod((u,.133,s*.222),(u*.86,.255,s*.177),.012,WHITE,8)
            g.pipe([(-.73,.128,s*.196),(-.53,.130,s*.231),(.53,.130,s*.231),
                    (.73,.128,s*.196)],.012,WHITE,8)
        g.box((0,.305,0),(.27,.019,.16),WHITE)
        for u in (-.39,.39):
            g.disc(u,.3,0,.049,.020,WHITE,14)
        g.rod((-.72,-.13,0),(.68,-.14,0),.025,DARK,10)
        propeller(g,-.72,-.144,0,.061,True)
        for u in (-.58,.58):
            g.box((u,-.195,-.02),(.105,.08,.46),DARK)
            g.box((u,.004,-.365),(.14,.45,.12),WHITE)
            g.pipe([(u,.15,-.37),(u,.46,-.38),(u,.51,-.32),
                    (u,.51,.01),(u,.465,.085)],.044,WHITE,12)
            g.rod((u,.46,.081),(u,.295,.062),.009,STEEL,8)
            g.rod((u,.08,-.36),(u,.48,-.17),.019,STEEL,8)
            g.rod((u-.058,.461,.079),(u+.058,.461,.079),.048,DARK,16)
            for a in (-.048,.048):
                g.rod((u+a-.008,.461,.079),(u+a+.008,.461,.079),.054,BRASS,16)
            for a in (-.038,-.019,0,.019,.038):
                g.rod((u+a,.20,-.37),(u+a+.012,.20,-.37),.072,STEEL,12)
        g.box((0,-.18,-.28),(1.62,.035,.24),TEAK)


def promenade(g):
    shell = rounded(-10.63,8.42,-2.16,2.16,.85,.55,12)
    g.slab(shell,1.35,1.405,HONEY)
    for side in (-1,1):
        for i in range(24):
            x = -9.79+i*.745
            with g.frame((x,1.40,side*1.99),0 if side==1 else pi), g.audio_window():
                g.box((0,.40,0),(.727,.78,.016),"Ocean glazing")
                g.box((-.364,.40,.016),(.035,.82,.042),STEEL)
                g.box((0,.795,.012),(.725,.036,.045),IVORY)
                g.box((0,.40,-.56),(.751,.80,.037),"Cabin recess")
                g.box((0,.48,-.534),(.61,.43,.013),
                      ("Cabin amber","Cabin ivory","Gallery dim")[i%3])
                g.rod((-.30,0,-.35),(-.30,.84,-.35),.040,WHITE,14)
                g.box((0,.78,-.12),(.69,.030,.024),"Amber cove")
                cafe_table(g,0,0,-.29,.135,.22,True)
                for a in (-.22,.22):
                    furniture_chair(g,a,0,-.27,pi/2 if a>0 else -pi/2)
        path = [hull_point(x,sheer(x)+.012,side) for x in np.linspace(-10.7,12.93,74)]
        railing(g,path,.21,.43)
        # Keep the full boat and its cradle inside the launch bay. The rail
        # turns in at the bow and the deck rises under the aft propellers.
        for station in np.linspace(-8.02,5.32,8):
            tender(g,station,side)
    g.finish("Promenade • dining galleries and sixteen gravity-davit tenders")


def suite(g,w,lit,chair):
    # Local +Z is always outboard, and Y=0 is the finished floor.
    g.box((0,.091,.0),(w-.017,.175,.018),GLASS)
    g.rod((-w/2,.19,0),(w/2,.19,0),.014,STEEL,9)
    for a in (-w*.46,w*.46):
        g.box((a,.09,-.007),(.018,.18,.030),STEEL)
    g.box((-w*.493,.166,-.15),(.018,.325,.31),"Privacy glass")
    g.box((0,.224,-.55),(w,.444,.023),"Cabin recess")
    panel = ("Cabin amber","Cabin ivory","Cabin moon","Cabin curtain")[lit]
    g.box((.045,.217,-.530),(w*.73,.365,.015),panel)
    g.box((0,.429,-.438),(w*.93,.019,.208),panel)
    g.box((-.489*w,.217,-.448),(.020,.419,.213),"Cabin recess")
    for a in (-.41,-.36,.37):
        g.box((a*w,.222,-.502),(.054,.412,.03),"Curtain")
    for a in (-.445,0,.445):
        g.box((a*w,.213,-.328),(.021,.425,.028),DARK)
    for s in (-1,1):
        g.box((s*w*.223,.211,-.348),(w*.418,.389,.016),"Ocean glazing")
    for h in (.018,.422):
        g.box((0,h,-.329),(w*.912,.024,.03),DARK)
    g.box((w*.035,.18,-.307),(.009,.051,.014),BRASS)
    # Projecting reading lights and pleated drapery articulate the door reveals.
    g.rod((-w*.355,.292,-.49),(-w*.355,.292,-.443),.012,BRASS,8)
    g.oval((-w*.355,.302,-.441),(.030,.041,.026),
           "Curtain" if lit==3 else "Cabin ivory",12,6)
    for j in range(4):
        g.box(((.314+j*.018)*w,.214,-.486+(j%2)*.009),
              (.013,.366,.021),"Curtain")
    if chair:
        furniture_chair(g,-w*.20,.005,-.144,.15)
        cafe_table(g,w*.18,.002,-.15,.065,.108)


def tier_profile(level):
    # The top two passenger galleries end against the aft wheelhouse bulkhead.
    forward = (8.90,8.50,8.10,6.64,6.46)[level]
    return -11.34+level*.48,forward,2.70-level*.108


def deck_with_well(g,shape,y0,y1,mat):
    """Clip the deck and its fascia around the same through-opening on both levels."""
    def clipped(poly,axis,limit,keep):
        out = []
        for a,b in zip(poly,poly[1:]+poly[:1]):
            da,db = keep*(a[axis]-limit),keep*(b[axis]-limit)
            if da>=0:
                out.append(a)
            if da*db<0:
                t = da/(da-db)
                out.append(tuple(p+(q-p)*t for p,q in zip(a,b)))
        return out
    a,d = -3.5,-.30
    for part in [clipped(shape,0,a,-1),clipped(shape,0,d,1)]:
        g.slab(part,y0,y1,mat)
    middle = clipped(clipped(shape,0,a,1),0,d,-1)
    for side in (-1,1):
        g.slab(clipped(middle,1,side*.95,side),y0,y1,mat)


def balconies(g):
    for level in range(5):
        x0,x1,b = tier_profile(level)
        y = 2.29+level*.478
        shape = rounded(x0,x1,-b,b,.74,.43,12)
        deck = deck_with_well if level==4 else Geometry.slab
        deck(g,shape,y-.085,y,"Ivory fascia")
        # Narrow contrasting scupper reveal under the cantilevered floor.
        deck(g,rounded(x0+.018,x1-.018,-b+.016,b-.016,.73,.42),
             y-.105,y-.086,NAVY)
        for side in (-1,1):
            start,end = x0+.77,x1-.77
            w = (end-start)/SPECTRUM_COLUMNS
            for i in range(SPECTRUM_COLUMNS):
                x = start+(i+.5)*w
                key = (i*37+level*19+side*7)%100
                cell = 1+level*SPECTRUM_COLUMNS+i
                with g.frame((x,y+.001,side*(b-.045)),0 if side>0 else pi), g.audio_window(cell):
                    suite(g,w,3 if key<28 else (i*7+level*3+side)%3,side>0)
        # Four wide bands continue the spectrum across each end of the deck.
        for aft in (True,False):
            x = x0+.035 if aft else x1-.035
            for i in range(4):
                w = (2*b-.92)/4
                z = -b+.46+(i+.5)*w
                column = i if aft else 3-i
                cell = 1+5*SPECTRUM_COLUMNS+level*4+column
                with g.frame((x,y,z),-pi/2 if aft else pi/2), g.audio_window(cell):
                    suite(g,w,(i+level)%4,aft)
        # Connect side and end glazing with curved quarter-circle windbreaks.
        for idx in range(4):
            arc = shape[idx*13:(idx+1)*13]
            path = [(x,y+.008,z) for x,z in arc]
            g.pipe([(x,y+.19,z) for x,z in arc],.015,STEEL,9)
            for a,c in zip(path,path[1:]):
                glass_span(g,a,c,.175,.012,GLASS)
        g.finish(f"Hotel deck {6+level} • staterooms and wraparound galleries")


def glass_span(g,a,b,h,thickness,mat):
    a,b = Vector(a),Vector(b)
    d = b-a
    with g.frame((a+b)*.5,atan2(-d.z,d.x)):
        g.box((0,h*.5,0),(hypot(d.x,d.z),h,thickness),mat)

# Bridge, forecastle and Lido -----------------------------------------------------

def bridge(g):
    outline = rounded(6.75,9.46,-2.12,2.12,.78,.48,12)
    g.loft([(3.79,rounded(6.93,9.02,-1.88,1.88,.65,.46,12)),
            (3.925,outline)],WHITE)
    # Panoramic glazing rakes outwards to a projecting visor.
    for idx in range(len(outline)):
        a = outline[idx]
        b = outline[(idx+1)%len(outline)]
        count = max(1,round(hypot(b[0]-a[0],b[1]-a[1])/.37))
        for j in range(count):
            def end(t):
                x,z = a[0]+(b[0]-a[0])*t, a[1]+(b[1]-a[1])*t
                return Vector((x,3.93,z)),Vector((8.0+(x-8)*1.085,4.49,z*1.04))
            lo,hi = end(j/count)
            lb,hb = end((j+1)/count)
            inward = Vector((-(b[1]-a[1]),0,b[0]-a[0])).normalized()*.016
            g.skin([[lb,hb,hi,lo],[lb+inward,hb+inward,hi+inward,lo+inward]],
                   "Wheelhouse glass",False)
            if j==0 and idx%3 or count>1:
                g.rod(lo,hi,.020,IVORY,10)
    g.loft([(4.49,rounded(6.58,9.65,-2.30,2.30,.79,.54,12)),
            (4.55,rounded(6.58,9.65,-2.30,2.30,.79,.54,12)),
            (4.64,rounded(6.69,9.54,-2.20,2.20,.77,.51,12))],[NAVY,WHITE])
    for side in (-1,1):
        contour = rounded(7.52,8.90,min(side*1.91,side*3.45),
                          max(side*1.91,side*3.45),.21,.24)
        g.slab(contour,3.835,3.925,IVORY)
        for xx in (7.75,8.56):
            g.rod((xx-.16,3.79,side*1.87),(xx,3.85,side*3.28),.052,WHITE,14)
        # Clip each edge at the wheelhouse side. Joining a filtered list can
        # draw a diagonal glass panel across the walking surface at the seam.
        for (ax,az),(bx,bz) in zip(contour,contour[1:]+contour[:1]):
            limit = 2.23
            da,db = side*az-limit,side*bz-limit
            if max(da,db)<=0:
                continue
            if min(da,db)<0:
                t = da/(da-db)
                cut = (ax+(bx-ax)*t,side*limit)
                if da<0:
                    ax,az = cut
                else:
                    bx,bz = cut
            glass_span(g,(ax,3.925,az),(bx,3.925,bz),.24,.017,GLASS)
        with g.frame((8.37,3.86,side*3.49),0 if side>0 else pi):
            g.box((0,.016,0),(.18,.145,.09),DARK)
            g.oval((0,.026,.049),(.070,.046,.028),
                   "Sidelight green" if side>0 else "Sidelight red",20,10)
            g.box((0,.094,.035),(.20,.022,.15),WHITE)
        g.box((8.55,4.12,side*1.36),(.41,.32,.89),DARK)
        for j in range(3):
            g.box((8.36,4.29,side*(1.05+j*.29)),(.045,.16,.212),"Pool light")
        furniture_chair(g,8.17,3.925,side*1.35,pi/2)
    g.finish("Pilot house • cantilevered bridge wings and ECDIS")


def forecastle(g):
    # The pad sits above the rising sheer, and tapers into the forward rail.
    cx,h = 10.78,1.93
    shape = [(cx+1.29*c,.87*s) for c,s in circle(64)]
    g.slab(shape,h-.066,h,NAVY)
    g.disc(cx,h+.006,0,.784,.012,"Lagoon enamel",72)
    g.ring((cx,h+.016,0),.683,.014,"Canvas cream",80,8)
    for z in (-.155,.155):
        g.box((cx,h+.020,z),(.60,.008,.067),"Canvas cream")
    g.box((cx,h+.020,0),(.071,.008,.25),"Canvas cream")
    for j,(c,s) in enumerate(circle(24)):
        a = Vector((cx+1.28*c,h-.038,.86*s))
        b = Vector((cx+1.39*c,h+.010,.96*s))
        g.rod(a,b,.012,STEEL,8)
        if j%2==0:
            g.oval(a+UP*.060,(.033,.022,.033),"Sidelight green",12,7)
    for t in (.30,.65,1.):
        g.pipe([(cx+(1.28+.11*t)*c,h-.038+.048*t,(.86+.1*t)*s)
                for c,s in circle(48)],.006,STEEL,6,True)
    for side in (-1,1):
        # Windlass, flanged cable lifter, bitts and a Flemish rope coil.
        x,z = 9.40,side*1.09
        floor = sheer(x)+.01
        g.box((x,floor+.07,z),(.47,.14,.31),DARK)
        g.rod((x,floor+.22,z-.21),(x,floor+.22,z+.21),.12,STEEL,20)
        for i in range(7):
            zz = z+(i-3)*.058
            g.rod((x,floor+.22,zz-.009),(x,floor+.22,zz+.009),
                  .145 if i in (0,6) else .122,BRASS,20)
        for px,pz in [(10.10,side*1.24),(11.84,side*.56),(12.24,side*.37)]:
            by = sheer(px)
            g.box((px,by+.023,pz),(.31,.046,.14),DARK)
            for dx in (-.091,.091):
                g.disc(px+dx,by+.089,pz,.042,.13,STEEL,14)
                g.disc(px+dx,by+.159,pz,.054,.018,STEEL,14)
        rope = []
        for j in range(125):
            t = j/124
            r = .024+.151*t
            rope.append((9.65+r*cos(tau*4*t),sheer(9.65)+.026,side*.67+r*sin(tau*4*t)))
        g.pipe(rope,.012,HONEY,7)
    path = [(9.57-.29*cos(t),sheer(9.3)+.027,1.23*sin(t)) for t in np.linspace(-1.30,1.30,20)]
    for a,b in zip(path,path[1:]):
        glass_span(g,a,b,.27,.018,GLASS)
    g.pipe([Vector(p)+UP*.27 for p in path],.017,STEEL)
    g.finish("Forecastle • helideck netting, windlasses and mooring gear")


def lounger(g,x,z,yaw,shade):
    with g.frame((x,4.69,z),yaw):
        for side in (-1,1):
            s = side*.101
            g.pipe([(-.27,.052,s),(-.255,.107,s),(.035,.108,s),
                    (.18,.247,s),(.245,.271,s)],.014,HONEY,9)
            g.pipe([(-.212,.093,s),(-.195,.017,s),(-.15,.014,s),
                    (.11,.014,s),(.162,.175,s)],.009,STEEL,8)
        for i in range(10):
            t = i/9
            xx = -.25+t*.478
            yy = .111+max(0,xx-.032)*.83
            g.box((xx,yy,0),(.038,.019,.201),HONEY)
        g.box((-.10,.138,0),(.28,.038,.182),shade)
        for i in range(6):
            g.box((.055+i*.030,.147+i*.025,0),(.031,.040,.184),shade)
        g.oval((.186,.277,0),(.042,.038,.093),"Canvas cream",16,8)


def parasol(g,x,z):
    floor = 4.68
    g.disc(x,floor+.029,z,.104,.058,IVORY,20)
    g.rod((x,floor+.05,z),(x,floor+.61,z),.014,BRASS,12)
    for i in range(8):
        a,b = tau*i/8,tau*(i+1)/8
        m = "Canvas jade" if i%2 else "Canvas cream"
        # Broad alternating gores arch over the brass spokes, with hanging valances.
        def rim(t,k):
            ang = a+(b-a)*t
            r = k*.403*(.932+.068*abs(2*t-1))
            return (x+r*cos(ang),floor+.64-.148*k**1.6-.019*sin(pi*t)*k,z+r*sin(ang))
        for j in range(4):
            t,v = j/4,(j+1)/4
            p = g.points([rim(0,0),rim(v,.48),rim(t,.48)])
            g.face(range(p,p+3),m,True)
            p = g.points([rim(t,.48),rim(v,.48),rim(v,1),rim(t,1)])
            g.face(range(p,p+4),m,True)
            u,w = Vector(rim(t,1)),Vector(rim(v,1))
            p = g.points([u,w,w-UP*.033,u-UP*.033])
            g.face(range(p,p+4),m)
        g.rod((x,floor+.525,z),rim(0,1),.007,BRASS,7)
        for k in (.69,.78,.87,.96):
            g.pipe([Vector(rim(t,k))-UP*.018 for t in np.linspace(0,1,5)],.006,HONEY,6)
    g.oval((x,floor+.65,z),(.025,.025,.025),BRASS,12,6)


def pool_deck(g):
    y = 4.68
    x0,x1,b = -9.37,6.54,2.25
    a,d = -3.5,-.3
    deck_with_well(g,rounded(x0,x1,-b,b,.80,.45,12),y-.105,y,HONEY)
    # Long caulk seams stop at both the pool cutout and the curved deck ends.
    for z in np.arange(-2.10,2.101,.113):
        edge = .80*(1-sqrt(max(0,1-(max(0,abs(z)-(b-.45))/.45)**2)))
        spans = [(x0+edge+.04,x1-edge-.04)] if abs(z)>.96 else [(x0+edge+.04,a),(d,x1-edge-.04)]
        for l,r in spans:
            g.box(((l+r)/2,y+.002,z),(r-l,.004,.006),"Deck caulk")
    # Basin floor, four walls, mosaic bands and shallow ledge are below transmissive water.
    g.box((-1.9,4.151,0),(3.20,.058,1.90),"Basin mosaic")
    for s in (-1,1):
        g.box((-1.9,4.435,s*.942),(3.20,.51,.016),"Basin mosaic")
        g.box((-1.9,4.70,s*.961),(3.30,.04,.082),IVORY)
        g.box((-1.9,4.481,s*.928),(3.14,.017,.012),"Pool light")
        for i in range(40):
            g.box((a+.04+i*.08,4.40,s*.930),(.033,.044,.010),"Ceramic aqua")
    for x in (a,d):
        g.box((x,4.435,0),(.02,.51,1.90),"Basin mosaic")
        g.box((x,4.70,0),(.08,.04,1.85),IVORY)
    g.box((-3.25,4.285,0),(.46,.20,1.84),"Ceramic aqua")
    for i in range(21):
        g.box((a+.10+i*.15,4.183,0),(.012,.006,1.86),"Ceramic aqua")
    for i in range(12):
        g.box((-1.90,4.188,-.855+i*.15),(3.15,.005,.010),"Ceramic aqua")
    g.slab(rounded(a+.012,d-.012,-.931,.931,.065),4.571,4.58,"PoolWater")
    for xx in (-2.93,-.80):
        for x in (xx-.075,xx+.075):
            g.pipe([(x,4.692,1.07),(x,4.83,1.06),(x,4.868,1.015),
                    (x,4.864,.936),(x,4.824,.891),(x,4.262,.891)],.014,STEEL,10)
        for h in (4.31,4.40,4.49,4.58):
            g.rod((xx-.075,h,.891),(xx+.075,h,.891),.013,STEEL,10)
    for s in (-1,1):
        x,z = -4.25,s*1.42
        profile = [(4.68,.47),(4.72,.49),(4.92,.49),(4.96,.48),(4.96,.382),
                   (4.92,.37),(4.77,.35)]
        g.loft([(h,[(x+r*c,z+r*t) for c,t in circle(64)]) for h,r in profile],
               [DARK,TEAK,BRASS,IVORY,"Basin mosaic","Ceramic aqua"],caps=False)
        g.disc(x,4.77,z,.35,.014,"Basin mosaic",48)
        g.disc(x,4.902,z,.369,.008,"PoolWater",64)
        g.ring((x,4.87,z),.366,.012,"Pool light",48)
        for c,t in circle(36):
            g.rod((x+.49*c,4.725,z+.49*t),(x+.49*c,4.915,z+.49*t),.008,HONEY,7)
        for i in range(8):
            lounger(g,-3.44+i*.305,s*1.58,pi/2*s,"Canvas cream" if i%3 else "Canvas jade")
        for i in range(4):
            lounger(g,3.38+i*.47,s*1.70,pi/2*s,"Canvas jade" if i%2 else "Canvas cream")
        for xx in (-3.16,-1.49,4.10):
            parasol(g,xx,s*1.96)
    cut = rounded(x0+.035,x1-.035,-b+.035,b-.035,.76,.43,12)
    # Leave two gates where the sweep stairs reach the aft edge.
    for i,(xa,za) in enumerate(cut):
        xb,zb = cut[(i+1)%len(cut)]
        if abs(xa-xb)<1e-6 and xa<x0+.06 and abs(za-zb)>2:
            for lo,hi in [(min(za,zb),-1.76),(-1.35,1.35),(1.76,max(za,zb))]:
                railing(g,[(xa,y,lo),(xa,y,hi)],.245,.4)
    # Run the rest of the rail as one path to keep posts evenly spaced on the arcs.
    gap = min(range(len(cut)),key=lambda i: (cut[i][0]+cut[(i+1)%len(cut)][0]))
    seq = cut[gap+1:]+cut[:gap+1]
    railing(g,[(x,y,z) for x,z in seq],.245,.40)
    for x in np.linspace(-8.7,x1-.57,20):
        for s in (-1,1):
            z = s*2.16
            g.disc(x,y+.07,z,.034,.14,DARK,12)
            g.disc(x,y+.146,z,.030,.036,"Opal lamp",12)
    g.finish("Lido • teak, tiled pools, striped parasols and sun beds")

# Crown structures, registry signs and moving actors ------------------------------

def spa_bar(g):
    x = -8.39
    for s in (-1,1):
        g.rod((x-.38,4.68,s*.79),(x-.38,5.48,s*.79),.045,BRASS,14)
    for y,w,d,m in [(4.86,.44,1.88,TEAK),(5.065,.49,1.97,"Bar opal"),
                     (5.112,.54,2.02,HONEY)]:
        g.slab(rounded(x-w/2,x+w/2,-d/2,d/2,.18,.23),y-(.18 if y<5 else .025),
               y+(.18 if y<5 else .025),m)
    g.loft([(5.45,rounded(x-.57,x+.51,-1.27,1.27,.32,.36)),
            (5.52,rounded(x-.63,x+.57,-1.30,1.30,.35,.38)),
            (5.58,rounded(x-.54,x+.48,-1.20,1.20,.30,.33))],[IVORY,"Lagoon enamel"])
    for i in range(6):
        z = -.82+i*.327
        cafe_table(g,x+.51,4.68,z,.102,.25)
        g.disc(x+.51,4.95,z,.10,.030,"Canvas jade",20)
    for s in (-1,1):
        with g.frame((x,5.47,s*1.285),0 if s>0 else pi):
            g.screen((0,0,0),.69,.16,"Lido sign")
    # Sweeping outer stairs use solid treads and segmented curved glass stringers.
    for side in (-1,1):
        path = []
        for i in range(16):
            t = i/15
            x = -10.42+1.08*t
            z = side*(1.55+.35*sin(pi*t))
            y = 3.724+.956*t
            path.append((x,y,z))
            angle = atan2(-side*.35*pi*cos(pi*t),1.08)
            with g.frame((x,y,z),angle):
                g.box((0,-.036,0),(.148,.072,.37),WHITE)
                g.box((0,.005,0),(.144,.01,.37),HONEY)
        edge = [(x,y,z+side*.18) for x,y,z in path]
        for a,b in zip(edge,edge[1:]):
            glass_span(g,a,b,.17,.014,GLASS)
        g.pipe([Vector(p)+UP*.19 for p in edge],.012,STEEL)
        g.slab(rounded(-10.60,-9.80,min(side*1.32,side*1.78),
                       max(side*1.32,side*1.78),.045),3.66,3.724,HONEY)
    g.finish("Lido • Sky Bar and sweep stairs")


def funnel(g):
    # Swept fairing with a pinched waist and two independent open exhaust throats.
    sections = [(4.68,-5.91,1.46,1.02),(4.79,-5.94,1.48,1.02),
                (5.02,-5.95,1.37,.97),(5.18,-5.97,1.34,.92),
                (5.24,-5.99,1.32,.90),(5.58,-6.09,1.23,.82),
                (6.46,-6.28,1.07,.70),(6.72,-6.34,1.03,.65),
                (6.81,-6.35,1.00,.63),(6.91,-6.36,.94,.61)]
    def outline(x,a,b):
        return [(x+a*c*(1-.10*s*s), b*s*(1-.12*c)) for c,s in circle(64)]
    g.loft([(y,outline(x,a,b)) for y,x,a,b in sections],
           [WHITE,HONEY,WHITE,BRASS,NAVY,NAVY,NAVY,BRASS,DARK])
    for s in (-1,1):
        for j in range(12):
            x = -6.89+j*.153
            c = (x+5.97)/1.34
            z = s*.92*sqrt(max(.04,1-c*c))*(1-.12*c)
            g.pipe([(x+.10,5.15,z+.018*s),(x+.026,5.36,z*.973+.028*s),
                    (x-.030,5.48,z*.95+.023*s)],.026,STEEL,9)
        # Foils sweep aft and outboard, broad at their root and knife-edged at the tip.
        sections = []
        for i in range(23):
            t = i/22
            x = -6.12-1.15*t
            y = 6.05+.64*t+.34*t*t
            z = s*(.50+1.01*t)
            a,b = .95*(1-.92*t), .44*(1-.82*t)
            ring = [(x+a*c, y+b*v+.14*c, z) for c,v in circle(32)]
            sections.append(ring if s>0 else ring[::-1])
        g.skin(sections,NAVY)
        for offset,mat,r in [(0,BRASS,.042),(.058,"Landmark neon",.023)]:
            g.pipe([(-6.12-1.15*t+.92*(1-.92*t),
                     6.05+.64*t+.34*t*t+.14+offset,s*(.51+1.01*t))
                    for t in np.linspace(0,1,26)],r,mat,12)
        with g.frame((-5.96,6.04,s*.80),0 if s>0 else pi):
            g.box((0,0,0),(.74,.40,.038),BRASS)
            g.screen((0,0,.021),.70,.36,"Crest")
    for x,y,z in STEAM:
        tube = [(6.82,.255),(7.19,.265),(7.28,.278),(y,.284),
                (y,.222),(7.23,.214),(6.98,.204)]
        g.loft([(h,[(x+r*c,z+r*s) for c,s in circle(52)]) for h,r in tube],
               [DARK,STEEL,DARK,STEEL,DARK,DARK],caps=False)
        g.disc(x,6.984,z,.205,.014,DARK,48)
        for i in range(16):
            c,s = circle(16)[i]
            g.rod((x+.262*c,6.93,z+.262*s),(x+.268*c,7.18,z+.268*s),.009,STEEL,7)
    g.finish("Uptakes • swallowtail foils, louver banks and twin exhaust rims")


def mast(g):
    x = 6.34
    g.loft([(4.66,rounded(x-.72,x+.59,-.70,.70,.23)),
            (5.02,rounded(x-.61,x+.46,-.58,.58,.22)),
            (5.17,rounded(x-.56,x+.39,-.51,.51,.19))],[WHITE,NAVY])
    rings = []
    for h,c,w,b in [(5.15,6.34,.40,.32),(5.48,6.35,.33,.28),
                    (6.58,6.17,.22,.20),(7.22,6.05,.15,.15),(7.98,5.96,.075,.08)]:
        rings.append((h,rounded(c-w,c+w,-b,b,.045,.04,4)))
    g.loft(rings,[WHITE,WHITE,WHITE,IVORY])
    for s in (-1,1):
        z = s*1.15
        g.disc(5.76,4.88,z,.245,.40,WHITE,32)
        g.loft([(5.06,rounded(5.49,6.03,z-.26,z+.26,.18)),
                (5.20,rounded(5.43,6.09,z-.32,z+.32,.20))],NAVY)
        g.oval((5.76,5.48,z),(.365,.365,.365),IVORY,40,20)
        g.ring((5.76,5.45,z),.363,.009,WHITE,48,7)
        a,b = Vector((6.13,6.71,s*.11)),Vector((6.13,6.71,s*1.27))
        for h in (0,.16):
            g.rod(a+UP*h,b+UP*h,.024,WHITE,12)
        for i in range(6):
            g.rod(a.lerp(b,i/6)+UP*(.16*(i%2)),a.lerp(b,(i+1)/6)+UP*(.16*((i+1)%2)),.015,STEEL)
        g.rod((6.22,6.18,s*.12),b,.027,STEEL)
        g.rod(b,b+UP*.36,.016,STEEL)
        g.oval(b+UP*.38,(.048,.044,.048),"Opal lamp",14,8)
        for j in range(2):
            g.box((6.24,6.70,z+j*.09*s),(.15,.09,.075),DARK)
            g.box((6.319,6.692,z+j*.09*s),(.008,.063,.060),"Opal lamp")
    for _,_,(cx,h,z) in ACTORS[1:3]:
        g.rod((cx,h-.24,0),(cx,h-.105,z),.044,WHITE)
        g.disc(cx,h-.063,z,.102,.126,DARK,24)
    g.rod((5.96,7.94,0),(5.96,8.17,0),.032,STEEL,12)
    g.disc(5.96,8.077,0,.060,.074,"Opal lamp",20)
    g.oval((5.96,8.20,0),(.051,.060,.051),"Sidelight red",20,10)
    for _,_,(px,h,z) in ACTORS[3:]:
        start = (px if px>0 else px+.35,sheer(px) if px>0 else .55,z)
        g.rod(start,(px,h,z),.023,STEEL,12)
        g.oval((px,h+.025,z),(.035,.036,.035),BRASS,14,7)
    g.finish("Navigation • signal mast, jackstaffs and VSAT radomes")


def panel_shell(g,x,y,z,w,h,depth,corner,mat):
    # Extrude in display-local +Z. A bevelled perimeter frames an untouched planar face.
    outline = rounded(-w/2,w/2,-h/2,h/2,corner,corner,8)
    rings = []
    for zz,shrink in [(z-depth,.972),(z-depth+.035,1),(z-.032,1),(z,.982)]:
        rings.append([(x+a*shrink,y+b*shrink,zz) for a,b in outline])
    g.skin(rings,mat,False)


CROWN_BOARD_POSITION = (.66,0,.22)
CROWN_BOARD_CENTER_Y = 6.38
CROWN_CABINET_RISE = .40


def billboard(g):
    # Both screens stand vertically in the ship's starboard plane.
    with g.frame(CROWN_BOARD_POSITION,0):
        with g.frame((0,CROWN_CABINET_RISE,0),0):
            panel_shell(g,0,CROWN_BOARD_CENTER_Y,-.026,5.65,2.35,.32,.091,DARK)
            panel_shell(g,0,CROWN_BOARD_CENTER_Y,-.008,5.49,2.23,.075,.035,NAVY)
            g.screen((0,CROWN_BOARD_CENTER_Y,0),5.40,2.15,"Lyrics")
            panel_shell(g,0,5.08,-.019,5.34,.406,.20,.045,DARK)
            g.screen((0,5.08,.003),5.20,.34,"Ticker")
            g.box((0,7.568,-.12),(5.82,.105,.51),DARK)
            g.box((0,7.616,-.12),(5.82,.012,.51),BRASS)
            for i in range(4):
                g.disc(-2.16+i*1.44,7.506,.042,.051,.019,"Opal lamp",20)
            for side in (-1,1):
                x = side*2.772
                g.rod((x,5.32,-.015),(x,7.43,-.015),.037,STEEL,14)
                g.rod((x,5.34,.012),(x,7.41,.012),.023,"Ice neon",14)
                for h in (5.32,6.38,7.43):
                    g.disc(x,h,-.013,.044,.044,BRASS,16)
            # The Warren girder follows the cabinet so its equipment stays aligned.
            for zz in (-.41,-.82):
                for h in (5.40,6.38,7.34):
                    g.rod((-2.65,h,zz),(2.65,h,zz),.035,STEEL,14)
                for i in range(12):
                    x = -2.65+i*5.30/11
                    g.rod((x,5.40,zz),(x,7.34,zz),.025,STEEL,10)
                    if i<11:
                        for h in (5.40,6.38):
                            g.rod((x,h+.96*(i%2),zz),(x+5.30/11,h+.96*((i+1)%2),zz),.022,STEEL)
                    if zz<-.6:
                        for h in (5.40,7.34):
                            g.rod((x,h,zz),(x,h,-.40),.027,STEEL)

        # The deck mounts stay level, ahead of the pool cutout and clear of the compass.
        for s in (-1,1):
            x = 1.10 if s>0 else -.50
            g.slab(rounded(x-.31,x+.31,-.89,-.24,.055),4.679,4.755,STEEL)
            for dx in (-.239,.239):
                for zz in (-.80,-.33):
                    g.disc(x+dx,4.771,zz,.028,.032,BRASS,6)
            layers = []
            for h,xx,zz,w,d in [(4.75,x,-.565,.21,.24),(4.88,x,-.57,.19,.21),
                                 (5.62,x+s*.14,-.62,.12,.17),
                                 (CROWN_BOARD_CENTER_Y+CROWN_CABINET_RISE,x+s*.23,-.41,.10,.11)]:
                layers.append((h,rounded(xx-w,xx+w,zz-d,zz+d,.043)))
            g.loft(layers,[WHITE,WHITE,STEEL])
            for dx in (-.16,.16):
                g.rod((x+dx,4.80,-.78),(x+s*.06,5.23,-.625),.032,BRASS)
        # Stand-offs connect the catwalk to the raised girder.
        for x in (-2.40,0,2.40):
            g.rod((x,5.32,-.626),(x,5.40+CROWN_CABINET_RISE,-.82),.033,STEEL)
        for i in range(91):
            g.box((-2.68+i*5.36/90,5.345,-.85),(.027,.035,.53),STEEL)
        for zz in (-.626,-.85,-1.09):
            g.box((0,5.316,zz),(5.44,.042,.029),DARK)
        xx = 1.25
        ladder_z = -1.13
        railing(g,[(-2.7,5.36,-.60),(-2.7,5.36,-1.11),(xx-.22,5.36,-1.11)],.31,.30)
        railing(g,[(xx+.22,5.36,-1.11),(2.7,5.36,-1.11),(2.7,5.36,-.60)],.31,.30)
        g.box((xx,4.697,ladder_z),(.31,.036,.10),STEEL)
        for dx in (-.101,.101):
            g.rod((xx+dx,4.68,ladder_z),(xx+dx,7.32,ladder_z),.016,STEEL)
        for i in range(19):
            h = 4.78+i*.139
            g.rod((xx-.106,h,ladder_z),(xx+.106,h,ladder_z),.012,STEEL)
        for h in np.linspace(5.47,7.22,7):
            g.pipe([(xx+.162*cos(t),h,ladder_z-.216*sin(t)) for t in np.linspace(0,pi,17)],
                   .012,STEEL,8)
        for t in (pi*.18,pi*.50,pi*.82):
            g.rod((xx+.162*cos(t),5.47,ladder_z-.216*sin(t)),
                  (xx+.162*cos(t),7.22,ladder_z-.216*sin(t)),.010,STEEL,8)
        for h in (5.62,7.10):
            for dx in (-.10,.10):
                g.rod((xx+dx,h,ladder_z),(xx+dx,h,-.82),.019,STEEL)
    g.finish("Crown theatre • lyrics, ticker, pylons and service truss")


def nameplates(g):
    for x,z,w,h,m in [(-.65,2.86,4.40,.56,"Title"),(5.2,2.73,3.40,.44,"Artist")]:
        for dx in (-w*.40,w*.40):
            back = z-.096
            g.box((x+dx,2.65,(2.50+back)/2),(.090,.23,back-2.50),STEEL)
        panel_shell(g,x,2.65,z-.008,w+.105,h+.090,.093,.035,BRASS)
        g.screen((x,2.65,z),w,h,m)
    for side in (-1,1):
        for x in (-9.0,8.48):
            uv = [(0,0),(1,0),(1,1),(0,1)]
            corners = []
            for u,v in uv:
                xx,yy,zz = hull_point(x+side*(u-.5)*.21,.45+(v-.5)*.35,side)
                corners.append((xx,yy,zz+side*.012))
            a = g.points(corners)
            g.face(range(a,a+4),"Draft",uv=uv)
    g.finish("Hull signage • registry, draft and load lines")


def moving_part(g,index):
    name,_,pivot = ACTORS[index]
    with g.frame(pivot,0):
        if index<=2:
            w = 1.21 if index==1 else .86
            g.disc(0,.036,0,.079,.072,WHITE,24)
            g.box((0,.095,0),(.18,.07,.13),DARK)
            g.loft([(.112,rounded(-w/2,w/2,-.079,.079,.042)),
                    (.180,rounded(-w/2,w/2,-.071,.071,.039)),
                    (.207,rounded(-w*.48,w*.48,-.05,.05,.026))],[WHITE,IVORY])
            g.box((0,.156,.074),(w*.85,.018,.009),NAVY)
            for s in (-1,1):
                g.box((s*w*.47,.156,0),(.026,.059,.14),"Safety saffron")
        else:
            bow = index==3
            w,h = (.67,.28) if bow else (.91,.40)
            nx,ny = 32,12
            pts = []
            for i in range(nx+1):
                t = i/nx
                taper = 1-.95*t if bow else 1-.07*t
                for j in range(ny+1):
                    v = j/ny
                    hoist = 0 if bow else h*v*.35/(pivot[1]-.55)
                    pts.append((-w*t+hoist*(1-t),-h*(.5+(v-.5)*taper)-.075*t*t,
                                t*(.084*sin(10*t+1.3*v)+.026*sin(19*t-2*v))))
            a = g.points(pts)
            for i in range(nx):
                for j in range(ny):
                    k = a+i*(ny+1)+j
                    m = ("Canvas coral" if i<nx*.25 else "Canvas cream" if j in (5,6)
                         else "Lagoon enamel") if bow else (
                         "Canvas cream" if j in (3,7) else "Polished brass" if i<3 else NAVY)
                    g.face((k,k+ny+1,k+ny+2,k+1),m,True)
            for hh in (-.025,-h+.025):
                g.ring((0 if bow else -hh*.35/(pivot[1]-.55),hh,0),.027,.006,BRASS,16,7)
    g.finish(name.removeprefix("Actor_"))


def gallery_ends(g):
    """Enclose the promenade under the hotel, with outward-looking fanlights."""
    for aft in (False,True):
        xx = -10.91 if aft else 8.64
        with g.frame((xx,1.39,0),-pi/2 if aft else pi/2):
            for i in range(8):
                u = (i-3.5)*.44
                z = .27-.088*u*u
                with g.frame((u,0,z),atan2(.176*u,1)), g.audio_window():
                    g.box((0,.40,-.052),(.45,.80,.030),"Cabin recess")
                    g.box((0,.37,-.030),(.39,.63,.014),
                          "Cabin ivory" if i%3 else "Cabin amber")
                    g.box((0,.41,.028),(.405,.71,.016),"Ocean glazing")
                    g.box((-.216,.41,.042),(.028,.80,.041),WHITE)
                    for h in (.083,.59,.767):
                        g.box((0,h,.047),(.43,.024,.034),BRASS)
                    g.box((0,.447,.047),(.015,.69,.026),STEEL)
            for side in (-1,1):
                g.rod((side*1.86,.015,-.44),(side*1.91,.82,.10),.071,WHITE,18)
                g.rod((side*.81,.02,.34),(side*.81,.80,.34),.043,STEEL,16)
    # Aft beach-club doors and external rescue rings beside the stern landings.
    for side in (-1,1):
        with g.frame((-10.98,1.73,side*1.15),-pi/2):
            g.ring((0,0,.31),.108,.028,"Tender vermilion",30,9,"xy")
            for a in (.25,1.82,3.39,4.96):
                g.pipe([(.108*cos(t),.108*sin(t),.31) for t in np.linspace(a,a+.27,5)],
                       .030,"Canvas cream",9)
    g.finish("Observation galleries • cambered fanlights and rescue fittings")


def shell_livery(g):
    # The lines follow the actual expanding flare in both axes. Each painted band
    # has its own boundaries; no transparent decals or coincident colored faces.
    for side in (-1,1):
        for low,high,mat in ((0,.49,WHITE),(.50,.58,BRASS),(.60,1.,"Lagoon enamel")):
            points = []
            for x in np.linspace(8.06,13.19,118):
                t = (x-8.06)/5.13
                center = .38+.82*(sheer(x)-.38)-.49*sin(pi*t)**1.5
                width = .022+.19*sin(pi*t)**1.5
                for f in (low,high):
                    xx,yy,zz = hull_point(x,center-f*width,side)
                    points.append((xx,yy,zz+side*.009))
            a = g.points(points)
            for i in range(117):
                k = a+i*2
                face = (k,k+1,k+3,k+2)
                g.face(face if side>0 else face[::-1],mat,True)
    g.finish("Bow flare • porcelain, gold and lagoon sheer inlays")


def crown_details(g):
    # A flush compass rose and radially laid teak seating for the lyrics theatre.
    x,y,z = 3.17,4.691,.02
    g.disc(x,y,z,.90,.008,NAVY,96)
    for r in (.83,.86):
        g.ring((x,y+.007,z),r,.007,BRASS,96,6)
    for i in range(32):
        a = tau*i/32
        r = .755 if i%4==0 else .794
        g.rod((x+r*cos(a),y+.008,z+r*sin(a)),
              (x+.824*cos(a),y+.008,z+.824*sin(a)),.006,BRASS,7)
    for i in range(8):
        a = tau*i/8
        tip = .735 if i%2==0 else .474
        for s,mat in [(-1,BRASS),(1,IVORY)]:
            p = g.points([(x,y+.011,z),(x+tip*cos(a),y+.011,z+tip*sin(a)),
                          (x+.153*cos(a+s*pi/8),y+.011,z+.153*sin(a+s*pi/8))])
            g.face((p,p+2,p+1) if s>0 else (p,p+1,p+2),mat)
    for side in (-1,1):
        path = [(x+1.08*cos(t),4.85,z+side*1.08*sin(t)) for t in np.linspace(.33,1.23,17)]
        for p in path[::4]:
            g.rod((p[0],4.68,p[2]),p,.032,STEEL,10)
        for dr in (-.062,-.021,.021,.062):
            g.pipe([(a+dr*(a-x),b,c+dr*(c-z)) for a,b,c in path],.021,HONEY,9)
    # Two roof searchlights, Louvre vents and a low emergency escape hatch.
    for side in (-1,1):
        px,pz = 8.54,side*1.13
        g.disc(px,4.69,pz,.099,.10,WHITE,24)
        g.pipe([(px,4.77,pz-.093),(px,4.88,pz-.093),(px,4.88,pz+.093),
                (px,4.77,pz+.093)],.017,STEEL,10)
        g.rod((px-.10,4.86,pz),(px+.105,4.90,pz),.079,DARK,24)
        g.rod((px+.104,4.90,pz),(px+.115,4.902,pz),.067,"Opal lamp",24)
        for j in range(14):
            g.box((7.60+j*.044,4.675,side*.62),(.027,.053,.31),STEEL)
    g.slab(rounded(7.60,8.34,-.39,.39,.09),4.64,4.693,WHITE)
    g.slab(rounded(7.64,8.30,-.35,.35,.07),4.693,4.707,"Wheelhouse glass")
    for j in range(4):
        g.box((7.69+j*.187,4.718,0),(.023,.016,.70),STEEL)
    g.finish("Topside • compass-rose theatre court and bridge roof equipment")


def service_details(g):
    # Field-replaceable LED modules face the catwalk; all heat-sink blades and
    # latch heads stand proud of the cabinet and are visible through the truss.
    with g.frame(CROWN_BOARD_POSITION,0), g.frame((0,CROWN_CABINET_RISE,0),0):
        for i in range(9):
            for j in range(3):
                x,y = -2.40+.60*i,5.70+.65*j
                g.box((x,y,-.361),(.56,.59,.038),NAVY)
                for k in range(8):
                    g.box((x-.170+k*.048,y+.050,-.397),(.018,.32,.049),DARK)
                for dx in (-.244,.244):
                    for dy in (-.242,.242):
                        g.rod((x+dx,y+dy,-.381),(x+dx,y+dy,-.398),.019,STEEL,6)
                g.pipe([(x-.064,y-.17,-.39),(x-.064,y-.17,-.423),
                        (x+.064,y-.17,-.423),(x+.064,y-.17,-.39)],.012,STEEL,8)
        for i in range(12):
            x = -2.65+i*5.30/11
            for y in (5.4,6.38,7.34):
                g.box((x,y,-.834),(.12,.13,.02),STEEL)
                for dx in (-.038,.038):
                    for dy in (-.037,.037):
                        g.rod((x+dx,y+dy,-.845),(x+dx,y+dy,-.861),.013,BRASS,6)
    g.finish("Crown theatre • LED module backs, cooling fins and truss gussets")

# Preview artwork. The MCH4 stream carries planar UVs and slot IDs; Cycles gets
# an original departure-board graphic in those same UVs without covering a face.

def glyph_mesh(text, spacing=1.0):
    curve = bpy.data.curves.new("Letterforms", "FONT")
    curve.body,curve.space_character = text,spacing
    ob = bpy.data.objects.new("Letterforms",curve)
    bpy.context.scene.collection.objects.link(ob)
    try:
        ev = ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
        mesh = ev.to_mesh()
        try:
            mesh.calc_loop_triangles()
            return np.array([tuple(v.co)[:2] for v in mesh.vertices]), [
                tuple(t.vertices) for t in mesh.loop_triangles]
        finally:
            ev.to_mesh_clear()
    finally:
        bpy.data.objects.remove(ob,do_unlink=True)
        bpy.data.curves.remove(curve)


def paint_text(img, text, u, v, height, color, tracking=1.0, max_width=.96):
    pts,faces = glyph_mesh(text,tracking)
    pts = pts-pts.min(axis=0)
    h,w = img.shape[:2]
    pts *= min(height*h/max(pts[:,1]),max_width*w/max(pts[:,0]))
    pts += (u*w,v*h)
    for tri in faces:
        a,b,c = pts[list(tri)]
        low = np.maximum(0,np.floor(np.minimum(np.minimum(a,b),c)).astype(int))
        high = np.minimum((w,h),np.ceil(np.maximum(np.maximum(a,b),c)).astype(int)+1)
        x0,y0 = low
        x1,y1 = high
        if x1<=x0 or y1<=y0:
            continue
        yy,xx = np.ogrid[y0:y1,x0:x1]
        def edge(p,q):
            return (xx+.5-p[0])*(q[1]-p[1])-(yy+.5-p[1])*(q[0]-p[0])
        ab,bc,ca = edge(a,b),edge(b,c),edge(c,a)
        mask = ((ab>=0)&(bc>=0)&(ca>=0)) | ((ab<=0)&(bc<=0)&(ca<=0))
        img[y0:y1,x0:x1,:3][mask] = color


def preview_signs(mats):
    cream,gold = lin("fff0d3"),lin("f4bd7a")
    for m,w,h in [("Lyrics",1080,430),("Ticker",1100,72),("Title",880,112),
                  ("Artist",680,88),("Crest",320,160),("Lido sign",420,100),("Draft",100,160)]:
        img = np.ones((h,w,4),dtype=np.float32)
        yy,xx = np.mgrid[0:h,0:w]
        u,v = (xx+.5)/w,(yy+.5)/h
        img[:,:,:3] = np.array(lin("102b37"))+u[:,:,None]*np.array(lin("183a3d"))
        if m=="Lyrics":
            disc = ((u-.824)*w/h)**2+(v-.615)**2
            img[:,:,:3][disc<.219**2] = gold
            for i in range(11):
                line = .065+i*.034+.062*np.sin(u*8.8+i*.19)
                img[:,:,:3][(abs(v-line)<.0029)&(u>.63-.15*np.cos(i*.19))] = lin("51a8a3")
            for rr in (.252,.275):
                img[:,:,:3][abs(np.sqrt(disc)-rr)<.0019] = lin("ba9772")
            paint_text(img,"A U R E L I A    /    L I V E",.059,.813,.052,gold)
            paint_text(img,"Ocean",.055,.46,.234,cream)
            paint_text(img,"Rhapsody",.055,.184,.221,cream)
            img[int(.126*h):int(.132*h),int(.059*w):int(.36*w),:3] = gold
        elif m=="Draft":
            img[:,:,:3] = lin("173747")
            r = np.hypot((u-.48)*w/h,v-.48)
            img[:,:,:3][(abs(r-.14)<.013)|((abs(v-.48)<.012)&(u>.10)&(u<.87))] = cream
            for j in range(6):
                img[:,:,:3][(abs(v-(.10+j*.15))<.009)&(u>.77)] = cream
        elif m=="Crest":
            # A compass-rose insignia with the twin swallows of the line.
            radius = np.hypot((u-.50)*2,v-.50)
            img[:,:,:3][abs(radius-.355)<.014] = gold
            img[:,:,:3][(abs(u-.50)*2/.086+abs(v-.5)/.425)<1] = cream
            img[:,:,:3][(abs(u-.5)*2/.46+abs(v-.5)/.068)<1] = gold
        else:
            label = {"Ticker":"N O W   P L A Y I N G     /     O C E A N   R H A P S O D Y",
                     "Title":"O C E A N    R H A P S O D Y", "Artist":"A U R E L I A   E N S E M B L E",
                     "Lido sign":"L I D O   /   S K Y   B A R"}[m]
            paint_text(img,label,.042,.32,.36,gold if m=="Ticker" else cream,max_width=.92)
        data = bpy.data.images.new("Voyage proof • "+m,w,h,alpha=True,float_buffer=True)
        data["cruise_preview"] = True
        data.pixels.foreach_set(img.ravel())
        data.update()
        tree = mats[m].node_tree
        bs = next(n for n in tree.nodes if n.type=="BSDF_PRINCIPLED")
        tex = tree.nodes.new("ShaderNodeTexImage")
        tex.image = data
        tree.links.new(tex.outputs["Color"],bs.inputs["Base Color"])
        tree.links.new(tex.outputs["Color"],bs.inputs["Emission Color"])
        bs.inputs["Emission Strength"].default_value = .5 if m in ("Lyrics","Ticker") else .16


def painted_registry(g):
    pts,faces = glyph_mesh("A U R E L I A",1.06)
    pts -= (pts.min(axis=0)+pts.max(axis=0))*.5
    pts *= 1.68/np.ptp(pts[:,0])
    for side in (-1,1):
        def paint(p):
            x,dy = p
            xx,h,z = hull_point(8.96+side*x,.76+dy,side)
            return (xx,h,z+.010*side)
        a = g.points(paint(p) for p in pts)
        for tri in faces:
            g.face([a+i for i in tri],BRASS)
    g.finish("Gilded bow lettering • Aurelia")


def weather_layout():
    return dict(half=18.,groundY=0.,windYaw=-1.48,windSlant=.16,
                roofs=[dict(x0=x0,z0=z0,x1=x1,z1=z1,y=y) for x0,z0,x1,z1,y in [
                    (-9.1,-2.19,-3.5,2.19,4.68),(-.3,-2.19,6.35,2.19,4.68),
                    (-3.5,-2.19,-.3,-.95,4.68),(-3.5,.95,-.3,2.19,4.68),
                    (7.1,-1.95,9.32,1.95,4.64),(-8.87,-1.1,-8.0,1.1,5.56)]],
                drips=[dict(x=x,z=z,**{"from":h,"to":dest},period=.96+.08*i,phase=i*.17)
                       for i,(x,z,h,dest) in enumerate([(8.98,2.12,4.58,3.96),
                           (-8.42,1.27,5.48,4.68),(2.50,-.94,7.52,4.68)])],
                glints=[dict(position=p,radius=r) for p,r in [
                    ((10.78,1.96,0),.72),((-1.9,4.58,0),.78),
                    ((-4.25,4.91,1.42),.35),((-4.25,4.91,-1.42),.35)]])


def read_attribute(sequence, key, width, dtype):
    data = np.empty(len(sequence)*width,dtype=dtype)
    sequence.foreach_get(key,data)
    return data.reshape(-1,width)


def fixture_bounds(vertex_ids,positions):
    """One box per connected emitter, so port and starboard strips stay separate."""
    ids,local = np.unique(vertex_ids,return_inverse=True)
    tri = local.reshape(-1,3)
    label = np.arange(len(ids))
    while True:
        prior = label.copy()
        lowest = prior[tri].min(axis=1)
        for corner in tri.T:
            np.minimum.at(label,corner,lowest)
        label = label[label]
        if np.array_equal(label,prior):
            break
    for key in np.unique(label):
        p = positions[ids[label==key]]
        yield p.min(axis=0).tolist(),p.max(axis=0).tolist()


def pack_object(ob,deps):
    ev = ob.evaluated_get(deps)
    mesh = ev.to_mesh()
    try:
        mesh.calc_loop_triangles()
        # Transform the evaluated mesh before reading normals (supports non-uniform scale).
        world = np.array(ev.matrix_world,dtype=float)
        pos = read_attribute(mesh.vertices,"co",3,np.float32) @ world[:3,:3].T + world[:3,3]
        nor = read_attribute(mesh.corner_normals,"vector",3,np.float32) @ np.linalg.inv(world[:3,:3])
        nor /= np.maximum(np.linalg.norm(nor,axis=1,keepdims=True),1e-20)
        def y_up(a):
            return np.column_stack((a[:,0],a[:,2],-a[:,1]))
        corners = read_attribute(mesh.loops,"vertex_index",1,np.int32).ravel()
        uv = (read_attribute(mesh.uv_layers.active.data,"uv",2,np.float32)
              if mesh.uv_layers.active else np.zeros((len(corners),2),np.float32))
        pos = y_up(pos).astype("<f4")
        data = np.column_stack((pos[corners],y_up(nor),uv)).astype("<f4")
        loops = read_attribute(mesh.loop_triangles,"loops",3,np.int32)
        if np.linalg.det(world[:3,:3])<0:
            loops = loops[:,::-1]
        ids = read_attribute(mesh.loop_triangles,"material_index",1,np.int32).ravel()
        for i,mat in enumerate(mesh.materials):
            selected = loops[ids==i]
            if len(selected)==0:
                continue
            records = data[selected.ravel()]
            pts = records[:,:3].reshape(-1,3,3)
            cross = np.cross(pts[:,1]-pts[:,0],pts[:,2]-pts[:,0])
            if np.any(np.linalg.norm(cross,axis=1)<2e-11):
                raise ValueError(f"Degenerate {ob.name} / {mat.name}: {pts[np.linalg.norm(cross,axis=1)<2e-11][:2]}")
            unique,inv = np.unique(records.view(np.dtype((np.void,32))).ravel(),return_inverse=True)
            bounds = (list(fixture_bounds(corners[selected],pos))
                      if json.loads(mat["machi"])["neon_band"]>=0 else [])
            yield mat.original,unique.view("<f4").reshape(-1,8),inv.astype("<u4").ravel(),bounds
    finally:
        ev.to_mesh_clear()


def hull_framing_points(parts):
    # Keep silhouette support points for perspective fitting without walking the hull each frame.
    points = np.unique(np.concatenate([rows[:,:3] for rows in parts]),axis=0)
    indices = {points[:,1].argmin(),points[:,1].argmax()}
    for heading in range(0,360,15):
        yaw = heading*pi/180
        for angle in (-80,-65,-45,-25,0,25,45,65,80):
            pitch = angle*pi/180
            direction = (cos(yaw)*cos(pitch),sin(pitch),sin(yaw)*cos(pitch))
            indices.add((points@direction).argmax())
    if len(indices)>128:
        raise ValueError("Hull framing exceeds the packed scene's 128-point limit")
    return points[sorted(indices)].tolist()


def export_raw(groups,mats,directory):
    out = Path(directory)
    out.mkdir(parents=True,exist_ok=True)
    specs = [json.loads(m["machi"]) for m in mats.values()]
    mat_id = {mat:i for i,mat in enumerate(mats.values())}
    batches,actors,bounds = [],[],[]
    vertices,indices = [],[]
    nv,ni = 0,0
    deps = bpy.context.evaluated_depsgraph_get()
    for ai,group in enumerate(groups,-1):
        chunks = defaultdict(list)
        first = ni
        first_part = len(vertices)
        for ob in group.objects:
            for mat,rows,idx,fixtures in pack_object(ob,deps):
                mi = mat_id[mat]
                chunks[mi].append(idx+nv)
                vertices.append(rows)
                nv += len(rows)
                for i,(minimum,maximum) in enumerate(fixtures,1):
                    bounds.append(dict(name=f"{ob.name} / {mat.name} {i}",band=specs[mi]["neon_band"],
                                       kind=11,min=minimum,max=maximum))
        for mi,parts in sorted(chunks.items()):
            n = sum(len(p) for p in parts)
            batches.append(dict(materialIndex=mi,firstIndex=ni,indexCount=n,actorIndex=ai))
            indices.extend(parts)
            ni+=n
        if ai<0:
            static = ni
        else:
            name,kind,pivot = ACTORS[ai]
            if kind == 7:
                framing_points = hull_framing_points(vertices[first_part:])
            actors.append(dict(name=name,kind=kind,pivot=pivot,axis=[0,1,0],
                               firstIndex=first,indexCount=ni-first))
    manifest = dict(sceneId="cruise",vertexCount=nv,indexCount=ni,triangleCount=ni//3,
                    staticIndexCount=static,materials=specs,batches=batches,actors=actors,
                    framing=dict(azimuth=AZIMUTH,elevation=ELEVATION,zoom=.86,sceneHalf=18.,
                                 points=framing_points),
                    steam=[dict(name=name,position=p) for name,p in
                       zip(("FunnelPort","FunnelStarboard"),STEAM)],
                    neonBounds=bounds,weather=weather_layout(),lights=[])
    if not 420000<=ni//3<=600000:
        raise ValueError(f"Scene budget: {ni//3:,} triangles")
    np.concatenate(vertices).astype("<f4",copy=False).tofile(out/"vertices.bin")
    np.concatenate(indices).astype("<u4",copy=False).tofile(out/"indices.bin")
    (out/"manifest.json").write_text(json.dumps(manifest,indent=2),encoding="utf-8")
    return manifest

VIEWS = {
    "hero": ((.70,2.70,-.16),AZIMUTH,ELEVATION,44.0,55),
    "bow": ((8.55,1.48,.42),.79,.238,16.9,46),
    "lido_billboard": ((-.70,5.75,.20),0,.58,20.9,48),
    "stern_wake": ((-7.73,2.80,.18),-.89,.245,28.5,46),
}


def set_camera(name):
    target,az,el,dist,lens = VIEWS[name]
    back = Vector((sin(az)*cos(el),sin(el),cos(az)*cos(el)))
    cam = bpy.context.scene.camera
    cam.location = z_up(Vector(target)+dist*back)
    cam.rotation_euler = (Vector(z_up(target))-cam.location).to_track_quat("-Z","Y").to_euler()
    cam.data.lens = lens


def studio(scene):
    rig = bpy.data.collections.new("Cycles preview rig")
    scene.collection.children.link(rig)
    def aim(ob,position,target=(0,1,0)):
        ob.location = z_up(position)
        ob.rotation_euler = (Vector(z_up(target))-ob.location).to_track_quat("-Z","Y").to_euler()
    cam = bpy.data.objects.new("Voyage camera",bpy.data.cameras.new("55 mm / hero"))
    rig.objects.link(cam)
    scene.camera = cam
    cam.data.clip_end = 550.
    set_camera("hero")
    world = bpy.data.worlds.new("Maritime daylight")
    scene.world = world
    tree = world.node_tree
    bg = next(n for n in tree.nodes if n.type=="BACKGROUND")
    bg.inputs[0].default_value = (.40,.58,.77,1)
    bg.inputs[1].default_value = .63
    # Deep water seen by transmission rays is open ocean, with blue skylight above.
    light_path = tree.nodes.new("ShaderNodeLightPath")
    mix = tree.nodes.new("ShaderNodeMixRGB")
    mix.inputs[1].default_value = (.46,.64,.86,1)
    mix.inputs[2].default_value = (.027,.122,.165,1)
    underwater = tree.nodes.new("ShaderNodeMath")
    underwater.operation = "MAXIMUM"
    tree.links.new(light_path.outputs["Is Transmission Ray"],underwater.inputs[0])
    tree.links.new(light_path.outputs["Transparent Depth"],underwater.inputs[1])
    tree.links.new(underwater.outputs[0],mix.inputs[0])
    tree.links.new(mix.outputs[0],bg.inputs[0])
    for name,point,power,color,size,kind in [
        ("Low Atlantic sun",(-13,16,12),3.4,(1.,.84,.65),.11,"SUN"),
        ("Cool open sky",(12,12,7),1450,(.72,.87,1.),12.,"AREA"),
        ("Port rim",(-6,11,-10),2900,(1.,.83,.58),10.,"AREA")]:
        light = bpy.data.lights.new(name,kind)
        ob = bpy.data.objects.new(name,light)
        rig.objects.link(ob)
        light.energy,light.color = power,color
        if kind=="SUN":
            light.angle = size
        else:
            light.shape = "DISK"
            light.size = size
        aim(ob,point)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 36
    scene.cycles.use_denoising = True
    scene.cycles.transmission_bounces = 8
    scene.render.resolution_x,scene.render.resolution_y = 1440,810
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"


def preview(name,directory):
    scene = bpy.context.scene
    set_camera(name)
    out = Path(directory)/f"preview_{name}.png"
    out.parent.mkdir(parents=True,exist_ok=True)
    scene.render.filepath = str(out.resolve())
    try:
        bpy.ops.render.render(write_still=True)
    finally:
        set_camera("hero")
    return out


def fresh_scene():
    # Keep the startup scene (or an artist's unrelated scene) outside this model.
    name = "Ocean Cruise • Aurelia"
    old = bpy.data.scenes.get(name)
    if old and not old.get("cruise_stage"):
        raise ValueError(f"Unrelated scene already uses {name}")
    scene = bpy.data.scenes.new("Cruise construction")
    bpy.context.window.scene = scene
    if old:
        for ob in list(old.objects):
            data = ob.data
            bpy.data.objects.remove(ob,do_unlink=True)
            if data and not data.users:
                bpy.data.batch_remove(ids=[data])
        for col in list(old.collection.children):
            bpy.data.collections.remove(col)
        world = old.world
        bpy.data.scenes.remove(old)
        if world and not world.users:
            bpy.data.worlds.remove(world)
        bpy.data.batch_remove(ids=[m for m in bpy.data.materials if "machi" in m and
                                   m.get("cruise_material") and not m.users])
        bpy.data.batch_remove(ids=[im for im in bpy.data.images if im.get("cruise_preview") and not im.users])
    scene.name = name
    scene["cruise_stage"] = True
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.
    return scene


def build(directory):
    scene = fresh_scene()
    materials = palette()
    for m in materials.values():
        m["cruise_material"] = True
    groups = []
    for index,(name,kind,pivot) in enumerate([("Static_Ocean",17,None),*ACTORS],-1):
        col = bpy.data.collections.new(name)
        col["actorIndex"],col["kind"] = index,kind
        if pivot is not None:
            col["pivot"],col["axis"] = list(pivot),[0,1,0]
        scene.collection.children.link(col)
        groups.append(col)
    ocean(Geometry(groups[0],materials))
    ship = Geometry(groups[1],materials)
    for assembly in (hull,ground_tackle,marina,promenade,balconies,bridge,forecastle,
                     pool_deck,spa_bar,funnel,mast,billboard,nameplates,painted_registry,
                     gallery_ends,shell_livery,crown_details,service_details):
        assembly(ship)
    for i,col in enumerate(groups[2:],1):
        moving_part(Geometry(col,materials),i)
    studio(scene)
    preview_signs(materials)
    bpy.context.view_layer.update()
    return export_raw(groups,materials,directory)


if __name__ == "__main__":
    result = build(sys.argv[sys.argv.index("--")+1])
    print(f"Ocean Cruise: {result['triangleCount']:,} triangles, {len(result['actors'])} actors")
