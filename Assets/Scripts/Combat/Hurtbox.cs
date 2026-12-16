using System.Collections.Generic;
using UnityEngine;

// The vulnerable region of an entity. A melee strike or projectile that reaches this
// delivers a HitInfo here via TakeHit, which fans it out to the entity's IHitReactor
// components (Health, Knockback, ...). `owner` lets an attack ignore its own wielder.
// The hurt collider lives on a child (or the assigned hurtCollider), so no root
// collider is required.
public class Hurtbox : MonoBehaviour
{
    public Health health;          // defaults to the Health on this object/parents
    public GameObject owner;       // defaults to the health's GameObject
    public Collider hurtCollider;   // the trigger region (3D: a trigger CapsuleCollider); defaults to first collider on this object

    public Health Health => health;
    public GameObject Owner => owner;
    public Collider HurtCollider => hurtCollider;

    // The entity's target highlight (TargetPreview shows it); null when it has no
    // Highlight art.
    public TargetHighlight Highlight { get; private set; }

    // The entity's stats; null for non-characters (trees, ore), which hits treat as
    // resources (DamageCalculator).
    public CharacterStats Stats { get; private set; }

    // The two kinds of damageable: characters (anything with CharacterStats -- the
    // player, enemies, animals, the target dummy) and resources (trees, ore, stone,
    // logs). Skills only target characters (TargetQuery.charactersOnly).
    public bool IsCharacter => Stats != null;

    // hurt collider -> its Hurtbox, so targeting resolves an overlap without a
    // GetComponentInParent per collider (and ignores non-hurt colliders on the layer)
    static readonly Dictionary<Collider, Hurtbox> byCollider = new();

    IHitReactor[] reactors;        // cached effect handlers on the owner
    ToolDamageFilter damageFilter; // null = damageable by any tool
    WorldItem worldItem;           // set when the entity is a carriable item (a log)

    // Whether attacks can land on this entity right now. An item someone is holding
    // isn't in the world as a target -- swings, spins and arrows pass it by until
    // it's dropped (worn items are inactive, so they never get here).
    public bool CanBeHit => worldItem == null || !worldItem.IsHeld;

    void Awake()
    {
        if (health == null) health = GetComponentInParent<Health>();
        if (owner == null) owner = health != null ? health.gameObject : gameObject;
        // The hurt region lives on a dedicated child collider; an explicit
        // hurtCollider assignment always wins so a blocker on the root is never hit.
        if (hurtCollider == null) hurtCollider = FindHurtCollider();
        if (hurtCollider != null) hurtCollider.isTrigger = true;
        else Debug.LogWarning($"Hurtbox on {name} has no collider.", this);   // only the hurtbox collider; never touch blockers

        reactors = owner.GetComponents<IHitReactor>();
        damageFilter = owner.GetComponent<ToolDamageFilter>();
        Stats = owner.GetComponent<CharacterStats>();
        worldItem = owner.GetComponent<WorldItem>();
        Highlight = TargetHighlight.Attach(owner);
        if (hurtCollider != null) byCollider[hurtCollider] = this;
    }

    // Unassigned: the "HurtboxArea" child by convention, else the first collider
    // found. Only this collider registers as hittable, so picking a sibling (an
    // interact or bump zone) would leave the entity unhittable.
    Collider FindHurtCollider()
    {
        Collider first = null;
        foreach (Collider c in GetComponentsInChildren<Collider>(true))
        {
            if (c.gameObject.name == "HurtboxArea") return c;
            if (first == null) first = c;
        }
        return first;
    }

    void OnDestroy()
    {
        if (hurtCollider != null && byCollider.TryGetValue(hurtCollider, out Hurtbox hb) && hb == this)
            byCollider.Remove(hurtCollider);
    }

    public static bool TryGet(Collider col, out Hurtbox hurtbox)
    {
        hurtbox = null;
        return col != null && byCollider.TryGetValue(col, out hurtbox);
    }

    // Whether a strike of this tool kind would damage the entity (its ToolDamageFilter).
    public bool Accepts(ToolKind kind) => damageFilter == null || damageFilter.Accepts(kind);

    // Deliver a landed hit to every reactor on this entity (damage, knockback, ...).
    public void TakeHit(in HitInfo hit)
    {
        foreach (IHitReactor reactor in reactors) reactor.OnHit(hit);
    }
}
