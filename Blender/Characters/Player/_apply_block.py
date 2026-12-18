# Builds the `block` clip: shield in the RIGHT (off) hand, held while the block button is down.
# Poses authored in "script space" (forward -Y, R at -X) and converted by flip(); reuses helpers from _apply_punch.py.
# Reference points (sword-and-shield guides): shield-side foot/shoulder forward in a bladed stance, knees and elbow
# bent, shield centred in front of the torso with its rim about nose/eye height, the weapon hand kept behind the shield.
import bpy, math

def build(ns, t_stance=0.55):
    solve, plant, flip, apply, merge, armW, armRW, mirror, arm, V = (ns[k] for k in ('solve','plant','flip','apply','merge','armW','armRW','mirror','arm','V'))
    def nrm(v): return tuple(V(v).normalized())
    def lerp3(a, b, t): return nrm(tuple(a[i] + (b[i] - a[i]) * t for i in range(3)))

    def stance_left_fwd(t, crouch, hit=0.0):      # same construction as the bow stance (left foot/shoulder forward); mirrored below
        legs = {'thigh.L': dict(r=(-6*t - 20*crouch - 6*hit, -7*t, 0)), 'shin.L': dict(r=(10*t + 28*crouch + 8*hit, 7*t, 0)), 'foot.L': dict(abs=(0, 0, 10 - 90*t)),
                'thigh.R': dict(r=(-2*t - 10*crouch - 4*hit, 7*t, 0)), 'shin.R': dict(r=(8*t + 22*crouch + 6*hit, -7*t, 0)), 'foot.R': dict(abs=(0, 0, -12 - 68*t))}
        torso = {'hips': dict(r=(2 + 4*crouch - 3*hit, 0, -70*t), t=(0, 0.05*hit, 0)), 'spine': dict(r=(2 + 6*crouch - 9*hit, 0, -6*t + 4*hit)), 'chest': dict(r=(2 + 4*crouch - 8*hit, 0, -10*t + 6*hit)),
                 'neck': dict(r=(0, 0, 38*t)), 'head': dict(r=(-4 - 7*hit, 0, 38*t - 6*hit))}
        return merge(legs, torso)

    def pose(t, crouch, up, hit=0.0):
        """up 0 = relaxed, 1 = shield braced up in front. Stance is mirrored so the RIGHT foot/shoulder leads."""
        body = mirror(stance_left_fwd(t, crouch, hit))
        # weapon (left, main) hand stays low and back behind the shield
        left = armW((0.30, 0.05, -0.95), (0.18, -0.45, -0.85), handle=(0.05, -0.6, 0.8), blade=(0, -0.8, -0.6))
        ua = lerp3((-0.25, -0.05, -1.0), (-0.22, -0.55, -0.72), up)     # elbow tucked down/forward at the ribs
        fa = lerp3((-0.15, -0.45, -0.9), (0.50, -0.35, 0.80), up)       # forearm up and in: grip about chest/chin height
        ua = lerp3(ua, (-0.30, -0.12, -0.90), hit)     # impact: elbow driven back into the ribs
        fa = lerp3(fa, (0.55, -0.08, 0.80), hit)       # shield pushed in toward the body (held close = absorbs the blow)
        up_ = up > 0.5
        right = armRW(ua, fa, handle=(0, 0, 1) if up_ else (0.05, -1, -1), blade=(0, -1, 0) if up_ else (0, -1, 1))
        return merge(body, left, right)

    keys = [(1, pose(0.0, 0.0, 0.0)), (4, pose(0.35, 0.5, 0.7)), (7, pose(t_stance, 1.0, 1.0)), (10, pose(t_stance, 0.9, 1.0))]
    ns['write_action']('block', keys)
    P = lambda h: pose(t_stance, 0.9, 1.0, h)
    ns['write_action']('block_hit', [(1, P(0.0)), (3, P(1.0)), (6, P(0.4)), (9, P(0.12)), (12, P(0.0))])
