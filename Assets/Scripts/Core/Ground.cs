using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 3D conversion core. The game world is the XZ plane (Y up). Gameplay code keeps working in
/// "ground coordinates" (Vector2 g = (worldX, worldZ)), exactly like the old 2D world (x, y).
/// Use these helpers at every boundary between gameplay maths and Transforms / physics.
///
/// The ground itself is whatever solid collider sits on the "Ground" layer (the Terrain, later
/// bridges or cave floors). TrySample / HeightAt / OnGround read its real height; the queries
/// below are centred on it.
/// </summary>
public static class Ground
{
    /// <summary>How far above the ground a "circle" overlap reaches (half as far below it).</summary>
    public const float QueryHeight = 4f;

    /// <summary>How far above a point TrySample starts looking down: enough for feet that have sunk
    /// into a slope a little, too little to find the floor above.</summary>
    public const float ProbeUp = 1f;

    /// <summary>Furthest up or down something counts as "beside" something else (see Near).</summary>
    public const float ReachHeight = 1.2f;

    const float SkyHeight = 500f;      // above any ground: where a "top surface" ray starts
    const float ProbeLength = 1000f;

    static int _mask;

    /// <summary>The "Ground" layer: every solid collider something can stand on.</summary>
    public static int Mask => _mask != 0 ? _mask : _mask = LayerMask.GetMask("Ground");

    // ----- the ground's height --------------------------------------------------------------------
    /// <summary>The ground under a world position: point, normal and collider. Looks down from just
    /// above `near`, so it finds the floor something stands on and not a roof or bridge over it.
    /// A position that is under the ground (spawned at y 0 inside a hill) gets the top surface.</summary>
    public static bool TrySample(Vector3 near, out RaycastHit hit) =>
        Probe(near + Vector3.up * ProbeUp, out hit) || TrySample(near.ToGround(), out hit);

    /// <summary>The top ground surface at a ground point.</summary>
    public static bool TrySample(Vector2 g, out RaycastHit hit) => Probe(new Vector3(g.x, SkyHeight, g.y), out hit);

    static bool Probe(Vector3 from, out RaycastHit hit) =>
        Physics.Raycast(from, Vector3.down, out hit, ProbeLength, Mask, QueryTriggerInteraction.Ignore);

    /// <summary>Height of the ground under a world position (its own height where there is none).</summary>
    public static float HeightAt(Vector3 near) => TrySample(near, out RaycastHit hit) ? hit.point.y : near.y;

    /// <summary>Height of the top ground surface at a ground point (0 where there is none).</summary>
    public static float HeightAt(Vector2 g) => TrySample(g, out RaycastHit hit) ? hit.point.y : 0f;

    /// <summary>Ground coords -> the world position on the ground there, `lift` above it.</summary>
    public static Vector3 OnGround(this Vector2 g, float lift = 0f) => g.ToWorld(HeightAt(g) + lift);

    /// <summary>A world position moved down (or up) onto the ground under it, `lift` above it.</summary>
    public static Vector3 OnGround(this Vector3 near, float lift = 0f) => new Vector3(near.x, HeightAt(near) + lift, near.z);

    /// <summary>The tilt that lays something upright onto ground with this normal.</summary>
    public static Quaternion Tilt(Vector3 normal) => Quaternion.FromToRotation(Vector3.up, normal);

    /// <summary>Where something let go of at `from` can come to lie toward `to`: the ground at `to`,
    /// or, when that's more than `maxUp` above `from` (a cliff in the way) or off the map, the
    /// nearest ground before it.</summary>
    public static Vector3 Reach(Vector3 from, Vector3 to, float maxUp = ProbeUp)
    {
        const int steps = 8;
        for (int i = 0; i <= steps; i++)
        {
            Vector3 p = Vector3.Lerp(to, from, (float)i / steps);
            p.y = from.y;
            if (TrySample(p, out RaycastHit hit) && hit.point.y <= from.y + maxUp) return hit.point;
        }
        return from;
    }

    /// <summary>Whether two positions are within `radius` of each other over the ground, and at about
    /// the same height (not one on a cliff above the other).</summary>
    public static bool Near(Vector3 a, Vector3 b, float radius, float height = ReachHeight) =>
        Mathf.Abs(a.y - b.y) <= height && (a.ToGround() - b.ToGround()).sqrMagnitude <= radius * radius;

    // ----- conversions --------------------------------------------------------------------------
    /// <summary>World position -> ground coords (x, z).</summary>
    public static Vector2 ToGround(this Vector3 w) => new Vector2(w.x, w.z);
    /// <summary>Ground coords -> world position at world height y (default 0). To put something on
    /// the ground use OnGround: the ground isn't at 0 everywhere.</summary>
    public static Vector3 ToWorld(this Vector2 g, float y = 0f) => new Vector3(g.x, y, g.y);
    /// <summary>Ground direction -> world direction (y = 0).</summary>
    public static Vector3 ToWorldDir(this Vector2 d) => new Vector3(d.x, 0f, d.y);
    /// <summary>Transform position in ground coords.</summary>
    public static Vector2 GroundPos(this Transform t) => new Vector2(t.position.x, t.position.z);
    /// <summary>Set transform position from ground coords, keeping its current Y.</summary>
    public static void SetGroundPos(this Transform t, Vector2 g) => t.position = new Vector3(g.x, t.position.y, g.y);
    /// <summary>Component position in ground coords.</summary>
    public static Vector2 GroundPos(this Component c) => c.transform.GroundPos();
    /// <summary>Flatten a world vector onto the ground plane (y = 0).</summary>
    public static Vector3 Flat(this Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>Yaw rotation (around +Y) that makes a model's forward (+Z) face a ground direction.</summary>
    public static Quaternion FacingRotation(Vector2 dir)
    {
        if (dir.sqrMagnitude < 1e-8f) return Quaternion.identity;
        return Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y), Vector3.up);
    }

    /// <summary>Signed angle in degrees of a ground direction, same convention as the old 2D Atan2(y, x).</summary>
    public static float Angle(Vector2 dir) => Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

    /// <summary>Rotation that lays a "2D-style" object (was rotated around Z by angleDeg in 2D) flat in 3D:
    /// rotation around world +Y so that local +X points along the ground direction of angleDeg.</summary>
    public static Quaternion GroundAngleToRotation(float angleDeg) => Quaternion.Euler(0f, -angleDeg, 0f);

    // ----- physics queries (replacements for Physics2D) -------------------------------------------
    static readonly Collider[] _buf = new Collider[128];

    // The upright capsule an overlap at `center` checks, around the ground's height there.
    static void Column(Vector2 center, out Vector3 a, out Vector3 b)
    {
        float y = HeightAt(center);
        a = new Vector3(center.x, y - QueryHeight * 0.5f, center.y);
        b = new Vector3(center.x, y + QueryHeight, center.y);
    }

    /// <summary>Physics2D.OverlapCircleAll replacement: vertical capsule through the ground circle.</summary>
    public static Collider[] OverlapCircleAll(Vector2 center, float radius, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction triggers = QueryTriggerInteraction.Collide)
    {
        Column(center, out Vector3 a, out Vector3 b);
        return Physics.OverlapCapsule(a, b, radius, layerMask, triggers);
    }

    /// <summary>Non-alloc variant. Returns count; results in the shared list.</summary>
    public static int OverlapCircle(Vector2 center, float radius, List<Collider> results, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction triggers = QueryTriggerInteraction.Collide)
    {
        results.Clear();
        Column(center, out Vector3 a, out Vector3 b);
        int n = Physics.OverlapCapsuleNonAlloc(a, b, radius, _buf, layerMask, triggers);
        for (int i = 0; i < n; i++) results.Add(_buf[i]);
        return n;
    }

    /// <summary>Same around a world position: everything within `radius` of it over the ground, from
    /// `below` under it to `above` over it.</summary>
    public static int OverlapColumn(Vector3 center, float radius, float below, float above, List<Collider> results,
        int layerMask = Physics.DefaultRaycastLayers, QueryTriggerInteraction triggers = QueryTriggerInteraction.Collide)
    {
        results.Clear();
        int n = Physics.OverlapCapsuleNonAlloc(center + Vector3.down * below, center + Vector3.up * above, radius, _buf, layerMask, triggers);
        for (int i = 0; i < n; i++) results.Add(_buf[i]);
        return n;
    }

    /// <summary>Physics2D.OverlapCircle (first hit) replacement.</summary>
    public static Collider OverlapCircleFirst(Vector2 center, float radius, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction triggers = QueryTriggerInteraction.Collide)
    {
        var all = OverlapCircleAll(center, radius, layerMask, triggers);
        return all.Length > 0 ? all[0] : null;
    }

    /// <summary>Physics2D.OverlapPoint replacement.</summary>
    public static Collider[] OverlapPointAll(Vector2 p, int layerMask = Physics.DefaultRaycastLayers) => OverlapCircleAll(p, 0.01f, layerMask);

    /// <summary>Physics2D.Raycast replacement: a level ray 0.5 above the ground at `origin`.</summary>
    public static bool Raycast(Vector2 origin, Vector2 dir, out RaycastHit hit, float distance, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction triggers = QueryTriggerInteraction.Ignore)
    {
        return Physics.Raycast(origin.OnGround(0.5f), new Vector3(dir.x, 0f, dir.y).normalized, out hit, distance, layerMask, triggers);
    }

    /// <summary>Closest point on a collider in ground coords (Collider2D.ClosestPoint replacement).</summary>
    public static Vector2 ClosestGroundPoint(this Collider c, Vector2 p)
    {
        var w = new Vector3(p.x, c.bounds.center.y, p.y);
        return c.ClosestPoint(w).ToGround();
    }

    // ----- mouse / screen -----------------------------------------------------------------------
    /// <summary>The world point on the ground under a screen point. Past the ground's edge (or with no
    /// ground in the scene) it falls back to the flat plane at `planeY`.</summary>
    public static Vector3 ScreenToGroundPoint(Camera cam, Vector2 screen, float planeY = 0f)
    {
        if (cam == null) return Vector3.zero;
        Ray r = cam.ScreenPointToRay(screen);
        if (Physics.Raycast(r, out RaycastHit hit, ProbeLength, Mask, QueryTriggerInteraction.Ignore)) return hit.point;
        var plane = new Plane(Vector3.up, new Vector3(0, planeY, 0));
        return plane.Raycast(r, out float t) ? r.GetPoint(t) : new Vector3(r.origin.x, planeY, r.origin.z);
    }

    /// <summary>Same, in ground coords (Camera.ScreenToWorldPoint replacement).</summary>
    public static Vector2 ScreenToGround(Camera cam, Vector2 screen, float planeY = 0f) =>
        ScreenToGroundPoint(cam, screen, planeY).ToGround();
}
