using UnityEngine;

// A plant the player harvests with E (a Hemp Plant): it hands over one `item` and loses
// its harvestLayers (the Leafs and Snow), leaving the bare stem, until regrowTime has
// passed and they grow back. The item goes where an E pickup would (Inventory.TryTake);
// with no room for it the player fumbles it beside them (PlayerInteractor.Fumble), so a
// harvest never fails. A bare stem shows no prompt.
// 3D: the layers are the model's own renderers, found by name (a child named exactly
// the layer, or ending in "_<layer>", e.g. "HempPlant_Leafs"); hiding one turns its
// renderer off. A model with none of those layers (the Hemp Plant is one mesh) is cut
// down instead: its model is scaled to harvestedScale until it regrows.
public class Harvestable : Interactable
{
    [Tooltip("What one harvest gives.")]
    public ItemDefinition item;
    [Tooltip("The art's layers a harvest removes (Aseprite layer names).")]
    [SerializeField] string[] harvestLayers = { "Leafs", "Snow" };
    [Tooltip("Seconds after a harvest before the layers grow back.")]
    public float regrowTime = 60f;

    [Tooltip("Model scale while harvested, when the model has none of the harvest layers.")]
    [SerializeField] Vector3 harvestedScale = new Vector3(0.6f, 0.25f, 0.6f);

    Renderer[] layerRenderers;
    Transform model;
    Vector3 modelScale = Vector3.one;
    bool grown = true;
    float timer;

    public bool IsGrown => grown;

    void Awake()
    {
        var found = new System.Collections.Generic.List<Renderer>();
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            string n = r.gameObject.name;
            foreach (string layerName in harvestLayers)
                if (n == layerName || n.EndsWith("_" + layerName, System.StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(r);
                    break;
                }
        }
        layerRenderers = found.ToArray();

        ModelRig rig = GetComponent<ModelRig>();
        model = rig != null && rig.model != null ? rig.model : transform.Find("Model");
        if (model != null) modelScale = model.localScale;
    }

    void Update()
    {
        if (grown) return;
        timer += Time.deltaTime;
        if (timer >= regrowTime)
        {
            SetGrown(true);
            Regrown?.Invoke();
        }
    }

    public override bool CanInteract(PlayerController player) => grown && item != null && item.prefab != null;

    public override bool Interact(PlayerController player)
    {
        if (!CanInteract(player)) return false;

        WorldItem yield = Instantiate(item.prefab, transform.position.Flat(), Quaternion.identity).GetComponent<WorldItem>();
        bool taken = player.TryGetComponent(out Inventory inventory) && inventory.TryTake(yield);
        if (!taken && !(player.TryGetComponent(out PlayerInteractor interactor) && interactor.Fumble(yield)))
        {
            Destroy(yield.gameObject);
            return false;
        }

        SetGrown(false);
        Harvested?.Invoke();
        return true;
    }

    // For the audio layer: picked (the item went to the player or was fumbled), and
    // grown back.
    public event System.Action Harvested;
    public event System.Action Regrown;

    void SetGrown(bool value)
    {
        grown = value;
        timer = 0f;
        if (layerRenderers != null && layerRenderers.Length > 0)
        {
            foreach (Renderer layer in layerRenderers)
                if (layer != null) layer.enabled = value;
        }
        else if (model != null)
            model.localScale = value ? modelScale : Vector3.Scale(modelScale, harvestedScale);
    }
}
