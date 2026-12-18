using UnityEngine;

// The player-side half of occluder fading. Every frame it casts the camera's line of
// sight to the player's body (its centre and the top of its head) against the props'
// shapes on the Occluder layer (OccluderFade), and tells each prop it passes through to
// fade. The Collider here only gives the body's size; it touches nothing.
// The Occluder layer is set to collide with no layer at all, so the shapes never affect
// movement, triggers or combat.
[DefaultExecutionOrder(500)]   // after movement and the camera follow have settled
[RequireComponent(typeof(Collider))]
public class OcclusionProbe : MonoBehaviour
{
    [Tooltip("Thickness of the sight line (metres): a thin sphere, so a thin branch right over the player still counts.")]
    [SerializeField] float sightRadius = 0.1f;

    Collider body;
    Camera cam;
    int occluderMask;
    readonly RaycastHit[] hits = new RaycastHit[16];

    // The point the camera has to see (the body's centre).
    public Vector3 Point => body != null && body.enabled ? body.bounds.center : transform.position + Vector3.up * 0.45f;

    // Top of the body (a second sight line, so a head poking out still counts as hidden).
    public Vector3 Top => body != null && body.enabled
        ? new Vector3(body.bounds.center.x, body.bounds.max.y, body.bounds.center.z)
        : transform.position + Vector3.up * 0.85f;

    void Awake()
    {
        body = GetComponent<Collider>();
        if (body != null) body.isTrigger = true;
        int layer = LayerMask.NameToLayer(OccluderFade.LayerName);
        occluderMask = layer >= 0 ? 1 << layer : 0;
        if (layer >= 0)
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(layer, i, true);   // shapes touch nothing
    }

    void LateUpdate()
    {
        if (occluderMask == 0) return;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;
        Cast(eye, Point);
        Cast(eye, Top);
    }

    // Fade every prop whose shape lies between the camera and the point.
    void Cast(Vector3 eye, Vector3 point)
    {
        Vector3 d = point - eye;
        float dist = d.magnitude - sightRadius;   // stop short of the body itself
        if (dist <= 0f) return;
        int n = Physics.SphereCastNonAlloc(eye, sightRadius, d.normalized, hits, dist, occluderMask,
                                           QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) OccluderFade.Of(hits[i].collider)?.Hide();
    }
}
