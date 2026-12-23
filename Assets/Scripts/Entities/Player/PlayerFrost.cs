using System;
using UnityEngine;

// How frosted over the player is (0..1), driven by warmth. The screen effect
// (FrostOverlayUI) and the sounds (PlayerAudio) both read this, so they stay in step.
[RequireComponent(typeof(PlayerTemperature))]
public class PlayerFrost : MonoBehaviour
{
    [Tooltip("Frost starts below this share of max warmth...")]
    [Range(0f, 1f)] public float startWarmth = 0.25f;
    [Tooltip("...and the episode ends once warmth is back above this.")]
    [Range(0f, 1f)] public float endWarmth = 0.29f;
    [Tooltip("The second cold sound plays on dropping below this.")]
    [Range(0f, 1f)] public float secondWarmth = 0.12f;
    [Tooltip("Frost per second while freezing and while thawing.")]
    [Min(0.01f)] public float freezeSpeed = 0.35f;
    [Min(0.01f)] public float thawSpeed = 0.7f;

    public float Amount { get; private set; }

    public event Action Advanced;     // the frost crept a step further (ice crackle)
    public event Action ColdFirst;    // warmth dropped below startWarmth
    public event Action ColdSecond;   // warmth dropped below secondWarmth
    public event Action Recovered;    // warmth is back above endWarmth

    const int Steps = 10;

    PlayerTemperature temperature;
    bool frosting, secondArmed = true;
    int mark;   // the furthest step that has crackled

    void Awake() => temperature = GetComponent<PlayerTemperature>();

    void Update()
    {
        float warmth = temperature.Normalized;

        if (!frosting && warmth < startWarmth) { frosting = true; ColdFirst?.Invoke(); }
        else if (frosting && warmth > endWarmth) { frosting = false; Recovered?.Invoke(); }

        if (secondArmed && warmth < secondWarmth) { secondArmed = false; ColdSecond?.Invoke(); }
        else if (warmth > secondWarmth + (endWarmth - startWarmth)) secondArmed = true;

        float target = frosting ? Mathf.Clamp01((startWarmth - warmth) / startWarmth) : 0f;
        Amount = Mathf.MoveTowards(Amount, target, (target > Amount ? freezeSpeed : thawSpeed) * Time.deltaTime);

        // a step has to thaw by a full step before it can crackle again
        int step = Mathf.CeilToInt(Amount * Steps - 0.0001f);
        if (step > mark) { mark = step; Advanced?.Invoke(); }
        else if (step == 0) mark = 0;
        else if (step < mark - 1) mark = step + 1;
    }
}
