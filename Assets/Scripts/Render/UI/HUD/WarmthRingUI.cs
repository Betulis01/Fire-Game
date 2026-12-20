using UnityEngine;
using UnityEngine.UI;

// Bottom-left warmth ring: a radial fill of PlayerTemperature.Normalized. Replaces the
// old warmth bar. Polled each frame.
public class WarmthRingUI : MonoBehaviour
{
    [SerializeField] HudRoot root;
    [SerializeField] Image ringFill;        // Filled, Radial360, starts at the top

    void LateUpdate()
    {
        PlayerTemperature temp = root != null ? root.Temperature : null;
        if (temp != null) ringFill.fillAmount = temp.Normalized;
    }
}
