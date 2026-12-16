using UnityEngine;

// Victim-side reactor: plays the prop's one-shot "hit" clip (trees, ores, stones,
// logs, the target dummy) whenever this entity takes a hit, then returns to the
// state it was in (a tree's "sway" loop). Hurtbox discovers it through IHitReactor,
// so it needs no wiring into the hit pipeline. A controller with a "Hit" trigger
// parameter gets the trigger instead (its own transitions decide).
public class HitAnimation : MonoBehaviour, IHitReactor
{
    static readonly int HitTrigger = Animator.StringToHash("Hit");

    [Tooltip("Animator to drive. Leave empty: the entity's ModelRig / model Animator.")]
    [SerializeField] Animator animator;

    [Tooltip("State played on a hit.")]
    [SerializeField] string hitState = "hit";

    [Tooltip("Cross-fade (seconds) into the hit and back.")]
    [SerializeField] float fade = 0.05f;

    AnimatorOneShot oneShot;

    void Awake()
    {
        Animator a = RenderUtil.AnimatorOf(RenderUtil.OwnRig(this));
        if (a == null)
        {
            Transform m = RenderUtil.OwnModel(this);
            if (m != null) a = m.GetComponentInChildren<Animator>(true);
        }
        if (a != null) animator = a;
        oneShot = new AnimatorOneShot();
    }

    // A prop with no loop to rest in (ores, stones, the dummy) rests on the hit clip's
    // last frame instead of playing it once on spawn.
    void Start()
    {
        if (animator == null || RenderUtil.FirstState(animator, "idle", "sway") != null) return;
        if (RenderUtil.HasState(animator, hitState)
            && animator.GetCurrentAnimatorStateInfo(0).shortNameHash == Animator.StringToHash(hitState))
            animator.Play(hitState, 0, 1f);
    }

    public void OnHit(in HitInfo hit)
    {
        if (animator == null || !animator.isActiveAndEnabled) return;
        if (RenderUtil.HasParameter(animator, "Hit", AnimatorControllerParameterType.Trigger))
        {
            animator.SetTrigger(HitTrigger);
            return;
        }
        oneShot.Play(animator, hitState, fade);
    }

    void Update() => oneShot.Tick(animator, fade);
}

// Plays a non-looping state once and cross-fades back to whatever looped before it
// (or the controller's default state). Drive Tick every frame.
public class AnimatorOneShot
{
    int returnHash;     // the looping state to go back to (0 = stay on the last frame)
    int playingHash;
    bool active;

    public bool Playing => active;

    public bool Play(Animator a, string state, float fade, float startTime = 0f)
    {
        if (!RenderUtil.HasState(a, state)) return false;
        int h = Animator.StringToHash(state);
        AnimatorStateInfo cur = a.GetCurrentAnimatorStateInfo(0);
        if (cur.shortNameHash != h) returnHash = cur.loop ? cur.shortNameHash : 0;
        playingHash = h;
        active = true;
        if (fade > 0f) a.CrossFadeInFixedTime(h, fade, 0, startTime);
        else a.Play(h, 0, startTime);
        return true;
    }

    public void Tick(Animator a, float fade)
    {
        if (!active || a == null || !a.isActiveAndEnabled) return;
        if (a.IsInTransition(0)) return;
        AnimatorStateInfo st = a.GetCurrentAnimatorStateInfo(0);
        if (st.shortNameHash != playingHash) { active = false; return; }   // something else took over
        if (st.loop || st.normalizedTime < 1f) return;
        active = false;
        if (returnHash != 0 && returnHash != playingHash && a.HasState(0, returnHash))
            a.CrossFadeInFixedTime(returnHash, Mathf.Max(fade, 0.1f), 0);
    }

    // Stop and go back right away.
    public void Return(Animator a, float fade)
    {
        if (!active || a == null) return;
        active = false;
        if (returnHash != 0 && returnHash != playingHash && a.HasState(0, returnHash))
            a.CrossFadeInFixedTime(returnHash, Mathf.Max(fade, 0.05f), 0);
    }
}
