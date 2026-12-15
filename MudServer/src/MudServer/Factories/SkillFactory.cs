namespace MudServer.Factories;

public sealed class SkillCategory
{
    public string id = "";
    public string name = "";
    public string description = "";
    public List<string> stats = new();
    public float synergyBonus;
}

public sealed class SkillTemplate
{
    public string id = "";
    public string category = "";
    public string name = "";
    public string description = "";
    public string type = "";
    public string activation = "";
    public string command = "";
    public float cooldown;
    public float windup;
    public int staminaCost;
    public int manaCost;
    public int healthCost;
    public string targeting = "";
    public int range;
    public string script = "";
}

public sealed class SkillFactory
{
    public GameContext ctx;
    public SortedDictionary<string, int> skillLookup = new();
    public SortedDictionary<int, string> skillKeyByEntity = new();
    public SortedDictionary<string, SkillCategory> categories = new();

    public SkillFactory(GameContext g)
    {
        ctx = g;
    }

    public void LoadSkillsFromJson(JsonNode data)
    {
        Console.Out.WriteLine("Loading Skills from JSON...");

        if (data["skill_categories"] is JsonObject categoryData)
        {
            LoadCategoriesFromJSON(categoryData);
        }

        int count = 0;
        if (data["skills"] is JsonObject skills)
        {
            foreach (KeyValuePair<string, JsonNode?> entry in skills)
            {
                LoadSingleSkillFromJSON(entry.Key, entry.Value!);
                count++;
            }
        }

        Console.Out.WriteLine($"[SkillFactory] Loaded {count} skills and {categories.Count} categories.");
    }

    public int GetSkillID(string key)
    {
        if (skillLookup.TryGetValue(key, out int id))
        {
            return id;
        }
        return -1;
    }

    public string GetSkillKey(int entityID)
    {
        return skillKeyByEntity.TryGetValue(entityID, out string? key) ? key : "";
    }

    private void LoadCategoriesFromJSON(JsonNode data)
    {
        foreach (KeyValuePair<string, JsonNode?> entry in (JsonObject)data)
        {
            SkillCategory cat = new()
            {
                id = entry.Key,
                name = entry.Value.SafeValue("name", entry.Key),
                description = entry.Value.SafeValue("description", ""),
                synergyBonus = entry.Value.SafeValue("synergyBonus", 0.1f),
            };

            if (entry.Value!["stats"] is JsonArray stats)
            {
                foreach (JsonNode? s in stats)
                {
                    cat.stats.Add(SafeJson.AsString(s) ?? "");
                }
            }

            categories[entry.Key] = cat;
        }
    }

    private void LoadSingleSkillFromJSON(string key, JsonNode skillData)
    {
        SkillTemplate tpl = new()
        {
            id = key,
            category = skillData.Has("category_id")
                ? skillData.SafeValue("category_id", "")
                : skillData.SafeValue("category", ""),
            name = skillData.SafeValue("name", "Unknown Skill"),
            description = skillData.SafeValue("description", ""),
            type = skillData.SafeValue("type", "combat"),
            activation = skillData.SafeValue("activation", "weapon"),
            command = skillData.SafeValue("command", key),
            cooldown = skillData.SafeValue("cooldown", 0.0f),
            windup = skillData.SafeValue("windup", 0.0f),
            targeting = skillData.SafeValue("targeting", "enemy"),
            range = skillData.SafeValue("range", 1),
            script = skillData.SafeValue("script", ""),
        };

        if (skillData["costs"] is JsonObject costs)
        {
            tpl.staminaCost = costs.SafeValue("stamina", 0);
            tpl.manaCost = costs.SafeValue("mana", 0);
            tpl.healthCost = costs.SafeValue("health", 0);
        }

        CreateSkillEntity(tpl);
    }

    private void CreateSkillEntity(SkillTemplate tpl)
    {
        int id = ctx.registry!.CreateEntity();

        ctx.registry.AddComponent(id, new NameComponent(tpl.name));

        SkillDefinitionComponent sdc = new()
        {
            name = tpl.name,
            description = tpl.description,
            type = tpl.type,
            verb = TextHelperFunctions.ToLower(tpl.command),
            category = tpl.category,
        };
        ctx.registry.AddComponent(id, sdc);

        ScriptComponent sc = new();
        sc.scripts_path["on_use"] = tpl.script;
        ctx.registry.AddComponent(id, sc);

        if (tpl.staminaCost > 0 || tpl.manaCost > 0 || tpl.healthCost > 0)
        {
            ResourceCostComponent rc = new()
            {
                stamina = tpl.staminaCost,
                mana = tpl.manaCost,
                health = tpl.healthCost,
            };
            ctx.registry.AddComponent(id, rc);
        }

        if (tpl.cooldown > 0 || tpl.windup > 0)
        {
            CooldownStatsComponent cc = new()
            {
                cooldownTime = tpl.cooldown,
                windupTime = tpl.windup,
            };
            ctx.registry.AddComponent(id, cc);
        }

        skillLookup[tpl.id] = id;
        skillKeyByEntity[id] = tpl.id;
    }
}
