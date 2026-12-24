using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Fades a tall prop (tree, ore, furnace) while it hides the player from the camera.
// Lives on the prop itself. On Awake it builds an invisible copy of the prop's own shape:
// a MeshCollider per model mesh, on the Occluder layer, which collides with nothing (so it
// never touches movement or combat) but can be hit by rays. The player's OcclusionProbe
// casts the camera's line of sight to the player's body every frame; whatever prop's shape
// it passes through gets Hide() and fades, so a prop fades exactly when its mesh covers the
// player -- not merely because the player is near it or beside its branches.
//
// 3D fade: with a fadeMaterial (a transparent URP Lit material), the prop's renderers swap
// to it while faded, each slot keeping its colour, texture and shine through a
// MaterialPropertyBlock and taking the current alpha; the originals come back once fully
// visible again. Without one, a faded prop switches to shadows-only (the tree vanishes but
// its shadow stays). The component sleeps (disabled) once the fade settles.
public class OccluderFade : MonoBehaviour
{
    public const string LayerName = "Occluder";

    [Tooltip("Alpha while the player is behind the prop.")]
    [Range(0f, 1f)]
    [SerializeField] float fadedAlpha = 0.45f;

    [Tooltip("Alpha change per second.")]
    [SerializeField] float fadeSpeed = 4f;

    [Header("3D")]
    [Tooltip("Transparent material used while faded. Empty = shadows-only instead of a fade.")]
    [SerializeField] Material fadeMaterial;

    [Tooltip("Renderers to fade (their meshes are also the prop's shape). Empty = every mesh renderer of this prop.")]
    [SerializeField] Renderer[] targets;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
    static readonly int MetallicId = Shader.PropertyToID("_Metallic");

    // shape collider -> its prop, for the probe's ray hits
    static readonly Dictionary<Collider, OccluderFade> byShape = new();

    float alpha = 1f;
    int hiddenFrame = -10;
    bool swapped;
    Material[][] originals;
    ShadowCastingMode[] originalShadows;
    readonly List<Collider> shapes = new();
    MaterialPropertyBlock mpb;

    // The prop whose shape this collider belongs to, if any.
    public static OccluderFade Of(Collider c) => c != null && byShape.TryGetValue(c, out OccluderFade f) ? f : null;

    // The player is hidden behind this prop this frame (called by OcclusionProbe).
    public void Hide()
    {
        hiddenFrame = Time.frameCount;
        enabled = true;
    }

    void Awake()
    {
        if (targets == null || targets.Length == 0)
        {
            var list = new List<Renderer>();
            WorldItem own = GetComponent<WorldItem>();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || OutlineHull.Is(r)) continue;
                WorldItem owner = r.GetComponentInParent<WorldItem>(true);
                if (owner != null && owner != own) continue;   // an item lying in/under the prop
                list.Add(r);
            }
            targets = list.ToArray();
        }
        targets = System.Array.FindAll(targets, r => r != null);
        originals = new Material[targets.Length][];
        originalShadows = new ShadowCastingMode[targets.Length];
        for (int i = 0; i < targets.Length; i++)
        {
            originals[i] = targets[i].sharedMaterials;
            originalShadows[i] = targets[i].shadowCastingMode;
        }
        BuildShape();
        enabled = false;
    }

    void OnDestroy()
    {
        foreach (Collider c in shapes) if (c != null) byShape.Remove(c);
        if (swapped) Swap(false);
    }

    // An invisible MeshCollider copy of each target mesh, on the Occluder layer.
    void BuildShape()
    {
        int layer = LayerMask.NameToLayer(LayerName);
        if (layer < 0)
        {
            Debug.LogWarning($"[OccluderFade] No '{LayerName}' layer; {name} can't fade.", this);
            return;
        }
        foreach (Renderer r in targets)
        {
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
            {
                mesh = new Mesh { name = smr.sharedMesh.name + " (occluder)" };
                smr.BakeMesh(mesh, true);   // its current (rest) pose, in the renderer's space
            }
            else if (r.TryGetComponent(out MeshFilter mf)) mesh = mf.sharedMesh;
            if (mesh == null) continue;

            var go = new GameObject("Occluder Shape") { layer = layer };
            go.transform.SetParent(r.transform, false);
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            shapes.Add(mc);
            byShape[mc] = this;
        }
    }

    void Update()
    {
        bool behind = Time.frameCount - hiddenFrame <= 1;   // hidden this frame or the last
        float target = behind ? fadedAlpha : 1f;
        alpha = Mathf.MoveTowards(alpha, target, fadeSpeed * Time.deltaTime);
        Apply();

        if (!behind && alpha == target) enabled = false;
    }

    void Apply()
    {
        bool faded = alpha < 0.999f;
        if (fadeMaterial == null)
        {
            // shadows-only once it's mostly faded
            bool hide = alpha <= fadedAlpha + 0.5f * (1f - fadedAlpha);
            for (int i = 0; i < targets.Length; i++)
                if (targets[i] != null)
                    targets[i].shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : originalShadows[i];
            return;
        }

        if (faded && !swapped) Swap(true);
        else if (!faded && swapped) Swap(false);
        if (!swapped) return;

        mpb ??= new MaterialPropertyBlock();
        for (int i = 0; i < targets.Length; i++)
        {
            Renderer r = targets[i];
            if (r == null) continue;
            Material[] src = originals[i];
            for (int s = 0; s < src.Length; s++)
            {
                Material m = src[s];
                if (m == null) continue;
                r.GetPropertyBlock(mpb, s);
                Color c = m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.white;
                if (mpb.HasColor(BaseColorId))   // keep another effect's tint (TargetHighlight)
                {
                    Color cur = mpb.GetColor(BaseColorId);
                    c = new Color(cur.r, cur.g, cur.b, c.a);
                }
                c.a *= alpha;
                mpb.SetColor(BaseColorId, c);
                Texture tex = m.HasProperty(BaseMapId) ? m.GetTexture(BaseMapId) : null;
                if (tex != null) mpb.SetTexture(BaseMapId, tex);
                if (m.HasProperty(EmissionColorId) && !mpb.HasColor(EmissionColorId))
                    mpb.SetColor(EmissionColorId, m.GetColor(EmissionColorId));
                // same shine as the original, so only the opacity changes
                if (m.HasProperty(SmoothnessId)) mpb.SetFloat(SmoothnessId, m.GetFloat(SmoothnessId));
                if (m.HasProperty(MetallicId)) mpb.SetFloat(MetallicId, m.GetFloat(MetallicId));
                r.SetPropertyBlock(mpb, s);
            }
        }
    }

    void Swap(bool toFade)
    {
        swapped = toFade;
        mpb ??= new MaterialPropertyBlock();
        for (int i = 0; i < targets.Length; i++)
        {
            Renderer r = targets[i];
            if (r == null) continue;
            if (toFade)
            {
                var mats = new Material[originals[i].Length];
                for (int s = 0; s < mats.Length; s++) mats[s] = fadeMaterial;
                r.sharedMaterials = mats;
            }
            else
            {
                r.sharedMaterials = originals[i];
                // back to the material's own colour / texture (other properties stay)
                for (int s = 0; s < originals[i].Length; s++)
                {
                    Material m = originals[i][s];
                    if (m == null) continue;
                    r.GetPropertyBlock(mpb, s);
                    if (mpb.isEmpty) continue;
                    if (mpb.HasColor(BaseColorId) && m.HasProperty(BaseColorId))
                    {
                        Color cur = mpb.GetColor(BaseColorId);
                        Color own = m.GetColor(BaseColorId);
                        mpb.SetColor(BaseColorId, new Color(cur.r, cur.g, cur.b, own.a));
                    }
                    Texture tex = m.HasProperty(BaseMapId) ? m.GetTexture(BaseMapId) : null;
                    if (tex != null) mpb.SetTexture(BaseMapId, tex);
                    r.SetPropertyBlock(mpb, s);
                }
            }
        }
    }

}
