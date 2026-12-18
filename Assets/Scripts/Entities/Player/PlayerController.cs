using UnityEngine;

// 3D: moves on the XZ ground plane. Input Move (x, y) maps to ground (x, z): W = +Z,
// away from the camera. The Rigidbody is converter-set (no gravity, Y frozen, rotation
// frozen, interpolated). Facing is the aim's (PlayerAnimator drives ModelRig.SetFacing);
// only without a PlayerAnimator does this face the move direction itself.
[RequireComponent(typeof(Hands), typeof(PlayerTemperature))]
[RequireComponent(typeof(Rigidbody))]
public class PlayerController : MonoBehaviour
{
    Collider bodyCollider;
    ModelRig rig;
    bool driveFacing;
    PlayerTemperature body;
    Rigidbody rb;
    Knockback knockback;
    AttackLunge lunge;
    WeaponUse weaponUse;
    PlayerBuffs buffs;
    Hands hands;
    GroundSensor ground;

    public float speed = 4f;

    [Tooltip("Speed fraction while the hands carry something (logs, stone).")]
    [Range(0f, 1f)] public float carrySpeedMultiplier = 0.75f;

    [Header("Temperature affects speed")]
    public float coldTemp = -10f;            // felt <= this -> slowest
    public float warmTemp = 0f;              // felt >= this -> full speed
    [Range(0f, 1f)] public float speedFloor = 0.4f;   // slowest fraction of base speed
    public float smoothTime = 0.5f;          // how quickly speed eases to the target

    [Tooltip("Seconds for movement to ease to a stop after input is released. Redirecting " +
             "while still holding input stays instant — only releasing eases out.")]
    public float stopSmoothTime = 0.15f;

    float speedMultiplier = 1f;
    float smoothVel;
    Vector2 moveVelocity;
    Vector2 moveSmoothVel;

    void Start()
    {
        body = GetComponent<PlayerTemperature>();
        rb = GetComponent<Rigidbody>();
        bodyCollider = FindBodyCollider(gameObject);
        rig = GetComponent<ModelRig>();
        driveFacing = rig != null && GetComponent<PlayerAnimator>() == null;

        // We own the player's single MovePosition, so fold knockback in here rather
        // than letting it move the body separately (two MovePosition calls conflict).
        knockback = GetComponent<Knockback>();
        if (knockback != null) knockback.SelfMove = false;

        lunge = GetComponent<AttackLunge>();
        if (lunge != null) lunge.SelfMove = false;

        weaponUse = GetComponent<WeaponUse>();
        buffs = GetComponent<PlayerBuffs>();
        hands = GetComponent<Hands>();
        ground = GroundSensor.On(gameObject);
    }

    void Update()
    {
        // cold drags speed toward the floor; warmth eases it back to full
        float t = Mathf.InverseLerp(coldTemp, warmTemp, body.Temp);   // 0 cold .. 1 warm
        float target = Mathf.Lerp(speedFloor, 1f, t);
        speedMultiplier = Mathf.SmoothDamp(speedMultiplier, target, ref smoothVel, smoothTime);
    }

    void FixedUpdate()
    {
        // lock movement input from the attack's contact frame to the end of its clip, so
        // the player can walk during windup but is planted for the strike's recovery.
        bool inputLocked = weaponUse != null && weaponUse.MovementLocked;
        Vector2 input = inputLocked ? Vector2.zero : UserInput.Instance.Move;   // WASD/arrows or gamepad stick
        float buffMultiplier = buffs != null ? buffs.SpeedMultiplier : 1f;
        float carryMultiplier = hands != null && hands.IsCarrying ? carrySpeedMultiplier : 1f;
        // the ground: snow slows, grass and stone don't (GroundSensor)
        float groundMultiplier = ground.SpeedMultiplier;
        Vector2 targetMoveVelocity = input.normalized * speed * speedMultiplier * buffMultiplier * carryMultiplier * groundMultiplier;

        // ice: the velocity eases toward the input over its slip time instead of snapping
        float slip = ground.SlipTime;
        if (input.sqrMagnitude > 0.0001f)
        {
            if (slip > 0f)
                moveVelocity = Vector2.SmoothDamp(moveVelocity, targetMoveVelocity, ref moveSmoothVel, slip);
            else
            {
                // actively steering: instant response, no lag while held
                moveVelocity = targetMoveVelocity;
                moveSmoothVel = Vector2.zero;
            }
        }
        else
        {
            // released: ease the last velocity down to zero instead of cutting dead
            moveVelocity = Vector2.SmoothDamp(moveVelocity, Vector2.zero, ref moveSmoothVel, Mathf.Max(stopSmoothTime, slip));
        }
        Vector2 velocity = moveVelocity;

        // add any active knockback/lunge (each decays itself); composes with input in one move
        if (knockback != null) velocity += knockback.Velocity;
        if (lunge != null) velocity += lunge.Velocity;

        // move through the physics engine so colliders stop us against trees, etc.
        Vector2 newPos = rb.GroundPosition() + velocity * Time.fixedDeltaTime;
        if (WorldBounds.Instance != null)
            newPos = WorldBounds.Instance.ClampPoint(newPos, GroundExtents(bodyCollider));
        rb.MoveGroundPosition(newPos);

        if (driveFacing && moveVelocity.sqrMagnitude > 0.01f) rig.SetFacing(moveVelocity);
    }

    // The body's collider: the "ColliderArea" child by convention, else the solid
    // (non-trigger) collider on this object, else any collider on it.
    internal static Collider FindBodyCollider(GameObject go)
    {
        Transform area = go.transform.Find("ColliderArea");
        if (area != null && area.TryGetComponent(out Collider body)) return body;

        Collider fallback = null;
        foreach (Collider c in go.GetComponents<Collider>())
        {
            if (!c.isTrigger) return c;
            if (fallback == null) fallback = c;
        }
        return fallback;
    }

    // A body's half size on the ground plane (x, z), for WorldBounds insets.
    internal static Vector2 GroundExtents(Collider c)
    {
        if (c == null || !c.enabled) return Vector2.zero;
        Vector3 e = c.bounds.extents;
        return new Vector2(e.x, e.z);
    }
}
