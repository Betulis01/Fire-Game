using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 3D conversion core. The game world is the XZ plane (Y up). Gameplay code keeps working in
/// "ground coordinates" (Vector2 g = (worldX, worldZ)), exactly like the old 2D world (x, y).
/// Use these helpers at every boundary between gameplay maths and Transforms / physics.
/// </summary>
public static class Ground
{
    /// <summary>Height of the 3D query volume used for "circle" overlaps on the ground plane.</summary>
    public const float QueryHeight = 4f;

    // ----- conversions --------------------------------------------------------------------------
    /// <summary>World position -> ground coords (x, z).</summary>
    public static Vector2 ToGround(this Vector3 w) => new Vector2(w.x, w.z);
    /// <summary>Ground coords -> world position at height y (default 0).</summary>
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

    // ----- rigidbody ----------------------------------------------------------------------------
    public static Vector2 GroundVelocity(this Rigidbody rb) { var v = rb.linearVelocity; return new Vector2(v.x, v.z); }
    public static void SetGroundVelocity(this Rigidbody rb, Vector2 g) => rb.linearVelocity = new Vector3(g.x, 0f, g.y);
    public static void MoveGroundPosition(this Rigidbody rb, Vector2 g) => rb.MovePosition(new Vector3(g.x, rb.position.y, g.y));
    public static Vector2 GroundPosition(this Rigidbody rb) => new Vector2(rb.position.x, rb.position.z);
    public static void AddGroundForce(this Rigidbody rb, Vector2 f, ForceMode mode = ForceMode.Force) => rb.AddForce(new Vector3(f.x, 0f, f.y), mode);

    // ----- physics queries (replacements for Physics2D) -------------------------------------------
    static readonly Collider[] _buf = new Collider[128];

    /// <summary>Physics2D.OverlapCircleAll replacement: vertical capsule through the ground circle.</summary>
    public static Collider[] OverlapCircleAll(Vector2 center, float radius, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction triggers = QueryTriggerInteraction.Collide)
    {
        Vector3 a = new Vector3(center.x, -QueryHeight * 0.5f, center.y);
        Vector3 b = new Vector3(center.x, QueryHeight, center.y);
        return Physics.OverlapCapsule(a, b, radius, layerMask, triggers);
    }

    /// <summary>Non-alloc variant. Returns count; results in the shared list.</summary>
    public static int OverlapCircle(Vector2 center, float radius, List<Collider> results, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction triggers = QueryTriggerInteraction.Collide)
    {
        results.Clear();
        Vector3 a = new Vector3(center.x, -QueryHeight * 0.5f, center.y);
        Vector3 b = new Vector3(center.x, QueryHeight, center.y);
        int n = Physics.OverlapCapsuleNonAlloc(a, b, radius, _buf, layerMask, triggers);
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

    /// <summary>Physics2D.Raycast replacement along the ground plane, at height 0.5.</summary>
    public static bool Raycast(Vector2 origin, Vector2 dir, out RaycastHit hit, float distance, int layerMask = Physics.DefaultRaycastLayers,
        QueryTriggerInteraction triggers = QueryTriggerInteraction.Ignore)
    {
        return Physics.Raycast(new Vector3(origin.x, 0.5f, origin.y), new Vector3(dir.x, 0f, dir.y).normalized, out hit, distance, layerMask, triggers);
    }

    /// <summary>Closest point on a collider in ground coords (Collider2D.ClosestPoint replacement).</summary>
    public static Vector2 ClosestGroundPoint(this Collider c, Vector2 p)
    {
        var w = new Vector3(p.x, c.bounds.center.y, p.y);
        return c.ClosestPoint(w).ToGround();
    }

    // ----- mouse / screen -----------------------------------------------------------------------
    /// <summary>Camera.ScreenToWorldPoint replacement: where a screen point hits the ground plane (y = 0).</summary>
    public static Vector2 ScreenToGround(Camera cam, Vector2 screen, float planeY = 0f)
    {
        if (cam == null) return Vector2.zero;
        Ray r = cam.ScreenPointToRay(screen);
        var plane = new Plane(Vector3.up, new Vector3(0, planeY, 0));
        if (plane.Raycast(r, out float t)) return r.GetPoint(t).ToGround();
        return r.origin.ToGround();
    }
}
