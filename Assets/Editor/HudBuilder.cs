using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Builds the screen HUD from the HUD.aseprite mockup. The layout table below is
// the mockup's pixel rects (1920x1080 reference, y down), so the HUD prefab is the
// mockup 1:1; the runtime scripts (Scripts/Render/UI/HUD) only carry behaviour.
//
//   Tools/HUD/Build HUD Font    -> Fonts/BarlowCondensed/Barlow Condensed SDF.asset (dynamic TMP font)
//   Tools/HUD/Build HUD         -> Prefabs/UI/HUD.prefab, the Axe skill tree, the
//                                  player's XP components, and Camp.unity's canvas
//   Tools/HUD/Render Item Icons -> Sprites/Icons/Items (ItemIconRenderer)
//
// Build HUD is safe to re-run and is the source of truth for the layout: it
// overwrites HUD.prefab, so tweak the numbers here rather than the prefab.
static class HudBuilder
{
    const string SpriteDir = HudSpriteImporter.Folder;
    const string TtfPath = "Assets/Fonts/BarlowCondensed/BarlowCondensed-Medium.ttf";
    const string FontPath = "Assets/Fonts/BarlowCondensed/Barlow Condensed SDF.asset";
    const string RingDir = "Assets/Sprites/UI/HUD/Rings/";
    const string PrefabPath = "Assets/Prefabs/UI/HUD.prefab";
    const string PlayerPrefabPath = "Assets/Prefabs/Entities/Player/Player.prefab";
    const string AxeTreePath = "Assets/Prefabs/Skills/Axe Skill Tree.asset";
    const string SwordTreePath = "Assets/Prefabs/Skills/Sword Skill Tree.asset";

    // Barlow Condensed is a smooth font, so sizes are free (the old pixel font needed
    // multiples of 8). Cap height is 0.7 em and the ascender 1.0 em, so with TopLeft
    // alignment a capital's top sits 0.3 em under the rect's top.
    const int Small = 20;
    const int Big = 28;
    static int CapTop(int size) => size * 3 / 10;   // capital's top row below the rect's top
    static int Cap(int size) => size * 7 / 10;      // capital height

    // The action bar's centre in the mockup (its two slots, 848..1024); it's anchored
    // so this lands on the screen's centre at any resolution.
    const int ActionBarCentre = 936;


    // The bark palette: dark bark fills, weathered-wood lines, cream text, ember for fire.
    static readonly Color Ember = new(233f / 255f, 162f / 255f, 75f / 255f);
    static readonly Color Gold = new(217f / 255f, 178f / 255f, 76f / 255f);     // armed skill, next target
    static readonly Color Cyan = new(127f / 255f, 212f / 255f, 230f / 255f);    // secondary targets
    static readonly Color HealthRed = new(196f / 255f, 98f / 255f, 78f / 255f);
    static readonly Color White = new(242f / 255f, 231f / 255f, 207f / 255f);
    static readonly Color Black = Color.black;
    static readonly Color Light = new(202f / 255f, 173f / 255f, 132f / 255f);   // pale heartwood
    static readonly Color Track = new(168f / 255f, 128f / 255f, 84f / 255f, 0.45f);   // lines and empty bars

    static TMP_FontAsset font;

    // ------------------------------------------------------------------ font

    [MenuItem("Tools/HUD/Build HUD Font")]
    static void BuildFontMenu() => BuildFont();

    static TMP_FontAsset BuildFont()
    {
        Font ttf = AssetDatabase.LoadAssetAtPath<Font>(TtfPath);
        if (ttf == null) { Debug.LogError($"[HudBuilder] Missing {TtfPath} (see Assets/Fonts/BarlowCondensed/README)"); return null; }

        if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath) != null) AssetDatabase.DeleteAsset(FontPath);

        // a dynamic SDF font: glyphs are added to the atlas as they are first drawn, so
        // accented letters and any size just work
        TMP_FontAsset fa = TMP_FontAsset.CreateFontAsset(ttf, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024,
                                                         AtlasPopulationMode.Dynamic, true);
        fa.name = "Barlow Condensed SDF";
        AssetDatabase.CreateAsset(fa, FontPath);

        // the atlas and material are separate objects: without being sub-assets they
        // are lost on the next domain reload and the font renders nothing
        fa.atlasTexture.name = "Barlow Condensed SDF Atlas";
        fa.material.name = "Barlow Condensed SDF Material";
        AssetDatabase.AddObjectToAsset(fa.atlasTexture, fa);
        AssetDatabase.AddObjectToAsset(fa.material, fa);

        string ascii = "";
        for (char c = ' '; c <= '~'; c++) ascii += c;
        ascii += "\u00B0\u00B7\u2192\u2013";   // degree, middle dot, arrow, en dash
        fa.TryAddCharacters(ascii, out string missing);
        if (!string.IsNullOrEmpty(missing)) Debug.LogWarning($"[HudBuilder] Barlow lacks: {missing}");

        EditorUtility.SetDirty(fa);
        AssetDatabase.SaveAssets();
        Debug.Log($"[HudBuilder] Built {FontPath}");
        return fa;
    }

    // ------------------------------------------------------------------- HUD

    [MenuItem("Tools/HUD/Build HUD")]
    static void BuildHud()
    {
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) font = BuildFont();
        if (font == null) return;

        SkillTree axeTree = EnsureAxeTree();
        SkillTree swordTree = EnsureSwordTree();
        EnsurePlayerComponents(axeTree, swordTree);

        GameObject root = BuildHierarchy();
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);

        InstallInScene(prefab);
        Debug.Log("[HudBuilder] HUD built and installed in the open scene.");
    }

    static SkillTree EnsureAxeTree()
    {
        var tree = AssetDatabase.LoadAssetAtPath<SkillTree>(AxeTreePath);
        if (tree != null)
        {
            // migrate: the big 0/5 node became the axe's spin spell (Whirlwind, now Bladestorm)
            for (int i = 0; i < tree.nodes.Length; i++)
                if (tree.nodes[i].id == "axe_c" || tree.nodes[i].id == "axe_whirlwind") tree.nodes[i] = BladestormNode();
            SkillNode spell = tree.Find("axe_bladestorm");
            if (spell != null && spell.icon == null) spell.icon = S("icon_spell_whirlwind");
            // migrate: the second spell, Axe Throw, beside Bladestorm
            if (tree.Find("axe_throw") == null)
            {
                if (spell != null) spell.position = BladestormNode().position;
                tree.nodes = tree.nodes.Append(AxeThrowNode()).ToArray();
            }
            // migrate: spells are prefabs linked from their nodes
            if (spell != null && spell.skill == null) spell.skill = SkillPrefab("Bladestorm");
            SkillNode axeThrow = tree.Find("axe_throw");
            if (axeThrow != null && axeThrow.skill == null) axeThrow.skill = SkillPrefab("Axe Throw");
            EditorUtility.SetDirty(tree);
            AssetDatabase.SaveAssetIfDirty(tree);
            return tree;
        }

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/Skills")) AssetDatabase.CreateFolder("Assets/Prefabs", "Skills");
        tree = ScriptableObject.CreateInstance<SkillTree>();
        tree.weapon = ToolKind.Axe;
        tree.displayName = "Axe";
        tree.icon = S("icon_weapon_axe");
        // positions from the mockup: small nodes at 1271/1343,197, big node at 1309,284
        tree.nodes = new[]
        {
            new SkillNode { id = "axe_a", displayName = "Axe Skill A", maxRank = 2, size = SkillNodeSize.Small, position = new Vector2(0, 0) },
            new SkillNode { id = "axe_b", displayName = "Axe Skill B", maxRank = 2, size = SkillNodeSize.Small, position = new Vector2(72, 0) },
            BladestormNode(),
            AxeThrowNode(),
        };
        AssetDatabase.CreateAsset(tree, AxeTreePath);
        return tree;
    }

    // The Axe tree's spells (big nodes), learned once, one under each small node:
    // Bladestorm needs both small nodes maxed, Axe Throw the right one.
    static SkillNode BladestormNode() => new()
    {
        id = "axe_bladestorm",
        displayName = "Bladestorm",
        description = "Spin with your axe held out, striking everything around you on every turn.",
        kind = SkillNodeKind.Spell,
        maxRank = 1,
        size = SkillNodeSize.Big,
        position = new Vector2(0, 87),
        parents = new[] { "axe_a", "axe_b" },
        icon = S("icon_spell_whirlwind"),
        skill = SkillPrefab("Bladestorm"),
    };

    static SkillNode AxeThrowNode() => new()
    {
        id = "axe_throw",
        displayName = "Axe Throw",
        description = "Hurl your axe at a target; it spins back to your hand.",
        kind = SkillNodeKind.Spell,
        maxRank = 1,
        size = SkillNodeSize.Big,
        position = new Vector2(72, 87),
        parents = new[] { "axe_b" },
        icon = S("icon_spell_axe_throw"),
        skill = SkillPrefab("Axe Throw"),
    };

    // The Sword tree: one spell, Whirlwind, bought up to three ranks (2 / 3 / 4 targets).
    static SkillTree EnsureSwordTree()
    {
        var tree = AssetDatabase.LoadAssetAtPath<SkillTree>(SwordTreePath);
        if (tree != null)
        {
            SkillNode spell = tree.Find("sword_whirlwind");
            if (spell != null && spell.skill == null) spell.skill = SkillPrefab("Whirlwind");
            EditorUtility.SetDirty(tree);
            AssetDatabase.SaveAssetIfDirty(tree);
            return tree;
        }

        tree = ScriptableObject.CreateInstance<SkillTree>();
        tree.weapon = ToolKind.Sword;
        tree.displayName = "Sword";
        tree.icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Icons/Items/Iron Sword.png");
        tree.nodes = new[] { WhirlwindNode() };
        AssetDatabase.CreateAsset(tree, SwordTreePath);
        return tree;
    }

    static SkillNode WhirlwindNode() => new()
    {
        id = "sword_whirlwind",
        displayName = "Whirlwind",
        description = "Spin on the spot in one quick turn, striking the enemies around you with your sword. " +
                      "Rank 1: two targets. Rank 2: three. Rank 3: four.",
        kind = SkillNodeKind.Spell,
        maxRank = 3,
        size = SkillNodeSize.Big,
        position = new Vector2(0, 0),
        icon = S("icon_spell_whirlwind"),
        skill = SkillPrefab("Whirlwind"),
    };

    // A spell's prefab in Prefabs/Skills (see ActiveSkill).
    static ActiveSkill SkillPrefab(string name) =>
        AssetDatabase.LoadAssetAtPath<ActiveSkill>("Assets/Prefabs/Skills/" + name + ".prefab");

    static void EnsurePlayerComponents(SkillTree axeTree, SkillTree swordTree)
    {
        GameObject player = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            if (!player.TryGetComponent(out PlayerExperience _)) player.AddComponent<PlayerExperience>();
            if (!player.TryGetComponent(out ActiveSkillSlots _)) player.AddComponent<ActiveSkillSlots>();
            if (!player.TryGetComponent(out Inventory _)) player.AddComponent<Inventory>();
            if (!player.TryGetComponent(out PlayerFrost _)) player.AddComponent<PlayerFrost>();
            if (!player.TryGetComponent(out WeaponExperience wx)) wx = player.AddComponent<WeaponExperience>();
            Wire(wx, ("trees", new Object[] { axeTree, swordTree }));   // its spells come from the tree's nodes
            PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(player);
        }
    }

    static GameObject BuildHierarchy()
    {
        var root = new GameObject("HUD", typeof(RectTransform), typeof(CanvasGroup));
        Stretch((RectTransform)root.transform);
        HudRoot hud = root.AddComponent<HudRoot>();

        BuildFrost(root.transform, hud);        // screen frost, under everything
        BuildNameplates(root.transform, hud);   // first: under the rest of the HUD
        BuildCombatText(root.transform);        // over the plates
        BuildPrompts(root.transform);           // interact prompts, over the numbers
        ItemTooltip tooltip = BuildTooltip(root.transform);
        BuildStation(root.transform, hud, tooltip);      // the open station's panel, over the prompts
        Image dragIcon = CenteredIcon(root.transform);   // a dragged bag slot's / loadout item's icon
        dragIcon.name = "Drag Icon";
        dragIcon.gameObject.AddComponent<DragIconUI>();
        BuildStats(root.transform, hud);
        BuildMenu(root.transform, hud, tooltip);
        BuildActionBar(root.transform, hud, tooltip);
        tooltip.transform.SetAsLastSibling();   // drawn over everything
        dragIcon.transform.SetAsLastSibling();  // ...except the item being dragged
        return root;
    }

    // --- screen frost when cold (not in the mockup): a full-screen image behind the HUD ---

    static void BuildFrost(Transform parent, HudRoot hud)
    {
        RectTransform rt = Child("Frost", parent);
        Stretch(rt);
        Image image = rt.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/FrostOverlay.shader");
        if (shader == null) Debug.LogError("[HudBuilder] Assets/Shaders/FrostOverlay.shader is missing.");
        Wire(rt.gameObject.AddComponent<FrostOverlayUI>(), ("root", hud), ("shader", shader));
    }

    // --- enemy health plates (not in the mockup): the player's health bar look, small,
    // placed over each enemy at runtime (NameplatesUI builds the plates, colours on it) ---

    static void BuildNameplates(Transform parent, HudRoot hud)
    {
        RectTransform layer = Child("Nameplates", parent);
        Stretch(layer);
        NameplatesUI ui = layer.gameObject.AddComponent<NameplatesUI>();
        Wire(ui, ("root", hud));
    }

    // --- floating combat numbers (not in the mockup): CombatText builds its popups ---

    static void BuildCombatText(Transform parent)
    {
        RectTransform layer = Child("Combat Text", parent);
        Stretch(layer);
        CombatText ui = layer.gameObject.AddComponent<CombatText>();
        Wire(ui, ("font", font), ("fontMaterial", font.material));
    }

    // --- interact prompts (not in the mockup): each InteractPrompt moves itself here
    // and reads its look from the layer ---

    static void BuildPrompts(Transform parent)
    {
        RectTransform layer = Child("Prompts", parent);
        Stretch(layer);
        PromptLayer ui = layer.gameObject.AddComponent<PromptLayer>();
        Wire(ui, ("font", font), ("fontMaterial", font.material));
    }

    // --- station panel (mockup 259,682 .. 438,807): fuel and input boxes with their
    // bars, the T, and the output box. Placed over the open station at runtime
    // (StationPanelUI), its pivot at the bottom centre. The mockup's input box and bar
    // sit 1px lower than the fuel ones; here they share the row. ---

    const int StationWidth = 180;
    const int StationHeight = 126;

    static void BuildStation(Transform parent, HudRoot hud, ItemTooltip tooltip)
    {
        RectTransform layer = Child("Station", parent);
        Stretch(layer);
        StationPanelUI ui = layer.gameObject.AddComponent<StationPanelUI>();

        RectTransform panel = Child("Panel", layer);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0f);
        panel.sizeDelta = new Vector2(StationWidth, StationHeight);
        Image catcher = panel.gameObject.AddComponent<Image>();   // takes bag drops between the boxes
        catcher.color = Color.clear;

        Img("Connector", panel, S("station_connector"), 72, 19);
        StationSlotUI fuel = StationSlot("Fuel", panel, StationSlotUI.Kind.Fuel, 0, 0, ui, tooltip);
        StationSlotUI input = StationSlot("Input", panel, StationSlotUI.Kind.Input, 116, 0, ui, tooltip);
        StationSlotUI output = StationSlot("Output", panel, StationSlotUI.Kind.Output, 55, 80, ui, tooltip);
        Image fuelFill = StationBar("Fuel Bar", panel, 9, 50);
        Image progressFill = StationBar("Progress Bar", panel, 125, 50);

        Wire(ui, ("root", hud), ("panel", panel), ("fuelSlot", fuel), ("inputSlot", input),
             ("outputSlot", output), ("fuelFill", fuelFill), ("progressFill", progressFill));
    }

    static StationSlotUI StationSlot(string name, Transform parent, StationSlotUI.Kind kind, int x, int y,
                                     StationPanelUI panel, ItemTooltip tooltip)
    {
        Image box = Img(name, parent, S("slot_64x46"), x, y);
        box.raycastTarget = true;
        Wire(box.gameObject.AddComponent<ItemHoverTooltip>(), ("tooltip", tooltip));
        Image icon = CenteredIcon(box.transform);
        TMP_Text count = CountText(box.transform);

        StationSlotUI ui = box.gameObject.AddComponent<StationSlotUI>();
        Wire(ui, ("kind", kind), ("panel", panel), ("icon", icon), ("countText", count));
        return ui;
    }

    // a bar's fill (returned) under its frame, frame at x,y
    static Image StationBar(string name, Transform parent, int x, int y)
    {
        Image fill = Filled(name + " Fill", parent, S("bar_station_fill"), x + 1, y + 1);
        Img(name + " Frame", parent, S("bar_station_frame"), x, y);
        return fill;
    }

    // --- top-left stats (mockup 87,21 .. 389,47) ---

    // --- item tooltip: hovering a bag, loadout or equipment box (not in the mockup's
    // layout; its frame is the mockup's spare box at 162,444, 9-sliced to fit) ---

    static ItemTooltip BuildTooltip(Transform parent)
    {
        RectTransform area = Child("Tooltip", parent);
        Stretch(area);
        CanvasGroup group = area.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;   // would steal the hover it's showing for
        group.interactable = false;

        Image frame = Img("Frame", area, S("tooltip_frame"), 0, 0);
        frame.type = Image.Type.Sliced;
        TMP_Text name = Text("Name", frame.transform, "", 0, 0, 400, Small, White);
        TMP_Text line = Text("Line", frame.transform, "", 0, 0, 400, Small, Light);
        line.gameObject.SetActive(false);

        ItemTooltip ui = area.gameObject.AddComponent<ItemTooltip>();
        Wire(ui, ("panel", frame.rectTransform), ("nameText", name), ("lineTemplate", line));
        return ui;
    }

    // --- always-on readouts: the warmth ring and health line (bottom left), the day clock
    // (top right). Small, low-contrast and out of the way, like the game they come from. ---

    const int RingSize = 96;
    const int RingThickness = 10;
    const int RingX = 48, RingY = 892;   // top-left of the ring, mockup pixels
    const int HealthWidth = 180, HealthHeight = 10;
    const int ThermoW = 28, ThermoH = 52;   // the thermometer in the ring's middle
    const int ArrowW = 20, ArrowH = 12;     // trend arrows above the ring

    static void BuildStats(Transform parent, HudRoot hud)
    {
        RectTransform stats = Child("Stats", parent);
        Stretch(stats);

        // warmth ring
        Image ringBack = Img("Warmth Ring Back", stats, Ring("ring_back", RingSize, RingThickness, Track), RingX, RingY);
        Image ringFill = Img("Warmth Ring Fill", stats, Ring("ring_fill", RingSize, RingThickness, Ember), RingX, RingY);
        ringBack.rectTransform.sizeDelta = ringFill.rectTransform.sizeDelta = new Vector2(RingSize, RingSize);
        ringFill.type = Image.Type.Filled;
        ringFill.fillMethod = Image.FillMethod.Radial360;
        ringFill.fillOrigin = (int)Image.Origin360.Top;
        ringFill.fillClockwise = false;   // the arc runs CCW from the top, so it drains clockwise
        ringFill.fillAmount = 1f;

        // health: a bar under the ring with the numbers beside it
        int lineX = RingX, lineY = RingY + RingSize + 16;
        Image lineBack = Img("Health Back", stats, S("ui_pixel"), lineX, lineY);
        lineBack.rectTransform.sizeDelta = new Vector2(HealthWidth, HealthHeight);
        lineBack.color = Track;
        Image healthFill = Img("Health Fill", stats, S("ui_pixel"), lineX, lineY);
        healthFill.rectTransform.sizeDelta = new Vector2(HealthWidth, HealthHeight);
        healthFill.color = HealthRed;
        healthFill.type = Image.Type.Filled;
        healthFill.fillMethod = Image.FillMethod.Horizontal;
        TMP_Text health = Text("Health Text", stats, "100/100", lineX + HealthWidth + 12,
                               lineY + HealthHeight / 2 - CapTop(Small) - Cap(Small) / 2, 120, Small, Light, outline: true);

        Wire(stats.gameObject.AddComponent<PlayerStatsUI>(), ("root", hud), ("healthFill", healthFill), ("healthText", health));
        // thermometer in the ring's middle, trend arrows above it (WarmthRingUI)
        int thermoX = RingX + RingSize / 2 - ThermoW / 2, thermoY = RingY + RingSize / 2 - ThermoH / 2;
        Image thermoBack = Img("Thermometer Back", stats, ThermometerSprite(false), thermoX, thermoY);
        Image thermoFill = Img("Thermometer Fill", stats, ThermometerSprite(true), thermoX, thermoY);
        thermoBack.rectTransform.sizeDelta = thermoFill.rectTransform.sizeDelta = new Vector2(ThermoW, ThermoH);
        thermoBack.color = Light;
        thermoFill.color = Ember;
        thermoFill.type = Image.Type.Filled;
        thermoFill.fillMethod = Image.FillMethod.Vertical;
        thermoFill.fillOrigin = (int)Image.OriginVertical.Bottom;
        thermoFill.fillAmount = 1f;

        Sprite arrowUp = ArrowSprite(true), arrowDown = ArrowSprite(false);
        var arrows = new Image[3];
        for (int i = 0; i < arrows.Length; i++)
        {
            arrows[i] = Img($"Trend Arrow {i + 1}", stats, arrowUp, RingX + RingSize / 2 - ArrowW / 2,
                            RingY - 8 - ArrowH - i * (ArrowH + 3));   // stacked upward from the ring
            arrows[i].rectTransform.sizeDelta = new Vector2(ArrowW, ArrowH);
            arrows[i].enabled = false;
        }

        Wire(stats.gameObject.AddComponent<WarmthRingUI>(), ("root", hud), ("ringFill", ringFill),
             ("thermoFill", thermoFill), ("arrows", arrows.Cast<Object>().ToArray()),
             ("arrowUp", arrowUp), ("arrowDown", arrowDown));

        // the day clock, top right (just the time: no day bar or nightfall line)
        const int clockRight = 1872;
        TMP_Text time = Text("Clock", stats, "16:00", clockRight - 200, 36, 200, Big, White, outline: true,
                             align: TextAlignmentOptions.TopRight);
        Wire(stats.gameObject.AddComponent<DayClockUI>(), ("timeText", time));
    }

    // --- procedural HUD glyphs (the thermometer, the trend arrows): each is a signed-distance
    // shape drawn at 4x and filtered down, saved next to the ring sprites and reused. White,
    // tinted by the Image. Delete the PNG to redraw one after changing its shape here. ---

    static float SdSegment(float px, float py, float ax, float ay, float bx, float by, float r)
    {
        float pax = px - ax, pay = py - ay, bax = bx - ax, bay = by - ay;
        float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
        float dx = pax - bax * h, dy = pay - bay * h;
        return Mathf.Sqrt(dx * dx + dy * dy) - r;
    }

    // A tube with a round top and a bulb at the bottom, in a ThermoW x ThermoH box.
    static float SdThermometer(float x, float y)
    {
        float tube = SdSegment(x, y, 14f, 7f, 14f, 40f, 5.5f);
        float bx = x - 14f, by = y - 40f;
        return Mathf.Min(tube, Mathf.Sqrt(bx * bx + by * by) - 11f);
    }

    // A triangle pointing up in an ArrowW x ArrowH box (y down); down is the same mirrored.
    static float SdArrow(float x, float y, bool up)
    {
        if (!up) y = ArrowH - y;
        float[] t = { ArrowW / 2f, 0.5f, ArrowW - 0.5f, ArrowH - 0.5f, 0.5f, ArrowH - 0.5f };
        float cx = (t[0] + t[2] + t[4]) / 3f, cy = (t[1] + t[3] + t[5]) / 3f;
        float d = float.MinValue;
        for (int i = 0; i < 3; i++)
        {
            float px = t[i * 2], py = t[i * 2 + 1], qx = t[(i + 1) % 3 * 2], qy = t[(i + 1) % 3 * 2 + 1];
            float nx = qy - py, ny = -(qx - px), len = Mathf.Sqrt(nx * nx + ny * ny);
            nx /= len; ny /= len;
            if (nx * ((px + qx) / 2f - cx) + ny * ((py + qy) / 2f - cy) < 0f) { nx = -nx; ny = -ny; }
            d = Mathf.Max(d, nx * (x - px) + ny * (y - py));
        }
        return d;
    }

    static Sprite ThermometerSprite(bool mercury) =>
        Glyph(mercury ? "thermo_fill" : "thermo_back", ThermoW, ThermoH, SdThermometer, mercury ? 4f : 2.5f, outline: !mercury);

    static Sprite ArrowSprite(bool up) =>
        Glyph(up ? "arrow_up" : "arrow_down", ArrowW, ArrowH, (x, y) => SdArrow(x, y, up), 0f, outline: false);

    // sdf(x, y): distance in px from the shape's edge (negative inside), y down from the top.
    // outline: a band `inset` px wide inside the edge; otherwise the shape shrunk by `inset`.
    static Sprite Glyph(string name, int w, int h, System.Func<float, float, float> sdf, float inset, bool outline)
    {
        string path = $"{RingDir}{name}_{w}x{h}.png";
        Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (existing != null) return existing;

        System.IO.Directory.CreateDirectory(RingDir);
        const int s = 4;
        var tex = new Texture2D(w * s, h * s, TextureFormat.RGBA32, false);
        var px = new Color[w * s * h * s];
        for (int y = 0; y < h * s; y++)
            for (int x = 0; x < w * s; x++)
            {
                float d = sdf((x + 0.5f) / s, h - (y + 0.5f) / s);   // texture rows run bottom-up
                float a = outline
                    ? Mathf.Clamp01(0.5f - d * s) * (1f - Mathf.Clamp01(0.5f - (d + inset) * s))
                    : Mathf.Clamp01(0.5f - (d + inset) * s);
                px[y * w * s + x] = new Color(1f, 1f, 1f, a);
            }
        tex.SetPixels(px);
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spritePixelsPerUnit = s;
        ti.filterMode = FilterMode.Bilinear;
        ti.mipmapEnabled = true;
        ti.alphaIsTransparency = true;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // A ring sprite (a circle outline, smooth-filtered), generated on first use into
    // Sprites/UI/HUD/Rings and reused afterwards. It is cut into quarters by gaps at 12, 3, 6
    // and 9 o'clock (RingGap px wide), so a glance tells how much is left.
    const float RingGap = 3f;

    static Sprite Ring(string name, int size, int thickness, Color color)
    {
        string path = $"{RingDir}{name}_{size}_{thickness}_q{RingGap}_{ColorUtility.ToHtmlStringRGBA(color)}.png";
        Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (existing != null) return existing;

        System.IO.Directory.CreateDirectory(RingDir);
        int res = size * 4;   // drawn large and filtered down, so the ring's edge is smooth
        var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
        float c = (res - 1) / 2f, outer = res / 2f - 2f, inner = outer - thickness * 4f;
        float halfGap = RingGap * 4f / 2f;
        var px = new Color[res * res];
        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float a = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - inner + 0.5f);
                // the quarter gaps: straight bands along the two axes through the centre
                a *= Mathf.Min(Mathf.Clamp01(Mathf.Abs(x - c) - halfGap + 0.5f),
                               Mathf.Clamp01(Mathf.Abs(y - c) - halfGap + 0.5f));
                px[y * res + x] = new Color(color.r, color.g, color.b, color.a * a);
            }
        tex.SetPixels(px);
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spritePixelsPerUnit = res / (float)size;   // so the sprite's rect is res px but the Image is sized by Img()
        ti.filterMode = FilterMode.Bilinear;
        ti.mipmapEnabled = true;
        ti.alphaIsTransparency = true;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.SaveAndReimport();
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        return sprite;
    }

    // --- the menu: one small framed panel over the world (never full screen), with
    // Character, Crafting and Skills pages switched by the tabs at its top centre ---

    const int PanelX = 60, PanelY = 110;
    const int PanelWidth = 640, PanelHeight = 660;
    const int PanelPad = 20;
    const int HeaderHeight = 52;

    // The X in a panel's top-right corner (PanelCloseUI).
    static void CloseButton(Transform frame, int panelWidth, PanelCloseUI.Target target)
    {
        const int size = 26;
        TabButtonUI x = TabBase("Close Button", frame, "subtab", panelWidth - PanelPad - size, 12);
        ((RectTransform)x.transform).sizeDelta = new Vector2(size, size);
        x.GetComponent<Image>().type = Image.Type.Sliced;
        TMP_Text label = Text("Label", x.transform, "X", 0, (size - Cap(Small)) / 2 - CapTop(Small), size, Small, White,
                              align: TextAlignmentOptions.Top);
        label.rectTransform.sizeDelta = new Vector2(size, Small * 2);
        Wire(x.gameObject.AddComponent<PanelCloseUI>(), ("target", target));
    }

    static void BuildMenu(Transform parent, HudRoot hud, ItemTooltip tooltip)
    {
        RectTransform menu = Child("Menu", parent);
        Stretch(menu);

        Image frame = Img("Panel", menu, S("tooltip_frame"), PanelX, PanelY);
        frame.type = Image.Type.Sliced;
        frame.rectTransform.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        frame.raycastTarget = true;   // clicks on the panel must not fall through to the world
        CloseButton(frame.transform, PanelWidth, PanelCloseUI.Target.Menu);

        string[] names = { "Character", "Crafting", "Skills" };
        var tabs = new TabButtonUI[names.Length];
        var widths = new int[names.Length];
        int total = 6 * (names.Length - 1);
        for (int i = 0; i < names.Length; i++)
        {
            tabs[i] = TextTab(names[i] + " Button", frame.transform, 0, 0, names[i], out widths[i]);
            total += widths[i];
        }
        for (int i = 0, x = (PanelWidth - total) / 2; i < names.Length; x += widths[i] + 6, i++)
            ((RectTransform)tabs[i].transform).anchoredPosition = new Vector2(x, -12);

        Image rule = Img("Rule", frame.transform, S("ui_pixel"), PanelPad, HeaderHeight - 4);
        rule.rectTransform.sizeDelta = new Vector2(PanelWidth - 2 * PanelPad, 1);
        rule.color = Track;

        // each page's content is centred in the panel by its own width
        RectTransform Page(string name, int width) =>
            Box(name, frame.transform, (PanelWidth - width) / 2, HeaderHeight + PanelPad, width, 0);

        RectTransform charPage = Page("Character Page", 560);
        RectTransform craftPage = Page("Crafting Page", 600);
        RectTransform skillsPage = Page("Skills Page", 440);

        BuildPlayerPage(charPage, hud, tooltip);
        CraftingTabUI crafting = BuildCraftingPage(craftPage, hud, tooltip);
        BuildSkillsPage(skillsPage, hud);

        // the workbench's own panel, to the right of the menu panel
        const int StationPanelW = 640, StationPanelH = 480 + BagHeader;
        Image sFrame = Img("Workbench Panel", menu, S("tooltip_frame"), PanelX + PanelWidth + 20, PanelY);
        sFrame.type = Image.Type.Sliced;
        sFrame.rectTransform.sizeDelta = new Vector2(StationPanelW, StationPanelH);
        sFrame.raycastTarget = true;
        Text("Title", sFrame.transform, "Workbench", PanelPad, 12, StationPanelW - 2 * PanelPad, Big, White, outline: true);
        CloseButton(sFrame.transform, StationPanelW, PanelCloseUI.Target.Workbench);
        Image sRule = Img("Rule", sFrame.transform, S("ui_pixel"), PanelPad, HeaderHeight - 4);
        sRule.rectTransform.sizeDelta = new Vector2(StationPanelW - 2 * PanelPad, 1);
        sRule.color = Track;
        RectTransform sPage = Box("Crafting Page", sFrame.transform, (StationPanelW - 600) / 2, HeaderHeight + PanelPad, 600, 0);
        CraftingTabUI stationCrafting = BuildCraftingPage(sPage, hud, tooltip);

        BuildChestPanel(menu, hud, tooltip);

        HudMenu ui = menu.gameObject.AddComponent<HudMenu>();
        Wire(ui, ("panel", frame.gameObject),
             ("pages", new Object[] { charPage.gameObject, craftPage.gameObject, skillsPage.gameObject }),
             ("tabs", new Object[] { tabs[0], tabs[1], tabs[2] }), ("crafting", crafting),
             ("stationPanel", sFrame.gameObject), ("stationCrafting", stationCrafting));
    }

    // The open chest's panel, in the workbench panel's place: a title and up to ten bag-style
    // slots, two rows of five (ChestPanelUI hides the ones past the chest's capacity).
    const int ChestColumns = 5, ChestMaxSlots = 10;

    static void BuildChestPanel(Transform menu, HudRoot hud, ItemTooltip tooltip)
    {
        int width = 2 * PanelPad + ChestColumns * 67 - 3;
        int height = HeaderHeight + 2 * PanelPad + (ChestMaxSlots / ChestColumns) * 66 - 2;
        Image frame = Img("Chest Panel", menu, S("tooltip_frame"), PanelX + PanelWidth + 20, PanelY);
        frame.type = Image.Type.Sliced;
        frame.rectTransform.sizeDelta = new Vector2(width, height);
        frame.raycastTarget = true;

        TMP_Text title = Text("Title", frame.transform, "Chest", PanelPad, 12, width - 2 * PanelPad, Big, White, outline: true);
        CloseButton(frame.transform, width, PanelCloseUI.Target.Chest);
        Image rule = Img("Rule", frame.transform, S("ui_pixel"), PanelPad, HeaderHeight - 4);
        rule.rectTransform.sizeDelta = new Vector2(width - 2 * PanelPad, 1);
        rule.color = Track;

        RectTransform grid = Box("Grid", frame.transform, PanelPad, HeaderHeight + PanelPad - 8, 0, 0);
        var slots = new Object[ChestMaxSlots];
        for (int i = 0; i < ChestMaxSlots; i++)
        {
            Image box = Img("Slot " + (i + 1), grid, S("slot_64"), i % ChestColumns * 67, i / ChestColumns * 66);
            box.raycastTarget = true;
            NoNavigation(box.gameObject.AddComponent<Button>());
            Wire(box.gameObject.AddComponent<ItemHoverTooltip>(), ("tooltip", tooltip));
            Image icon = CenteredIcon(box.transform);
            TMP_Text count = CountText(box.transform);
            ItemMeterUI meter = ItemMeter(box);
            ChestSlotUI slot = box.gameObject.AddComponent<ChestSlotUI>();
            Wire(slot, ("icon", icon), ("countText", count), ("meter", meter));
            slots[i] = slot;
        }

        ChestPanelUI ui = menu.gameObject.AddComponent<ChestPanelUI>();
        Wire(ui, ("root", hud), ("panel", frame.gameObject), ("slots", slots), ("title", title));
    }

    // The bag (not in the mockup): the worn bag's slots at the bottom of the Player
    // page, 3 to a row on the crafting grid's spacing; slots past the bag's capacity
    // are hidden (the starting Pouch shows 2).
    const int BagColumns = 3;
    const int BagSlots = 6;
    const int BagY = 296;
    const int BagHeader = 24;   // the "Bag" heading over the slots, and the gap under it

    static void BuildBag(RectTransform page, HudRoot hud, ItemTooltip tooltip, int y = BagY)
    {
        RectTransform bag = Box("Bag", page, 0, y, 0, 0);
        RectTransform grid = Box("Grid", bag, 0, BagHeader, 0, 0);
        // in the grid, so it hides with the slots when no bag is worn
        Text("Header", grid, "Bag", 0, -BagHeader - CapTop(Small), 200, Small, Light, outline: true);
        var slots = new Object[BagSlots];
        for (int i = 0; i < BagSlots; i++)
            slots[i] = BagSlot("Slot " + (i + 1), grid, i % BagColumns * 67, i / BagColumns * 66, tooltip);

        BagTabUI ui = bag.gameObject.AddComponent<BagTabUI>();
        Wire(ui, ("root", hud), ("slots", slots), ("grid", grid.gameObject));
    }

    static BagSlotUI BagSlot(string name, Transform parent, int x, int y, ItemTooltip tooltip)
    {
        Image box = Img(name, parent, S("slot_64"), x, y);
        box.raycastTarget = true;
        NoNavigation(box.gameObject.AddComponent<Button>());
        Wire(box.gameObject.AddComponent<ItemHoverTooltip>(), ("tooltip", tooltip));
        Image icon = CenteredIcon(box.transform);
        TMP_Text count = CountText(box.transform);
        ItemMeterUI meter = ItemMeter(box);

        BagSlotUI ui = box.gameObject.AddComponent<BagSlotUI>();
        Wire(ui, ("icon", icon), ("countText", count), ("meter", meter));
        return ui;
    }

    // Character window: XP line on top; the armour column, the player model and the
    // ring / amulet column below it; the two loadout sets under those; then the bag slot
    // and what the bag holds.
    // Stats stand right of the model.
    const int CharTop = 40;   // under the XP line

    static void BuildPlayerPage(RectTransform page, HudRoot hud, ItemTooltip tooltip)
    {
        // level and XP, inside the window
        TMP_Text level = Text("Level", page, "1", 0, -2 - CapTop(Big) + 4, 40, Big, Ember, outline: true);
        Image xpBack = Img("XP Back", page, S("ui_pixel"), 40, 14);
        xpBack.rectTransform.sizeDelta = new Vector2(480, 3);
        xpBack.color = Track;
        Image xpFill = Img("XP Fill", page, S("ui_pixel"), 40, 14);
        xpFill.rectTransform.sizeDelta = new Vector2(480, 3);
        xpFill.color = Ember;
        xpFill.type = Image.Type.Filled;
        xpFill.fillMethod = Image.FillMethod.Horizontal;
        Wire(page.gameObject.AddComponent<PlayerStatsUI>(), ("root", hud), ("xpFill", xpFill), ("levelText", level));

        int E = CharTop;
        EquipSlotUI head = EquipBox("Head", page, EquipSlot.Head, "equip_slot_64", 0, E, "slot_icon_head", tooltip);
        EquipSlotUI chest = EquipBox("Chest", page, EquipSlot.Chest, "equip_slot_64", 0, E + 67, "slot_icon_chest", tooltip);
        EquipSlotUI legs = EquipBox("Legs", page, EquipSlot.Legs, "equip_slot_64", 0, E + 133, "slot_icon_legs", tooltip);

        // the player model between the columns
        Image modelBack = Img("Model Frame", page, S("tooltip_frame"), 72, E);
        modelBack.type = Image.Type.Sliced;
        modelBack.rectTransform.sizeDelta = new Vector2(164, 197);
        modelBack.color = new Color(1f, 1f, 1f, 0.6f);
        RectTransform model = Box("Player Model", modelBack.transform, 0, 0, 164, 197);
        PlayerModelUI preview = model.gameObject.AddComponent<PlayerModelUI>();   // brings its RawImage
        RawImage portrait = model.GetComponent<RawImage>();
        portrait.raycastTarget = false;
        portrait.enabled = false;   // until the preview has a picture
        Wire(preview, ("root", hud));

        // accessories (no feet slot): ring, amulet; the bag sits over its contents, below
        EquipSlotUI bag = EquipBox("Bag", page, EquipSlot.Bag, "equip_slot_64x46", 0, E + BagSlotY, "slot_icon_bag", tooltip);
        EquipSlotUI ring = EquipBox("Ring", page, EquipSlot.Ring, "equip_slot_64x46", 244, E + 48, "slot_icon_ring", tooltip);
        EquipSlotUI amulet = EquipBox("Amulet", page, EquipSlot.Amulet, "equip_slot_64x46", 244, E + 102, "slot_icon_amulet", tooltip);

        // loadout sets A and B: Main Hand and Off Hand each, with the mouse button that
        // uses them as the faded placeholder
        var loadout = new Object[Loadout.Sets * 2];
        for (int set = 0; set < Loadout.Sets; set++)
        {
            int x = set * LoadoutSetX;
            loadout[set * 2] = LoadoutBox($"Set {(char)('A' + set)} Main Hand", page, set, HandSide.Left, x, E + LoadoutY,
                                          "slot_icon_mainhand", tooltip);
            loadout[set * 2 + 1] = LoadoutBox($"Set {(char)('A' + set)} Off Hand", page, set, HandSide.Right, x + 67,
                                              E + LoadoutY, "slot_icon_offhand", tooltip);
        }

        EquipmentTabUI ui = page.gameObject.AddComponent<EquipmentTabUI>();
        Wire(ui, ("root", hud), ("slots", new Object[] { head, chest, legs, ring, amulet, bag }),
             ("loadoutSlots", loadout));

        BuildStatsList(page, hud);
        BuildBag(page, hud, tooltip, E + BagSlotY + 46 + 10);
    }

    // the loadout row sits under the armour column (legs end at 197) and the stats
    // (which end at 210); set B starts where the stats column does
    const int LoadoutY = 216;
    const int BagSlotY = LoadoutY + 64 + 8;   // under the loadout row, over the bag's slots
    const int LoadoutSetX = 146;

    static LoadoutSlotUI LoadoutBox(string name, Transform parent, int set, HandSide side, int x, int y, string hint,
                                    ItemTooltip tooltip)
    {
        Image box = Img(name, parent, S("equip_slot_64"), x, y);
        box.raycastTarget = true;
        NoNavigation(box.gameObject.AddComponent<Button>());
        box.gameObject.AddComponent<CanvasGroup>();   // dims the inactive set

        Image ph = SlotIcon(box, hint);
        Image icon = CenteredIcon(box.transform);
        ItemMeterUI meter = ItemMeter(box);

        Wire(box.gameObject.AddComponent<ItemHoverTooltip>(), ("tooltip", tooltip));
        LoadoutSlotUI ui = box.gameObject.AddComponent<LoadoutSlotUI>();
        Wire(ui, ("set", set), ("side", side), ("placeholder", ph), ("icon", icon), ("meter", meter));
        return ui;
    }

    // Character stats right of the model, always all of them: Health, Warmth and Armour
    // first, then the attributes and what they turn into. Rows are CharacterStatsUI.Row-
    // indexed; the three summary rows reuse the MaxHealth, ColdResistance and Armor
    // values under their own labels.
    const int StatsX = 336;
    const int StatsWidth = 224;
    const int StatRowStep = 22;
    const int StatGroupGap = 10;

    static void BuildStatsList(RectTransform page, HudRoot hud)
    {
        string[] labels = CharacterStatsUI.Labels;
        var values = new Object[labels.Length];
        int y = CharTop + 4;

        void Row(int row, string label)
        {
            Text(label + " Label", page, label, StatsX, y - CapTop(Small), StatsWidth, Small, Light, outline: true);
            values[row] = Text(label + " Value", page, "0", StatsX, y - CapTop(Small), StatsWidth, Small, White,
                               outline: true, align: TextAlignmentOptions.TopRight);
            y += StatRowStep;
        }

        Row((int)CharacterStatsUI.Row.MaxHealth, "Health");
        Row((int)CharacterStatsUI.Row.ColdResistance, "Warmth");
        Row((int)CharacterStatsUI.Row.Armor, "Armour");
        y += StatGroupGap;

        for (int i = 0; i < labels.Length; i++)
        {
            var row = (CharacterStatsUI.Row)i;
            if (row == CharacterStatsUI.Row.MaxHealth || row == CharacterStatsUI.Row.ColdResistance ||
                row == CharacterStatsUI.Row.Armor) continue;
            if (row == CharacterStatsUI.Row.AttackPower) y += StatGroupGap;
            Row(i, labels[i]);
        }

        Wire(page.gameObject.AddComponent<CharacterStatsUI>(), ("root", hud), ("values", values));
    }

    static EquipSlotUI EquipBox(string name, Transform parent, EquipSlot slot, string frame, int x, int y,
                                string placeholder, ItemTooltip tooltip)
    {
        Image box = Img(name, parent, S(frame), x, y);
        box.raycastTarget = true;
        Button button = box.gameObject.AddComponent<Button>();
        NoNavigation(button);

        Image ph = SlotIcon(box, placeholder);
        Image icon = CenteredIcon(box.transform);
        ItemMeterUI meter = ItemMeter(box);

        Wire(box.gameObject.AddComponent<ItemHoverTooltip>(), ("tooltip", tooltip));
        EquipSlotUI ui = box.gameObject.AddComponent<EquipSlotUI>();
        Wire(ui, ("slot", slot), ("placeholder", ph), ("icon", icon), ("meter", meter));
        return ui;
    }

    // mockup Crafting page at 588,85 (shifted onto the Player page's origin)
    static CraftingTabUI BuildCraftingPage(RectTransform page, HudRoot hud, ItemTooltip tooltip)
    {
        TabButtonUI hands = TextTab("Hands Tab", page, 0, 0, "Hands", out int handsWidth);
        TabButtonUI bench = TextTab("Workbench Tab", page, handsWidth + 3, 0, "Workbench", out _);

        RectTransform grid = Box("Grid", page, 0, 29, 4 * 64 + 3 * 3, 3 * 64 + 2 * 2);
        GridLayoutGroup layout = grid.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(64, 64);
        layout.spacing = new Vector2(3, 2);
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = 4;

        Image cellImage = Img("Blueprint", grid, S("slot_64"), 0, 0);
        cellImage.raycastTarget = true;
        NoNavigation(cellImage.gameObject.AddComponent<Button>());
        cellImage.gameObject.AddComponent<CanvasGroup>();
        BlueprintCellUI cell = cellImage.gameObject.AddComponent<BlueprintCellUI>();
        Wire(cell, ("icon", CenteredIcon(cellImage.transform)), ("selectedMark", SelectedBorder(cellImage.transform, 64, 64)));
        cellImage.gameObject.SetActive(false);

        // hovered blueprint: name at mockup 933,113, ingredients listed under it
        // (each row: a 32px icon box -- a 16px item icon at 2x -- with the label beside it)
        const int rowHeight = 34;
        RectTransform details = Box("Details", page, 345, 28 - CapTop(Big), 0, 0);
        TMP_Text name = Text("Name", details, "Campfire", 0, 0, 300, Big, White, outline: true);
        RectTransform list = Box("Ingredients", details, 0, CapTop(Big) + Cap(Big) + 8, 0, 0);
        RectTransform row = Box("Ingredient", list, 0, 0, 300, 32);
        Image rowIcon = Img("Icon", row, null, 0, 0);
        rowIcon.rectTransform.sizeDelta = new Vector2(32, 32);
        TMP_Text rowLabel = Text("Label", row, "2 Stick", 38, (32 - Cap(Small)) / 2 - CapTop(Small), 260, Small, White, outline: true);
        IngredientRowUI rowUi = row.gameObject.AddComponent<IngredientRowUI>();
        Wire(rowUi, ("icon", rowIcon), ("label", rowLabel), ("iconBox", new Vector2(32, 32)));
        row.gameObject.SetActive(false);
        details.gameObject.SetActive(false);

        // under the ingredients, at the bottom of the grid's height: the crafting-time bar
        // (with the recipe's time over its right end) and the Craft button under it
        const int craftX = 345, craftW = 255, barY = 180, barH = 6;
        RectTransform craftBar = Box("Craft Bar", page, craftX, barY, craftW, barH);
        Image barBack = Img("Back", craftBar, S("ui_pixel"), 0, 0);
        barBack.rectTransform.sizeDelta = new Vector2(craftW, barH);
        barBack.color = Track;
        Image barFill = Filled("Fill", craftBar, S("ui_pixel"), 0, 0);
        barFill.rectTransform.sizeDelta = new Vector2(craftW, barH);
        barFill.color = Ember;
        barFill.fillAmount = 0f;
        TMP_Text craftTime = Text("Time", craftBar, "1 s", 0, -6 - Cap(Small) - CapTop(Small), craftW, Small, Light,
                                  outline: true, align: TextAlignmentOptions.TopRight);
        TabButtonUI craft = TextTab("Craft Button", page, craftX, barY + barH + 8, "Craft", out _);

        CraftingTabUI ui = page.gameObject.AddComponent<CraftingTabUI>();
        Wire(ui, ("root", hud), ("handsTab", hands), ("workbenchTab", bench), ("grid", grid),
             ("cellTemplate", cell), ("details", details.gameObject), ("nameText", name),
             ("ingredientList", list), ("rowTemplate", rowUi), ("rowHeight", (float)rowHeight),
             ("craftButton", craft), ("craftFill", barFill), ("craftTimeText", craftTime));

        // the bag under the grid, where the Player tab has it, to see the ingredients
        BuildBag(page, hud, tooltip, 240);
        return ui;
    }

    // mockup Skills page at 1194,84 (shifted onto the Player page's origin)
    static void BuildSkillsPage(RectTransform page, HudRoot hud)
    {
        string[] names = { "Axe", "Sword", "Pickaxe", "Wand", "Bow" };
        ToolKind[] kinds = { ToolKind.Axe, ToolKind.Sword, ToolKind.Pickaxe, ToolKind.Wand, ToolKind.Bow };
        var tabs = new Object[names.Length];
        int x = 0;
        for (int i = 0; i < names.Length; i++)
        {
            tabs[i] = TextTab(names[i] + " Tab", page, x, 0, names[i], out int width);
            x += width + 3;
        }

        Image icon = Img("Weapon Icon", page, S("icon_weapon_axe"), 142, 41);

        Image xpFill = Filled("Weapon XP Fill", page, S("bar_xp_fill"), 89, 80);
        Img("Weapon XP Frame", page, S("bar_xp_frame"), 88, 79);
        TMP_Text level = Text("Weapon Level", page, "1", 209, 76 - CapTop(Big), 40, Big, White, outline: true);
        TMP_Text points = Text("Points", page, "Points: 0", 100, 94 - CapTop(Big), 140, Big, White, outline: true);

        RectTransform treeRect = Box("Tree", page, 77, 113, 0, 0);
        SkillNodeUI small = NodeTemplate("Small Node", treeRect, S("node_small"));
        SkillNodeUI big = NodeTemplate("Big Node", treeRect, S("slot_64"));
        Image line = Img("Line", treeRect, S("ui_pixel"), 0, 0);
        line.gameObject.SetActive(false);
        SkillTreeUI tree = treeRect.gameObject.AddComponent<SkillTreeUI>();
        Wire(tree, ("smallTemplate", small), ("bigTemplate", big), ("lineTemplate", line));

        SkillsTabUI ui = page.gameObject.AddComponent<SkillsTabUI>();
        Wire(ui, ("root", hud), ("weaponTabs", tabs), ("weaponKinds", kinds), ("weaponIcon", icon),
             ("xpFill", xpFill), ("levelText", level), ("pointsText", points), ("tree", tree));
    }

    static SkillNodeUI NodeTemplate(string name, Transform parent, Sprite frame)
    {
        Image box = Img(name, parent, frame, 0, 0);
        box.raycastTarget = true;
        NoNavigation(box.gameObject.AddComponent<Button>());
        box.gameObject.AddComponent<CanvasGroup>();
        Vector2 size = box.rectTransform.sizeDelta;
        Image icon = CenteredIcon(box.transform);   // a spell's icon (big node); hidden when none
        // "0/2" in the bottom-right corner (mockup: 3px in from the right, 4 up)
        TMP_Text rank = Text("Rank", box.transform, "0/2", 0, (int)size.y - 4 - Cap(Small) - CapTop(Small), (int)size.x - 2,
                             Small, White, align: TextAlignmentOptions.TopRight);
        SkillNodeUI ui = box.gameObject.AddComponent<SkillNodeUI>();
        Wire(ui, ("rankText", rank), ("icon", icon), ("iconBox", size - new Vector2(16, 16)));
        box.gameObject.SetActive(false);
        return ui;
    }

    // --- action bar (not in the mockup; built from its action_slot cut), anchored
    // bottom-centre: Skill 1, Skill 2, Main Hand, Off Hand and the Quickslot, 96 apart
    // around the screen's centre, each with its key / mouse hint above it; the two
    // loadout sets small to the right; the scroll hint (swap sets) left of it and the
    // "Q Drop" hint (shown while carrying) under it ---

    const int ActionSlotStep = 96;
    const int ActionBarBottom = 1052;
    const int ActionSlotWidth = 80;

    static void BuildActionBar(Transform parent, HudRoot hud, ItemTooltip tooltip)
    {
        RectTransform bar = Child("Action Bar", parent);
        Stretch(bar);

        // Skill 1, Skill 2 | Quickslot: three slots, centred. The hands are not on the bar.
        int x0 = ActionBarCentre - (3 * ActionSlotStep - (ActionSlotStep - ActionSlotWidth)) / 2;
        int X(int i) => x0 + i * ActionSlotStep;

        ActionSlotUI skill1 = ActionSlot("Skill 1", bar, X(0), S("key_1"));
        ActionSlotUI skill2 = ActionSlot("Skill 2", bar, X(1), S("key_2"));
        var skillGroups = new Object[]
        {
            skill1.gameObject.AddComponent<CanvasGroup>(),
            skill2.gameObject.AddComponent<CanvasGroup>(),
        };

        // the Quickslot: a food from the bag (dropped onto it), eaten with R or a click;
        // R has no key cut, so its hint is text
        Image quick = Bottom("Quickslot", bar, S("action_slot"), X(2), ActionBarBottom);
        quick.raycastTarget = true;   // drops, clicks and the tooltip's hover
        Image quickIcon = CenteredIcon(quick.transform);
        Image quickCooldown = CooldownOverlay(quick.transform);
        TMP_Text quickCount = CountText(quick.transform);
        Text("Key Hint", quick.transform, "R", 0, -4 - CapTop(Big) - Cap(Big), ActionSlotWidth, Big, White,
             outline: true, align: TextAlignmentOptions.Top);
        Wire(quick.gameObject.AddComponent<ItemHoverTooltip>(), ("tooltip", tooltip));
        Wire(quick.gameObject.AddComponent<QuickslotUI>(), ("root", hud), ("icon", quickIcon),
             ("cooldown", quickCooldown), ("countText", quickCount));

        // "Q Drop", shown only while the hands carry something
        RectTransform drop = Bottom("Drop Hint", bar, null, ActionBarCentre - 32, 1077).rectTransform;
        Object.DestroyImmediate(drop.GetComponent<Image>());
        drop.sizeDelta = new Vector2(64, 22);
        Img("Q", drop, S("key_q"), 0, 0);
        Text("Drop", drop, "Drop", 27, (22 - Cap(Small)) / 2 - CapTop(Small), 40, Small, Black);

        ActionBarUI ui = bar.gameObject.AddComponent<ActionBarUI>();
        Wire(ui, ("root", hud), ("leftAction", skill1), ("rightAction", skill2),
             ("skillGroups", skillGroups), ("dropHint", drop.gameObject));
    }

    // An action slot's cooldown: a half-black overlay over its inside that drains from the top.
    static Image CooldownOverlay(Transform slot)
    {
        Image cooldown = Img("Cooldown", slot, S("ui_pixel"), 2, 2);
        cooldown.rectTransform.sizeDelta = new Vector2(76, 60);
        cooldown.color = new Color(0, 0, 0, 0.5f);
        cooldown.type = Image.Type.Filled;
        cooldown.fillMethod = Image.FillMethod.Vertical;
        cooldown.fillOrigin = (int)Image.OriginVertical.Top;
        cooldown.fillAmount = 0;
        cooldown.enabled = false;
        return cooldown;
    }

    // A stack count in the box's bottom-right corner (bag slots, the Quickslot).
    static TMP_Text CountText(Transform box)
    {
        TMP_Text count = Text("Count", box, "", 0, 0, 0, Big, White, outline: true,
                              align: TextAlignmentOptions.BottomRight);
        RectTransform rt = count.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
        rt.sizeDelta = new Vector2(60, 30);
        rt.anchoredPosition = new Vector2(-4, 4);
        return count;
    }

    // A skill slot: an action_slot with its key hint centred 4px above it.
    static ActionSlotUI ActionSlot(string name, Transform parent, int x, Sprite hint)
    {
        Image frame = Bottom(name, parent, S("action_slot"), x, ActionBarBottom);
        Image icon = CenteredIcon(frame.transform);
        Image cooldown = CooldownOverlay(frame.transform);

        // lit while this slot's spell is armed; drawn over the cooldown
        Image armed = Img("Armed", frame.transform, S("slot_armed_frame"), 0, 0);
        armed.enabled = false;

        Vector2 size = hint.rect.size;
        Img("Key Hint", frame.transform, hint, (ActionSlotWidth - (int)size.x) / 2, -(int)size.y - 4);

        frame.raycastTarget = true;   // a spell is dropped onto the slot
        ActionSlotUI ui = frame.gameObject.AddComponent<ActionSlotUI>();
        Wire(ui, ("icon", icon), ("cooldown", cooldown), ("armed", armed));
        return ui;
    }

    // ------------------------------------------------------------- scene

    static void InstallInScene(GameObject prefab)
    {
        var gsm = Object.FindFirstObjectByType<GameStateManager>(FindObjectsInactive.Include);
        if (gsm == null || gsm.mainMenuPanel == null)
        {
            Debug.LogError("[HudBuilder] Open Camp.unity first (needs its GameStateManager to find the canvas).");
            return;
        }
        Transform canvas = gsm.mainMenuPanel.transform.parent;

        // old UI: the journal, the 2-slot inventory bar, the health/warmth player bar
        foreach (string old in new[] { "JournalPanel", "InventoryBar", "PlayerBar", "HUD" })
        {
            Transform t = canvas.Find(old);
            while (t != null)
            {
                Object.DestroyImmediate(t.gameObject);
                t = canvas.Find(old);
            }
        }
        GameObjectUtility.RemoveMonoBehavioursWithMissingScript(canvas.gameObject);   // HealthRender, JournalUI

        var hud = (GameObject)PrefabUtility.InstantiatePrefab(prefab, canvas);
        hud.transform.SetSiblingIndex(0);   // under the pause / game over / menu panels

        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        EditorSceneManager.SaveScene(canvas.gameObject.scene);
    }

    // ------------------------------------------------------------- helpers

    static Sprite S(string name)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SpriteDir + name + ".png");
        if (sprite == null) Debug.LogError($"[HudBuilder] Missing sprite {name} (run Tools/gen_hud_sprites.py)");
        return sprite;
    }

    // The silhouette saying what an empty box takes, centred in it.
    static Image SlotIcon(Image box, string name)
    {
        Vector2 frame = box.rectTransform.sizeDelta;
        int size = Mathf.Min((int)frame.x, (int)frame.y) - (frame.y < 64 ? 10 : 20);
        Image ph = Img("Placeholder", box.transform, S(name), ((int)frame.x - size) / 2, ((int)frame.y - size) / 2);
        ph.rectTransform.sizeDelta = new Vector2(size, size);
        return ph;
    }

    static RectTransform Child(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // A 2px ember border over a w x h box (inactive until shown): a selected blueprint.
    static GameObject SelectedBorder(Transform parent, int w, int h)
    {
        RectTransform mark = Box("Selected", parent, 0, 0, w, h);
        const int t = 2;
        foreach ((int x, int y, int bw, int bh) in new[] { (0, 0, w, t), (0, h - t, w, t), (0, 0, t, h), (w - t, 0, t, h) })
        {
            Image edge = Img("Edge", mark, S("ui_pixel"), x, y);
            edge.rectTransform.sizeDelta = new Vector2(bw, bh);
            edge.color = Ember;
        }
        mark.gameObject.SetActive(false);
        return mark.gameObject;
    }

    // Rect at mockup-style coordinates: top-left of the parent, y down.
    static RectTransform Box(string name, Transform parent, int x, int y, int w, int h)
    {
        RectTransform rt = Child(name, parent);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    static Image Img(string name, Transform parent, Sprite sprite, int x, int y)
    {
        Vector2 size = sprite != null ? sprite.rect.size : Vector2.zero;
        RectTransform rt = Box(name, parent, x, y, (int)size.x, (int)size.y);
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        return img;
    }

    static Image Filled(string name, Transform parent, Sprite sprite, int x, int y)
    {
        Image img = Img(name, parent, sprite, x, y);
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Horizontal;
        img.fillOrigin = (int)Image.OriginHorizontal.Left;
        return img;
    }

    // Action-bar element given by its mockup left x and bottom y, anchored to the
    // screen's bottom centre so the group stays centred at every resolution.
    static Image Bottom(string name, Transform parent, Sprite sprite, int x, int bottom)
    {
        Image img = Img(name, parent, sprite, 0, 0);
        RectTransform rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = Vector2.zero;
        rt.anchoredPosition = new Vector2(x - ActionBarCentre, 1080 - bottom);
        return img;
    }

    // An item box's meter bar (a torch's fuel; durability later): bottom-centred, 4px
    // above the box's 2px bottom border, hidden until the item has a meter (ItemMeterUI).
    static ItemMeterUI ItemMeter(Image box)
    {
        Vector2 size = box.sprite.rect.size;
        Sprite frameSprite = S("bar_item_frame");
        int w = (int)frameSprite.rect.width, h = (int)frameSprite.rect.height;
        int x = ((int)size.x - w) / 2, y = (int)size.y - 2 - 4 - h;

        Image fill = Filled("Meter Fill", box.transform, S("bar_item_fill"), x + 1, y + 1);
        Image frame = Img("Meter Frame", box.transform, frameSprite, x, y);
        fill.enabled = frame.enabled = false;

        ItemMeterUI ui = fill.gameObject.AddComponent<ItemMeterUI>();
        Wire(ui, ("fill", fill), ("frame", frame));
        return ui;
    }

    static Image CenteredIcon(Transform parent)
    {
        RectTransform rt = Child("Icon", parent);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = Vector2.zero;
        Image img = rt.gameObject.AddComponent<Image>();
        img.raycastTarget = false;
        img.enabled = false;
        return img;
    }

    static TMP_Text Text(string name, Transform parent, string text, int x, int y, int w, int size, Color color,
                         bool outline = false, TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
    {
        RectTransform rt = Box(name, parent, x, y, w, size * 2);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.fontStyle = FontStyles.Normal;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        t.text = text;
        if (outline)
        {
            // a soft drop shadow keeps light text readable over the world
            var shadow = rt.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.7f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
        }
        return t;
    }

    static TabButtonUI Tab(string name, Transform parent, string kind, int x, int y, Sprite icon, int iconX, int iconY,
                           int scale = 1)
    {
        TabButtonUI tab = TabBase(name, parent, kind, x, y);
        Img("Icon", tab.transform, icon, iconX, iconY).rectTransform.sizeDelta *= scale;
        return tab;
    }

    // Sub-tab with a small white label centred on it (whole pixels, so the bitmap
    // font stays crisp). The frame is 9-sliced: it keeps the mockup's 56px width
    // unless the label needs more, then grows to the label plus padding.
    const int SubTabMinWidth = 56;
    const int SubTabPadding = 8;

    static TabButtonUI TextTab(string name, Transform parent, int x, int y, string label, out int width)
    {
        TabButtonUI tab = TabBase(name, parent, "subtab", x, y);
        var rt = (RectTransform)tab.transform;
        TMP_Text t = Text("Label", tab.transform, label, 0, 0, 200, Small, White);
        int textWidth = Mathf.CeilToInt(t.GetPreferredValues(label).x) - Small / 8;   // minus the last advance's trailing gap

        width = Mathf.Max(SubTabMinWidth, textWidth + 2 * SubTabPadding);
        tab.GetComponent<Image>().type = Image.Type.Sliced;
        rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);

        int top = ((int)rt.sizeDelta.y - Cap(Small)) / 2;
        ((RectTransform)t.transform).anchoredPosition = new Vector2((width - textWidth) / 2, -(top - CapTop(Small)));
        return tab;
    }

    static TabButtonUI TabBase(string name, Transform parent, string kind, int x, int y)
    {
        Image img = Img(name, parent, S(kind + "_unselected"), x, y);
        img.raycastTarget = true;
        NoNavigation(img.gameObject.AddComponent<Button>());
        img.gameObject.AddComponent<CanvasGroup>();
        TabButtonUI tab = img.gameObject.AddComponent<TabButtonUI>();
        Wire(tab, ("selectedSprite", S(kind + "_selected")), ("unselectedSprite", S(kind + "_unselected")));
        return tab;
    }

    // No keyboard/gamepad navigation: WASD would otherwise move focus between
    // buttons and Space/Enter re-press the last one (e.g. crafting again).
    static void NoNavigation(Button button)
    {
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = button.colors;
        colors.disabledColor = Color.white;   // disabled tabs dim through their CanvasGroup instead
        button.colors = colors;
    }

    // Assign serialized fields by name (they're private [SerializeField]s).
    static void Wire(Object target, params (string field, object value)[] fields)
    {
        var so = new SerializedObject(target);
        foreach ((string field, object value) in fields)
        {
            SerializedProperty p = so.FindProperty(field);
            if (p == null) { Debug.LogError($"[HudBuilder] {target.GetType().Name} has no field '{field}'"); continue; }

            switch (value)
            {
                case Object[] objects:
                    p.arraySize = objects.Length;
                    for (int i = 0; i < objects.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = objects[i];
                    break;
                case ToolKind[] kinds:
                    p.arraySize = kinds.Length;
                    for (int i = 0; i < kinds.Length; i++) p.GetArrayElementAtIndex(i).intValue = (int)kinds[i];
                    break;
                case Object o: p.objectReferenceValue = o; break;
                case Enum e: p.intValue = Convert.ToInt32(e); break;
                case int i: p.intValue = i; break;
                case bool b: p.boolValue = b; break;
                case float f: p.floatValue = f; break;
                case Vector2 v: p.vector2Value = v; break;
                default: Debug.LogError($"[HudBuilder] Unsupported value for {field}"); break;
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
