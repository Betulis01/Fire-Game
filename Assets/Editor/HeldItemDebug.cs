using System.Text;
using UnityEditor;
using UnityEngine;

// Tools > Fire Game 3D > Debug: Log Held Items  (Play mode)
// Writes, for each hand, what the player holds or has drawn and where it actually is:
// active state, parent path, world position/scale, layer and every renderer's state.
public static class HeldItemDebug
{
    [MenuItem("Tools/Fire Game 3D/Debug: Log Held Items")]
    static void Run()
    {
        if (!Application.isPlaying) { Debug.LogWarning("[HeldItemDebug] Enter Play mode first."); return; }
        var sb = new StringBuilder("[HeldItemDebug]\n");
        foreach (Hands hands in Object.FindObjectsByType<Hands>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var loadout = hands.GetComponent<Loadout>();
            sb.AppendLine($"Hands on {hands.name}: carrying={hands.IsCarrying} activeSet={(loadout ? loadout.ActiveSet : -1)}");
            foreach (HandSide side in new[] { HandSide.Left, HandSide.Right })
            {
                Transform anchor = hands.Anchor(side);
                sb.AppendLine($" {side}: anchor={Path(anchor)} anchorScale={(anchor ? anchor.lossyScale.ToString("F3") : "-")}");
                Describe(sb, "  shown", hands.Shown(side));
                if (loadout) Describe(sb, "  drawn", loadout.Drawn(side));
            }
        }
        Debug.Log(sb.ToString());
    }

    static void Describe(StringBuilder sb, string label, GameObject go)
    {
        if (go == null) { sb.AppendLine($"{label}: none"); return; }
        Transform t = go.transform;
        sb.AppendLine($"{label}: {go.name} activeSelf={go.activeSelf} activeInHierarchy={go.activeInHierarchy} layer={LayerMask.LayerToName(go.layer)}");
        sb.AppendLine($"    parent={Path(t.parent)} pos={t.position:F3} lossyScale={t.lossyScale:F3} rot={t.rotation.eulerAngles:F0}");
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            sb.AppendLine($"    renderer {Path(r.transform)}: enabled={r.enabled} active={r.gameObject.activeInHierarchy} visible={r.isVisible} " +
                          $"layer={LayerMask.LayerToName(r.gameObject.layer)} bounds={r.bounds.center:F2}/{r.bounds.size:F2} shadowsOnly={r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly}" +
                          (r is SkinnedMeshRenderer s ? $" mesh={(s.sharedMesh ? s.sharedMesh.name : "NULL")} rootBone={Path(s.rootBone)}" : ""));
        foreach (Transform c in t) sb.AppendLine($"    child {c.name}: active={c.gameObject.activeSelf} localPos={c.localPosition:F3} localScale={c.localScale:F3}");
    }

    static string Path(Transform t)
    {
        if (t == null) return "null";
        string p = t.name;
        for (Transform x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
        return p;
    }
}
