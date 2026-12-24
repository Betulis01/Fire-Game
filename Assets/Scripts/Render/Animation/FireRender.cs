using UnityEngine;

// Drives a fire's 3D model from its Fuel: FuelStage 0..stageCount-1 plays one of the
// model's flicker loops on its Animator --
//   4 stages (campfire, furnace): ember, small, medium, roaring
//   3 stages (torch, free fire):  ember, medium, roaring
// (stageStates overrides the names; a model without a stage's state falls back to
// "burn" (torches) or "fire"). The "FuelStage" int parameter is still set when the
// controller has it.
// Out (fuel empty), with hideWhenOut set: the Animator stops and the flame parts disappear -- renderers whose object
// name contains "Fire"/"Smoke" and bones named flame*/spark*/smoke*/top_glow* are
// collapsed -- leaving the unlit model; they come back as soon as fuel is added.
// With neither, an empty fire keeps playing its lowest stage.
public class FireRender : MonoBehaviour
{
    public Fuel fuel;
    public Animator animator;

    public int stageCount = 4;   // campfire: ember, small, medium, roaring; torch: ember, medium, roaring

    [Tooltip("Hide the flame while the fuel is empty: the campfire shows its unlit logs, a torch goes dark.")]
    public bool hideWhenOut;

    [Tooltip("State per stage, lowest first. Empty = the defaults above for stageCount.")]
    public string[] stageStates;

    [Tooltip("Cross-fade (seconds) between stage loops.")]
    public float stageFade = 0.4f;

    static readonly string[] Four = { "ember", "small", "medium", "roaring" };
    static readonly string[] Three = { "ember", "medium", "roaring" };
    static readonly int FuelStageId = Animator.StringToHash("FuelStage");

    int currentStage = -1;
    bool isOut;
    bool hasStageParam;

    Renderer[] flameRenderers = System.Array.Empty<Renderer>();
    Transform[] flameBones = System.Array.Empty<Transform>();
    Vector3[] flameBoneScales = System.Array.Empty<Vector3>();

    // Deactivating resets the Animator to its defaults (a torch stowed while carrying,
    // or put in the bag), so resend the stage once it's back.
    void OnEnable() => currentStage = -1;

    void Start()
    {
        if (fuel == null) fuel = GetComponent<Fuel>();
        if (fuel == null) fuel = GetComponentInParent<Fuel>();
        ResolveAnimator();
        CollectFlameParts();
        FlameBody.Attach(this);   // the living flame, in place of the looping mesh
    }

    // The serialized Animator when one is set (a torch's separate flame model), else the fire
    // model's Animator (its ModelRig / Model child).
    void ResolveAnimator()
    {
        if (animator != null)
        {
            hasStageParam = RenderUtil.HasParameter(animator, "FuelStage", AnimatorControllerParameterType.Int);
            return;
        }
        Animator a = RenderUtil.AnimatorOf(RenderUtil.OwnRig(this));
        if (a == null)
        {
            Transform m = RenderUtil.OwnModel(this);
            if (m != null) a = m.GetComponentInChildren<Animator>(true);
        }
        if (a != null) animator = a;
        else if (animator == null) animator = GetComponentInChildren<Animator>(true);
        hasStageParam = RenderUtil.HasParameter(animator, "FuelStage", AnimatorControllerParameterType.Int);
    }

    void CollectFlameParts()
    {
        Transform root = animator != null ? animator.transform : transform;
        var renderers = new System.Collections.Generic.List<Renderer>();
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.gameObject.name;
            if (n.Contains("Fire") || n.Contains("Smoke") || n.Contains("Flame")) renderers.Add(r);
        }
        flameRenderers = renderers.ToArray();

        var bones = new System.Collections.Generic.List<Transform>();
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (n.StartsWith("flame") || n.StartsWith("spark") || n.StartsWith("smoke") || n.StartsWith("top_glow"))
                bones.Add(t);
        }
        flameBones = bones.ToArray();
        flameBoneScales = new Vector3[flameBones.Length];
        for (int i = 0; i < flameBones.Length; i++) flameBoneScales[i] = flameBones[i].localScale;
    }

    string StateFor(int stage)
    {
        string[] names = stageStates != null && stageStates.Length > 0 ? stageStates : stageCount >= 4 ? Four : Three;
        string wanted = names[Mathf.Clamp(stage, 0, names.Length - 1)];
        return RenderUtil.FirstState(animator, wanted, "burn", "fire", "medium");
    }

    void Update()
    {
        if (fuel == null || animator == null) return;

        bool outNow = hideWhenOut && fuel.fuelLevel <= 0f;
        if (outNow != isOut)
        {
            isOut = outNow;
            animator.enabled = !outNow;
            SetFlameVisible(!outNow);
            if (!outNow) currentStage = -1;   // a re-enabled Animator starts over: resend
        }
        if (isOut) return;
        if (!animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;

        int stage = Mathf.FloorToInt(fuel.fuelLevel * stageCount);
        stage = Mathf.Clamp(stage, 0, Mathf.Max(0, stageCount - 1));

        if (stage != currentStage)
        {
            bool first = currentStage < 0;
            currentStage = stage;
            if (hasStageParam) animator.SetInteger(FuelStageId, stage);
            string state = StateFor(stage);
            if (state != null)
            {
                if (first || stageFade <= 0f) animator.Play(state, 0, Random.value);
                else animator.CrossFadeInFixedTime(state, stageFade, 0);
            }
        }
    }

    void SetFlameVisible(bool visible)
    {
        foreach (Renderer r in flameRenderers) if (r != null) r.enabled = visible;
        for (int i = 0; i < flameBones.Length; i++)
            if (flameBones[i] != null) flameBones[i].localScale = visible ? flameBoneScales[i] : flameBoneScales[i] * 0.001f;
    }
}
