using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// One skill slot on the action bar (keys 1 / 2): shows the spell dragged onto it
// (ActiveSkillSlots), dimmed while no drawn hand can cast it, with a cooldown overlay
// that follows the skill's own cooldown. Drop a learned spell from a skill tree (or the
// other skill slot -- they swap) onto it, drag its spell off onto nothing to empty it.
// While an aimed spell is armed (ActionBarUI) the slot lights its armed frame (SetArmed).
// The hands are not on the bar any more: they live on the Character window's loadout.
public class ActionSlotUI : MonoBehaviour, IDropHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [SerializeField] Image icon;
    [SerializeField] Image cooldown;   // Filled, vertical, from the top
    [SerializeField] Image armed;      // the frame lit while this slot's spell is armed
    [SerializeField] Vector2 iconBox = new(56f, 56f);

    [Tooltip("Icon alpha of a skill slot's spell while no drawn hand can cast it.")]
    [SerializeField, Range(0f, 1f)] float uncastableAlpha = 0.4f;

    IActiveSkill skill;
    ActiveSkillSlots skillSlots;
    int skillIndex = -1;
    bool dragging;

    // the skill slots this slot shows and assigns, and which one it is (ActionBarUI)
    public void BindSkillSlot(ActiveSkillSlots slots, int index)
    {
        skillSlots = slots;
        skillIndex = index;
    }

    public void SetSkill(IActiveSkill newSkill)
    {
        skill = newSkill;
        UiPixel.FitIntegerScale(icon, skill?.Icon, iconBox);
        cooldown.enabled = skill != null;
        cooldown.fillAmount = 0f;
    }

    public void SetArmed(bool on)
    {
        if (armed != null) armed.enabled = on;
    }

    public void OnDrop(PointerEventData eventData)
    {
        if (skillSlots != null && BagDrag.ClaimSkill(out IActiveSkill dropped, out int _))
            UiSfx.Play(skillSlots.Assign(skillIndex, dropped) ? UiSound.SpellAssign : UiSound.Denied);
    }

    public void OnBeginDrag(PointerEventData e)
    {
        if (skillSlots == null || skill == null) { e.pointerDrag = null; return; }
        dragging = true;
        BagDrag.BeginSkill(skill, skillIndex);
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

        // a spell nobody took is taken off its slot
        bool claimed = BagDrag.End();
        if (!claimed && skillSlots != null)
        {
            skillSlots.Clear(skillIndex);
            UiSfx.Play(UiSound.Return, 1f, 0.85f);   // taken off the slot
        }
    }

    void Update()
    {
        // a weapon destroyed while slotted leaves a dead Unity object behind the
        // interface (interface == null can't see that), so test it as an Object
        if (skill is Object o && o == null) { SetSkill(null); return; }
        if (skill == null) return;
        cooldown.fillAmount = skill.Cooldown01;

        // castable changes with the hands and their locks (a thrown axe), so poll it
        bool castable = skillSlots == null || skillSlots.TryGetCaster(skill, out HandSide _);
        icon.color = new Color(1f, 1f, 1f, castable ? 1f : uncastableAlpha);
    }
}
