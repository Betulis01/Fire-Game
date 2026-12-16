using UnityEngine;

// 3D: moves on the XZ ground plane through the Rigidbody (converter-set: no gravity,
// Y + rotation frozen). Facing comes from EnemyAnimator (ModelRig.SetFacing); only
// without an EnemyAnimator does this face the move direction itself.
[RequireComponent(typeof(Rigidbody), typeof(EnemyBrain))]
public class EnemyMover : MonoBehaviour
{
    public float speed = 3f;

    Rigidbody rb;
    EnemyBrain brain;
    Collider bodyCollider;
    ModelRig rig;
    bool driveFacing;
    Knockback knockback;
    GroundSensor ground;
    Vector2 moveVelocity;
    Vector2 moveSmoothVel;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        brain = GetComponent<EnemyBrain>();
        bodyCollider = PlayerController.FindBodyCollider(gameObject);
        rig = GetComponent<ModelRig>();
        driveFacing = rig != null && GetComponent<EnemyAnimator>() == null;

        // Same reasoning as PlayerController: we own the single MovePosition call,
        // so fold knockback in here rather than letting it move the body separately.
        knockback = GetComponent<Knockback>();
        if (knockback != null) knockback.SelfMove = false;

        ground = GroundSensor.On(gameObject);
    }

    void FixedUpdate()
    {
        // the ground slows (snow) and, on ice, makes the steering slide (GroundSensor);
        // the brain speeds a fleeing animal up
        Vector2 target = brain.MoveDirection.normalized * speed * ground.SpeedMultiplier * brain.SpeedMultiplier;
        if (ground.SlipTime > 0f)
            moveVelocity = Vector2.SmoothDamp(moveVelocity, target, ref moveSmoothVel, ground.SlipTime);
        else
        {
            moveVelocity = target;
            moveSmoothVel = Vector2.zero;
        }

        Vector2 velocity = moveVelocity;
        if (knockback != null) velocity += knockback.Velocity;

        Vector2 newPos = rb.GroundPosition() + velocity * Time.fixedDeltaTime;
        if (WorldBounds.Instance != null)
            newPos = WorldBounds.Instance.ClampPoint(newPos, PlayerController.GroundExtents(bodyCollider));
        rb.MoveGroundPosition(newPos);

        if (driveFacing && moveVelocity.sqrMagnitude > 0.01f) rig.SetFacing(moveVelocity);
    }
}
