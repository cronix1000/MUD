namespace MudServer.Components;

public sealed class PickupItemIntentComponent
{
    public int itemID;
}

public sealed class DropItemIntentComponent
{
    public int itemID;
}

public sealed class InteractableIntentComponent
{
    public int interactEntityId;
    public string action = ""; // "use", "activate", "open", "close", etc.
    public string parameters = ""; // Optional parameters for the interaction
}

public sealed class EquipItemIntentComponent
{
    public int itemId;
    public EquipmentSlot slot = EquipmentSlot.Default;
}

public sealed class UnequipItemIntentComponent
{
    public int itemId;
    public EquipmentSlot slot = EquipmentSlot.Default;
}
