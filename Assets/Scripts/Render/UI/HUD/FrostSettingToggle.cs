using UnityEngine;
using UnityEngine.UI;

// The pause menu's "Reduced frost" toggle. Built by Tools/Audio/Set Up Menu Audio.
[RequireComponent(typeof(Toggle))]
public class FrostSettingToggle : MonoBehaviour
{
    Toggle toggle;

    void Awake()
    {
        toggle = GetComponent<Toggle>();
        toggle.onValueChanged.AddListener(on =>
        {
            FrostSettings.Reduced = on;
            UiSfx.Play(UiSound.Click);
        });
    }

    void OnEnable() => GetComponent<Toggle>().SetIsOnWithoutNotify(FrostSettings.Reduced);
}
