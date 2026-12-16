using UnityEngine;

// Shows one random variant of a prop's / item's model and keeps it. 3D: when the
// model holds several variant meshes as children named "..._A", "..._B", ... (or
// "Variant..."), one is kept and the others are hidden; with a single mesh, the
// variation is a random yaw and slight size change (PropArt does it, or this when
// the prop's PropArt has random yaw off). Picked once, so the look survives the item
// being stowed and dropped again.
[RequireComponent(typeof(PropArt))]
public class RandomVariant : MonoBehaviour
{
    bool picked;

    void Start()
    {
        if (picked) return;
        picked = true;

        Transform model = RenderUtil.ModelOf(gameObject);
        if (model == null) return;

        var variants = new System.Collections.Generic.List<GameObject>();
        foreach (Transform c in model.GetComponentsInChildren<Transform>(true))
        {
            if (c == model || c.GetComponent<Renderer>() == null) continue;
            string n = c.name;
            int u = n.LastIndexOf('_');
            bool suffixed = u >= 0 && n.Length - u == 2 && char.IsUpper(n[n.Length - 1]);
            if (suffixed || n.StartsWith("Variant")) variants.Add(c.gameObject);
        }
        if (variants.Count < 2) return;

        int keep = Random.Range(0, variants.Count);
        for (int i = 0; i < variants.Count; i++) variants[i].SetActive(i == keep);
    }
}
