using System.Collections;
using UnityEngine;

// Generic one-shot effect cleanup: waits out the Animator's current clip, then destroys
// the GameObject. Lives on spawned VFX prefabs (hit sparks, swing arcs, blood bursts)
// that otherwise have no lifetime of their own. Uses scaled time so it freezes
// alongside HitStop. 3D: the Animator may sit on the effect's model child; with none
// (or no controller), `fallbackLifetime` is used.
public class DestroyAfterAnimation : MonoBehaviour
{
    [Tooltip("Seconds to live when there's no Animator clip to wait out.")]
    [SerializeField] float fallbackLifetime = 1f;

    Animator animator;

    void Awake()
    {
        animator = GetComponent<Animator>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        StartCoroutine(DestroyAfterClip());
    }

    IEnumerator DestroyAfterClip()
    {
        // Let the Animator enter its state first, then read the state's length --
        // unlike the raw clip asset's length, it accounts for the state's speed.
        yield return null;
        float length = fallbackLifetime;
        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
        {
            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
            if (st.length > 0f && !float.IsInfinity(st.length)) length = st.length;
        }
        yield return new WaitForSeconds(length);
        Destroy(gameObject);
    }
}
