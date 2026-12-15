namespace MudServer.Components;

public sealed class BusyComponent
{
    public float timeLeft;
}

public sealed class PulseComponent
{
    public float timeSince = 0;
}

public sealed class ScheduledEventComponent
{
    public float timeLeft;

    //EventType type;         // Enum: CombatAttack, CraftFinish, Teleport
    public string actionID = "";   // "heavy_slam" or "potion_brew"
    public int targetID;           // The victim or the crafting table
}
