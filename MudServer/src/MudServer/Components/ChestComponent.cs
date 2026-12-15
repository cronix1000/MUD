namespace MudServer.Components;

public sealed class ChestComponent
{
    public bool is_open = false;
    public bool is_locked = false;
    public string key_id = "";
    public string loot_table = "";
    public bool has_been_looted = false;
    public int max_uses = 1;
    public int uses_remaining = 1;
}
