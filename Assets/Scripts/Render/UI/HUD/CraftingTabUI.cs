using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Opened at a station (ShowStation) it lists only that station's recipes, without the
// sub-tabs.
// Crafting tab: sub-tabs "Hands" (recipes that need no workbench) and "Workbench",
// over a grid of blueprint boxes built from the player's RecipeBook. Clicking a box
// selects it and shows the recipe's name and ingredients to the right of the grid,
// with a Craft button under them and the crafting-time bar above the button. Craft
// starts the recipe's craftTime on CraftingController; when it ends the recipe is
// crafted (a Placeable recipe then closes the menu so the placement ghost can be
// aimed). Leaving the tab cancels a craft it started. Craftability is re-checked a
// few times a second while the tab is open, since it depends on what's held and
// what's nearby.
public class CraftingTabUI : MonoBehaviour
{
    [SerializeField] HudRoot root;
    [SerializeField] TabButtonUI handsTab;
    [SerializeField] TabButtonUI workbenchTab;
    [SerializeField] RectTransform grid;              // GridLayoutGroup
    [SerializeField] BlueprintCellUI cellTemplate;    // inactive child of the grid

    [Header("Details (selected blueprint)")]
    [SerializeField] GameObject details;
    [SerializeField] TMP_Text nameText;
    [SerializeField] RectTransform ingredientList;
    [SerializeField] IngredientRowUI rowTemplate;     // inactive child of ingredientList
    [SerializeField] float rowHeight = 20f;

    [Header("Craft (under the details)")]
    [SerializeField] TabButtonUI craftButton;
    [SerializeField] Image craftFill;                 // Filled, horizontal: the craft's progress
    [SerializeField] TMP_Text craftTimeText;          // the selected recipe's craft time

    [SerializeField] float refreshInterval = 0.25f;

    readonly List<BlueprintCellUI> cells = new();
    readonly List<IngredientRowUI> rows = new();
    BlueprintCellUI selected;
    bool selectedAvailable;
    bool startedCraft;   // the craft running now was started here
    CraftingController subscribed;   // whose CraftCompleted we listen to (the player may spawn late)
    bool workbench;
    bool atStation;
    float nextRefresh;

    CraftingController Crafting => root != null ? root.Crafting : null;

    void Awake()
    {
        handsTab.Clicked += () => { UiSfx.Play(UiSound.Subtab); SelectLocation(false); };
        workbenchTab.Clicked += () => { UiSfx.Play(UiSound.Subtab); SelectLocation(true); };
        craftButton.Clicked += OnCraft;
        cellTemplate.gameObject.SetActive(false);
        rowTemplate.gameObject.SetActive(false);
    }

    void OnEnable()
    {
        Subscribe();
        SelectLocation(workbench);
    }

    void OnDisable()
    {
        if (subscribed != null)
        {
            subscribed.CraftCompleted -= OnCraftCompleted;
            if (startedCraft && subscribed.Current != null) subscribed.CancelCraft();
            subscribed = null;
        }
        startedCraft = false;
    }

    void Subscribe()
    {
        CraftingController crafting = Crafting;
        if (crafting == subscribed) return;
        if (subscribed != null) subscribed.CraftCompleted -= OnCraftCompleted;
        subscribed = crafting;
        if (subscribed != null) subscribed.CraftCompleted += OnCraftCompleted;
    }

    void Update()
    {
        Subscribe();
        UpdateCraftBar();
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + refreshInterval;
        RefreshAvailability();
    }

    // The workbench's own menu: its recipes only, no Hands tab to switch to.
    public void ShowStation()
    {
        atStation = true;
        SetTabsShown(false);
        SelectLocation(true);
    }

    // Back to the ordinary menu (the panel closed).
    public void LeaveStation()
    {
        if (!atStation) return;
        atStation = false;
        workbench = false;
        SetTabsShown(true);
    }

    void SetTabsShown(bool on)
    {
        handsTab.gameObject.SetActive(on);
        workbenchTab.gameObject.SetActive(on);
    }

    public void SelectLocation(bool atWorkbench)
    {
        workbench = atWorkbench;
        handsTab.SetSelected(!workbench);
        workbenchTab.SetSelected(workbench);
        Rebuild();
    }

    void Rebuild()
    {
        foreach (BlueprintCellUI c in cells) Destroy(c.gameObject);
        cells.Clear();
        selected = null;

        CraftingController crafting = Crafting;
        if (crafting != null && crafting.book != null)
            foreach (Recipe recipe in crafting.book.recipes)
            {
                if (recipe == null) continue;
                bool needsWorkbench = (recipe.requiredStation & StationType.Workbench) != 0;
                if (needsWorkbench != workbench) continue;

                BlueprintCellUI cell = Instantiate(cellTemplate, grid);
                cell.gameObject.SetActive(true);
                cell.Set(recipe);
                cell.Clicked += OnClickCell;
                cell.HoverStarted += _ => UiSfx.Play(UiSound.Hover, 0.5f);
                cells.Add(cell);
            }

        // the recipe being crafted stays selected; otherwise the first one
        BlueprintCellUI first = cells.Count > 0 ? cells[0] : null;
        if (crafting != null && crafting.Current != null)
            first = cells.Find(c => c.Recipe == crafting.Current) ?? first;
        Select(first);

        nextRefresh = 0f;
        RefreshAvailability();
    }

    void RefreshAvailability()
    {
        CraftingController crafting = Crafting;
        if (crafting == null) return;

        StationType stations = crafting.NearbyStationTypes();
        selectedAvailable = false;
        foreach (BlueprintCellUI cell in cells)
        {
            bool available = crafting.StationSatisfied(cell.Recipe, stations) && crafting.HasIngredients(cell.Recipe);
            cell.SetAvailable(available);
            if (cell == selected) selectedAvailable = available;
        }
        UpdateCraftButton();
    }

    void OnClickCell(BlueprintCellUI cell)
    {
        if (cell == selected) return;
        UiSfx.Play(UiSound.Click);
        Select(cell);
        RefreshAvailability();
    }

    void Select(BlueprintCellUI cell)
    {
        if (selected != null) selected.SetSelected(false);
        selected = cell;
        if (selected != null) selected.SetSelected(true);
        ShowDetails(selected != null ? selected.Recipe : null);
        UpdateCraftBar();
    }

    void OnCraft()
    {
        CraftingController crafting = Crafting;
        if (crafting == null || selected == null || crafting.Current != null) return;
        UiSfx.Play(UiSound.Click);
        startedCraft = true;   // set first: a 0 s craft completes inside BeginCraft
        if (!crafting.BeginCraft(selected.Recipe)) startedCraft = false;
        UpdateCraftButton();
    }

    void OnCraftCompleted(Recipe recipe, bool crafted)
    {
        bool mine = startedCraft;
        startedCraft = false;
        if (mine && crafted && recipe.kind == RecipeKind.Placeable && HudMenu.Instance != null) HudMenu.Instance.CloseAll();
        else RefreshAvailability();
    }

    void UpdateCraftButton()
    {
        CraftingController crafting = Crafting;
        craftButton.SetInteractable(selected != null && selectedAvailable && crafting != null && crafting.Current == null);
    }

    void UpdateCraftBar()
    {
        CraftingController crafting = Crafting;
        bool running = crafting != null && selected != null && crafting.Current == selected.Recipe;
        craftFill.fillAmount = running ? crafting.Progress : 0f;
        UpdateCraftButton();
    }

    void ShowDetails(Recipe recipe)
    {
        details.SetActive(recipe != null);
        craftButton.gameObject.SetActive(recipe != null);
        craftFill.transform.parent.gameObject.SetActive(recipe != null);
        if (recipe == null) return;

        nameText.text = recipe.displayName;
        if (craftTimeText != null)
            craftTimeText.text = recipe.craftTime > 0f ? $"{recipe.craftTime:0.#} s" : "";

        int count = recipe.ingredients != null ? recipe.ingredients.Length : 0;
        while (rows.Count < count)
        {
            IngredientRowUI row = Instantiate(rowTemplate, ingredientList);
            var rt = (RectTransform)row.transform;
            rt.anchoredPosition = new Vector2(0f, -rows.Count * rowHeight);
            rows.Add(row);
        }

        for (int i = 0; i < rows.Count; i++)
        {
            bool used = i < count && recipe.ingredients[i].item != null;
            rows[i].gameObject.SetActive(used);
            if (used) rows[i].Set(recipe.ingredients[i]);
        }
    }
}
