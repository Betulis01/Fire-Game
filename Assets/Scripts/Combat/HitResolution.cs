using UnityEngine;

// 3D: contact points are world positions; hit directions stay flat (world X, world Z),
// so a shove runs along the ground whatever the height difference.
// Shared hit delivery, used by every hit detector (MeleeWeapon's targeted strike,
// Projectile's per-frame trigger). Keeping it in one place means melee and ranged
// attacks can't drift apart on what a hit is: skip the attacker, require a Hurtbox
// with Health, resolve this victim's damage (DamageCalculator), aim the hit
// attacker -> victim.
public static class HitResolution
{
    // Projectile path: does this touched collider count as a hit? Delivers it if so.
    public static bool TryHit(Collider col, GameObject owner, in AttackData attack,
                               Vector3 center, out HitInfo hit)
    {
        hit = default;

        // only the registered hurt collider counts, not the entity's body / interact areas
        if (!Hurtbox.TryGet(col, out Hurtbox hb) || hb.Health == null || hb.Owner == owner || !hb.CanBeHit) return false;

        hit = Deliver(hb, owner, attack, hb.HurtCollider.ClosestPoint(center));
        return true;
    }

    // Where a swing touching `hb` at this ground point makes contact: about the wielder's chest
    // height, but no higher than the middle of a small target.
    public static Vector3 ContactPoint(Hurtbox hb, Vector2 flat, GameObject owner)
    {
        const float chest = 0.5f;
        Bounds body = hb.HurtCollider.bounds;
        float y = owner != null ? Mathf.Min(owner.transform.position.y + chest, body.center.y) : body.center.y;
        return flat.ToWorld(Mathf.Max(y, body.min.y));
    }

    // Hand a landed hit to the victim's reactors, at `point` (where contact happened).
    // A secondary target (cleave collateral) takes secondaryDamage of the damage and
    // crits at secondaryCritFactor of the attacker's chance.
    public static HitInfo Deliver(Hurtbox hb, GameObject owner, in AttackData attack, Vector3 point,
                                  bool primary = true, float secondaryDamage = 1f, float secondaryCritFactor = 1f)
    {
        Vector2 attackerPos = owner != null ? owner.transform.GroundPos() : point.ToGround();
        Vector2 toTarget = hb.Owner.transform.GroundPos() - attackerPos;
        Vector2 dir = toTarget.sqrMagnitude > 1e-6f ? toTarget.normalized : Vector2.zero;

        float damage = DamageCalculator.Resolve(attack, hb, primary, secondaryDamage, secondaryCritFactor, out bool crit);
        HitInfo hit = new HitInfo(owner, hb.Owner, attack, point, dir, damage, crit, primary);
        hb.TakeHit(hit);
        return hit;
    }

    // Notify the attacker's reactors (e.g. AttackRecoil) once per connecting hit, at
    // the point contact actually happened.
    public static void NotifyAttacker(GameObject owner, in AttackData attack, Vector3 contactPoint)
    {
        if (owner == null) return;
        HitInfo info = new HitInfo(owner, null, attack, contactPoint, Vector2.zero);
        foreach (IAttackReactor reactor in owner.GetComponents<IAttackReactor>())
            reactor.OnDealtHit(info);
    }

    // Notify the attacker's swing reactors (e.g. HitStopOnSwing) the instant a swing
    // starts (windup), regardless of whether it goes on to connect.
    public static void NotifySwing(GameObject owner)
    {
        if (owner == null) return;
        foreach (IAttackSwingReactor reactor in owner.GetComponents<IAttackSwingReactor>())
            reactor.OnSwing();
    }
}
