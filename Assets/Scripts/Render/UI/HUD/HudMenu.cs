using UnityEngine;
using UnityEngine.EventSystems;

// The menu panel: one small panel over the world (never full screen, the rest of the
// screen stays visible and playable) with Character, Crafting and Skills pages, switched
// by the tabs at its top. F toggles it on the Character page -- or, while a placement
// ghost is following the cursor, cancels that instead. The workbench opens it on the
// Crafting page with only its own recipes (OpenWorkbench). Esc closes it through GameStateManager (TryClose), so
// Esc never both closes and pauses.
// The workbench has a panel of its own, to the right of that one (stationPanel): E at the
// workbench opens it without touching the Character / Crafting / Skills panel, so both
// can be up at once (the bag in it shows the ingredients).
public class HudMenu : MonoBehaviour
{
    public static HudMenu Instance { get; private set; }

    const int Character = 0, Crafting = 1;

    [SerializeField] GameObject panel;           // hidden while closed
    [SerializeField] GameObject[] pages;         // Character, Crafting, Skills
    [SerializeField] TabButtonUI[] tabs;         // one per page
    [SerializeField] CraftingTabUI crafting;     // the Crafting page's contents
    [SerializeField] GameObject stationPanel;    // the workbench's own panel; hidden while closed
    [SerializeField] CraftingTabUI stationCrafting;

    public bool IsOpen => panel.activeSelf;
    public bool IsWorkbenchOpen => stationPanel != null && stationPanel.activeSelf;

    // The panel opening and closing, for the audio layer.
    public event System.Action Opened;
    public event System.Action Closed;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        for (int i = 0; i < tabs.Length; i++)
        {
            int page = i;
            tabs[i].Clicked += () => { UiSfx.Play(UiSound.Tab); Show(page); };
        }
        panel.SetActive(false);
        if (stationPanel != null) stationPanel.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (!UserInput.Instance.Menu) return;
        if (PlacementGhost.CancelActive()) return;
        if (IsOpen) Close();
        else Open();
    }

    // F: the Character page.
    public void Open() => Show(Character);

    // The workbench: its own panel to the right, with only the workbench's recipes. The
    // Character / Crafting / Skills panel is left as it is.
    public void OpenWorkbench()
    {
        if (stationPanel == null || IsWorkbenchOpen) return;
        stationPanel.SetActive(true);
        if (stationCrafting != null) stationCrafting.ShowStation();
        UiSfx.Play(UiSound.Open);
    }

    public void CloseWorkbench()
    {
        if (!IsWorkbenchOpen) return;
        stationPanel.SetActive(false);
        UiSfx.Play(UiSound.Close);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    // Both panels (a placeable was crafted and the ghost needs aiming, Esc).
    public void CloseAll()
    {
        CloseWorkbench();
        Close();
    }

    public void Close()
    {
        bool was = IsOpen;
        panel.SetActive(false);
        if (ChestPanelUI.Instance != null) ChestPanelUI.Instance.Close();   // its bag is gone
        if (crafting != null) crafting.LeaveStation();
        if (was) { Closed?.Invoke(); UiSfx.Play(UiSound.Close); }
        // a clicked button stays "selected" otherwise, and Space/Enter would re-press it
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    // Close whatever is open; returns whether anything was (Esc handling).
    public bool TryClose()
    {
        if (!IsOpen && !IsWorkbenchOpen && !(ChestPanelUI.Instance != null && ChestPanelUI.Instance.IsOpen)) return false;
        CloseAll();
        return true;
    }

    void Show(int page)
    {
        bool was = IsOpen;
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].SetActive(i == page);
            tabs[i].SetSelected(i == page);
        }
        panel.SetActive(true);
        if (!was) { Opened?.Invoke(); UiSfx.Play(UiSound.Open); }
    }
}
