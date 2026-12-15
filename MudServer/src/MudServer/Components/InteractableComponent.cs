namespace MudServer.Components;

// Generic interactable component for custom scripted interactions
public sealed class InteractableComponent
{
    public string interaction_type = "generic";
    public SortedDictionary<string, string> custom_data = new();
    public SortedDictionary<string, int> int_data = new();
    public SortedDictionary<string, float> float_data = new();
    public SortedDictionary<string, bool> bool_data = new();
    public int cooldown_seconds = 0;
    public float last_used_time = 0.0f;
    public int uses_remaining = -1;
}
