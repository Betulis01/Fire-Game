using UnityEngine;

// Plays the prop's "collide" clip (bushes, hemp, logs) when an entity's physical body
// starts overlapping this object's trigger collider; a body already inside doesn't
// restart it. The clip is a nudge that springs back to rest, so it simply plays out;
// a prop with an "idle" state goes back to it after. A controller with a "Colliding"
// bool parameter gets that too (true while at least one qualifying entity is inside).
// Unlike HitAnimation (a combat hit), this reacts to a plain physical overlap, so it
// lives on its own trigger collider (3D: OnTriggerEnter / Exit; the entity's
// Rigidbody makes the trigger fire).
public class CollideAnimation : MonoBehaviour
{
    static readonly int CollidingId = Animator.StringToHash("Colliding");

    [Tooltip("Animator to drive. Leave empty: the prop's ModelRig / model Animator.")]
    [SerializeField] Animator animator;
    [SerializeField] LayerMask entityLayers;

    [Tooltip("State played on contact.")]
    [SerializeField] string collideState = "collide";

    public LayerMask EntityLayers => entityLayers;   // who counts (CollideAudio uses the same)

    int overlapCount;
    bool hasBool;
    readonly AnimatorOneShot oneShot = new();

    void Awake()
    {
        Animator a = RenderUtil.AnimatorOf(RenderUtil.OwnRig(this));
        if (a == null)
        {
            Transform m = RenderUtil.OwnModel(this);
            if (m != null) a = m.GetComponentInChildren<Animator>(true);
        }
        if (a == null && animator == null)
        {
            PropArt art = GetComponentInParent<PropArt>();
            if (art != null) a = art.Animator;
        }
        if (a != null) animator = a;
        hasBool = RenderUtil.HasParameter(animator, "Colliding", AnimatorControllerParameterType.Bool);
    }

    // A prop whose only clip is the nudge rests on that clip's last (rest) frame.
    void Start()
    {
        if (animator == null || hasBool) return;
        if (RenderUtil.FirstState(animator, "idle", "sway") == null && RenderUtil.HasState(animator, collideState)
            && animator.GetCurrentAnimatorStateInfo(0).shortNameHash == Animator.StringToHash(collideState))
            animator.Play(collideState, 0, 1f);
    }

    void OnTriggerEnter(Collider other)
    {
        if (((1 << other.gameObject.layer) & entityLayers.value) == 0) return;
        overlapCount++;
        if (animator == null || !animator.isActiveAndEnabled) return;
        if (hasBool) { animator.SetBool(CollidingId, true); return; }
        if (overlapCount == 1) oneShot.Play(animator, collideState, 0.03f);
    }

    void OnTriggerExit(Collider other)
    {
        if (((1 << other.gameObject.layer) & entityLayers.value) == 0) return;
        overlapCount = Mathf.Max(0, overlapCount - 1);
        if (overlapCount == 0 && hasBool && animator != null) animator.SetBool(CollidingId, false);
    }

    void Update()
    {
        if (!hasBool) oneShot.Tick(animator, 0.1f);
    }
}
