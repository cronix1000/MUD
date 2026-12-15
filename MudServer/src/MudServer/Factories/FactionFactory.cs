namespace MudServer.Factories;

public sealed class FactionDef
{
    public string id = "";
    public string name = "";
    public string description = "";
    public string ideology = "";
    public SortedDictionary<string, int> relations = new();
}

public sealed class FactionStanding
{
    public string factionId = "";
    public int standing = 0;
    public long updatedAt = 0;
}

public sealed class FactionFactory
{
    public GameContext ctx;
    public SortedDictionary<string, FactionDef> factions = new();

    public FactionFactory(GameContext g)
    {
        ctx = g;
    }

    public void LoadFactionsFromJson(JsonNode data)
    {
        Console.Out.WriteLine("[FactionFactory] Loading factions...");
        int n = 0;
        if (data is not JsonObject) return;

        if (data["factions"] is JsonObject factionData)
        {
            foreach (KeyValuePair<string, JsonNode?> entry in factionData)
            {
                JsonNode j = entry.Value!;
                FactionDef f = new()
                {
                    id = entry.Key,
                    name = j.SafeValue("name", entry.Key),
                    description = j.SafeValue("description", ""),
                    ideology = j.SafeValue("ideology", ""),
                };
                if (j["relations"] is JsonObject relations)
                {
                    foreach (KeyValuePair<string, JsonNode?> relation in relations)
                    {
                        if (relation.Value.IsNumberInteger())
                        {
                            f.relations[relation.Key] = SafeJson.CoerceInt(relation.Value!);
                        }
                    }
                }
                factions[entry.Key] = f;
                n++;
            }
        }
        Console.Out.WriteLine($"[FactionFactory] Loaded {n} factions.");
    }

    public int GetStanding(int playerID, string factionId)
    {
        if (ctx.db is null) return 0;
        return ctx.db.GetFactionStanding(playerID, factionId);
    }

    public bool SetStanding(int playerID, string factionId, int value)
    {
        if (ctx.db is null) return false;
        if (!factions.ContainsKey(factionId))
        {
            Console.Error.WriteLine($"[FactionFactory] SetStanding: unknown faction '{factionId}'");
            return false;
        }
        int oldStanding = ctx.db.GetFactionStanding(playerID, factionId);
        if (!ctx.db.SetFactionStanding(playerID, factionId, value))
        {
            return false;
        }
        if (ctx.eventBus is not null)
        {
            ctx.eventBus.Publish(EventType.FactionChange, new EventContext
            {
                data = new FactionChangeEventData(playerID, factionId, oldStanding, value),
            });
        }
        return true;
    }

    public int AdjustStanding(int playerID, string factionId, int delta)
    {
        int current = GetStanding(playerID, factionId);
        int newVal = Math.Clamp(current + delta, -1000, 1000);
        if (SetStanding(playerID, factionId, newVal))
        {
            return newVal;
        }
        return current;
    }

    public FactionDef? GetFaction(string factionId)
    {
        return factions.TryGetValue(factionId, out FactionDef? faction) ? faction : null;
    }
}
