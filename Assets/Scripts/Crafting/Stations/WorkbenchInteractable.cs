using UnityEngine;

// E at the workbench opens its own panel (to the right of the menu) with its recipes only, or closes it again.
// Being near it is what unlocks the workbench recipes (Station, CraftingController).
public class WorkbenchInteractable : Interactable
{
    // E opening the crafting menu here, or closing it again (for the audio layer).
    public event System.Action Opened;
    public event System.Action Closed;

    public override bool Interact(PlayerController player)
    {
        HudMenu menu = HudMenu.Instance;
        if (menu == null) return false;
        if (menu.IsWorkbenchOpen)
        {
            menu.CloseWorkbench();
            Closed?.Invoke();
        }
        else
        {
            menu.OpenWorkbench();
            Opened?.Invoke();
        }
        return true;
    }
}
