using UnityEngine;

// Bottom action bar: Skill 1, Skill 2 and the R food Quickslot, centred.
//   [1 Skill][2 Skill]  |  [R Quickslot]
// Skills are the spells dragged onto the two skill slots (ActiveSkillSlots). The hands
// (Main / Off Hand, the loadout sets and the scroll hint) are NOT on the bar: they live
// on the Character window. While the hands carry something the skills dim (they can't be
// cast) and the "Q Drop" hint shows. While an aimed spell is armed (ActiveSkillSlots.Armed)
// the spell's slot lights its armed frame. Everything is placed explicitly by HudBuilder.
public class ActionBarUI : MonoBehaviour
{
    [SerializeField] HudRoot root;
    [SerializeField] ActionSlotUI leftAction;     // skill 1
    [SerializeField] ActionSlotUI rightAction;    // skill 2
    [SerializeField] CanvasGroup[] skillGroups;   // the two skill slots' groups, dimmed while carrying
    [SerializeField] GameObject dropHint;         // Q key + "Drop"; only while carrying

    [Tooltip("Alpha of the skill slots while the hands carry something.")]
    [SerializeField, Range(0f, 1f)] float carryingAlpha = 0.45f;

    Hands hands;
    ActiveSkillSlots skills;

    void OnEnable()
    {
        if (root == null) return;
        hands = root.Hands;
        skills = root.Skills;

        if (hands != null) hands.Changed += Redraw;
        if (skills != null)
        {
            skills.Changed += RedrawSkills;
            skills.ArmedChanged += RedrawArmed;
        }
        leftAction.BindSkillSlot(skills, 0);
        rightAction.BindSkillSlot(skills, 1);
        Redraw();
    }

    void OnDisable()
    {
        if (hands != null) hands.Changed -= Redraw;
        if (skills != null)
        {
            skills.Changed -= RedrawSkills;
            skills.ArmedChanged -= RedrawArmed;
        }
    }

    void Redraw()
    {
        bool carrying = hands != null && hands.IsCarrying;
        if (dropHint != null) dropHint.SetActive(carrying);
        foreach (CanvasGroup g in skillGroups)
            if (g != null) g.alpha = carrying ? carryingAlpha : 1f;
        RedrawSkills();
    }

    void RedrawSkills()
    {
        leftAction.SetSkill(skills != null ? skills.Skill(0) : null);
        rightAction.SetSkill(skills != null ? skills.Skill(1) : null);
        RedrawArmed();
    }

    void RedrawArmed()
    {
        ActiveSkill armed = skills != null ? skills.Armed : null;
        leftAction.SetArmed(armed != null && ReferenceEquals(skills.Skill(0), armed));
        rightAction.SetArmed(armed != null && ReferenceEquals(skills.Skill(1), armed));
    }
}
