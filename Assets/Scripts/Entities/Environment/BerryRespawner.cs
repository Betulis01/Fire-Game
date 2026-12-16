using UnityEngine;

// Owns a bush's berries: spawns one as a child on start, and once it's gone
// (picked up -- either destroyed via a hand-stack merge or reparented onto a
// hand) waits respawnTime before growing a new one. The bush itself never leaves
// this GameObject; only the pickupable Berries child does.
//
// 3D: the bush model carries its own berries mesh (a child named like
// "BlueBerryBush_Berries"), shown while the pickupable berries are on the bush and
// hidden once they're picked. While on the bush, the pickupable item's own renderers
// are hidden (the model's berries stand in for it); they're restored when it leaves.
public class BerryRespawner : MonoBehaviour
{
    public GameObject berriesPrefab;
    public float respawnTime = 60f;

    [Tooltip("Suffix of the model child(ren) that draw the berries on the bush.")]
    [SerializeField] string berriesMeshSuffix = "_Berries";

    GameObject current;
    Renderer[] currentRenderers;
    bool[] currentRendererStates;
    Renderer[] bushBerries;
    float timer;

    void Start()
    {
        FindBushBerries();
        SpawnBerries();
    }

    void Update()
    {
        if (current != null && current.transform.parent == transform) return;

        // the berries left the bush (picked or destroyed): bare bush, give the item its look back
        if (currentRenderers != null)
        {
            RestoreItemRenderers();
            ShowBushBerries(false);
        }

        timer += Time.deltaTime;
        if (timer < respawnTime) return;

        timer = 0f;
        SpawnBerries();
    }

    void SpawnBerries()
    {
        if (berriesPrefab == null) return;
        current = Instantiate(berriesPrefab, transform.position, Quaternion.identity, transform);

        // the bush model draws the berries while they hang on it
        if (bushBerries != null && bushBerries.Length > 0)
        {
            currentRenderers = current.GetComponentsInChildren<Renderer>(true);
            currentRendererStates = new bool[currentRenderers.Length];
            for (int i = 0; i < currentRenderers.Length; i++)
            {
                currentRendererStates[i] = currentRenderers[i].enabled;
                currentRenderers[i].enabled = false;
            }
        }
        ShowBushBerries(true);
    }

    void RestoreItemRenderers()
    {
        if (currentRenderers != null && current != null)
            for (int i = 0; i < currentRenderers.Length; i++)
                if (currentRenderers[i] != null) currentRenderers[i].enabled = currentRendererStates[i];
        currentRenderers = null;
        currentRendererStates = null;
    }

    void FindBushBerries()
    {
        var found = new System.Collections.Generic.List<Renderer>();
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            // skip any berries item already parented here
            if (current != null && r.transform.IsChildOf(current.transform)) continue;
            if (r.gameObject.name.EndsWith(berriesMeshSuffix, System.StringComparison.OrdinalIgnoreCase))
                found.Add(r);
        }
        bushBerries = found.ToArray();
    }

    void ShowBushBerries(bool on)
    {
        if (bushBerries == null) return;
        foreach (Renderer r in bushBerries)
            if (r != null) r.enabled = on;
    }
}
