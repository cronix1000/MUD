namespace MudServer.Components;

public sealed class ShrineComponent
{
    public int heal_amount = 25;
    public int mana_amount = 0;
    public int cooldown_seconds = 300;
    public float last_used_time = 0.0f;
    public int max_uses_per_player = -1;
    public SortedDictionary<int, int> player_use_count = new();
    public string blessing_type = "health";
    public string prayer_message = "You feel blessed by divine energy.";
}
