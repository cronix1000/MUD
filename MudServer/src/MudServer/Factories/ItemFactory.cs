namespace MudServer.Factories;

public sealed class ItemTemplate
{
    public string id = "";
    public string name = "";
    public string description = "";
    public string symbol = "";
    public string color = "";
    public string secondarySymbol = "";
    public string tertiarySymbol = "";
    public string itemType = "";
    public int weight;
    public int value;
    public bool equippable;
    public string primarySkill = "";
    public List<string> extraSkills = new();
    public int minDamage;
    public int maxDamage;
    public string damageType = "";
    public bool twoHanded = false;
    public float strScaling = 0.0f;
    public float dexScaling = 0.0f;
    public float intScaling = 0.0f;
    public int maxRange = 1;
    public float baseWindup = 1.0f;
    public string scalingStat = "";
    public float scalingFactor = 0.02f;
    public int defense;
    public List<EquipmentSlot> allowedSlots = new();
    public string script = "";
    public SortedDictionary<string, string> itemScripts = new();
    public JsonNode? messages;
    public JsonNode? extra;
}

public sealed class ItemFactory
{
    public GameContext ctx;
    public SortedDictionary<string, ItemTemplate> itemTemplates = new();

    public ItemFactory(GameContext g)
    {
        ctx = g;
    }

    public void LoadItemTemplatesFromJson(JsonNode data)
    {
        Console.Out.WriteLine("Loading Item Templates from JSON...");
        int count = 0;
        foreach (KeyValuePair<string, JsonNode?> entry in (JsonObject)data)
        {
            LoadSingleItemFromJSON(entry.Key, entry.Value!);
            count++;
        }
        Console.Out.WriteLine($"Loaded {count} items.");
    }

    private void LoadSingleItemFromJSON(string key, JsonNode j)
    {
        ItemTemplate tpl = new();
        tpl.id = key;

        tpl.name = j.SafeValue("name", "Unknown Item");
        tpl.description = j.SafeValue("description", "...");
        tpl.symbol = j.SafeValue("char", "(");
        tpl.color = j.SafeValue("color", "&w");
        tpl.secondarySymbol = j.SafeValue("char_secondary", "");
        tpl.tertiarySymbol = j.SafeValue("char_tertiary", "");
        tpl.weight = j.SafeValue("weight", 1);
        tpl.value = j.SafeValue("value", 0);
        tpl.equippable = j.SafeValue("equippable", false);
        tpl.itemType = j.SafeValue("type", "misc");

        if (j["components"] is JsonObject comps)
        {
            if (comps["weapon"] is JsonObject weapon)
            {
                tpl.itemType = "weapon";
                tpl.minDamage = weapon.SafeValue("minDamage", 1);
                tpl.maxDamage = weapon.SafeValue("maxDamage", 2);
                tpl.damageType = weapon.SafeValue("damageType", "blunt");
                tpl.primarySkill = weapon.SafeValue("defaultSkill", "");
                tpl.twoHanded = weapon.SafeValue("twoHanded", false);
                tpl.strScaling = weapon.SafeValue("strScaling", 0.0f);
                tpl.dexScaling = weapon.SafeValue("dexScaling", 0.0f);
                tpl.intScaling = weapon.SafeValue("intScaling", 0.0f);
                tpl.maxRange = weapon.SafeValue("maxRange", 1);
                tpl.baseWindup = weapon.SafeValue("baseWindup", 1.0f);
                tpl.scalingStat = weapon.SafeValue("scalingStat", "");
                tpl.scalingFactor = weapon.SafeValue("scalingFactor", 0.02f);
            }

            if (comps["armour"] is JsonObject armor)
            {
                tpl.itemType = "armour";
                tpl.defense = armor.SafeValue("defense", 0);
            }

            if (comps["scripts"] is JsonObject scripts)
            {
                tpl.script = scripts.SafeValue("on_hit_proc", "");
                if (scripts["on_equip"] is JsonValue onEquip && onEquip.TryGetValue<string>(out string? equipScript))
                {
                    tpl.itemScripts["on_equip"] = equipScript;
                }
                if (scripts["on_unequip"] is JsonValue onUnequip && onUnequip.TryGetValue<string>(out string? unequipScript))
                {
                    tpl.itemScripts["on_unequip"] = unequipScript;
                }
                if (scripts["on_drop"] is JsonValue onDrop && onDrop.TryGetValue<string>(out string? dropScript))
                {
                    tpl.itemScripts["on_drop"] = dropScript;
                }
            }

            if (comps["allowed_slots"] is JsonArray allowedSlots)
            {
                foreach (JsonNode? s in allowedSlots)
                {
                    if (s is JsonValue slotValue && slotValue.TryGetValue<string>(out string? slotString))
                    {
                        EquipmentSlot parsed = EquipmentSlotInfo.ParseSlotString(slotString);
                        if (parsed != EquipmentSlot.Default)
                        {
                            tpl.allowedSlots.Add(parsed);
                        }
                    }
                }
            }

            if (tpl.itemType == "armour" && tpl.allowedSlots.Count == 0)
            {
                Console.Error.WriteLine($"[Warning] Item '{key}' has armour components with no allowed_slots. Defaulting to [Chest]. Add 'components.allowed_slots' to items.json.");
                tpl.allowedSlots.Add(EquipmentSlot.Chest);
            }
        }

        if (j["components"] is JsonObject componentsAgain)
        {
            if (componentsAgain["passive_skills"] is JsonArray passiveSkills)
            {
                foreach (JsonNode? skill in passiveSkills)
                {
                    tpl.extraSkills.Add(SafeJson.AsString(skill) ?? "");
                }
            }
            if (componentsAgain["messages"] is JsonObject messages)
            {
                tpl.messages = messages.DeepClone();
            }
        }

        tpl.extra = j.SafeValue("extra", (JsonNode)new JsonObject());
        if (j["components"] is JsonObject components
            && components["meta"] is JsonObject meta)
        {
            ((JsonObject)tpl.extra!)["meta"] = meta.DeepClone();
        }

        itemTemplates[key] = tpl;
    }

    public int CreateItem(string templateID, JsonNode? overrides, int x = -1, int y = -1, int roomID = -1)
    {
        overrides ??= new JsonObject();
        if (!itemTemplates.TryGetValue(templateID, out ItemTemplate? tpl))
        {
            Console.Error.WriteLine($"Error: Item template '{templateID}' not found.");
            return -1;
        }

        int id = ctx.registry!.CreateEntity();

        string name = overrides.SafeValue("name", tpl.name);
        string desc = overrides.SafeValue("description", tpl.description);

        ctx.registry.AddComponent(id, new NameComponent(name));
        ctx.registry.AddComponent(id, new DescriptionComponent { description = desc });
        ctx.registry.AddComponent(id, new WeightComponent { weight = tpl.weight });
        ctx.registry.AddComponent(id, new ValueComponent { value = tpl.value });
        ctx.registry.AddComponent(id, new VisualComponent { symbol = tpl.symbol, color = tpl.color, secondarySymbol = tpl.secondarySymbol, tertiarySymbol = tpl.tertiarySymbol });
        ItemComponent itemComp = new() { templateName = templateID };

        void addSkillById(string skillKey, bool primary)
        {
            int skillId = ctx.factories!.skills.GetSkillID(skillKey);
            if (skillId != -1)
            {
                if (!primary)
                    itemComp.extraSkillIds.Add(skillId);
                else
                    itemComp.primarySkillId = skillId;
            }
        }

        if (tpl.primarySkill.Length > 0)
        {
            addSkillById(tpl.primarySkill, true);
        }

        foreach (string skillName in tpl.extraSkills)
        {
            addSkillById(skillName, false);
        }

        if (overrides["skills"] is JsonArray skills)
        {
            foreach (JsonNode? skillName in skills)
            {
                addSkillById(SafeJson.AsString(skillName) ?? "", false);
            }
        }

        itemComp.allowedSlots = new List<EquipmentSlot>(tpl.allowedSlots);

        ctx.registry.AddComponent(id, itemComp);
        if (roomID != -1)
        {
            ctx.registry.AddComponent(id, new PositionComponent { x = x, y = y, roomId = roomID });
        }

        AttachTypeComponents(id, tpl, overrides);

        if (tpl.extra is JsonObject extra && extra["meta"] is JsonObject)
        {
            JsonNode meta = extra["meta"]!.DeepClone();
            MetaRegistry.ApplyDefaults("item", meta);
            ctx.registry.AddComponent(id, new MetaComponent { meta = meta });
        }

        JsonNode? messagesJson = null;
        if (overrides["messages"] is JsonObject overrideMessages)
        {
            messagesJson = overrideMessages;
        }
        else if (tpl.messages is JsonObject templateMessages)
        {
            messagesJson = templateMessages;
        }
        if (messagesJson is JsonObject messagesObject)
        {
            InteractionOverrideComponent ioc = new();
            foreach (KeyValuePair<string, JsonNode?> kv in messagesObject)
            {
                if (kv.Value is JsonArray array)
                {
                    foreach (JsonNode? m in array)
                    {
                        string? line = SafeJson.AsString(m);
                        if (line is not null)
                        {
                            if (!ioc.overrides.TryGetValue(kv.Key, out List<string>? list))
                            {
                                list = new List<string>();
                                ioc.overrides[kv.Key] = list;
                            }
                            list.Add(line);
                        }
                    }
                }
            }
            if (ioc.overrides.Count > 0)
            {
                ctx.registry.AddComponent(id, ioc);
            }
        }

        if (tpl.itemScripts.Count > 0)
        {
            ScriptComponent sc = new();
            foreach (KeyValuePair<string, string> kv in tpl.itemScripts)
            {
                sc.scripts_path[kv.Key] = kv.Value;
            }
            ctx.registry.AddComponent(id, sc);
        }

        return id;
    }

    private void AttachTypeComponents(int id, ItemTemplate tpl, JsonNode overrides)
    {
        if (tpl.itemType == "weapon")
        {
            WeaponComponent wc = new();
            wc.minDamage = overrides.SafeValue("minDamage", tpl.minDamage);
            wc.maxDamage = overrides.SafeValue("maxDamage", tpl.maxDamage);
            wc.damageType = overrides.SafeValue("damageType", tpl.damageType);
            wc.twoHanded = overrides.SafeValue("twoHanded", tpl.twoHanded);
            wc.strScaling = overrides.SafeValue("strScaling", tpl.strScaling);
            wc.dexScaling = overrides.SafeValue("dexScaling", tpl.dexScaling);
            wc.intScaling = overrides.SafeValue("intScaling", tpl.intScaling);
            wc.maxRange = overrides.SafeValue("maxRange", tpl.maxRange);
            wc.baseWindup = overrides.SafeValue("baseWindup", tpl.baseWindup);
            wc.scalingStat = overrides.SafeValue("scalingStat", tpl.scalingStat);
            wc.scalingFactor = overrides.SafeValue("scalingFactor", tpl.scalingFactor);
            ctx.registry!.AddComponent(id, wc);
        }
        else if (tpl.itemType == "armour")
        {
            ArmourComponent ac = new();
            ac.defense = overrides.SafeValue("defense", tpl.defense);
            ctx.registry!.AddComponent(id, ac);
        }
    }
}
