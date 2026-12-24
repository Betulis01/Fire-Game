using UnityEngine;

// A transparent preview of where a carried item is about to be thrown.
// PlayerInteractor spawns one once Q has been held past its tap time, moves it to the
// aimed landing spot each frame, and dismisses it on release (after launching the
// throw, ThrownItem).
// Purely visual: all behaviours and colliders on the clone are disabled, mirroring
// PlacementGhost, but this one is driven externally rather than reading input.
// 3D: a translucent copy of the item's model on the ground at the aim point, laid along
// the slope (GhostVisual).
public class DropGhost : MonoBehaviour
{
    GhostVisual visual;

    public static DropGhost Begin(GameObject itemPrefab)
    {
        GameObject go = Instantiate(itemPrefab);
        DropGhost ghost = go.AddComponent<DropGhost>();
        ghost.Init();
        return ghost;
    }

    void Init()
    {
        // strip everything that would make this act like a real world item
        foreach (Behaviour b in GetComponentsInChildren<Behaviour>())
            if (b != null && b != this) b.enabled = false;
        foreach (Collider c in GetComponentsInChildren<Collider>())
            if (c != null) c.enabled = false;
        foreach (Rigidbody rb in GetComponentsInChildren<Rigidbody>())
        {
            rb.isKinematic = true;
            rb.detectCollisions = false;
        }

        visual = new GhostVisual(gameObject, 0.5f);
    }

    // `worldPos`: the landing spot on the ground.
    public void MoveTo(Vector3 worldPos)
    {
        Quaternion tilt = Ground.TrySample(worldPos, out RaycastHit hit) ? Ground.Tilt(hit.normal) : Quaternion.identity;
        transform.SetPositionAndRotation(worldPos, tilt);
    }

    public void Dismiss() => Destroy(gameObject);

    void OnDestroy() => visual?.Dispose();
}
