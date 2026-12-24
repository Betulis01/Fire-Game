using UnityEngine;

// A transparent preview of a Placeable recipe's output. CraftingController spawns
// one when the player picks a Placeable recipe on the HUD menu's Crafting tab; it
// follows the player's aim, turned by the scroll wheel, until placed (left click) or cancelled (Esc or the menu
// key, via CancelActive -- GameStateManager / HudMenu own those keys). Once placed
// it adds a BuildRequirement that waits for materials dropped on top of it and
// calls back into Complete() to turn the ghost into the real, opaque structure.
// 3D: the ghost is the structure's own model made translucent (GhostVisual), standing
// upright on the ground at the aim point. It's red, and can't be placed, where the ground
// under it is too uneven (a slope, a ledge). Its base sits at the lowest ground under it, so
// no side floats; its colliders and physics are off until built.
public class PlacementGhost : MonoBehaviour
{
    public static bool AnyActive { get; private set; }

    static PlacementGhost active;   // the ghost still following the cursor, if any

    // Whether a ghost is following the cursor, and so owns the scroll wheel.
    public static bool Following => active != null;

    const int RotationSteps = 16;   // headings the scroll wheel turns a ghost through

    const float FootRadius = 0.4f;      // how far around its middle the ground must be even
    const float MaxUnevenness = 0.25f;  // highest minus lowest ground there (about a 17 degree slope)

    Recipe recipe;
    Transform follow;
    Camera cam;
    float distance;   // max range from the player the ghost can be placed at
    InteractPrompt buildPromptPrefab;
    bool placed;

    GhostVisual visual;
    Collider[] colliders;
    Rigidbody[] bodies;
    bool[] bodyCollides;
    Behaviour[] behaviours;   // every other script on the structure, off until built

    // A build's moments, for the audio layer: the ghost appearing, placed, cancelled
    // (where it was), and the structure finished (the real object, now built).
    public static event System.Action<PlacementGhost> Began;
    public static event System.Action<PlacementGhost> Placed;
    public static event System.Action<Vector3> Cancelled;
    public static event System.Action<GameObject> Completed;

    public static PlacementGhost Begin(Recipe recipe, Transform follow, Camera cam, float distance, InteractPrompt buildPromptPrefab)
    {
        GameObject go = Instantiate(recipe.output.prefab);
        PlacementGhost ghost = go.AddComponent<PlacementGhost>();
        ghost.Init(recipe, follow, cam, distance, buildPromptPrefab);
        return ghost;
    }

    void Init(Recipe recipe, Transform follow, Camera cam, float distance, InteractPrompt buildPromptPrefab)
    {
        this.recipe = recipe;
        this.follow = follow;
        this.cam = cam;
        this.distance = distance;
        this.buildPromptPrefab = buildPromptPrefab;
        AnyActive = true;
        active = this;

        colliders = GetComponentsInChildren<Collider>();
        behaviours = GetComponentsInChildren<Behaviour>();
        bodies = GetComponentsInChildren<Rigidbody>();
        bodyCollides = new bool[bodies.Length];

        foreach (Behaviour b in behaviours)
            if (b != null && b != this) b.enabled = false;
        foreach (Collider c in colliders)
            if (c != null) c.enabled = false;
        for (int i = 0; i < bodies.Length; i++)
        {
            bodyCollides[i] = bodies[i].detectCollisions;
            bodies[i].detectCollisions = false;
        }

        visual = new GhostVisual(gameObject, 0.45f);
        Began?.Invoke(this);
    }

    void Update()
    {
        if (placed) return;

        bool fits = Stand(UserInput.Instance.AimPoint(follow.position, cam, distance), out Vector3 stand);
        transform.position = stand;
        visual.SetBlocked(!fits);

        // scroll up turns it right (clockwise seen from above), down turns it left
        int scroll = UserInput.Instance.HandScrollStep;
        if (scroll != 0) transform.Rotate(0f, scroll * 360f / RotationSteps, 0f, Space.World);

        // claim the click so the left hand doesn't also swing at the build spot
        if (UserInput.Instance.UseLeft)
        {
            UserInput.Instance.ConsumeUse(HandSide.Left);
            if (fits) Place();
        }
    }

    // Where a structure at this ground point stands, and whether the ground is even enough.
    static bool Stand(Vector3 at, out Vector3 stand)
    {
        float low = at.y, high = at.y;
        bool ground = true;
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            Vector3 p = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * FootRadius;
            if (!Ground.TrySample(p, out RaycastHit hit)) { ground = false; continue; }
            low = Mathf.Min(low, hit.point.y);
            high = Mathf.Max(high, hit.point.y);
        }
        bool fits = ground && high - low <= MaxUnevenness;
        stand = fits ? new Vector3(at.x, low, at.z) : at;
        return fits;
    }

    // Cancel the ghost that's still following the cursor. Returns whether there was
    // one, so a key that cancels (Esc, the menu key) can skip its normal action.
    public static bool CancelActive()
    {
        if (active == null || active.placed) return false;
        active.Cancel();
        return true;
    }

    void Place()
    {
        placed = true;
        AnyActive = false;   // ghost is no longer following
        if (active == this) active = null;
        BuildRequirement req = gameObject.AddComponent<BuildRequirement>();
        req.Init(recipe, this, buildPromptPrefab);
        Placed?.Invoke(this);
    }

    // called by BuildRequirement once every ingredient has been deposited
    public void Complete()
    {
        AnyActive = false;

        foreach (Behaviour b in behaviours)
            if (b != null && b != this) b.enabled = true;
        foreach (Collider c in colliders)
            if (c != null) c.enabled = true;
        for (int i = 0; i < bodies.Length; i++)
            if (bodies[i] != null) bodies[i].detectCollisions = bodyCollides[i];

        visual?.Restore();
        visual = null;

        WorldItem worldItem = GetComponent<WorldItem>();
        if (worldItem != null) worldItem.SetHeld(false);

        Completed?.Invoke(gameObject);
        Destroy(this);
    }

    void Cancel()
    {
        AnyActive = false;
        if (active == this) active = null;
        Cancelled?.Invoke(transform.position);
        Destroy(gameObject);
    }

    void OnDestroy() => visual?.Dispose();
}
