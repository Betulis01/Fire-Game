using UnityEngine;

// 3D: a 3/4 perspective follow rig. The camera looks down at `pitch` degrees (yaw 0 =
// looking along +Z, so W / up moves the player away from the camera) at a point a
// little above the target, from a distance set by the zoom: CameraZoom keeps the zoom
// as the old orthographic "size" (half the visible height in world units), and the
// distance is chosen so the camera's view at the look-at point spans that same
// height -- the default size 3 shows about the same area as the old 2D camera.
// The look-at point eases after the target (smoothTime); CameraShake's offset rides
// on top in the camera's own screen plane.
public class CameraFollow : MonoBehaviour
{
    public Transform target;        // the player

    [Tooltip("Seconds for the camera to catch up to the target. 0 = snap (no smoothing).")]
    public float smoothTime = 0.15f;

    [Header("3D rig")]
    [Tooltip("Downward tilt of the camera in degrees (90 = straight down).")]
    [Range(10f, 89f)] public float pitch = 50f;
    [Tooltip("Compass direction the camera looks along (0 = +Z).")]
    public float yaw = 0f;
    [Tooltip("Vertical field of view in degrees (perspective).")]
    [Range(10f, 90f)] public float fieldOfView = 35f;
    [Tooltip("Where on the target the camera looks, from its feet (world units).")]
    public Vector3 lookOffset = new Vector3(0f, 0.5f, 0f);
    [Tooltip("Zoom size used when there's no CameraZoom (half visible height, like the old ortho size).")]
    public float defaultSize = 3f;
    [Tooltip("Switch the camera to perspective and apply fieldOfView on Awake.")]
    public bool forcePerspective = true;
    [Tooltip("Keep the look-at point inside WorldBounds (as far as the view footprint allows).")]
    public bool clampToBounds = false;

    Vector3 focus;      // smoothed look-at point
    Vector3 velocity;   // SmoothDamp state
    bool hasFocus;
    CameraShake shake;
    CameraZoom zoom;
    Camera cam;

    // The current distance from the look-at point to the camera.
    public float Distance { get; private set; }

    void Awake()
    {
        shake = GetComponent<CameraShake>();
        zoom = GetComponent<CameraZoom>();
        cam = GetComponent<Camera>();
        if (cam != null && forcePerspective)
        {
            cam.orthographic = false;
            cam.fieldOfView = fieldOfView;
            if (cam.nearClipPlane > 0.3f) cam.nearClipPlane = 0.3f;
            if (cam.farClipPlane < 200f) cam.farClipPlane = 200f;
        }
    }

    // Camera distance that makes the view at the look-at point span 2 * size vertically.
    public float SizeToDistance(float size)
    {
        float fov = cam != null && !cam.orthographic ? cam.fieldOfView : fieldOfView;
        float halfTan = Mathf.Tan(Mathf.Clamp(fov, 1f, 170f) * 0.5f * Mathf.Deg2Rad);
        return Mathf.Max(0.5f, size / Mathf.Max(0.01f, halfTan));
    }

    void LateUpdate()
    {
        if (target == null) return;

        Vector3 destination = target.position + lookOffset;
        if (!hasFocus || smoothTime <= 0f)
        {
            focus = destination;
            velocity = Vector3.zero;
            hasFocus = true;
        }
        else focus = Vector3.SmoothDamp(focus, destination, ref velocity, smoothTime);

        if (clampToBounds && WorldBounds.Instance != null && cam != null)
        {
            Vector2 clamped = WorldBounds.Instance.ClampCamera(focus.ToGround(), cam);
            focus.x = clamped.x;
            focus.z = clamped.y;
        }

        float size = zoom != null ? zoom.Size : defaultSize;
        Distance = SizeToDistance(size);

        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 position = focus - rot * Vector3.forward * Distance;

        // shake rides on top of the followed position (it isn't smoothed away), in the
        // camera's screen plane
        if (shake != null) position += rot * shake.Offset;

        transform.SetPositionAndRotation(position, rot);
    }
}
