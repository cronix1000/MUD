namespace MudServer.Components;

public sealed class ItemComponent
{
    public string templateName = "";
    public int weight = 0;
    public int value = 0;
    public bool is_gettable = true;
    public bool is_equippable = false;
    public int primarySkillId = -1;
    public List<EquipmentSlot> allowedSlots = new();
    public List<int> extraSkillIds = new();
}
