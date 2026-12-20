using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Tools > Rendering > Add Outline Feature / Remove Outline Feature: adds (or removes) the
// OutlineFeature on the 3D renderer asset, wiring it the way the Inspector's "Add Renderer
// Feature" button does, so nobody has to edit the asset by hand.
public static class OutlineFeatureSetup
{
    const string RendererPath = "Assets/Settings/URP3D/UniversalRenderer_3D.asset";
    const string ShaderPath = "Assets/Shaders/ScreenOutline.shader";

    [MenuItem("Tools/Rendering/Add Outline Feature")]
    static void Add()
    {
        var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        if (data == null) { Debug.LogError($"[Outline] {RendererPath} not found."); return; }
        if (Find(data) != null) { Debug.Log("[Outline] Already added."); return; }

        var feature = ScriptableObject.CreateInstance<OutlineFeature>();
        feature.name = "Screen Outline";
        var fso = new SerializedObject(feature);
        fso.FindProperty("shader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        fso.ApplyModifiedPropertiesWithoutUndo();

        AssetDatabase.AddObjectToAsset(feature, data);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);

        var so = new SerializedObject(data);
        SerializedProperty features = so.FindProperty("m_RendererFeatures");
        SerializedProperty map = so.FindProperty("m_RendererFeatureMap");
        int n = features.arraySize;
        features.arraySize = n + 1;
        features.GetArrayElementAtIndex(n).objectReferenceValue = feature;
        map.arraySize = n + 1;
        map.GetArrayElementAtIndex(n).longValue = localId;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        Debug.Log("[Outline] Added to UniversalRenderer_3D. Tune it by selecting that asset.");
    }

    [MenuItem("Tools/Rendering/Remove Outline Feature")]
    static void Remove()
    {
        var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        OutlineFeature feature = data != null ? Find(data) : null;
        if (feature == null) return;

        var so = new SerializedObject(data);
        SerializedProperty features = so.FindProperty("m_RendererFeatures");
        SerializedProperty map = so.FindProperty("m_RendererFeatureMap");
        for (int i = features.arraySize - 1; i >= 0; i--)
            if (features.GetArrayElementAtIndex(i).objectReferenceValue == feature)
            {
                features.DeleteArrayElementAtIndex(i);   // clears the reference, then removes the slot
                if (features.arraySize > i && features.GetArrayElementAtIndex(i).objectReferenceValue == feature)
                    features.DeleteArrayElementAtIndex(i);
                map.DeleteArrayElementAtIndex(i);
            }
        so.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.RemoveObjectFromAsset(feature);
        Object.DestroyImmediate(feature, true);
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
    }

    static OutlineFeature Find(UniversalRendererData data)
    {
        foreach (var f in data.rendererFeatures)
            if (f is OutlineFeature o) return o;
        return null;
    }
}
