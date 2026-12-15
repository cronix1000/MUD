namespace MudServer.Factories;

public sealed class MobTemplate
{
    public string id = "";
    public string name = "";
    public string description = "";
    public string symbol = "";
    public string color = "";
    public string secondarySymbol = "";
    public string tertiarySymbol = "";
    public int hp;
    public int level;
    public int str, dex, intel;
    public string aiType = "";
    public string lootTable = "";
    public int lootRolls = 1;
    public int attackDamage;
    public float attackSpeed;
    public float criticalChance;
    public float criticalMultiplier;
    public List<MobAttackPattern> attackPatterns = new();
    public string script = "";
    public JsonNode? extra;
}

public sealed class MobFactory
{
    public GameContext ctx;
    public SortedDictionary<string, MobTemplate> mobTemplates = new();

    public MobFactory(GameContext g)
    {
        ctx = g;
    }

    public void LoadMobTemplatesFromJson(JsonNode data)
    {
        Console.Out.WriteLine("Loading Mob Templates from JSON...");
        foreach (KeyValuePair<string, JsonNode?> entry in (JsonObject)data)
        {
            LoadSingleMobFromJSON(entry.Key, entry.Value!);
        }
    }

    private void LoadSingleMobFromJSON(string key, JsonNode j)
    {
        MobTemplate tpl = new();
        tpl.id = key;

        tpl.name = j.SafeValue("name", "Unknown Mob");
        tpl.description = j.SafeValue("description", "A generic creature.");
        tpl.symbol = j.SafeValue("char", "m");
        tpl.color = j.SafeValue("color", "&r");
        tpl.secondarySymbol = j.SafeValue("char_secondary", "");
        tpl.tertiarySymbol = j.SafeValue("char_tertiary", "");
        tpl.hp = j.SafeValue("hp", 10);
        tpl.level = j.SafeValue("level", 1);
        tpl.aiType = j.SafeValue("ai", "aggressive");
        tpl.lootTable = j.SafeValue("loot_drop", "");
        tpl.lootRolls = j.SafeValue("loot_rolls", 1);

        if (j["stat"] is JsonObject stats)
        {
            tpl.str = stats.SafeValue("strength", 10);
            tpl.dex = stats.SafeValue("dexterity", 10);
            tpl.intel = stats.SafeValue("intelligence", 10);
        }
        else
        {
            tpl.str = 10; tpl.dex = 10; tpl.intel = 10;
        }

        tpl.attackDamage = j.SafeValue("attack_damage", 5);
        tpl.attackSpeed = j.SafeValue("attack_speed", 2.0f);
        tpl.criticalChance = j.SafeValue("critical_chance", 0.05f);
        tpl.criticalMultiplier = j.SafeValue("critical_multiplier", 1.5f);

        if (j["attack_patterns"] is JsonArray patterns)
        {
            foreach (JsonNode? pattern in patterns)
            {
                MobAttackPattern mobPattern = new();
                mobPattern.verb = pattern.SafeValue("verb", "attacks");
                mobPattern.multiplier = pattern.SafeValue("multiplier", 1.0f);
                mobPattern.damageType = pattern.SafeValue("damage_type", "physical");
                tpl.attackPatterns.Add(mobPattern);
            }
        }

        if (tpl.attackPatterns.Count == 0)
        {
            MobAttackPattern defaultPattern = new()
            {
                verb = "attacks",
                multiplier = 1.0f,
                damageType = "physical",
            };
            tpl.attackPatterns.Add(defaultPattern);
        }

        if (j["components"] is JsonObject comps)
        {
            if (comps["faction"] is not null)
            {
                EnsureExtra(tpl)["faction"] = comps["faction"]!.DeepClone();
            }
            if (comps["meta"] is not null)
            {
                EnsureExtra(tpl)["meta"] = comps["meta"]!.DeepClone();
            }
            if (comps["messages"] is JsonObject messages)
            {
                EnsureExtra(tpl)["messages"] = messages.DeepClone();
            }
        }
        if (j["messages"] is JsonObject topMessages)
        {
            EnsureExtra(tpl)["messages"] = topMessages.DeepClone();
        }

        tpl.script = j.SafeValue("script", "");
        JsonNode? extraDoc = j.SafeValue("extra", (JsonNode)new JsonObject());
        if (extraDoc is JsonObject extraObject)
        {
            JsonObject extra = EnsureExtra(tpl);
            foreach (KeyValuePair<string, JsonNode?> extraEntry in extraObject)
            {
                extra[extraEntry.Key] = extraEntry.Value?.DeepClone();
            }
        }

        mobTemplates[key] = tpl;
    }

    private static JsonObject EnsureExtra(MobTemplate tpl)
    {
        if (tpl.extra is not JsonObject extra)
        {
            tpl.extra = new JsonObject();
        }
        return (JsonObject)tpl.extra;
    }

    public int CreateMob(string templateID, JsonNode? overrides, int x = 0, int y = 0, int roomID = -1)
    {
        overrides ??= new JsonObject();
        if (!mobTemplates.TryGetValue(templateID, out MobTemplate? tpl))
        {
            Console.Error.WriteLine($"Mob Template not found: {templateID}");
            return -1;
        }

        int id = ctx.registry!.CreateEntity();

        string name = overrides.SafeValue("name", tpl.name);
        int hp = overrides.SafeValue("hp", tpl.hp);
        int level = Math.Max(1, overrides.SafeValue("level", tpl.level));

        int str = tpl.str;
        int dex = tpl.dex;
        int intel = tpl.intel;

        if (overrides["stats"] is JsonObject s)
        {
            str = s.SafeValue("str", str);
            dex = s.SafeValue("dex", dex);
            intel = s.SafeValue("int", intel);
        }

        ctx.registry.AddComponent(id, new NameComponent(name));
        ctx.registry.AddComponent(id, new DescriptionComponent { description = tpl.description });
        ctx.registry.AddComponent(id, new VisualComponent { symbol = tpl.symbol, color = tpl.color, secondarySymbol = tpl.secondarySymbol, tertiarySymbol = tpl.tertiarySymbol });

        ctx.registry.AddComponent(id, new HealthComponent { health = hp, MaxHealth = hp });

        BaseStatsComponent bsc = new()
        {
            strength = str,
            dexterity = dex,
            intelligence = intel,
        };
        ctx.registry.AddComponent(id, bsc);

        StatComponent statComp = new()
        {
            MaxHealth = hp,
            Health = hp,
            Strength = str,
            Dexterity = dex,
            Intelligence = intel,
            AttackDamage = tpl.attackDamage,
            attackSpeed = (int)(tpl.attackSpeed * 10),
        };
        ctx.registry.AddComponent(id, statComp);

        MobAttackComponent mobAttack = new()
        {
            attackDamage = tpl.attackDamage,
            attackSpeed = tpl.attackSpeed,
            criticalChance = tpl.criticalChance,
            criticalMultiplier = tpl.criticalMultiplier,
            attackPatterns = new List<MobAttackPattern>(tpl.attackPatterns),
        };

        if (tpl.script.Length > 0 && ctx.scripts is not null)
        {
            if (ctx.scripts.lua["mobs"] is NLua.LuaTable mobsTable
                && mobsTable[templateID] is NLua.LuaTable mobTable
                && mobTable["on_attack"] is NLua.LuaFunction func)
            {
                mobAttack.luaAttackFunc = func;
                mobAttack.hasLuaHook = true;
            }
            else
            {
                Console.Error.WriteLine($"[MobFactory] Mob '{templateID}' declares script_ref '{tpl.script}' but no 'on_attack' function found in mobs[\"{templateID}\"].");
            }
        }

        ctx.registry.AddComponent(id, mobAttack);

        PowerCalculator.RecalculateDerivedStats(ctx.registry, id);

        ctx.registry.AddComponent(id, new MobComponent { templateId = tpl.id });
        ctx.registry.AddComponent(id, new LevelComponent { Level = level, Exp = 0 });

        BehaviourComponent behaviour = new();
        if (tpl.aiType == "aggressive")
        {
            behaviour.behaviourType = BehaviourType.aggressive;
        }
        else if (tpl.aiType == "passive")
        {
            behaviour.behaviourType = BehaviourType.passive;
        }
        else if (tpl.aiType == "neutral")
        {
            behaviour.behaviourType = BehaviourType.neutral;
        }
        else if (tpl.aiType == "boss")
        {
            behaviour.behaviourType = BehaviourType.aggressive;
        }
        else
        {
            behaviour.behaviourType = BehaviourType.neutral;
        }
        ctx.registry.AddComponent(id, behaviour);

        if (tpl.lootTable.Length > 0)
        {
            ctx.registry.AddComponent(id, new LootDropComponent { tableID = tpl.lootTable, rolls = tpl.lootRolls });
        }

        if (roomID != -1)
        {
            ctx.registry.AddComponent(id, new PositionComponent { x = x, y = y, roomId = roomID });
        }

        JsonNode meta = tpl.extra is JsonObject extra && extra["meta"] is not null
            ? extra["meta"]!.DeepClone()
            : new JsonObject();
        if (overrides["meta"] is JsonObject overrideMeta)
        {
            JsonObject metaObject = (JsonObject)meta;
            foreach (KeyValuePair<string, JsonNode?> metaEntry in overrideMeta)
            {
                metaObject[metaEntry.Key] = metaEntry.Value?.DeepClone();
            }
        }
        MetaRegistry.ApplyDefaults("mob", meta);
        if (meta is JsonObject metaObj && metaObj.Count > 0)
        {
            ctx.registry.AddComponent(id, new MetaComponent { meta = meta });
        }

        JsonNode? messagesJson;
        if (overrides["messages"] is JsonObject overrideMessages)
        {
            messagesJson = overrideMessages;
        }
        else if (tpl.extra is JsonObject extraJson && extraJson["messages"] is JsonObject templateMessages)
        {
            messagesJson = templateMessages;
        }
        else
        {
            messagesJson = new JsonObject();
        }
        if (messagesJson is JsonObject messagesObject && messagesObject.Count > 0)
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

        return id;
    }
}
