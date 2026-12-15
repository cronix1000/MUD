namespace MudServer.Components;

public sealed class MetaComponent
{
    public JsonNode meta = new JsonObject();

    public bool has(string key)
    {
        return meta is JsonObject o && o.ContainsKey(key);
    }
}
