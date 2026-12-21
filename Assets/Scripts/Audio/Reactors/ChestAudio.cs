using UnityEngine;

// A chest's sounds: the lid creaking up as it opens and thudding down as it lands
// closed (Chest.LidOpened / LidClosed, the latter timed to the closing clip's contact).
// Sits on the chest; a placement ghost keeps it disabled until the chest is built.
[RequireComponent(typeof(Chest))]
public class ChestAudio : MonoBehaviour
{
    public SoundEvent open;
    public SoundEvent close;

    Chest chest;

    void Awake() => chest = GetComponent<Chest>();

    void OnEnable()
    {
        chest.LidOpened += OnOpened;
        chest.LidClosed += OnClosed;
    }

    void OnDisable()
    {
        chest.LidOpened -= OnOpened;
        chest.LidClosed -= OnClosed;
    }

    void OnOpened() => Sfx.Play(open, transform.position);
    void OnClosed() => Sfx.Play(close, transform.position);
}
