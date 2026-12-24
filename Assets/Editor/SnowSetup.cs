using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools/Snow: puts the reactive snow on the snow ground, or takes it off again.
// The tiles' materials are remapped on the model importer, so no tile in the scene is edited.
public static class SnowSetup
{
    const string TileModel = "Assets/Models/Environment/GroundTile_Snow/GroundTile_Snow.fbx";
    const string FarMaterial = "Assets/Settings/URP3D/M_SnowFar.mat";
    const string MaterialFolder = "Assets/Settings/URP3D/Snow";
    const string Prefix = "M_GroundTile_Snow_";

    [MenuItem("Tools/Snow/Set Up Snow")]
    public static void SetUp()
    {
        Shader snow = Shader.Find("FireGame/Snow");
        Shader stamp = Shader.Find("Hidden/FireGame/SnowStamp");
        var importer = AssetImporter.GetAtPath(TileModel) as ModelImporter;
        if (snow == null || stamp == null || importer == null)
        {
            Debug.LogError("Snow setup: missing shader or " + TileModel);
            return;
        }
        if (Object.FindAnyObjectByType<TerrainMap>() == null)
        {
            EditorUtility.DisplayDialog("Snow", "Open the game scene (Camp3D) first.", "OK");
            return;
        }

        Directory.CreateDirectory(MaterialFolder);
        AssetDatabase.Refresh();

        // the model's own materials (gone from this list once remapped)
        var originals = AssetDatabase.LoadAllAssetsAtPath(TileModel)
            .OfType<Material>().Where(m => m.name.StartsWith(Prefix)).ToArray();

        foreach (Material original in originals)
        {
            string path = $"{MaterialFolder}/{original.name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(snow);
                if (original.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", original.GetColor("_BaseColor"));
                AssetDatabase.CreateAsset(material, path);
            }
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), original.name), material);
        }
        if (originals.Length > 0) importer.SaveAndReimport();

        var far = AssetDatabase.LoadAssetAtPath<Material>(FarMaterial);
        if (far != null)
        {
            far.shader = snow;
            EditorUtility.SetDirty(far);
        }

        SnowField field = Object.FindAnyObjectByType<SnowField>();
        if (field == null)
        {
            var go = new GameObject("Snow");
            Undo.RegisterCreatedObjectUndo(go, "Set Up Snow");
            field = go.AddComponent<SnowField>();
        }
        var serialized = new SerializedObject(field);
        serialized.FindProperty("stampShader").objectReferenceValue = stamp;
        serialized.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(field.gameObject.scene);

        AssetDatabase.SaveAssets();
        Debug.Log("Snow set up. Save the scene, then press Play.");
    }

    [MenuItem("Tools/Snow/Remove Snow")]
    public static void Remove()
    {
        if (AssetImporter.GetAtPath(TileModel) is ModelImporter importer)
        {
            var mapped = importer.GetExternalObjectMap().Keys
                .Where(k => k.type == typeof(Material) && k.name.StartsWith(Prefix)).ToArray();
            foreach (var key in mapped) importer.RemoveRemap(key);
            if (mapped.Length > 0) importer.SaveAndReimport();
        }

        var far = AssetDatabase.LoadAssetAtPath<Material>(FarMaterial);
        if (far != null)
        {
            far.shader = Shader.Find("Universal Render Pipeline/Lit");
            EditorUtility.SetDirty(far);
        }

        SnowField field = Object.FindAnyObjectByType<SnowField>();
        if (field != null)
        {
            var scene = field.gameObject.scene;
            Undo.DestroyObjectImmediate(field.gameObject);
            EditorSceneManager.MarkSceneDirty(scene);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Snow removed. Save the scene.");
    }
}
