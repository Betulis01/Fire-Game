using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Reactive snow. Keeps a top-down "how far is the snow pressed down" texture around the
// player and hands it to FireGame/Snow as globals. It stores depth, not world height, so
// the same data works on flat tiles and later on a 3D terrain.
//
// The texture wraps (uv = worldXZ / windowSize), so the window follows the player without
// copying anything: only the strip that scrolls in gets cleared. Also tracks the melted
// patches around stationary heat sources.
[DefaultExecutionOrder(100)]   // after SnowTrail, so this frame's steps are drawn this frame
public class SnowField : MonoBehaviour
{
    public static SnowField Instance { get; private set; }

    const int MaxMelt = 8;     // must match MAX_MELT in Snow.shader

    [SerializeField] Shader stampShader;

    [Header("Trail texture")]
    [Tooltip("World size covered around the player (metres).")]
    [SerializeField] float windowSize = 32f;
    [SerializeField] int resolution = 1024;
    [Tooltip("Seconds for falling snow to fill a full-depth print. 0 = never.")]
    [SerializeField] float refillSeconds = 90f;

    [Header("Melting around fires")]
    [Tooltip("Melt radius as a fraction of the heat source's current reach.")]
    [SerializeField] float meltFraction = 0.4f;
    [SerializeField] float meltSpeed = 0.15f;      // metres of radius per second
    [SerializeField] float refreezeSpeed = 0.04f;

    static readonly int TrailId = Shader.PropertyToID("_SnowTrailTex");
    static readonly int WindowId = Shader.PropertyToID("_SnowWindow");
    static readonly int MeltId = Shader.PropertyToID("_SnowMelt");
    static readonly int MeltCountId = Shader.PropertyToID("_SnowMeltCount");

    class Patch { public Vector2 pos; public float radius; public bool seen; }

    class Quads
    {
        readonly List<Vector3> verts = new();
        readonly List<Vector2> uvs = new();
        readonly List<Color> colors = new();
        readonly List<int> tris = new();
        public readonly Mesh mesh = new() { hideFlags = HideFlags.HideAndDontSave };

        public bool Any => verts.Count > 0;

        public void Clear() { verts.Clear(); uvs.Clear(); colors.Clear(); tris.Clear(); }

        // centre / axes in texture space (0..1)
        public void Add(Vector2 c, Vector2 ax, Vector2 ay, float value)
        {
            int n = verts.Count;
            verts.Add(c - ax - ay); uvs.Add(new Vector2(-1, -1));
            verts.Add(c - ax + ay); uvs.Add(new Vector2(-1, 1));
            verts.Add(c + ax + ay); uvs.Add(new Vector2(1, 1));
            verts.Add(c + ax - ay); uvs.Add(new Vector2(1, -1));
            for (int i = 0; i < 4; i++) colors.Add(new Color(value, 0, 0, 0));
            tris.Add(n); tris.Add(n + 1); tris.Add(n + 2);
            tris.Add(n); tris.Add(n + 2); tris.Add(n + 3);
        }

        public Mesh Build()
        {
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            return mesh;
        }
    }

    const int StampPass = 0, ClearPass = 1, RefillPass = 2;

    RenderTexture trail;
    Material material;
    CommandBuffer cmd;
    Quads stamps, clears, full;
    Vector2Int centre;       // window centre in world texels
    bool hasCentre;
    float refillTimer;
    Transform follow;

    readonly Dictionary<HeatSource, Patch> patches = new();
    readonly List<HeatSource> gone = new();
    readonly List<Patch> visible = new();
    readonly Vector4[] melt = new Vector4[MaxMelt];

    float Texel => windowSize / resolution;

    void OnEnable()
    {
        if (stampShader == null)
        {
            Debug.LogError("SnowField: no stamp shader. Run Tools/Snow/Set Up Snow.", this);
            enabled = false;
            return;
        }
        Instance = this;
        material = new Material(stampShader) { hideFlags = HideFlags.HideAndDontSave };
        cmd = new CommandBuffer { name = "Snow trails" };
        stamps = new Quads();
        clears = new Quads();
        full = new Quads();
        full.Add(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), new Vector2(0f, 0.5f), 1f / 255f);
        full.Build();
        CreateTexture();
    }

    void OnDisable()
    {
        if (Instance != this) return;
        Instance = null;
        Shader.SetGlobalVector(WindowId, Vector4.zero);   // the shader reads this as "no trails"
        Shader.SetGlobalInteger(MeltCountId, 0);
        if (trail != null) { trail.Release(); Destroy(trail); }
        Destroy(material);
        Destroy(stamps.mesh); Destroy(clears.mesh); Destroy(full.mesh);
        cmd.Release();
        patches.Clear();
    }

    void CreateTexture()
    {
        if (trail == null)
            trail = new RenderTexture(resolution, resolution, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear)
            {
                name = "SnowTrail",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
        trail.Create();
        hasCentre = false;    // next frame clears everything
    }

    // Press the snow at a ground point: an ellipse, halfSize.x along `heading`.
    public void Stamp(Vector2 ground, Vector2 heading, Vector2 halfSize, float strength)
    {
        if (!hasCentre) return;
        Vector2 offset = ground - (Vector2)centre * Texel;
        float limit = windowSize * 0.5f - Mathf.Max(halfSize.x, halfSize.y);
        if (Mathf.Abs(offset.x) > limit || Mathf.Abs(offset.y) > limit) return;

        heading = heading.sqrMagnitude > 1e-6f ? heading.normalized : Vector2.up;
        Vector2 ax = heading * (halfSize.x / windowSize);
        Vector2 ay = new Vector2(-heading.y, heading.x) * (halfSize.y / windowSize);
        var c = new Vector2(Mathf.Repeat(ground.x / windowSize, 1f), Mathf.Repeat(ground.y / windowSize, 1f));

        // a stamp over the texture's edge is drawn again on the other side
        float e = Mathf.Max(halfSize.x, halfSize.y) / windowSize;
        int wx = c.x < e ? 1 : c.x > 1f - e ? -1 : 0;
        int wy = c.y < e ? 1 : c.y > 1f - e ? -1 : 0;
        stamps.Add(c, ax, ay, strength);
        if (wx != 0) stamps.Add(c + new Vector2(wx, 0), ax, ay, strength);
        if (wy != 0) stamps.Add(c + new Vector2(0, wy), ax, ay, strength);
        if (wx != 0 && wy != 0) stamps.Add(c + new Vector2(wx, wy), ax, ay, strength);
    }

    void LateUpdate()
    {
        if (!trail.IsCreated()) CreateTexture();    // lost on a graphics device reset

        if (follow == null)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            var rig = cam.GetComponent<CameraFollow>();
            follow = rig != null && rig.target != null ? rig.target : cam.transform;
        }

        Vector2 at = follow.GroundPos();
        var next = new Vector2Int(Mathf.RoundToInt(at.x / Texel), Mathf.RoundToInt(at.y / Texel));

        cmd.Clear();
        cmd.SetRenderTarget(trail);
        bool draw = Scroll(next);

        if (refillSeconds > 0f)
        {
            refillTimer += Time.deltaTime;
            float step = refillSeconds / 255f;    // the texture has 255 levels
            if (refillTimer >= step)
            {
                refillTimer %= step;
                cmd.DrawMesh(full.mesh, Matrix4x4.identity, material, 0, RefillPass);
                draw = true;
            }
        }

        if (stamps.Any)
        {
            cmd.DrawMesh(stamps.Build(), Matrix4x4.identity, material, 0, StampPass);
            draw = true;
        }

        if (draw) Graphics.ExecuteCommandBuffer(cmd);
        stamps.Clear();

        Shader.SetGlobalTexture(TrailId, trail);
        Shader.SetGlobalVector(WindowId,
            new Vector4(centre.x * Texel, centre.y * Texel, windowSize, 1f / resolution));

        UpdateMelt(at);
    }

    // Moves the window, clearing what scrolled in. True if anything was queued.
    bool Scroll(Vector2Int next)
    {
        Vector2Int d = next - centre;
        Vector2Int from = centre;
        centre = next;

        if (!hasCentre || Mathf.Abs(d.x) >= resolution || Mathf.Abs(d.y) >= resolution)
        {
            hasCentre = true;
            cmd.ClearRenderTarget(false, true, Color.clear);
            return true;
        }
        if (d == Vector2Int.zero) return false;

        int half = resolution / 2;
        clears.Clear();
        if (d.x != 0) ClearStrip(d.x > 0 ? from.x + half : next.x - half, Mathf.Abs(d.x), true);
        if (d.y != 0) ClearStrip(d.y > 0 ? from.y + half : next.y - half, Mathf.Abs(d.y), false);
        cmd.DrawMesh(clears.Build(), Matrix4x4.identity, material, 0, ClearPass);
        return true;
    }

    void ClearStrip(int firstTexel, int count, bool columns)
    {
        float start = Mathf.Repeat((float)firstTexel / resolution, 1f);
        float width = (float)count / resolution;
        Band(start, Mathf.Min(width, 1f - start), columns);
        if (start + width > 1f) Band(0f, start + width - 1f, columns);
    }

    void Band(float start, float width, bool columns)
    {
        float mid = start + width * 0.5f, h = width * 0.5f;
        if (columns) clears.Add(new Vector2(mid, 0.5f), new Vector2(h, 0f), new Vector2(0f, 0.5f), 0f);
        else clears.Add(new Vector2(0.5f, mid), new Vector2(0.5f, 0f), new Vector2(0f, h), 0f);
    }

    // Snow melts slowly around a heat source that stays put; a carried torch never does.
    void UpdateMelt(Vector2 at)
    {
        foreach (Patch p in patches.Values) p.seen = false;

        foreach (HeatSource source in HeatSource.All)
        {
            if (!patches.TryGetValue(source, out Patch p))
                patches[source] = p = new Patch { pos = source.transform.GroundPos() };

            Vector2 pos = source.transform.GroundPos();
            if ((pos - p.pos).sqrMagnitude > 0.0025f) { p.pos = pos; p.radius = 0f; }
            p.seen = true;

            float target = source.WarmthAt(pos) > 0f ? source.EffectiveRange * meltFraction : 0f;
            float speed = target > p.radius ? meltSpeed : refreezeSpeed;
            p.radius = Mathf.MoveTowards(p.radius, target, speed * Time.deltaTime);
        }

        gone.Clear();
        visible.Clear();
        foreach (var pair in patches)
        {
            Patch p = pair.Value;
            if (!p.seen)
            {
                p.radius = Mathf.MoveTowards(p.radius, 0f, refreezeSpeed * Time.deltaTime);
                if (p.radius <= 0f) gone.Add(pair.Key);
            }
            if (p.radius > 0.01f) visible.Add(p);
        }
        foreach (HeatSource key in gone) patches.Remove(key);

        if (visible.Count > MaxMelt)
            visible.Sort((a, b) => (a.pos - at).sqrMagnitude.CompareTo((b.pos - at).sqrMagnitude));

        int n = Mathf.Min(visible.Count, MaxMelt);
        for (int i = 0; i < n; i++) melt[i] = new Vector4(visible[i].pos.x, visible[i].pos.y, visible[i].radius, 0f);
        Shader.SetGlobalVectorArray(MeltId, melt);
        Shader.SetGlobalInteger(MeltCountId, n);
    }
}
