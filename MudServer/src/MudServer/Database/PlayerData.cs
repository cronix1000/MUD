namespace MudServer.Database;

public sealed class SavedItemData
{
    public string templateId = "";
    public JsonNode? state;
}

public sealed class PlayerData
{
    public int id = 0;
    public int permission = 0;
    public string name = "";
    public string region = "";
    public int room_id = 0;
    public int x = 0, y = 0;
    public int gold = 0;
    public int bankBalance = 0;
    public string classId = "";
    public string raceId = "";
    public int level = 1;
    public List<SavedItemData> items = new();
    public JsonNode? data;
}
