using UnityEngine;

// Owns what happens to the entity itself when its Health is depleted: optionally
// fires a death-animation trigger, switches off collision and AI/movement so the
// corpse can't be hit or act, then destroys the object after destroyDelay -- or,
// with keepBody, leaves the corpse in the world for good (e.g. a skeleton lying
// on its last die frame).
// Loot is handled separately by DropOnDeath (both react to Health.Died).
[RequireComponent(typeof(Health))]
public class EntityDeath : MonoBehaviour
{
    [Tooltip("Seconds to wait after death before the object is destroyed, so a death " +
             "animation/sound can play. 0 = destroy immediately (e.g. trees).")]
    public float destroyDelay = 0f;

    [Tooltip("Never destroy: the inert corpse stays in the world. destroyDelay is ignored.")]
    public bool keepBody = false;

    [Tooltip("Optional Animator trigger fired on death (e.g. \"Die\"). Leave empty to skip.")]
    public string deathTrigger = "";

    [Tooltip("Behaviours switched off on death (AI, movement, attacking). The corpse goes limp.")]
    public Behaviour[] disableOnDeath;

    void Awake() => GetComponent<Health>().Died += Die;

    void Die()
    {
        // Stop the corpse interacting: no more collisions, no AI/movement.
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
        foreach (Behaviour b in disableOnDeath) if (b != null) b.enabled = false;

        if (!string.IsNullOrEmpty(deathTrigger)) PlayDeath();

        if (!keepBody) Destroy(gameObject, destroyDelay);   // a delay of 0 destroys at end of this frame
    }

    // 3D: the model's death clip is an animator state ("die" / "death", see ModelRig);
    // deathTrigger names it (any case). Falls back to an Animator trigger parameter of
    // that name, as in 2D.
    void PlayDeath()
    {
        ModelRig rig = GetComponent<ModelRig>();
        if (rig != null)
        {
            if (rig.Play(deathTrigger) || rig.Play(deathTrigger.ToLowerInvariant()) || rig.Play("die") || rig.Play("death"))
                return;
        }

        Animator anim = rig != null && rig.animator != null ? rig.animator : GetComponentInChildren<Animator>();
        if (anim == null) return;
        foreach (AnimatorControllerParameter p in anim.parameters)
        {
            if (p.type == AnimatorControllerParameterType.Trigger && p.name == deathTrigger)
            {
                anim.SetTrigger(deathTrigger);
                return;
            }
        }
    }
}
