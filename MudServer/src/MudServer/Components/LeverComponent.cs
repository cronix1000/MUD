namespace MudServer.Components;

public sealed class LeverComponent
{
    public string state = "up";
    public string event_trigger = "";
    public int target_room = -1;
    public int cooldown_seconds = 0;
    public float last_used_time = 0.0f;
    public bool can_be_reset = true;
    public int uses_remaining = -1;
}
