using UnityEngine;

// Where sounds are heard from. 3D version of the original "heard from the camera's view"
// model: the camera is a pitched perspective camera following the player, so the view's
// centre is where the camera's forward ray meets the ground (the player, normally) and
// the hearing radius still scales with how much of the world is visible:
//   radius = max(minRadius, radiusPerHalfWidth x half the visible width) x rangeScale
//   gain   = falloff(ground distance from the view's centre / radius)
// so zooming out hears more of the world and something just off-screen is faint but
// there. Gain stays ours (it also drives culling and the virtual loops); the direction
// is real 3D: every World AudioSource is spatialBlend 1 at its world position, and the
// one AudioListener (AudioSystem) sits above the view's centre, turned like the camera,
// so left/right follows the screen. Refreshed once a frame by AudioSystem. With no
// camera, everything plays at full gain, centred. All points here are ground coords
// (worldX, worldZ), see Core/Ground.cs.
public static class AudioSpace
{
    // Height that ground-point sounds (Sfx.Play(e, Vector2)) are placed at.
    public const float SourceHeight = 0.5f;

    static Camera cam;

    public static Vector2 Centre { get; private set; }
    public static float HalfWidth { get; private set; }   // 0 = no camera

    // Where the listener belongs this frame (AudioSystem moves it there).
    public static Vector3 ListenerPosition { get; private set; }
    public static Quaternion ListenerRotation { get; private set; } = Quaternion.identity;

    // the camera's screen-right on the ground, for Pan
    static Vector2 right = Vector2.right;

    public static void Refresh() => Refresh(1f);

    public static void Refresh(float listenerHeightPerHalfWidth)
    {
        if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
        if (cam == null) { HalfWidth = 0f; return; }

        Transform t = cam.transform;
        Vector3 camPos = t.position;
        Vector3 fwd = t.forward;

        // the view's centre: the forward ray on the ground plane (y = 0)
        float dist;
        Vector3 focus;
        if (fwd.y < -0.01f)
        {
            dist = camPos.y / -fwd.y;
            focus = camPos + fwd * dist;
        }
        else
        {
            dist = 10f;
            focus = camPos.Flat();
        }
        Centre = focus.ToGround();

        if (cam.orthographic) HalfWidth = cam.orthographicSize * cam.aspect;
        else HalfWidth = Mathf.Max(0.5f, Mathf.Abs(dist) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect);

        Vector3 flatFwd = fwd.Flat();
        if (flatFwd.sqrMagnitude < 1e-6f) flatFwd = t.up.Flat();   // looking straight down
        if (flatFwd.sqrMagnitude < 1e-6f) flatFwd = Vector3.forward;
        flatFwd.Normalize();
        ListenerRotation = Quaternion.LookRotation(flatFwd, Vector3.up);
        Vector3 r = Vector3.Cross(Vector3.up, flatFwd);
        right = new Vector2(r.x, r.z).normalized;

        // raised above the centre so a sound at the screen's edge pans part-way, not hard
        ListenerPosition = Centre.ToWorld(Mathf.Max(1f, HalfWidth * listenerHeightPerHalfWidth));
    }

    public static float Radius(AudioConfig config, float rangeScale) =>
        Mathf.Max(config.minRadius, config.radiusPerHalfWidth * HalfWidth) * rangeScale;

    // Distance from the view's centre in hearing radii (0 = centre, 1 = the edge of hearing).
    public static float RadiiAway(AudioConfig config, Vector2 point, float rangeScale) =>
        HalfWidth <= 0f ? 0f : Vector2.Distance(point, Centre) / Radius(config, rangeScale);

    // World-position overload (uses x, z).
    public static float RadiiAway(AudioConfig config, Vector3 world, float rangeScale) =>
        RadiiAway(config, world.ToGround(), rangeScale);

    public static float Gain(AudioConfig config, float radiiAway) =>
        radiiAway >= 1f ? 0f : Mathf.Clamp01(config.falloff.Evaluate(radiiAway));

    // Screen-left/right offset as a stereo pan (only used where a voice isn't spatialised).
    public static float Pan(AudioConfig config, Vector2 point) =>
        HalfWidth <= 0f ? 0f : Mathf.Clamp(Vector2.Dot(point - Centre, right) / HalfWidth, -1f, 1f) * config.panWidth;
}
