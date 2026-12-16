using System.Collections.Generic;
using UnityEngine;

// Owns a hittable entity's highlight, which two systems want to show:
//   - melee targeting (TargetPreview): tinted primary (gold) / secondary (cyan) colour
//   - interaction focus (Highlightable): the authored interact colour
// Targeting wins; with neither, nothing shows. Highlightable routes through
// SetInteract when this is present, so the two never fight over the renderers.
// A pickup item shows PickupColor (green) for both.
//
// 3D: the target's model renderers glow in the colour -- _EmissionColor raised by
// `emission` and _BaseColor lifted toward it by `tint` -- through per-material
// MaterialPropertyBlocks (shared materials are never touched; other systems' block
// values are kept). Hidden = both back to the material's own values.
//
// Attached by the entity's Hurtbox (and Pickupable / PlayerInteractor for pickups);
// any target with a 3D model gets one.
public class TargetHighlight : MonoBehaviour
{
    // A pickup item's highlight colour; PlayerInteractor sets it from its inspector.
    public static Color PickupColor = new(0.3f, 0.9f, 0.3f, 1f);

    [Tooltip("Renderers that glow. Empty = every mesh renderer of this entity (items hanging on it excluded).")]
    [SerializeField] Renderer[] targets;
    [Tooltip("Colour shown for an interaction focus (Highlightable) without targeting.")]
    [SerializeField] Color interactColor = new(1f, 0.92f, 0.65f, 1f);
    [Tooltip("Emission strength of the highlight colour.")]
    [SerializeField] float emission = 0.45f;
    [Tooltip("How far the base colour is lifted toward the highlight colour (0..1).")]
    [Range(0f, 1f)] [SerializeField] float tint = 0.2f;
    [Tooltip("Gentle pulse of the glow (0 = steady).")]
    [Range(0f, 1f)] [SerializeField] float pulse = 0.25f;
    [SerializeField] float pulseSpeed = 5f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    MaterialPropertyBlock mpb;
    Renderer[] lit = System.Array.Empty<Renderer>();
    Color tintColor;
    bool targeted;
    bool interact;
    bool pickup;
    bool applied;

    // The target's highlight: the existing component, or a new one when the target
    // has a 3D model. Null when it has nothing to light.
    public static TargetHighlight Attach(GameObject target)
    {
        if (target == null) return null;
        if (target.TryGetComponent(out TargetHighlight existing)) return existing;
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>(true))
            if (r is MeshRenderer || r is SkinnedMeshRenderer)
                return target.AddComponent<TargetHighlight>();
        return null;
    }

    void Awake()
    {
        pickup = TryGetComponent(out Pickupable _);
        lit = Collect();
        Refresh();
    }

    Renderer[] Collect()
    {
        if (targets != null && targets.Length > 0) return System.Array.FindAll(targets, r => r != null);
        var list = new List<Renderer>();
        WorldItem own = GetComponent<WorldItem>();
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            WorldItem owner = r.GetComponentInParent<WorldItem>(true);
            if (owner != null && owner != own) continue;   // an item hanging on this (berries, a held tool)
            list.Add(r);
        }
        return list.ToArray();
    }

    // Melee targeting: show tinted as a primary / secondary target.
    public void SetTarget(Color color)
    {
        tintColor = color;
        targeted = true;
        Refresh();
    }

    public void ClearTarget()
    {
        targeted = false;
        Refresh();
    }

    // Interaction focus (Highlightable).
    public void SetInteract(bool on)
    {
        interact = on;
        Refresh();
    }

    void Refresh()
    {
        bool on = targeted || interact;
        enabled = on;
        if (on) Apply(1f);
        else if (applied) Restore();
    }

    Color Current => pickup ? PickupColor : targeted ? tintColor : interactColor;

    // Re-applied every frame while shown: other effects (hit flash, occluder fade) may
    // rewrite the blocks, and the glow pulses.
    void LateUpdate()
    {
        float k = pulse > 0f ? 1f - pulse * 0.5f * (1f + Mathf.Sin(Time.time * pulseSpeed)) : 1f;
        Apply(k);
    }

    void OnDisable()
    {
        if (applied && !(targeted || interact)) Restore();
    }

    void OnDestroy()
    {
        if (applied) Restore();
    }

    void Apply(float strength)
    {
        mpb ??= new MaterialPropertyBlock();
        Color c = Current;
        Color glow = c * (emission * strength);
        foreach (Renderer r in lit)
        {
            if (r == null) continue;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;
                r.GetPropertyBlock(mpb, i);
                if (tint > 0f)
                {
                    if (m.HasProperty(BaseColorId))
                    {
                        Color b = m.GetColor(BaseColorId);
                        Color t = Color.Lerp(b, c, tint * strength); t.a = CurrentAlpha(b);
                        mpb.SetColor(BaseColorId, t);
                    }
                    else if (m.HasProperty(ColorId))
                        mpb.SetColor(ColorId, Color.Lerp(m.GetColor(ColorId), c, tint * strength));
                }
                if (m.HasProperty(EmissionColorId))
                    mpb.SetColor(EmissionColorId, m.GetColor(EmissionColorId) + glow);
                r.SetPropertyBlock(mpb, i);
            }
        }
        applied = true;

        // keep an occluder fade's alpha (it writes _BaseColor.a on the same blocks)
        float CurrentAlpha(Color materialColor)
        {
            if (!mpb.isEmpty && mpb.HasColor(BaseColorId)) return mpb.GetColor(BaseColorId).a;
            return materialColor.a;
        }
    }

    // Back to the materials' own colours (other properties in the blocks stay).
    void Restore()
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
                if (m.HasProperty(BaseColorId) && mpb.HasColor(BaseColorId))
                {
                    Color b = m.GetColor(BaseColorId);
                    b.a = mpb.GetColor(BaseColorId).a;
                    mpb.SetColor(BaseColorId, b);
                }
                else if (m.HasProperty(ColorId) && mpb.HasColor(ColorId)) mpb.SetColor(ColorId, m.GetColor(ColorId));
                if (m.HasProperty(EmissionColorId) && mpb.HasColor(EmissionColorId))
                    mpb.SetColor(EmissionColorId, m.GetColor(EmissionColorId));
                r.SetPropertyBlock(mpb, i);
            }
        }
        applied = false;
    }
}
