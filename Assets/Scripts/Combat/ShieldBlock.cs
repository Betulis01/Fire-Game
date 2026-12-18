using UnityEngine;

// Blocking with a Shield: holding the Use button of the loadout hand it's drawn in
// (LMB = Main Hand, RMB = Off Hand) lifts that hand's grip bone (the shield rides on it)
// by the shield's raiseOffset -- forward and up in the body's frame -- and reduces
// incoming damage while held. IsBlocking/DamageReduction are read by Health.OnHit, the
// same way it already reads ToolDamageFilter -- a per-hit gate, not a mutation of HitInfo
// itself (HitInfo/AttackData are immutable).
[DefaultExecutionOrder(210)] // after the Animator and ModelRig have posed the model this frame
[RequireComponent(typeof(Hands))]
public class ShieldBlock : MonoBehaviour
{
    [Tooltip("Seconds to ease the shield up / down.")]
    [SerializeField] float raiseTime = 0.08f;

    Hands hands;
    Loadout loadout;
    ModelRig rig;
    PlayerAnimator playerAnimator;
    float poseWeight;   // 0..1 eased: the "block" clip already raises the shield, so the grip lift fades out
    Shield activeShield;
    HandSide activeSide;

    // grip lift state (works whether or not the Animator keys the grip bone)
    Transform liftedGrip;
    Vector3 gripBase, gripWritten;
    float raise;   // 0..1 eased

    public bool IsBlocking { get; private set; }
    public HandSide BlockSide => activeSide;   // the hand whose shield is up (valid while IsBlocking)
    public float DamageReduction => activeShield != null ? activeShield.blockReduction : 0f;

    // The shield going up / down, and a hit it took (Health.OnHit reports it), for the
    // audio layer.
    public event System.Action<bool> BlockingChanged;
    public event System.Action<HitInfo> Blocked;

    internal void NotifyBlocked(in HitInfo hit) => Blocked?.Invoke(hit);

    void Awake()
    {
        hands = GetComponent<Hands>();
        loadout = GetComponent<Loadout>();
        rig = GetComponent<ModelRig>();
        playerAnimator = GetComponent<PlayerAnimator>();
    }

    void Update()
    {
        activeShield = FindBlockingShield();
        bool wasBlocking = IsBlocking;
        IsBlocking = activeShield != null;
        if (IsBlocking != wasBlocking) BlockingChanged?.Invoke(IsBlocking);
    }

    void LateUpdate()
    {
        float target = IsBlocking ? 1f : 0f;
        raise = raiseTime > 0f ? Mathf.MoveTowards(raise, target, Time.deltaTime / raiseTime) : target;

        Transform grip = IsBlocking ? (activeSide == HandSide.Right ? hands.rightHand : hands.leftHand) : liftedGrip;
        if (grip != liftedGrip) { RestoreGrip(); liftedGrip = grip; if (grip != null) gripBase = gripWritten = grip.localPosition; }
        if (liftedGrip == null || liftedGrip.parent == null) return;

        // The Animator rewrote the grip this frame if it no longer holds what we wrote: take that as the base.
        if (liftedGrip.localPosition != gripWritten) gripBase = liftedGrip.localPosition;

        Vector2 o = activeShield != null ? activeShield.raiseOffset : lastOffset;
        if (activeShield != null) lastOffset = o;
        Vector3 forward = rig != null ? Ground.FacingRotation(rig.Facing) * Vector3.forward : transform.forward;
        float poseTarget = playerAnimator != null && playerAnimator.IsPlayingBlock ? 1f : 0f;
        poseWeight = Mathf.MoveTowards(poseWeight, poseTarget, Time.deltaTime / Mathf.Max(raiseTime, 0.01f));
        Vector3 worldLift = (forward * o.x + Vector3.up * o.y) * raise * (1f - poseWeight);
        gripWritten = gripBase + liftedGrip.parent.InverseTransformVector(worldLift);
        liftedGrip.localPosition = gripWritten;
        if (raise <= 0f && !IsBlocking) { RestoreGrip(); liftedGrip = null; }
    }

    Vector2 lastOffset;

    void RestoreGrip()
    {
        if (liftedGrip != null && liftedGrip.localPosition == gripWritten) liftedGrip.localPosition = gripBase;
    }

    void OnDisable() { RestoreGrip(); liftedGrip = null; raise = 0f; }

    // The shield whose hand's Use button is held, if any. Each hand blocks on its
    // own button, so the other hand can still swing a weapon meanwhile. Not during a
    // loadout swap's beat.
    Shield FindBlockingShield()
    {
        if (loadout != null && loadout.IsSwapping) return null;
        foreach (HandSide side in new[] { HandSide.Left, HandSide.Right })
        {
            GameObject item = hands.ActiveItem(side);
            if (item != null && item.TryGetComponent(out Shield shield) && UserInput.Instance.UseHeld(side))
            {
                activeSide = side;
                return shield;
            }
        }
        return null;
    }
}
