using System.Collections.Generic;
using UnityEngine;

// Drives an enemy's / creature's 3D model (ModelRig) from EnemyBrain.MoveDirection.
// The model turns toward the move (or attack aim) through ModelRig.SetFacing; states
// are the 3D clip names, no direction prefix:
//   Skeleton: idle run attack hit die spawn     Wolf: idle run bite death
//   Boar: idle run death     Deer: idle walk run death     PolarBear: idle walk attack death
// Locomotion plays "walk" while wandering when the creature has one, else "run"
// (and "walk" for a creature with no run). The spawn clip plays once on Start: the
// enemy rises out of the ground unhittable (its hurt collider is off) while
// EnemyBrain and EnemyAttacker hold still on IsSpawning; an enemy without a spawn
// clip starts right away. The hit clip plays from OnHit and never interrupts a swing
// (no such state: it keeps moving). The death clip plays once on Health.Died and
// holds its last frame.
// attackName / dieName are tried first (the wolf's prefab says "bite" / "death"),
// then the generic attack/bite and die/death names; old "se_"/"ne_" prefixes are stripped.
[RequireComponent(typeof(EnemyBrain))]
public class EnemyAnimator : MonoBehaviour, IHitReactor
{
    [Tooltip("Animator to drive. Leave empty: the ModelRig's model Animator is used.")]
    public Animator animator;

    [Tooltip("Movement below this magnitude counts as idle (keeps the last facing).")]
    [SerializeField] float moveDeadzone = 0.05f;

    [Tooltip("How long the hit clip holds before locomotion resumes.")]
    [SerializeField] float hitDuration = 0.2f;

    [Tooltip("Attack state name (falls back to attack / bite).")]
    [SerializeField] string attackName = "attack";

    [Tooltip("Death state name (falls back to die / death).")]
    [SerializeField] string dieName = "die";

    [Tooltip("Cross-fade (seconds) between locomotion states.")]
    [SerializeField] float locomotionFade = 0.12f;

    ModelRig rig;
    EnemyBrain brain;
    Vector2 facing = Vector2.down;
    string currentState;

    bool attacking;
    public bool IsAttacking => attacking;
    float attackFailsafe;
    string attackState;

    float hitUntil;
    bool dead;

    bool spawning;
    public bool IsSpawning => spawning;
    float spawnFailsafe;
    string spawnState;
    Hurtbox hurtbox;

    public event System.Action SpawnStarted;

    static readonly HashSet<string> warnedMissingStates = new();

    void Awake()
    {
        rig = GetComponent<ModelRig>();
        brain = GetComponent<EnemyBrain>();
        ResolveAnimator();
        if (TryGetComponent(out Health health)) health.Died += PlayDeath;
        hurtbox = GetComponentInChildren<Hurtbox>();
    }

    bool ResolveAnimator()
    {
        Animator fromRig = RenderUtil.AnimatorOf(rig);
        if (fromRig != null) animator = fromRig;
        else if (animator == null) animator = GetComponentInChildren<Animator>();
        return animator != null;
    }

    static string Strip(string name) =>
        !string.IsNullOrEmpty(name) && (name.StartsWith("se_") || name.StartsWith("ne_")) ? name.Substring(3) : name;

    bool Has(string state) => RenderUtil.HasState(animator, state);

    // Rise out of the ground facing a random direction.
    void Start()
    {
        ResolveAnimator();
        float a = Random.Range(0f, Mathf.PI * 2f);
        facing = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        if (rig != null) rig.SetFacing(facing, instant: true);

        if (!Has("spawn")) return;
        spawning = true;
        spawnState = "spawn";
        currentState = spawnState;
        animator.Play(spawnState, 0, 0f);
        spawnFailsafe = Time.time + 3f;
        SetHittable(false);
        SpawnStarted?.Invoke();
    }

    void Update()
    {
        if (dead || animator == null) return;

        if (spawning)
        {
            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
            bool clipDone = st.IsName(spawnState) && st.normalizedTime >= 1f;
            if (Time.time < spawnFailsafe && !clipDone) return;
            spawning = false;
            SetHittable(true);
        }

        Vector2 move = brain.MoveDirection;
        bool moving = move.sqrMagnitude > moveDeadzone * moveDeadzone;
        if (moving && !attacking) facing = move;
        if (rig != null) rig.SetFacing(facing);

        if (attacking)
        {
            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
            bool clipDone = st.IsName(attackState) && st.normalizedTime >= 1f && !animator.IsInTransition(0);
            if (Time.time < attackFailsafe && !clipDone)
            {
                Play(attackState, 0.05f);
                return;
            }
            attacking = false;
        }

        if (Time.time < hitUntil && Has("hit")) { Play("hit", 0.03f); return; }
        Play(moving ? LocomotionState() : "idle", locomotionFade);
    }

    // Wandering creatures walk when they can; everything else runs (or walks if
    // it has no run clip: the polar bear).
    string LocomotionState()
    {
        bool calm = brain.CurrentState == EnemyBrain.State.Wander;
        if (calm && Has("walk")) return "walk";
        if (Has("run")) return "run";
        return Has("walk") ? "walk" : "idle";
    }

    void PlayDeath()
    {
        string state = RenderUtil.FirstState(animator, Strip(dieName), "die", "death");
        if (state == null) return;

        dead = true;
        attacking = false;
        spawning = false;
        currentState = state;
        animator.speed = 1f;
        animator.CrossFadeInFixedTime(state, 0.05f, 0, 0f);
    }

    public void OnHit(in HitInfo hit)
    {
        if (!spawning) hitUntil = Time.time + hitDuration;
    }

    void SetHittable(bool hittable)
    {
        if (hurtbox != null && hurtbox.HurtCollider != null) hurtbox.HurtCollider.enabled = hittable;
    }

    void Play(string state, float fade)
    {
        if (state == currentState || !Has(state)) return;
        currentState = state;
        if (fade > 0f) animator.CrossFadeInFixedTime(state, fade, 0, 0f);
        else animator.Play(state, 0, 0f);
    }

    // Combat hook: play the attack clip, facing the aim. Locomotion is suppressed
    // until the clip finishes; `duration` is only a safety ceiling. The clip's
    // Animation Event drives EnemyAttacker.OnAttackHit.
    public void PlayAttack(float duration, Vector2 aimDir)
    {
        if (animator == null && !ResolveAnimator()) return;
        if (aimDir.sqrMagnitude > 1e-6f) facing = aimDir;
        if (rig != null) rig.SetFacing(facing);

        string state = RenderUtil.FirstState(animator, Strip(attackName), "attack", "bite");
        if (state == null)
        {
            if (warnedMissingStates.Add(attackName))
                Debug.LogWarning($"[EnemyAnimator] No '{attackName}' clip — skipping swing.", this);
            return;
        }

        attackState = state;
        attacking = true;
        attackFailsafe = Time.time + Mathf.Max(duration, 3f);
        currentState = null;
        Play(attackState, 0.05f);
    }
}
