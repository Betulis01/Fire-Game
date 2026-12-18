using UnityEngine;

// Shows the stowed weapons on the player's back, crossed as an X with their heads
// pointing down. A hand that carries a load stows its own loadout item (inactive: a
// torch gives no light, warmth or refuel prompt; Hands.IsStowed), so this only shows
// a visual copy of each stowed active-set item's 3D model -- the Main Hand on one
// diagonal, the Off Hand on the other -- and never touches the items themselves.
//
// 3D: the copies hang off the rig's back bone (backBone, default "chest") through a
// BoneSocket, posed in model space (x right, y up, z forward): the crossing point sits
// `backOffset` behind the bone, each item turned head-down and tilted +-crossAngle
// about the body's forward axis.
[DefaultExecutionOrder(200)] // after ModelRig turns the model (LateUpdate)
[RequireComponent(typeof(Hands))]
public class BackStow : MonoBehaviour
{
    [Header("3D")]
    [Tooltip("Rig bone the X hangs from.")]
    [SerializeField] string backBone = "chest";
    [Tooltip("Crossing point relative to the bone, model space in world units (z forward).")]
    [SerializeField] Vector3 backOffset = new(0f, 0f, 0.09f);
    [Tooltip("Degrees each diagonal leans from vertical.")]
    [SerializeField] float crossAngle = 35f;

    Hands hands;
    Loadout loadout;
    ModelRig rig;
    BoneSocket socket;
    Transform mainCopy, offCopy;
    GameObject mainSource, offSource;

    void Awake()
    {
        hands = GetComponent<Hands>();
        loadout = GetComponent<Loadout>();
        rig = GetComponent<ModelRig>();
        socket = new BoneSocket(rig, backBone);
    }

    void LateUpdate()
    {
        Sync(ref mainCopy, ref mainSource, StowedItem(HandSide.Left), "Back_Main");
        Sync(ref offCopy, ref offSource, StowedItem(HandSide.Right), "Back_Off");

        if (!socket.Valid) return;
        // tool models: grip at the origin, head along +Z. Hang them head-down, blade facing away from the back.
        Quaternion stow = Quaternion.LookRotation(Vector3.down, Vector3.back);
        Quaternion tiltMain = Quaternion.AngleAxis(-crossAngle, Vector3.forward);
        Quaternion tiltOff = Quaternion.AngleAxis(crossAngle, Vector3.forward);
        if (mainCopy != null) socket.Place(mainCopy, backOffset, tiltMain * stow);
        if (offCopy != null) socket.Place(offCopy, backOffset + new Vector3(0f, 0f, 0.01f), tiltOff * stow);
    }

    // The active set's item of a hand while it's stowed for a load, else null.
    GameObject StowedItem(HandSide side)
    {
        if (loadout == null || !hands.IsCarrying || !hands.IsStowed(loadout.ActiveSet, side)) return null;
        return loadout.Drawn(side);
    }

    // Keep `copy` a visual clone of `item`; null hides it.
    void Sync(ref Transform copy, ref GameObject source, GameObject item, string name)
    {
        if (item == source) return;
        if (copy != null) Destroy(copy.gameObject);
        copy = null;
        source = item;
        if (item == null) return;
        GameObject clone = RenderUtil.CloneModel(item, transform, name);
        if (clone != null) copy = clone.transform;
    }

    void OnDisable()
    {
        if (mainCopy != null) Destroy(mainCopy.gameObject);
        if (offCopy != null) Destroy(offCopy.gameObject);
        mainCopy = offCopy = null;
        mainSource = offSource = null;
    }
}
