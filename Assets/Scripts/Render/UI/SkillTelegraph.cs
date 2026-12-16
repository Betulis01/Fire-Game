using System.Collections.Generic;
using UnityEngine;

// The ground telegraph of an aimed spell -- armed, or mid-cast while it still chooses
// its target (ActiveSkillSlots.TryGetAiming): its shape (ActiveSkill.TryGetAim) laid
// flat from the swing origin along the aim -- a cone's wedge, or a lane -- plus a ring
// under the target it would hit (TargetPreview's primary while it previews the spell).
// Both are pixel textures built at runtime at the art's PPU (a translucent fill inside a
// 1 px rim), cached per size, drawn on flat quads lying on the ground (XZ, y =
// GroundQuad.Height) and yawed with Ground.GroundAngleToRotation. Sits on the player next
// to AimIndicator; the renderers live on objects of their own, unparented, so the
// player's model rotation can't tilt them. Runs after TargetPreview, so the ring sits on
// this frame's target.
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(ActiveSkillSlots))]
public class SkillTelegraph : MonoBehaviour
{
    [Tooltip("Render queue offset of the shape (the ring draws one above).")]
    [SerializeField] int sortingOrder = 0;
    [Tooltip("Optional unlit transparent material for the telegraphs. Defaults to Sprites/Default.")]
    [SerializeField] Material material;
    [Tooltip("Art pixels per world unit, so the shapes' pixels match the sprites'.")]
    [SerializeField] int pixelsPerUnit = 32;

    [Header("Shape")]
    [SerializeField] Color shapeFill = new(1f, 0.8f, 0f, 0.12f);
    [SerializeField] Color shapeRim = new(1f, 0.8f, 0f, 0.55f);

    [Header("Target ring")]
    [SerializeField] Color ringFill = new(1f, 0.8f, 0f, 0.15f);
    [SerializeField] Color ringRim = new(1f, 0.8f, 0f, 1f);
    [Tooltip("World units the ring reaches past each side of the target's hurt collider.")]
    [SerializeField] float ringPadding = 0.15f;
    [SerializeField] float minRingWidth = 0.5f;

    ActiveSkillSlots skills;
    TargetPreview preview;
    WeaponUse weaponUse;
    Camera cam;
    Flat shape;
    Flat ring;

    // a pixel texture on a ground quad, with its own material (per texture)
    sealed class Shape
    {
        public Texture2D tex;
        public Mesh mesh;
        public Material mat;
    }

    // a flat ground renderer showing one cached Shape at a time
    sealed class Flat
    {
        public MeshRenderer renderer;
        public MeshFilter filter;
        public int queue;
        public bool enabled { get => renderer.enabled; set => renderer.enabled = value; }
        public Transform transform => renderer.transform;
        public void Show(Shape s)
        {
            if (filter.sharedMesh != s.mesh) filter.sharedMesh = s.mesh;
            if (renderer.sharedMaterial != s.mat) { s.mat.renderQueue = queue; renderer.sharedMaterial = s.mat; }
        }
    }

    readonly Dictionary<(int length, int arc, bool lane, int width), Shape> shapeCache = new();
    readonly Dictionary<(int w, int h), Shape> ringCache = new();

    void Awake()
    {
        skills = GetComponent<ActiveSkillSlots>();
        preview = GetComponent<TargetPreview>();
        weaponUse = GetComponent<WeaponUse>();
        shape = MakeRenderer("Skill Telegraph", sortingOrder);
        ring = MakeRenderer("Skill Target Ring", sortingOrder + 1);
    }

    Flat MakeRenderer(string name, int order)
    {
        MeshRenderer mr = GroundQuad.Create(name, out MeshFilter mf);
        return new Flat { renderer = mr, filter = mf, queue = 3100 + order };
    }

    void OnDisable()
    {
        if (shape != null && shape.renderer != null) shape.enabled = false;
        if (ring != null && ring.renderer != null) ring.enabled = false;
    }

    void OnDestroy()
    {
        if (shape != null && shape.renderer != null) Destroy(shape.renderer.gameObject);
        if (ring != null && ring.renderer != null) Destroy(ring.renderer.gameObject);
        foreach (Shape s in shapeCache.Values) Release(s);
        foreach (Shape s in ringCache.Values) Release(s);
    }

    static void Release(Shape s)
    {
        if (s == null) return;
        if (s.tex != null) Destroy(s.tex);
        if (s.mesh != null) Destroy(s.mesh);
        if (s.mat != null) Destroy(s.mat);
    }

    void LateUpdate()
    {
        bool playing = UserInput.Instance != null
                       && (GameStateManager.Instance == null || GameStateManager.Instance.State == GameState.Playing);
        SkillAim aim = default;
        bool aiming = playing && skills.TryGetAiming(out ActiveSkill skill, out HandSide side) && skill.TryGetAim(side, out aim);
        if (!aiming)
        {
            shape.enabled = ring.enabled = false;
            return;
        }

        Vector2 origin = weaponUse != null ? weaponUse.Origin : transform.GroundPos();
        if (cam == null) cam = weaponUse != null && weaponUse.cam != null ? weaponUse.cam : Camera.main;
        Vector2 dir = UserInput.Instance.AimDirection(origin, cam);

        shape.Show(ShapeSprite(aim));
        shape.transform.SetPositionAndRotation(origin.ToWorld(GroundQuad.Height), Ground.GroundAngleToRotation(Ground.Angle(dir)));
        shape.enabled = true;

        Hurtbox target = preview != null && preview.PreviewingSkill ? preview.PrimaryHurtbox : null;
        if (target == null || target.HurtCollider == null || target.Owner == null)
        {
            ring.enabled = false;
            return;
        }
        float width = Mathf.Max(minRingWidth, Mathf.Max(target.HurtCollider.bounds.size.x, target.HurtCollider.bounds.size.z) + 2f * ringPadding);
        ring.Show(RingSprite(width));
        ring.transform.SetPositionAndRotation(target.Owner.transform.GroundPos().ToWorld(GroundQuad.Height + 0.005f),
                                              Quaternion.identity);
        ring.enabled = true;
    }

    Shape ShapeSprite(in SkillAim aim)
    {
        int length = Mathf.Max(1, Mathf.RoundToInt(aim.range * pixelsPerUnit));
        int width = aim.lane ? Mathf.Max(1, Mathf.RoundToInt(aim.width * pixelsPerUnit)) : 0;
        int arc = aim.lane ? 0 : Mathf.RoundToInt(aim.arc);
        var key = (length, arc, aim.lane, width);
        if (shapeCache.TryGetValue(key, out Shape sprite) && sprite != null) return sprite;

        sprite = aim.lane ? Lane(length, width) : Wedge(length, arc);
        shapeCache[key] = sprite;
        return sprite;
    }

    // A cone of `arc` degrees and `radius` pixels from the texture's centre pixel (the
    // pivot), pointing along +X; 360 is a full disc.
    Shape Wedge(int radius, float arc)
    {
        int size = radius * 2 + 1;
        float half = arc * 0.5f;
        var inside = new bool[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - radius, dy = y - radius;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                inside[y * size + x] = d <= radius
                    && (d < 0.5f || Mathf.Abs(Mathf.Atan2(dy, dx) * Mathf.Rad2Deg) <= half);
            }
        }
        return Paint(inside, size, size, new Vector2(0.5f, 0.5f), shapeFill, shapeRim);
    }

    // A strip `length` long and `width` wide, pivoted at its near end's middle.
    Shape Lane(int length, int width)
    {
        var inside = new bool[length * width];
        for (int i = 0; i < inside.Length; i++) inside[i] = true;
        return Paint(inside, length, width, new Vector2(0f, 0.5f), shapeFill, shapeRim);
    }

    // A circle `worldWidth` across, lying on the ground (the 3D camera's perspective
    // does the flattening the 2D ellipse faked); odd sizes so it centres on a pixel.
    Shape RingSprite(float worldWidth)
    {
        int w = Mathf.Max(3, Mathf.RoundToInt(worldWidth * pixelsPerUnit)) | 1;
        int h = w;
        if (ringCache.TryGetValue((w, h), out Shape sprite) && sprite != null) return sprite;

        float a = w * 0.5f, b = h * 0.5f;
        var inside = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f - a) / a, v = (y + 0.5f - b) / b;
                inside[y * w + x] = u * u + v * v <= 1f;
            }
        }
        sprite = Paint(inside, w, h, new Vector2(0.5f, 0.5f), ringFill, ringRim);
        ringCache[(w, h)] = sprite;
        return sprite;
    }

    // `fill` inside the shape, `rim` on its edge: inside pixels with a 4-neighbour out.
    Shape Paint(bool[] inside, int w, int h, Vector2 pivot, Color32 fill, Color32 rim)
    {
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (!inside[i]) continue;
                bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1
                            || !inside[i - 1] || !inside[i + 1] || !inside[i - w] || !inside[i + w];
                px[i] = edge ? rim : fill;
            }
        }

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
        };
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return new Shape
        {
            tex = tex,
            mesh = GroundQuad.TextureQuad(w, h, pivot, pixelsPerUnit),
            mat = GroundQuad.MakeMaterial(tex, material),
        };
    }
}
