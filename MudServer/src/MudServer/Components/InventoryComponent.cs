namespace MudServer.Components;

public sealed class InventoryComponent
{
    // A list of the Entity IDs currently inside this inventory
    public List<int> items = new();
    public int max_slots = 20;
    public int current_weight = 0;
}
