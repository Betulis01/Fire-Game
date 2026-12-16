using UnityEngine;

// The single owner of the camera's zoom "size". Smoothly eases it toward the base size
// (the player's chosen zoom level, CameraZoomControl), minus a "zoomed in" amount
// while a charged attack is fully charged (see WeaponUse, which calls SetZoomed).
// 3D: the size keeps its old meaning (an orthographic half-height in world units);
// CameraFollow turns it into the perspective camera's distance. An orthographic camera
// still gets it as orthographicSize. Runs before CameraFollow (DefaultExecutionOrder)
// so its LateUpdate sees the already-updated size this same frame.
[DefaultExecutionOrder(-100)]
public class CameraZoom : MonoBehaviour
{
    public static CameraZoom Instance { get; private set; }

    [Tooltip("How much smaller the orthographic size gets when zoomed in, at the " +
             "camera's authored size (scaled with the current zoom level).")]
    public float zoomAmount = 1f;
    [Tooltip("Seconds to ease toward the target size.")]
    public float smoothTime = 0.2f;

    Camera cam;
    float authoredSize;
    float baseSize;
    float size;
    float velocity;
    bool zoomedIn;

    // The current (eased) zoom size: half the visible height in world units.
    public float Size => size;

    // The resting size the camera eases to, before the charge zoom. Starts at the
    // camera's authored orthographic size.
    public float BaseSize
    {
        get => baseSize;
        set => baseSize = Mathf.Max(0.1f, value);
    }

    void Awake()
    {
        Instance = this;
        cam = GetComponent<Camera>();
        // the camera's authored orthographic size stays the default zoom (a perspective
        // camera still serializes it)
        if (cam != null) authoredSize = baseSize = size = cam.orthographicSize > 0f ? cam.orthographicSize : 3f;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void SetZoomed(bool zoomed) => zoomedIn = zoomed;

    void LateUpdate()
    {
        if (cam == null) return;

        // the charge zoom keeps the same feel at every zoom level
        float charge = zoomedIn && authoredSize > 0f ? zoomAmount * baseSize / authoredSize : 0f;
        float target = baseSize - charge;
        size = Mathf.SmoothDamp(size, target, ref velocity, smoothTime);
        if (cam.orthographic) cam.orthographicSize = size;
    }
}
