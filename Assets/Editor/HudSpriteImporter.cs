using UnityEditor;
using UnityEngine;

// Import rule for the generated HUD sprites (Tools/gen_hud_sprites.py writes them
// into Sprites/UI/HUD/Generated): single sprites at the canvas's reference PPU,
// point-filtered and uncompressed so every mockup pixel lands 1:1 on screen.
class HudSpriteImporter : AssetPostprocessor
{
    public const string Folder = "Assets/Sprites/UI/HUD/Generated/";

    // Frames that may be stretched (Image.Type.Sliced) get their border width as a
    // 9-slice border, so the edges stay exactly 2px at any size.
    static readonly string[] SlicedFrames = { "subtab_selected", "subtab_unselected", "tooltip_frame", "bar_health_frame" };
    const int FrameBorder = 2;

    // bump to reimport everything in Folder after changing the rules below
    public override uint GetVersion() => 6;

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Folder)) return;

        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spritePixelsPerUnit = 16;   // = the Screen Space Canvas's reference PPU
        ti.filterMode = FilterMode.Point;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp;

        var settings = new TextureImporterSettings();
        ti.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        settings.spriteBorder = System.Array.IndexOf(SlicedFrames, name) >= 0 ? Vector4.one * FrameBorder : Vector4.zero;
        ti.SetTextureSettings(settings);

        // the slot silhouettes are smooth art drawn large and shown small
        if (name.StartsWith("slot_icon_"))
        {
            ti.filterMode = FilterMode.Bilinear;
            ti.mipmapEnabled = true;
        }
    }

    // --- Bark recolour (dark bark fills, weathered-wood lines): the PNGs keep the old mockup palette; it is remapped here at
    // import, so no external script has to be run. Same sizes, same sprite names. ---

    static readonly Color32 Border = new(64, 82, 115, 255);
    static readonly Color32 Fill = new(108, 129, 161, 255);
    static readonly Color32 Red = new(181, 89, 69, 255);
    static readonly Color32 Warm = new(218, 134, 62, 255);

    static readonly Color32 Line = new(128, 94, 60, 255);
    static readonly Color32 LineSelected = new(214, 174, 118, 255);
    static readonly Color32 PanelFill = new(46, 31, 21, 232);
    static readonly Color32 DarkFill = new(28, 18, 12, 224);
    static readonly Color32 Glyph = new(190, 160, 118, 255);
    static readonly Color32 Ember = new(233, 162, 75, 255);
    static readonly Color32 Health = new(196, 98, 78, 255);

    void OnPostprocessTexture(Texture2D tex)
    {
        if (!assetPath.StartsWith(Folder)) return;
        string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        Color32[] px = tex.GetPixels32();
        int w = tex.width, h = tex.height;

        if (name is "tab_selected" or "subtab_selected" or "tab_unselected" or "subtab_unselected")
        {
            // tabs become 2px frames: lit and filled when selected, dim and darker when not
            bool selected = name.EndsWith("_selected") && !name.EndsWith("unselected");
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool edge = x < 2 || y < 2 || x >= w - 2 || y >= h - 2;
                    px[y * w + x] = edge ? (selected ? LineSelected : Line) : (selected ? PanelFill : DarkFill);
                }
        }
        else
        {
            bool glyph = name.StartsWith("icon_") || name.StartsWith("equip_ph_");
            Color32 fill = glyph ? Glyph : PanelFill;
            if (name == "bar_xp_fill") fill = Glyph;
            else if (name == "bar_station_fill") fill = Ember;

            for (int i = 0; i < px.Length; i++)
            {
                Color32 c = px[i];
                if (c.a == 0) continue;
                if (Same(c, Border)) px[i] = Line;
                else if (Same(c, Warm)) px[i] = Ember;
                else if (Same(c, Red)) px[i] = Health;
                else if (Same(c, Fill)) px[i] = fill;
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
    }

    static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
}
