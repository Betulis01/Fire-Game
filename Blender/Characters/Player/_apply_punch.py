import bpy, math
from mathutils import Vector, Matrix, Quaternion, Euler
V = Vector
arm = bpy.data.objects['Player_Rig']
REST = {b.name: b.matrix_local.to_3x3() for b in arm.data.bones}
ORDER = sorted([b.name for b in arm.data.bones], key=lambda n: len(arm.data.bones[n].parent_recursive))
I3 = Matrix.Identity(3)
arm.animation_data_create()
for _b in arm.pose.bones: _b.rotation_mode = 'QUATERNION'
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


def armW(*a, **k):
    return armL(*a, frame='root', **k)


def armRW(*a, **k):
    return armR(*a, frame='root', **k)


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


def hit_pose(k):
    base = idle_base(0)
    return merge(base,
                 {'hips': dict(r=(-6 * k, 0, 4 * k), t=(0, 0.05 * k, 0)), 'spine': dict(r=(-10 * k, 3 * k, 0)),
                  'chest': dict(r=(-12 * k, 4 * k, 6 * k)), 'neck': dict(r=(-8 * k, 0, 0)),
                  'head': dict(r=(-5 - 16 * k, -8 * k, -6 * k)),
                  'thigh.L': dict(r=(-14 * k, -4, 0)), 'shin.L': dict(r=(22 * k, 4, 0)),
                  'thigh.R': dict(r=(6 * k, 4, 0)), 'shin.R': dict(r=(26 * k, -4, 0)),
                  'foot.R': dict(abs=(0, 0, -8))},
                 armR((-0.22 - 0.55 * k, 0.02 + 0.45 * k, -1 + 0.6 * k), (-0.12 - 0.3 * k, -0.3 + 0.2 * k, -1 + 1.1 * k),
                      handle=(-0.05, -1, 0.45 + 0.5 * k), blade=(0, -0.45, -1)) if k else {},
                 armL((0.22 + 0.35 * k, 0.02 - 0.2 * k, -1 + 0.3 * k), (0.12 + 0.2 * k, -0.3 - 0.3 * k, -1 + 0.6 * k),
                      handle=(0.05, -1, 0.45), blade=(0, -0.45, -1)) if k else {})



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

def flip(pose):  # script space (forward -Y, R at -X) -> this file (forward +Y, R at +X): 180 deg about Z
    out = {}
    for b, sp in pose.items():
        if not isinstance(sp, dict): out[b] = sp; continue
        sp = dict(sp)
        for k in ('r', 'abs', 't', 'aim', 'sec'):
            if k in sp:
                x, y, z = sp[k]; sp[k] = (-x, -y, z)
        out[b] = sp
    return out

def _channelbags(act):
    return [cb for l in act.layers for s in l.strips for cb in s.channelbags]

def write_action(name, frames_poses, mirrored=False):
    act = bpy.data.actions.get(name) or bpy.data.actions.new(name)
    for cb in _channelbags(act):
        for fc in list(cb.fcurves): cb.fcurves.remove(fc)
    arm.animation_data.action = act
    if act.slots: arm.animation_data.action_slot = act.slots[0]
    LASTQ.clear()
    for fr, p in frames_poses:
        if mirrored: p = mirror(p)
        key(fr, solve(plant(flip(dict(p)))))
    if not act.slots: raise RuntimeError('no slot for ' + name)
    arm.animation_data.action_slot = act.slots[0]
    for cb in _channelbags(act):
        for fc in cb.fcurves:
            for kp in fc.keyframe_points: kp.interpolation = 'BEZIER'
    act.use_fake_user = True
    act['fg_loop'] = False
    act.use_frame_range = True
    act.frame_start = 1; act.frame_end = frames_poses[-1][0]
    return act

def build_all():
    write_action('hit', [(1, hit_pose(0)), (3, hit_pose(1)), (6, hit_pose(0.6)), (10, hit_pose(0))])
    g, w, m, h, f = punch_keys()
    write_action('punch_r', [(1, g), (6, w), (11, m), (15, h), (18, f), (22, g)])
    write_action('punch_l', [(1, g), (5, w), (9, m), (13, h), (16, f), (19, g)], mirrored=True)
    hh = bpy.data.actions['hit']; arm.animation_data.action = hh; arm.animation_data.action_slot = hh.slots[0]
    bpy.context.scene.frame_set(1)
