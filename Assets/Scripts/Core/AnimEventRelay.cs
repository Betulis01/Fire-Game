using UnityEngine;

/// <summary>
/// Sits next to the model's Animator and forwards animation events (OnAttackSwing, OnAttackHit,
/// OnAttackChargeReady, OnFootstep, OnWhirlwindHit, ...) to the entity root's components.
/// Any other event name used in a model clip gets its forwarder generated automatically into
/// AnimEventRelay.Generated.cs (Editor: AnimEventRelayGenerator) -- just write the receiving
/// method on a script on the entity root.
/// </summary>
public partial class AnimEventRelay : MonoBehaviour
{
    Transform _root;
    void Awake()
    {
        var rig = GetComponentInParent<ModelRig>();
        _root = rig != null ? rig.transform : transform.parent;
    }
    internal void Forward(string msg) { if (_root != null) _root.SendMessage(msg, SendMessageOptions.DontRequireReceiver); }
    void Forward(string msg, AnimationEvent e) { if (_root != null) _root.SendMessage(msg, e, SendMessageOptions.DontRequireReceiver); }

    public void OnAttackChargeReady() => Forward(nameof(OnAttackChargeReady));
    public void OnAttackSwing() => Forward(nameof(OnAttackSwing));
    public void OnAttackHit() => Forward(nameof(OnAttackHit));
    public void OnFootstep() => Forward(nameof(OnFootstep));
    public void OnWhirlwindHit() => Forward(nameof(OnWhirlwindHit));
}

/// <summary>Marks forwarders written by AnimEventRelayGenerator (so they're regenerated, not kept).</summary>
[System.AttributeUsage(System.AttributeTargets.Method)]
public sealed class GeneratedForwarderAttribute : System.Attribute { }
