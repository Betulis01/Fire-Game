using System;
using System.Collections.Generic;
using UnityEngine;

// The axe in flight from AxeThrowSkill, spawned from the Thrown Axe prefab
// (Prefabs/Skills). 3D: this root flies at the height of the hand it left above whoever's
// feet it's heading for, up or down a cliff and over a hill in between; its `spin` child turns end over end (around the horizontal axis across
// the throw), carrying the axe's model -- `model` when set, else a visual copy of the
// thrown item's own meshes -- offset so it spins about its middle, not the grip it's
// pivoted on. Real-time lighting casts its shadow (the old sprite `art`/`shadow` are
// unused and hidden). Add trails or particles to the prefab freely: under `spin` they
// turn with the axe, under the root they only follow it. The curves run in
// ground coordinates (world X, world Z); the height eases along them. It flies out and comes back the same way:
//   Out   -- a quadratic Bezier to its current target's hurt collider, swung out to
//            the side opposite the return (so out and back trace a loop), its end
//            re-aimed every frame so a moving target still gets hit; it passes
//            through everything else. On contact it lands the hit (HitResolution, so
//            knockback, effects and XP all apply) and sticks.
//            No target (it curves to `range` along the aim), a target that died or
//            got further than 1.5x `range` from where the hop began: it loses speed
//            over the last stretch and turns back -- or, with targets left, hops on.
//   Stuck -- hangs in the target for `stickTime`, riding along if it moves, not
//            spinning. Then, with targets left (a ranked throw hits several), it hops
//            Out again to the one closest to the target it just hit, the curve
//            bowing the other way each hop; with none left, it heads Back.
//   Back  -- a quadratic Bezier to the hand, its end tracking the hand live and its
//            control point swung out to one side, for the sweeping return. Slow to
//            start, then a whoosh. Over the last quarter the spin settles into the
//            held axe's own pose, so the hand-off doesn't pop.
// Arriving calls `caught` and the axe is gone (the skill shows the held one again).
public class ThrownAxe : MonoBehaviour
{
    [Serializable]
    public struct Settings
    {
        [Tooltip("Furthest it flies with no target (it chases one up to 1.5x this).")]
        public float range;
        public float outSpeed;
        [Tooltip("Top speed on the way back (it eases in from a third of this).")]
        public float returnSpeed;
        [Tooltip("Seconds it hangs in what it hit before flying back.")]
        public float stickTime;
        [Tooltip("Degrees per second.")]
        public float spinSpeed;
        [Tooltip("How far the return swings out to the side, as a fraction of its length.")]
        public float returnCurve;
    }

    enum Phase { Out, Stuck, Back }

    const float HitRadius = 0.12f;      // this close to the hurt collider counts as contact
    const float SlowdownFraction = 0.3f; // the last stretch of a miss loses speed
    const float SettleFraction = 0.25f;  // the last stretch home settles into the held pose

    [SerializeField] Transform spin;
    [Tooltip("3D: model spawned under `spin` (e.g. the StoneAxe model). Empty = a visual copy " +
             "of the thrown item's own meshes.")]
    [SerializeField] GameObject model;

    Settings cfg;
    GameObject owner;
    AttackData attack;
    Hurtbox target;                                  // the hop's target; null = a miss
    readonly List<Hurtbox> remaining = new();        // targets still to hop to
    Transform hand;
    Transform held;                                  // the thrown item in the hand (hidden meanwhile)
    Vector3 heldCentreLocal;                         // its model's middle, in its own space
    float curveSide;
    Action caught;

    // For the audio layer (on the Thrown Axe prefab): sinking into its target, and
    // heading home -- ripped out of the target (true) or a miss turning back (false).
    public event Action<Vector3> Stuck;
    public event Action<bool> Returning;

    const float Clearance = 0.15f;   // it never dips closer to the ground than this

    float height;        // of the hand, above the feet
    float outFromY, outToY, backFromY;
    Phase phase;
    Vector2 dir;
    Vector2 outFrom;
    Vector2 outTo;       // the Out curve's end: the target's latest contact point
    float outT;
    bool lost;           // the target died or got away: the curve's end stays put
    float stuckUntil;
    Vector3 stuckOffset;
    Vector2 backFrom;
    float backT;
    Vector3 spinAxis;    // world axis it turns about: across the throw, so it goes end over end

    // Throw a `prefab` from `hand` (`held` is the axe item being thrown) along `aim`
    // (ground dir), at `targets` in turn -- the first, then whichever left is closest
    // to the one just hit (none, or none still alive: straight along the aim).
    // `height` is the hand's height above the ground; `curveSide` (+1/-1) which side
    // the return swings out to.
    public static ThrownAxe Launch(ThrownAxe prefab, Transform held, Transform hand, float height, Vector2 aim,
                                   IReadOnlyList<Hurtbox> targets, GameObject owner, in AttackData attack, in Settings cfg,
                                   float curveSide, Action caught)
    {
        Vector3 centre = held != null ? VisualCentre(held) : hand != null ? hand.position : Vector3.zero;
        ThrownAxe axe = Instantiate(prefab, centre, Quaternion.identity);
        axe.name = prefab.name;
        if (axe.spin == null) axe.spin = axe.transform;

        axe.held = held;
        if (held != null)
        {
            axe.heldCentreLocal = held.InverseTransformPoint(centre);
            axe.spin.SetPositionAndRotation(centre, held.rotation);
        }
        axe.BuildVisual();

        axe.cfg = cfg;
        axe.owner = owner;
        axe.attack = attack;
        if (targets != null)
            foreach (Hurtbox hb in targets)
                if (Valid(hb)) axe.remaining.Add(hb);
        axe.target = axe.remaining.Count > 0 ? axe.remaining[0] : null;
        if (axe.target != null) axe.remaining.RemoveAt(0);
        axe.hand = hand;
        axe.height = height;
        axe.curveSide = curveSide;
        axe.caught = caught;
        axe.dir = aim.sqrMagnitude > 1e-6f ? aim.normalized : Vector2.right;
        // over the top, toward the throw: turning about the axis to the throw's right
        // carries the top forward
        axe.spinAxis = Vector3.Cross(Vector3.up, axe.dir.ToWorldDir()).normalized;
        axe.outFrom = centre.ToGround();
        axe.outTo = axe.target != null ? axe.target.HurtCollider.ClosestGroundPoint(axe.outFrom) : axe.outFrom + axe.dir * cfg.range;
        axe.outFromY = axe.HandY;
        axe.outToY = axe.target != null ? axe.TargetY : Ground.HeightAt(axe.outTo.ToWorld(axe.HandY - height)) + height;
        axe.Place(axe.outFrom, axe.outFromY);
        return axe;
    }

    // World height of the hand it belongs to (steady: not bobbing with the animation).
    float HandY => (owner != null ? owner.transform.position.y : 0f) + height;

    // World height it flies at its target.
    float TargetY => target.Owner.transform.position.y + height;

    void Update()
    {
        float dt = Time.deltaTime;   // hit stop freezes it with everything else
        if (dt <= 0f) return;

        switch (phase)
        {
            case Phase.Out: FlyOut(dt); break;
            case Phase.Stuck: Stick(); break;
            case Phase.Back: FlyBack(dt); break;
        }
    }

    void FlyOut(float dt)
    {
        if (!lost && target != null)
        {
            if (!Valid(target)) lost = true;
            else
            {
                Vector2 at = target.HurtCollider.ClosestGroundPoint(transform.GroundPos());
                if (Vector2.Distance(outFrom, at) > cfg.range * 1.5f) lost = true;
                else { outTo = at; outToY = TargetY; }
            }
        }
        bool chasing = target != null && !lost;

        // the Out curve swings to the side opposite the return's (Control on the
        // reversed chord), a miss loses speed over its last stretch
        Vector2 control = Control(outFrom, outTo);
        float slow = chasing ? 1f : Mathf.Lerp(0.3f, 1f, Mathf.Clamp01((1f - outT) / SlowdownFraction));
        outT = Mathf.Min(1f, outT + cfg.outSpeed * slow * dt / Length(outFrom, control, outTo));
        Vector2 pos = Bezier(outFrom, control, outTo, outT);
        Spin(dt);
        Place(pos, Mathf.Lerp(outFromY, outToY, outT));

        if (chasing)
        {
            Vector2 contact = target.HurtCollider.ClosestGroundPoint(pos);
            if (outT >= 1f || Vector2.Distance(pos, contact) <= HitRadius) Hit(contact.ToWorld(transform.position.y));
            return;
        }

        // the target died or got away: on to the next one, else finish the miss
        if (lost && HopOn(pos)) return;
        if (outT >= 1f) TurnBack();
    }

    void Hit(Vector3 point)
    {
        HitResolution.Deliver(target, owner, attack, point);
        HitResolution.NotifyAttacker(owner, attack, point);

        transform.position = point;
        stuckOffset = point - target.Owner.transform.position;
        stuckUntil = Time.time + cfg.stickTime;
        phase = Phase.Stuck;
        Stuck?.Invoke(point);
    }

    void Stick()
    {
        Vector2 at = transform.GroundPos();
        if (target != null && target.Owner != null)
        {
            at = target.Owner.transform.GroundPos();
            transform.position = target.Owner.transform.position + stuckOffset;
        }
        if (Time.time < stuckUntil) return;
        if (!HopOn(at)) TurnBack();
    }

    // Start an Out hop from here to the remaining target closest to `from` (the one just
    // hit, or where a lost one was); false when none is left alive.
    bool HopOn(Vector2 from)
    {
        Hurtbox next = null;
        float best = float.MaxValue;
        for (int i = remaining.Count - 1; i >= 0; i--)
        {
            Hurtbox hb = remaining[i];
            if (!Valid(hb))
            {
                remaining.RemoveAt(i);
                continue;
            }
            float d = (hb.Owner.transform.GroundPos() - from).sqrMagnitude;
            if (d < best)
            {
                best = d;
                next = hb;
            }
        }
        if (next == null) return false;

        remaining.Remove(next);
        target = next;
        lost = false;
        outFrom = transform.GroundPos();
        outT = 0f;
        outTo = next.HurtCollider.ClosestGroundPoint(outFrom);
        outFromY = transform.position.y;
        outToY = TargetY;
        curveSide = -curveSide;   // zigzag: each hop bows the other way
        phase = Phase.Out;
        return true;
    }

    void TurnBack()
    {
        bool fromTarget = phase == Phase.Stuck;
        backFrom = transform.GroundPos();
        backFromY = transform.position.y;
        backT = 0f;
        phase = Phase.Back;
        Returning?.Invoke(fromTarget);
    }

    void FlyBack(float dt)
    {
        if (hand == null)
        {
            Catch();
            return;
        }

        Vector2 to = held != null ? held.TransformPoint(heldCentreLocal).ToGround() : hand.GroundPos();
        Vector2 control = Control(backFrom, to);
        float speed = cfg.returnSpeed * Mathf.Lerp(0.35f, 1.3f, backT);   // eases in: slow, then a whoosh
        backT = Mathf.Min(1f, backT + speed * dt / Length(backFrom, control, to));
        Vector2 pos = Bezier(backFrom, control, to, backT);

        Spin(dt);
        float settle = Mathf.InverseLerp(1f - SettleFraction, 1f, backT);
        if (settle > 0f && held != null)
            spin.rotation = Quaternion.Slerp(spin.rotation, held.rotation, settle);
        Place(pos, Mathf.Lerp(backFromY, HandY, backT));

        if (backT >= 1f) Catch();
    }

    static Vector2 Bezier(Vector2 a, Vector2 c, Vector2 b, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * c + t * t * b;
    }

    // The curve's length, roughly (along its control polygon): progress per frame.
    static float Length(Vector2 a, Vector2 c, Vector2 b) =>
        Mathf.Max(0.01f, Vector2.Distance(a, c) + Vector2.Distance(c, b));

    // A flight's control point: the chord's middle, swung out to `curveSide` of it.
    // Out and back run the chord opposite ways, so they swing to opposite sides.
    Vector2 Control(Vector2 from, Vector2 to)
    {
        Vector2 chord = to - from;
        Vector2 side = new Vector2(-chord.y, chord.x) * (curveSide * cfg.returnCurve);
        return (from + to) * 0.5f + side;
    }

    void Catch()
    {
        caught?.Invoke();
        Destroy(gameObject);
    }

    // End over end, about the horizontal axis across the throw.
    void Spin(float dt)
    {
        if (spinAxis.sqrMagnitude < 1e-6f) return;
        spin.rotation = Quaternion.AngleAxis(cfg.spinSpeed * dt, spinAxis) * spin.rotation;
    }

    // Move to ground point `pos` at world height `y`, or just over the ground where that's higher.
    void Place(Vector2 pos, float y)
    {
        Vector3 at = pos.ToWorld(y);
        if (Ground.TrySample(at, out RaycastHit hit)) at.y = Mathf.Max(y, hit.point.y + Clearance);
        transform.position = at;
    }

    // ----- 3D visual ----------------------------------------------------------------

    // The model under `spin`, offset so `spin` turns it about its middle.
    void BuildVisual()
    {
        Transform visual;
        if (model != null)
        {
            visual = Instantiate(model, spin).transform;
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            if (held != null)
            {
                // the held item's world scale, as the 2D art took on the hand's
                Vector3 hs = held.lossyScale, ps = spin.lossyScale;
                visual.localScale = new Vector3(SafeDiv(hs.x, ps.x), SafeDiv(hs.y, ps.y), SafeDiv(hs.z, ps.z));
            }
        }
        else if (held != null) visual = CopyMeshes(held, spin);
        else return;

        if (TryRendererBounds(visual, out Bounds b)) visual.position += spin.position - b.center;
    }

    static float SafeDiv(float a, float b) => Mathf.Abs(b) < 1e-6f ? a : a / b;

    // A renderer-only copy of an item's meshes (no colliders, no scripts), placed where
    // they are now, parented under `parent`.
    static Transform CopyMeshes(Transform item, Transform parent)
    {
        Transform root = new GameObject("Model").transform;
        root.SetParent(parent, false);
        root.SetPositionAndRotation(item.position, item.rotation);
        foreach (Renderer r in item.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
            else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf)) mesh = mf.sharedMesh;
            if (mesh == null) continue;   // particles, trails, leftover sprites

            GameObject piece = new GameObject(r.name);
            piece.transform.SetParent(root, false);
            piece.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
            Vector3 ls = r.transform.lossyScale, ps = root.lossyScale;
            piece.transform.localScale = new Vector3(SafeDiv(ls.x, ps.x), SafeDiv(ls.y, ps.y), SafeDiv(ls.z, ps.z));
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer copy = piece.AddComponent<MeshRenderer>();
            copy.sharedMaterials = r.sharedMaterials;
            copy.shadowCastingMode = r.shadowCastingMode;
        }
        return root;
    }

    static bool TryRendererBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool any = false;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (!any) { bounds = r.bounds; any = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return any;
    }

    // World position of an item's model middle (its grip pivot when it has no meshes).
    static Vector3 VisualCentre(Transform item) =>
        TryRendererBounds(item, out Bounds b) ? b.center : item.position;

    static bool Valid(Hurtbox hb) =>
        hb != null && hb.HurtCollider != null && hb.Health != null && !hb.Health.IsDead && hb.CanBeHit;
}
