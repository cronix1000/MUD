namespace MudServer.World;

public sealed class World
{
    private readonly HashSet<string> loadedRegions = new();
    private RoomFactory? roomFactory;

    public bool CheckIfRegionLoaded(string regionId)
    {
        return loadedRegions.Contains(regionId);
    }

    public RoomFactory GetRoomFactory(GameContext ctx)
    {
        roomFactory ??= new RoomFactory(ctx);
        return roomFactory;
    }

    public bool LoadRegion(string regionId, GameContext ctx)
    {
        if (CheckIfRegionLoaded(regionId))
        {
            return true;
        }

        roomFactory ??= new RoomFactory(ctx);

        // Prefer DB. Fall back to filesystem regions/ only if region does not exist in DB.
        if (ctx.db is not null && ctx.db.RegionExists(DEFAULT_WORLD_ID, regionId))
        {
            JsonObject floorSettings = new();
            ctx.db.LoadRegionFloorSettings(DEFAULT_WORLD_ID, regionId, floorSettings);

            // Load zones first; rooms in procedural zones will be skipped here and
            // generated lazily by ZoneEntrySystem on first player entry.
            HashSet<int> proceduralZoneIds = new();
            List<int> zoneIds = ctx.db.LoadZoneIds(DEFAULT_WORLD_ID, regionId);
            foreach (int zid in zoneIds)
            {
                JsonObject zData = new();
                if (!ctx.db.LoadZoneJson(DEFAULT_WORLD_ID, regionId, zid, zData))
                {
                    Console.Error.WriteLine($"World::LoadRegion: failed to load zone {zid} for region {regionId}");
                    continue;
                }
                if (zData.SafeValue("isInstanceSource", false))
                {
                    proceduralZoneIds.Add(zid);
                }
                EntityID zEnt = ctx.registry!.CreateEntity();
                ZoneIdentityComponent zc = new()
                {
                    regionId = zData.SafeValue("regionId", regionId),
                    zoneId = zid,
                    name = zData.SafeValue("name", ""),
                    description = zData.SafeValue("description", ""),
                    rules = zData["rules_json"] is JsonObject rulesJson
                        ? rulesJson.DeepClone()
                        : zData["rules"] is JsonObject rules ? rules.DeepClone() : null,
                    zoneScriptRef = zData.SafeValue("zone_script_ref", ""),
                    isInstanceSource = zData.SafeValue("isInstanceSource", false),
                };
                ctx.registry.AddComponent(zEnt, zc);
            }

            List<int> roomIds = ctx.db.LoadRoomIds(DEFAULT_WORLD_ID, regionId);
            foreach (int roomId in roomIds)
            {
                JsonObject rData = new();
                if (!ctx.db.LoadRoomJson(DEFAULT_WORLD_ID, regionId, roomId, rData))
                {
                    Console.Error.WriteLine($"World::LoadRegion: failed to load room {roomId} for region {regionId}");
                    continue;
                }
                int rzid = rData.SafeValue("zoneId", 0);
                if (rzid != 0 && proceduralZoneIds.Contains(rzid))
                {
                    continue;
                }
                LoadRoomFromJson(rData, floorSettings, ctx);
            }

            loadedRegions.Add(regionId);
            return true;
        }

        Console.Error.WriteLine($"World::LoadRegion: region '{regionId}' not found in database. The legacy on-disk regions/<id>/*.json fallback has been removed; create the region, rooms, and spawns in MudAdmin instead.");
        return false;
    }

    public bool LoadRoomFromJson(JsonNode rData, JsonNode floorSettings, GameContext ctx)
    {
        int id = rData.SafeValue("id", -1);
        if (id < 0)
        {
            Console.Error.WriteLine("World::LoadRoomFromJson: missing valid id");
            return false;
        }

        roomFactory ??= new RoomFactory(ctx);

        EntityID roomEntity = roomFactory.CreateRoom(rData);
        if (roomEntity == 0)
        {
            Console.Error.WriteLine($"World::LoadRoomFromJson: Failed to create room id={id}");
            return false;
        }

        if (rData["spawns"] is not null && rData["spawn_legend"] is not null)
        {
            int logicalRoomId = rData.SafeValue("id", roomEntity);
            ParseSpawns(rData, logicalRoomId, floorSettings, ctx);
        }

        return true;
    }

    public void ParseSpawns(JsonNode rData, int roomID, JsonNode floorSettings, GameContext ctx)
    {
        JsonNode legend = rData["spawn_legend"]!;
        int y = 0;

        foreach (JsonNode? lineNode in (JsonArray)rData["spawns"]!)
        {
            string line = SafeJson.AsString(lineNode) ?? "";
            int x = 0;
            foreach (char ch in line)
            {
                string symbol = ch.ToString();
                if (symbol == "." || symbol == " " || legend[symbol] is null)
                {
                    x++; continue;
                }

                JsonNode spawnInfo = legend[symbol]!;
                string type = SafeJson.AsString(spawnInfo["type"]) ?? "";
                string templateID = SafeJson.AsString(spawnInfo["id"]) ?? "";

                Console.Out.WriteLine($"[Spawn] Attempting to spawn {type} with template '{templateID}' at ({x},{y}) in room {roomID}");

                JsonObject finalOverrides = new();

                if (floorSettings["overrides"] is JsonObject overrides
                    && overrides[type] is JsonArray globalOverrides)
                {
                    foreach (JsonNode? globalOver in globalOverrides)
                    {
                        if (globalOver is JsonObject globalObject
                            && globalOver["id"] is JsonValue idValue
                            && idValue.TryGetValue<string>(out string? overId)
                            && overId == templateID)
                        {
                            JsonMerge.MergeInto(finalOverrides, globalObject);
                        }
                    }
                }

                if (spawnInfo["overrides"] is JsonObject spawnOverrides)
                {
                    JsonMerge.MergeInto(finalOverrides, spawnOverrides);
                }

                if (type == "mob")
                {
                    float respawnTime = spawnInfo.SafeValue("respawn_time", 30.0f);
                    bool shouldRespawn = spawnInfo.SafeValue("respawn", true);

                    int mobId = ctx.factories!.mobs.CreateMob(templateID, finalOverrides, x, y, roomID);

                    if (mobId != -1 && shouldRespawn)
                    {
                        EntityID spawnPointId = ctx.registry!.CreateEntity();
                        RespawnComponent spawnComp = new()
                        {
                            templateId = templateID,
                            respawnTimer = respawnTime,
                            spawnX = x,
                            spawnY = y,
                            spawnRoomId = roomID,
                            currentEntityId = mobId,
                            hasLivingMob = true,
                        };
                        ctx.registry.AddComponent(spawnPointId, spawnComp);
                    }
                }
                else if (type == "item")
                {
                    ctx.factories!.items.CreateItem(templateID, finalOverrides, x, y, roomID);
                }
                else if (type == "interactable" || type == "resource")
                {
                    ctx.factories!.interactables.CreateInteractable(templateID, finalOverrides, x, y, roomID);
                }
                else if (type == "npc")
                {
                    ctx.factories!.mobs.CreateMob(templateID, finalOverrides, x, y, roomID);
                }
                x++;
            }
            y++;
        }
    }

    public EntityID GetRoomEntity(int roomId)
    {
        if (roomFactory is null) return 0;
        return roomFactory.GetRoomById(roomId);
    }

    private const string DEFAULT_WORLD_ID = "default";
}
