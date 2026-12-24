using UnityEngine;

// A carried item in flight after a held-Q throw (PlayerInteractor). It flies
// from the throw point to the target while a sine arc lifts it, staying
// "held" (pickup collider off) the whole way so nothing grabs it mid-air. On landing
// a receiver whose zone holds the spot and accepts it takes it -- a log thrown into
// the fire becomes fuel, stone onto a build site counts as delivered -- otherwise it
// lies where it fell, marked Dropped like any other drop. Added at runtime and
// removed again on landing.
//
// A fumble (PlayerInteractor.Fumble: an item picked up with no room for it) flies
// the same way from the player's middle, and never lands in a receiver.
//
// 3D: `from` (the hand) and `to` (the ground where it lands) are world positions, so it
// flies up onto a ledge or down a slope; it lands resting on the ground (WorldItem.RestOnGround).
[RequireComponent(typeof(WorldItem))]
public class ThrownItem : MonoBehaviour
{
    Vector3 from;
    Vector3 to;
    float duration;
    float arcHeight;
    float elapsed;
    bool deposit;
    Quaternion startRot;
    Quaternion endRot;
    float endYaw;

    public static void Launch(GameObject item, Vector3 from, Vector3 to, float duration, float arcHeight,
                              bool deposit = true)
    {
        ThrownItem t = item.AddComponent<ThrownItem>();
        t.from = from;
        t.to = to;
        t.duration = Mathf.Max(0.01f, duration);
        t.arcHeight = arcHeight;
        t.deposit = deposit;
        t.startRot = item.transform.rotation;
        t.endYaw = item.transform.eulerAngles.y;
        t.endRot = WorldItem.RestRotation(item, t.endYaw);
        if (Ground.TrySample(to, out RaycastHit hit)) t.endRot = Ground.Tilt(hit.normal) * t.endRot;
        item.transform.position = from;
        if (deposit) ItemEvents.RaiseThrown(item);   // a fumble isn't a throw
    }

    void Update()
    {
        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);
        transform.SetPositionAndRotation(
            Vector3.Lerp(from, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * arcHeight),
            Quaternion.Slerp(startRot, endRot, t));
        if (t >= 1f) Land();
    }

    void Land()
    {
        WorldItem.RestOnGround(gameObject, to, endYaw);
        WorldItem wi = GetComponent<WorldItem>();

        ItemReceiver receiver = deposit ? ItemReceiver.FindInZone(to, wi) : null;
        if (receiver != null && receiver.Deposit(wi))
        {
            Destroy(gameObject);   // the receiver took its effect; the item is used up
            return;
        }

        wi.SetHeld(false);
        ItemEvents.RaiseLanded(gameObject);
        Destroy(this);
    }
}
