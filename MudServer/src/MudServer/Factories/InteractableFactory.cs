namespace MudServer.Factories;

public sealed class InteractableTemplate
{
    public string id = "";
    public string name = "";
    public string symbol = "";
    public string color = "";
    public string secondarySymbol = "";
    public string tertiarySymbol = "";
    public string description = "";
    public string script = "";
    public JsonNode? components;
}

public sealed class InteractableFactory
{
    public GameContext ctx;
    public SortedDictionary<string, InteractableTemplate> interactableTemplates = new();

    public InteractableFactory(GameContext g)
    {
        ctx = g;
    }

    public void LoadInteractableTemplatesFromJson(JsonNode data)
    {
        Console.Out.WriteLine("Loading Interactable Templates from JSON...");
        int count = 0;
        foreach (KeyValuePair<string, JsonNode?> entry in (JsonObject)data)
        {
            LoadSingleInteractableFromJSON(entry.Key, entry.Value!);
            count++;
        }
        Console.Out.WriteLine($"[InteractableFactory] Loaded {count} interactable templates.");
    }

    private void LoadSingleInteractableFromJSON(string key, JsonNode j)
    {
        InteractableTemplate tpl = new()
        {
            id = key,
            name = j.SafeValue("name", "Unknown Interactable"),
            symbol = j.SafeValue("char", "?"),
            color = j.SafeValue("color", "&w"),
            secondarySymbol = j.SafeValue("char_secondary", ""),
            tertiarySymbol = j.SafeValue("char_tertiary", ""),
            description = j.SafeValue("description", ""),
            script = j.SafeValue("script", ""),
            components = j.SafeValue("components", (JsonNode)new JsonObject()),
        };
        interactableTemplates[key] = tpl;
        Console.Out.WriteLine($"  Loaded: {key} ({tpl.name})");
    }

    public int CreateInteractable(string templateID, JsonNode? overrides, int x = 0, int y = 0, int roomId = -1)
    {
        overrides ??= new JsonObject();
        if (!interactableTemplates.TryGetValue(templateID, out InteractableTemplate? tpl))
        {
            Console.Error.WriteLine($"Interactable template not found: {templateID}");
            return -1;
        }

        int id = ctx.registry!.CreateEntity();

        string name = overrides.SafeValue("name", tpl.name);
        string desc = overrides.SafeValue("description", tpl.description);
        string sym = overrides.SafeValue("char", tpl.symbol);
        string col = overrides.SafeValue("color", tpl.color);
        string secSym = overrides.SafeValue("char_secondary", tpl.secondarySymbol);
        string terSym = overrides.SafeValue("char_tertiary", tpl.tertiarySymbol);

        ctx.registry.AddComponent(id, new NameComponent(name));
        ctx.registry.AddComponent(id, new DescriptionComponent { description = desc });
        ctx.registry.AddComponent(id, new VisualComponent { symbol = sym, color = col, secondarySymbol = secSym, tertiarySymbol = terSym });

        if (roomId != -1)
        {
            ctx.registry.AddComponent(id, new PositionComponent { x = x, y = y, roomId = roomId });
        }

        if (tpl.script.Length > 0)
        {
            ScriptComponent script = new();
            script.scripts_path["on_use"] = tpl.script;
            script.scripts_path["on_create"] = tpl.script;
            ctx.registry.AddComponent(id, script);
        }

        JsonObject finalComponents = tpl.components is JsonObject components
            ? (JsonObject)components.DeepClone()
            : new JsonObject();
        if (overrides["components"] is JsonObject overrideComponents)
        {
            JsonMerge.MergeInto(finalComponents, overrideComponents);
        }

        AttachComponents(id, finalComponents, overrides);

        ResourceComponent? resource = ctx.registry.GetComponent<ResourceComponent>(id);
        if (resource is not null)
        {
            resource.resourceId = templateID;

            if (roomId != -1)
            {
                EntityID spawnPointId = ctx.registry.CreateEntity();
                RespawnComponent spawnComp = new()
                {
                    templateId = templateID,
                    respawnTimer = resource.respawnTime,
                    spawnX = x,
                    spawnY = y,
                    spawnRoomId = roomId,
                    currentEntityId = id,
                    hasLivingMob = true,
                };
                ctx.registry.AddComponent(spawnPointId, spawnComp);
            }
        }

        if (!ctx.registry.HasComponent<InteractableComponent>(id))
        {
            InteractableComponent marker = new() { interaction_type = "generic" };
            ctx.registry.AddComponent(id, marker);
        }

        if (finalComponents["meta"] is JsonObject metaNode)
        {
            JsonNode meta = metaNode.DeepClone();
            MetaRegistry.ApplyDefaults("interactable", meta);
            ctx.registry.AddComponent(id, new MetaComponent { meta = meta });
        }

        if (finalComponents["messages"] is JsonObject messagesJson)
        {
            InteractionOverrideComponent ioc = new();
            foreach (KeyValuePair<string, JsonNode?> kv in messagesJson)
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

    private void AttachComponents(int id, JsonObject components, JsonNode overrides)
    {
        foreach (KeyValuePair<string, JsonNode?> compEntry in components)
        {
            string compName = compEntry.Key;
            JsonNode? compData = compEntry.Value;
            if (compName == "meta" || compName == "messages") continue;
            if (compName == "portal")
            {
                PortalComponent portal = new()
                {
                    destination_room = compData.SafeValue("destination_room", -1),
                    direction_command = compData.SafeValue("direction_command", "enter"),
                    is_open = compData.SafeValue("is_open", true),
                    is_locked = compData.SafeValue("is_locked", false),
                    key_id = compData.SafeValue("key_id", -1),
                };
                ctx.registry!.AddComponent(id, portal);
                InteractableComponent marker = new() { interaction_type = "portal" };
                if (compData.Has("max_uses"))
                {
                    marker.uses_remaining = compData.SafeValue("max_uses", -1);
                }
                ctx.registry.AddComponent(id, marker);
            }
            else if (compName == "chest")
            {
                ChestComponent chest = new()
                {
                    is_open = compData.SafeValue("is_open", false),
                    is_locked = compData.SafeValue("is_locked", false),
                    key_id = compData.SafeValue("key_id", ""),
                    loot_table = compData.SafeValue("loot_table", ""),
                    max_uses = compData.SafeValue("max_uses", 1),
                };
                chest.uses_remaining = chest.max_uses;
                ctx.registry!.AddComponent(id, chest);
                InteractableComponent marker = new()
                {
                    interaction_type = "chest",
                    uses_remaining = compData.SafeValue("max_uses", 1),
                };
                ctx.registry.AddComponent(id, marker);
            }
            else if (compName == "door")
            {
                DoorComponent door = new()
                {
                    is_open = compData.SafeValue("is_open", false),
                    is_locked = compData.SafeValue("is_locked", true),
                    key_id = compData.SafeValue("key_id", ""),
                    destination_room = compData.SafeValue("destination_room", -1),
                    destination_x = compData.SafeValue("destination_x", -1),
                    destination_y = compData.SafeValue("destination_y", -1),
                    open_message = compData.SafeValue("open_message", "The door creaks open."),
                    close_message = compData.SafeValue("close_message", "The door slams shut."),
                };
                ctx.registry!.AddComponent(id, door);
                InteractableComponent marker = new() { interaction_type = "door" };
                ctx.registry.AddComponent(id, marker);
            }
            else if (compName == "lever")
            {
                LeverComponent lever = new()
                {
                    state = compData.SafeValue("state", "up"),
                    event_trigger = compData.SafeValue("event_trigger", ""),
                    target_room = compData.SafeValue("target_room", -1),
                    cooldown_seconds = compData.SafeValue("cooldown", 0),
                    can_be_reset = compData.SafeValue("can_be_reset", true),
                    uses_remaining = compData.SafeValue("uses_remaining", -1),
                };
                ctx.registry!.AddComponent(id, lever);
                InteractableComponent marker = new()
                {
                    interaction_type = "lever",
                    cooldown_seconds = compData.SafeValue("cooldown", 0),
                    uses_remaining = compData.SafeValue("uses_remaining", -1),
                };
                ctx.registry.AddComponent(id, marker);
            }
            else if (compName == "healing")
            {
                ShrineComponent shrine = new()
                {
                    heal_amount = compData.SafeValue("heal_amount", 25),
                    mana_amount = compData.SafeValue("mana_amount", 0),
                    cooldown_seconds = compData.SafeValue("cooldown", 300),
                    max_uses_per_player = compData.SafeValue("max_uses_per_player", -1),
                    blessing_type = compData.SafeValue("blessing_type", "health"),
                    prayer_message = compData.SafeValue("prayer_message", "You feel blessed by divine energy."),
                };
                ctx.registry!.AddComponent(id, shrine);
                InteractableComponent marker = new()
                {
                    interaction_type = "healing",
                    cooldown_seconds = compData.SafeValue("cooldown", 300),
                    uses_remaining = compData.SafeValue("max_uses_per_player", -1),
                };
                ctx.registry.AddComponent(id, marker);
            }
            else if (compName == "inventory")
            {
                InteractableComponent interactable = new()
                {
                    interaction_type = "container",
                    cooldown_seconds = compData.SafeValue("cooldown", 0),
                    uses_remaining = compData.SafeValue("max_uses", -1),
                };
                ctx.registry!.AddComponent(id, interactable);
            }
            else if (compName == "resource")
            {
                ResourceComponent resource = new()
                {
                    respawnTime = compData.SafeValue("respawn_time", 60),
                    rarity = compData.SafeValue("rarity", 0),
                    lootTable = compData.SafeValue("loot_drop", ""),
                    yieldRolls = compData.SafeValue("yield_rolls", 1),
                };
                ctx.registry!.AddComponent(id, resource);

                int hp = compData.SafeValue("health", 10);
                ctx.registry.AddComponent(id, new HealthComponent { health = hp, MaxHealth = hp });

                StatComponent stats = new()
                {
                    MaxHealth = hp,
                    Health = hp,
                };
                ctx.registry.AddComponent(id, stats);

                ctx.registry.AddComponent(id, new VisualStateComponent());

                InteractableComponent marker = new() { interaction_type = "resource" };
                ctx.registry.AddComponent(id, marker);
            }
            else if (compName == "loot")
            {
                InteractableComponent interactable = new() { interaction_type = "loot" };
                interactable.custom_data["loot_table"] = compData.SafeValue("table", "");
                interactable.int_data["max_uses"] = compData.SafeValue("max_uses", 1);
                ctx.registry!.AddComponent(id, interactable);
            }
            else if (compName == "crafting")
            {
                CraftingStationComponent station = new() { isOccupied = false };
                ctx.registry!.AddComponent(id, station);

                InteractableComponent marker = new()
                {
                    interaction_type = "crafting",
                    cooldown_seconds = compData.SafeValue("cooldown", 0),
                    uses_remaining = compData.SafeValue("max_uses", -1),
                };
                ctx.registry.AddComponent(id, marker);
            }
            else
            {
                InteractableComponent interactable = new() { interaction_type = compName };
                if (compData is JsonObject dataObject)
                {
                    foreach (KeyValuePair<string, JsonNode?> value in dataObject)
                    {
                        if (value.Value.IsString())
                        {
                            interactable.custom_data[value.Key] = SafeJson.AsString(value.Value) ?? "";
                        }
                        else if (value.Value.IsNumberInteger())
                        {
                            interactable.int_data[value.Key] = SafeJson.CoerceInt(value.Value!);
                        }
                        else if (value.Value.IsNumberFloat())
                        {
                            interactable.float_data[value.Key] = (float)SafeJson.CoerceDouble(value.Value!);
                        }
                        else if (value.Value.IsBoolean())
                        {
                            interactable.bool_data[value.Key] = SafeJson.AsBool(value.Value) ?? false;
                        }
                    }
                }
                ctx.registry!.AddComponent(id, interactable);
            }
        }
    }
}
