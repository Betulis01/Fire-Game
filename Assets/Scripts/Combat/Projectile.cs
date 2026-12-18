using UnityEngine;

// 3D: flies on the ground plane at flightHeight; its Rigidbody is kinematic (moved
// through the transform) and its trigger collider meets the hurtboxes' triggers.
// Positions in events are ground coords (world X, Z).
//
// A fired arrow: travels in a straight line and delivers its hit the moment it
// touches a Hurtbox, via the same HitResolution rules a melee strike uses (skip the
// owner, respect ToolDamageFilter). Unlike a melee strike this isn't a one-shot poll — it
// keeps moving and checking every frame until it lands or runs out of range. Speed
// eases down to 0 over the final third of that range rather than cutting off at
// full speed, so it reads as losing momentum rather than vanishing mid-flight.
[RequireComponent(typeof(Rigidbody))]
public class Projectile : MonoBehaviour
{
    // Speed starts easing toward 0 once this fraction of maxRange has been covered.
    const float DecelStartFraction = 2f / 3f;

    // Once eased speed decays below this, treat it as stopped and despawn. Without a
    // floor the ease (speed as a function of distance-remaining) approaches maxRange
    // asymptotically and would never actually reach it.
    const float MinSpeed = 0.05f;

    public LayerMask hurtboxLayers;

    [Tooltip("3D: height above the ground the arrow flies at (purely visual; hits are " +
             "decided on the ground plane by the hurtboxes' trigger volumes).")]
    public float flightHeight = 0.5f;

    AttackData attack;
    GameObject owner;
    Vector2 direction;
    float baseSpeed;
    Vector2 spawnPos;
    float maxRange;
    bool spent;   // hit something: Destroy is deferred, so more triggers can still arrive

    // For the audio layer (on this projectile's prefab): fired, struck a hurtbox (the
    // victim's point), and spent its range without hitting anything (where it fell).
    public event System.Action Launched;
    public event System.Action<Vector2> HitSomething;
    public event System.Action<Vector2> Expired;

    public void Launch(in AttackData attack, GameObject owner, Vector2 direction, float speed, float range)
    {
        this.attack = attack;
        this.owner = owner;
        this.direction = direction.normalized;
        baseSpeed = speed;
        spawnPos = transform.GroundPos();
        maxRange = range;

        // fly at a fixed visual height, the model's +Z (arrow tip) along the aim
        transform.SetPositionAndRotation(spawnPos.ToWorld(flightHeight), Ground.FacingRotation(this.direction));
        Launched?.Invoke();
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
            Expired?.Invoke(transform.GroundPos());
            Destroy(gameObject);
            return;
        }

        transform.position += (direction * speed * Time.fixedDeltaTime).ToWorldDir();
    }

    void OnTriggerEnter(Collider col)
    {
        if (spent || ((1 << col.gameObject.layer) & hurtboxLayers) == 0) return;
        if (!HitResolution.TryHit(col, owner, attack, transform.GroundPos(), out HitInfo hit)) return;

        spent = true;
        HitResolution.NotifyAttacker(owner, attack, hit.point);
        HitSomething?.Invoke(hit.point);
        Destroy(gameObject);
    }
}
