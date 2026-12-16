using UnityEngine;
using UnityEngine.Serialization;

// A fire's 3D point light, driven by its Fuel: intensity and range follow the fuel
// level (never below minLevel while lit, dark only when out), flicker on Perlin noise,
// and pop briefly whenever fuel is added. The light sits at the model's light anchor
// (ModelRig.lightAnchor, bone "light_anchor"); with no Light assigned or found under
// this object, one is created there (point, soft shadows, warm orange).
//
// maxOuterRadius is the light's range, maxLightIntensity its intensity (times
// intensityMultiplier).
public class FireLight : MonoBehaviour
{
    [Tooltip("Light to drive (3D point light). Empty: one under this object, else one is created at the light anchor.")]
    [FormerlySerializedAs("light2D")] [SerializeField] Light fireLight;
    Fuel fuel;

    public float maxLightIntensity = 1f;   // brightness at full fuel
    public float maxOuterRadius = 5f;       // range at full fuel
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

        float intensity = (level * maxLightIntensity * flicker + boost * boostIntensity) * intensityMultiplier;
        float range = level * maxOuterRadius * flicker + boost * boostRange;
        Apply(fireLight, intensity, range);
        if (secondaryLight != null) Apply(secondaryLight, intensity, range);

        if (positionJitter > 0f && level > 0f)
        {
            float n2 = Mathf.PerlinNoise(0f, Time.time * flickerSpeed) - 0.5f;
            fireLight.transform.localPosition = restLocalPos + new Vector3(noise - 0.5f, 0f, n2) * (2f * positionJitter);
        }
    }

    static void Apply(Light l, float intensity, float range)
    {
        l.intensity = Mathf.Max(0f, intensity);
        l.range = Mathf.Max(0.01f, range);
        bool on = intensity > 0.001f;
        if (l.enabled != on) l.enabled = on;
    }
}
