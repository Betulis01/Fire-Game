using System.Collections.Generic;
using UnityEngine;

// Lights up an object while the player is focused on it. PlayerInteractor toggles it
// for whatever is showing an interact prompt (E + Q alike).
//
// 3D: instead of a hand-drawn outline sprite, the object's model renderers are lifted
// toward highlightColor (_BaseColor) and glow (_EmissionColor) through per-material
// MaterialPropertyBlocks, so shared materials are never touched.
[DisallowMultipleComponent]
public class Highlightable : MonoBehaviour
{
    [Header("Highlight")]
    [Tooltip("Colour the model is lifted toward and glows in while focused.")]
    [SerializeField] Color highlightColor = new(1f, 0.92f, 0.65f, 1f);
    [Tooltip("How far the base colour is lifted toward highlightColor (0..1).")]
    [Range(0f, 1f)] [SerializeField] float tintAmount = 0.25f;
    [Tooltip("Emission strength while focused (needs the material's emission enabled).")]
    [SerializeField] float emissionIntensity = 0.35f;
    [Tooltip("Renderers to light. Empty = every mesh renderer under this object (nested items excluded).")]
    [SerializeField] Renderer[] targets;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    MaterialPropertyBlock mpb;
    readonly List<Renderer> lit = new();
    bool on;

    public bool IsOn => on;

    void Awake() => Set(false);

    public void Set(bool value)
    {
        // A hittable entity shares its highlight with melee targeting; TargetHighlight
        // owns the look and decides which wins.
        if (TryGetComponent(out TargetHighlight shared))
        {
            shared.SetInteract(value);
            return;
        }

        if (value == on && (value || lit.Count == 0)) return;
        on = value;
        if (value) Apply();
        else Clear();
    }

    void OnDisable()
    {
        if (on) { Clear(); on = false; }
    }

    IEnumerable<Renderer> Targets()
    {
        if (targets != null && targets.Length > 0)
        {
            foreach (Renderer r in targets) if (r != null) yield return r;
            yield break;
        }
        WorldItem own = GetComponent<WorldItem>();
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            // an item hanging on this object (berries on a bush) isn't part of it
            WorldItem owner = r.GetComponentInParent<WorldItem>();
            if (owner != null && owner != own) continue;
            yield return r;
        }
    }

    void Apply()
    {
        mpb ??= new MaterialPropertyBlock();
        Clear();
        Color glow = highlightColor * emissionIntensity;
        foreach (Renderer r in Targets())
        {
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;
                r.GetPropertyBlock(mpb, i);
                if (m.HasProperty(BaseColorId))
                    mpb.SetColor(BaseColorId, Color.Lerp(m.GetColor(BaseColorId), highlightColor, tintAmount));
                else if (m.HasProperty(ColorId))
                    mpb.SetColor(ColorId, Color.Lerp(m.GetColor(ColorId), highlightColor, tintAmount));
                if (m.HasProperty(EmissionColorId))
                    mpb.SetColor(EmissionColorId, m.GetColor(EmissionColorId) + glow);
                r.SetPropertyBlock(mpb, i);
            }
            lit.Add(r);
        }
    }

    void Clear()
    {
        mpb ??= new MaterialPropertyBlock();
        foreach (Renderer r in lit)
        {
            if (r == null) continue;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;
                r.GetPropertyBlock(mpb, i);
                if (mpb.isEmpty) continue;
                // Restore only what the highlight changed, so other systems' overrides (hit flash) survive.
                if (m.HasProperty(BaseColorId)) mpb.SetColor(BaseColorId, m.GetColor(BaseColorId));
                else if (m.HasProperty(ColorId)) mpb.SetColor(ColorId, m.GetColor(ColorId));
                if (m.HasProperty(EmissionColorId)) mpb.SetColor(EmissionColorId, m.GetColor(EmissionColorId));
                r.SetPropertyBlock(mpb, i);
            }
        }
        lit.Clear();
    }
}
