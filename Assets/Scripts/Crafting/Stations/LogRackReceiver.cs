using UnityEngine;

// Lets a LogRack take logs the player drops onto it: Q while standing in its zone with a
// log in hand, a log thrown into the zone, or a bag stack dragged onto it. The rack does
// the stacking; this only plugs it into the ItemReceiver routes PlayerInteractor drives.
[RequireComponent(typeof(LogRack))]
public class LogRackReceiver : ItemReceiver
{
    LogRack rack;
    LogRack Rack => rack != null ? rack : rack = GetComponent<LogRack>();

    public override bool Accepts(WorldItem item) => Rack.CanStack(item);

    public override bool Deposit(WorldItem item)
    {
        if (!Rack.Add(item)) return false;
        RaiseDeposited(item);
        return true;
    }

    protected override string PromptLabel(WorldItem held) => $"Stack {held.item.displayName}";
}
