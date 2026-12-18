using UnityEngine;

// Keeps a torch's flame upright. The flame is its own model (Models/Effects/<Torch>Flame) on
// the torch's "Fire" child: it rides the torch's "fire_anchor" bone (the tip, where the flame
// sits) but never tilts with it, so a swinging or dropped torch still burns straight up --
// no animation has to turn the flame. FireRender on the same object plays the flame's
// flicker / fuel stages.
[DefaultExecutionOrder(100)] // after HeldItemRotationFilter's LateUpdate (default order 0)
public class FireUpright : MonoBehaviour
{
    [Tooltip("Bone the flame sits on. Empty: the bone named \"fire_anchor\" in the owner's model.")]
    [SerializeField] Transform anchor;

    void Awake()
    {
        if (anchor != null) return;
        Transform model = RenderUtil.OwnModel(this);
        if (model != null) anchor = ModelRig.FindDeep(model, "fire_anchor");
    }

    void LateUpdate()
    {
        if (anchor != null) transform.position = anchor.position;
        transform.rotation = Quaternion.identity;
    }
}
