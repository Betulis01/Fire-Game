using UnityEngine;

// Shows the stowed weapons on the player's back, crossed as an X with their heads
// pointing down. While the hands carry a load, Hands stows the whole loadout
// (inactive: a torch gives no light, warmth or refuel prompt), so this only shows a
// visual copy of each active-set item's 3D model -- the Main Hand on one diagonal,
// the Off Hand on the other -- and never touches the items themselves.
//
// 3D: the copies hang off the rig's back bone (backBone, default "chest") through a
// BoneSocket, posed in model space (x right, y up, z forward): the crossing point sits
// `backOffset` behind the bone, each item turned head-down and tilted +-crossAngle
// about the body's forward axis.
[DefaultExecutionOrder(200)] // after ModelRig turns the model (LateUpdate)
[RequireComponent(typeof(Hands))]
public class BackStow : MonoBehaviour
{
    [Tooltip("Source of facing. Falls back to a PlayerAnimator on this GameObject.")]
    [SerializeField] PlayerAnimator playerAnimator;

    [Header("Rotate")]
    [Tooltip("Extra degrees the whole X turns about the body's forward axis.")]
    [SerializeField] float rotateEast = 0f;

    [Header("3D")]
    [Tooltip("Rig bone the X hangs from.")]
    [SerializeField] string backBone = "chest";
    [Tooltip("Crossing point relative to the bone, model space in world units (z forward: negative = behind).")]
    [SerializeField] Vector3 backOffset = new(0f, 0f, -0.09f);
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
        if (playerAnimator == null) playerAnimator = GetComponent<PlayerAnimator>();
        socket = new BoneSocket(rig, backBone);
    }

    void LateUpdate()
    {
        bool carrying = hands.IsCarrying && loadout != null;
        Sync(ref mainCopy, ref mainSource, carrying ? loadout.Drawn(HandSide.Left) : null, "Back_Main");
        Sync(ref offCopy, ref offSource, carrying ? loadout.Drawn(HandSide.Right) : null, "Back_Off");

        if (!socket.Valid) return;
        // item +Z (its head) points down, its edge (-Y) faces away from the back
        Quaternion headDown = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        Quaternion tiltMain = Quaternion.AngleAxis(crossAngle + rotateEast, Vector3.forward);
        Quaternion tiltOff = Quaternion.AngleAxis(-crossAngle + rotateEast, Vector3.forward);
        if (mainCopy != null) socket.Place(mainCopy, backOffset, tiltMain * headDown);
        if (offCopy != null) socket.Place(offCopy, backOffset + new Vector3(0f, 0f, -0.01f), tiltOff * headDown);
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
