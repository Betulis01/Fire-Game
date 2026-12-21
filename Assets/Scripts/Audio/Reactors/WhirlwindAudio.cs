using UnityEngine;

// Whirlwind (the sword's), heard: a shout and wind-up as the turn starts and the circular
// whoosh as it strikes. Hits are the victims' own (SurfaceAudio). On the Whirlwind
// prefab, which sits under the player once spawned, so it plays from the player.
[RequireComponent(typeof(WhirlwindSkill))]
public class WhirlwindAudio : MonoBehaviour
{
    public SoundEvent start;
    public SoundEvent spin;

    WhirlwindSkill skill;

    void Awake() => skill = GetComponent<WhirlwindSkill>();

    void OnEnable()
    {
        skill.Started += OnStarted;
        skill.Struck += OnStruck;
    }

    void OnDisable()
    {
        skill.Started -= OnStarted;
        skill.Struck -= OnStruck;
    }

    void OnStarted() => Sfx.Play(start, transform);

    void OnStruck(StrikeResult result) => Sfx.Play(spin, transform);
}
