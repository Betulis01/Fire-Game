using UnityEngine;
using UnityEngine.Serialization;

// Single source of truth for the playable area. 3D: everything works in ground
// coordinates (worldX, worldZ) -- the old 2D world (x, y) maps 1:1 onto them, so the
// area is still defined in the old isometric cell space (a rectangle there) and is
// the same diamond on the XZ ground plane as it was in the 2D world. Movement scripts
// clamp ground positions to it directly; CameraFollow can clamp its look-at point.
public class WorldBounds : MonoBehaviour
{
    public static WorldBounds Instance { get; private set; }

    [FormerlySerializedAs("min")]
    public Vector2 minCell = new Vector2(-13f, -13f);
    [FormerlySerializedAs("max")]
    public Vector2 maxCell = new Vector2(15f, 12f);

    [Tooltip("Must match the ground Grid's cell size, or the diamond won't line up with the painted tiles.")]
    public Vector2 cellSize = new Vector2(1f, 0.5f);

    void Awake() => Instance = this;

    public Vector2 ClampPoint(Vector2 point) => ClampInCellSpace(point, 0f);

    // Same as ClampPoint, but insets the diamond by halfExtents (a body's half
    // size on ground x / ground z, e.g. its collider's bounds.extents x/z) so the body
    // itself stays inside bounds instead of just its center.
    public Vector2 ClampPoint(Vector2 point, Vector2 halfExtents) =>
        ClampInCellSpace(point, CellInset(halfExtents));

    // Clamps a camera's ground look-at point so its view footprint on the ground stays
    // inside the diamond (as far as possible). Orthographic: the old half-extents.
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
        return ClampInCellSpace(center, CellInset(half));
    }

    static Vector2 ViewportToGround(Camera cam, float vx, float vy)
    {
        Ray r = cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
        var plane = new Plane(Vector3.up, Vector3.zero);
        if (plane.Raycast(r, out float t)) return r.GetPoint(t).ToGround();
        return (r.origin + r.direction.Flat().normalized * 50f).ToGround();
    }

    // Exact cell-space inset that keeps an axis-aligned world-space box of the given
    // half-extents from crossing any of the diamond's 4 edges. Works out to the same
    // value on both cell axes given the isometric basis below.
    float CellInset(Vector2 halfExtents) =>
        halfExtents.x / cellSize.x + halfExtents.y / cellSize.y;

    // Converts to continuous (unrounded) cell space, clamps per-axis same as the old
    // rectangle version, converts back. Unrounded is deliberate: Grid.WorldToCell
    // snaps to the nearest integer cell, which would make a smoothly-moving player
    // or camera stair-step at the boundary instead of sliding along the diamond's edge.
    Vector2 ClampInCellSpace(Vector2 world, float cellInset)
    {
        Vector2 cell = WorldToCell(world);

        float minX = minCell.x + cellInset, maxX = maxCell.x - cellInset;
        float minY = minCell.y + cellInset, maxY = maxCell.y - cellInset;

        float x = minX <= maxX ? Mathf.Clamp(cell.x, minX, maxX) : (minCell.x + maxCell.x) * 0.5f;
        float y = minY <= maxY ? Mathf.Clamp(cell.y, minY, maxY) : (minCell.y + maxCell.y) * 0.5f;

        return CellToWorld(new Vector2(x, y));
    }

    // Same isometric basis as Unity's Grid.CellToWorld/WorldToCell for CellLayout.Isometric.
    Vector2 WorldToCell(Vector2 world) => new Vector2(
        world.x / cellSize.x + world.y / cellSize.y,
        world.y / cellSize.y - world.x / cellSize.x);

    Vector2 CellToWorld(Vector2 cell) => new Vector2(
        (cell.x - cell.y) * cellSize.x * 0.5f,
        (cell.x + cell.y) * cellSize.y * 0.5f);

    void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Vector2 a = CellToWorld(new Vector2(minCell.x, minCell.y));
        Vector2 b = CellToWorld(new Vector2(maxCell.x, minCell.y));
        Vector2 c = CellToWorld(new Vector2(maxCell.x, maxCell.y));
        Vector2 d = CellToWorld(new Vector2(minCell.x, maxCell.y));
        Gizmos.DrawLine(a.ToWorld(), b.ToWorld());
        Gizmos.DrawLine(b.ToWorld(), c.ToWorld());
        Gizmos.DrawLine(c.ToWorld(), d.ToWorld());
        Gizmos.DrawLine(d.ToWorld(), a.ToWorld());
    }
}
