namespace MudServer.Factories;

public sealed class LootEntry
{
    public string itemTemplateID = "";
    public int weight;
}

public sealed class LootFactory
{
    public SortedDictionary<string, List<LootEntry>> lootTables = new();

    private readonly Random rng = new();

    public void LoadLootTablesFromJson(JsonNode data)
    {
        foreach (KeyValuePair<string, JsonNode?> table in (JsonObject)data)
        {
            List<LootEntry> entries = new();
            if (table.Value is JsonArray list)
            {
                foreach (JsonNode? entry in list)
                {
                    entries.Add(new LootEntry
                    {
                        itemTemplateID = SafeJson.AsString(entry!["id"]) ?? "",
                        weight = entry.SafeValue("weight", 1),
                    });
                }
            }
            lootTables[table.Key] = entries;
        }
    }

    // Returns a random item ID from the specified table
    public string RollTable(string tableID)
    {
        if (!lootTables.TryGetValue(tableID, out List<LootEntry>? entries)) return "";

        int totalWeight = 0;
        foreach (LootEntry e in entries) totalWeight += e.weight;
        if (totalWeight <= 0) return "";

        int roll = rng.Next(1, totalWeight + 1);

        foreach (LootEntry e in entries)
        {
            roll -= e.weight;
            if (roll <= 0) return e.itemTemplateID;
        }
        return "";
    }
}
