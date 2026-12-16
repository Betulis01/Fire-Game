using UnityEngine;

// Held defensive item -- deliberately no Tool/MeleeWeapon (ToolKind has no Shield entry:
// defensive, not a damage kind). It hangs on the hand's grip bone like any held item;
// while blocking, ShieldBlock lifts that grip by raiseOffset.
public class Shield : MonoBehaviour
{
    [Tooltip("Fraction of incoming damage blocked while actively blocking with this shield (see ShieldBlock).")]
    [Range(0f, 1f)] public float blockReduction = 0.5f;

    [Tooltip("While blocking, the shield's grip is lifted by this much in the body's frame (x = forward, y = up), in world units.")]
    public Vector2 raiseOffset = new(0.05f, 0.15f);
}
