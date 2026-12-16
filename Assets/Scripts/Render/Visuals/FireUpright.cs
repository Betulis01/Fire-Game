using UnityEngine;

// A separate flame object on a held torch must never tilt: the torch itself has a
// Tool component, so HeldItemRotationFilter lets it follow the grip's swing/sway.
// This cancels that inherited rotation every frame so the flame (or its light)
// stays upright while still following the torch's position. (The 3D torch models
// carry their flame in the mesh, so most 3D torches don't need this.)
[DefaultExecutionOrder(100)] // after HeldItemRotationFilter's LateUpdate (default order 0)
public class FireUpright : MonoBehaviour
{
    void LateUpdate()
    {
        transform.rotation = Quaternion.identity;
    }
}
