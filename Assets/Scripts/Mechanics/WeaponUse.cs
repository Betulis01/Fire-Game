using System.Collections.Generic;
using UnityEngine;

// Weapon-swing capability: arms and resolves a melee/ranged attack for a given
// hand. ItemUser decides whether a Use press reaches this (vs FoodUse); once it
// does, this owns everything about the swing itself -- charging, animation
// events, landing the hit. Each hand has its own Use button (LMB = Main Hand, RMB =
// Off Hand), and the charge follows the button that started it -- which isn't always
// the swinging hand's own: a dual-wield combo swings the Off Hand from LMB
// (ItemUser). No swing starts during a loadout swap's beat (Loadout.IsSwapping). A hand swings
// whatever is "in" it -- a held weapon, or its default fists when empty
// (Hands.ActiveItem hides that distinction). Each is a GameObject with a Tool
// (stats) plus either a MeleeWeapon (aimed strike cone) or a RangedWeapon (fires a
// projectile, and never strikes even with a MeleeWeapon beside it); a hand holding neither (e.g. wood) can't swing. The swing plays
// an attack animation; the hit/shot lands when that clip's Animation Event
// calls OnAttackHit. Swing rate is gated by the attack clip itself finishing
// (animator.IsAttacking), not a weapon stat.
//
// A melee swing hits the targets MeleeTargeting picks in the cone (primary closest
// to the aim, then capped secondaries), committing to the primary TargetPreview has
// highlighted. Every IStrikeModifier on the player (skill tree, ...) shapes the cone.
//
// Lunge grace window: a damageable primary past the cone's reach but within the
// tool's lungeBuffer is still picked (and highlighted). At the swing frame the player
// steps toward it (AttackLunge.BeginStep, timed to arrive by the contact frame), so
// the cone, cast from where the step lands, catches it at the tip of the reach.
[RequireComponent(typeof(Hands))]
public class WeaponUse : MonoBehaviour
{
    [Tooltip("Camera used to turn the mouse position into a world aim point. " +
             "Defaults to Camera.main if left empty.")]
    public Camera cam;

    [Tooltip("Point swings originate from (aim direction and strike center). " +
             "Place at the character's center; with a bottom pivot the transform " +
             "itself sits at the feet. Falls back to this transform if unset.")]
    public Transform aimOrigin;

    [Tooltip("Drives the attack animation. Each *_attack clip needs an Animation " +
             "Event at its contact frame calling OnAttackHit. Defaults to one here.")]
    public PlayerAnimator animator;

    [Header("Sword Lunge (every Nth chained sword swing)")]
    [Tooltip("Every Nth sword swing in an unbroken chain is a lunge: a fast, deep thrust with extra reach and damage.")]
    [SerializeField] bool lungeEnabled = true;

    [Tooltip("Sword swings in a row needed for the lunge (the Nth one lunges).")]
    [SerializeField, Min(2)] int lungeEvery = 3;

    [Tooltip("Seconds from one sword swing starting to the next click that still continues the chain.")]
    [SerializeField, Min(0.1f)] float lungeChainWindow = 0.9f;

    [Tooltip("Strike reach of the lunge, as a multiple of the sword's range.")]
    [SerializeField, Min(1f)] float lungeReach = 1.5f;

    [Tooltip("Widest the lunge's strike cone can be, in degrees (a thrust is narrow).")]
    [SerializeField, Range(10f, 180f)] float lungeArc = 50f;

    [Tooltip("Damage multiplier of the lunge over a normal light swing.")]
    [SerializeField, Min(0f)] float lungeDamage = 1.5f;

    [Tooltip("How far the lunge carries the player forward when no target pulls them in (capped by a target in the way).")]
    [SerializeField, Min(0f)] float lungeTravel = 0.8f;

    int swordChain;
    float lastSwordSwing = float.NegativeInfinity;

    AttackLunge lunge;
    Hands hands;
    Loadout loadout;
    TargetPreview preview;
    CharacterStats stats;          // the wielder's stats, snapshotted into each attack
    IStrikeModifier[] strikeModifiers;
    ActiveSkillSlots skills;       // a hand a spell has out of action (its axe thrown) can't swing

    // The swing whose contact frame we're waiting on. Only one at a time: the
    // player's single Animator layer can play just one attack clip, so a later
    // swing supersedes an earlier one that hasn't landed yet. Exactly one of
    // melee/ranged is set, depending on which the held item offered. `heavy` is
    // resolved once the charge decides (see charging below), not at arm time.
    // `dir` is latched at the swing frame (aimed = true) so the swing effect, lunge,
    // clip facing and the hit all share one direction. `stepTarget` is the target the
    // swing stepped in to reach (lunge grace window), which the hit commits to.
    struct Swing { public Tool tool; public HandSide side; public HandSide button; public MeleeWeapon melee; public RangedWeapon ranged; public bool armed; public bool heavy; public float chargeFraction; public Vector2 dir; public bool aimed; public GameObject stepTarget; public bool lunge; }
    Swing pending;

    // How far inside the reach a grace-window step lands the target, so the last sliver
    // of the step (or a frame of the target drifting) can't leave it just out of reach.
    public const float LungeMargin = 0.05f;

    // Step duration when the clip's time to its contact frame can't be read.
    const float FallbackStepSeconds = 0.08f;

    readonly List<StrikeTarget> stepTargets = new();

    // The armed swing's grace-window target, while it steps in and until it lands.
    public GameObject StepTarget => pending.armed ? pending.stepTarget : null;

    // Charging: the button was pressed and the swing is waiting on release to find out
    // whether it resolves light or heavy -- that's decided purely by elapsed hold time
    // vs the tool's chargeTime (see Update), independent of the animation. chargePaused
    // is separate, purely visual bookkeeping: whether the clip is actually frozen right
    // now (true once OnAttackChargeReady has fired with the button still held). Holding
    // is indefinite either way -- no auto-release, only release ends a charge.
    bool charging;
    bool chargePaused;
    bool chargeReadyRaised;
    float chargeStart;
    public bool IsCharging => charging;
    // Charging with the swing direction not yet latched (OnAttackSwing): the player
    // keeps turning with the aim.
    public bool IsAiming => charging && !pending.aimed;

    // The swing's moments, for the audio layer (WeaponAudio): armed on the press, the
    // charge reaching a guaranteed heavy, the release deciding light or heavy, the
    // swing frame, then the contact frame -- what a melee swing connected with, or a
    // shot fired (with its charge).
    public event System.Action<HandSide, Tool> SwingArmed;
    public event System.Action<Tool> ChargeReady;
    public event System.Action<Tool, bool, float> Released;     // tool, heavy, charge 0..1
    public event System.Action<Tool, bool> Swung;               // tool, heavy
    public event System.Action<Tool, StrikeResult> Landed;
    public event System.Action<Tool, float> Fired;              // tool, charge 0..1

    // True from the contact frame (OnAttackHit) to the end of the attack clip. The player
    // can walk during windup; once the strike/shot has gone out they're planted for the
    // recovery. Unlocks by itself when the clip ends (IsAttacking goes false).
    bool hitLanded;
    // True once this swing's strike/shot has gone out (the clip is in its recovery). PlayerAnimator
    // uses it to let movement cancel the tail of the swing.
    public bool HitLanded => hitLanded;
    // A spell cast (PlayerAnimator.IsCasting) isn't a swing: a stale hitLanded from the
    // previous swing mustn't plant the player for a whole Whirlwind. A grace-window step
    // also locks it, so walking can't overshoot into the target or cancel the step.
    public bool MovementLocked => (hitLanded && animator != null && animator.IsAttacking && !animator.IsCasting)
                                  || (lunge != null && lunge.IsStepping);

    // 0 at press, 1 once held for the current weapon's chargeTime (and beyond, since
    // holding is uncapped). 0 whenever not charging.
    public float ChargeProgress => charging
        ? Mathf.Clamp01((Time.time - chargeStart) / Mathf.Max(0.0001f, pending.tool.chargeTime))
        : 0f;

    // Seconds the current press has been held. 0 whenever not charging.
    public float ChargeElapsed => charging ? Time.time - chargeStart : 0f;

    // Duration passed to PlayerAnimator.PlayAttack purely as its failsafe ceiling
    // (see PlayAttack's doc comment) -- large so an indefinitely held charge can never
    // hit it; the real end of a charge is always the button release.
    const float ChargeFailsafeCeiling = 3600f;

    // World point swings originate from (aim direction + strike center). Uses the
    // assigned aimOrigin, falling back to this transform if none is set.
    public Vector2 Origin => aimOrigin != null ? aimOrigin.GroundPos() : transform.GroundPos();   // ground coords (x, z)

    void Awake()
    {
        hands = GetComponent<Hands>();
        loadout = GetComponent<Loadout>();
        lunge = GetComponent<AttackLunge>();
        preview = GetComponent<TargetPreview>();
        stats = GetComponent<CharacterStats>();
        strikeModifiers = GetComponents<IStrikeModifier>();
        skills = GetComponent<ActiveSkillSlots>();
        if (cam == null) cam = Camera.main;
        if (animator == null) animator = GetComponent<PlayerAnimator>();
    }

    // The strike cone a swing of `tool` would have, after the player's modifiers.
    public StrikeShape GetStrike(Tool tool, bool heavy)
    {
        StrikeShape shape = tool.GetStrike(heavy);
        foreach (IStrikeModifier m in strikeModifiers) m.ModifyStrike(tool.kind, ref shape);
        return shape;
    }

    // The targets a swing of `tool` along `dir` would hit, through the lunge grace
    // window (MeleeTargeting.SelectWithLunge with the tool's lungeBuffer), into `into`.
    // Returns the step the swing takes to reach its primary: zero when it's in reach.
    public Vector2 SelectWithLunge(MeleeWeapon melee, Tool tool, in StrikeShape shape, Vector2 dir,
                                   GameObject preferred, float preferredBias, List<StrikeTarget> into)
    {
        TargetQuery query = melee.Query(gameObject, Origin, dir, shape, tool.kind, TargetScoring.AimAngle,
                                        preferred, preferredBias);
        query.lungeBuffer = tool.lungeBuffer;
        return MeleeTargeting.SelectWithLunge(query, LungeMargin, into);
    }

    // Whether a swing is armed (charging or waiting on its contact frame) -- a
    // preview then shows only that swing (TryGetArmedMeleePreview).
    public bool IsSwingArmed => pending.armed;

    // The armed swing's strike, along its latched aim once it has one. False when
    // nothing is armed or the armed swing isn't melee (a bow shot).
    public bool TryGetArmedMeleePreview(out MeleeWeapon melee, out Tool tool, out StrikeShape shape, out Vector2 dir)
    {
        melee = null;
        tool = null;
        shape = default;
        dir = Vector2.zero;
        if (!pending.armed || pending.melee == null) return false;

        melee = pending.melee;
        tool = pending.tool;
        shape = PendingStrike();
        dir = pending.aimed ? pending.dir : AimDirection(Origin);
        return true;
    }

    // The strike `side`'s next light swing would make along the live aim. Each hand
    // has its own button, so an idle preview asks both. False when that hand doesn't
    // hold a melee weapon (fists count).
    public bool TryGetHandMeleePreview(HandSide side, out MeleeWeapon melee, out Tool tool, out StrikeShape shape, out Vector2 dir)
    {
        melee = null;
        tool = null;
        shape = default;
        dir = Vector2.zero;

        GameObject item = IsLocked(side) ? null : hands.ActiveItem(side);
        if (item == null || item.TryGetComponent(out RangedWeapon _)
            || !item.TryGetComponent(out tool) || !item.TryGetComponent(out melee))
        {
            melee = null;
            tool = null;
            return false;
        }
        shape = GetStrike(tool, false);
        dir = AimDirection(Origin);
        return true;
    }

    void Update()
    {
        if (!charging) return;

        // Once the swing has actually landed (or its animation finished on its own --
        // e.g. a weapon whose clip never calls OnAttackChargeReady) there's nothing
        // left to resolve. Stop treating a still-held button as an ongoing charge, so
        // holding the button past a quick shot/tap can't leave movement locked forever.
        if (!pending.armed || (animator != null && !animator.IsAttacking))
        {
            charging = false;
            chargePaused = false;
            CameraZoom.Instance?.SetZoomed(false);
            return;
        }

        bool ready = Time.time - chargeStart >= pending.tool.chargeTime;
        CameraZoom.Instance?.SetZoomed(ready);
        if (ready && !chargeReadyRaised)
        {
            chargeReadyRaised = true;
            ChargeReady?.Invoke(pending.tool);
        }

        if (UserInput.Instance.UseReleased(pending.button))
        {
            float elapsed = Time.time - chargeStart;
            float fraction = Mathf.Clamp01(elapsed / Mathf.Max(0.0001f, pending.tool.chargeTime));
            ResolveCharge(heavy: elapsed >= pending.tool.chargeTime, fraction);
        }
    }

    // The hand of the swing currently armed (charging or waiting on its contact
    // frame). Lets UI like AimIndicator preview the reach of the hand that's swinging.
    public bool TryGetPendingSide(out HandSide side)
    {
        side = pending.side;
        return pending.armed;
    }

    // Whether `side`'s swing is armed or its attack clip is still playing (the action
    // bar shows that hand as recovering).
    // A locked hand (IHandLock) shows busy too.
    public bool IsBusy(HandSide side) =>
        IsLocked(side) ||
        pending.side == side && (pending.armed || (animator != null && animator.IsAttacking && !animator.IsCasting));

    bool IsLocked(HandSide side) => skills != null && skills.IsLocked(side);

    public bool TryUse(HandSide side) => TryUse(side, side);

    // Swing `side`'s item, charged by the `button` that was pressed. True when a swing
    // started.
    public bool TryUse(HandSide side, HandSide button)
    {
        if (animator != null && animator.IsAttacking) return false;
        if (loadout != null && loadout.IsSwapping) return false;
        if (IsLocked(side)) return false;

        // Swing whatever the hand offers (held weapon or default fists). It must be a
        // weapon: a Tool for stats plus either a MeleeWeapon or a RangedWeapon (fires
        // a projectile). Holding a non-weapon (e.g. wood) yields no swing.
        GameObject weapon = hands.ActiveItem(side);
        if (weapon == null || !weapon.TryGetComponent(out Tool tool)) return false;
        weapon.TryGetComponent(out MeleeWeapon melee);
        weapon.TryGetComponent(out RangedWeapon ranged);
        // a ranged weapon never strikes: only its projectile deals damage
        if (ranged != null) melee = null;
        if (melee == null && ranged == null) return false;

        hitLanded = false;
        bool lungeSwing = UpdateLungeChain(side, tool, melee);

        // Arm the strike/shot; it lands when the clip's Animation Event fires. Whether
        // this resolves light or heavy is decided later (OnAttackChargeReady / Update).
        pending = new Swing { tool = tool, side = side, button = button, melee = melee, ranged = ranged, armed = true, heavy = false, lunge = lungeSwing };
        charging = true;
        chargePaused = false;
        chargeReadyRaised = false;
        chargeStart = Time.time;
        SwingArmed?.Invoke(side, tool);

        // Same aim source OnAttackHit uses to land the hit, so the swing animation
        // always faces the direction the hit will actually land in.
        if (animator != null) animator.PlayAttack(side, ChargeFailsafeCeiling, AimDirection(Origin), lungeSwing ? "lunge" : tool.AttackStyle);
        return true;
    }

    // Counts sword swings in a chain (each starting within lungeChainWindow of the last). The
    // lungeEvery-th one is the lunge. Anything else (another weapon, a bow, a pause) breaks the chain.
    bool UpdateLungeChain(HandSide side, Tool tool, MeleeWeapon melee)
    {
        if (!lungeEnabled || melee == null || tool.kind != ToolKind.Sword)
        {
            swordChain = 0;
            return false;
        }
        swordChain = Time.time - lastSwordSwing <= lungeChainWindow ? swordChain + 1 : 1;
        lastSwordSwing = Time.time;
        if (swordChain < lungeEvery) return false;
        swordChain = 0;
        return animator != null && animator.HasAttack(side, "lunge");
    }

    // The armed swing's strike cone: the tool's, widened in reach and narrowed in arc for a lunge.
    StrikeShape PendingStrike()
    {
        StrikeShape shape = GetStrike(pending.tool, pending.heavy);
        if (pending.lunge)
        {
            shape.range *= lungeReach;
            shape.arcAngle = Mathf.Min(shape.arcAngle, lungeArc);
        }
        return shape;
    }

    // Called by an Animation Event on each *_attack clip, at the "charge hold" frame --
    // before the swing/hit. Purely visual: if the button's still held once the windup
    // reaches this pose, freeze the clip there until release. Whether the eventual
    // release counts as light or heavy is decided in Update by tool.chargeTime, not by
    // whether this ever fired -- a release can already be a valid heavy before the
    // animation gets here, or still resolve light after it, if chargeTime says so.
    public void OnAttackChargeReady()
    {
        if (!charging || !UserInput.Instance.UseHeld(pending.button) || Casting) return;
        chargePaused = true;
        if (animator != null) animator.PauseAttack();
    }

    void ResolveCharge(bool heavy, float fraction)
    {
        pending.heavy = heavy && !pending.lunge;
        pending.chargeFraction = fraction;
        charging = false;
        if (chargePaused && animator != null) animator.ResumeAttack();
        chargePaused = false;
        CameraZoom.Instance?.SetZoomed(false);
        Released?.Invoke(pending.tool, heavy, fraction);
    }

    // Called by an Animation Event on each *_attack clip, at the swing's start
    // frame -- OnAttackHit's visual counterpart. Spawns the weapon's swing VFX
    // aimed where the strike will land; leaves the swing armed for the hit.
    public void OnAttackSwing()
    {
        if (!pending.armed || pending.tool == null || Casting) return;
        Vector2 dir = AimDirection(Origin);

        // The swing commits to this direction: OnAttackHit lands along it rather than
        // re-sampling the mouse, so the effect and the strike can't disagree.
        pending.dir = dir;
        pending.aimed = true;

        // Re-aim the clip to wherever the player is pointing right now, not where they
        // were pointing when the button was pressed.
        if (animator != null) animator.RetargetAttack(pending.side, dir);
        Swung?.Invoke(pending.tool, pending.heavy);

        // Left-hand swings sweep the opposite way (mirrorSweep) for directional art;
        // the effect follows the swing origin so it moves with the player, and is
        // fitted to the strike cone's rim.
        // (a lunge is a thrust: the sweeping slash effect would not fit it)
        if (!pending.lunge)
            pending.tool.SpawnSwingEffect(Origin, dir, pending.side == HandSide.Left,
                                          aimOrigin != null ? aimOrigin : transform, pending.heavy,
                                          GetStrike(pending.tool, pending.heavy).range);

        // The held item's own sprite loops its swing frames until the attack ends
        // or it leaves the hand (dropped/swapped mid-swing).
        if (pending.tool.TryGetComponent(out HeldSwingAnimation heldAnim))
        {
            GameObject item = pending.tool.gameObject;
            HandSide side = pending.side;
            heldAnim.Play(() => animator != null && animator.IsAttacking && hands.ActiveItem(side) == item);
        }

        // Push fires here, at the windup, not on the later hit frame. A primary in the
        // lunge grace window gets a measured step instead, arriving by the contact frame
        // (the tool's push would over- or undershoot it); a tool with a push still gets
        // its swing reactors (shake, stop).
        (float lungeSpeed, float lungeDuration, AnimationCurve lungeCurve) = pending.tool.GetLunge(pending.heavy);
        pending.stepTarget = null;
        if (lunge != null && pending.melee != null)
        {
            GameObject highlighted = preview != null ? preview.Primary : null;
            Vector2 step = SelectWithLunge(pending.melee, pending.tool, PendingStrike(), dir,
                                           highlighted, float.PositiveInfinity, stepTargets);
            float seconds = animator != null ? animator.SecondsUntilEvent(nameof(OnAttackHit)) : -1f;
            if (lunge.BeginStep(step, seconds > 0f ? seconds : FallbackStepSeconds))
            {
                pending.stepTarget = stepTargets[0].hurtbox.Owner;
                if (lungeSpeed > 0f) HitResolution.NotifySwing(gameObject);
                return;
            }
        }
        if (pending.lunge && lunge != null)
        {
            BeginLungeTravel(dir);
            return;
        }
        if (lunge != null && lunge.Begin(dir, lungeSpeed, lungeDuration, lungeCurve))
            HitResolution.NotifySwing(gameObject);
    }

    // The lunge's own carry-forward when no target pulled the player in: lungeTravel along the
    // aim over the thrust, stopping short of the highlighted target so it never runs into it.
    void BeginLungeTravel(Vector2 dir)
    {
        float travel = lungeTravel;
        GameObject primary = preview != null ? preview.Primary : null;
        if (primary != null)
            travel = Mathf.Min(travel, Mathf.Max(0f, Vector2.Distance(primary.transform.GroundPos(), Origin) - 0.6f));
        if (travel <= 0.01f || dir.sqrMagnitude < 1e-6f) return;
        float seconds = animator != null ? animator.SecondsUntilEvent(nameof(OnAttackHit)) : -1f;
        if (lunge.BeginStep(dir.normalized * travel, seconds > 0f ? seconds : FallbackStepSeconds))
            HitResolution.NotifySwing(gameObject);
    }

    // Called by an Animation Event on each *_attack clip, at the contact frame.
    // Lands the armed swing/shot along the direction latched at OnAttackSwing. A clip
    // with no swing event (nothing latched) aims here instead, re-aiming the clip once.
    public void OnAttackHit()
    {
        if (!pending.armed || Casting) return;

        Vector2 origin = Origin;
        Vector2 dir = pending.aimed ? pending.dir : AimDirection(origin);
        if (!pending.aimed && animator != null) animator.RetargetAttack(pending.side, dir);

        AttackData attack = pending.tool.GetAttack(pending.heavy, stats);
        if (pending.lunge) attack = attack.Scaled(lungeDamage);

        if (pending.melee != null)
        {
            // Commit to the target the swing stepped in to reach, else the highlighted
            // primary, if it's still in the cone; otherwise the closest to the aim wins.
            GameObject committed = pending.stepTarget != null ? pending.stepTarget
                                 : preview != null ? preview.Primary : null;
            TargetQuery query = pending.melee.Query(gameObject, origin, dir, PendingStrike(),
                                                    pending.tool.kind, TargetScoring.AimAngle,
                                                    committed, float.PositiveInfinity);
            // a connecting swing sticks on its contact frame for a beat (Tool.impactHold)
            StrikeResult result = pending.melee.Strike(attack, query);
            if (!result.Missed && animator != null)
                animator.HoldAttack(pending.tool.impactHold);
            Landed?.Invoke(pending.tool, result);
        }
        else if (pending.ranged != null)
        {
            RangedWeapon ranged = pending.ranged;
            Vector3 muzzle = (origin + dir * ranged.spawnOffset).ToWorld(transform.position.y);   // Launch lifts it to its flight height
            Projectile arrow = Instantiate(ranged.projectilePrefab, muzzle, Ground.FacingRotation(dir));
            float speed = ranged.GetSpeed(pending.chargeFraction);
            float range = ranged.GetRange(pending.chargeFraction, pending.tool.range);
            arrow.Launch(attack, gameObject, dir, speed, range);
            Fired?.Invoke(pending.tool, pending.chargeFraction);
        }
        else return;

        pending.armed = false;
        hitLanded = true;
    }

    // A spell playing an attack clip (AxeThrowSkill's throw) fires the same Animation
    // Events; they're the spell's, not a swing's.
    bool Casting => animator != null && animator.IsCasting;

    // direction the swing aims: toward the mouse cursor, or the gamepad aim stick
    Vector2 AimDirection(Vector2 origin)
    {
        if (cam == null) cam = Camera.main;
        return UserInput.Instance.AimDirection(origin, cam);
    }

}
