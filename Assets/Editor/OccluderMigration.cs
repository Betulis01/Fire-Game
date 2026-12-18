using UnityEditor;
using UnityEngine;

// Tools/Fire Game 3D/Migrate Occluders to Mesh Shape (one-off): the old 2D setup put
// OccluderFade on an "Occluder" child with a hand-sized trigger box. Now the prop fades by
// its own mesh, so this moves each OccluderFade (with its settings) onto the prefab root and
// deletes the old child and its box.
public static class OccluderMigration
{
    [MenuItem("Tools/Fire Game 3D/Migrate Occluders to Mesh Shape")]
    static void Run()
    {
        int moved = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null || asset.GetComponentInChildren<OccluderFade>(true) == null) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            bool changed = false;
            foreach (OccluderFade old in root.GetComponentsInChildren<OccluderFade>(true))
            {
                if (old.gameObject == root) continue;   // already on the prop
                GameObject child = old.gameObject;
                OccluderFade fresh = root.GetComponent<OccluderFade>();
                if (fresh == null) fresh = root.AddComponent<OccluderFade>();   // (no ?? on Unity objects)
                EditorUtility.CopySerialized(old, fresh);
                Object.DestroyImmediate(child);         // the Occluder child, its box and old component
                changed = true;
                moved++;
            }
            if (changed) PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[OccluderMigration] Moved {moved} occluder(s) onto their props and removed the old Occluder children.");
    }
}
