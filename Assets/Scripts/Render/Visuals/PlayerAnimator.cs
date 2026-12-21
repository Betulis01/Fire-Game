using System.Collections.Generic;
using UnityEngine;

// Drives the player's 3D model (ModelRig) by animator state name (no blend trees).
// The model turns to face the aim (mouse, or gamepad right stick) through
// ModelRig.SetFacing; movement only decides whether the run plays forward or
// backwards (moving away from the aim backpedals: "run_backwards" when the controller
// has such a state -- the run clip at speed -1 -- else the plain run).
//
// 3D state names (no direction prefix; see CONVERSION.md):
//   idle  run  [run_backwards]  hit  roll  whirlwind
//   attack_hack_l attack_hack_r   (axes, pickaxes, fists, anything without a style)
//   attack_slash_l attack_slash_r (swords: Tool.AttackStyle "slash")
//   attack_punch_l attack_punch_r (empty hands, ToolKind.Fist: Tool.AttackStyle "punch")
//   attack_bow_l attack_bow_r     (bows, ToolKind.Bow: Tool.AttackStyle "bow"; OnAttackChargeReady = full draw)
//   block                         (shield in the off/right hand while the block button is held and the player stands
//                                  still; moving keeps the run clip, with ShieldBlock lifting the grip as before)
//   block_hit                     (a hit landing on that raised shield: recoil, then back to the held block pose)
// The old 2D names ("se_attack_r", "ne_idle", ...) never reach the Animator: callers
// pass a hand side + style, or a plain state name, and this maps them.
//
// Attacks go through PlayAttack(side, duration, aimDir, style), which latches the
// attack state until its clip finishes so movement can't cut the swing off. Spells
// go through PlayCast(state, loops, mirrored), which latches the same way for
// `loops` plays of a looping clip.
//
// No mirroring in 3D: FlipX is always false, so Hands keeps the Main Hand item on the
// left grip (grip.L) and the Off Hand item on grip.R, and a left-hand swing plays the
// _l clip, which animates grip.L.
[DefaultExecutionOrder(-100)]
public class PlayerAnimator : MonoBehaviour, IHitReactor
{
    [Tooltip("Animator to drive. Leave empty: the ModelRig's model Animator is used.")]
    public Animator animator;

    [Tooltip("Movement below this magnitude counts as idle.")]
    [SerializeField] float moveDeadzone = 0.05f;

    [Tooltip("How long the hit clip holds before locomotion resumes.")]
    [SerializeField] float hitDuration = 0.2f;

    [Tooltip("How long the block_hit clip plays when a hit lands on the raised shield (the clip is ~0.4 s).")]
    [SerializeField] float blockHitDuration = 0.4f;

    [Tooltip("Cross-fade (seconds) between locomotion states.")]
    [SerializeField] float locomotionFade = 0.1f;

    [Tooltip("Cross-fade (seconds) into an attack / cast clip. Small, so the clip's events keep their timing.")]
    [SerializeField] float attackFade = 0.04f;

    [Tooltip("Once a swing has landed, how far through its clip (0..1) moving cancels the rest of it -- the " +
             "recovery -- straight into the run. 1 = never: the swing always plays out.")]
    [SerializeField, Range(0.3f, 1f)] float moveCancelAt = 0.6f;

    ModelRig rig;
    ShieldBlock shieldBlock;
    Camera cam;
    WeaponUse weaponUse;
    Vector2 facing = Vector2.down;   // start facing the camera (-Z)
    string currentState;

    // An attack owns the Animator until its clip finishes; attackFailsafe is only a
    // ceiling so a state that never completes can't lock us forever.
    bool attacking;
    string attackState;
    string attackStyle;
    float attackFailsafe;
    int attackLoops = 1;
    bool casting;
    float holdUntil = -1f;

    float hitUntil;
    float blockHitUntil;

    static readonly HashSet<string> warnedMissingStates = new();

    public Vector2 Facing => facing;
    // 3D never mirrors (kept for Hands / ShieldBlock / old callers).
    public bool FlipX => false;
    public bool IsAttacking => attacking;
    public bool IsCasting => attacking && casting;
    // True while the full-body "block" clip is the active state (ShieldBlock then skips its grip lift).
    public bool IsPlayingBlock => currentState == "block";

    void Awake()
    {
        rig = GetComponent<ModelRig>();
        weaponUse = GetComponent<WeaponUse>();
        shieldBlock = GetComponent<ShieldBlock>();
        ResolveAnimator();
        WireHandsToGrips();
    }

    void Start() => ResolveAnimator();

    // The model's Animator (ModelRig), whatever the serialized field held in 2D.
    bool ResolveAnimator()
    {
        Animator fromRig = RenderUtil.AnimatorOf(rig);
        if (fromRig != null) animator = fromRig;
        else if (animator == null) animator = GetComponentInChildren<Animator>();
        return animator != null;
    }

    // Held items hang on the rig's grip bones. Hands owns the anchors; if they still
    // point at the old 2D hand rig (not under the model), point them at the grips --
    // before Hands.Awake spawns the fists on them (this runs at order -100).
    void WireHandsToGrips()
    {
        if (rig == null || !TryGetComponent(out Hands hands)) return;
        Transform model = rig.model != null ? rig.model : RenderUtil.ModelOf(gameObject);
        if (model == null) return;
        Transform gripL = rig.gripL != null ? rig.gripL : ModelRig.FindDeep(model, "grip.L");
        Transform gripR = rig.gripR != null ? rig.gripR : ModelRig.FindDeep(model, "grip.R");
        if (gripL != null && (hands.leftHand == null || !hands.leftHand.IsChildOf(model))) hands.leftHand = gripL;
        if (gripR != null && (hands.rightHand == null || !hands.rightHand.IsChildOf(model))) hands.rightHand = gripR;
    }

    // A landed hit (Hurtbox fans it out to every IHitReactor on this entity) starts the
    // hit reaction, whether or not it ends up doing damage.
    // A hit that lands on a raised off-hand shield plays block_hit instead of the damage recoil.
    public void OnHit(in HitInfo hit)
    {
        if (shieldBlock != null && shieldBlock.IsBlocking && shieldBlock.BlockSide == HandSide.Right && HasState("block_hit"))
        {
            blockHitUntil = Time.time + blockHitDuration;
            if (currentState == "block_hit") currentState = null;   // a second hit mid-recoil restarts it
        }
        else
            hitUntil = Time.time + hitDuration;
    }

    void Update()
    {
        if (animator == null && !ResolveAnimator()) return;
        if (animator.runtimeAnimatorController == null) return;

        Vector2 move = UserInput.Instance != null ? UserInput.Instance.Move : Vector2.zero;
        bool moving = move.sqrMagnitude > moveDeadzone * moveDeadzone;

        // An impact hold runs out: the swing carries on through its follow-through.
        if (holdUntil >= 0f && Time.time >= holdUntil)
        {
            holdUntil = -1f;
            animator.speed = 1f;
        }

        if (attacking)
        {
            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
            bool clipDone = st.IsName(attackState) && st.normalizedTime >= attackLoops && !animator.IsInTransition(0);
            if (clipDone || Time.time >= attackFailsafe) attacking = false;

            // Recovery cancel: the strike is out, the follow-through is past its commit point and the
            // player is steering -- let go of the tail of the swing instead of making them wait it out.
            else if (moving && !casting && weaponUse != null && weaponUse.HitLanded
                     && st.IsName(attackState) && st.normalizedTime >= moveCancelAt && !animator.IsInTransition(0))
                attacking = false;
        }

        // Facing follows the aim, also while an attack is held charging; once the swing
        // goes it stays latched to the aim it picked (RetargetAttack).
        bool aimFree = !attacking || (!casting && weaponUse != null && weaponUse.IsAiming);
        if (aimFree && UserInput.Instance != null)
        {
            if (cam == null) cam = Camera.main;
            Vector2 origin = weaponUse != null ? weaponUse.Origin : transform.GroundPos();
            Vector2 aim = UserInput.Instance.AimDirection(origin, cam);
            if (aim.sqrMagnitude > 1e-6f) facing = aim;
        }
        if (rig != null) rig.SetFacing(facing);

        bool backwards = Vector2.Dot(move, facing) < 0f;

        if (attacking) Play(attackState, attackFade);
        else if (Time.time < hitUntil && HasState("hit")) Play("hit", 0.03f);
        else if (!moving && shieldBlock != null && shieldBlock.IsBlocking && shieldBlock.BlockSide == HandSide.Right && HasState("block")) Play(Time.time < blockHitUntil && HasState("block_hit") ? "block_hit" : "block", Time.time < blockHitUntil ? 0.03f : locomotionFade);
        else if (!moving) Play("idle", locomotionFade);
        else Play(backwards && HasState("run_backwards") ? "run_backwards" : "run", locomotionFade);
    }

    bool HasState(string state) => RenderUtil.HasState(animator, state);

    void Play(string state, float fade)
    {
        if (state == currentState || state == null) return;
        if (!HasState(state)) return;

        // run <-> run_backwards share a clip: keep the stride's phase.
        if (IsRun(state) && currentState != null && IsRun(currentState))
        {
            float t = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            currentState = state;
            animator.Play(state, 0, t - Mathf.Floor(t));
            return;
        }

        // block_hit ends on the held block pose: go back to the END of the block clip, not its raise.
        if (state == "block" && currentState == "block_hit")
        {
            currentState = state;
            animator.CrossFadeInFixedTime(state, fade, 0, 10f);
            return;
        }

        currentState = state;
        if (fade > 0f) animator.CrossFadeInFixedTime(state, fade, 0, 0f);
        else animator.Play(state, 0, 0f);
    }

    static bool IsRun(string state) => state == "run" || state == "run_backwards";

    // Maps a hand + Tool.AttackStyle onto the 3D clips: "slash" -> attack_slash_*, any
    // other style (hack, throw, none) -> attack_<style>_* if the controller has it,
    // else attack_hack_*. Old generic "attack_l/_r" states are the last resort.
    string AttackState(HandSide side, string style)
    {
        string hand = side == HandSide.Left ? "l" : "r";
        return RenderUtil.FirstState(animator,
            string.IsNullOrEmpty(style) ? null : $"attack_{style}_{hand}",
            $"attack_hack_{hand}",
            $"attack_{hand}")
            ?? $"attack_hack_{hand}";
    }

    // Whether the controller has the `attack_<style>_<hand>` clip (e.g. "lunge"), so a caller
    // can fall back to a normal swing instead of arming one that would never play.
    public bool HasAttack(HandSide side, string style)
    {
        if (animator == null && !ResolveAnimator()) return false;
        return HasState($"attack_{style}_{(side == HandSide.Left ? "l" : "r")}");
    }

    // Play the attack clip for the hand. `duration` is only the failsafe ceiling; the
    // clip finishing ends the attack, and its Animation Events drive the hit
    // (WeaponUse.OnAttackHit). `cast` plays it for a spell instead (AxeThrowSkill).
    public void PlayAttack(HandSide side, float duration, Vector2 aimDir, string style = null, bool cast = false)
    {
        if (animator == null && !ResolveAnimator()) return;
        string state = AttackState(side, style);

        if (!HasState(state))
        {
            if (warnedMissingStates.Add(state))
                Debug.LogWarning($"[PlayerAnimator] No '{state}' clip yet — skipping swing so it can't lock movement/attacks.", this);
            return;
        }

        if (aimDir.sqrMagnitude > 1e-6f) facing = aimDir;
        if (rig != null) rig.SetFacing(facing);
        attackState = state;
        attackStyle = style;
        attacking = true;
        attackLoops = 1;
        casting = cast;
        attackFailsafe = Time.time + Mathf.Max(duration, 3f);
        currentState = null;   // force the next Play to switch
        animator.speed = 1f;
        holdUntil = -1f;
        Play(attackState, attackFade);   // this frame, so the swing's events start on time
    }

    // Play a spell's clip `loops` times in a row (its state's clip must loop), latched
    // like an attack. 3D clips are not mirrored: `mirrored` is accepted for API
    // compatibility and ignored. Returns false when the state doesn't exist.
    public bool PlayCast(string state, int loops, bool mirrored)
    {
        if (animator == null && !ResolveAnimator()) return false;
        string mapped = MapLegacyState(state);
        if (!HasState(mapped))
        {
            if (warnedMissingStates.Add(mapped))
                Debug.LogWarning($"[PlayerAnimator] No '{mapped}' state in the Animator — can't cast.", this);
            return false;
        }

        attackState = mapped;
        attackStyle = null;
        attacking = true;
        attackLoops = Mathf.Max(1, loops);
        casting = true;
        attackFailsafe = Time.time + Mathf.Max(attackLoops * 2f, 3f);
        currentState = null;
        animator.speed = 1f;
        holdUntil = -1f;
        Play(attackState, attackFade);
        return true;
    }

    // "se_whirlwind" / "ne_attack_r" -> "whirlwind" / "attack_hack_r".
    static string MapLegacyState(string state)
    {
        if (string.IsNullOrEmpty(state)) return state;
        if (state.StartsWith("se_") || state.StartsWith("ne_")) state = state.Substring(3);
        if (state == "attack_r") return "attack_hack_r";
        if (state == "attack_l") return "attack_hack_l";
        if (state == "walk") return "run";
        return state;
    }

    // Re-aims the in-progress attack (swing / hit Animation Event with the aim at that
    // instant). The 3D clips are non-directional, so only the facing turns.
    public void RetargetAttack(HandSide side, Vector2 aimDir)
    {
        if (!attacking || casting) return;
        if (aimDir.sqrMagnitude < 1e-6f) return;
        facing = aimDir;
        if (rig != null) rig.SetFacing(facing);
    }

    // Charged attacks freeze the clip while held and resume on release.
    public void PauseAttack() { if (attacking && animator != null) animator.speed = 0f; }
    public void ResumeAttack() { if (animator != null) animator.speed = 1f; }

    // Seconds from now until the playing attack clip reaches its `function` Animation
    // Event, at normal speed. -1 when no attack is playing or no such event is ahead.
    public float SecondsUntilEvent(string function)
    {
        if (!attacking || animator == null) return -1f;
        AnimatorClipInfo[] clips = RenderUtil.ActiveClips(animator);
        if (clips.Length == 0 || clips[0].clip == null) return -1f;

        AnimationClip clip = clips[0].clip;
        AnimatorStateInfo st = RenderUtil.ActiveState(animator);
        float stateSpeed = Mathf.Abs(st.speed * st.speedMultiplier);
        if (stateSpeed < 1e-4f) stateSpeed = 1f;
        float norm = st.normalizedTime;
        if (clip.isLooping) norm -= Mathf.Floor(norm);
        float now = Mathf.Clamp01(norm) * clip.length;
        foreach (AnimationEvent e in clip.events)
            if (e.functionName == function && e.time >= now) return (e.time - now) / stateSpeed;
        return -1f;
    }

    // Impact hold: freeze the swing on its current (contact) frame for `seconds`.
    public void HoldAttack(float seconds)
    {
        if (!attacking || seconds <= 0f || animator == null) return;
        animator.speed = 0f;
        holdUntil = Time.time + seconds;
    }
}
