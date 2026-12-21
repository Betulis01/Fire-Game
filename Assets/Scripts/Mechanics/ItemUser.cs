using UnityEngine;

// Composite dispatcher for the Use buttons (LMB = Main Hand, RMB = Off Hand):
// hands each press to whichever capability actually applies to the drawn loadout
// item of that hand -- a shield blocks (ShieldBlock reads the held button itself,
// so the press is left alone here), else a weapon swings. While the hands carry
// something there's nothing drawn to use: a left click puts the load down instead,
// which draws the weapons again, so fighting is always one click away. Add further
// usable-item handlers here the same way: expose a TryX(HandSide) that returns
// whether it handled the press, and check it before falling through.
//
// Dual wielding: with a melee weapon drawn in each hand (fists, a torch or a shield
// don't count), left clicks chain into a combo that alternates the hands -- L, R,
// L -- as long as each comes within comboWindow of the previous swing ending; after
// a pause the chain restarts on the Main Hand. Each swing is that hand's own weapon,
// charged by the left button. Right click still swings the Off Hand on its own.
// Runs late (+100) so PlacementGhost / the drop ghost can claim a press first
// (UserInput.ConsumeUse) without it also swinging.
[DefaultExecutionOrder(100)]
public class ItemUser : MonoBehaviour
{
    [Tooltip("Seconds after a swing ends that the next left click still continues the " +
             "dual-wield combo (swinging the other hand).")]
    [SerializeField] float comboWindow = 0.6f;

    [Tooltip("Seconds a click made while a swing is still playing is remembered, and fires the moment " +
             "that swing ends (input buffer). 0 = a click during a swing is dropped.")]
    [SerializeField, Min(0f)] float bufferWindow = 0.25f;

    Hands hands;
    WeaponUse weaponUse;
    PlayerAnimator animator;

    HandSide comboNext = HandSide.Left;
    float lastSwingEnd = float.NegativeInfinity;
    bool wasAttacking;
    bool hasBuffered;
    HandSide bufferedButton;
    float bufferedUntil;

    void Awake()
    {
        hands = GetComponent<Hands>();
        weaponUse = GetComponent<WeaponUse>();
        animator = GetComponent<PlayerAnimator>();
    }

    void Update()
    {
        bool attacking = animator != null && animator.IsAttacking;
        if (wasAttacking && !attacking) lastSwingEnd = Time.time;
        wasAttacking = attacking;

        // At most one press per frame: the single Animator layer plays one swing at a
        // time, and a same-frame second press would only be dropped by TryUse anyway.
        bool pressed = true;
        HandSide button = HandSide.Left;
        if (UserInput.Instance.UsePressed(HandSide.Left)) button = HandSide.Left;
        else if (UserInput.Instance.UsePressed(HandSide.Right)) button = HandSide.Right;
        else pressed = false;

        if (pressed)
        {
            // A click during a swing isn't lost: it's remembered for bufferWindow and fires as the swing ends.
            hasBuffered = false;
            if (!Use(button) && attacking && !animator.IsCasting && bufferWindow > 0f)
            {
                hasBuffered = true;
                bufferedButton = button;
                bufferedUntil = Time.time + bufferWindow;
            }
        }
        else if (hasBuffered)
        {
            if (Time.time > bufferedUntil) hasBuffered = false;
            else if (!attacking)
            {
                hasBuffered = false;
                Use(bufferedButton);
            }
        }
    }

    // True when the click was handled (a swing started, or a carried load was put down).
    bool Use(HandSide button)
    {
        if (hands == null) return false;
        if (hands.IsCarrying)
        {
            if (button != HandSide.Left) return true;
            UserInput.Instance.ConsumeUse(button);
            hands.DropLoad(transform.position.Flat());
            return true;
        }

        HandSide side = button;
        bool combo = button == HandSide.Left && DualWielding();
        if (combo && Time.time - lastSwingEnd <= comboWindow) side = comboNext;

        GameObject item = hands.ActiveItem(side);
        if (item != null && item.TryGetComponent(out Shield _)) return true;
        if (weaponUse == null || !weaponUse.TryUse(side, button)) return false;

        comboNext = combo && side == HandSide.Left ? HandSide.Right : HandSide.Left;
        return true;
    }

    bool DualWielding() => IsMeleeWeapon(hands.ActiveItem(HandSide.Left)) && IsMeleeWeapon(hands.ActiveItem(HandSide.Right));

    static bool IsMeleeWeapon(GameObject item) =>
        item != null && item.TryGetComponent(out MeleeWeapon _) && item.TryGetComponent(out Tool tool)
        && tool.kind != ToolKind.Fist && tool.kind != ToolKind.Torch;
}
