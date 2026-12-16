using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Fades a tall prop (tree, ore, furnace) while the player is hidden behind it.
// Lives on the prop's "Occluder" child: trigger collider(s) on the Occluder layer
// covering the ground area behind the prop where it can hide the player (from the
// camera's view, i.e. toward +Z), which collides only with the player's
// OcclusionProbe. Overlap alone isn't enough -- the prop fades only while the
// camera's line of sight to the probe actually passes through the prop's model
// (its renderers' bounds), so walking in front of a trunk never fades it.
//
// 3D fade: with a fadeMaterial (a transparent URP Lit material), the prop's
// renderers swap to it while faded, each slot keeping its colour and texture through
// a MaterialPropertyBlock and taking the current alpha; the originals come back
// once fully visible again. Without one, a faded prop switches to shadows-only
// (the tree vanishes but its shadow stays). The component sleeps (disabled) once
// the fade settles with no probe inside; trigger callbacks still wake it.
[RequireComponent(typeof(Collider))]
public class OccluderFade : MonoBehaviour
{
    [Tooltip("Alpha while the player is behind the prop.")]
    [Range(0f, 1f)]
    [SerializeField] float fadedAlpha = 0.45f;

    [Tooltip("Alpha change per second.")]
    [SerializeField] float fadeSpeed = 4f;

    [Header("3D")]
    [Tooltip("Transparent material used while faded. Empty = shadows-only instead of a fade.")]
    [SerializeField] Material fadeMaterial;

    [Tooltip("Renderers to fade. Empty = every mesh renderer of the parent prop.")]
    [SerializeField] Renderer[] targets;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    readonly List<OcclusionProbe> probes = new();
    float alpha = 1f;
    bool swapped;
    Material[][] originals;
    ShadowCastingMode[] originalShadows;
    Bounds propBounds;
    MaterialPropertyBlock mpb;
    Camera cam;

    void Awake()
    {
        Transform prop = transform.parent != null ? transform.parent : transform;
        if (targets == null || targets.Length == 0)
        {
            var list = new List<Renderer>();
            WorldItem own = prop.GetComponent<WorldItem>();
            foreach (Renderer r in prop.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                WorldItem owner = r.GetComponentInParent<WorldItem>(true);
                if (owner != null && owner != own) continue;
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
        enabled = false;
    }

    void OnTriggerEnter(Collider other)
    {
        if (!other.TryGetComponent(out OcclusionProbe probe)) return;
        probes.Add(probe);
        enabled = true;
    }

    void OnTriggerExit(Collider other)
    {
        if (!other.TryGetComponent(out OcclusionProbe probe)) return;
        probes.Remove(probe);
        enabled = true;   // fade back in
    }

    void Update()
    {
        probes.RemoveAll(p => p == null);

        bool behind = false;
        if (probes.Count > 0)
        {
            RecomputeBounds();
            foreach (OcclusionProbe p in probes)
                if (p.isActiveAndEnabled && IsHidden(p)) { behind = true; break; }
        }

        float target = behind ? fadedAlpha : 1f;
        alpha = Mathf.MoveTowards(alpha, target, fadeSpeed * Time.deltaTime);
        Apply();

        if (probes.Count == 0 && alpha == target) enabled = false;
    }

    void RecomputeBounds()
    {
        bool any = false;
        foreach (Renderer r in targets)
        {
            if (r == null || !r.enabled) continue;
            if (!any) { propBounds = r.bounds; any = true; }
            else propBounds.Encapsulate(r.bounds);
        }
        if (!any) propBounds = new Bounds(transform.position, Vector3.zero);
    }

    // Whether the prop's model sits between the camera and the probe.
    bool IsHidden(OcclusionProbe p)
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return false;
        Vector3 eye = cam.transform.position;
        return Blocks(eye, p.Point) || Blocks(eye, p.Top);
    }

    bool Blocks(Vector3 eye, Vector3 point)
    {
        Vector3 d = point - eye;
        float dist = d.magnitude;
        if (dist < 1e-4f) return false;
        // the player must be farther from the camera than the prop's front
        if (!propBounds.IntersectRay(new Ray(eye, d / dist), out float hit)) return false;
        return hit < dist - 0.05f;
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

    void OnDestroy()
    {
        if (swapped) Swap(false);
    }
}
