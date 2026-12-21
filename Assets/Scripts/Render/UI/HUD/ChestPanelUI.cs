using TMPro;
using UnityEngine;

// The open chest's panel, beside the character menu: one ChestSlotUI per slot of the
// chest (the rest hidden). E at a chest toggles it (Chest.Interact), and it opens the
// character menu too, so the bag is there to drag from and into. It closes on E, on Esc
// (HudMenu), when the menu closes, or when the player walks off. One chest at a time;
// opening one also puts the workbench panel away, which sits in the same place.
public class ChestPanelUI : MonoBehaviour
{
    public static ChestPanelUI Instance { get; private set; }

    [SerializeField] HudRoot root;
    [SerializeField] GameObject panel;
    [SerializeField] ChestSlotUI[] slots;
    [SerializeField] TMP_Text title;
    [Tooltip("Walking farther than this from the chest (metres on the ground) closes it.")]
    [SerializeField] float closeDistance = 3f;

    Chest chest;

    public Chest Chest => chest;
    public Inventory Inventory => root != null ? root.Inventory : null;
    public bool IsOpen => chest != null;

    void Awake()
    {
        Instance = this;
        for (int i = 0; i < slots.Length; i++) slots[i].Bind(this, i);
        panel.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (!IsOpen) return;
        GameObject player = root != null ? root.Player : null;
        if (player != null && Vector2.Distance(player.transform.GroundPos(), chest.transform.GroundPos()) > closeDistance)
            Close();
    }

    public void Toggle(Chest target)
    {
        if (chest == target) Close();
        else Open(target);
    }

    public void Open(Chest target)
    {
        Close();
        chest = target;
        chest.SetOpen(true);
        chest.Changed += Refresh;

        HudMenu menu = HudMenu.Instance;
        if (menu != null)
        {
            menu.CloseWorkbench();
            if (!menu.IsOpen) menu.Open();
        }
        title.text = chest.DisplayName;
        panel.SetActive(true);
        Refresh();
    }

    public void Close()
    {
        if (chest == null) return;
        chest.Changed -= Refresh;
        chest.SetOpen(false);
        chest = null;
        panel.SetActive(false);
    }

    void Refresh()
    {
        int capacity = chest != null ? chest.Capacity : 0;
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i].gameObject.SetActive(i < capacity);
            slots[i].Set(chest != null ? chest.Item(i) : null, chest != null ? chest.Count(i) : 0);
        }
    }

    // A right click on a slot: the stack goes to the bag.
    public void QuickMove(int index)
    {
        if (chest == null) return;
        UiSfx.Play(chest.Withdraw(index, Inventory) ? UiSound.Place : UiSound.Denied);
    }

    // Dragged off the panel into the world: onto the ground at the aimed point.
    public void DropInWorld(int index)
    {
        if (chest != null && Inventory != null) chest.Spill(index, Inventory.WorldDropPoint());
    }
}
