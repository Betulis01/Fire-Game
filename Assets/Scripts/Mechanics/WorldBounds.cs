using UnityEngine;

// Single source of truth for the playable area: a rectangle on the 3D ground plane, in
// ground coordinates (worldX, worldZ). Movement scripts clamp ground positions to it
// directly; CameraFollow can clamp its look-at point. Drawn as a cyan outline in the
// Scene view.
public class WorldBounds : MonoBehaviour
{
    public static WorldBounds Instance { get; private set; }

    [Tooltip("South-west corner on the ground (x = world X, y = world Z).")]
    public Vector2 minGround = new Vector2(-16.5f, -18f);
    [Tooltip("North-east corner on the ground (x = world X, y = world Z).")]
    public Vector2 maxGround = new Vector2(19.5f, 0f);

    void Awake() => Instance = this;

    public Vector2 ClampPoint(Vector2 point) => ClampPoint(point, Vector2.zero);

    // Same, but inset by halfExtents (a body's half size on ground x / ground z, e.g.
    // its collider's bounds.extents x/z) so the body itself stays inside, not just its
    // centre. An axis too narrow for the inset centres on it.
    public Vector2 ClampPoint(Vector2 point, Vector2 halfExtents) => new Vector2(
        ClampAxis(point.x, minGround.x + halfExtents.x, maxGround.x - halfExtents.x),
        ClampAxis(point.y, minGround.y + halfExtents.y, maxGround.y - halfExtents.y));

    static float ClampAxis(float value, float min, float max) =>
        min <= max ? Mathf.Clamp(value, min, max) : (min + max) * 0.5f;

    // Clamps a camera's ground look-at point so its view footprint on the ground stays
    // inside the bounds (as far as possible). Orthographic: the old half-extents.
    // Perspective: the half-extents of the viewport's footprint on the ground plane,
    // measured around the screen centre's ground point.
    public Vector2 ClampCamera(Vector2 center, Camera cam)
    {
        if (cam == null) return ClampPoint(center);
        Vector2 half;
        if (cam.orthographic)
        {
            float halfHeight = cam.orthographicSize;
            half = new Vector2(halfHeight * cam.aspect, halfHeight);
        }
        else
        {
            Vector2 mid = ViewportToGround(cam, 0.5f, 0.5f);
            Vector2 bl = ViewportToGround(cam, 0f, 0f), br = ViewportToGround(cam, 1f, 0f);
            Vector2 tl = ViewportToGround(cam, 0f, 1f), tr = ViewportToGround(cam, 1f, 1f);
            float hx = Mathf.Max(Mathf.Abs(bl.x - mid.x), Mathf.Abs(br.x - mid.x), Mathf.Abs(tl.x - mid.x), Mathf.Abs(tr.x - mid.x));
            float hz = Mathf.Max(Mathf.Abs(bl.y - mid.y), Mathf.Abs(br.y - mid.y), Mathf.Abs(tl.y - mid.y), Mathf.Abs(tr.y - mid.y));
            // the far edge can reach the horizon; cap so the clamp stays meaningful
            half = new Vector2(Mathf.Min(hx, 50f), Mathf.Min(hz, 50f));
        }
        return ClampPoint(center, half);
    }

    static Vector2 ViewportToGround(Camera cam, float vx, float vy)
    {
        Ray r = cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
        var plane = new Plane(Vector3.up, Vector3.zero);
        if (plane.Raycast(r, out float t)) return r.GetPoint(t).ToGround();
        return (r.origin + r.direction.Flat().normalized * 50f).ToGround();
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Vector2 centre = (minGround + maxGround) * 0.5f, size = maxGround - minGround;
        Gizmos.DrawWireCube(centre.ToWorld(), new Vector3(size.x, 0f, size.y));
    }
}
