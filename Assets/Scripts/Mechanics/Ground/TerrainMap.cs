using System;
using UnityEngine;

// Answers "what ground is at this point?" for the scene, and holds the table of how each
// ground type moves an entity (GroundSensor reads it). Sits on the Terrain: the ground at a
// point is the terrain layer painted strongest there, matched to a GroundType by `layers`.
// Paint with the Terrain's own Paint Texture brush; nothing else needs setting up.
//
// The paint is read once, on Awake: painting during Play shows, but plays as before.
// Heights are not this class's business: see Ground.TrySample / HeightAt.
[DisallowMultipleComponent]
public class TerrainMap : MonoBehaviour
{
    [Serializable]
    public struct LayerGround
    {
        public TerrainLayer layer;
        public GroundType ground;
    }

    public static TerrainMap Instance { get; private set; }

    [Tooltip("The ground off the terrain, and under a layer missing from the list below.")]
    public GroundType baseGround = GroundType.Snow;

    [Tooltip("Which ground type each painted terrain layer is.")]
    public LayerGround[] layers = Array.Empty<LayerGround>();

    [Tooltip("How each ground type moves whoever stands on it. A type missing here has no effect.")]
    public GroundProps[] props = GroundProps.Defaults();

    GroundType[] cells;   // the strongest layer's type per paint texel, row by row along x
    int resolution;
    Vector3 origin;
    Vector3 size;

    void Awake()
    {
        Instance = this;
        ReadPaint();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void ReadPaint()
    {
        cells = null;
        if (!TryGetComponent(out Terrain terrain) || terrain.terrainData == null) return;

        TerrainData data = terrain.terrainData;
        TerrainLayer[] painted = data.terrainLayers;
        int count = Mathf.Min(data.alphamapLayers, painted.Length);
        if (count == 0) return;

        var types = new GroundType[count];
        for (int i = 0; i < count; i++) types[i] = TypeOf(painted[i]);

        resolution = data.alphamapResolution;
        origin = terrain.GetPosition();
        size = data.size;
        float[,,] weights = data.GetAlphamaps(0, 0, resolution, resolution);   // [z, x, layer]

        cells = new GroundType[resolution * resolution];
        for (int z = 0; z < resolution; z++)
            for (int x = 0; x < resolution; x++)
            {
                int best = 0;
                for (int i = 1; i < count; i++)
                    if (weights[z, x, i] > weights[z, x, best]) best = i;
                cells[z * resolution + x] = types[best];
            }
    }

    GroundType TypeOf(TerrainLayer layer)
    {
        foreach (LayerGround l in layers)
            if (l.layer != null && l.layer == layer) return l.ground;
        return baseGround;
    }

    // The ground at a ground point (worldX, worldZ).
    public GroundType At(Vector2 world)
    {
        if (cells == null) return baseGround;
        float u = (world.x - origin.x) / size.x, v = (world.y - origin.z) / size.z;
        if (u < 0f || u > 1f || v < 0f || v > 1f) return baseGround;
        // the terrain shader puts the first and last texel's centre on the terrain's edges
        int x = Mathf.RoundToInt(u * (resolution - 1)), z = Mathf.RoundToInt(v * (resolution - 1));
        return cells[z * resolution + x];
    }

    // World-position overload. Without it a Vector3 would silently convert to (x, y).
    public GroundType At(Vector3 worldPos) => At(worldPos.ToGround());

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
