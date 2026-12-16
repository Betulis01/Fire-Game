using UnityEngine;

// The player-side half of occluder fading: a trigger collider around the player's
// body, on the OcclusionProbe layer (which collides only with Occluder). OccluderFade
// watches for it and checks whether the camera's view of the body passes through
// its prop, so a prop only fades when it actually hides the player.
// 3D triggers need a Rigidbody on one side: the player's own (kinematic or dynamic)
// Rigidbody counts when this collider is its child.
[RequireComponent(typeof(Collider))]
public class OcclusionProbe : MonoBehaviour
{
    Collider body;

    void Awake() => body = GetComponent<Collider>();

    // The point the camera has to see (the body's centre).
    public Vector3 Point => body != null && body.enabled ? body.bounds.center : transform.position + Vector3.up * 0.45f;

    // Top of the body (a second sight line, so a head poking out still counts as hidden).
    public Vector3 Top => body != null && body.enabled
        ? new Vector3(body.bounds.center.x, body.bounds.max.y, body.bounds.center.z)
        : transform.position + Vector3.up * 0.85f;

    // Legacy 2D sorting (unused in 3D; kept for old callers).
    public int SortingLayerID => 0;
    public int SortingOrder => 0;
}
