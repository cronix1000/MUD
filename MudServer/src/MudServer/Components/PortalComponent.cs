namespace MudServer.Components;

public sealed class PortalComponent
{
    public int destination_room;
    public string direction_command = "";
    public bool is_open;
    public bool is_locked;
    public int key_id;
}
