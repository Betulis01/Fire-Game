using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 3D helper for PlacementGhost / DropGhost: shows a copy of an item's or structure's
// model as a translucent ghost by swapping every mesh renderer's materials for
// transparent instances (URP Lit/Unlit surface type switched to Transparent, alpha
// set on _BaseColor), with shadows off; Restore() puts the original shared materials
// and shadow modes back (a placed ghost turning into the real structure). Renderers
// that aren't meshes (particles, trails, 2D leftovers) are hidden while ghosted.
public class GhostVisual
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    readonly List<Renderer> renderers = new();
    readonly List<Material[]> originals = new();
    readonly List<ShadowCastingMode> shadowModes = new();
    readonly List<Renderer> hidden = new();
    readonly List<Material> instances = new();
    readonly List<Color> colors = new();   // each instance's own colour, for SetBlocked
    bool blocked;

    public GhostVisual(GameObject root, float alpha)
    {
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || OutlineHull.Is(r)) continue;   // the outline hides itself while the model is a ghost
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer))
            {
                if (r.enabled) { r.enabled = false; hidden.Add(r); }
                continue;
            }
            renderers.Add(r);
            originals.Add(r.sharedMaterials);
            shadowModes.Add(r.shadowCastingMode);

            Material[] mats = r.sharedMaterials;
            Material[] ghost = new Material[mats.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                ghost[i] = MakeTransparent(mats[i]);
                instances.Add(ghost[i]);
                colors.Add(ghost[i].HasProperty(BaseColorId) ? ghost[i].GetColor(BaseColorId) : Color.white);
            }
            r.sharedMaterials = ghost;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
        SetAlpha(alpha);
    }

    public void SetAlpha(float alpha)
    {
        foreach (Material m in instances)
        {
            if (m == null) continue;
            if (m.HasProperty(BaseColorId)) { Color c = m.GetColor(BaseColorId); c.a = alpha; m.SetColor(BaseColorId, c); }
            if (m.HasProperty(ColorId)) { Color c = m.GetColor(ColorId); c.a = alpha; m.SetColor(ColorId, c); }
        }
    }

    // Red while it can't go where it is.
    public void SetBlocked(bool on)
    {
        if (on == blocked) return;
        blocked = on;
        for (int i = 0; i < instances.Count; i++)
        {
            Material m = instances[i];
            if (m == null || !m.HasProperty(BaseColorId)) continue;
            Color c = on ? Color.Lerp(colors[i], new Color(1f, 0.15f, 0.1f), 0.75f) : colors[i];
            c.a = m.GetColor(BaseColorId).a;
            m.SetColor(BaseColorId, c);
        }
    }

    // Back to the original materials; the ghost instances are destroyed.
    public void Restore()
    {
        for (int i = 0; i < renderers.Count; i++)
        {
            if (renderers[i] == null) continue;
            renderers[i].sharedMaterials = originals[i];
            renderers[i].shadowCastingMode = shadowModes[i];
        }
        foreach (Renderer r in hidden)
            if (r != null) r.enabled = true;
        Dispose();
        renderers.Clear();
        originals.Clear();
        shadowModes.Clear();
        hidden.Clear();
    }

    // Destroy the transparent material instances (call when the ghost is destroyed).
    public void Dispose()
    {
        foreach (Material m in instances)
            if (m != null) Object.Destroy(m);
        instances.Clear();
        colors.Clear();
    }

    // A transparent copy of a URP Lit / Unlit (or similar) material.
    static Material MakeTransparent(Material source)
    {
        var m = new Material(source) { name = source.name + " (Ghost)" };
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);       // Transparent
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);           // Alpha
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 0f);
        m.DisableKeyword("_ALPHATEST_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetShaderPassEnabled("ShadowCaster", false);
        m.renderQueue = (int)RenderQueue.Transparent;
        return m;
    }
}
