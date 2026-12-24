using UnityEngine;

// Moves a walking body over the 3D ground: the one place that writes its Rigidbody's
// position. Movers stay flat (ground coords, world X / Z) and only say what they want
// this physics step -- Walk for its own legs, Push for a shove or a lunge; both add up --
// and this carries it out after them:
//   - its feet follow the ground up and down; walking keeps its pace along a slope
//   - ground steeper than maxSlope, or a ledge higher than stepHeight, blocks the way up:
//     it slides along the foot of it instead. Too steep a slope can't be stood on either;
//     the body slides down.
//   - off an edge it falls (no fall damage), and lands
//   - it never leaves WorldBounds
// Trees, stations and other bodies still stop it through the physics engine, as before;
// the ground doesn't collide, it's measured (Ground.TrySample). A rock wall that isn't
// part of the terrain belongs on the Collision layer, like a tree.
//
// Movers fetch it with On(gameObject), which adds one if missing, so no prefab needs it
// set up; put it on a prefab to tune it. A corpse keeps it, and so still falls and lands.
[DefaultExecutionOrder(100)]   // after every mover's FixedUpdate
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class GroundBody : MonoBehaviour
{
    [Tooltip("Steepest ground it can climb or stand on, in degrees.")]
    [SerializeField, Range(10f, 80f)] float maxSlope = 45f;
    [Tooltip("Highest ledge it steps up onto, and down from without falling.")]
    [SerializeField, Min(0f)] float stepHeight = 0.15f;
    [Tooltip("Speed it slides down ground that's too steep to stand on.")]
    [SerializeField, Min(0f)] float slideSpeed = 3f;

    const float TeleportDistance = 1f;   // moved further than this by something else: just stand there

    // Its feet are on the ground (not falling).
    public bool Grounded { get; private set; } = true;

    // The slope under its feet, straight up when flat or falling.
    public Vector3 Normal { get; private set; } = Vector3.up;

    Rigidbody rb;
    Collider bodyCollider;
    Vector3 spot;        // where this last put the feet
    float fallSpeed;
    Vector2 walk, push;  // asked for this physics step
    float maxRise;       // height gained per unit walked at maxSlope
    float minUp;         // a normal's Y at maxSlope

    public static GroundBody On(GameObject go) =>
        go.TryGetComponent(out GroundBody body) ? body : go.AddComponent<GroundBody>();

    // Its own walking, as a ground velocity: a slope shortens it so the pace along the slope holds.
    public void Walk(Vector2 velocity) => walk += velocity;

    // A shove or a lunge, as a ground velocity.
    public void Push(Vector2 velocity) => push += velocity;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        bodyCollider = PlayerController.FindBodyCollider(gameObject);
        maxRise = Mathf.Tan(maxSlope * Mathf.Deg2Rad);
        minUp = Mathf.Cos(maxSlope * Mathf.Deg2Rad);

        // height is decided here, not by physics
        rb.useGravity = false;
        if (!rb.isKinematic) rb.constraints = RigidbodyConstraints.FreezeRotation;

        // spawned or placed: onto the ground there, wherever that is
        PlaceAt(transform.position.OnGround());
        transform.position = spot;
    }

    void PlaceAt(Vector3 at)
    {
        spot = at;
        fallSpeed = 0f;
        Grounded = true;
        rb.position = at;
    }

    void FixedUpdate()
    {
        Vector2 legs = walk, shove = push;
        walk = push = Vector2.zero;
        float dt = Time.fixedDeltaTime;

        // a bump against another body may push sideways, never up or down
        if (!rb.isKinematic)
        {
            Vector3 v = rb.linearVelocity;
            if (v.y != 0f) rb.linearVelocity = new Vector3(v.x, 0f, v.z);
        }

        // what the physics engine did since the last step (pushed out of a tree, another body)
        Vector3 now = rb.position;
        Vector2 pushedOut = now.ToGround() - spot.ToGround();
        if (pushedOut.sqrMagnitude > TeleportDistance * TeleportDistance)
        {
            PlaceAt(now.OnGround());
            pushedOut = Vector2.zero;
        }

        bool hasGround = Ground.TrySample(spot, out RaycastHit ground);
        Normal = Grounded && hasGround ? ground.normal : Vector3.up;
        bool tooSteep = Normal.y < minUp;
        if (Grounded && !tooSteep && legs == Vector2.zero && shove == Vector2.zero && (now - spot).sqrMagnitude < 1e-8f) return;

        Vector2 step = pushedOut + (legs * SlopePace(legs) + shove) * dt;
        if (tooSteep)
        {
            Vector2 down = Normal.ToGround().normalized;
            float up = Vector2.Dot(step, down);
            if (up < 0f) step -= down * up;   // no walking up it
            step += down * (slideSpeed * dt);
        }
        if (WorldBounds.Instance != null)
            step = WorldBounds.Instance.ClampPoint(spot.ToGround() + step, PlayerController.GroundExtents(bodyCollider)) - spot.ToGround();

        step = Allowed(step, hasGround, ref ground);
        spot = new Vector3(spot.x + step.x, spot.y, spot.z + step.y);
        if (hasGround) Settle(ground.point.y, step.magnitude, dt);
        rb.MovePosition(spot);
    }

    // How much of a walking step along `direction` is spent forward rather than up or down.
    float SlopePace(Vector2 direction)
    {
        if (direction == Vector2.zero || Normal.y <= 0f) return 1f;
        float rise = -Vector2.Dot(Normal.ToGround(), direction.normalized) / Normal.y;
        return 1f / Mathf.Sqrt(1f + rise * rise);
    }

    // The step, or as much of it as the ground allows: all of it, else along the foot of
    // the slope in the way, else along one axis, else none. `ground` becomes the ground
    // where it ends.
    Vector2 Allowed(Vector2 step, bool hasGround, ref RaycastHit ground)
    {
        if (!hasGround) return step;   // no ground in the scene: flat, as it lies
        if (Fits(step, out RaycastHit hit)) { ground = hit; return step; }

        if (hit.collider != null && hit.normal.y < minUp)
        {
            Vector2 down = hit.normal.ToGround().normalized;
            Vector2 along = step - down * Vector2.Dot(step, down);
            if (Fits(along, out hit)) { ground = hit; return along; }
        }
        var x = new Vector2(step.x, 0f);
        if (Fits(x, out hit)) { ground = hit; return x; }
        var z = new Vector2(0f, step.y);
        if (Fits(z, out hit)) { ground = hit; return z; }
        return Vector2.zero;
    }

    // Whether the feet can go there: always down, up only as steep and as high as they climb.
    // Where there's no ground at all they can't.
    bool Fits(Vector2 step, out RaycastHit hit)
    {
        if (!Ground.TrySample(new Vector3(spot.x + step.x, spot.y, spot.z + step.y), out hit)) return false;
        float rise = hit.point.y - spot.y;
        if (rise <= 0.001f) return true;
        return hit.normal.y >= minUp && rise <= stepHeight + step.magnitude * maxRise;
    }

    // Feet onto a floor at this height, or falling toward it.
    void Settle(float floor, float walked, float dt)
    {
        if (Grounded && spot.y - floor <= stepHeight + walked * maxRise)
        {
            spot.y = floor;
            return;
        }
        Grounded = false;
        fallSpeed -= Physics.gravity.y * dt;
        spot.y -= fallSpeed * dt;
        if (spot.y > floor) return;
        spot.y = floor;
        fallSpeed = 0f;
        Grounded = true;
    }
}
