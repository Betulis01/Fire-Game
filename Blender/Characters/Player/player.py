"""Player — "Simple Pete": bald, naked mannequin-style survivor (like the sprite's Body+Head layers).
Wearable gear is built as separate, hidden-by-default skinned meshes on the same rig:
  Player_Pants (burlap loincloth, EquipSlot.Legs), Player_Bag (hip pouch, EquipSlot.Bag),
  Player_Helmet (horned iron helmet, EquipSlot.Head). PaperDoll toggles them in Unity.
Hero character, ~1.8 m incl. horns, chunky proportions (big head / hands like the sprite).
Rest pose = T-pose (Unity Humanoid friendly; grip.L/R tails +Z = held item handle up, blade -Y).
Clips: idle, run, attack_hack_r/l, attack_slash_r/l, hit, roll, whirlwind.

Run:  python3 player.py            -> full build + fg3d.finish (renders, fbx, manifest)
      FG_TEST=idle,run python3 player.py  -> quick test strips into /tmp/pete_test/
"""
import sys, os, math
sys.path.insert(0, '/home/claude/blender3d/tools')
import fg3d
import bpy, bmesh
from mathutils import Vector, Matrix, Quaternion, Euler

OUT = '/home/claude/blender3d/out/Characters/Player/'
NAME = 'Player'
TEST = os.environ.get('FG_TEST')

# Player.blend is now the hand-edited master (Blender Assets/Player/Player.blend on the user's PC,
# exported to Unity on save by the "Fire Game: Unity Sync" add-on). Re-running this generator would
# throw those edits away, so it refuses unless FG_FORCE=1 (or FG_TEST for throwaway test renders).
if not TEST and not os.environ.get('FG_FORCE'):
    sys.exit('player.py: Player.blend is hand-edited now; set FG_FORCE=1 to regenerate from scratch anyway.')

fg3d.reset()

# ============================================================================ materials (sprite palette)
M = dict(
    skin=fg3d.mat('M_Player_Skin', '#e5ba93', rough=0.8),
    eye=fg3d.mat('M_Player_Eye', '#141414', rough=0.4),
    iron=fg3d.mat('M_Player_Iron', '#656861', rough=0.6, metal=0.35),
    ironlight=fg3d.mat('M_Player_IronLight', '#949a84', rough=0.6, metal=0.2),
    irondark=fg3d.mat('M_Player_IronDark', '#4c4e48', rough=0.7, metal=0.3),
    burlap=fg3d.mat('M_Player_Burlap', '#734c44', rough=0.95),
    burlapdark=fg3d.mat('M_Player_BurlapDark', '#4a2c28', rough=0.95),
    strap=fg3d.mat('M_Player_Strap', '#4a2c28', rough=0.9),
)
MAT_ORDER = ['skin', 'eye']

V = Vector


# ============================================================================ mesh helpers
def _finish_bm(name, bm, mat):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return fg3d.mesh_from_bmesh(name, bm, M[mat])


def tube(name, pts, radii, mat, n=8, ref=V((0, 0, 1)), caps=(True, True), twist=0.0, jit=0.0, seed=0):
    """Lofted ring tube along pts. radii: scalar or (ru, rv) per point."""
    import random
    rnd = random.Random(seed)
    bm = bmesh.new()
    pts = [V(p) for p in pts]
    rings = []
    for i, p in enumerate(pts):
        a = pts[max(i - 1, 0)]
        b = pts[min(i + 1, len(pts) - 1)]
        T = (b - a).normalized()
        u = ref.cross(T)
        if u.length < 1e-4:
            u = V((1, 0, 0)).cross(T)
        u.normalize()
        v = T.cross(u)
        r = radii[i]
        ru, rv = (r, r) if isinstance(r, (int, float)) else r
        ring = []
        for k in range(n):
            ang = 2 * math.pi * k / n + twist
            co = p + u * math.cos(ang) * ru + v * math.sin(ang) * rv
            if jit:
                co += V((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1))) * jit
            ring.append(bm.verts.new(co))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for k in range(n):
            bm.faces.new((rings[i][k], rings[i][(k + 1) % n], rings[i + 1][(k + 1) % n], rings[i + 1][k]))
    if caps[0]:
        bm.faces.new(list(reversed(rings[0])))
    if caps[1]:
        bm.faces.new(rings[-1])
    return _finish_bm(name, bm, mat)


def box(name, center, size, mat, bevel=0.25, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = V((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
    if bevel:
        bmesh.ops.bevel(bm, geom=bm.verts[:] + bm.edges[:], offset=bevel * min(size), segments=1,
                        affect='EDGES', profile=0.5, clamp_overlap=True)
    R = Euler([math.radians(a) for a in rot]).to_matrix()
    for v in bm.verts:
        v.co = R @ v.co + V(center)
    return _finish_bm(name, bm, mat)


def ellip(name, center, radii, mat, seg=12, rings=8, jit=0.0, seed=0, delete=None):
    import random
    rnd = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=1.0)
    if delete:
        kill = [f for f in bm.faces if delete(f.calc_center_median().normalized())]
        bmesh.ops.delete(bm, geom=kill, context='FACES')
    for v in bm.verts:
        c = v.co
        v.co = V((c.x * radii[0], c.y * radii[1], c.z * radii[2])) + V(center)
        if jit:
            v.co += V((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1))) * jit
    return _finish_bm(name, bm, mat)


PARTS = []  # (obj, weights)  weights = bone name | callable(co)->{bone: w}
GEAR = {'Player_Pants': [], 'Player_Bag': [], 'Player_Helmet': []}


def part(obj, w):
    PARTS.append((obj, w))
    return obj


def gear(mesh, obj, w):
    GEAR[mesh].append((obj, w))
    return obj


def zblend(keys):
    """keys: list of (z, bone) ascending; linear blend between neighbours."""
    def f(co):
        z = co.z
        if z <= keys[0][0]:
            return {keys[0][1]: 1.0}
        for (z0, b0), (z1, b1) in zip(keys, keys[1:]):
            if z <= z1:
                t = (z - z0) / (z1 - z0)
                if b0 == b1:
                    return {b0: 1.0}
                return {b0: 1 - t, b1: t}
        return {keys[-1][1]: 1.0}
    return f


TORSO_W = zblend([(0.64, 'hips'), (0.78, 'spine'), (0.84, 'spine'), (0.93, 'chest'), (1.02, 'chest'), (1.10, 'neck')])

# ============================================================================ geometry (T-pose, facing -Y)
# ---- torso (bare skin, chunky barrel chest + little belly)
torso_rings = [  # z, half-width, half-depth, y-offset
    (0.55, 0.165, 0.120, 0.00),
    (0.66, 0.175, 0.128, -0.005),
    (0.76, 0.185, 0.140, -0.018),
    (0.84, 0.200, 0.140, -0.015),
    (0.92, 0.212, 0.132, -0.005),
    (0.99, 0.195, 0.115, 0.005),
    (1.04, 0.120, 0.085, 0.005),
]
part(tube('torso', [(0, y, z) for z, w, d, y in torso_rings], [(w, d) for z, w, d, y in torso_rings], 'skin',
          n=10, ref=V((0, -1, 0)), twist=math.pi / 10), TORSO_W)
# pec / belly line hints (slightly darker strap-coloured? no: keep skin) -> nipples omitted for readability
# ---- neck
part(tube('neck', [(0, 0.01, 0.98), (0, 0.01, 1.16)], [0.085, 0.08], 'skin', n=8), 'neck')

# ---- pelvis (closes the torso; plain mannequin, nothing anatomical)
part(tube('pelvis', [(0, 0, 0.58), (0, 0, 0.52), (0, 0.005, 0.47)], [(0.17, 0.122), (0.155, 0.112), (0.09, 0.08)],
          'skin', n=10, ref=V((0, -1, 0)), twist=math.pi / 10), TORSO_W)

# ---- legs (bare)
for s, side in ((1, 'L'), (-1, 'R')):
    x = 0.11 * s
    part(tube(f'thigh.{side}', [(x, 0, 0.60), (x, 0, 0.47), (x, -0.005, 0.33)], [0.09, 0.083, 0.068], 'skin', n=8),
         f'thigh.{side}')
    part(tube(f'shin.{side}', [(x, -0.005, 0.355), (x, 0.0, 0.22), (x, 0.0, 0.075)], [0.068, 0.062, 0.05],
              'skin', n=8), f'shin.{side}')
    part(box(f'foot.{side}', (x + 0.005 * s, -0.045, 0.045), (0.125, 0.235, 0.09), 'skin', bevel=0.3), f'foot.{side}')

# ---- GEAR: burlap pants (loincloth wrap + front flap), EquipSlot.Legs
gear('Player_Pants', tube('pants_wrap', [(0, 0.0, 0.53), (0, -0.005, 0.60), (0, -0.01, 0.68)],
                          [(0.178, 0.13), (0.186, 0.136), (0.182, 0.138)], 'burlap', n=10, ref=V((0, -1, 0)),
                          twist=math.pi / 10, caps=(False, False), jit=0.004, seed=11), TORSO_W)
gear('Player_Pants', tube('pants_tie', [(0, -0.01, 0.665), (0, -0.01, 0.695)], [(0.19, 0.142), (0.188, 0.142)],
                          'burlapdark', n=10, ref=V((0, -1, 0)), twist=math.pi / 10), TORSO_W)
gear('Player_Pants', box('pants_flap', (0.0, -0.145, 0.52), (0.16, 0.03, 0.17), 'burlap', bevel=0.15,
                         rot=(-8, 0, 0)), 'hips')
gear('Player_Pants', box('pants_flapback', (0.0, 0.14, 0.53), (0.17, 0.03, 0.15), 'burlap', bevel=0.15,
                         rot=(8, 0, 0)), 'hips')

# ---- GEAR: small bag on the right hip, EquipSlot.Bag
gear('Player_Bag', ellip('bag_body', (-0.2, 0.03, 0.56), (0.05, 0.065, 0.075), 'burlapdark', seg=10, rings=6,
                         jit=0.004, seed=12), 'hips')
gear('Player_Bag', tube('bag_neck', [(-0.2, 0.03, 0.62), (-0.2, 0.03, 0.655)], [0.03, 0.038], 'burlap', n=8), 'hips')
gear('Player_Bag', tube('bag_cord', [(-0.2, 0.03, 0.655), (-0.19, 0.03, 0.70), (-0.17, 0.02, 0.72)],
                        [0.012, 0.012, 0.012], 'strap', n=6), 'hips')

# ---- arms (T-pose along +-X at shoulder height 0.96)
SH_Z = 0.96
for s, side in ((1, 'L'), (-1, 'R')):
    def X(v):
        return v * s
    part(ellip(f'deltoid.{side}', (X(0.225), 0, SH_Z + 0.005), (0.09, 0.088, 0.09), 'skin', seg=10, rings=6),
         f'upper_arm.{side}')
    part(tube(f'upper_arm.{side}', [(X(0.24), 0, SH_Z), (X(0.34), 0, SH_Z), (X(0.465), 0, SH_Z)],
              [0.076, 0.074, 0.06], 'skin', n=8, ref=V((0, -1, 0))), f'upper_arm.{side}')
    part(ellip(f'elbow.{side}', (X(0.45), 0, SH_Z), (0.062, 0.062, 0.062), 'skin', seg=8, rings=6),
         f'forearm.{side}')
    part(tube(f'forearm.{side}', [(X(0.45), 0, SH_Z), (X(0.53), 0, SH_Z), (X(0.665), 0, SH_Z)],
              [0.062, 0.07, 0.056], 'skin', n=8, ref=V((0, -1, 0))), f'forearm.{side}')
    part(box(f'fist.{side}', (X(0.718), 0, SH_Z - 0.003), (0.125, 0.13, 0.13), 'skin', bevel=0.28), f'hand.{side}')
    part(box(f'thumb.{side}', (X(0.69), -0.072, SH_Z + 0.03), (0.075, 0.04, 0.045), 'skin', bevel=0.3),
         f'hand.{side}')

# ---- head: big bald head with dot eyes (sprite Head layer)
HZ = 1.335
part(ellip('head', (0, 0.0, HZ), (0.225, 0.215, 0.25), 'skin', seg=16, rings=10), 'head')
for s in (1, -1):
    part(box(f'eye{s}', (0.072 * s, -0.205, HZ + 0.015), (0.04, 0.03, 0.055), 'eye', bevel=0.2), 'head')
    part(ellip(f'ear{s}', (0.222 * s, 0.01, HZ - 0.01), (0.03, 0.045, 0.06), 'skin', seg=8, rings=5), 'head')
part(ellip('nose', (0, -0.222, HZ - 0.035), (0.03, 0.03, 0.035), 'skin', seg=8, rings=5), 'head')

# ---- GEAR: horned iron helmet, EquipSlot.Head (sits over the head; face open below the brow)
HR = (0.245, 0.238, 0.27)


def _helm_cut(d):  # open the face: front, below brow
    return d.y < -0.35 and d.z < 0.22


gear('Player_Helmet', ellip('helm_dome', (0, 0.0, HZ + 0.005), HR, 'iron', seg=16, rings=10, delete=_helm_cut), 'head')
gear('Player_Helmet', tube('helm_band', [(0, 0.0, HZ + 0.055), (0, 0.0, HZ + 0.10)], [(0.252, 0.246), (0.246, 0.24)],
                           'irondark', n=16, ref=V((0, -1, 0)), twist=math.pi / 16, caps=(False, False)), 'head')
gear('Player_Helmet', box('helm_nose', (0, -0.245, HZ + 0.0), (0.035, 0.03, 0.12), 'irondark', bevel=0.2), 'head')
for s in (1, -1):
    gear('Player_Helmet', box(f'helm_cheek{s}', (0.17 * s, -0.15, HZ - 0.09), (0.06, 0.1, 0.15), 'iron', bevel=0.25,
                              rot=(0, 0, 25 * s)), 'head')
    hp = [(0.215, 0.0, HZ + 0.085), (0.29, 0.0, HZ + 0.12), (0.365, 0.0, HZ + 0.18), (0.41, -0.005, HZ + 0.27),
          (0.42, -0.01, HZ + 0.36), (0.405, -0.012, HZ + 0.44)]
    gear('Player_Helmet', tube(f'horn{s}', [(x * s, y, z) for x, y, z in hp], [0.068, 0.058, 0.047, 0.035, 0.022, 0.004],
                               'ironlight', n=7, ref=V((0, -1, 0))), 'head')
    gear('Player_Helmet', tube(f'hornring{s}', [(0.225 * s, 0, HZ + 0.088), (0.262 * s, 0, HZ + 0.104)], [0.074, 0.07],
                               'irondark', n=7, ref=V((0, -1, 0))), 'head')

# ============================================================================ armature (T-pose)
def B(name, h, t, parent=None, deform=True):
    return dict(name=name, head=h, tail=t, parent=parent, deform=deform)


bones = [
    B('root', (0, 0, 0), (0, 0, 0.25)),
    B('hips', (0, 0, 0.62), (0, 0, 0.74), 'root'),
    B('spine', (0, 0, 0.74), (0, 0, 0.86), 'hips'),
    B('chest', (0, 0, 0.86), (0, 0, 1.0), 'spine'),
    B('neck', (0, 0, 1.0), (0, 0, 1.1), 'chest'),
    B('head', (0, 0, 1.1), (0, 0, 1.55), 'neck'),
]
for s, side in ((1, 'L'), (-1, 'R')):
    bones += [
        B(f'shoulder.{side}', (0.04 * s, 0, 0.97), (0.19 * s, 0, 0.97), 'chest'),
        B(f'upper_arm.{side}', (0.21 * s, 0, SH_Z), (0.45 * s, 0, SH_Z), f'shoulder.{side}'),
        B(f'forearm.{side}', (0.45 * s, 0, SH_Z), (0.66 * s, 0, SH_Z), f'upper_arm.{side}'),
        B(f'hand.{side}', (0.66 * s, 0, SH_Z), (0.77 * s, 0, SH_Z), f'forearm.{side}'),
        B(f'grip.{side}', (0.718 * s, 0, SH_Z), (0.718 * s, 0, SH_Z + 0.1), f'hand.{side}', deform=False),
        B(f'thigh.{side}', (0.11 * s, 0, 0.60), (0.11 * s, -0.005, 0.33), 'hips'),
        B(f'shin.{side}', (0.11 * s, -0.005, 0.33), (0.11 * s, 0, 0.08), f'thigh.{side}'),
        B(f'foot.{side}', (0.11 * s, 0, 0.08), (0.11 * s, -0.16, 0.03), f'shin.{side}'),
    ]
arm = fg3d.armature('Player_Rig', bones)

# ---- skin: weights per part, then join into one mesh
def skin_and_join(parts, name):
  for ob, w in parts:
    if isinstance(w, str):
        vg = ob.vertex_groups.new(name=w)
        vg.add([v.index for v in ob.data.vertices], 1.0, 'REPLACE')
    else:
        for v in ob.data.vertices:
            for bn, wt in w(v.co).items():
                if wt <= 0:
                    continue
                vg = ob.vertex_groups.get(bn) or ob.vertex_groups.new(name=bn)
                vg.add([v.index], wt, 'REPLACE')
  ob = fg3d.join([p[0] for p in parts], name)
  fg3d.shade_flat(ob)
  fg3d._ensure_armature_mod(ob, arm)
  return ob


body = skin_and_join(PARTS, 'Player_Body')
GEAR_OBJS = {n: skin_and_join(ps, n) for n, ps in GEAR.items()}
# tidy material slot order
for pb in arm.pose.bones:
    pb.rotation_mode = 'QUATERNION'

# ============================================================================ pose solver
REST = {b.name: b.matrix_local.to_3x3() for b in arm.data.bones}
ORDER = sorted([b.name for b in arm.data.bones], key=lambda n: len(arm.data.bones[n].parent_recursive))
I3 = Matrix.Identity(3)


def _rot_between(a, b):
    a, b = a.normalized(), b.normalized()
    if a.dot(b) < -0.9999:
        ax = a.cross(V((0, 0, 1)))
        if ax.length < 1e-3:
            ax = a.cross(V((0, 1, 0)))
        return Matrix.Rotation(math.pi, 3, ax.normalized())
    return a.rotation_difference(b).to_matrix()


def solve(pose):
    """pose: {bone: spec}. spec keys:
       r=(x,y,z) deg  rotation about ARMATURE axes, relative to the parent's posed frame (default 0)
       abs=(x,y,z)    absolute orientation (relative to root's posed frame) -- e.g. planted feet
       aim=dir        point the bone (or with prim='grip' the held-item handle) along dir (armature axes, in the
                      posed frame of bone `frame`, default chest); sec=dir: twist so hand-Y points along sec
       t=(x,y,z)      translation in armature axes
    Returns {bone: (quat, loc)}"""
    G, out = {}, {}
    for name in ORDER:
        b = arm.data.bones[name]
        Bm = REST[name]
        spec = pose.get(name, {})
        Pd = (G[b.parent.name] @ REST[b.parent.name].inverted()) if b.parent else I3
        if 'aim' in spec:
            fr = spec.get('frame', 'chest')
            F = (G[fr] @ REST[fr].inverted()) if fr else I3
            grip = spec.get('prim') == 'grip'
            prim_rest = V((0, 0, 1)) if grip else Bm.col[1]
            tgt = (F @ V(spec['aim'])).normalized()
            R = _rot_between(prim_rest, tgt)
            if 'sec' in spec:
                s_rest = Bm.col[1] if grip else Bm.col[2]
                s1 = R @ s_rest
                s2 = F @ V(spec['sec'])
                s1p = (s1 - tgt * s1.dot(tgt))
                s2p = (s2 - tgt * s2.dot(tgt))
                if s1p.length > 1e-4 and s2p.length > 1e-4:
                    ang = s1p.angle(s2p)
                    if tgt.dot(s1p.cross(s2p)) < 0:
                        ang = -ang
                    R = Matrix.Rotation(ang, 3, tgt) @ R
            Gb = R @ Bm
        elif 'abs' in spec:
            Rd = G['root'] @ REST['root'].inverted()
            Gb = Rd @ Euler([math.radians(a) for a in spec['abs']]).to_matrix() @ Bm
        else:
            r = spec.get('r', (0, 0, 0))
            Gb = Pd @ Euler([math.radians(a) for a in r]).to_matrix() @ Bm
        G[name] = Gb
        basis = Bm.inverted() @ Pd.inverted() @ Gb
        loc = (Bm.inverted() @ Pd.inverted() @ V(spec['t'])) if 't' in spec else V((0, 0, 0))
        out[name] = (basis.to_quaternion(), loc)
    return out


def apply(sol):
    for n, (q, l) in sol.items():
        pb = arm.pose.bones[n]
        pb.rotation_quaternion = q
        pb.location = l
    bpy.context.view_layer.update()


def with_t(pose, bone, dt):
    p = {k: (dict(v) if isinstance(v, dict) else v) for k, v in pose.items()}
    sp = p.setdefault(bone, {})
    t = V(sp.get('t', (0, 0, 0))) + V(dt)
    sp['t'] = tuple(t)
    return p


ANKLE_Z = 0.08


def plant(pose):
    """Lower/raise hips so the lowest ankle is at rest ankle height (feet stay on the ground)."""
    apply(solve(pose))
    z = min(arm.pose.bones['foot.L'].head.z, arm.pose.bones['foot.R'].head.z)
    return with_t(pose, 'hips', (0, 0, ANKLE_Z - z))


def mesh_bounds():
    dg = bpy.context.evaluated_depsgraph_get()
    ev = body.evaluated_get(dg)
    me = ev.to_mesh()
    mw = body.matrix_world
    pts = [mw @ v.co for v in me.vertices]
    ev.to_mesh_clear()
    lo = V((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = V((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


# ---- mirroring helpers (character's left = +X)
def _sw(n):
    return n[:-2] + '.R' if n.endswith('.L') else n[:-2] + '.L' if n.endswith('.R') else n


def mirror_spec(sp):
    o = dict(sp)
    for k in ('r', 'abs'):
        if k in o:
            x, y, z = o[k]
            o[k] = (x, -y, -z)
    for k in ('t', 'aim', 'sec'):
        if k in o:
            x, y, z = o[k]
            o[k] = (-x, y, z)
    return o


def mirror(pose):
    return {_sw(k): (mirror_spec(v) if isinstance(v, dict) else v) for k, v in pose.items()}


def both(pose_left):
    """pose with .L entries -> add mirrored .R entries."""
    out = dict(pose_left)
    for k, v in pose_left.items():
        if k.endswith('.L'):
            out[_sw(k)] = mirror_spec(v)
    return out


def merge(*ps):
    out = {}
    for p in ps:
        for k, v in p.items():
            out[k] = dict(v) if isinstance(v, dict) else v
    return out


def armL(ua, fa, handle=None, blade=None, hand=None, frame='chest'):
    """Left arm by directions (chest frame). handle = held-item handle direction, blade = where the blade faces."""
    d = {'upper_arm.L': dict(aim=ua, frame=frame), 'forearm.L': dict(aim=fa, frame=frame)}
    if handle is not None:
        h = V(handle).normalized()
        if blade is not None:
            hd = h.cross(V(blade))          # left hand: hand-Y = handle x blade
        else:
            hd = V(hand or fa)
        d['hand.L'] = dict(aim=tuple(h), prim='grip', sec=tuple(hd), frame=frame)
    else:
        d['hand.L'] = dict(aim=hand or fa, frame=frame)
    return d


def armR(*a, **k):
    """Right arm, same args as armL but with right-side vectors."""
    # build as a left arm in mirrored space, then mirror
    def m(v):
        return None if v is None else (-v[0], v[1], v[2])
    a = [m(x) for x in a]
    k = {kk: (m(vv) if kk in ('blade', 'hand', 'handle') else vv) for kk, vv in k.items()}
    return mirror(armL(*a, **k))


def chop_blade(h):
    h = V(h).normalized()
    return (h.x, -h.z, h.y)


def slash_blade(h, sgn=1):
    h = V(h).normalized()
    b = V((-h.y, h.x, 0)) * sgn
    return tuple(b.normalized()) if b.length > 1e-4 else (0, -1, 0)


# ============================================================================ actions
LASTQ = {}


def key(frame, sol):
    for n, (q, l) in sol.items():
        pb = arm.pose.bones[n]
        q = q.copy()
        p = LASTQ.get(n)
        if p is not None and p.dot(q) < 0:
            q.negate()
        LASTQ[n] = q
        pb.rotation_quaternion = q
        pb.location = l
        pb.keyframe_insert('rotation_quaternion', frame=frame)
        pb.keyframe_insert('location', frame=frame)


def make_clip(name, frame_end, loop, keys, interp='BEZIER', planted=True):
    """keys: list of (frame, pose). Poses are planted on the ground unless planted=False / pose has '_free'."""
    LASTQ.clear()
    act = fg3d.new_action(arm, name, frame_end, loop)
    for f, p in keys:
        p = dict(p)
        free = p.pop('_free', False)
        if planted and not free:
            p = plant(p)
        key(f, solve(p))
    for fc in fg3d.action_fcurves(act):
        for kp in fc.keyframe_points:
            kp.interpolation = interp
    return act


# ---------------------------------------------------------------- base poses
LEGS_STANCE = both({'thigh.L': dict(r=(0, -4, 0)), 'shin.L': dict(r=(0, 4, 0)), 'foot.L': dict(abs=(0, 0, 8))})
RELAX_L = armL((0.22, 0.02, -1), (0.12, -0.3, -1), handle=(0.05, -1, -1), blade=(0, -1, 1))


def idle_base(breath=0.0):
    b = breath
    return merge(
        {'hips': dict(r=(0, 0, 0)), 'spine': dict(r=(2 + 1.5 * b, 0, 0)), 'chest': dict(r=(3 - 3 * b, 0, 0)),
         'neck': dict(r=(2, 0, 0)), 'head': dict(r=(-5 + 1.5 * b, 0, 0))},
        both({'shoulder.L': dict(r=(0, -3 * b, 0)),
              'thigh.L': dict(r=(-4 * b, -4, 0)), 'shin.L': dict(r=(9 * b, 4, 0)), 'foot.L': dict(abs=(0, 0, 8))}),
        both(armL((0.22 + 0.05 * b, 0.02, -1), (0.12 + 0.04 * b, -0.3 - 0.05 * b, -1),
                  handle=(0.05, -1, -1), blade=(0, -1, 1))),
    )


def ready_pose():
    """Weapon-ready stance used at the start/end of attacks (right hand leading)."""
    return merge(
        {'spine': dict(r=(4, 0, 0)), 'chest': dict(r=(4, 0, -6)), 'neck': dict(r=(0, 0, 3)),
         'head': dict(r=(-6, 0, 3))},
        {'thigh.L': dict(r=(-12, -6, 0)), 'shin.L': dict(r=(14, 6, 0)), 'foot.L': dict(abs=(0, 0, 10)),
         'thigh.R': dict(r=(8, 6, 0)), 'shin.R': dict(r=(12, -6, 0)), 'foot.R': dict(abs=(0, 0, -12))},
        armL((0.25, -0.05, -1), (0.15, -0.45, -0.9), handle=(0.05, -0.6, 0.8), blade=(0, -0.8, -0.6)),
        armR((-0.3, -0.35, -0.85), (-0.1, -0.95, -0.2), handle=(0, -0.3, 1), blade=chop_blade((0, -0.3, 1))),
    )


CLIPS = []

# ---------------------------------------------------------------- idle (12 sprite frames * 100 ms = 36 f)
make_clip('idle', 37, True, [(1, idle_base(0)), (10, idle_base(0.55)), (19, idle_base(1.0)), (28, idle_base(0.45)),
                             (37, idle_base(0))])
CLIPS.append(dict(name='idle', loop=True, source='se_idle/ne_idle', frames=37))


# ---------------------------------------------------------------- run (8 frames = 24 f)
def run_half(ph):
    """ph: 0 contact(R fwd), 1 down, 2 passing, 3 up — right leg leading. Returns pose."""
    legs = [
        dict(tR=(-40, 0, 0), sR=(14, 0, 0), fR=(-12, 0, 0), tL=(28, 0, 0), sL=(60, 0, 0), fL=(25, 0, 0), z=-0.0),
        dict(tR=(-22, 0, 0), sR=(34, 0, 0), fR=(0, 0, 0), tL=(12, 0, 0), sL=(85, 0, 0), fL=(20, 0, 0), z=-0.045),
        dict(tR=(2, 0, 0), sR=(18, 0, 0), fR=(0, 0, 0), tL=(-32, 0, 0), sL=(95, 0, 0), fL=(25, 0, 0), z=0.0),
        dict(tR=(24, 0, 0), sR=(28, 0, 0), fR=(30, 0, 0), tL=(-48, 0, 0), sL=(55, 0, 0), fL=(5, 0, 0), z=0.035),
    ][ph]
    sw = [1.0, 0.75, 0.0, -0.7][ph]  # arm swing: + = left arm forward
    hip_rz = [9, 7, 0, -6][ph]

    def arm_sw(k):  # k: + forward, - back  (left arm)
        if k >= 0:
            ua = (0.18, -0.65 * k, -1 + 0.4 * k)
            fa = (0.12, -0.6 - 0.35 * k, -0.6 + 0.9 * k)
        else:
            k = -k
            ua = (0.2, 0.55 * k, -1 + 0.2 * k)
            fa = (0.15, -0.5 + 0.4 * k, -0.9)
        h = (0.0, -1.0, -1.0 + 0.25 * max(k, 0))
        return ua, fa, h
    uaL, faL, hL = arm_sw(sw)
    uaR, faR, hR = arm_sw(-sw)
    return merge(
        {'hips': dict(r=(4, 0, hip_rz), t=(0, 0, legs['z'])), 'spine': dict(r=(8, 0, -hip_rz * 0.6)),
         'chest': dict(r=(4, 0, -hip_rz * 1.2)), 'neck': dict(r=(-2, 0, hip_rz * 0.4)),
         'head': dict(r=(-10, 0, hip_rz * 0.5))},
        {'thigh.R': dict(r=legs['tR']), 'shin.R': dict(r=legs['sR']), 'foot.R': dict(r=legs['fR']),
         'thigh.L': dict(r=legs['tL']), 'shin.L': dict(r=legs['sL']), 'foot.L': dict(r=legs['fL'])},
        armL(uaL, faL, handle=hL, blade=(0, -1, 1)),
        mirror(armL(uaR, faR, handle=hR, blade=(0, -1, 1))),
        {'_free': True},
    )


run_keys = []
for i in range(8):
    p = run_half(i % 4)
    if i >= 4:
        p = mirror(p)
        p['_free'] = True
    run_keys.append((1 + 3 * i, p))
run_keys.append((25, run_half(0)))
make_clip('run', 25, True, run_keys)
CLIPS.append(dict(name='run', loop=True, source='se_run/ne_run', frames=25))


# ---------------------------------------------------------------- attacks (right-hand versions; _l = mirror)
def armW(*a, **k):
    return armL(*a, frame='root', **k)


def armRW(*a, **k):
    return armR(*a, frame='root', **k)


def hack_keys():
    """Overhead chop with the right hand: wind-up overhead, axe drops behind the head, chop down in front."""
    rp = ready_pose()
    legs_crouch = {'thigh.L': dict(r=(-26, -6, 0)), 'shin.L': dict(r=(40, 6, 0)), 'foot.L': dict(abs=(0, 0, 10)),
                   'thigh.R': dict(r=(2, 8, 0)), 'shin.R': dict(r=(34, -8, 0)), 'foot.R': dict(abs=(0, 0, -12))}
    legs_tall = {'thigh.L': dict(r=(-10, -6, 0)), 'shin.L': dict(r=(8, 6, 0)), 'foot.L': dict(abs=(0, 0, 10)),
                 'thigh.R': dict(r=(10, 6, 0)), 'shin.R': dict(r=(4, -6, 0)), 'foot.R': dict(abs=(0, 0, -12))}
    k = []
    k.append(rp)
    # lift
    h = (0, 0.25, 1)
    k.append(merge(rp, legs_tall,
                   {'spine': dict(r=(-2, 0, -4)), 'chest': dict(r=(-4, 0, -10)), 'head': dict(r=(-10, 0, 4))},
                   armRW((-0.45, -0.45, 0.4), (-0.2, -0.15, 1), handle=h, blade=chop_blade(h)),
                   armW((0.45, -0.5, -0.6), (0.3, -0.9, -0.1), handle=(0.05, -0.6, 0.8), blade=(0, -0.8, -0.6))))
    # peak: axe hangs behind the head
    h = (0, 0.6, 0.8)
    k.append(merge(rp, legs_tall,
                   {'hips': dict(r=(-3, 0, -6)), 'spine': dict(r=(-6, 0, -6)), 'chest': dict(r=(-10, 0, -12)),
                    'neck': dict(r=(-4, 0, 4)), 'head': dict(r=(-8, 0, 6))},
                   armRW((-0.35, 0.0, 0.95), (-0.12, 0.7, 0.7), handle=h, blade=chop_blade(h)),
                   armW((0.5, -0.6, 0.15), (0.3, -0.9, 0.3), handle=(0, -0.6, 1), blade=(0, -1, -0.6))))
    # mid swing: arm forward-up, axe head above
    h = (0, -0.35, 0.95)
    k.append(merge(rp, legs_crouch,
                   {'hips': dict(r=(4, 0, 0)), 'spine': dict(r=(6, 0, 2)), 'chest': dict(r=(8, 0, 4)),
                    'head': dict(r=(-12, 0, -2))},
                   armRW((-0.3, -0.6, 0.75), (-0.15, -0.85, 0.5), handle=h, blade=chop_blade(h)),
                   armW((0.4, 0.1, -0.9), (0.3, -0.3, -0.9), handle=(0.05, -0.6, 0.8), blade=(0, -0.8, -0.6))))
    # contact: arm forward/down, axe head strikes in front at knee-waist height
    h = (0, -0.75, 0.65)
    k.append(merge(rp, legs_crouch,
                   {'hips': dict(r=(8, 0, 6)), 'spine': dict(r=(10, 0, 4)), 'chest': dict(r=(16, 0, 8)),
                    'neck': dict(r=(-4, 0, -2)), 'head': dict(r=(-18, 0, -4))},
                   armRW((-0.18, -0.97, 0.12), (-0.08, -0.97, -0.1), handle=h, blade=chop_blade(h)),
                   armW((0.45, 0.45, -0.75), (0.3, 0.1, -0.95), handle=(0.05, -0.6, 0.8), blade=(0, -0.8, -0.6))))
    # follow-through
    h = (0, -0.85, 0.5)
    k.append(merge(rp, legs_crouch,
                   {'hips': dict(r=(10, 0, 8)), 'spine': dict(r=(12, 0, 4)), 'chest': dict(r=(18, 0, 8)),
                    'neck': dict(r=(-4, 0, -2)), 'head': dict(r=(-20, 0, -4))},
                   armRW((-0.15, -0.9, -0.3), (-0.06, -0.8, -0.55), handle=h, blade=chop_blade(h)),
                   armW((0.45, 0.4, -0.8), (0.3, 0.0, -1), handle=(0.05, -0.6, 0.8), blade=(0, -0.8, -0.6))))
    k.append(rp)
    return k


def slash_keys():
    """Horizontal sweep with the right hand: wind-up to the right/back, sweep across the front to the left."""
    rp = ready_pose()
    legs = {'thigh.L': dict(r=(-14, -8, 0)), 'shin.L': dict(r=(22, 8, 0)), 'foot.L': dict(abs=(0, 0, 10)),
            'thigh.R': dict(r=(8, 8, 0)), 'shin.R': dict(r=(18, -8, 0)), 'foot.R': dict(abs=(0, 0, -12))}
    k = [rp]
    h = (-0.55, 0.45, 0.7)
    k.append(merge(rp, legs, {'hips': dict(r=(0, 0, -8)), 'spine': dict(r=(2, 0, -10)), 'chest': dict(r=(0, 0, -16)),
                              'head': dict(r=(-8, 0, 16))},
                   armRW((-0.85, 0.1, -0.2), (-0.55, -0.1, 0.8), handle=h, blade=slash_blade(h)),
                   armW((0.5, -0.55, -0.6), (0.3, -0.95, 0.0), handle=(0, -0.5, 1), blade=(0, -1, -0.5))))
    h = (-0.5, 0.6, 0.62)  # wound up: axe pointing back-right, horizontal
    k.append(merge(rp, legs, {'hips': dict(r=(0, 0, -12)), 'spine': dict(r=(2, 0, -14)),
                              'chest': dict(r=(0, -4, -20)), 'neck': dict(r=(0, 0, 10)), 'head': dict(r=(-8, 0, 24))},
                   armRW((-0.9, 0.35, 0.05), (-0.55, 0.75, 0.15), handle=h, blade=slash_blade(h)),
                   armW((0.55, -0.7, -0.35), (0.35, -0.9, 0.1), handle=(0, -0.5, 1), blade=(0, -1, -0.5))))
    h = (-0.6, -0.4, 0.7)
    k.append(merge(rp, legs, {'hips': dict(r=(2, 0, -2)), 'spine': dict(r=(4, 0, -2)), 'chest': dict(r=(4, 0, -4)),
                              'head': dict(r=(-10, 0, 4))},
                   armRW((-0.75, -0.6, -0.1), (-0.55, -0.85, -0.05), handle=h, blade=slash_blade(h)),
                   armW((0.6, -0.2, -0.75), (0.35, -0.6, -0.7), handle=(0.05, -0.6, 0.8), blade=(0, -0.8, -0.6))))
    h = (0.1, -0.7, 0.7)  # contact: straight out in front
    k.append(merge(rp, legs, {'hips': dict(r=(4, 0, 8)), 'spine': dict(r=(6, 0, 8)), 'chest': dict(r=(6, 2, 12)),
                              'head': dict(r=(-12, 0, -10))},
                   armRW((-0.2, -0.95, -0.12), (0.05, -1, -0.05), handle=h, blade=slash_blade(h)),
                   armW((0.6, 0.35, -0.7), (0.4, 0.0, -0.9), handle=(0.05, -0.6, 0.8), blade=(0, -0.8, -0.6))))
    h = (0.7, -0.2, 0.68)  # follow-through across the body to the left
    k.append(merge(rp, legs, {'hips': dict(r=(4, 0, 12)), 'spine': dict(r=(6, 0, 12)), 'chest': dict(r=(6, 4, 18)),
                              'head': dict(r=(-12, 0, -18))},
                   armRW((0.25, -0.92, -0.15), (0.7, -0.7, 0.02), handle=h, blade=slash_blade(h)),
                   armW((0.65, 0.5, -0.55), (0.45, 0.25, -0.85), handle=(0.05, -0.6, 0.8), blade=(0, -0.8, -0.6))))
    k.append(rp)
    return k


ATT_R_FRAMES = [1, 4, 8, 12, 15, 18, 22]   # se_attack_r: 7 frames -> 21 f; contact ~ sprite frame 70
ATT_L_FRAMES = [1, 4, 7, 10, 13, 16, 19]   # se_attack_l: 6 frames -> 18 f
for nm, kf, fr, mir, src, contact in [
    ('attack_hack_r', hack_keys, ATT_R_FRAMES, False, 'se_attack_r/ne_attack_r', 15),
    ('attack_hack_l', hack_keys, ATT_L_FRAMES, True, 'se_attack_l/ne_attack_l', 13),
    ('attack_slash_r', slash_keys, ATT_R_FRAMES, False, 'se_attack_r/ne_attack_r (horizontal sweep variant)', 15),
    ('attack_slash_l', slash_keys, ATT_L_FRAMES, True, 'se_attack_l/ne_attack_l (horizontal sweep variant)', 13),
]:
    poses = kf()
    if mir:
        poses = [mirror(p) for p in poses]
    make_clip(nm, fr[-1], False, list(zip(fr, poses)))
    CLIPS.append(dict(name=nm, loop=False, source=src, frames=fr[-1], contact_frame=contact))


# ---------------------------------------------------------------- hit = boxer's straight right punch (back -> front)
def punch_keys():
    """Boxing cross with the right hand, bare fists: guard -> right elbow/fist drawn back (hips+shoulders wind
    to the right) -> fist drives straight forward at chest height while hips/shoulders rotate into it -> snap back."""
    legs_box = {'thigh.L': dict(r=(-22, -6, 0)), 'shin.L': dict(r=(30, 6, 0)), 'foot.L': dict(abs=(0, 0, 10)),
                'thigh.R': dict(r=(4, 8, 0)), 'shin.R': dict(r=(26, -8, 0)), 'foot.R': dict(abs=(0, 0, -14))}
    legs_drive = {'thigh.L': dict(r=(-28, -6, 0)), 'shin.L': dict(r=(38, 6, 0)), 'foot.L': dict(abs=(0, 0, 10)),
                  'thigh.R': dict(r=(-4, 8, 0)), 'shin.R': dict(r=(22, -8, 0)), 'foot.R': dict(abs=(0, 0, -20))}
    # left fist stays up by the chin as the guard hand (empty hand: aim only)
    guardL = armW((0.30, -0.50, -0.80), (0.05, -0.70, 0.70))
    guardR = armRW((-0.30, -0.45, -0.85), (-0.05, -0.60, 0.80))
    torso0 = {'hips': dict(r=(2, 0, 0)), 'spine': dict(r=(4, 0, -2)), 'chest': dict(r=(4, 0, -6)),
              'neck': dict(r=(0, 0, 3)), 'head': dict(r=(-8, 0, 3))}
    guard = merge(legs_box, torso0, guardL, guardR)
    # wind-up: right elbow behind the body, fist pulled back beside the shoulder, torso coiled to the right
    wind = merge(legs_box,
                 {'hips': dict(r=(2, 0, -10)), 'spine': dict(r=(4, 0, -8)), 'chest': dict(r=(4, 0, -16)),
                  'neck': dict(r=(0, 0, 8)), 'head': dict(r=(-8, 0, 12))},
                 armW((0.30, -0.45, -0.85), (0.05, -0.75, 0.65)),
                 armRW((-0.30, 0.55, -0.78), (-0.08, -0.30, 0.95)))
    # drive: fist half-way out, hips already turning into the punch
    mid = merge(legs_drive,
                {'hips': dict(r=(4, 0, 4)), 'spine': dict(r=(6, 0, 2)), 'chest': dict(r=(8, 0, 6)),
                 'neck': dict(r=(0, 0, -2)), 'head': dict(r=(-10, 0, -4)), },
                armW((0.30, -0.35, -0.88), (0.05, -0.75, 0.65)),
                armRW((-0.22, -0.55, -0.55), (-0.06, -0.92, 0.35)))
    # contact: right arm fully extended straight forward at chest/chin height, right shoulder forward
    hit = merge(legs_drive,
                {'hips': dict(r=(6, 0, 14), t=(0, -0.05, 0)), 'spine': dict(r=(8, 0, 10)),
                 'chest': dict(r=(10, 0, 20)), 'neck': dict(r=(0, 0, -8)), 'head': dict(r=(-10, 0, -16))},
                armW((0.30, -0.25, -0.92), (0.05, -0.80, 0.60)),
                armRW((-0.10, -0.98, 0.12), (-0.02, -1.0, 0.08)))
    # follow-through: tiny overshoot, arm still out
    follow = merge(legs_drive,
                   {'hips': dict(r=(6, 0, 16), t=(0, -0.06, 0)), 'spine': dict(r=(8, 0, 12)),
                    'chest': dict(r=(10, 0, 22)), 'neck': dict(r=(0, 0, -9)), 'head': dict(r=(-10, 0, -18))},
                   armW((0.30, -0.25, -0.92), (0.05, -0.80, 0.60)),
                   armRW((-0.08, -0.99, 0.05), (-0.02, -1.0, 0.0)))
    return guard, wind, mid, hit, follow


_g, _w, _m, _h, _f = punch_keys()
# 1 guard, 5 wound back, 8 half-way, 10 contact, 12 extended, 19 snapped back to guard
make_clip('hit', 19, False, [(1, _g), (5, _w), (8, _m), (10, _h), (12, _f), (19, _g)])
CLIPS.append(dict(name='hit', loop=False, source='se_hit/ne_hit (boxer straight punch, back to front)', frames=19, contact_frame=10))


# ---------------------------------------------------------------- roll (23 frames = 69 f; in place)
def curl_pose(k):
    """k 0..1 crouch->full ball curl (hips rotation applied separately)."""
    return merge(
        {'spine': dict(r=(30 * k + 10, 0, 0)), 'chest': dict(r=(30 * k + 5, 0, 0)), 'neck': dict(r=(20 * k, 0, 0)),
         'head': dict(r=(25 * k, 0, 0))},
        both({'thigh.L': dict(r=(-70 - 50 * k, -6, 0)), 'shin.L': dict(r=(100 + 40 * k, 6, 0)),
              'foot.L': dict(r=(-20 + 50 * k, 0, 0))}),
        both(armL((0.3, -0.75, -0.5 + 0.2 * k), (0.0, -0.7 + 0.2 * k, -0.7 + 0.8 * k),
                  handle=(0, -0.3, 1), blade=(0, -1, -0.3))),
    )


ROLL_C = V((0, -0.08, 0.12))  # ball centre offset from hips head (hips rest frame)


def roll_pose(ang, curl, centre_y=-0.05):
    p = curl_pose(curl)
    p['hips'] = dict(r=(ang, 0, 0))
    apply(solve(p))
    lo, hi = mesh_bounds()
    cy = (lo.y + hi.y) / 2
    p = with_t(p, 'hips', (0, centre_y - cy, -lo.z))
    p['_free'] = True
    return p


roll_keys = [(1, idle_base(0))]
crouch = merge(curl_pose(0), {'hips': dict(r=(0, 0, 0))})
crouch.update(both({'foot.L': dict(abs=(0, 0, 0))}))
roll_keys.append((7, crouch))
# ball phase: dive + two somersaults
ball_f0, ball_f1 = 10, 55
for f in range(ball_f0, ball_f1 + 1, 3):
    t = (f - ball_f0) / (ball_f1 - ball_f0)
    ang = 720 * (t * t * (3 - 2 * t) * 0.35 + t * 0.65)
    curl = min(1, (f - ball_f0 + 2) / 5) if f < ball_f1 else 0.85
    roll_keys.append((f, roll_pose(ang, curl)))
rise = merge(curl_pose(0.15), {'hips': dict(r=(0, 0, 0))})
rise.update(both({'foot.L': dict(abs=(0, 0, 0))}))
roll_keys.append((61, rise))
roll_keys.append((70, idle_base(0)))
make_clip('roll', 70, False, roll_keys)
CLIPS.append(dict(name='roll', loop=False, source='se_roll', frames=70))


# ---------------------------------------------------------------- whirlwind (6 frames = 18 f, 360 deg / loop)
def whirl_pose(f):
    t = (f - 1) / 18.0
    bob = math.sin(t * 4 * math.pi)
    h = (-0.85, 0.35, -0.05)
    return merge(
        {'root': dict(r=(0, 0, 360 * t)), 'hips': dict(r=(2, 0, -10)), 'spine': dict(r=(6, 0, -6)),
         'chest': dict(r=(4 + 2 * bob, 0, -8)), 'neck': dict(r=(0, 0, 8)), 'head': dict(r=(-8, 0, 10))},
        both({'thigh.L': dict(r=(-8, -12, 0)), 'shin.L': dict(r=(22 + 4 * bob, 10, 0)), 'foot.L': dict(abs=(0, 0, 4))}),
        armRW((-1, -0.05, 0.05 + 0.05 * bob), (-1, 0.15, 0.0), handle=h, blade=slash_blade(h)),
        armW((1, 0.1, 0.0 - 0.05 * bob), (1, 0.25, 0.05), handle=(0, -0.3, 1), blade=(0, -1, -0.3)),
    )


ww = make_clip('whirlwind', 19, True, [(f, whirl_pose(f)) for f in range(1, 20)], interp='LINEAR')
CLIPS.append(dict(name='whirlwind', loop=True, source='whirlwind', frames=19))


# ============================================================================ proxy axe (preview only)
def rest_pose():
    for pb in arm.pose.bones:
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)
        pb.scale = (1, 1, 1)
    arm.animation_data.action = None
    bpy.context.view_layer.update()


def proxy_axe(side):
    parts = [
        box(f'_pa_handle{side}', (0, 0, 0.2), (0.045, 0.045, 0.7), 'strap', bevel=0.2),
        box(f'_pa_head{side}', (0, -0.09, 0.47), (0.03, 0.2, 0.13), 'ironlight', bevel=0.15),
        box(f'_pa_edge{side}', (0, -0.19, 0.47), (0.02, 0.04, 0.22), 'eye', bevel=0.1),
    ]
    ob = fg3d.join(parts, f'_prev_axe{side}')
    rest_pose()
    gb = arm.data.bones[f'grip.{side}']
    ob.parent = arm
    ob.parent_type = 'BONE'
    ob.parent_bone = f'grip.{side}'
    bpy.context.view_layer.update()
    ob.matrix_world = Matrix.Translation(gb.head_local)
    return ob


axeR = proxy_axe('R')
axeL = proxy_axe('L')


def strips(names, outdir, size=256):
    os.makedirs(outdir, exist_ok=True)
    for c in CLIPS:
        if names and c['name'] not in names:
            continue
        n = c['name']
        useR = n.startswith('attack') or n == 'whirlwind' or (TEST and n in ('idle', 'run'))
        useL = n.endswith('_l')
        axeR.hide_render = not (useR and not useL)
        axeL.hide_render = not useL
        objs = [body] + ([axeR] if not axeR.hide_render else []) + ([axeL] if not axeL.hide_render else [])
        fg3d.render_action_strip(os.path.join(outdir, f'{n}.png'), arm, n, objs=objs, size=size)


def set_gear_render(on):
    for o in GEAR_OBJS.values():
        o.hide_render = not on


print('TRIS', fg3d.tri_count([body]))
if TEST:
    if TEST.startswith('dbg'):
        for clip, fr in [('idle', 1), ('attack_hack_r', 15), ('attack_hack_r', 8)]:
            a = bpy.data.actions[clip]
            arm.animation_data.action = a
            arm.animation_data.action_slot = a.slots[0]
            bpy.context.scene.frame_set(fr)
            for bn in ('grip.R', 'hand.R', 'forearm.R', 'upper_arm.R'):
                m = arm.pose.bones[bn].matrix
                print(clip, fr, bn, 'Y', tuple(round(c, 2) for c in m.col[1][:3]), 'Z', tuple(round(c, 2) for c in m.col[2][:3]), 'head', tuple(round(c, 2) for c in m.col[3][:3]))
            print('axe world', axeR.matrix_world.to_translation(), axeR.matrix_world.col[2][:3])
    elif TEST.startswith('grid'):
        from PIL import Image, ImageDraw
        # grid:clip:f1,f2,..:az:el[;...]
        rows = []
        for spec in TEST.split(';'):
            _, clip, frs, az, el = spec.split(':')
            a = bpy.data.actions[clip]
            arm.animation_data.action = a
            arm.animation_data.action_slot = a.slots[0]
            axeL.hide_render = not clip.endswith('_l')
            axeR.hide_render = clip.endswith('_l') or clip in ('hit', 'roll')
            objs = [body] + [o for o in (axeR, axeL) if not o.hide_render]
            bpy.context.scene.frame_set(1)
            sz = 200
            fg3d._preview_rig(objs, size=sz, margin=1.25, azimuth=float(az), elevation=float(el))
            tiles = []
            for fr in frs.split(','):
                bpy.context.scene.frame_set(int(fr))
                bpy.context.scene.render.filepath = '/tmp/pete_test/_t.png'
                bpy.ops.render.render(write_still=True)
                im = Image.open('/tmp/pete_test/_t.png').convert('RGB')
                ImageDraw.Draw(im).text((4, 4), f'{clip} {fr}', fill=(200, 0, 0))
                tiles.append(im)
            fg3d._clear_preview()
            row = Image.new('RGB', (sz * len(tiles), sz))
            for i, t in enumerate(tiles):
                row.paste(t, (i * sz, 0))
            rows.append(row)
        W = max(r.width for r in rows)
        out = Image.new('RGB', (W, sum(r.height for r in rows)))
        y = 0
        for r in rows:
            out.paste(r, (0, y)); y += r.height
        out.save('/tmp/pete_test/grid.png')
    elif TEST.startswith('still'):
        for spec in TEST.split(';'):
            _, clip, fr, az, el = spec.split(':')
            a = bpy.data.actions[clip]
            arm.animation_data.action = a
            arm.animation_data.action_slot = a.slots[0]
            bpy.context.scene.frame_set(int(fr))
            axeL.hide_render = not clip.endswith('_l')
            axeR.hide_render = clip.endswith('_l')
            fg3d.render_preview(f'/tmp/pete_test/still_{clip}_{fr}_{az}.png', [body], size=400,
                                azimuth=float(az), elevation=float(el))
    elif TEST == 'rest':
        axeR.hide_render = axeL.hide_render = True
        fg3d.render_turnaround('/tmp/pete_test/turn_gear.png', [body], size=300)
        set_gear_render(False)
        fg3d.render_turnaround('/tmp/pete_test/turn.png', [body], size=300)
    else:
        strips(TEST.split(','), '/tmp/pete_test', size=220)
    sys.exit(0)

# ---- final: gear preview, strips with proxy axes (naked), remove proxies, then the standard finish
axeR.hide_render = axeL.hide_render = True
fg3d.render_turnaround(os.path.join(OUT, 'turnaround_gear.png'), [body], size=360)
set_gear_render(False)
strips(None, os.path.join(OUT, 'anim'))
for o in (axeR, axeL):
    me = o.data
    bpy.data.objects.remove(o, do_unlink=True)
    bpy.data.meshes.remove(me)
rest_pose()
fg3d.stash_all(arm)
rest_pose()
fg3d.finish(OUT, NAME, anim_arm=arm, clips=CLIPS, strips=False, notes=(
    'Hero character. Rest pose = T-pose (Unity Humanoid). Naked base mesh Player_Body on Player_Rig. '
    'grip.L/grip.R: non-deforming, head at palm centre, tail +Z: parent hand items there with zero offset '
    '(handle +Z, blade -Y); clips pose the hands so a held tool points correctly (handle perpendicular to forearm). '
    'hit: boxer straight right punch, 19 frames (wind-up f5, contact f10, back to guard f19). '
    'roll is in place (2 forward somersaults, f10-55). whirlwind spins the root bone 360 deg per loop (linear keys). '
    'attack_*_l clips are mirrors of the _r clips with the se_attack_l timing (18 f). slash = horizontal sweep '
    'variant derived from the attack frames. Anim strips were rendered with a temporary proxy axe in grip.R/grip.L. '
    'Gear meshes Player_Pants / Player_Bag / Player_Helmet are skinned to the same rig and exported in the FBX; '
    'Unity PaperDoll hides them until the matching EquipSlot (Legs / Bag / Head) is worn. '
    'Grip aim: idle/run hold tools 45 deg forward-down; attack clips keep the tool pointing upward.'))
set_gear_render(True)
fg3d.save_blend(os.path.join(OUT, NAME + '.blend'))
