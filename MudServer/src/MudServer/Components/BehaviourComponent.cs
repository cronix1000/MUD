namespace MudServer.Components;

public enum BehaviourType
{
    passive,
    neutral,
    aggressive
}

public sealed class BehaviourComponent
{
    public BehaviourType behaviourType = BehaviourType.passive;
}
