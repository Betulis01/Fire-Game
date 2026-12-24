using UnityEngine;

// Marks a renderer as a ModelOutline copy (the black hull behind a model), so systems
// that swap or copy a model's materials (OccluderFade, GhostVisual) leave it alone.
public class OutlineHull : MonoBehaviour
{
    public static bool Is(Renderer r) => r != null && r.GetComponent<OutlineHull>() != null;
}
