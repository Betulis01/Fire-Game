using System.Collections.Generic;
using UnityEngine;

// Shared 3D render helpers (render worker): model lookup, visual-only clones of an
// item's model, bone sockets that follow an animated bone, and Animator helpers.
public static class RenderUtil
{
    // The ModelRig of an entity: on this object or a parent.
    public static ModelRig RigOf(Component c) => c == null ? null : c.GetComponentInParent<ModelRig>();

    // The ModelRig that draws THIS object: its own, else its item's (the nearest
    // WorldItem ancestor -- never the wielder's rig while the item hangs on a grip),
    // else (props, stations) the nearest one above it.
    public static ModelRig OwnRig(Component c)
    {
        if (c == null) return null;
        if (c.TryGetComponent(out ModelRig own)) return own;
        WorldItem item = c.GetComponentInParent<WorldItem>(true);
        if (item != null) return item.GetComponent<ModelRig>();
        return c.GetComponentInParent<ModelRig>(true);
    }

    // The 3D model transform that draws THIS object (see OwnRig).
    public static Transform OwnModel(Component c)
    {
        if (c == null) return null;
        ModelRig rig = OwnRig(c);
        if (rig != null && rig.model != null) return rig.model;
        Transform m = ModelOf(c.gameObject);
        if (m != null) return m;
        WorldItem item = c.GetComponentInParent<WorldItem>(true);
        if (item != null) return ModelOf(item.gameObject);
        return rig != null ? ModelOf(rig.gameObject) : null;
    }

    // The Animator a ModelRig drives, resolving it the same way ModelRig.Awake does
    // (so callers whose Awake runs before ModelRig's still find it).
    public static Animator AnimatorOf(ModelRig rig)
    {
        if (rig == null) return null;
        if (rig.animator != null) return rig.animator;
        Transform model = ModelOf(rig.gameObject);
        return model != null ? model.GetComponentInChildren<Animator>(true) : rig.GetComponentInChildren<Animator>(true);
    }

    // The 3D model child of an entity / item: ModelRig.model, else a child named
    // "Model", else null.
    public static Transform ModelOf(GameObject go)
    {
        if (go == null) return null;
        if (go.TryGetComponent(out ModelRig rig) && rig.model != null) return rig.model;
        Transform t = go.transform.Find("Model");
        return t;
    }

    // Every mesh renderer of an object (skips particles, trails, lines, sprites).
    public static Renderer[] MeshRenderers(GameObject go)
    {
        var list = new List<Renderer>();
        if (go == null) return list.ToArray();
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            if ((r is MeshRenderer || r is SkinnedMeshRenderer) && !OutlineHull.Is(r)) list.Add(r);
        return list.ToArray();
    }

    // A visual-only copy of an item's model (for gear worn on the body, weapons on
    // the back): every collider, rigidbody, light, animator-less behaviour is stripped
    // so the copy never touches gameplay. Null when the item has no 3D model.
    public static GameObject CloneModel(GameObject item, Transform parent, string name)
    {
        Transform model = ModelOf(item);
        if (model == null) return null;

        Vector3 worldScale = model.lossyScale;
        GameObject copy = Object.Instantiate(model.gameObject, parent, false);
        copy.name = name;
        copy.SetActive(true);
        foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
        foreach (Rigidbody rb in copy.GetComponentsInChildren<Rigidbody>(true)) Object.Destroy(rb);
        foreach (Light l in copy.GetComponentsInChildren<Light>(true)) Object.Destroy(l);
        foreach (MonoBehaviour mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Object.Destroy(mb);
        foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
        SetWorldScale(copy.transform, worldScale);
        return copy;
    }

    public static void SetWorldScale(Transform t, Vector3 worldScale)
    {
        Vector3 p = t.parent != null ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(
            p.x != 0f ? worldScale.x / p.x : worldScale.x,
            p.y != 0f ? worldScale.y / p.y : worldScale.y,
            p.z != 0f ? worldScale.z / p.z : worldScale.z);
    }

    // ----- animator ---------------------------------------------------------------------
    public static bool HasState(Animator a, string state, int layer = 0) =>
        a != null && a.runtimeAnimatorController != null && a.HasState(layer, Animator.StringToHash(state));

    public static bool HasParameter(Animator a, string name, AnimatorControllerParameterType type)
    {
        if (a == null || a.runtimeAnimatorController == null) return false;
        foreach (AnimatorControllerParameter p in a.parameters)
            if (p.type == type && p.name == name) return true;
        return false;
    }

    // The state being entered while a transition runs, else the current one.
    public static AnimatorStateInfo ActiveState(Animator a, int layer = 0) =>
        a.IsInTransition(layer) ? a.GetNextAnimatorStateInfo(layer) : a.GetCurrentAnimatorStateInfo(layer);

    public static AnimatorClipInfo[] ActiveClips(Animator a, int layer = 0) =>
        a.IsInTransition(layer) ? a.GetNextAnimatorClipInfo(layer) : a.GetCurrentAnimatorClipInfo(layer);

    // First of `names` the animator has a state for; null for none.
    public static string FirstState(Animator a, params string[] names)
    {
        foreach (string n in names)
            if (!string.IsNullOrEmpty(n) && HasState(a, n)) return n;
        return null;
    }
}

// Follows an animated bone of a ModelRig without depending on the bone's local axes:
// the bone's rotation at bind time (relative to the model) is the rest, and anything
// placed through the socket is posed in MODEL space (x right, y up, z forward) and
// then carried along by the bone's motion away from that rest.
public sealed class BoneSocket
{
    readonly Transform model;
    public readonly Transform bone;
    readonly Quaternion restRelative;   // bone rotation in model space at bind time

    public bool Valid => model != null && bone != null;

    public BoneSocket(ModelRig rig, string boneName)
    {
        if (rig == null) return;
        model = rig.model != null ? rig.model : RenderUtil.ModelOf(rig.gameObject);
        if (model == null || string.IsNullOrEmpty(boneName)) return;
        bone = ModelRig.FindDeep(model, boneName);
        if (bone != null) restRelative = Quaternion.Inverse(model.rotation) * bone.rotation;
    }

    // Place `t` at the bone + offset (model space, world units) with a model-space rotation.
    public void Place(Transform t, Vector3 offset, Quaternion modelSpaceRotation)
    {
        if (!Valid || t == null) return;
        Quaternion rest = model.rotation * restRelative;
        Quaternion delta = bone.rotation * Quaternion.Inverse(rest);   // bone motion since bind, world
        t.SetPositionAndRotation(bone.position + delta * (model.rotation * offset),
                                 delta * model.rotation * modelSpaceRotation);
    }
}
