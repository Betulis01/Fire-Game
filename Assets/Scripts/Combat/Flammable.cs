using UnityEngine;

// Capability: this entity can be set on fire by a torch. Sits beside Health in the
// composition model (opt-in, like ToolDamageFilter). A landed ToolKind.Torch hit
// ignites it; while burning it takes tickDamage every tickInterval seconds for
// burnDuration seconds, with a fire VFX parented on top of the body. Re-igniting
// while already burning refreshes the duration (no stacking, one VFX, tick cadence
// kept). Burn damage goes straight to Health.TakeDamage, so ToolDamageFilter and
// ShieldBlock don't apply to it.
[RequireComponent(typeof(Health))]
public class Flammable : MonoBehaviour, IHitReactor
{
    [Tooltip("Seconds the fire lasts after the last ignition.")]
    public float burnDuration = 10f;

    [Tooltip("Seconds between burn damage ticks (first tick lands one interval after ignition).")]
    public float tickInterval = 3f;

    [Tooltip("Damage dealt per tick.")]
    public float tickDamage = 10f;

    [Tooltip("Looping fire VFX shown on the target while burning. Parented to this entity.")]
    public GameObject fireEffectPrefab;

    [Tooltip("Where the VFX sits relative to the entity: x = sideways (world X), y = height " +
             "above the ground (3D). Leave at 0 to use the center of the Hurtbox collider instead.")]
    public Vector2 effectOffset;

    Health health;
    Hurtbox hurtbox;
    GameObject fire;
    Fuel fireFuel;        // drives the spawned VFX's ember/medium/roaring stages
    float remaining;     // burn time left; > 0 means burning
    float tickTimer;     // time until the next tick

    public bool IsBurning => remaining > 0f;

    // For the audio layer: catching fire (`fresh` false when a burn is only refreshed),
    // each burn tick, and going out (timed out, died, or disabled while burning).
    public event System.Action<bool> Ignited;
    public event System.Action Ticked;
    public event System.Action Extinguished;

    void Awake()
    {
        health = GetComponent<Health>();
        hurtbox = GetComponentInChildren<Hurtbox>();
    }

    void OnEnable() => health.Died += Extinguish;
    void OnDisable()
    {
        health.Died -= Extinguish;
        Extinguish();
    }

    public void OnHit(in HitInfo hit)
    {
        if (hit.kind == ToolKind.Torch) Ignite();
    }

    public void Ignite()
    {
        if (health.IsDead) return;

        bool fresh = !IsBurning;
        if (fresh)
        {
            tickTimer = tickInterval;
            SpawnFire();
        }
        else if (fireFuel != null)
        {
            fireFuel.Reset(1f, 1f / burnDuration);
        }
        remaining = burnDuration;
        Ignited?.Invoke(fresh);
    }

    void Extinguish()
    {
        bool wasBurning = IsBurning;
        remaining = 0f;
        if (fire != null) Destroy(fire);
        fire = null;
        fireFuel = null;
        if (wasBurning) Extinguished?.Invoke();
    }

    void Update()
    {
        if (!IsBurning) return;

        float dt = Time.deltaTime;
        remaining -= dt;
        tickTimer -= dt;

        if (tickInterval > 0f && tickTimer <= 0f)
        {
            tickTimer += tickInterval;
            Ticked?.Invoke();
            health.TakeDamage(tickDamage, DamageType.Fire, Center);
            if (health.IsDead) return;
        }

        if (remaining <= 0f) Extinguish();
    }

    // Ground point of the burn (for the damage's contact point).
    Vector2 Center => WorldCenter.ToGround();

    // 3D position of the fire VFX: the offset (x sideways, y as height) from the feet,
    // else the middle of the hurt collider's volume.
    Vector3 WorldCenter => effectOffset != Vector2.zero || hurtbox == null || hurtbox.HurtCollider == null
        ? new Vector3(transform.position.x + effectOffset.x, transform.position.y + effectOffset.y, transform.position.z)
        : hurtbox.HurtCollider.bounds.center;

    void SpawnFire()
    {
        if (fireEffectPrefab == null) return;
        fire = Instantiate(fireEffectPrefab, WorldCenter, Quaternion.identity, transform);
        FlameBody.Attach(fire);   // the living flame, in place of the looping mesh
        fireFuel = fire.GetComponent<Fuel>();
        if (fireFuel != null) fireFuel.Reset(1f, 1f / burnDuration);
    }
}
