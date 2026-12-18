# Builds attack_bow_l (bow in LEFT hand, draw with right) and attack_bow_r (mirror) in the open Player.blend.
# Run inside Blender AFTER exec'ing _apply_punch.py into `ns` (reuses its solver/helpers). Poses are authored in
# "script space" (forward -Y, R at -X) and converted by flip(). Form from standard archery references:
# side-on stance, T-form (bow arm straight at target, shoulder height), draw with back tension, anchor at the
# face, release (hand slides back along the jaw/neck), follow-through (bow arm stays on target).
import bpy, math

def build(ns):
    solve, plant, flip, apply, merge, armW, armRW, arm, V = (ns[k] for k in ('solve','plant','flip','apply','merge','armW','armRW','arm','V'))
    def nrm(v): return tuple(V(v).normalized())
    def lerp3(a, b, t): return nrm(tuple(a[i] + (b[i] - a[i]) * t for i in range(3)))
    Lf = arm.data.bones['forearm.R'].length
    def stance(t, rel=0.0):
        legs = {'thigh.L': dict(r=(-6*t, -7*t, 0)), 'shin.L': dict(r=(10*t, 7*t, 0)), 'foot.L': dict(abs=(0, 0, 10 - 90*t)),
                'thigh.R': dict(r=(-2*t, 7*t, 0)), 'shin.R': dict(r=(8*t, -7*t, 0)), 'foot.R': dict(abs=(0, 0, -12 - 68*t))}
        torso = {'hips': dict(r=(2, 0, -70*t)), 'spine': dict(r=(2, 0, -6*t)), 'chest': dict(r=(2, 0, -14*t - 6*rel)),
                 'neck': dict(r=(0, 0, 45*t)), 'head': dict(r=(-4, 0, 45*t + 4*rel))}
        return merge(legs, torso)
    def bow_arm(r):
        ua = lerp3((0.25, -0.05, -1.0), (0.02, -1.0, 0.04), r); fa = lerp3((0.15, -0.45, -0.9), (0.0, -1.0, 0.03), r)
        up = r > 0.5   # bow riser vertical (+Z), bow back toward the target (-Y)
        return armW(ua, fa, handle=(0, 0, 1) if up else (0.05, -1, -1), blade=(0, -1, 0) if up else (0, -1, 1))
    def head_pt(off): return arm.pose.bones['head'].head + V(off)   # file space: +X char right, +Y forward, +Z up
    def solve_draw(base, anchor, bend=0.95):
        """pick the draw elbow direction so the wrist lands on `anchor` (head-relative offset); aim the forearm at it"""
        best = None
        for phi in range(0, 91, 3):
            for droop in (-0.15, 0.0, 0.1, 0.25):
                p = math.radians(phi); ua = nrm((-math.sin(p), math.cos(p), droop))
                apply(solve(plant(flip(dict(merge(base, armRW(ua, (-0.1, -0.9, -0.2))))))))
                E = arm.pose.bones['forearm.R'].head.copy(); A = head_pt(anchor)
                err = abs((A - E).length - Lf * bend)
                if best is None or err < best[0]: best = (err, ua, A, E)
        _, ua, A, E = best; f = (A - E).normalized()
        return merge(base, armRW(ua, (-f.x, -f.y, f.z)))
    base = lambda t, r, rel=0.0: merge(stance(t, rel), bow_arm(r))
    k = {}
    k[1]  = merge(stance(0), bow_arm(0), armRW((-0.30, -0.45, -0.85), (-0.10, -0.90, -0.30)))   # ready
    k[5]  = merge(base(0.9, 1.0), armRW((-0.35, -0.25, -0.90), (-0.15, -0.9, -0.2)))             # turn side-on, raise bow arm, hook string
    k[10] = solve_draw(base(1.0, 1.0), (0.12, 0.12, -0.10), bend=1.0)                           # draw
    k[14] = solve_draw(base(1.0, 1.0), (0.16, -0.06, -0.02), bend=0.97)                         # full draw / anchor (ChargeReady)
    k[16] = solve_draw(base(1.0, 1.0, 1.0), (0.17, -0.24, 0.0), bend=0.95)                      # release: hand slides back
    k[20] = solve_draw(base(1.0, 1.0, 1.0), (0.17, -0.28, -0.04), bend=0.95)                    # follow-through, bow arm stays on target
    k[27] = k[1]
    frames = [(1, k[1]), (5, k[5]), (10, k[10]), (14, k[14]), (15, k[14]), (16, k[16]), (20, k[20]), (27, k[27])]
    ns['write_action']('attack_bow_l', frames)
    ns['write_action']('attack_bow_r', frames, mirrored=True)
