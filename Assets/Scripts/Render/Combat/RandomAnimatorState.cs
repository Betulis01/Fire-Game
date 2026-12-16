using UnityEngine;

// Plays one of the Animator controller's clips, picked at random on spawn -- drawn
// variants of a one-shot effect, so repeated hits don't look stamped out. Every clip
// in the controller is a variant, each played through the state named after it.
// Sits beside DestroyAfterAnimation, which then waits out whichever state was
// picked. 3D: the Animator may sit on the effect's model child.
public class RandomAnimatorState : MonoBehaviour
{
    void Start()
    {
        Animator animator = GetComponent<Animator>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator == null || animator.runtimeAnimatorController == null) return;

        AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
        if (clips.Length == 0) return;

        string clipName = clips[Random.Range(0, clips.Length)].name;
        int bar = clipName.LastIndexOf('|');   // FBX takes: "Rig|Rig|play" -> "play"
        string[] candidates = { clipName, bar >= 0 ? clipName.Substring(bar + 1) : clipName };
        foreach (string c in candidates)
        {
            int state = Animator.StringToHash(c);
            if (animator.HasState(0, state)) { animator.Play(state, 0, 0f); return; }
        }
        Debug.LogWarning($"[RandomAnimatorState] No state named after a clip on {name}.", this);
    }
}
