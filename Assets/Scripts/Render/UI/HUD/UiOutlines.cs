using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Gives every UI element and text under a root a black outline (HudRoot runs it over
// the whole canvas once, inactive panels and clone templates included, so clones
// carry it too). Rectangular frames and bars get four black strips just outside their
// rect (a shadow-copy outline would darken their translucent fills); shaped art (icons,
// glyphs, the warmth ring) gets UI Outline; text gets an outlined copy of its material.
public static class UiOutlines
{
    const float Width = 1.5f;   // reference pixels

    static readonly Dictionary<Material, Material> outlined = new();
    static readonly string[] Shaped = { "icon_", "slot_icon_", "key_", "hint_", "ring_back", "station_connector" };
    // drawn inside another element and switched on and off by their scripts
    static readonly string[] Overlays = { "Cooldown", "Armed", "Meter Fill", "Meter Frame" };

    public static void Apply(Transform root)
    {
        foreach (Graphic g in root.GetComponentsInChildren<Graphic>(true))
        {
            if (g is TMP_Text text) Text(text);
            else if (g is Text || g is RawImage) Effect(g);
            else if (g is Image image) Picture(image);
        }
    }

    public static void Text(TMP_Text text)
    {
        Material source = text.fontSharedMaterial;
        if (source == null || outlined.ContainsValue(source)) return;
        if (!outlined.TryGetValue(source, out Material material) || material == null)
        {
            material = new Material(source) { name = source.name + " (Outline)" };
            material.EnableKeyword("OUTLINE_ON");
            material.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.25f);
            material.SetFloat(ShaderUtilities.ID_FaceDilate, 0.25f);   // the outline grows outward, not into the letters
            outlined[source] = material;
        }
        text.fontSharedMaterial = material;
        text.UpdateMeshPadding();
    }

    static void Picture(Image image)
    {
        if (System.Array.IndexOf(Overlays, image.name) >= 0 || image.name == "Border") return;
        // the warmth ring's thermometer and trend arrows are drawn clean, with no black outline
        if (image.name.StartsWith("Thermometer") || image.name.StartsWith("Trend Arrow")) return;
        // full-screen backdrops have no edge to outline, and click catchers aren't seen
        RectTransform rt = image.rectTransform;
        if (rt.anchorMin == Vector2.zero && rt.anchorMax == Vector2.one) return;
        if (image.color.a <= 0f) return;
        Sprite sprite = image.sprite;
        if (sprite == null)
        {
            if (image.name is "Icon" or "Drag Icon") Effect(image);   // item icons, set at runtime
            else Border(image);
            return;
        }
        foreach (string prefix in Shaped)
            if (sprite.name.StartsWith(prefix)) { Effect(image); return; }
        if (image.type != Image.Type.Filled) Border(image);
    }

    static void Effect(Graphic g)
    {
        if (g.TryGetComponent(out Outline _)) return;
        var outline = g.gameObject.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(Width, -Width);
    }

    // Four strips just outside the rect, stretching with it.
    static void Border(Image image)
    {
        if (image.transform.Find("Border") != null) return;
        var border = (RectTransform)new GameObject("Border", typeof(RectTransform), typeof(LayoutElement)).transform;
        border.GetComponent<LayoutElement>().ignoreLayout = true;
        border.SetParent(image.transform, false);
        border.SetAsFirstSibling();
        border.anchorMin = Vector2.zero;
        border.anchorMax = Vector2.one;
        border.offsetMin = border.offsetMax = Vector2.zero;

        Strip(border, new Vector2(0, 1), new Vector2(1, 1), new Vector2(-Width, 0), new Vector2(Width, Width));
        Strip(border, new Vector2(0, 0), new Vector2(1, 0), new Vector2(-Width, -Width), new Vector2(Width, 0));
        Strip(border, new Vector2(0, 0), new Vector2(0, 1), new Vector2(-Width, 0), new Vector2(0, 0));
        Strip(border, new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 0), new Vector2(Width, 0));
    }

    static void Strip(Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        var strip = new GameObject("Border", typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)strip.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        var image = strip.GetComponent<Image>();
        image.color = Color.black;
        image.raycastTarget = false;
    }
}
