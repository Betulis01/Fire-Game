using UnityEngine;

public readonly struct DamageInfo
{
    public readonly float amount;
    public readonly DamageType type;
    public readonly Vector3? point;   // contact point in the world; null when not applicable (e.g. environmental)
    public readonly GameObject attacker;   // who dealt it; null for environmental damage (burn ticks, cold)
    public readonly ToolKind kind;         // the striking tool's kind; None when there was no tool
    public readonly bool isCrit;           // a critical hit (shown as its own, bigger popup)

    public DamageInfo(float amount, DamageType type, Vector3? point = null,
                      GameObject attacker = null, ToolKind kind = ToolKind.None, bool isCrit = false)
    {
        this.amount = amount;
        this.type = type;
        this.point = point;
        this.attacker = attacker;
        this.kind = kind;
        this.isCrit = isCrit;
    }
}
