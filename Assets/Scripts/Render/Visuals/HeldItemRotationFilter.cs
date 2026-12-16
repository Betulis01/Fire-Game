using UnityEngine;

// Held items are parented onto the rig's grip bones (ModelRig.gripL / gripR, via
// Hands.leftHand / rightHand), which the clips pose so a held tool points correctly
// with zero offset (hand items: origin at the grip, handle +Z). This filters the
// grip's rotation by capability: weapons and tools (anything with a Tool component,
// torches and bare fists included) sit at identity on the grip and follow the swing;
// anything else (a carried log, a stone) is kept upright, turned with the body, so a
// load never tumbles with the hand's sway.
[RequireComponent(typeof(Hands))]
public class HeldItemRotationFilter : MonoBehaviour
{
    Hands hands;
    ModelRig rig;

    void Awake()
    {
        hands = GetComponent<Hands>();
        rig = GetComponent<ModelRig>();
    }

    void LateUpdate()
    {
        Apply(HandSide.Left, hands.Anchor(HandSide.Left));
        Apply(HandSide.Right, hands.Anchor(HandSide.Right));
    }

    void Apply(HandSide side, Transform hand)
    {
        GameObject item = hands.Shown(side);
        if (item == null || hand == null) return;

        if (item.GetComponent<Tool>() != null)
        {
            item.transform.localRotation = Quaternion.identity;
            return;
        }

        Quaternion body = rig != null && rig.model != null
            ? Quaternion.Euler(0f, rig.model.eulerAngles.y, 0f)
            : Ground.FacingRotation(rig != null ? rig.Facing : Vector2.down);
        item.transform.rotation = body;
    }
}
