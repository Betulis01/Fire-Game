using System.Collections;
using UnityEngine;

// A woodpile rack. Logs dropped onto it (LogRackReceiver: Q in its zone, a throw, a bag
// stack dragged here) fly into the next free slot -- the model's Slot_01 ... Slot_20
// markers, bottom row first -- and the rack plays its settle clip as each one lands.
// E takes the newest log back out into the hands (or the ground, like any pickup).
// The logs on the rack are just the log's model (no components), so nothing on it can be
// hit or picked up on its own; the real item is spawned again when it is taken out.
public class LogRack : Interactable
{
    [Tooltip("Item ids the rack accepts. Every kind of Wood has the id \"Wood\".")]
    public string[] acceptedIds = { "Wood" };

    [Tooltip("Seconds a dropped log takes to fly into its slot.")]
    [Min(0.05f)] public float dropTime = 0.28f;

    [Tooltip("How far above the straight line (world units) a flying log peaks.")]
    public float dropArc = 0.25f;

    [Tooltip("Animator state of the rack model played as each log lands.")]
    public string settleState = "log_added";

    class Slot
    {
        public Transform t;
        public GameObject view;      // the log's model standing in for it
        public ItemDefinition def;
        public bool landed;          // false while still flying in
    }

    Slot[] slots = new Slot[0];
    Animator animator;
    int order;                        // landing counter
    int[] landOrder = new int[0];     // when each slot's log landed (newest = highest)

    public int Capacity => slots.Length;
    public int Count
    {
        get
        {
            int n = 0;
            foreach (Slot s in slots) if (s.def != null) n++;
            return n;
        }
    }
    public bool IsFull => Count >= Capacity;

    void Awake()
    {
        ModelRig rig = GetComponent<ModelRig>();
        Transform model = rig != null && rig.model != null ? rig.model : transform;
        var found = new System.Collections.Generic.List<Slot>();
        for (int i = 1; ; i++)
        {
            Transform t = ModelRig.FindDeep(model, $"Slot_{i:D2}");
            if (t == null) break;
            found.Add(new Slot { t = t });
        }
        slots = found.ToArray();
        landOrder = new int[slots.Length];
        animator = RenderUtil.AnimatorOf(rig);
    }

    void OnDestroy()
    {
        // a log still in the air is not parented to the rack: it goes with it
        foreach (Slot s in slots)
            if (s.view != null && s.view.transform.parent == null) Destroy(s.view);
    }

    bool IdAccepted(ItemDefinition def)
    {
        if (def == null) return false;
        foreach (string id in acceptedIds) if (def.id == id) return true;
        return false;
    }

    int FreeSlot()
    {
        for (int i = 0; i < slots.Length; i++) if (slots[i].def == null) return i;
        return -1;
    }

    int Newest()
    {
        int best = -1;
        for (int i = 0; i < slots.Length; i++)
            if (slots[i].def != null && slots[i].landed && (best < 0 || landOrder[i] > landOrder[best])) best = i;
        return best;
    }

    // Whether one of this item would be taken: an accepted log, with a free slot, and a
    // model to show on the rack.
    public bool CanStack(WorldItem wi) =>
        wi != null && IdAccepted(wi.item) && FreeSlot() >= 0 && wi.item.prefab != null
        && RenderUtil.ModelOf(wi.item.prefab) != null;

    // Take one log (the caller removes it from the hand). It flies in from where the
    // given item is now. False if it doesn't fit.
    public bool Add(WorldItem wi)
    {
        if (!CanStack(wi)) return false;
        int i = FreeSlot();
        Slot s = slots[i];

        Transform src = RenderUtil.ModelOf(wi.item.prefab);
        GameObject view = MakeView(src);
        Vector3 from = wi.gameObject.activeInHierarchy ? wi.transform.position : s.t.position + Vector3.up * 0.8f;
        Quaternion fromRot = wi.gameObject.activeInHierarchy ? wi.transform.rotation : s.t.rotation;
        view.transform.SetPositionAndRotation(from, fromRot);

        s.def = wi.item;
        s.view = view;
        s.landed = false;
        StartCoroutine(Fly(i, src.localScale, from, fromRot));
        return true;
    }

    // The log's model with everything else stripped: it only has to be seen.
    static GameObject MakeView(Transform src)
    {
        GameObject view = Instantiate(src.gameObject);
        view.name = "RackLog";
        foreach (Animator a in view.GetComponentsInChildren<Animator>(true)) a.enabled = false;
        foreach (Collider c in view.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (Renderer r in view.GetComponentsInChildren<Renderer>(true))   // no snow on a stacked log
        {
            string n = r.gameObject.name;
            if (n.Equals("Snow", System.StringComparison.OrdinalIgnoreCase)
                || n.EndsWith("_Snow", System.StringComparison.OrdinalIgnoreCase)) r.enabled = false;
        }
        return view;
    }

    IEnumerator Fly(int i, Vector3 scale, Vector3 from, Quaternion fromRot)
    {
        Slot s = slots[i];
        Transform v = s.view.transform;
        v.localScale = scale;
        for (float t = 0f; t < 1f; t += Time.deltaTime / dropTime)
        {
            if (s.view == null || s.t == null) yield break;
            float e = t * t * (3f - 2f * t);
            v.SetPositionAndRotation(
                Vector3.Lerp(from, s.t.position, e) + Vector3.up * (dropArc * Mathf.Sin(Mathf.PI * e)),
                Quaternion.Slerp(fromRot, s.t.rotation, e));
            yield return null;
        }
        if (s.view == null || s.t == null) yield break;
        v.SetParent(s.t, false);
        v.localPosition = Vector3.zero;
        v.localRotation = Quaternion.identity;
        v.localScale = scale;
        s.landed = true;
        landOrder[i] = ++order;
        if (animator != null && RenderUtil.HasState(animator, settleState))
            animator.CrossFadeInFixedTime(settleState, 0.03f, 0, 0f);
    }

    // E: the newest log that has landed goes into the hands, like picking it up off the ground.
    public override bool CanInteract(PlayerController player) => Newest() >= 0;

    public override bool Interact(PlayerController player)
    {
        int i = Newest();
        if (i < 0 || player == null) return false;
        Slot s = slots[i];
        ItemDefinition def = s.def;
        Vector3 at = s.t.position;
        Quaternion rot = s.t.rotation;

        GameObject go = Instantiate(def.prefab, at, rot);
        go.SetActive(true);
        if (!go.TryGetComponent(out WorldItem wi)) { Destroy(go); return false; }

        if (s.view != null) Destroy(s.view);
        s.view = null; s.def = null; s.landed = false;

        ItemEvents.RaisePickedUp(def, at, auto: false);
        if (!(player.TryGetComponent(out Inventory inventory) && inventory.TryTake(wi)))
            if (player.TryGetComponent(out PlayerInteractor interactor)) interactor.Fumble(wi);
        return true;
    }
}
