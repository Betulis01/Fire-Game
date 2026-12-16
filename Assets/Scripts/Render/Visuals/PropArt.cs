using UnityEngine;

// A prop's art: the prop's model is its ModelRig's model (the "Model" child, an
// FBX instance with its Animator). On Awake the model gets a random yaw and a
// slight size change (randomYaw / scaleRange) so a forest of the same tree never
// looks stamped, and TargetHighlight is attached so the highlight is owned (hidden)
// from the start.
//
//   - Part(name): a named piece of the model, e.g. the blueberry bush's "Berries"
//     mesh (BlueBerryBush_Berries) that Harvestable hides once picked.
//   - Animator: the model's Animator (sway / hit / collide states).
//   - controller: optional override controller for the model's Animator.
public class PropArt : MonoBehaviour
{
    [Tooltip("Controller for the model's Animator. Optional: only assigned when the model has none.")]
    [SerializeField] RuntimeAnimatorController controller;

    [Header("3D variation")]
    [Tooltip("Turn the model to a random yaw on spawn.")]
    [SerializeField] bool randomYaw = true;
    [Tooltip("Random uniform scale range of the model.")]
    [SerializeField] Vector2 scaleRange = new(0.92f, 1.08f);
    [Tooltip("Start looping clips (sway) at a random time so neighbours don't move in sync.")]
    [SerializeField] bool randomPhase = true;

    Transform art;
    Animator animator;
    Renderer[] renderers;
    bool varied;

    // The 3D model (ModelRig.model / "Model").
    public Transform Art => art != null ? art : art = RenderUtil.ModelOf(gameObject);
    public Animator Animator
    {
        get
        {
            if (animator != null) return animator;
            animator = RenderUtil.AnimatorOf(GetComponent<ModelRig>());
            if (animator == null && Art != null) animator = Art.GetComponentInChildren<Animator>(true);
            return animator;
        }
    }
    public Renderer[] Renderers =>
        renderers ??= Art != null ? Art.GetComponentsInChildren<Renderer>(true) : new Renderer[0];

    // A piece of the model by name: an object named exactly `partName`, or ending in
    // "_" + partName ("Berries" finds BlueBerryBush_Berries). Null when there's none.
    public Renderer Part(string partName)
    {
        if (string.IsNullOrEmpty(partName)) return null;
        string suffix = "_" + partName;
        foreach (Renderer r in Renderers)
        {
            if (r == null) continue;
            string n = r.gameObject.name;
            if (n == partName || n.EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase)) return r;
        }
        return null;
    }

    void Awake()
    {
        Animator a = Animator;
        if (controller != null && a != null && a.runtimeAnimatorController == null) a.runtimeAnimatorController = controller;
        TargetHighlight.Attach(gameObject);
    }

    // After every Awake (ModelRig's included, which would reset a facing set earlier).
    void Start()
    {
        Vary();
        if (!randomPhase) return;
        Animator a = Animator;
        if (a == null || !a.isActiveAndEnabled || a.runtimeAnimatorController == null) return;
        AnimatorStateInfo st = a.GetCurrentAnimatorStateInfo(0);
        if (st.loop) a.Play(st.shortNameHash, 0, Random.value);
    }

    // Random yaw + size, once per instance (a dropped / re-spawned item keeps its look).
    void Vary()
    {
        if (varied) return;
        varied = true;
        Transform model = RenderUtil.ModelOf(gameObject);
        if (model == null) return;

        // (a Harvestable scales its model itself when cut down; leave its size alone)
        if (scaleRange.x > 0f && scaleRange.y > 0f && scaleRange != Vector2.one && GetComponent<Harvestable>() == null)
            model.localScale *= Random.Range(Mathf.Min(scaleRange.x, scaleRange.y), Mathf.Max(scaleRange.x, scaleRange.y));

        if (!randomYaw) return;
        float a = Random.Range(0f, Mathf.PI * 2f);
        Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
        if (TryGetComponent(out ModelRig rig)) rig.SetFacing(dir, instant: true);
        else model.rotation = Ground.FacingRotation(dir) * model.rotation;
    }
}
