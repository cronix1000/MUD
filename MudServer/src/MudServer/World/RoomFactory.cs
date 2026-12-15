namespace MudServer.World;

public sealed class RoomFactory
{
    private readonly GameContext ctx;
    private readonly Dictionary<int, EntityID> roomIdToEntity = new();
    private int nextInstanceId;

    public RoomFactory(GameContext context)
    {
        ctx = context;
        nextInstanceId = 10000;
    }

    public EntityID CreateRoom(JsonNode roomData)
    {
        return CreateRoomInternal(roomData, false, -1);
    }

    public EntityID CreateInstancedRoom(int templateRoomId)
    {
        EntityID templateEntity = GetRoomById(templateRoomId);
        if (templateEntity == 0)
        {
            Console.Error.WriteLine($"RoomFactory: Template room {templateRoomId} not found");
            return 0;
        }

        Registry? registry = ctx.registry;
        RoomIdentityComponent? identity = registry?.GetComponent<RoomIdentityComponent>(templateEntity);
        RoomLayoutComponent? layout = registry?.GetComponent<RoomLayoutComponent>(templateEntity);
        RoomExitsComponent? exits = registry?.GetComponent<RoomExitsComponent>(templateEntity);
        RoomSpawnComponent? spawn = registry?.GetComponent<RoomSpawnComponent>(templateEntity);
        ScriptComponent? scripts = registry?.GetComponent<ScriptComponent>(templateEntity);

        if (registry is null || identity is null || layout is null)
        {
            Console.Error.WriteLine("RoomFactory: Template room missing required components");
            return 0;
        }

        EntityID instanceEntity = registry.CreateEntity();
        int instanceId = nextInstanceId++;

        registry.AddComponent(instanceEntity, new RoomIdentityComponent
        {
            roomId = instanceId,
            name = identity.name + " (Instance)",
            description = identity.description,
            regionId = identity.regionId,
            isInstance = true,
            templateId = templateRoomId,
            zoneId = identity.zoneId,
            zoneName = identity.zoneName,
        });

        registry.AddComponent(instanceEntity, new RoomLayoutComponent
        {
            width = layout.width,
            height = layout.height,
            terrainGrid = (int[])layout.terrainGrid.Clone(),
            localTerrain = new Dictionary<char, int>(layout.localTerrain),
        });

        if (exits is not null)
        {
            RoomExitsComponent exitCopy = new();
            foreach (KeyValuePair<Direction, RoomExit> exit in exits.exits)
            {
                exitCopy.exits[exit.Key] = new RoomExit
                {
                    direction = exit.Value.direction,
                    targetRoomId = exit.Value.targetRoomId,
                    destX = exit.Value.destX,
                    destY = exit.Value.destY,
                    isPortal = exit.Value.isPortal,
                    isOneWay = exit.Value.isOneWay,
                    portalName = exit.Value.portalName,
                    autoTrigger = exit.Value.autoTrigger,
                };
            }
            registry.AddComponent(instanceEntity, exitCopy);
        }

        if (spawn is not null)
        {
            registry.AddComponent(instanceEntity, new RoomSpawnComponent
            {
                spawnX = spawn.spawnX,
                spawnY = spawn.spawnY,
            });
        }

        if (scripts is not null)
        {
            ScriptComponent scriptCopy = new();
            foreach (KeyValuePair<string, string> kv in scripts.scripts_path)
            {
                scriptCopy.scripts_path[kv.Key] = kv.Value;
            }
            registry.AddComponent(instanceEntity, scriptCopy);
        }

        RoomRulesComponent? templateRules = registry.GetComponent<RoomRulesComponent>(templateEntity);
        if (templateRules is not null)
        {
            registry.AddComponent(instanceEntity, new RoomRulesComponent
            {
                allowDrop = templateRules.allowDrop,
                allowPickup = templateRules.allowPickup,
                maxItemsOnGround = templateRules.maxItemsOnGround,
            });
        }

        roomIdToEntity[instanceId] = instanceEntity;

        return instanceEntity;
    }

    public EntityID GetRoomById(int roomId)
    {
        if (roomIdToEntity.TryGetValue(roomId, out EntityID cached))
        {
            return cached;
        }

        Registry? registry = ctx.registry;
        if (registry is not null)
        {
            foreach (EntityID entity in registry.view<RoomIdentityComponent>().ToArray())
            {
                RoomIdentityComponent? identity = registry.GetComponent<RoomIdentityComponent>(entity);
                if (identity is not null && identity.roomId == roomId)
                {
                    roomIdToEntity[roomId] = entity;
                    return entity;
                }
            }
        }

        return 0;
    }

    private EntityID CreateRoomInternal(JsonNode roomData, bool isInstance, int templateId)
    {
        Registry registry = ctx.registry!;
        EntityID roomEntity = registry.CreateEntity();
        int roomId = roomData.SafeValue("id", roomEntity);

        RoomIdentityComponent identity = new()
        {
            roomId = roomId,
            name = roomData.SafeValue("name", "Unnamed Room"),
            description = roomData.SafeValue("description", ""),
            regionId = roomData.SafeValue("regionId", ""),
            isInstance = isInstance,
            templateId = templateId,
            zoneId = roomData.SafeValue("zoneId", 0),
            zoneName = roomData.SafeValue("zoneName", ""),
        };

        registry.AddComponent(roomEntity, identity);

        int width = roomData.SafeValue("width", 0);
        int height = roomData.SafeValue("height", 0);

        if (width > 0 && height > 0)
        {
            RoomLayoutComponent layout = new()
            {
                width = width,
                height = height,
                terrainGrid = Enumerable.Repeat(-1, width * height).ToArray(),
            };

            if (roomData["layout"] is not null)
            {
                ParseLayout(layout, roomData["layout"]!, roomData);
            }

            registry.AddComponent(roomEntity, layout);
        }

        if (roomData["exits"] is JsonObject exitsData)
        {
            RoomExitsComponent exits = new();
            ParseExits(exits, exitsData);
            registry.AddComponent(roomEntity, exits);
        }

        bool hasSpawnX = roomData["spawn_x"].IsNumber();
        bool hasSpawnY = roomData["spawn_y"].IsNumber();
        if (hasSpawnX || hasSpawnY || roomData.Has("spawn"))
        {
            RoomSpawnComponent spawn = new()
            {
                spawnX = width > 0 ? width / 2 : 0,
                spawnY = height > 0 ? height / 2 : 0,
            };
            if (roomData["spawn"] is JsonObject spawnObj)
            {
                spawn.spawnX = spawnObj.SafeValue("x", spawn.spawnX);
                spawn.spawnY = spawnObj.SafeValue("y", spawn.spawnY);
            }
            if (hasSpawnX) spawn.spawnX = SafeJson.CoerceInt(roomData["spawn_x"]!);
            if (hasSpawnY) spawn.spawnY = SafeJson.CoerceInt(roomData["spawn_y"]!);
            registry.AddComponent(roomEntity, spawn);
        }
        else if (width > 0 && height > 0)
        {
            RoomSpawnComponent spawn = new()
            {
                spawnX = width / 2,
                spawnY = height / 2,
            };
            registry.AddComponent(roomEntity, spawn);
        }

        string pickScriptRef(string key)
        {
            if (roomData["scripts"] is JsonObject scripts && scripts[key] is JsonValue scriptValue
                && scriptValue.TryGetValue<string>(out string? script))
                return script;
            if (roomData[key] is JsonValue topValue && topValue.TryGetValue<string>(out string? top))
                return top;
            return "";
        }
        string onEnter = pickScriptRef("on_enter");
        string onExit = pickScriptRef("on_exit");
        string onPulse = pickScriptRef("on_pulse");
        if (onPulse.Length == 0) onPulse = pickScriptRef("pulse");
        if (onEnter.Length > 0 || onExit.Length > 0 || onPulse.Length > 0)
        {
            ScriptComponent scripts = new();
            if (onEnter.Length > 0) scripts.scripts_path["on_enter"] = onEnter;
            if (onExit.Length > 0) scripts.scripts_path["on_exit"] = onExit;
            if (onPulse.Length > 0) scripts.scripts_path["pulse"] = onPulse;
            registry.AddComponent(roomEntity, scripts);
        }

        if (roomData["meta"] is JsonObject metaNode)
        {
            JsonNode meta = metaNode.DeepClone();
            MetaRegistry.ApplyDefaults("room", meta);
            registry.AddComponent(roomEntity, new MetaComponent { meta = meta });
        }
        else if (roomData["scripts"] is JsonObject scriptsObject
                 && scriptsObject["meta"] is JsonObject scriptsMeta)
        {
            JsonNode meta = scriptsMeta.DeepClone();
            MetaRegistry.ApplyDefaults("room", meta);
            registry.AddComponent(roomEntity, new MetaComponent { meta = meta });
        }

        if (roomData["rules"] is JsonObject rules)
        {
            RoomRulesComponent rr = new()
            {
                allowDrop = rules.SafeValue("allowDrop", true),
                allowPickup = rules.SafeValue("allowPickup", true),
                maxItemsOnGround = rules.SafeValue("maxItemsOnGround", -1),
            };
            registry.AddComponent(roomEntity, rr);
        }

        roomIdToEntity[roomId] = roomEntity;

        return roomEntity;
    }

    private void ParseLayout(RoomLayoutComponent layout, JsonNode layoutData, JsonNode roomData)
    {
        if (layoutData is not JsonArray rows) return;

        Dictionary<char, int> localTerrainIds = new();
        if (roomData["floor_legend"] is JsonObject legend)
        {
            int nextId = 1;
            foreach (KeyValuePair<string, JsonNode?> entry in legend)
            {
                if (entry.Key.Length > 0)
                {
                    localTerrainIds[entry.Key[0]] = nextId++;
                    layout.localTerrain[entry.Key[0]] = localTerrainIds[entry.Key[0]];
                }
            }
        }

        int y = 0;
        foreach (JsonNode? row in rows)
        {
            if (row is not JsonValue rowValue || !rowValue.TryGetValue<string>(out string? line)) continue;
            int x = 0;

            foreach (char c in line)
            {
                if (x >= layout.width) break;

                int terrainId = -1;

                if (c == ' ')
                {
                    if (TerrainDefs.globalTerrain.ContainsKey('.'))
                    {
                        terrainId = '.';
                    }
                }
                else
                {
                    if (localTerrainIds.TryGetValue(c, out int localId))
                    {
                        terrainId = localId;
                    }
                    else if (TerrainDefs.globalTerrain.ContainsKey(c))
                    {
                        terrainId = c;
                    }
                    else if (TerrainDefs.globalTerrain.ContainsKey('.'))
                    {
                        terrainId = '.';
                    }
                }

                layout.SetTerrain(x, y, terrainId);
                x++;
            }

            y++;
            if (y >= layout.height) break;
        }
    }

    private void ParseExits(RoomExitsComponent exits, JsonObject exitsData)
    {
        foreach (KeyValuePair<string, JsonNode?> exitEntry in exitsData)
        {
            Direction dir = TextHelperFunctions.StringToDirection(exitEntry.Key);
            RoomExit exit = new()
            {
                direction = dir,
            };

            JsonNode exitValue = exitEntry.Value!;
            if (exitValue is JsonObject exitObject)
            {
                exit.targetRoomId = exitObject.SafeValue("target_room", -1);
                exit.destX = exitObject.SafeValue("dest_x", -1);
                exit.destY = exitObject.SafeValue("dest_y", -1);
                exit.isPortal = exitObject.SafeValue("is_portal", false);
                exit.isOneWay = exitObject.SafeValue("is_one_way", false);
                exit.portalName = exitObject.SafeValue("portal_name", "");
                exit.autoTrigger = exitObject.SafeValue("auto_trigger", true);
            }
            else if (exitValue.IsNumberInteger())
            {
                exit.targetRoomId = SafeJson.CoerceInt(exitValue);
                exit.destX = -1;
                exit.destY = -1;
                exit.isPortal = false;
                exit.isOneWay = false;
                exit.autoTrigger = true;
            }

            if (exit.targetRoomId >= 0)
            {
                exits.exits[dir] = exit;
            }
        }
    }
}
