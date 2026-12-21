using UnityEngine;

// The X in a panel's top-right corner: closes that panel (the menu, the workbench's or
// the open chest's) the way Esc would.
[RequireComponent(typeof(TabButtonUI))]
public class PanelCloseUI : MonoBehaviour
{
    public enum Target { Menu, Workbench, Chest }

    [SerializeField] Target target;

    void Awake() => GetComponent<TabButtonUI>().Clicked += Close;

    void Close()
    {
        switch (target)
        {
            case Target.Menu: if (HudMenu.Instance != null) HudMenu.Instance.Close(); break;
            case Target.Workbench: if (HudMenu.Instance != null) HudMenu.Instance.CloseWorkbench(); break;
            case Target.Chest: if (ChestPanelUI.Instance != null) ChestPanelUI.Instance.Close(); break;
        }
    }
}
