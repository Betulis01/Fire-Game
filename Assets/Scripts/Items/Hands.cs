using System;
using UnityEngine;

public enum HandSide { Left, Right }

// The player's two hands. They carry Big items (logs, stone: ItemSize.Big), one per
// hand -- each an actual item GameObject parented to a body transform. Small items
// and gear go in the bag (Inventory) instead.
//
// While both hands are empty the player is armed: the Loadout's active set is drawn
// on the hand anchors (Main Hand on the left, Off Hand on the right) and that's what
// each hand swings, or its default fists when that loadout slot is empty (a
// two-handed tool in the Main Hand leaves the Off Hand with nothing). A hand that
// picks up a load stows only its own loadout item (inactive, shown on the back by
// BackStow); the other hand keeps its item drawn and active, so a torch there stays
// lit. A two-handed tool stows as soon as either hand carries. While carrying the
// hands can't attack (ItemUser turns a left click into putting the load down).
[RequireComponent(typeof(Loadout))]
public class Hands : MonoBehaviour
{
    [Tooltip("Left (Main Hand) anchor. 3D: the model's grip.L bone (ModelRig.gripL) is used " +
             "unless this is already a transform inside the model.")]
    public Transform leftHand;
    [Tooltip("Right (Off Hand) anchor. 3D: the model's grip.R bone (ModelRig.gripR) is used " +
             "unless this is already a transform inside the model.")]
    public Transform rightHand;

    [Tooltip("Default bare-hands weapon (a Fists prefab with Tool + MeleeWeapon). One is " +
             "spawned into each hand and shown whenever that hand is armed with an empty " +
             "loadout slot.")]
    public GameObject fistsPrefab;


    [Tooltip("How far the two halves of a load put down at once scatter around the spot.")]
    [SerializeField] float dropScatter = 0.15f;

    GameObject leftItem;
    GameObject rightItem;
    HandSide lastFilled;

    GameObject leftFists;
    GameObject rightFists;
    Loadout loadout;

    public Camera cam;

    // raised after any pick-up/drop, and when the drawn loadout changes, so the UI
    // can redraw
    public event Action Changed;

    // The hands starting or stopping to carry a load (the loadout stows onto the back
    // or is drawn again), for the audio layer.
    public event Action<bool> CarryingChanged;
    bool wasCarrying;

    void Awake()
    {
        loadout = GetComponent<Loadout>();
        ResolveGrips();
        leftFists = SpawnFists(leftHand);
        rightFists = SpawnFists(rightHand);
    }

    void OnEnable()
    {
        loadout.Changed += OnLoadoutChanged;
        Refresh();
    }

    void OnDisable() => loadout.Changed -= OnLoadoutChanged;

    void OnLoadoutChanged()
    {
        Refresh();
        Changed?.Invoke();
    }

    public bool IsCarrying => leftItem != null || rightItem != null;

    public bool IsHolding(HandSide side) => Held(side) != null;

    // The carried (Big) item in a hand; never a loadout item.
    public GameObject Held(HandSide side) => side == HandSide.Left ? leftItem : rightItem;

    // The hand Q drops or deposits from: the one filled last, else the other.
    public bool TryGetLastFilled(out HandSide side)
    {
        side = IsHolding(lastFilled) ? lastFilled : Other(lastFilled);
        return IsHolding(side);
    }

    // What hangs on a hand right now: the carried item, else the drawn loadout item
    // (none when that item is stowed for the load).
    public GameObject Shown(HandSide side)
    {
        GameObject held = Held(side);
        if (held != null) return held;
        return IsStowed(loadout.ActiveSet, side) ? null : loadout.Drawn(side);
    }

    // A loadout item put away (inactive, on the back) for the load: its own hand
    // carries, or it's a two-handed Main Hand tool and either hand carries. The
    // inactive set is always stowed.
    public bool IsStowed(int set, HandSide side)
    {
        if (set != loadout.ActiveSet) return true;
        if (IsHolding(side)) return true;
        return IsCarrying && side == HandSide.Left && loadout.MainIsTwoHanded(set);
    }

    // The thing a hand swings: its drawn loadout item, or its default fists when that
    // slot is empty; nothing while carrying, or for the Off Hand beside a two-handed
    // tool. Combat (WeaponUse) reads this so it never has to special-case being unarmed.
    public GameObject ActiveItem(HandSide side)
    {
        if (IsCarrying || !HasFreeOffHand(side)) return null;
        GameObject drawn = loadout.Drawn(side);
        if (drawn != null) return drawn;
        return side == HandSide.Left ? leftFists : rightFists;
    }

    // false for the Off Hand while the Main Hand's tool needs both hands
    bool HasFreeOffHand(HandSide side) => side == HandSide.Left || !loadout.MainIsTwoHanded(loadout.ActiveSet);

    // 3D: the hand anchors are the model's grip bones (ModelRig.gripL / gripR: hand
    // items have their origin at the grip, handle along +Z). A serialized anchor that
    // already lives inside the model (set by the converter) wins; one outside it (the
    // old 2D hand rig) gives way to the bone.
    void ResolveGrips()
    {
        ModelRig rig = GetComponent<ModelRig>();
        if (rig == null) return;
        Transform model = rig.model;
        if (model == null && transform.childCount > 0) model = transform.Find("Model") ?? transform.GetChild(0);
        if (model == null) return;

        Transform gripL = rig.gripL != null ? rig.gripL : ModelRig.FindDeep(model, "grip.L");
        Transform gripR = rig.gripR != null ? rig.gripR : ModelRig.FindDeep(model, "grip.R");
        if (gripL != null && (leftHand == null || !leftHand.IsChildOf(model))) leftHand = gripL;
        if (gripR != null && (rightHand == null || !rightHand.IsChildOf(model))) rightHand = gripR;
    }

    // The physical transform a hand's item hangs on right now: that hand's grip. (In
    // 2D the anchors swapped when the sprite mirrored to face west; the 3D model turns
    // instead, so each side keeps its own hand.) The item shown is re-parented onto it
    // here if it isn't there already.
    public Transform Anchor(HandSide side)
    {
        Transform anchor = side == HandSide.Right ? rightHand : leftHand;

        GameObject item = Shown(side);
        if (item != null && item.transform.parent != anchor) Attach(item, anchor, worldPositionStays: false);
        return anchor;
    }

    // Parent an item onto a hand anchor, its grip origin on the bone.
    void Attach(GameObject item, Transform anchor, bool worldPositionStays = true)
    {
        item.transform.SetParent(anchor, worldPositionStays);
        item.transform.localPosition = Vector3.zero;
        item.transform.localRotation = Quaternion.identity;
    }

    // Move a world item onto the given hand; false when that hand is already full.
    public bool TryHold(GameObject worldItem, HandSide side)
    {
        if (worldItem == null || IsHolding(side)) return false;

        Set(side, worldItem);
        lastFilled = side;
        Refresh();   // stow this hand's loadout item off the anchor first

        Attach(worldItem, Anchor(side));
        worldItem.GetComponent<WorldItem>().SetHeld(true);
        Changed?.Invoke();
        return true;
    }

    // Pick a hand for a load: first a truly free hand (no load and no loadout tool drawn
    // on it, so nothing has to be stowed), Main Hand first; else the Main Hand, else the
    // Off Hand. False when both already carry.
    public bool TryHoldFree(GameObject worldItem)
    {
        foreach (HandSide side in new[] { HandSide.Left, HandSide.Right })
            if (IsFree(side) && TryHold(worldItem, side)) return true;
        return TryHold(worldItem, HandSide.Left) || TryHold(worldItem, HandSide.Right);
    }

    // Nothing in this hand: no load, and no drawn loadout tool (an Off Hand beside a
    // two-handed tool isn't free -- the tool would have to be stowed).
    bool IsFree(HandSide side) =>
        !IsHolding(side) && HasFreeOffHand(side) && Shown(side) == null;

    // Drop a hand's item at the player's feet, a little toward the aim.
    public void Drop(HandSide side)
    {
        Vector2 aim = UserInput.Instance.AimDirection(transform.GroundPos(), cam);
        DropAt(side, Ground.Reach(transform.position, transform.position + (aim * 0.5f).ToWorldDir()));
    }

    // Drop a hand's item at an explicit world position (e.g. a ghost-aimed drop); it
    // comes to rest on the ground there.
    public void DropAt(HandSide side, Vector3 dropPos)
    {
        GameObject item = Held(side);
        if (item == null) return;

        Place(item, dropPos);
        Set(side, null);
        Refresh();
        Changed?.Invoke();
    }

    // Take a hand's item out without putting it anywhere (a throw: ThrownItem takes
    // it from here). It keeps WorldItem.IsHeld until the caller changes that.
    public GameObject Release(HandSide side)
    {
        GameObject item = Held(side);
        if (item == null) return null;

        item.transform.SetParent(null, true);
        Set(side, null);
        Refresh();
        Changed?.Invoke();
        return item;
    }

    // Put the whole load down around `pos` (a left click while carrying), which
    // draws the loadout again.
    public void DropLoad(Vector3 pos)
    {
        if (!IsCarrying) return;
        foreach (HandSide side in new[] { HandSide.Left, HandSide.Right })
        {
            GameObject item = Held(side);
            if (item == null) continue;
            Place(item, pos + (UnityEngine.Random.insideUnitCircle * dropScatter).ToWorldDir());
            Set(side, null);
        }
        Refresh();
        Changed?.Invoke();
    }

    void Place(GameObject item, Vector3 pos)
    {
        item.transform.SetParent(null);
        WorldItem.RestOnGround(item, pos, item.transform.eulerAngles.y);
        item.GetComponent<WorldItem>().SetHeld(false);
        ItemEvents.RaiseLanded(item);
    }

    // Use up a hand's item (a crafting input, a log fed to the fire): destroyed, and
    // the hand is free again. Hands hold one item each, so any amount takes it.
    public void Consume(HandSide side, int amount = 1)
    {
        if (amount > 0) Clear(side);
    }

    // destroy and remove the item in a hand without dropping it
    public void Clear(HandSide side)
    {
        GameObject item = Held(side);
        if (item == null) return;

        Destroy(item);
        Set(side, null);
        Refresh();
        Changed?.Invoke();
    }

    void Set(HandSide side, GameObject item)
    {
        if (side == HandSide.Left) leftItem = item;
        else rightItem = item;
    }

    GameObject SpawnFists(Transform hand)
    {
        if (fistsPrefab == null || hand == null) return null;
        GameObject f = Instantiate(fistsPrefab, hand);
        f.transform.localPosition = Vector3.zero;
        f.transform.localRotation = Quaternion.identity;
        return f;
    }

    // Draw or stow the loadout. The active set's items hang on the anchors, except one
    // whose hand carries a load (IsStowed): that one becomes an inactive child of the
    // player. Fists fill an empty slot, and none show while carrying.
    void Refresh()
    {
        bool carrying = IsCarrying;
        if (carrying != wasCarrying)
        {
            wasCarrying = carrying;
            CarryingChanged?.Invoke(carrying);
        }
        for (int set = 0; set < Loadout.Sets; set++)
            foreach (HandSide side in new[] { HandSide.Left, HandSide.Right })
            {
                GameObject item = loadout.Item(set, side);
                if (item == null) continue;

                if (!IsStowed(set, side))
                {
                    item.SetActive(true);
                    Attach(item, Anchor(side), worldPositionStays: false);
                }
                else
                {
                    item.SetActive(false);
                    if (item.transform.parent != transform) item.transform.SetParent(transform, false);
                }
            }

        if (leftFists != null) leftFists.SetActive(!carrying && loadout.Drawn(HandSide.Left) == null);
        if (rightFists != null)
            rightFists.SetActive(!carrying && loadout.Drawn(HandSide.Right) == null && HasFreeOffHand(HandSide.Right));
    }

    static HandSide Other(HandSide side) => side == HandSide.Left ? HandSide.Right : HandSide.Left;
}
