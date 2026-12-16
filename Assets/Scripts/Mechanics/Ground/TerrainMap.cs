using UnityEngine;

// Answers "what ground is at this point?" for the scene (points are ground coords:
// worldX, worldZ). Also holds the table of how each ground type moves an entity
// (GroundSensor reads it).
//
// 3D: the base ground is baseGround everywhere; a GroundSurface (on the 3D ground
// tiles / patches, with a collider) overrides it where a downward ray through the
// point hits it -- the highest surface on top.
public class TerrainMap : MonoBehaviour
{
    public static TerrainMap Instance { get; private set; }

    [Tooltip("The ground wherever no surface / patch covers the point.")]
    public GroundType baseGround = GroundType.Snow;

    [Tooltip("How each ground type moves whoever stands on it. A type missing here has no effect.")]
    public GroundProps[] props = GroundProps.Defaults();

    [Header("3D ground surfaces")]
    [Tooltip("Layers holding GroundSurface colliders.")]
    public LayerMask groundMask = Physics.DefaultRaycastLayers;
    [Tooltip("Height the downward ray starts from.")]
    [SerializeField] float rayHeight = 20f;
    [Tooltip("How far below the ground plane the ray reaches.")]
    [SerializeField] float rayDepth = 5f;

    readonly RaycastHit[] hits = new RaycastHit[16];

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public GroundType At(Vector2 world)
    {
        return SurfaceAt(world, out GroundType surface) ? surface : baseGround;
    }

    // World-position overload: flattened to ground coords (x, z).
    public GroundType At(Vector3 worldPos) => At(worldPos.ToGround());

    // The top GroundSurface under the ground point, if any.
    bool SurfaceAt(Vector2 g, out GroundType ground)
    {
        ground = baseGround;
        var origin = new Vector3(g.x, rayHeight, g.y);
        int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, rayHeight + rayDepth, groundMask,
                                        QueryTriggerInteraction.Collide);
        bool found = false;
        float bestY = float.NegativeInfinity;
        int bestPriority = int.MinValue;
        for (int i = 0; i < n; i++)
        {
            GroundSurface s = hits[i].collider.GetComponentInParent<GroundSurface>();
            if (s == null || !s.isActiveAndEnabled) continue;
            float y = hits[i].point.y;
            bool better = !found || y > bestY + 0.001f || (Mathf.Abs(y - bestY) <= 0.001f && s.priority > bestPriority);
            if (!better) continue;
            found = true;
            bestY = y;
            bestPriority = s.priority;
            ground = s.ground;
        }
        return found;
    }

    public GroundProps Props(GroundType type)
    {
        foreach (GroundProps p in props)
            if (p.type == type) return p;
        return GroundProps.Neutral;
    }

    public GroundProps PropsAt(Vector2 world) => Props(At(world));
    public GroundProps PropsAt(Vector3 worldPos) => PropsAt(worldPos.ToGround());

    public bool LeavesTrail(Vector2 world) => PropsAt(world).leavesTrail;
    public bool LeavesTrail(Vector3 worldPos) => LeavesTrail(worldPos.ToGround());


}
