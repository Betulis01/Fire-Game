using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Bottom-left warmth ring: a radial fill of PlayerTemperature.Normalized with a state
// word beside it (Warm / Chilled / Cold / Freezing) and the outside temperature under it.
// Replaces the old warmth bar. Polled each frame; text only rebuilt on change.
public class WarmthRingUI : MonoBehaviour
{
    [SerializeField] HudRoot root;
    [SerializeField] Image ringFill;        // Filled, Radial360, starts at the top
    [SerializeField] TMP_Text stateText;
    [SerializeField] TMP_Text temperatureText;

    [Tooltip("Normalised warmth above which the state reads Warm.")]
    [SerializeField, Range(0f, 1f)] float warmAbove = 0.66f;
    [Tooltip("Above this (and below Warm) it reads Chilled; below it, Cold.")]
    [SerializeField, Range(0f, 1f)] float chilledAbove = 0.33f;

    string shownState;
    int shownTemperature = int.MinValue;

    void LateUpdate()
    {
        PlayerTemperature temp = root != null ? root.Temperature : null;
        if (temp == null) return;

        float n = temp.Normalized;
        ringFill.fillAmount = n;

        string state = temp.IsFreezing ? "Freezing" : n > warmAbove ? "Warm" : n > chilledAbove ? "Chilled" : "Cold";
        if (state != shownState)
        {
            shownState = state;
            stateText.text = state;
        }

        if (temperatureText != null && Environment.Instance != null)
        {
            int t = Mathf.RoundToInt(Environment.Instance.AmbientTemperature);
            if (t != shownTemperature)
            {
                shownTemperature = t;
                temperatureText.text = t + " \u00B0C outside";
            }
        }
    }
}
