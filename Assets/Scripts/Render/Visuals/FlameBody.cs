using System.Collections.Generic;
using UnityEngine;

// The living flame: replaces a fire model's looping flame mesh with chunky flat-shaded
// tongues built every frame, so the fire never repeats. Tongues sway with waves that
// travel upward, the fire "puffs" at the rate real flames do (slower the wider it is)
// and sheds flamelets, sparks drift up, coals breathe, the light pulses with the
// flames, and a moving flame trails behind. FireRender adds it; the old clips keep
// running underneath, only their flame mesh is hidden.
[DefaultExecutionOrder(200)]   // after the Animator, FireUpright and FireLight
public class FlameBody : MonoBehaviour
{
    const int Sides = 5, Rings = 7;

    // height, radius (Blender units) at empty / low / high / full fuel
    static readonly Vector2[] Campfire = { new(.55f, .11f), new(.70f, .14f), new(.95f, .19f), new(1.15f, .26f) };
    static readonly Vector2[] Mouth    = { new(.13f, .12f), new(.24f, .14f), new(.32f, .16f), new(.40f, .18f) };
    static readonly Vector2[] Chimney  = { new(0f, 0f),     new(.26f, .07f), new(.85f, .14f), new(1.2f, .17f) };
    static readonly Vector2[] Loose    = { new(.26f, .09f), new(.36f, .10f), new(.48f, .13f), new(.70f, .21f) };
    static readonly Vector2[] Torch    = { new(.25f, .055f), new(.29f, .065f), new(.33f, .07f), new(.37f, .075f) };

    static readonly Color Pale = Hex(231, 213, 179), Yellow = Hex(232, 193, 112), Orange = Hex(218, 134, 62),
                          RedOrange = Hex(207, 87, 60), Red = Hex(165, 48, 48);
    static Color Hex(byte r, byte g, byte b) => ((Color)new Color32(r, g, b, 255)).linear;

    class Emitter
    {
        public Vector3 local;            // emitter point, in the animator root's space
        public Vector2[] sizes;
        public int tongues;
        public float sparkRate, seed;
        public Vector3 lean;             // fixed lean (the furnace mouth licks outward)
        public float height, radius, phase, stretch, sparkDebt, pop = 1.5f;
        public Vector3 last, velocity;
        public bool placed;
    }

    struct Puff { public Vector3 pos; public float age, life, size, seed; }
    struct Spark { public Vector3 pos, vel; public float age, life, seed; }

    FireRender owner;
    Fuel fuel;
    FireLight fireLight;
    Transform root;                      // the fire model (its Animator)
    float unit = 0.5f;                   // world units per Blender unit

    readonly List<Emitter> emitters = new();
    readonly List<Puff> puffs = new();
    readonly List<Spark> sparks = new();
    readonly List<Renderer> oldFlames = new();
    readonly List<(Renderer renderer, int index, Color emission)> coals = new();

    readonly List<Vector3> verts = new();
    readonly List<Color> colors = new();
    readonly List<int> tris = new();
    readonly Vector3[,] ring = new Vector3[Rings + 1, Sides];

    Mesh mesh, glowMesh;
    Material flameMaterial, glowMaterial;
    Transform body, glow;
    MaterialPropertyBlock block;
    float time;

    public static void Attach(FireRender render)
    {
        if (render.GetComponent<FlameBody>() == null) render.gameObject.AddComponent<FlameBody>().owner = render;
    }

    // for a fire with no FireRender (the flames on a burning body): always fully alight
    public static void Attach(GameObject effect)
    {
        if (effect.GetComponent<FlameBody>() == null) effect.AddComponent<FlameBody>();
    }

    void Start()
    {
        Shader flame = Resources.Load<Shader>("FireGame/Flame");
        Shader halo = Resources.Load<Shader>("FireGame/FlameGlow");
        Animator animator = owner != null ? owner.animator : GetComponentInChildren<Animator>(true);
        if (animator == null || flame == null || halo == null) { enabled = false; return; }

        fuel = owner != null ? owner.fuel : null;
        fireLight = fuel != null ? fuel.GetComponent<FireLight>() : null;
        root = animator.transform;
        FindEmitters();
        if (emitters.Count == 0) { enabled = false; return; }

        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.gameObject.name;
            if (n.Contains("Fire") || n.Contains("Flame")) oldFlames.Add(r);
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && mats[i].name.Contains("CoalGlow") && mats[i].HasProperty("_EmissionColor"))
                    coals.Add((r, i, mats[i].GetColor("_EmissionColor")));
        }
        block = new MaterialPropertyBlock();

        flameMaterial = new Material(flame);
        glowMaterial = new Material(halo);
        body = MakePart("BurnFx", flameMaterial, out mesh);
        glow = MakePart("BurnHalo", glowMaterial, out glowMesh);
        glowMesh.vertices = new[] { new Vector3(-1, -1), new Vector3(-1, 1), new Vector3(1, 1), new Vector3(1, -1) };
        glowMesh.uv = new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) };
        glowMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        glowMesh.RecalculateBounds();

        if (fuel != null) fuel.FuelAdded += OnFuelAdded;
    }

    void OnDestroy()
    {
        if (fuel != null) fuel.FuelAdded -= OnFuelAdded;
        Destroy(mesh); Destroy(glowMesh); Destroy(flameMaterial); Destroy(glowMaterial);
        if (body != null) Destroy(body.gameObject);
        if (glow != null) Destroy(glow.gameObject);
    }

    // a torch stowed or put away starts clean when it comes back
    void OnDisable()
    {
        puffs.Clear();
        sparks.Clear();
        foreach (Emitter e in emitters) e.placed = false;
        if (mesh != null) mesh.Clear();
    }

    Transform MakePart(string name, Material material, out Mesh m)
    {
        var go = new GameObject(name);
        go.layer = gameObject.layer;
        go.transform.SetParent(transform, false);
        m = new Mesh { name = name };
        m.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }

    // Which fire model this is, told by its bones. The distance between two known bones
    // gives the model's import scale.
    void FindEmitters()
    {
        var bones = new Dictionary<string, Transform>();
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
        Transform Bone(string n) => bones.TryGetValue(n, out Transform t) ? t : null;

        void Calibrate(string a, string b, float blenderDistance)
        {
            if (Bone(a) == null || Bone(b) == null) return;
            float u = Vector3.Distance(Bone(a).position, Bone(b).position) / blenderDistance;
            if (u > 0.05f && u < 3f) unit = u;
        }

        Emitter Add(Transform at, Vector2[] sizes, int tongues, float sparkRate)
        {
            var e = new Emitter
            {
                local = root.InverseTransformPoint(at.position), sizes = sizes, tongues = tongues,
                sparkRate = sparkRate, seed = Random.value * 100f
            };
            emitters.Add(e);
            return e;
        }

        if (Bone("flame_top") != null && Bone("flame_core") != null)        // furnace
        {
            Calibrate("flame_1", "flame_2", 0.161f);
            Add(Bone("flame_top"), Chimney, 4, 0.7f);
            Emitter mouth = Add(Bone("flame_core"), Mouth, 4, 0.15f);
            if (Bone("flame_lick") != null)
            {
                Vector3 outward = Bone("flame_lick").position - Bone("flame_core").position;
                outward.y = 0f;
                mouth.lean = outward.normalized * 0.35f;
            }
        }
        else if (Bone("flame_4") != null && Bone("flame_core") != null)     // campfire
        {
            Calibrate("flame_1", "flame_2", 0.12f);
            Add(Bone("flame_core"), Campfire, 6, 1f);
        }
        else if (Bone("flame_main") != null)                                // a burning body
        {
            Calibrate("flame_l", "flame_r", 0.181f);
            Add(Bone("flame_main"), Loose, 5, 0.6f);
        }
        else if (Bone("flame_l") != null)                                   // torch
        {
            Calibrate("flame_l", "flame_r", 0.05f);   // the sap torch is 1.2x wider, so burns 1.2x bigger
            Add(root, Torch, 3, 0.35f);
        }
    }

    void OnFuelAdded(float amount, ItemDefinition item)
    {
        foreach (Emitter e in emitters) Burst(e, Mathf.RoundToInt(28 * e.sparkRate), 1.8f);
    }

    static float Noise(float x, float seed) => Mathf.PerlinNoise(x, seed * 7.31f) * 2f - 1f;

    static Vector2 SizeAt(Vector2[] s, float level)
    {
        float x = Mathf.Clamp01(level) * (s.Length - 1);
        int i = Mathf.Min((int)x, s.Length - 2);
        return Vector2.Lerp(s[i], s[i + 1], x - i);
    }

    void LateUpdate()
    {
        foreach (Renderer r in oldFlames) if (r != null) r.enabled = false;   // FireRender turns them back on

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        time += dt;

        float level = fuel != null ? fuel.fuelLevel : 1f;
        bool dark = owner != null && owner.hideWhenOut && level <= 0f;

        Vector3 origin = root.TransformPoint(emitters[0].local);
        body.SetPositionAndRotation(origin, Quaternion.identity);
        Vector3 s = transform.lossyScale;
        body.localScale = new Vector3(1f / Mathf.Max(s.x, 1e-4f), 1f / Mathf.Max(s.y, 1e-4f), 1f / Mathf.Max(s.z, 1e-4f));

        verts.Clear(); colors.Clear(); tris.Clear();
        foreach (Emitter e in emitters)
        {
            Step(e, dt, level, dark);
            if (e.height > 0.02f * unit) Tongues(e, origin);
        }
        Particles(dt, origin);

        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetColors(colors);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();

        React(emitters[0]);
    }

    void Step(Emitter e, float dt, float level, bool dark)
    {
        Vector3 pos = root.TransformPoint(e.local);
        if (!e.placed || (pos - e.last).sqrMagnitude > 4f)
        {
            e.placed = true;
            e.last = pos;
            e.velocity = Vector3.zero;
            Vector2 start = dark ? Vector2.zero : SizeAt(e.sizes, level) * unit;
            e.height = start.x;
            e.radius = start.y;
        }
        if (dt <= 0f) return;

        e.velocity = Vector3.Lerp(e.velocity, (pos - e.last) / dt, 1f - Mathf.Exp(-12f * dt));
        e.last = pos;

        Vector2 want = dark ? Vector2.zero : SizeAt(e.sizes, level) * unit;
        float ease = 1f - Mathf.Exp(-1.6f * dt);
        e.height = Mathf.Lerp(e.height, want.x, ease);
        e.radius = Mathf.Lerp(e.radius, want.y, ease);
        if (e.height < 0.02f * unit) return;

        // buoyant flames puff at about 0.48 * sqrt(g / diameter)
        float frequency = 0.48f * Mathf.Sqrt(9.81f / Mathf.Max(0.04f, e.radius));
        float before = e.phase;
        e.phase += dt * frequency * (1f + 0.3f * Noise(time * 0.9f, e.seed));
        e.stretch = Mathf.Sin(e.phase * 2f * Mathf.PI) * 0.6f + 0.4f * Noise(time * 3.1f, e.seed + 9f);

        if (Mathf.Floor(e.phase) != Mathf.Floor(before) && Random.value < 0.8f)
            puffs.Add(new Puff
            {
                pos = pos + new Vector3(Random.Range(-.3f, .3f) * e.radius, e.height * Random.Range(.72f, .9f),
                                        Random.Range(-.3f, .3f) * e.radius),
                life = Random.Range(.25f, .42f), size = Random.Range(.2f, .36f) * e.radius, seed = Random.value * 99f
            });

        e.sparkDebt += dt * 7f * e.sparkRate;
        while (e.sparkDebt >= 1f) { e.sparkDebt -= 1f; Burst(e, 1, 1f); }
        e.pop -= dt;
        if (e.pop <= 0f)     // now and then the wood pops
        {
            e.pop = Random.Range(1.5f, 5.5f);
            Burst(e, Mathf.RoundToInt(Random.Range(5, 12) * e.sparkRate), 1.7f);
        }
    }

    void Burst(Emitter e, int count, float boost)
    {
        if (e.height <= 0.02f * unit) return;
        for (int i = 0; i < count && sparks.Count < 120; i++)
        {
            Vector2 at = Random.insideUnitCircle * (e.radius * 0.7f);
            sparks.Add(new Spark
            {
                pos = root.TransformPoint(e.local) + new Vector3(at.x, e.height * Random.Range(.25f, .7f), at.y),
                vel = new Vector3(Random.Range(-.12f, .12f), Random.Range(.5f, 1.1f) * boost,
                                  Random.Range(-.12f, .12f)) * unit,
                life = Random.Range(.6f, 2f), seed = Random.value * 99f
            });
        }
    }

    static Color Band(float t) => t < .16f ? Pale : t < .38f ? Yellow : t < .64f ? Orange : t < .84f ? RedOrange : Red;

    void Tongues(Emitter e, Vector3 origin)
    {
        // a slow draught every fire shares, plus trailing behind its own movement
        var wind = new Vector3(Noise(time * 0.23f, 1f), 0f, Noise(time * 0.19f, 2f)) * 0.12f;
        Vector3 lean = e.lean + wind + Vector3.ClampMagnitude(-new Vector3(e.velocity.x, 0f, e.velocity.z) * 0.4f, 0.9f);
        Vector3 basePoint = root.TransformPoint(e.local) - origin;

        for (int k = 0; k < e.tongues; k++)
        {
            bool core = k == 0;
            float a = k / (float)Mathf.Max(1, e.tongues - 1) * 2f * Mathf.PI + 0.7f;
            var out2 = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            float off = core ? 0f : e.radius * 0.55f;
            float size = core ? 1f : 0.46f + 0.2f * Noise(time * 1.7f, k + e.seed * 3f);
            float height = e.height * size * (0.86f + 0.14f * e.stretch + 0.1f * Noise(time * 4.3f, k * 7f + e.seed))
                                    * (core ? 0.92f : 1f);
            float width = e.radius * (core ? 0.82f : 0.48f) * (0.9f + 0.1f * Noise(time * 3f, k + 11f));

            for (int j = 0; j <= Rings; j++)
            {
                float t = j / (float)Rings;
                // waves travel up the flame
                float wx = Noise(t * 2.2f - time * 3.6f, k * 13f + e.seed);
                float wz = Noise(t * 2.2f - time * 3.6f, k * 13f + e.seed + 4f);
                float fine = Noise(t * 5f - time * 8f, k * 5f + e.seed + 2f);
                Vector3 c = basePoint + out2 * off * (1f - 0.6f * t)
                          + new Vector3((wx * 0.5f + fine * 0.18f) * e.radius * t, height * t, wz * 0.5f * e.radius * t)
                          + lean * (t * t * height);
                float profile = Mathf.Pow(t + 0.3f, 0.5f) * Mathf.Pow(1f - t, 0.95f) * 1.4f;
                float bulge = 1f + 0.32f * Mathf.Sin(2f * Mathf.PI * (t * 1.3f - e.phase + k * 0.23f)) * Mathf.Min(1f, t * 2f);
                float radius = j < Rings ? Mathf.Max(0f, width * profile * bulge) : 0f;
                float twist = t * 1.6f + k + Noise(time, k) * 0.8f;
                for (int i = 0; i < Sides; i++)
                {
                    float angle = twist + i * 2f * Mathf.PI / Sides;
                    ring[j, i] = c + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                }
            }

            for (int j = 0; j < Rings; j++)
            {
                float t = (j + 0.5f) / Rings;
                Color colour = Band(core ? t : t * 0.9f + 0.07f);
                for (int i = 0; i < Sides; i++)
                {
                    int n = (i + 1) % Sides;
                    Color shade = colour * (1f + 0.07f * (i % 3 - 1));
                    Tri(ring[j, i], ring[j, n], ring[j + 1, n], shade);
                    Tri(ring[j, i], ring[j + 1, n], ring[j + 1, i], shade * 0.95f);
                }
            }
        }
    }

    void Tri(Vector3 a, Vector3 b, Vector3 c, Color colour)
    {
        int n = verts.Count;
        verts.Add(a); verts.Add(b); verts.Add(c);
        colors.Add(colour); colors.Add(colour); colors.Add(colour);
        tris.Add(n); tris.Add(n + 1); tris.Add(n + 2);
    }

    // a little faceted shard, for puffs and sparks
    void Shard(Vector3 c, float width, float height, float spin, Color colour)
    {
        Vector3 P(int i) => c + new Vector3(Mathf.Cos(spin + i * 2.094f) * width, 0f, Mathf.Sin(spin + i * 2.094f) * width);
        for (int i = 0; i < 3; i++)
        {
            Tri(P(i), P((i + 1) % 3), c + Vector3.up * height, colour * (1f + 0.06f * (i - 1)));
            Tri(P((i + 1) % 3), P(i), c - Vector3.up * height * 0.7f, colour * 0.9f);
        }
    }

    void Particles(float dt, Vector3 origin)
    {
        for (int i = puffs.Count - 1; i >= 0; i--)
        {
            Puff p = puffs[i];
            p.age += dt;
            if (p.age >= p.life) { puffs.RemoveAt(i); continue; }
            p.pos += new Vector3(Noise(time * 2f, p.seed) * .12f, 1.1f + p.age * 2f,
                                 Noise(time * 2f, p.seed + 3f) * .12f) * (unit * dt);
            puffs[i] = p;
            float u = p.age / p.life;
            float size = p.size * Mathf.Pow(1f - u, 0.8f) * Mathf.Min(1f, 0.4f + u * 4f);
            Shard(p.pos - origin, size, size * 2.1f, p.seed + p.age * 5f, u < .3f ? Orange : u < .65f ? RedOrange : Red);
        }

        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            Spark p = sparks[i];
            p.age += dt;
            if (p.age >= p.life) { sparks.RemoveAt(i); continue; }
            p.vel += new Vector3(Noise(p.age * 3.5f, p.seed) * 1.4f, 0.15f, Noise(p.age * 3.5f, p.seed + 5f) * 1.4f)
                     * (unit * dt);
            p.vel.x *= 1f - 1.2f * dt;
            p.vel.z *= 1f - 1.2f * dt;
            p.pos += p.vel * dt;
            sparks[i] = p;
            float u = p.age / p.life;
            float blink = Noise(p.age * 14f, p.seed) > -0.45f ? 1f : 0.35f;
            float size = 0.016f * unit * (1f - u * u);
            Shard(p.pos - origin, size, size * 1.3f, p.seed, (u < .35f ? Yellow : u < .65f ? Orange : RedOrange) * (1.3f * blink));
        }
    }

    // light, coals and halo move with the flames
    void React(Emitter e)
    {
        float pulse = 1f + 0.13f * e.stretch + 0.05f * Noise(time * 9f, 3f);
        if (fireLight != null) fireLight.Pulse = pulse;

        foreach (var (r, index, emission) in coals)
        {
            if (r == null) continue;
            float breathe = 1f + 0.55f * Noise(time * 1.4f, index + e.seed) + 0.2f * Noise(time * 6f, index);
            block.SetColor("_EmissionColor", emission * (fuel != null && fuel.fuelLevel <= 0f ? 0.25f : breathe));
            r.SetPropertyBlock(block, index);
        }

        Camera cam = Camera.main;
        bool show = cam != null && e.height > 0.05f * unit;
        glow.gameObject.SetActive(show);
        if (!show) return;

        // pulled towards the camera so the ground doesn't slice the halo, and shrunk to match
        float radius = e.height * 1.5f;
        Vector3 centre = root.TransformPoint(e.local) + Vector3.up * (e.height * 0.45f);
        Vector3 toCamera = cam.transform.position - centre;
        float distance = toCamera.magnitude;
        float pull = Mathf.Min(radius, distance * 0.5f);
        glow.SetPositionAndRotation(centre + toCamera / distance * pull, cam.transform.rotation);
        Vector3 s = transform.lossyScale;
        float scale = radius * (distance - pull) / distance;
        glow.localScale = new Vector3(scale / Mathf.Max(s.x, 1e-4f), scale / Mathf.Max(s.y, 1e-4f), 1f);
        glowMaterial.SetFloat("_Strength", 0.16f * pulse);
    }
}
