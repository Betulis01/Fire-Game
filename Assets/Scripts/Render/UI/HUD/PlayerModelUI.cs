using UnityEngine;
using UnityEngine.UI;

// The player model in the Character page: a visual-only copy of the player's 3D model
// (worn gear and drawn items included), idling far under the world, filmed by its own
// camera into the RawImage here. Built when the page opens and rebuilt when gear or
// loadout changes; destroyed when the page closes, so it costs nothing while playing.
[DefaultExecutionOrder(300)] // after PaperDoll (200) has placed the gear
[RequireComponent(typeof(RawImage))]
public class PlayerModelUI : MonoBehaviour
{
    [SerializeField] HudRoot root;
    [Tooltip("Degrees the model is turned from facing the camera.")]
    [SerializeField] float turn = 20f;

    static readonly Vector3 StagePosition = new(0f, -500f, 0f);

    RenderTexture texture;
    GameObject stage;
    bool dirty;
    Equipment equipment;
    Loadout loadout;

    void OnEnable()
    {
        equipment = root != null ? root.Equipment : null;
        loadout = root != null ? root.Loadout : null;
        if (equipment != null) equipment.Changed += MarkDirty;
        if (loadout != null) loadout.Changed += MarkDirty;
        dirty = true;
    }

    void OnDisable()
    {
        if (equipment != null) equipment.Changed -= MarkDirty;
        if (loadout != null) loadout.Changed -= MarkDirty;
        Clear();
    }

    void MarkDirty() => dirty = true;

    void LateUpdate()
    {
        if (!dirty) return;
        dirty = false;
        Build();
    }

    void Clear()
    {
        if (stage != null) Destroy(stage);
        if (texture != null) { texture.Release(); Destroy(texture); }
        GetComponent<RawImage>().enabled = false;
    }

    void Build()
    {
        Clear();
        GameObject player = root != null ? root.Player : null;
        Transform model = player != null ? RenderUtil.ModelOf(player) : null;
        if (model == null) return;

        // inactive while assembled, so no copied script ever wakes
        stage = new GameObject("Player Model Preview");
        stage.SetActive(false);
        stage.transform.position = StagePosition;

        var body = new GameObject("Body").transform;
        body.SetParent(stage.transform, false);
        body.localRotation = Quaternion.Euler(0f, turn, 0f);

        Transform copy = Instantiate(model.gameObject, body, false).transform;
        copy.localPosition = Vector3.zero;
        copy.localRotation = Quaternion.identity;
        copy.localScale = model.lossyScale;

        // worn gear hangs beside the model, not under it (PaperDoll)
        Quaternion toModel = Quaternion.Inverse(model.rotation);
        foreach (Transform child in player.transform)
        {
            if (!child.name.StartsWith("Gear_")) continue;
            Transform gear = Instantiate(child.gameObject, body, false).transform;
            gear.localPosition = toModel * (child.position - model.position);
            gear.localRotation = toModel * child.rotation;
            gear.localScale = child.lossyScale;
        }

        StripHeldItems(copy);
        MonoBehaviour[] scripts = stage.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = scripts.Length - 1; i >= 0; i--) DestroyImmediate(scripts[i]);
        foreach (Collider c in stage.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (Rigidbody rb in stage.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
        foreach (Light l in stage.GetComponentsInChildren<Light>(true)) DestroyImmediate(l);

        stage.SetActive(true);
        foreach (Animator a in stage.GetComponentsInChildren<Animator>())
        {
            a.updateMode = AnimatorUpdateMode.UnscaledTime;
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (RenderUtil.HasState(a, "idle")) { a.Play("idle"); a.Update(0f); }
        }
        Film();
    }

    // Each drawn item is replaced by just its model (the item's scripts stay behind).
    static void StripHeldItems(Transform copy)
    {
        foreach (WorldItem item in copy.GetComponentsInChildren<WorldItem>(true))
        {
            Transform itemModel = RenderUtil.ModelOf(item.gameObject);
            if (item.gameObject.activeSelf && itemModel != null)
            {
                Transform visual = Instantiate(itemModel.gameObject, item.transform.parent, false).transform;
                visual.localPosition = item.transform.localPosition + item.transform.localRotation * itemModel.localPosition;
                visual.localRotation = item.transform.localRotation * itemModel.localRotation;
            }
            DestroyImmediate(item.gameObject);
        }
    }

    void Film()
    {
        var rect = (RectTransform)transform;
        int w = Mathf.Max(1, (int)rect.rect.width * 2), h = Mathf.Max(1, (int)rect.rect.height * 2);
        texture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);

        const float height = 2f;   // metres in frame, a little over the character
        var cam = new GameObject("Camera").AddComponent<Camera>();
        cam.transform.SetParent(stage.transform, false);
        cam.transform.localPosition = new Vector3(0f, 0.9f, 4f);
        cam.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        cam.orthographic = true;
        cam.orthographicSize = height / 2f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 8f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.clear;
        cam.targetTexture = texture;

        // its own lamp, so it reads at night too (far too short-ranged to reach the world)
        var lamp = new GameObject("Lamp").AddComponent<Light>();
        lamp.transform.SetParent(stage.transform, false);
        lamp.transform.localPosition = new Vector3(1f, 2f, 2f);
        lamp.type = LightType.Point;
        lamp.range = 6f;
        lamp.intensity = 4f;

        var image = GetComponent<RawImage>();
        image.texture = texture;
        image.enabled = true;
    }
}
