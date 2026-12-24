using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Tools/World/Snap ...: puts placed objects back onto the terrain after sculpting it. Run it as
// often as you like; Ctrl+Z undoes it.
//   - trees, ore, plants, stations, creatures: pivot on the ground, upright, rotation kept
//   - tools lying about: their lowest point on the ground, rotation kept
//   - other items (logs, sticks, stones): on the ground and laid along the slope
// "All Objects" takes every prefab in the open scene, also inside plain grouping objects;
// the terrain, lights, cameras and UI are left alone.
public static class SnapToGround
{
    [MenuItem("Tools/World/Snap All Objects To Ground")]
    static void SnapAll()
    {
        var found = new List<GameObject>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Collect(root, found);
        Snap(found);
    }

    [MenuItem("Tools/World/Snap Selection To Ground")]
    static void SnapSelection()
    {
        var found = new List<GameObject>();
        foreach (Transform t in Selection.GetTransforms(SelectionMode.TopLevel | SelectionMode.ExcludePrefab)) Collect(t.gameObject, found);
        Snap(found);
    }

    [MenuItem("Tools/World/Snap Selection To Ground", true)]
    static bool HasSelection() => Selection.activeTransform != null;

    static void Collect(GameObject go, List<GameObject> into)
    {
        if (go.transform is RectTransform || go.TryGetComponent(out Terrain _)) return;
        if (PrefabUtility.IsAnyPrefabInstanceRoot(go))
        {
            into.Add(go);
            return;
        }
        foreach (Transform child in go.transform) Collect(child.gameObject, into);
    }

    static void Snap(List<GameObject> objects)
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Snap To Ground: leave Play mode first."); return; }
        Physics.SyncTransforms();

        int moved = 0, missed = 0;
        foreach (GameObject go in objects)
        {
            Transform t = go.transform;
            if (!Ground.TrySample(t.position, out RaycastHit hit)) { missed++; continue; }

            Vector3 position = t.position;
            Quaternion rotation = t.rotation;
            Undo.RecordObject(t, "Snap To Ground");
            if (!go.TryGetComponent(out WorldItem _)) t.position = hit.point;
            else if (go.TryGetComponent(out Tool _)) t.position += Vector3.up * (hit.point.y - WorldItem.LowestPoint(go));
            else
            {
                // turn its own up onto the slope's, unless it was laid some special way by hand
                if (Vector3.Angle(t.up, Vector3.up) < 50f) t.rotation = Quaternion.FromToRotation(t.up, hit.normal) * t.rotation;
                t.position = hit.point;
            }

            if ((t.position - position).sqrMagnitude < 1e-8f && Quaternion.Angle(t.rotation, rotation) < 0.05f) continue;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            moved++;
        }

        if (moved > 0) EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log($"Snap To Ground: moved {moved} of {objects.Count} objects." + (missed > 0 ? $" {missed} have no ground under them." : ""));
    }
}
