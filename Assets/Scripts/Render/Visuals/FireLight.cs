using UnityEngine;
using UnityEngine.Serialization;

// A fire's 3D point light, driven by its Fuel: the radius of its pool of light follows
// the fuel level (never below minLevel while lit, dark only when out), flickers on
// Perlin noise, and pops briefly whenever fuel is added. The light sits at the model's
// light anchor (ModelRig.lightAnchor, bone "light_anchor"); with no Light assigned or
// found under this object, one is created there (point, soft shadows, warm orange).
//
// Like the old 2D lights, the fire reads as a circle of light of a given radius:
// maxOuterRadius is that radius in metres at full fuel. A real point light fades with
// the square of distance, so the intensity is scaled with the radius (radius
// compensation): the ground at half the radius always gets the same brightness
// (maxLightIntensity x intensityMultiplier x halfRadiusBrightness), however big the
// fire. The light is also lifted above its anchor by a share of the radius, which
// flattens the pool so its centre doesn't burn out.
public class FireLight : MonoBehaviour
{
    [Tooltip("Light to drive (3D point light). Empty: one under this object, else one is created at the light anchor.")]
    [FormerlySerializedAs("light2D")] [SerializeField] Light fireLight;
    Fuel fuel;

    public float maxLightIntensity = 1f;   // brightness at full fuel
    public float maxOuterRadius = 5f;       // radius (metres) of the pool of light at full fuel
    public float flickerAmount = 0.09f;
    public float flickerSpeed = 8f;
    [Range(0f, 1f)]
    public float minLevel = 0.1f;           // visual floor while lit; only an out fire goes fully dark

    [Header("Boost on fuel added")]
    public float boostDuration = 1f;
    public float boostIntensity = 0.8f;
    public float boostRange = 2f;
    public AnimationCurve boostCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

    [Header("Secondary light (optional)")]
    [Tooltip("A second light driven alongside the primary one (same intensity and range).")]
    public Light secondaryLight;

    [Header("3D")]
    [Tooltip("Multiplier on intensity for the 3D (URP) point light.")]
    public float intensityMultiplier = 3f;
    [Tooltip("Colour of a light created at runtime.")]
    public Color lightColor = new(1f, 0.58f, 0.25f);
    [Tooltip("Shadows of a light created at runtime.")]
    public LightShadows shadows = LightShadows.Soft;
    [Tooltip("Small position jitter (world units) of the light, on the same noise as the flicker.")]
    public float positionJitter = 0.02f;

    [Header("Radius")]
    [Tooltip("Brightness of the ground at half the radius, per unit of intensity (maxLightIntensity x intensityMultiplier). Raise it for brighter pools.")]
    public float halfRadiusBrightness = 0.3f;
    [Tooltip("How high above its anchor the light sits, as a share of the current radius (straight up in the world). 0 = on the anchor (hot centre); ~0.2 = an even pool.")]
    [Range(0f, 0.5f)] public float liftByRadius = 0.2f;

    // FlameBody sets this so the light swells and dips with the flames.
    public float Pulse { get; set; } = 1f;

    float boostTimer;
    Vector3 restLocalPos;

    void Awake()
    {
        fuel = GetComponent<Fuel>();
        if (fuel == null) fuel = GetComponentInParent<Fuel>();
        if (fireLight == null) fireLight = GetComponentInChildren<Light>(true);
        if (fireLight == null) fireLight = CreateLight();
        if (fireLight != null) restLocalPos = fireLight.transform.localPosition;
    }

    Light CreateLight()
    {
        ModelRig rig = RenderUtil.OwnRig(this);
        Transform anchor = rig != null ? rig.lightAnchor : null;
        if (anchor == null)
        {
            Transform m = RenderUtil.OwnModel(this);
            if (m != null) anchor = ModelRig.FindDeep(m, "light_anchor");
        }

        var go = new GameObject("Fire Light");
        go.transform.SetParent(anchor != null ? anchor : transform, false);
        if (anchor == null) go.transform.localPosition = new Vector3(0f, 0.4f, 0f);
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = lightColor;
        l.shadows = shadows;
        l.range = maxOuterRadius;
        l.intensity = 0f;
        return l;
    }

    void OnEnable()  { if (fuel != null) fuel.FuelAdded += OnFuelAdded; }
    void OnDisable() { if (fuel != null) fuel.FuelAdded -= OnFuelAdded; }

    void OnFuelAdded(float amount, ItemDefinition item) => boostTimer = boostDuration;

    void Update()
    {
        if (fireLight == null || fuel == null) return;

        float noise = Mathf.PerlinNoise(Time.time * flickerSpeed, 0f);
        float flicker = 1f + (noise - 0.5f) * 2f * flickerAmount;

        float boost = 0f;
        if (boostTimer > 0f)
        {
            boostTimer -= Time.deltaTime;
            float t = 1f - Mathf.Clamp01(boostTimer / Mathf.Max(boostDuration, 1e-4f));
            boost = boostCurve.Evaluate(t);
        }

        // remap fuel so a lit fire never dips below the floor; 0 only when it's out
        float level = fuel.fuelLevel > 0f ? Mathf.Lerp(minLevel, 1f, fuel.fuelLevel) : 0f;

        float range = level * maxOuterRadius * flicker + boost * boostRange;
        float lift = range * liftByRadius;
        float brightness = (level * maxLightIntensity * flicker + boost * boostIntensity) * intensityMultiplier;
        float intensity = brightness * halfRadiusBrightness * RadiusGain(range, lift) * Pulse;
        Apply(fireLight, intensity, range);
        if (secondaryLight != null) Apply(secondaryLight, intensity, range);

        // rest point (+ jitter on the same noise as the flicker), lifted straight up in the world
        Vector3 local = restLocalPos;
        if (positionJitter > 0f && level > 0f)
        {
            float n2 = Mathf.PerlinNoise(0f, Time.time * flickerSpeed) - 0.5f;
            local += new Vector3(noise - 0.5f, 0f, n2) * (2f * positionJitter);
        }
        Transform lightT = fireLight.transform;
        Vector3 rest = lightT.parent != null ? lightT.parent.TransformPoint(local) : local;
        lightT.position = rest + Vector3.up * lift;
    }

    // Intensity that gives brightness 1 on the ground at half the radius, for a URP point
    // light of this range sitting `lift` above the ground: URP fades a point light by
    // 1/d^2 times a smooth window (1 - (d^2/range^2)^2)^2 that reaches 0 at the range.
    static float RadiusGain(float range, float lift)
    {
        if (range <= 0.01f) return 0f;
        float h = range * 0.5f;
        float d2 = h * h + lift * lift;
        float x = d2 / (range * range);
        float window = (1f - x * x) * (1f - x * x);
        return d2 / Mathf.Max(window, 0.05f);
    }

    static void Apply(Light l, float intensity, float range)
    {
        l.intensity = Mathf.Max(0f, intensity);
        l.range = Mathf.Max(0.01f, range);
        bool on = intensity > 0.001f;
        if (l.enabled != on) l.enabled = on;
    }
}
