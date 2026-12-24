using UnityEngine;

// Fits a 3D swing arc (Models/Effects/SwingArc_*) to the strike cone. The arc model is
// authored around the character: its root at the character origin on the ground, the
// ribbon sweeping in front (model +Z) at `arcRadius`. So the effect sits at the
// wielder's feet (the cone's apex), turned to face the aim and laid along the slope, and is
// scaled uniformly so its radius matches the swing's reach (the cone's rim). It
// follows the wielder (the anchor) while it plays.
//
// `mirrorSweep` (left-hand swings) mirrors the arc across the aim (local X scale
// negated), so the sweep runs the other way, following the hand wielding the weapon.
// Shared by every melee weapon's effect (axe, sword, fists); per-art differences are
// just these fields.
public class SwingEffectOrienter : MonoBehaviour, ISwingEffectAnchor
{
    [Tooltip("Flip the sweep for off-hand (left) swings.")]
    public bool mirrorForOffHand = true;

    [Header("3D")]
    [Tooltip("Radius of the arc model at scale 1, in world units (SwingArc_Axe 1.25 m, Sword 1.15, Fist 0.95, " +
             "Bow 1.4 -- times the model's import scale). 0 = never scale to the reach.")]
    public float arcRadius = 0f;

    [Tooltip("Height of the effect root above the ground (the arc's own height is in the model).")]
    public float height = 0f;

    [Tooltip("Clamp of the reach scale (min, max).")]
    public Vector2 scaleClamp = new(0.4f, 3f);

    Transform anchor;
    Vector3 apex;     // spawn point when there's no anchor to follow
    Vector2 dir = Vector2.up;
    Vector3 baseScale;
    bool oriented;

    void Awake() => baseScale = transform.localScale;

    public void Orient(Vector2 aimDir, bool mirrorSweep, Transform anchor, float reach)
    {
        if (!oriented) baseScale = transform.localScale;
        oriented = true;
        this.anchor = anchor;
        apex = transform.position;
        dir = aimDir.sqrMagnitude > 1e-6f ? aimDir.normalized : Vector2.up;

        bool mirror = mirrorSweep && mirrorForOffHand;

        float k = arcRadius > 0f && reach > 0f ? Mathf.Clamp(reach / arcRadius, scaleClamp.x, scaleClamp.y) : 1f;
        Vector3 s = baseScale * k;
        s.x = mirror ? -Mathf.Abs(s.x) : Mathf.Abs(s.x);
        transform.localScale = s;

        Follow();
    }

    // Track the wielder after it has moved this frame, so the swing stays on the
    // character instead of hanging where it was spawned.
    void LateUpdate()
    {
        if (oriented) Follow();
    }

    void Follow()
    {
        Vector3 from = anchor != null ? anchor.position : apex;
        Quaternion facing = Ground.FacingRotation(dir);   // arc models sweep along +Z (forward)
        if (Ground.TrySample(from, out RaycastHit hit))
            transform.SetPositionAndRotation(hit.point + hit.normal * height, Ground.Tilt(hit.normal) * facing);
        else transform.SetPositionAndRotation(from, facing);
    }
}
