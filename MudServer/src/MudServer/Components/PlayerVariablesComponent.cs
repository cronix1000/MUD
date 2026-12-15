namespace MudServer.Components;

public sealed class PlayerVariablesComponent
{
    public SortedDictionary<string, int> intVars = new();
    public SortedDictionary<string, string> stringVars = new();
}
