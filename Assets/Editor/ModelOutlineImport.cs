using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Outlines for every model under Assets/Models (but effects and ground tiles), at import:
//  - each mesh's smoothed normal (the average over every vertex at the same position) is baked
//    into its tangents, which the outline shader pushes the hull out along, so a hard edge
//    doesn't split the outline open (the models use no normal maps, so the tangents are free;
//    a skinned mesh's tangents bend with its bones)
//  - the model's root gets a ModelOutline, so every prefab that uses the model is outlined
// Bump GetVersion after changing this to reimport the models.
sealed class ModelOutlineImport : AssetPostprocessor
{
    const string Root = "Assets/Models/";

    public override uint GetVersion() => 1;

    // Run after the model import rules, which configure the same models.
    public override int GetPostprocessOrder() => 100;

    static bool Outlined(string path)
    {
        if (!path.StartsWith(Root) || !path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (path.StartsWith(Root + "Effects/")) return false;
        return !System.IO.Path.GetFileName(path).StartsWith("GroundTile_");
    }

    void OnPostprocessModel(GameObject root)
    {
        if (!Outlined(assetPath)) return;

        var done = new HashSet<Mesh>();
        foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>(true)) Bake(f.sharedMesh, done);
        foreach (SkinnedMeshRenderer s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Bake(s.sharedMesh, done);

        if (root.GetComponent<ModelOutline>() == null) root.AddComponent<ModelOutline>();
    }

    static void Bake(Mesh mesh, HashSet<Mesh> done)
    {
        if (mesh == null || !done.Add(mesh)) return;
        Vector3[] vertices = mesh.vertices;
        Vector3[] normals = mesh.normals;
        if (normals == null || normals.Length != vertices.Length) return;

        var sums = new Dictionary<Vector3Int, Vector3>();
        var keys = new Vector3Int[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 v = vertices[i] * 10000f;   // 0.1 mm: vertices this close are one corner
            keys[i] = new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z));
            sums.TryGetValue(keys[i], out Vector3 sum);
            sums[keys[i]] = sum + normals[i];
        }

        var tangents = new Vector4[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 n = sums[keys[i]];
            n = n.sqrMagnitude > 1e-8f ? n.normalized : normals[i];
            tangents[i] = new Vector4(n.x, n.y, n.z, 1f);
        }
        mesh.tangents = tangents;
    }
}
