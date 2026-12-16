using UnityEngine;

// What a given material shows when struck: the contact VFX. Shared as an asset so
// every entity made of the same material (all trees, all flesh, ...) points at one
// file and retuning it is a single edit. Selected by the victim, not the weapon, so a
// hit always looks like what was actually struck. (The sound of a hit is the audio
// layer's: SurfaceAudio, see SoundSystemPlan.md.)
[CreateAssetMenu(menuName = "Fire Game/Hit Effect", fileName = "Hit Effect")]
public class HitEffect : ScriptableObject
{
    [Tooltip("Contact VFX spawned at the hit point when this material is struck.")]
    public GameObject effectPrefab;

    [Tooltip("Turn the VFX to fly along the hit (attacker -> victim), e.g. a blood spray: " +
             "3D yaw so the prefab's +Z points along the hit. Off = spawned unrotated.")]
    public bool alignToHit;


    [Tooltip("Spawn the VFX at the centre of the struck entity's model instead of where " +
             "the blow landed (the near edge of its hurtbox, at mid-body height).")]
    public bool atSpriteCentre;

    [Tooltip("3D: parent the VFX to the struck entity so it rides along with knockback " +
             "(depth sorting is automatic in 3D). Off = it stays where it spawned.")]
    public bool sortWithBody;
}
