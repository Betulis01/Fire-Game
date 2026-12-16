using UnityEngine;

/// <summary>
/// The 3D visual of an entity. Lives on the entity ROOT (next to the gameplay components).
/// The imported FBX model is a child (usually named "Model"); its Animator is on that child, so
/// animation events are forwarded back to the root by <see cref="AnimEventRelay"/>.
/// All render code asks ModelRig for the animator, the facing, grip bones and renderers.
/// </summary>
[DisallowMultipleComponent]
public class ModelRig : MonoBehaviour
{
    [Tooltip("Child holding the imported model (rotated to face the move/aim direction).")]
    public Transform model;
    public Animator animator;
    [Tooltip("Non-deforming hand bones from the Blender rig (grip.R / grip.L). Held items are parented here.")]
    public Transform gripR;
    public Transform gripL;
    [Tooltip("Optional: point lights / flames anchor (bone 'light_anchor').")]
    public Transform lightAnchor;
    [Tooltip("Degrees per second the model turns toward the facing direction (0 = snap).")]
    public float turnSpeed = 900f;
    [Tooltip("Yaw added on top of the facing direction. The imported models look along -Z, so 180 makes them face where they move.")]
    public float yawOffset = 180f;

    public Renderer[] Renderers { get; private set; }
    public Vector2 Facing { get; private set; } = Vector2.down; // ground dir; 2D "south" = toward camera = -Z

    Quaternion _target = Quaternion.identity;

    void Awake()
    {
        if (model == null && transform.childCount > 0) model = transform.Find("Model") ?? transform.GetChild(0);
        if (animator == null && model != null) animator = model.GetComponentInChildren<Animator>(true);
        if (model != null)
        {
            if (gripR == null) gripR = FindDeep(model, "grip.R");
            if (gripL == null) gripL = FindDeep(model, "grip.L");
            if (lightAnchor == null) lightAnchor = FindDeep(model, "light_anchor");
        }
        Renderers = GetComponentsInChildren<Renderer>(true);
        if (model != null) _target = model.rotation;
        if (animator != null && animator.GetComponent<AnimEventRelay>() == null) animator.gameObject.AddComponent<AnimEventRelay>();
    }

    /// <summary>Face a ground direction (x = world X, y = world Z). Replaces SpriteRenderer.flipX / NE-SE clip choice.</summary>
    public void SetFacing(Vector2 dir, bool instant = false)
    {
        if (dir.sqrMagnitude < 1e-6f) return;
        Facing = dir.normalized;
        _target = Ground.FacingRotation(Facing) * Quaternion.Euler(0f, yawOffset, 0f);
        if ((instant || turnSpeed <= 0f) && model != null) model.rotation = _target;
    }

    void LateUpdate()
    {
        if (model == null || turnSpeed <= 0f) return;
        model.rotation = Quaternion.RotateTowards(model.rotation, _target, turnSpeed * Time.deltaTime);
    }

    /// <summary>Play an animator state by name if it exists (3D clip names: idle, run, attack_hack_r, ...).</summary>
    public bool Play(string state, float crossFade = 0.08f, int layer = 0)
    {
        if (animator == null || !animator.isActiveAndEnabled) return false;
        int h = Animator.StringToHash(state);
        if (!animator.HasState(layer, h)) return false;
        if (crossFade > 0f) animator.CrossFadeInFixedTime(h, crossFade, layer, 0f);
        else animator.Play(h, layer, 0f);
        return true;
    }

    public bool HasState(string state, int layer = 0) =>
        animator != null && animator.HasState(layer, Animator.StringToHash(state));

    public static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var r = FindDeep(root.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }
}
