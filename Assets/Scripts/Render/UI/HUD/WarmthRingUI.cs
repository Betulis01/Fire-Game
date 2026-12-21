using UnityEngine;
using UnityEngine.UI;

// Bottom-left warmth ring: a radial fill of PlayerTemperature.Normalized, a thermometer
// in its middle (the mercury follows the same value) and 1-3 trend arrows above it: up
// and red while warming, down and blue while cooling, more arrows the faster it is
// happening. Polled each frame.
public class WarmthRingUI : MonoBehaviour
{
    [SerializeField] HudRoot root;
    [SerializeField] Image ringFill;        // Filled, Radial360, starts at the top

    [Header("Thermometer (centre of the ring)")]
    [SerializeField] Image thermoFill;      // Filled, Vertical, from the bottom: the mercury
    [Tooltip("Mercury fill at zero warmth (just the bulb) and at full warmth.")]
    [SerializeField] float thermoEmpty = 0.37f;
    [SerializeField] float thermoFull = 0.89f;
    [Tooltip("Mercury colour when warm; it turns the cold colour below about 15% warmth.")]
    [SerializeField] Color mercuryWarm = new(0.91f, 0.64f, 0.29f);

    [Header("Trend arrows (above the ring, nearest the ring first)")]
    [SerializeField] Image[] arrows;
    [SerializeField] Sprite arrowUp;
    [SerializeField] Sprite arrowDown;
    [SerializeField] Color warmingColor = new(0.92f, 0.27f, 0.22f);
    [SerializeField] Color coolingColor = new(0.36f, 0.66f, 1f);
    [Tooltip("Warmth per second at which 1, 2 and 3 arrows show. Below the first, none.")]
    [SerializeField] float[] arrowSteps = { 0.05f, 0.5f, 1.5f };
    [Tooltip("How fast the shown rate follows the real one (per second), so the arrows don't flicker.")]
    [SerializeField] float smoothing = 4f;

    float rate;

    void LateUpdate()
    {
        PlayerTemperature temp = root != null ? root.Temperature : null;
        if (temp == null) return;

        float n = temp.Normalized;
        if (ringFill != null) ringFill.fillAmount = n;

        if (thermoFill != null)
        {
            thermoFill.fillAmount = Mathf.Lerp(thermoEmpty, thermoFull, n);
            thermoFill.color = Color.Lerp(coolingColor, mercuryWarm, Mathf.Clamp01((n - 0.15f) / 0.1f));
        }

        // Full warmth with a heat source nearby has nothing left to gain: no arrows.
        float target = temp.WarmthRate;
        if (target > 0f && n >= 0.999f) target = 0f;
        rate += (target - rate) * (1f - Mathf.Exp(-smoothing * Time.deltaTime));

        int count = 0;
        for (int i = 0; i < arrowSteps.Length; i++)
            if (Mathf.Abs(rate) >= arrowSteps[i]) count = i + 1;

        bool warming = rate > 0f;
        for (int i = 0; arrows != null && i < arrows.Length; i++)
        {
            Image a = arrows[i];
            if (a == null) continue;
            a.enabled = i < count;
            if (!a.enabled) continue;
            a.sprite = warming ? arrowUp : arrowDown;
            a.color = warming ? warmingColor : coolingColor;
        }
    }
}
