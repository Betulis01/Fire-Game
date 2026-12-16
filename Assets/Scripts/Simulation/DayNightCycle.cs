using System;
using UnityEngine;

// the phases of the day, in the same chronological order as the schedule below
public enum DayPhase { Dawn, Morning, Noon, Afternoon, Dusk, Night }

// The game clock. Owns the time of day on a repeating 24-hour cycle, the phase
// schedule (the hour each phase begins), and whether it's currently night.
// Environment maps these phases onto ambient temperature and the global light
// (3D: a directional sun/moon Light + flat ambient; this clock swings its direction);
// later systems (monster spawns, music) can hook NightChanged instead of polling.
// Uses Time.deltaTime, so it freezes on pause along with the rest of the world.
public class DayNightCycle : MonoBehaviour
{
    public static DayNightCycle Instance;

    public float dayLengthSeconds = 300f;          // real seconds for one full 24h cycle
    [Range(0f, 24f)] public float startHour = 16f;  // time of day at play start

    // The hour each phase begins, in chronological order. This is the single source
    // of phase timing: Environment's per-phase temperature/light values are sampled
    // against this schedule, so the times live here only.
    [Header("Phase schedule (hour each phase begins)")]
    [Range(0f, 24f)] public float dawnHour = 5f;
    [Range(0f, 24f)] public float morningHour = 8f;
    [Range(0f, 24f)] public float noonHour = 12f;
    [Range(0f, 24f)] public float afternoonHour = 16f;
    [Range(0f, 24f)] public float duskHour = 19f;
    [Range(0f, 24f)] public float nightHour = 22f;

    // 3D: the directional sun/moon light (Environment's global light unless set here)
    // swings east -> west over the day; between dusk and dawn it is the moon, on its
    // own arc, so light always comes from above.
    [Header("3D sun / moon")]
    [Tooltip("Directional light to swing. Empty = Environment's global light.")]
    public Light sunLight;
    [Tooltip("Highest elevation of the sun (degrees) at midday.")]
    [Range(5f, 90f)] public float maxSunElevation = 60f;
    [Tooltip("Lowest elevation (degrees) at sunrise / sunset, so shadows never get endless.")]
    [Range(1f, 45f)] public float minSunElevation = 15f;
    [Tooltip("Elevation of the moon (degrees).")]
    [Range(5f, 90f)] public float moonElevation = 45f;
    [Tooltip("Compass yaw offset of the arc (degrees); 0 = the sun crosses from +X to -X behind the camera's view.")]
    public float arcYaw = 0f;

    // current time of day, 0..24
    public float Hour { get; private set; }

    // position in the cycle, 0..1. Handy for a clock readout later.
    public float NormalizedTime { get; private set; }

    // true from dusk through the following dawn (the dark, dangerous hours)
    public bool IsNight { get; private set; }

    // which phase the current hour falls in
    public DayPhase CurrentPhase
    {
        get
        {
            RefreshSchedule();
            int n = phaseHours.Length;
            for (int i = 0; i < n; i++)
            {
                float span = Mathf.Repeat(phaseHours[(i + 1) % n] - phaseHours[i], 24f);
                if (span <= 0f) continue;
                if (Mathf.Repeat(Hour - phaseHours[i], 24f) < span) return (DayPhase)i;
            }
            return DayPhase.Dawn;
        }
    }

    // raised when the cycle crosses into night (true) or back into day (false)
    public event Action<bool> NightChanged;

    // raised when the clock crosses from one phase into the next (rising edge).
    // Game-rule systems (e.g. a survive-to-noon win) can hook this instead of polling.
    public event Action<DayPhase> PhaseChanged;

    // the phase reported on the previous Update, used to detect crossings
    DayPhase lastPhase;
    bool phaseInitialized;

    // reusable buffer of the phase hours, in the same order Environment supplies
    // its values: dawn, morning, noon, afternoon, dusk, night. Avoids per-frame allocs.
    readonly float[] phaseHours = new float[6];

    float elapsed;

    void Awake() => Instance = this;

    void Update()
    {
        if (DebugDayNightFreeze.Enabled) return;   // debug: clock held in place

        elapsed += Time.deltaTime;

        // fraction of the cycle, offset so the clock starts at startHour
        NormalizedTime = Mathf.Repeat(startHour / 24f + elapsed / dayLengthSeconds, 1f);
        Hour = NormalizedTime * 24f;

        UpdatePhase();
        UpdatePhaseChange();
        UpdateSun();
    }

    // Rotation of the directional sun/moon light at the current hour.
    public Quaternion SunRotation
    {
        get
        {
            // 0 at dawn .. 1 at dusk while it's day; the moon's own 0..1 at night
            float dayLen = Mathf.Repeat(duskHour - dawnHour, 24f);
            float t;
            float elevation;
            if (!IsNight && dayLen > 0f)
            {
                t = Mathf.Clamp01(Mathf.Repeat(Hour - dawnHour, 24f) / dayLen);
                elevation = Mathf.Lerp(minSunElevation, maxSunElevation, Mathf.Sin(t * Mathf.PI));
            }
            else
            {
                float nightLen = Mathf.Max(0.01f, 24f - dayLen);
                t = Mathf.Clamp01(Mathf.Repeat(Hour - duskHour, 24f) / nightLen);
                elevation = moonElevation;
            }
            // yaw: from the east (+X side) through the south (toward the camera) to the west
            float yaw = arcYaw + Mathf.Lerp(-80f, 80f, t);
            return Quaternion.Euler(elevation, yaw, 0f);
        }
    }

    void UpdateSun()
    {
        Light sun = sunLight;
        if (sun == null && Environment.Instance != null) sun = Environment.Instance.GlobalLight;
        if (sun == null) return;
        sun.transform.rotation = SunRotation;
    }

    void UpdatePhaseChange()
    {
        DayPhase phase = CurrentPhase;

        // seed lastPhase on the first tick so we don't fire for the starting phase
        if (!phaseInitialized)
        {
            lastPhase = phase;
            phaseInitialized = true;
            return;
        }

        if (phase == lastPhase) return;

        lastPhase = phase;
        PhaseChanged?.Invoke(phase);
    }

    void UpdatePhase()
    {
        // night spans dusk -> following dawn, wrapping midnight when dusk > dawn
        bool night = duskHour > dawnHour
            ? (Hour >= duskHour || Hour < dawnHour)
            : (Hour >= duskHour && Hour < dawnHour);

        if (night == IsNight) return;

        IsNight = night;
        NightChanged?.Invoke(night);
    }

    // Sample per-phase values at the current hour. `values` is parallel to the phase
    // schedule, in the same chronological order (dawn, morning, noon, afternoon,
    // dusk, night). Interpolates linearly between adjacent phases and treats the day
    // as periodic, so the night->dawn segment wraps correctly across midnight. This
    // is how Environment turns phases into temperature/light without re-stating the times.
    // `curves` (optional, parallel too) reshapes each segment's blend: curve i maps
    // the time through phase i -> i+1 (x, 0..1) to how far the value has moved (y, 0..1),
    // so a phase can hold and then turn quickly instead of drifting the whole way.
    // A missing or empty curve is linear.
    public float SampleByPhase(float[] values, AnimationCurve[] curves = null)
    {
        if (!Segment(out int i, out float t)) return values[0];
        return Mathf.Lerp(values[i], values[(i + 1) % values.Length], Shape(curves, i, t));
    }

    // The same, for per-phase colours (Environment's global light tint).
    public Color SampleByPhase(Color[] values, AnimationCurve[] curves = null)
    {
        if (!Segment(out int i, out float t)) return values[0];
        return Color.Lerp(values[i], values[(i + 1) % values.Length], Shape(curves, i, t));
    }

    static float Shape(AnimationCurve[] curves, int i, float t) =>
        curves != null && i < curves.Length && curves[i] != null && curves[i].length > 0
            ? curves[i].Evaluate(t)
            : t;

    // The schedule segment the current hour falls in (phase i -> i+1) and how far
    // into it, 0..1. False only when every segment is degenerate.
    bool Segment(out int index, out float t)
    {
        RefreshSchedule();
        int n = phaseHours.Length;

        for (int i = 0; i < n; i++)
        {
            float h0 = phaseHours[i];
            float h1 = phaseHours[(i + 1) % n];

            float span = Mathf.Repeat(h1 - h0, 24f);  // length of this segment
            if (span <= 0f) continue;                  // skip zero/degenerate segments

            float into = Mathf.Repeat(Hour - h0, 24f); // how far we are into it
            if (into < span)
            {
                index = i;
                t = into / span;
                return true;
            }
        }

        index = 0;
        t = 0f;
        return false;
    }

    void RefreshSchedule()
    {
        phaseHours[0] = dawnHour;
        phaseHours[1] = morningHour;
        phaseHours[2] = noonHour;
        phaseHours[3] = afternoonHour;
        phaseHours[4] = duskHour;
        phaseHours[5] = nightHour;
    }
}
