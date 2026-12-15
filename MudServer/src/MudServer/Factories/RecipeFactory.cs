namespace MudServer.Factories;

public sealed class RecipeInput
{
    public string templateId = "";
    public int quantity = 1;
}

public sealed class RecipeOutput
{
    public string templateId = "";
    public int quantity = 1;
}

public sealed class RecipeDef
{
    public string id = "";
    public string name = "";
    public string description = "";
    public string skillId = "";
    public int requiredSkillLevel = 0;
    public string stationType = "";
    public List<RecipeInput> inputs = new();
    public List<RecipeOutput> outputs = new();
    public float craftTimeSeconds = 3.0f;
    public int experienceGain = 0;
    public bool autoLearned = true;
}

public sealed class RecipeFactory
{
    public GameContext ctx;
    public SortedDictionary<string, RecipeDef> recipes = new();
    public SortedDictionary<string, string> skillIdToRecipeId = new();

    public RecipeFactory(GameContext g)
    {
        ctx = g;
    }

    public void LoadRecipesFromJson(JsonNode data)
    {
        Console.Out.WriteLine("[RecipeFactory] Loading recipes...");
        int count = 0;
        if (data is not JsonObject)
        {
            Console.Error.WriteLine("[RecipeFactory] Expected object, got non-object");
            return;
        }
        foreach (KeyValuePair<string, JsonNode?> entry in (JsonObject)data)
        {
            LoadSingleRecipeFromJson(entry.Key, entry.Value!);
            count++;
        }
        Console.Out.WriteLine($"[RecipeFactory] Loaded {count} recipes.");
    }

    private void LoadSingleRecipeFromJson(string key, JsonNode data)
    {
        RecipeDef r = new()
        {
            id = key,
            name = data.SafeValue("name", key),
            description = data.SafeValue("description", ""),
            skillId = data.SafeValue("skill_id", ""),
            requiredSkillLevel = data.SafeValue("required_skill_level", 0),
            stationType = data.SafeValue("station_type", ""),
            craftTimeSeconds = data.SafeValue("craft_time_seconds", 3.0f),
            experienceGain = data.SafeValue("experience_gain", 0),
            autoLearned = data.SafeValue("is_auto_learned", 1) != 0,
        };

        if (data["inputs"] is JsonArray inputs)
        {
            foreach (JsonNode? input in inputs)
            {
                RecipeInput ri = new()
                {
                    templateId = input.SafeValue("template_id", input.SafeValue("item_id", "")),
                    quantity = input.SafeValue("quantity", 1),
                };
                if (ri.templateId.Length > 0) r.inputs.Add(ri);
            }
        }

        if (data["outputs"] is JsonArray outputs)
        {
            foreach (JsonNode? output in outputs)
            {
                RecipeOutput ro = new()
                {
                    templateId = output.SafeValue("template_id", output.SafeValue("item_id", "")),
                    quantity = output.SafeValue("quantity", 1),
                };
                if (ro.templateId.Length > 0) r.outputs.Add(ro);
            }
        }

        if (r.skillId.Length > 0)
        {
            skillIdToRecipeId[r.skillId] = r.id;
        }
        recipes[r.id] = r;
    }

    public RecipeDef? GetBySkill(string skillId)
    {
        if (!skillIdToRecipeId.TryGetValue(skillId, out string? recipeId)) return null;
        return recipes.TryGetValue(recipeId, out RecipeDef? recipe) ? recipe : null;
    }
}
