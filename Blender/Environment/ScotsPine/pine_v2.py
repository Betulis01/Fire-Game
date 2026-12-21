# ScotsPine v2 generator: straight-edged trunk with bark bands, angular branches, layered jagged needle cards.
# exec() inside Blender; call build_pine_mesh(name, mats) -> bpy mesh. Material slot order:
# 0 BarkDark, 1 Bark, 2 Needles, 3 NeedlesDark, 4 NeedlesLight, 5 Snow
import bpy, bmesh, math, random
from mathutils import Vector

def build_pine_mesh(name, mats, seed=5, H=7.5):
    rnd = random.Random(seed)
    bm = bmesh.new()
    def V(p): return bm.verts.new(tuple(p))
    def F(vs, mat, hint=None):
        pts = [v.co for v in vs]
        n = Vector((0, 0, 0))
        for i in range(len(pts)):
            a, b = pts[i], pts[(i + 1) % len(pts)]
            n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
        if hint is not None:
            c = sum(pts, Vector()) / len(pts)
            if n.dot(c - hint) < 0: vs = vs[::-1]
        try:
            f = bm.faces.new(vs); f.material_index = mat; return f
        except ValueError:
            return None
    # ---- trunk
    n = 8
    secs = [(0.0, 0.50), (0.30, 0.34)] + [(0.9 + 0.6 * i, 0.30 - (0.23 * (0.9 + 0.6 * i) / H) * 1.05) for i in range(12)]
    secs = [(z, max(r, 0.06)) for z, r in secs if z < H - 0.05] + [(H, 0.05)]
    rings = []
    for z, r in secs:
        rings.append([V((r * math.cos(2 * math.pi * i / n + 0.39), r * math.sin(2 * math.pi * i / n + 0.39), z)) for i in range(n)])
    for k in range(len(rings) - 1):
        m = 0 if k % 2 == 0 else 1      # bark bands
        for i in range(n):
            j = (i + 1) % n
            F([rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]], m, Vector((0, 0, secs[k][0])))
    F(rings[0][::-1], 0); F(rings[-1], 1)
    def trunk_r(z):
        for (z0, r0), (z1, r1) in zip(secs, secs[1:]):
            if z0 <= z <= z1: return r0 + (r1 - r0) * (z - z0) / (z1 - z0)
        return 0.06
    # ---- prism helper (branches / stubs)
    def prism(p0, p1, r0, r1, mat, sides=4):
        ax = (p1 - p0).normalized()
        up = Vector((0, 0, 1)) if abs(ax.z) < 0.9 else Vector((1, 0, 0))
        u = ax.cross(up).normalized(); w = ax.cross(u).normalized()
        a = [V(p0 + (u * math.cos(2 * math.pi * i / sides + 0.78) + w * math.sin(2 * math.pi * i / sides + 0.78)) * r0) for i in range(sides)]
        b = [V(p1 + (u * math.cos(2 * math.pi * i / sides + 0.78) + w * math.sin(2 * math.pi * i / sides + 0.78)) * r1) for i in range(sides)]
        for i in range(sides):
            j = (i + 1) % sides
            F([a[i], a[j], b[j], b[i]], mat, (p0 + p1) / 2 - ax * 0.0 if False else p0 + ax * ((p1 - p0).length / 2) - (u * 0))
        F(b, mat, p0)
    # ---- needle card pad
    def pad(c, R, layers=3, snow=True):
        rot0 = rnd.uniform(0, 6.28)
        for L in range(layers):
            Rl = R * (1.0, 0.74, 0.48)[L] if layers == 3 else R * (1.0, 0.6)[L]
            z0 = c.z + (0.0, 0.2, 0.38)[L]
            mpt = rnd.choice((8, 9, 10))
            ang = rot0 + L * 0.55 + rnd.uniform(-0.2, 0.2)
            outer, inner = [], []
            for i in range(mpt * 2):
                a = ang + math.pi * i / mpt
                ro = Rl * (1.0 if i % 2 == 0 else rnd.uniform(0.66, 0.8)) * rnd.uniform(0.9, 1.06)
                outer.append(V((c.x + ro * math.cos(a), c.y + ro * math.sin(a), z0 - 0.16 - rnd.uniform(0, 0.05))))
                ri = Rl * (0.52 if i % 2 == 0 else 0.4)
                inner.append(V((c.x + ri * math.cos(a), c.y + ri * math.sin(a), z0 + 0.04)))
            apex = V((c.x, c.y, z0 + 0.18)); low = V((c.x, c.y, z0 - 0.2))
            matn = (2, 4, 2)[L] if rnd.random() < 0.6 else 4
            for i in range(mpt * 2):
                j = (i + 1) % (mpt * 2)
                F([outer[i], outer[j], inner[j], inner[i]], 3 if i % 2 else matn)
                F([inner[i], inner[j], apex], 5 if (snow and L >= 1) else (4 if L == 2 else 2))
                F([outer[j], outer[i], low], 3)
    # ---- branches
    ga = 2.399963
    nb = 9
    for i in range(nb):
        z = 2.65 + i * 0.52
        az = 0.7 + i * ga
        el = math.radians(rnd.uniform(24, 34))
        ln = 1.95 - 0.11 * i
        r = trunk_r(z)
        d = Vector((math.cos(az), math.sin(az), 0))
        p0 = Vector((0, 0, z)) + d * (r * 0.7)
        tip = p0 + Vector((d.x * math.cos(el), d.y * math.cos(el), math.sin(el))) * ln
        prism(p0, tip, 0.085 - 0.004 * i, 0.03, 1 if i % 2 else 0)
        # sub-twig toward the pad for extra line detail
        mid = p0 + (tip - p0) * 0.55
        side = Vector((-d.y, d.x, 0)) * (0.5 if i % 2 else -0.5)
        prism(mid, mid + side + Vector((0, 0, 0.3)), 0.035, 0.015, 0, 4)
        pad(tip + Vector((0, 0, 0.1)), 1.55 - 0.075 * i)
        pad(mid + side + Vector((0, 0, 0.35)), 0.6, layers=2, snow=True) if i % 2 == 0 else None
    # ---- crown
    pad(Vector((0, 0, H - 0.75)), 0.85, layers=3)
    pad(Vector((0, 0, H - 0.2)), 0.45, layers=2)
    # ---- stubs (dead branches) on lower trunk
    for i in range(6):
        z = 1.1 + i * 0.28; az = i * 2.1 + 0.4; d = Vector((math.cos(az), math.sin(az), 0)); r = trunk_r(z)
        prism(Vector((0, 0, z)) + d * (r * 0.7), Vector((0, 0, z + 0.12)) + d * (r + 0.28), 0.04, 0.02, 0, 4)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = False
    for m in mats: me.materials.append(m)
    return me

def assign_weights(ob, rig_names=("root", "trunk", "crown")):
    tbl = [(0, 0), (0.5, 0), (2.6, 0.37), (3.08, 0.58), (3.5, 0.75), (3.97, 0.91), (4.46, 1.0), (99, 1.0)]
    def crown(z):
        for (a, wa), (b, wb) in zip(tbl, tbl[1:]):
            if a <= z <= b: return wa + (wb - wa) * (z - a) / (b - a)
        return 1.0
    for n in rig_names:
        if n not in ob.vertex_groups: ob.vertex_groups.new(name=n)
    g = {n: ob.vertex_groups[n] for n in rig_names}
    for v in ob.data.vertices:
        z = v.co.z
        rw = max(0.0, 1 - z / 0.3)
        cw = crown(z) * (1 - rw); tw = (1 - crown(z)) * (1 - rw)
        if rw > 0: g["root"].add([v.index], rw, 'REPLACE')
        if tw > 0.001: g["trunk"].add([v.index], tw, 'REPLACE')
        if cw > 0.001: g["crown"].add([v.index], cw, 'REPLACE')
