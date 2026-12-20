using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The player model in the Character window. Mirrors the player's body sprite and every
// worn-gear layer (PaperDoll's Gear_* renderers) onto a stack of UI images, so the doll
// shows what the player is actually wearing, in the pose the body is in right now. Each
// layer is drawn at a whole-number scale with the sprite's own pivot on this rect's
// anchor, which keeps every layer aligned the way they are in the world (they share the
// Aseprite canvas pivot). Only runs while the window is open (the window is inactive
// otherwise), so there is no cost while playing.
public class PlayerModelUI : MonoBehaviour
{
    [SerializeField] HudRoot root;
    [SerializeField, Min(1)] int scale = 4;
    [Tooltip("Where the sprite pivot (the feet) sits, as a fraction of this rect.")]
    [SerializeField] Vector2 anchor = new(0.5f, 0.2f);

    class Layer
    {
        public SpriteRenderer source;
        public Image image;
    }

    readonly List<Layer> layers = new();
    GameObject boundPlayer;

    void OnEnable() => Rebuild();

    void Rebuild()
    {
        foreach (Layer l in layers)
            if (l.image != null) Destroy(l.image.gameObject);
        layers.Clear();

        boundPlayer = root != null ? root.Player : null;
        if (boundPlayer == null) return;

        // the body itself, then each worn-gear layer PaperDoll created under it
        var sources = new List<SpriteRenderer>();
        SpriteRenderer body = boundPlayer.GetComponent<SpriteRenderer>();
        if (body != null) sources.Add(body);
        foreach (SpriteRenderer sr in boundPlayer.GetComponentsInChildren<SpriteRenderer>(true))
            if (sr != body && sr.name.StartsWith("Gear_")) sources.Add(sr);

        foreach (SpriteRenderer sr in sources)
        {
            var go = new GameObject(sr.name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            layers.Add(new Layer { source = sr, image = img });
        }
        Refresh();
    }

    void LateUpdate()
    {
        if (root != null && root.Player != boundPlayer) Rebuild();
        else Refresh();
    }

    void Refresh()
    {
        var rect = (RectTransform)transform;
        Vector2 origin = new(rect.rect.width * anchor.x, rect.rect.height * anchor.y);

        // draw order follows the sources' sorting orders (body at the bottom)
        layers.Sort((a, b) => a.source.sortingOrder.CompareTo(b.source.sortingOrder));
        for (int i = 0; i < layers.Count; i++)
        {
            Layer l = layers[i];
            Sprite s = l.source != null && l.source.enabled ? l.source.sprite : null;
            l.image.enabled = s != null;
            if (s == null) continue;

            l.image.sprite = s;
            l.image.transform.SetSiblingIndex(i);
            var rt = l.image.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(s.pivot.x / s.rect.width, s.pivot.y / s.rect.height);
            rt.sizeDelta = s.rect.size * scale;
            rt.anchoredPosition = origin;
            rt.localScale = new Vector3(l.source.flipX ? -1f : 1f, 1f, 1f);
        }
    }
}
