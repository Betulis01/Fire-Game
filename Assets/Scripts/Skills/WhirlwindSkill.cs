using System;
using UnityEngine;

// Sword spell: Whirlwind (after the Warrior ability of the same name). One quick turn
// of the body with the sword held out -- the "whirlwind" clip -- whose OnWhirlwindHit
// Animation Event strikes everything around the player at once, 360 degrees out to
// `radius`, with the sword's light attack (scaled by damageMultiplier). It hits the
// nearest few characters (never trees or ore): 2 / 3 / 4 targets at rank 1 / 2 / 3 of
// its skill node (targetsByRank), each at full damage, so it is the sword's answer to
// a crowd rather than a cleave. Hits run through the normal pipeline (Hurtbox ->
// Health, ToolDamageFilter, knockback away from the player), so they earn sword XP.
// The player can keep moving during the turn. Lives in Prefabs/Skills/Whirlwind.prefab
// (see ActiveSkill); the axe's looping spin is the Bladestorm.
public class WhirlwindSkill : ActiveSkill
{
    public const string HitEvent = "OnWhirlwindHit";

    [Header("Turn")]
    [Tooltip("Animator state played; its clip is one quick turn with an OnWhirlwindHit event.")]
    [SerializeField] string state = "whirlwind";
    [Tooltip("Strike radius around the player.")]
    [SerializeField] float radius = 1.2f;   // arm + sword reach, plus a hurtbox's worth
    [Tooltip("Targets the turn hits at each rank of its skill node (rank 1 first).")]
    [SerializeField] int[] targetsByRank = { 2, 3, 4 };
    [SerializeField] float damageMultiplier = 1f;
    [Tooltip("Seconds from cast until it can be cast again.")]
    [SerializeField] float cooldown = 0f;

    Tool tool;            // the sword that's turning; null when not casting
    float readyAt;

    // For the audio layer (on this skill's prefab): the cast starting, and the strike
    // (how many it hit).
    public event Action Started;
    public event Action<StrikeResult> Struck;

    public override float Cooldown01 => cooldown > 0f ? Mathf.Clamp01((readyAt - Time.time) / cooldown) : 0f;

    int MaxTargets
    {
        get
        {
            if (targetsByRank == null || targetsByRank.Length == 0) return 1;
            int i = Mathf.Clamp(Rank - 1, 0, targetsByRank.Length - 1);
            return Mathf.Max(1, targetsByRank[i]);
        }
    }

    public override bool TryActivate(GameObject caster, HandSide side)
    {
        if (Time.time < readyAt || animator.IsAttacking) return false;

        GameObject item = hands.ActiveItem(side);
        if (item == null || !item.TryGetComponent(out Tool sword) || sword.kind != Weapon) return false;
        if (!item.TryGetComponent(out MeleeWeapon _)) return false;

        if (!animator.PlayCast(state, 1, mirrored: side == HandSide.Left)) return false;

        tool = sword;
        readyAt = Time.time + cooldown;
        Started?.Invoke();
        return true;
    }

    // The whirlwind clip's event, once per cast.
    public override void OnAnimationEvent(string function)
    {
        if (function != HitEvent || tool == null) return;

        Tool sword = tool;
        tool = null;
        // the sword left the hand mid-turn (dropped, swapped): nothing to strike with
        if (!sword.TryGetComponent(out MeleeWeapon melee) || !IsHeld(sword.gameObject)) return;

        // the sword's light attack at damageMultiplier; no recoil: the turn hits from
        // every side at once. Every target takes full damage (secondary damage 1).
        AttackData attack = sword.GetAttack(false, stats).Scaled(damageMultiplier).WithoutRecoil();
        StrikeShape turn = new(radius, 360f, MaxTargets, 1f);
        TargetQuery query = melee.Query(user, Origin, Vector2.right, turn, sword.kind, TargetScoring.Distance);
        query.charactersOnly = true;   // a spell, not a chop: it never strikes trees or ore
        Struck?.Invoke(melee.Strike(attack, query));
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.95f, 0.75f, 0.35f);
        Gizmos.DrawWireSphere(user != null ? Origin.ToWorld(user.transform.position.y) : transform.position, radius);
    }
}
