using System.Collections.Generic;
using UnityEngine;

// A fired arrow: travels straight along its aim and delivers its hit the moment it
// touches a Hurtbox, via the same HitResolution rules a melee strike uses (skip the
// owner, respect ToolDamageFilter). Unlike a melee strike this isn't a one-shot poll — it
// keeps moving and checking every frame until it lands or runs out of range. Speed
// eases down to 0 over the final third of that range rather than cutting off at
// full speed, so it reads as losing momentum rather than vanishing mid-flight.
//
// 3D: seen from above it flies dead straight; its speed and range are measured over the
// ground. Up and down it looks after itself: if someone stands on its line it's pitched at
// them, up or down a cliff; past them, or with nobody there, it keeps flightHeight above
// the ground, over rises and down slopes. Ground too steep to clear stops it, so a hill
// or a cliff is cover. Its Rigidbody is kinematic (moved through the transform) and its
// trigger collider meets the hurtboxes' triggers.
[RequireComponent(typeof(Rigidbody))]
public class Projectile : MonoBehaviour
{
    // Speed starts easing toward 0 once this fraction of maxRange has been covered.
    const float DecelStartFraction = 2f / 3f;

    // Once eased speed decays below this, treat it as stopped and despawn. Without a
    // floor the ease (speed as a function of distance-remaining) approaches maxRange
    // asymptotically and would never actually reach it.
    const float MinSpeed = 0.05f;

    const float AimArc = 6f;            // full angle around the aim in which it's pitched at someone
    const float MaxAimHeight = 50f;     // up or down: any cliff
    const float MaxClimb = 1f;          // height gained per unit flown, following the ground (45 degrees)
    const float MaxDive = 1.75f;        // height lost (60 degrees)
    const float MaxPitch = 3f;          // either way, pitched at a target (about 70 degrees)
    const float Clearance = 0.15f;      // closer to the ground than this it lifts, or hits it

    public LayerMask hurtboxLayers;

    [Tooltip("Height above the ground the arrow flies at.")]
    public float flightHeight = 0.5f;

    AttackData attack;
    GameObject owner;
    Vector2 direction;
    float baseSpeed;
    Vector2 spawnPos;
    float maxRange;
    float pitch;          // height gained per unit while flying at its target
    float targetAt;       // how far along that is; past it, it follows the ground
    bool spent;           // hit something: Destroy is deferred, so more triggers can still arrive

    static readonly List<StrikeTarget> onLine = new();

    // For the audio layer (on this projectile's prefab): fired, struck a hurtbox (the
    // victim's point), and spent its range or hit the ground (where it fell).
    public event System.Action Launched;
    public event System.Action<Vector3> HitSomething;
    public event System.Action<Vector3> Expired;

    // Fire from where it was spawned, at the shooter's feet height; it lifts to flightHeight.
    public void Launch(in AttackData attack, GameObject owner, Vector2 direction, float speed, float range)
    {
        this.attack = attack;
        this.owner = owner;
        this.direction = direction.normalized;
        baseSpeed = speed;
        spawnPos = transform.GroundPos();
        maxRange = range;

        float feet = owner != null ? owner.transform.position.y : transform.position.y;
        transform.position = spawnPos.ToWorld(feet + flightHeight);
        AimAtSomeone(feet);
        transform.rotation = Facing(pitch);
        Launched?.Invoke();
    }

    // Pitch it at whoever its line meets first, so a target up or down a slope is hit just
    // like one on the level.
    void AimAtSomeone(float feet)
    {
        var query = new TargetQuery
        {
            owner = owner,
            origin = spawnPos,
            direction = direction,
            shape = new StrikeShape(maxRange, AimArc, 1),
            kind = attack.kind,
            targetLayers = hurtboxLayers,
            scoring = TargetScoring.AimAngle,
            feet = feet,
            maxHeight = MaxAimHeight,
        };
        MeleeTargeting.Select(query, onLine);
        if (onLine.Count == 0) return;

        StrikeTarget t = onLine[0];
        targetAt = Vector2.Distance(t.point, spawnPos);
        float rise = t.hurtbox.Owner.transform.position.y - feet;
        pitch = Mathf.Clamp(rise / Mathf.Max(targetAt, 0.1f), -MaxPitch, MaxPitch);
        onLine.Clear();
    }

    void FixedUpdate()
    {
        float traveled = Vector2.Distance(transform.GroundPos(), spawnPos);
        float decelStart = maxRange * DecelStartFraction;
        float speed = traveled <= decelStart
            ? baseSpeed
            : Mathf.Lerp(baseSpeed, 0f, Mathf.InverseLerp(decelStart, maxRange, traveled));

        if (traveled >= maxRange || speed <= MinSpeed)
        {
            Fall();
            return;
        }

        float step = speed * Time.fixedDeltaTime;
        Vector3 from = transform.position;
        Vector3 to = from + (direction * step).ToWorldDir();
        bool ground = Ground.TrySample(to, out RaycastHit hit);

        if (traveled < targetAt) to.y += pitch * step;
        else if (ground) to.y += Mathf.Clamp(hit.point.y + flightHeight - from.y, -MaxDive * step, MaxClimb * step);

        if (ground && to.y < hit.point.y + Clearance)
        {
            // skims over what it can climb; anything steeper it runs into
            if (hit.point.y + Clearance - from.y > MaxClimb * step + 0.001f)
            {
                Fall();
                return;
            }
            to.y = hit.point.y + Clearance;
        }

        transform.SetPositionAndRotation(to, Facing((to.y - from.y) / step));
    }

    // Spent, or into the ground.
    void Fall()
    {
        Expired?.Invoke(transform.position.OnGround());
        Destroy(gameObject);
    }

    // The model's +Z (arrow tip) along the flight.
    Quaternion Facing(float climb) =>
        Quaternion.LookRotation(new Vector3(direction.x, climb, direction.y), Vector3.up);

    void OnTriggerEnter(Collider col)
    {
        if (spent || ((1 << col.gameObject.layer) & hurtboxLayers) == 0) return;
        if (!HitResolution.TryHit(col, owner, attack, transform.position, out HitInfo hit)) return;

        spent = true;
        HitResolution.NotifyAttacker(owner, attack, hit.point);
        HitSomething?.Invoke(hit.point);
        Destroy(gameObject);
    }
}
