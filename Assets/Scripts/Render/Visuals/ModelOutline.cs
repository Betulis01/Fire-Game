using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// A black outline around one model. The model import (ModelImportRules) puts this on the
// root of every model except effects and ground tiles, so every prefab that uses a model has
// it. On Awake each mesh renderer under it gets an outline copy as a child: the same mesh
// (and bones, for a skinned one) drawn with Shaders/Resources/ModelOutline, an inverted hull a
// fixed number of pixels wide. Each frame a copy shows only while its model renderer does and
// that renderer is opaque, so hiding, fading (OccluderFade) and ghosting (GhostVisual) a model
// take its outline with it.
[DisallowMultipleComponent]
public class ModelOutline : MonoBehaviour
{
    [SerializeField] Color color = Color.black;
    [Tooltip("Line width in screen pixels.")]
    [SerializeField, Min(0f)] float width = 2f;

    static readonly int ColorId = Shader.PropertyToID("_OutlineColor");
    static readonly int WidthId = Shader.PropertyToID("_OutlineWidth");
    static readonly Dictionary<(Color, float), Material> materials = new();
    static Shader shader;

    readonly List<(Renderer source, Renderer hull)> pairs = new();

    void Awake()
    {
        Material material = MaterialFor(color, width);
        if (material == null) return;

        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || OutlineHull.Is(r)) continue;
            // a copy of a model that was already outlined brings its hull along: adopt it
            Renderer hull = ExistingHull(r.transform) ?? MakeHull(r, material);
            if (hull != null) pairs.Add((r, hull));
        }
    }

    void LateUpdate()
    {
        foreach ((Renderer source, Renderer hull) in pairs)
        {
            if (source == null || hull == null) continue;
            bool show = source.enabled && Opaque(source.sharedMaterial);
            if (hull.enabled != show) hull.enabled = show;
        }
    }

    static bool Opaque(Material m) => m != null && m.renderQueue < (int)RenderQueue.GeometryLast;

    static Renderer ExistingHull(Transform t)
    {
        for (int i = 0; i < t.childCount; i++)
        {
            Transform c = t.GetChild(i);
            if (c.GetComponent<OutlineHull>() != null && c.TryGetComponent(out Renderer r)) return r;
        }
        return null;
    }

    static Renderer MakeHull(Renderer source, Material material)
    {
        var go = new GameObject("Outline") { layer = source.gameObject.layer };
        go.transform.SetParent(source.transform, false);
        go.AddComponent<OutlineHull>();

        Renderer hull;
        int subMeshes;
        if (source is SkinnedMeshRenderer skinned)
        {
            if (skinned.sharedMesh == null) { Destroy(go); return null; }
            var s = go.AddComponent<SkinnedMeshRenderer>();
            s.sharedMesh = skinned.sharedMesh;
            s.bones = skinned.bones;
            s.rootBone = skinned.rootBone;
            s.localBounds = skinned.localBounds;
            s.updateWhenOffscreen = skinned.updateWhenOffscreen;
            s.quality = skinned.quality;
            hull = s;
            subMeshes = skinned.sharedMesh.subMeshCount;
        }
        else
        {
            MeshFilter filter = source.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) { Destroy(go); return null; }
            go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            hull = go.AddComponent<MeshRenderer>();
            subMeshes = filter.sharedMesh.subMeshCount;
        }

        var mats = new Material[Mathf.Max(1, subMeshes)];
        for (int i = 0; i < mats.Length; i++) mats[i] = material;
        hull.sharedMaterials = mats;
        hull.shadowCastingMode = ShadowCastingMode.Off;
        hull.receiveShadows = false;
        hull.lightProbeUsage = LightProbeUsage.Off;
        hull.reflectionProbeUsage = ReflectionProbeUsage.Off;
        hull.enabled = source.enabled;
        return hull;
    }

    // One shared material per colour and width, so outlines batch together.
    static Material MaterialFor(Color color, float width)
    {
        if (materials.TryGetValue((color, width), out Material m) && m != null) return m;
        if (shader == null) shader = Resources.Load<Shader>("ModelOutline");
        if (shader == null)
        {
            Debug.LogWarning("[ModelOutline] Shaders/Resources/ModelOutline.shader is missing; no outlines.");
            return null;
        }
        m = new Material(shader) { name = "Model Outline", hideFlags = HideFlags.DontSave };
        m.SetColor(ColorId, color);
        m.SetFloat(WidthId, width);
        materials[(color, width)] = m;
        return m;
    }
}
