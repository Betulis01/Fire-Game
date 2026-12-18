using UnityEngine;

// A carried item in flight after a held-Q throw (PlayerInteractor). It slides along
// the ground from the throw point to the target while a sine arc lifts it, staying
// "held" (pickup collider off) the whole way so nothing grabs it mid-air. On landing
// a receiver whose zone holds the spot and accepts it takes it -- a log thrown into
// the fire becomes fuel, stone onto a build site counts as delivered -- otherwise it
// lies where it fell, marked Dropped like any other drop. Added at runtime and
// removed again on landing.
//
// A fumble (PlayerInteractor.Fumble: an item picked up with no room for it) flies
// the same way, but starts startHeight above the ground -- the player's middle --
// easing down to it, and never lands in a receiver.
//
// 3D: `from` and `to` are world positions; only their ground point (x, z) counts --
// the flight runs over the ground plane with the arc as real height (Y), and the item
// lands resting on the ground (WorldItem.RestOnGround). A `from` above the ground (the item still at hand
// height) adds that height to the start, easing down like startHeight.
[RequireComponent(typeof(WorldItem))]
public class ThrownItem : MonoBehaviour
{
    Vector3 from;
    Vector3 to;
    float duration;
    float arcHeight;
    float elapsed;
    float startHeight;
    bool deposit;
    Quaternion startRot;
    Quaternion endRot;
    float endYaw;

    public static void Launch(GameObject item, Vector3 from, Vector3 to, float duration, float arcHeight,
                              float startHeight = 0f, bool deposit = true)
    {
        ThrownItem t = item.AddComponent<ThrownItem>();
        t.from = new Vector3(from.x, 0f, from.z);
        t.to = new Vector3(to.x, 0f, to.z);
        t.duration = Mathf.Max(0.01f, duration);
        t.arcHeight = arcHeight;
        t.startHeight = startHeight + Mathf.Max(0f, from.y);
        t.deposit = deposit;
        t.startRot = item.transform.rotation;
        t.endYaw = item.transform.eulerAngles.y;
        t.endRot = WorldItem.RestRotation(item, t.endYaw);
        item.transform.position = t.from + Vector3.up * t.startHeight;
        if (deposit) ItemEvents.RaiseThrown(item);   // a fumble isn't a throw
    }

    void Update()
    {
        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);
        Vector3 ground = Vector3.Lerp(from, to, t);
        transform.SetPositionAndRotation(
            ground + Vector3.up * (startHeight * (1f - t) + Mathf.Sin(t * Mathf.PI) * arcHeight),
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
