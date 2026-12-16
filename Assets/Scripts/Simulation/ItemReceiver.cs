using System.Collections.Generic;
using UnityEngine;

// A place the player can deposit items into by standing in its trigger zone
// holding an accepted item and tapping Q, by throwing a carried item into the zone
// (ThrownItem), or by dragging a bag stack onto it. PlayerInteractor drives all receivers uniformly via the static
// registry, so deposit targets don't need to be Interactables. FuelReceiver (feed
// a fire) and BuildRequirement (supply a structure) are the concrete kinds.
public abstract class ItemReceiver : MonoBehaviour
{
    // Every enabled receiver, so PlayerInteractor can find the one the player (or a
    // dropped ghost) is standing over without a scene physics query.
    public static readonly List<ItemReceiver> All = new();

    // An item taken in (a Q deposit, a throw landing in the zone, a bag stack dragged
    // here): on this receiver, and on any (for listeners that can't reach a receiver
    // added at runtime, like a build site). Raised by each kind's Deposit on success.
    public event System.Action<ItemDefinition> Deposited;
    public static event System.Action<ItemReceiver, ItemDefinition> AnyDeposited;

    protected void RaiseDeposited(WorldItem item)
    {
        ItemDefinition def = item != null ? item.item : null;
        Deposited?.Invoke(def);
        AnyDeposited?.Invoke(this, def);
    }

    [Tooltip("World-space prompt shown while the player is in the zone holding an " +
             "accepted item. Each receiver kind supplies its own icon prefab.")]
    public InteractPrompt promptPrefab;

    [Tooltip("Offset from this transform where the prompt floats.")]
    public Vector3 promptOffset = new Vector3(0f, 0.5f, 0f);

    Collider[] zones;        // the trigger colliders that define the deposit area (3D: their XZ footprint)
    InteractPrompt prompt;   // lazily instantiated when first shown

    // When true, this receiver's prompt is shown whenever the player is in the zone,
    // even empty-handed (e.g. a build site advertising what it still needs). When
    // false (the default), the prompt only appears while holding an accepted item.
    protected virtual bool AdvertisesWhenEmpty => false;

    protected virtual void Awake() => RefreshZones();

    protected virtual void OnEnable() => All.Add(this);

    protected virtual void OnDisable()
    {
        All.Remove(this);
        HidePrompt();
    }

    void OnDestroy()
    {
        if (prompt != null) Destroy(prompt.gameObject);
    }

    // Re-scan for trigger colliders. Call again after adding a collider at runtime.
    protected void RefreshZones()
    {
        List<Collider> triggers = new();
        foreach (Collider c in GetComponentsInChildren<Collider>())
            if (c.isTrigger) triggers.Add(c);
        zones = triggers.ToArray();
    }

    // 3D: a world point is in the zone when its ground point (x, z) lies inside a zone
    // collider's footprint -- tested at the collider's own height, so the point's Y
    // (a hand, a thrown item in the air, the ground) doesn't matter.
    public bool IsInZone(Vector3 worldPos) => IsInZone(worldPos.ToGround());

    // Same, for a ground point (worldX, worldZ).
    public bool IsInZone(Vector2 groundPos)
    {
        foreach (Collider c in zones)
        {
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
            Vector3 p = new Vector3(groundPos.x, c.bounds.center.y, groundPos.y);
            if ((c.ClosestPoint(p) - p).sqrMagnitude < 1e-6f) return true;
        }
        return false;
    }

    public void ShowPrompt(WorldItem held)
    {
        if (promptPrefab == null) return;
        if (prompt == null) prompt = Instantiate(promptPrefab);
        prompt.Show(transform.position + promptOffset, PromptLabel(held));
    }

    public void HidePrompt()
    {
        if (prompt != null) prompt.Hide();
    }

    // True if this receiver would accept one of the given held item.
    public abstract bool Accepts(WorldItem item);

    // Consume one item's worth of effect (caller removes the item from the hand).
    // Returns true if a unit was accepted.
    public abstract bool Deposit(WorldItem item);

    // Label for the contextual prompt, given the currently held (accepted) item.
    protected abstract string PromptLabel(WorldItem held);

    // The enabled receiver whose zone contains pos and that accepts item, or null.
    public static ItemReceiver FindInZone(Vector3 pos, WorldItem item) => FindInZone(pos.ToGround(), item);

    // Ground-point (worldX, worldZ) overload.
    public static ItemReceiver FindInZone(Vector2 pos, WorldItem item)
    {
        if (item == null) return null;
        foreach (ItemReceiver r in All)
            if (r.IsInZone(pos) && r.Accepts(item)) return r;
        return null;
    }

    // The receiver whose prompt should be shown at pos: prefer one that accepts the
    // held item (so the label offers a deposit action), else one that advertises
    // even empty-handed (a build site listing what it still needs). Display only —
    // deposits still go through FindInZone, which requires a held, accepted item.
    public static ItemReceiver FindPromptTarget(Vector3 pos, WorldItem held) => FindPromptTarget(pos.ToGround(), held);

    // Ground-point (worldX, worldZ) overload.
    public static ItemReceiver FindPromptTarget(Vector2 pos, WorldItem held)
    {
        ItemReceiver deposit = FindInZone(pos, held);
        if (deposit != null) return deposit;
        foreach (ItemReceiver r in All)
            if (r.AdvertisesWhenEmpty && r.IsInZone(pos)) return r;
        return null;
    }
}
