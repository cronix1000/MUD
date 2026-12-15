namespace MudServer.Components;

public sealed class DoorComponent
{
    public bool is_open = false;
    public bool is_locked = false;
    public string key_id = "";
    public int destination_room = -1;
    public int destination_x = -1;
    public int destination_y = -1;
    public string open_message = "The door creaks open.";
    public string close_message = "The door slams shut.";
}
