using System;
using System.Collections;
using UnityEngine;

// Held-item swing animation, started from WeaponUse.OnAttackSwing: while its wielder
// is swinging, the item's swing visuals run, then everything goes back to rest. In 3D
// that is: every TrailRenderer under the item emits, and the item's own Animator (if
// its model has one) plays its "swing" state, returning to its default state after.
public class HeldSwingAnimation : MonoBehaviour
{
    [Tooltip("Trails that emit while the swing lasts. Empty = every TrailRenderer under this item.")]
    [SerializeField] TrailRenderer[] trails;

    [Tooltip("Animator state on the item's model played while swinging (skipped if absent).")]
    [SerializeField] string swingState = "swing";

    Animator itemAnimator;
    Coroutine playing;

    void Awake()
    {
        if (trails == null || trails.Length == 0) trails = GetComponentsInChildren<TrailRenderer>(true);
        itemAnimator = GetComponentInChildren<Animator>(true);
        SetTrails(false, clear: true);
    }

    // Run the swing visuals for as long as `keepPlaying` holds, then go back to rest.
    public void Play(Func<bool> keepPlaying)
    {
        Stop();
        if (keepPlaying == null || !isActiveAndEnabled) return;
        SetTrails(true, clear: true);
        if (RenderUtil.HasState(itemAnimator, swingState)) itemAnimator.Play(swingState, 0, 0f);
        playing = StartCoroutine(Loop(keepPlaying));
    }

    IEnumerator Loop(Func<bool> keepPlaying)
    {
        while (keepPlaying()) yield return null;
        playing = null;
        Rest();
    }

    public void Stop()
    {
        if (playing == null) return;
        StopCoroutine(playing);
        playing = null;
        Rest();
    }

    void Rest()
    {
        SetTrails(false, clear: false);
        if (itemAnimator != null && itemAnimator.isActiveAndEnabled && itemAnimator.runtimeAnimatorController != null
            && RenderUtil.HasState(itemAnimator, swingState))
            itemAnimator.Rebind();   // back to the default pose
    }

    void SetTrails(bool on, bool clear)
    {
        if (trails == null) return;
        foreach (TrailRenderer t in trails)
        {
            if (t == null) continue;
            if (clear) t.Clear();
            t.emitting = on;
        }
    }

    // Dropped, stowed or swapped mid-swing: never leave the trail running.
    void OnDisable() => Stop();
}
