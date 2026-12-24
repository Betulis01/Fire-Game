using System.Collections.Generic;
using UnityEngine;

// Capability: this item strikes in melee. Sits beside Tool (stats: damage, range,
// arcAngle, maxTargets, ...) on a weapon prefab, in place of RangedWeapon. Strike()
// only DETECTS and DELIVERS: MeleeTargeting picks who the aimed cone hits (primary +
// capped secondaries) and each gets a HitInfo through HitResolution. What a hit does
// (damage, knockback, ...) lives in the victim's IHitReactor components (Health
// checks ToolDamageFilter before applying damage); recoil lives in the attacker's
// IAttackReactor, notified once per connecting swing.
public class MeleeWeapon : MonoBehaviour
{
    [Tooltip("Hurtbox layers this weapon can reach (player weapons: EnemyHurtbox + " +
             "ResourceHurtbox; enemy weapons: PlayerHurtbox).")]
    public LayerMask targetLayers;

    [Tooltip("Hurtbox layers that outrank the rest when picking the primary target, " +
             "e.g. EnemyHurtbox so an enemy in the cone wins over a tree.")]
    public LayerMask priorityLayers;

    readonly List<StrikeTarget> targets = new();

    // A targeting query for this weapon's layers.
    public TargetQuery Query(GameObject owner, Vector2 origin, Vector2 direction, in StrikeShape shape,
                             ToolKind kind, TargetScoring scoring, GameObject preferred = null,
                             float preferredBias = 0f) => new TargetQuery
    {
        owner = owner,
        origin = origin,
        direction = direction,
        shape = shape,
        kind = kind,
        targetLayers = targetLayers,
        priorityLayers = priorityLayers,
        scoring = scoring,
        preferred = preferred,
        preferredBias = preferredBias,
        feet = owner.transform.position.y,
        maxHeight = Ground.ReachHeight,
    };

    // Land a swing: each target resolves its own damage from `attack`; the
    // secondaries take the shape's secondary damage and crit penalties. The
    // attacker's reactors hear about it once, at the primary's contact point.
    // Returns how many targets were hit, and how many of those it glanced off.
    public StrikeResult Strike(in AttackData attack, in TargetQuery query)
    {
        MeleeTargeting.Select(query, targets);
        if (targets.Count == 0) return default;

        int glances = 0;
        Vector3 first = default;
        for (int i = 0; i < targets.Count; i++)
        {
            Vector3 contact = HitResolution.ContactPoint(targets[i].hurtbox, targets[i].point, query.owner);
            if (i == 0) first = contact;
            HitResolution.Deliver(targets[i].hurtbox, query.owner, attack, contact,
                                  i == 0, query.shape.secondaryDamage, query.shape.secondaryCritFactor);
            if (targets[i].glancing) glances++;
        }

        HitResolution.NotifyAttacker(query.owner, attack, first);
        return new StrikeResult { hits = targets.Count, glances = glances };
    }
}

// What one melee swing connected with: `hits` targets, `glances` of them ones it
// can't damage (a fist on a tree, an axe on stone). Zero hits is a miss.
public struct StrikeResult
{
    public int hits;
    public int glances;
    public bool Missed => hits == 0;
}
