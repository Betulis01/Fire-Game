using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Leaves trodden-snow footprints behind an entity. 3D: every step spawns a flat
// footprint decal (footprintPrefab, made from Models/Effects/SnowFootprint) on the
// ground, turned to the walking direction (the patch's long axis, local X, along the
// walk) and alternating left / right. Steps come from the run / walk clips'
// OnFootstep Animation Events (forwarded to this root by AnimEventRelay); between
// events -- or for anything without them (a lunge, knockback, a model with no event)
// -- a step is also laid every `stepLength` moved, so a fast move leaves no gaps.
// CanStamp keeps the footprints on snow (TerrainMap). The oldest footprints go once
// more than maxFootprints exist (all emitters together).
//
// The footprint prefab's model holds two patch variants as children ("..._A" and
// "..._B", each origin at its patch centre): one is picked per step and zeroed onto
// the step point, the other hidden. A prefab without such children is used whole.
public class SnowTrail : MonoBehaviour
{
    [Tooltip("Where the step is pressed. Falls back to this transform (the pivot is at the feet).")]
    [SerializeField] Transform feet;

    [Tooltip("A jump farther than this (teleport, respawn) restarts the trail instead of filling it.")]
    [SerializeField] float maxGap = 3f;

    [Header("3D footprints")]
    [Tooltip("Footprint decal prefab (from Models/Effects/SnowFootprint).")]
    [SerializeField] GameObject footprintPrefab;

    [Tooltip("Distance moved that lays a step when no OnFootstep event came in that time.")]
    [SerializeField] float stepLength = 0.32f;

    [Tooltip("Sideways offset of each foot from the path centre (world units).")]
    [SerializeField] float footSpread = 0.07f;

    [Tooltip("Random scale range of a footprint.")]
    [SerializeField] Vector2 scaleRange = new(0.9f, 1.1f);

    [Tooltip("Random yaw jitter of a footprint (degrees, +-).")]
    [SerializeField] float yawJitter = 8f;

    [Tooltip("Height of the decal above the ground (avoids z-fighting with the ground tiles).")]
    [SerializeField] float groundHeight = 0.005f;

    [Tooltip("Most footprints in the world at once (all emitters); the oldest go first.")]
    [Min(1)] [SerializeField] int maxFootprints = 300;

    static readonly Queue<GameObject> alive = new();

    Vector2 last;          // ground point of the last laid step
    Vector2 prev;          // last frame's ground point (walking direction)
    Vector2 heading = Vector2.down;
    bool started;
    bool leftFoot;

    Vector2 FeetPos => feet != null ? feet.GroundPos() : transform.GroundPos();

    void OnEnable() => started = false;

    // Animation Event (run / walk contact frames), forwarded by AnimEventRelay.
    public void OnFootstep()
    {
        if (!isActiveAndEnabled) return;
        Vector2 pos = FeetPos;
        if (!started) Begin(pos);
        else if ((pos - last).sqrMagnitude < stepLength * stepLength * 0.16f) return;   // treading in place
        Step(pos);
    }

    void Begin(Vector2 pos)
    {
        started = true;
        last = prev = pos;
    }

    void LateUpdate()
    {
        Vector2 pos = FeetPos;
        if (!started) { Begin(pos); return; }

        Vector2 moved = pos - prev;
        if (moved.sqrMagnitude > 1e-6f) heading = moved.normalized;
        prev = pos;

        Vector2 delta = pos - last;
        float distance = delta.magnitude;
        if (distance > maxGap) { last = pos; return; }
        if (stepLength <= 0f || distance < stepLength) return;

        // fill the path in steps (no event came in over a whole stride)
        Vector2 dir = delta / distance;
        int count = Mathf.FloorToInt(distance / stepLength);
        for (int i = 1; i <= count; i++)
            Step(last + dir * (stepLength * i), advanceLast: false);
        last += dir * (stepLength * count);
    }

    void Step(Vector2 at, bool advanceLast = true)
    {
        if (advanceLast) last = at;
        leftFoot = !leftFoot;
        if (footprintPrefab == null || !CanStamp(at)) return;

        Vector2 side = new Vector2(heading.y, -heading.x) * (leftFoot ? -footSpread : footSpread);
        Vector2 p = at + side;
        float angle = Ground.Angle(heading) + Random.Range(-yawJitter, yawJitter);
        GameObject fp = Instantiate(footprintPrefab, p.ToWorld(groundHeight), Ground.GroundAngleToRotation(angle));
        fp.transform.localScale *= Random.Range(scaleRange.x, scaleRange.y);
        PickVariant(fp.transform, leftFoot);

        alive.Enqueue(fp);
        while (alive.Count > maxFootprints)
        {
            GameObject oldest = alive.Dequeue();
            if (oldest != null) Destroy(oldest);
        }
    }

    // Show one of the "_A" / "_B" patch children, zeroed onto the step point.
    static void PickVariant(Transform root, bool left)
    {
        var options = new List<Transform>();
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == root) continue;
            if ((t.name.EndsWith("_A") || t.name.EndsWith("_B") || t.name.EndsWith("_C") || t.name.EndsWith("_D"))
                && t.GetComponent<Renderer>() != null)
                options.Add(t);
        }
        if (options.Count < 2) return;

        int pick = Random.Range(0, options.Count);
        for (int i = 0; i < options.Count; i++)
        {
            bool on = i == pick;
            options[i].gameObject.SetActive(on);
            if (on) options[i].localPosition = Vector3.zero;
        }
    }

    // Whether the ground at `worldPos` (ground coords) takes a footprint: only snow
    // (TerrainMap); everywhere when the scene has no TerrainMap.
    protected virtual bool CanStamp(Vector2 worldPos) =>
        TerrainMap.Instance == null || TerrainMap.Instance.LeavesTrail(worldPos);
}
