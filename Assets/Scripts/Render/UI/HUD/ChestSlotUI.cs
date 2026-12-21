using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// One slot of the open chest's panel: the stack's icon and count. Drag it to a bag slot
// or the world, or right-click to send it to the bag; drop a bag stack on it to put that
// in the chest, or another chest slot to rearrange. Hovering shows the item's tooltip.
[RequireComponent(typeof(Button))]
public class ChestSlotUI : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler, IPointerClickHandler
{
    [SerializeField] Image icon;
    [SerializeField] TMP_Text countText;
    [SerializeField] ItemMeterUI meter;
    [SerializeField] Vector2 iconBox = new(56f, 56f);

    ChestPanelUI panel;
    int index;
    bool hasItem;
    bool dragging;

    public void Bind(ChestPanelUI owner, int slotIndex)
    {
        panel = owner;
        index = slotIndex;
    }

    public void Set(GameObject item, int count)
    {
        if (TryGetComponent(out ItemHoverTooltip hover)) hover.SetItem(item);
        if (meter != null) meter.Show(item);
        UiPixel.FitIntegerScale(icon, UiPixel.IconOf(item), iconBox);
        countText.text = count > 1 ? count.ToString() : "";
        hasItem = item != null;
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (e.button == PointerEventData.InputButton.Right && hasItem) panel.QuickMove(index);
    }

    public void OnBeginDrag(PointerEventData e)
    {
        if (!hasItem || panel == null || panel.Chest == null)
        {
            e.pointerDrag = null;   // nothing to drag: cancel
            return;
        }
        dragging = true;
        BagDrag.BeginChest(panel.Chest, index);
        if (DragIconUI.Instance != null) DragIconUI.Instance.Show(icon.sprite, e);
    }

    public void OnDrag(PointerEventData e)
    {
        if (dragging && DragIconUI.Instance != null) DragIconUI.Instance.Move(e);
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (!dragging) return;
        dragging = false;
        if (DragIconUI.Instance != null) DragIconUI.Instance.Hide();

        // unclaimed and released over no UI: into the world under the cursor
        bool claimed = BagDrag.End();
        bool intoWorld = e.pointerCurrentRaycast.gameObject == null;
        if (!claimed) UiDrop.Unclaimed(intoWorld);
        if (!claimed && intoWorld) panel.DropInWorld(index);
    }

    public void OnDrop(PointerEventData e)
    {
        Chest chest = panel != null ? panel.Chest : null;
        if (chest == null) return;

        if (BagDrag.Claim(out Inventory inv, out int from))
            UiSfx.Play(chest.Deposit(inv, from) ? UiSound.Place : UiSound.Denied);
        else if (BagDrag.ClaimChest(out Chest source, out int fromSlot))
        {
            if (source != chest) return;
            UiSfx.Play(UiSound.Swap);
            chest.Move(fromSlot, index);
        }
    }

    // the panel closing mid-drag
    void OnDisable()
    {
        if (!dragging) return;
        dragging = false;
        BagDrag.End();
        if (DragIconUI.Instance != null) DragIconUI.Instance.Hide();
    }
}
