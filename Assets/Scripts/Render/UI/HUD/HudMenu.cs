using UnityEngine;
using UnityEngine.EventSystems;

// The floating windows: Character (F), Crafting and Skills. Never full screen -- each is a
// small panel over the world, the rest of the screen stays visible and playable.
// F toggles the Character window -- or, while a placement ghost is following the cursor,
// cancels that instead. Buttons in the Character window's header open Crafting and
// Skills beside it; the workbench opens Crafting on its own (OpenCrafting). Esc closes
// every window through GameStateManager (TryClose), so Esc never both closes and pauses.
public class HudMenu : MonoBehaviour
{
    public static HudMenu Instance { get; private set; }

    const int Character = 0, Crafting = 1, Skills = 2;

    [SerializeField] GameObject[] windows;       // Character, Crafting, Skills; hidden while closed
    [SerializeField] TabButtonUI craftingToggle; // in the Character window's header
    [SerializeField] TabButtonUI skillsToggle;
    [SerializeField] CraftingTabUI crafting;     // the Crafting window's contents

    public bool IsOpen
    {
        get
        {
            foreach (GameObject w in windows)
                if (w.activeSelf) return true;
            return false;
        }
    }

    // Any window opening from nothing, and the last one closing, for the audio layer.
    public event System.Action Opened;
    public event System.Action Closed;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        craftingToggle.Clicked += () => { UiSfx.Play(UiSound.Tab); Toggle(Crafting); };
        skillsToggle.Clicked += () => { UiSfx.Play(UiSound.Tab); Toggle(Skills); };
        foreach (GameObject w in windows) w.SetActive(false);
        RefreshToggles();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (!UserInput.Instance.Menu) return;
        if (PlacementGhost.CancelActive()) return;
        if (windows[Character].activeSelf) Close();
        else Open();
    }

    // F: the Character window (any other window that is open stays).
    public void Open() => Show(Character, true);

    // The workbench / hands: the Crafting window, at the Hands or Workbench recipes.
    public void OpenCrafting(bool atWorkbench)
    {
        Show(Crafting, true);
        if (crafting != null) crafting.SelectLocation(atWorkbench);
    }

    public void Close()
    {
        bool was = IsOpen;
        foreach (GameObject w in windows) w.SetActive(false);
        RefreshToggles();
        if (was) { Closed?.Invoke(); UiSfx.Play(UiSound.Close); }
        // a clicked button stays "selected" otherwise, and Space/Enter would re-press it
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    // Close if open; returns whether it was (Esc handling).
    public bool TryClose()
    {
        if (!IsOpen) return false;
        Close();
        return true;
    }

    void Toggle(int index) => Show(index, !windows[index].activeSelf);

    void Show(int index, bool on)
    {
        bool was = IsOpen;
        windows[index].SetActive(on);
        RefreshToggles();
        bool now = IsOpen;
        if (!was && now) { Opened?.Invoke(); UiSfx.Play(UiSound.Open); }
        else if (was && !now)
        {
            Closed?.Invoke();
            UiSfx.Play(UiSound.Close);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }
    }

    void RefreshToggles()
    {
        craftingToggle.SetSelected(windows[Crafting].activeSelf);
        skillsToggle.SetSelected(windows[Skills].activeSelf);
    }
}
