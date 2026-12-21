using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Tools/HUD/Render Item Icons: photographs every ItemDefinition's 3D model into a
// transparent PNG (Sprites/Icons/Items) and sets it as the item's icon. Re-run after a
// model changes. Items whose prefab has no model keep the icon they have.
static class ItemIconRenderer
{
    const string Folder = "Assets/Sprites/Icons/Items";
    const int Size = 128;
    static readonly Quaternion View = Quaternion.Euler(30f, 145f, 0f);   // three-quarter, from above

    [MenuItem("Tools/HUD/Render Item Icons")]
    static void RenderAll()
    {
        int done = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:ItemDefinition"))
            if (RenderItem(AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(guid)))) done++;
        AssetDatabase.SaveAssets();
        Debug.Log($"[ItemIcons] Rendered {done} icons into {Folder}.");
    }

    // One item's icon: photographed from its prefab's model, saved as a sprite and set on the item.
    internal static bool RenderItem(ItemDefinition item)
    {
        Directory.CreateDirectory(Folder);
        Transform model = item.prefab != null ? RenderUtil.ModelOf(item.prefab) : null;
        if (model == null) { Debug.LogWarning($"[ItemIcons] {item.name}: no 3D model, icon unchanged.", item); return false; }

        string path = $"{Folder}/{item.name}.png";
        if (!Render(model.gameObject, path)) { Debug.LogWarning($"[ItemIcons] {item.name}: nothing to draw.", item); return false; }

        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();

        item.icon = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        EditorUtility.SetDirty(item);
        return true;
    }

    static bool Render(GameObject model, string path)
    {
        Scene scene = EditorSceneManager.NewPreviewScene();
        var texture = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
        var shot = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        RenderTexture previous = RenderTexture.active;
        try
        {
            GameObject copy = Object.Instantiate(model);
            SceneManager.MoveGameObjectToScene(copy, scene);
            copy.SetActive(true);

            Bounds bounds = default;
            bool any = false;
            foreach (Renderer r in RenderUtil.MeshRenderers(copy))
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!any) return false;

            // fit the frame to the bounds as the camera sees them
            float half = 0f;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                Vector3 seen = Quaternion.Inverse(View) * Vector3.Scale(bounds.extents, corner);
                half = Mathf.Max(half, Mathf.Abs(seen.x), Mathf.Abs(seen.y));
            }

            var cam = new GameObject("Camera").AddComponent<Camera>();
            SceneManager.MoveGameObjectToScene(cam.gameObject, scene);
            cam.scene = scene;
            cam.orthographic = true;
            cam.orthographicSize = half * 1.08f;
            cam.transform.SetPositionAndRotation(bounds.center - View * Vector3.forward * 10f, View);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 30f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.clear;
            cam.targetTexture = texture;

            var sun = new GameObject("Sun").AddComponent<Light>();
            SceneManager.MoveGameObjectToScene(sun.gameObject, scene);
            sun.type = LightType.Directional;
            sun.intensity = 1.4f;
            sun.transform.rotation = Quaternion.Euler(45f, 160f, 0f);

            var request = new RenderPipeline.StandardRequest { destination = texture };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else cam.Render();

            RenderTexture.active = texture;
            shot.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            File.WriteAllBytes(path, shot.EncodeToPNG());
            return true;
        }
        finally
        {
            RenderTexture.active = previous;
            EditorSceneManager.ClosePreviewScene(scene);
            texture.Release();
            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(shot);
        }
    }
}
