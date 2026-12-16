using UnityEngine;

// 3D: marks a piece of ground (a GroundTile_Snow / _Ice / _Grass model, a painted
// patch) as a given GroundType for TerrainMap. Needs a Collider on this object or a
// child -- best a trigger (it's found by a downward ray that includes triggers), on a
// layer in TerrainMap.groundMask. Where surfaces overlap, the highest one wins, then
// the higher priority.
[DisallowMultipleComponent]
public class GroundSurface : MonoBehaviour
{
    public GroundType ground = GroundType.Snow;

    [Tooltip("Tie-break between overlapping surfaces at the same height: higher wins.")]
    public int priority;
}
