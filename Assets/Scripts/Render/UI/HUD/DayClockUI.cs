using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Top-right game clock: the time of day (DayNightCycle.Hour) as HH:MM, a thin bar of how
// far the day has run toward nightfall, and a line under it -- the game time left until
// night, or "Night" while it lasts. Each part is optional: the HUD currently wires only the
// clock text.
public class DayClockUI : MonoBehaviour
{
    [SerializeField] TMP_Text timeText;
    [SerializeField] TMP_Text nightfallText;
    [SerializeField] Image dayFill;     // Filled, horizontal: hour / nightHour

    int shownMinute = -1;

    void LateUpdate()
    {
        DayNightCycle cycle = DayNightCycle.Instance;
        if (cycle == null) return;

        float hour = cycle.Hour;
        int minuteOfDay = Mathf.FloorToInt(hour * 60f);
        if (minuteOfDay == shownMinute) return;
        shownMinute = minuteOfDay;

        if (timeText != null) timeText.text = $"{minuteOfDay / 60 % 24:00}:{minuteOfDay % 60:00}";
        if (dayFill != null) dayFill.fillAmount = Mathf.Clamp01(hour / Mathf.Max(0.01f, cycle.nightHour));
        if (nightfallText == null) return;

        if (cycle.IsNight)
        {
            nightfallText.text = "Night";
            return;
        }
        float left = cycle.nightHour - hour;
        if (left < 0f) left += 24f;
        int minutes = Mathf.CeilToInt(left * 60f);
        nightfallText.text = minutes >= 60
            ? $"Nightfall in {minutes / 60} h {minutes % 60} min"
            : $"Nightfall in {minutes} min";
    }
}
