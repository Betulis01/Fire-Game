using System.Collections.Generic;
using UnityEngine;

// A physical item in the world that can be held in a hand. It's the same object
// whether lying on the ground or attached to the player's body — only its parent
// and whether its pickup collider is active change. Behaviours (pickup, fuel, ...)
// are separate capability components (Pickupable, Burnable).
// Pickup collider lives on a child (see Awake's GetComponentInChildren), so no
// root collider is required.
//
// Putting an item back into the world (SetHeld(false): every drop, swap and spill)
// marks it Dropped. The bag's auto-pickup (Inventory) leaves a dropped item alone
// until the player has stepped clear of it once, so it isn't snatched straight back.
// Fresh spawns (tree and ore drops, smelted output, loot) are never marked.
//
// 3D: an item lying out in the world can carry a snow layer (a child mesh named "Snow"
// or ending in "_Snow", e.g. LogPine_Snow). The first pickup brushes it off for good.
public class WorldItem : MonoBehaviour
{
    public ItemDefinition item;

    // every item currently marked Dropped, so Inventory can clear them cheaply
    public static readonly List<WorldItem> Dropped = new();

    Collider pickupCollider;
    Rigidbody body;
    bool bodyKinematic;
    RigidbodyInterpolation bodyInterpolation;
    bool held;
    bool snowShed;

    public bool IsHeld => held;
    public bool IsDropped { get; private set; }

    void Awake()
    {
        pickupCollider = GetComponentInChildren<Collider>();
        body = GetComponent<Rigidbody>();
        if (body != null) { bodyKinematic = body.isKinematic; bodyInterpolation = body.interpolation; }
    }

    void OnDestroy() => ClearDropped();

    public void SetHeld(bool value)
    {
        held = value;
        if (pickupCollider != null) pickupCollider.enabled = !value;   // off while held, on while in the world
        // 3D: a body riding a hand bone (or a throw arc) must not simulate
        if (body != null)
        {
            body.isKinematic = value || bodyKinematic;
            // an interpolated body writes its own transform each frame and would pull a held item off its hand bone
            body.interpolation = value ? RigidbodyInterpolation.None : bodyInterpolation;
        }

        if (value) { ClearDropped(); ShedSnow(); }
        else if (!IsDropped)
        {
            IsDropped = true;
            Dropped.Add(this);
        }
    }

    // Hide the snow layer's renderers; it never comes back (Harvestable is what regrows).
    public void ShedSnow()
    {
        if (snowShed) return;
        snowShed = true;
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            string n = r.gameObject.name;
            if (n.Equals("Snow", System.StringComparison.OrdinalIgnoreCase)
                || n.EndsWith("_Snow", System.StringComparison.OrdinalIgnoreCase))
                r.enabled = false;
        }
    }

    public void ClearDropped()
    {
        if (!IsDropped) return;
        IsDropped = false;
        Dropped.Remove(this);
    }
    // ----- resting on the ground (3D) ----------------------------------------------------------
    // How an item lies when it's put down: tools (built standing on their grip, handle +Z in
    // Blender, blade -Y) lie flat on their side with the handle along the heading; anything
    // else keeps its modelled orientation. Only the heading (yaw) varies.
    public static Quaternion RestRotation(GameObject item, float yaw)
    {
        Quaternion heading = Quaternion.Euler(0f, yaw, 0f);
        return item.GetComponent<Tool>() != null
            ? heading * Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, 90f, 0f)
            : heading;
    }

    // Put the item on the ground at (or under) `near` in its rest pose, laid along the slope,
    // lifted so its lowest visible point touches the ground -- the pivot is the grip, not the
    // bottom.
    public static void RestOnGround(GameObject item, Vector3 near, float yaw)
    {
        Vector3 floor = near, normal = Vector3.up;
        if (Ground.TrySample(near, out RaycastHit hit)) { floor = hit.point; normal = hit.normal; }

        // measured lying flat, then tilted about the spot it touches
        Quaternion rest = RestRotation(item, yaw);
        item.transform.SetPositionAndRotation(floor, rest);
        float lift = floor.y - LowestPoint(item);
        item.transform.SetPositionAndRotation(floor + normal * lift, Ground.Tilt(normal) * rest);
    }

    // Loot: a new `prefab` lying on the ground somewhere within `radius` of `centre`, never up
    // a cliff beside it.
    public static GameObject Scatter(GameObject prefab, Vector3 centre, float radius)
    {
        Vector3 spot = Ground.Reach(centre, centre + (Random.insideUnitCircle * radius).ToWorldDir());
        Quaternion tilt = Ground.TrySample(spot, out RaycastHit hit) ? Ground.Tilt(hit.normal) : Quaternion.identity;
        return Instantiate(prefab, spot, tilt);
    }

    public static float LowestPoint(GameObject item)
    {
        float min = float.PositiveInfinity;
        foreach (Renderer r in item.GetComponentsInChildren<Renderer>(false))
            if (r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer)) min = Mathf.Min(min, r.bounds.min.y);
        return float.IsInfinity(min) ? item.transform.position.y : min;
    }
}
