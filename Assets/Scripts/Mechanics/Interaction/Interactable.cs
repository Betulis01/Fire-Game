using UnityEngine;

// Base for anything the player can interact with by pressing E.
// Add a subclass + an "InteractZone" child (a trigger Collider on the Interactable
// layer) to an object to make it interactable; PlayerInteractor finds it, shows the
// prompt, and routes the E press here. 3D: range is ground distance (the zone's
// footprint on XZ); the prompt floats promptYOffset above the anchor (world up).
public abstract class Interactable : MonoBehaviour
{
    // how high above the anchor the "E" prompt floats, in world units (world Y)
    public float promptYOffset = 0.5f;

    [Tooltip("Text shown next to the interact icon. Leave blank for no label.")]
    public string promptText = "";

    // where the prompt sits; override if the "E" should hover over a child object
    public virtual Transform PromptAnchor => transform;

    // world position the prompt should be drawn at
    public Vector3 PromptPosition => PromptAnchor.position + Vector3.up * promptYOffset;

    // false hides the prompt and blocks interaction (e.g. an item already held)
    public virtual bool CanInteract(PlayerController player) => true;

    // what happens when interacted with. Returns true if the press was consumed
    // (e.g. an item was picked up or stacked).
    public abstract bool Interact(PlayerController player);
}
