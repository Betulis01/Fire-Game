using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Tools/Fire Game 3D/Set Up Occluder Fade: creates the transparent URP Lit material that
// OccluderFade swaps a prop to while the player is behind it
// (Assets/Materials/OccluderFade.mat), and assigns it to every prefab with an OccluderFade
// that has none. Without that material a prop goes shadows-only (vanishes) instead of fading.
public static class OccluderFadeSetup
{
    const string MaterialPath = "Assets/Materials/OccluderFade.mat";

    [MenuItem("Tools/Fire Game 3D/Set Up Occluder Fade")]
    static void Run()
    {
        Material fade = FadeMaterial();
        if (fade == null) return;

        int assigned = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null || asset.GetComponentInChildren<OccluderFade>(true) == null) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            bool changed = false;
            foreach (OccluderFade f in root.GetComponentsInChildren<OccluderFade>(true))
            {
                var so = new SerializedObject(f);
                SerializedProperty prop = so.FindProperty("fadeMaterial");
                if (prop.objectReferenceValue != null) continue;
                prop.objectReferenceValue = fade;
                so.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
                assigned++;
            }
            if (changed) PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[OccluderFadeSetup] Fade material assigned to {assigned} occluder(s) ({MaterialPath}).");
    }

    // A URP Lit material set to Transparent / Alpha blending.
    static Material FadeMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (m != null) return m;

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null)
        {
            Debug.LogError("[OccluderFadeSetup] URP Lit shader not found.");
            return null;
        }
        if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");

        m = new Material(lit) { name = "OccluderFade" };
        m.SetFloat("_Surface", 1f);   // Transparent
        m.SetFloat("_Blend", 0f);     // Alpha
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Smoothness", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(m, MaterialPath);
        return m;
    }
}
