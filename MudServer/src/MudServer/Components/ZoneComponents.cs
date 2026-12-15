namespace MudServer.Components;

public sealed class ZoneIdentityComponent
{
    public string regionId = "";
    public int zoneId = 0;
    public string name = "";
    public string description = "";
    public JsonNode? rules;
    public string zoneScriptRef = "";
    public bool isInstanceSource = false;
}
