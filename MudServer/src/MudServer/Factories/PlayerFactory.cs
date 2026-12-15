namespace MudServer.Factories;

public sealed class PlayerFactory
{
    private GameContext ctx;

    public PlayerFactory(GameContext g)
    {
        ctx = g;
    }

    public EntityID LoadPlayer(string username, ClientConnection? connection)
    {
        PlayerData data = new();

        // 1. Check if they exist in DB
        if (!ctx.db!.PlayerExists(username))
        {
            Console.WriteLine($"[Factory] Error on name {username}");
            return -1;
        }

        // 2. Load the data (whether just created or old)
        if (!ctx.db.LoadPlayer(username, data))
        {
            return -1;
        }

        // 3. Create ECS Entity
        EntityID player = ctx.registry!.CreateEntity();

        // 4. Attach Components (Hydration)
        ctx.registry.AddComponent(player, new ClientComponent { client = connection });
        ctx.registry.AddComponent(player, new PlayerComponent { accountID = data.id, Name = username });
        ctx.registry.AddComponent(player, new NameComponent(username));

        // Stats from DB
        JsonNode? s = data.data;
        StatComponent stats = new();

        JsonNode? statsJson = s?["stats"];

        // Extract all stat values with defaults
        stats.Health = statsJson.SafeValue("hp", 100);
        stats.MaxHealth = statsJson.SafeValue("max_hp", 100);
        stats.Strength = statsJson.SafeValue("str", 10);
        stats.Dexterity = statsJson.SafeValue("dex", 10);
        stats.Intelligence = statsJson.SafeValue("int", 10);
        stats.Wisdom = statsJson.SafeValue("wis", 10);
        stats.AttackDamage = statsJson.SafeValue("atk", 5);
        stats.attackSpeed = (int)statsJson.SafeValue("atkspd", 1.0f);
        stats.Mana = statsJson.SafeValue("mana", 50);
        stats.MaxMana = statsJson.SafeValue("max_mana", 50);
        ctx.registry.AddComponent(player, stats);

        BaseStatComponent baseStats = new();
        baseStats.Health = stats.Health;
        baseStats.MaxHealth = stats.MaxHealth;
        baseStats.Armour = 0;
        baseStats.MagicDefense = 0;
        baseStats.Mana = stats.Mana;
        baseStats.MaxMana = stats.MaxMana;
        baseStats.Strength = stats.Strength;
        baseStats.Intelligence = stats.Intelligence;
        baseStats.Dexterity = stats.Dexterity;
        baseStats.AttackDamage = stats.AttackDamage;
        baseStats.MagicDamage = 0;
        baseStats.damageType = stats.DamageType;
        ctx.registry.AddComponent(player, baseStats);

        // Player variables (addon data) from DB
        PlayerVariablesComponent playerVars = new();
        if (s.Has("variables"))
        {
            JsonNode? varsJson = s!["variables"];
            if (varsJson?["intVars"] is JsonObject intVars)
            {
                foreach (KeyValuePair<string, JsonNode?> pair in intVars)
                {
                    playerVars.intVars[pair.Key] = SafeJson.CoerceInt(pair.Value!);
                }
            }
            if (varsJson?["stringVars"] is JsonObject stringVars)
            {
                foreach (KeyValuePair<string, JsonNode?> pair in stringVars)
                {
                    playerVars.stringVars[pair.Key] = SafeJson.AsString(pair.Value) ?? "";
                }
            }
        }

        playerVars.intVars["gold"] = data.gold;
        playerVars.intVars["bank_balance"] = data.bankBalance;
        if (data.classId.Length > 0) playerVars.stringVars["class_id"] = data.classId;
        if (data.raceId.Length > 0) playerVars.stringVars["race_id"] = data.raceId;

        // Level and XP stay stored in variables.intVars; LevelComponent owns them at
        // runtime and SavePlayer writes them back under the same keys.
        LevelComponent playerLevel = new();
        playerLevel.Level = playerVars.intVars.ContainsKey("level") ? playerVars.intVars["level"] : 1;
        playerLevel.Exp = playerVars.intVars.ContainsKey("xp") ? playerVars.intVars["xp"] : 0;
        playerLevel.Level = Math.Clamp(playerLevel.Level, 1, MudServer.Utils.PlayerXP.MAX_LEVEL);
        playerVars.intVars.Remove("level");
        playerVars.intVars.Remove("xp");
        ctx.registry.AddComponent(player, playerLevel);

        ctx.registry.AddComponent(player, playerVars);

        // Add Player Permissions
        byte level = (byte)data.permission;

        ctx.registry.AddComponent(player, new PermissionComponent(level));

        string regionToLoad = data.region.Length == 0 ? "floor1" : data.region;
        if (!ctx.worldManager!.world.LoadRegion(regionToLoad, ctx))
        {
            Console.Error.WriteLine($"[PlayerFactory] Failed to load region '{regionToLoad}' for {username}; the world folder might be missing.");
        }

        PositionComponent pos = new() { x = 0, y = 0, roomId = 0 };
        int roomToUse = data.room_id > 0 ? data.room_id : 1;
        if (!ctx.worldManager.PutPlayerInRoom(roomToUse, pos))
        {
            Console.Error.WriteLine($"[PlayerFactory] Unable to place {username} in room {roomToUse}; defaulting to room 1.");
            if (!ctx.worldManager.PutPlayerInRoom(1, pos))
            {
                Console.Error.WriteLine($"[PlayerFactory] Still could not place {username}; dropping at origin.");
            }
        }
        ctx.registry.AddComponent(player, pos);
        ctx.registry.AddComponent(player, new RegionComponent { region = data.region });
        ctx.registry.AddComponent(player, new VisualComponent { symbol = "@", color = "&r" });
        ctx.registry.AddComponent(player, new InventoryComponent());
        ctx.registry.AddComponent(player, new EquipmentComponent());

        // Initialize skills system for the player
        SkillHolderComponent skillHolder = new();
        if (s?["skills"] is JsonObject skillsJson)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in skillsJson)
            {
                int skillEntity = ctx.factories!.skills.GetSkillID(pair.Key);
                if (skillEntity == -1) continue;
                SkillProgress progress = new();
                progress.level = pair.Value.SafeValue("level", 1);
                progress.xp = pair.Value.SafeValue("xp", 0);
                progress.uses = pair.Value.SafeValue("uses", 0);
                skillHolder.skills[skillEntity] = progress;
            }
        }
        ctx.registry.AddComponent(player, skillHolder);

        MonsterKillTrackerComponent killTracker = new();
        if (s?["monster_kills"] is JsonObject killsJson)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in killsJson)
            {
                if (pair.Value is null || !SafeJson.IsNumber(pair.Value)) continue;
                killTracker.monsterKillTracker[pair.Key] = SafeJson.CoerceInt(pair.Value);
            }
        }
        ctx.registry.AddComponent(player, killTracker);

        // 5. Hydrate Inventory
        InventoryComponent? inv = ctx.registry.GetComponent<InventoryComponent>(player);
        EquipmentComponent? equip = ctx.registry.GetComponent<EquipmentComponent>(player);
        foreach (SavedItemData itemData in data.items)
        {
            EntityID item = ctx.factories!.items.CreateItem(itemData.templateId, null);
            // Apply saved state (equipped, durability, etc)
            if (itemData.state.SafeValue("equipped", false))
            {
                EquipmentSlot slot = EquipmentSlot.Default;
                int rawSlot = itemData.state.SafeValue("slot", (int)EquipmentSlot.Default);
                if (rawSlot >= 0 && rawSlot <= (int)EquipmentSlot.Default)
                {
                    slot = (EquipmentSlot)rawSlot;
                }
                if (slot == EquipmentSlot.Default && itemData.state.Has("slot_string"))
                {
                    slot = EquipmentSlotInfo.ParseSlotString(itemData.state!["slot_string"]!.GetValue<string>());
                }
                if (slot == EquipmentSlot.Default)
                {
                    inv!.items.Add(item);
                }
                else
                {
                    equip!.slots[slot] = item;
                }
            }
            else
            {
                inv!.items.Add(item);
            }
        }

        // send event that player logged in
        PowerCalculator.RecalculateDerivedStats(ctx.registry, player);

        PlayerLoggedInData ectx = new(player, username, data.permission);
        EventContext event_data = new() { data = ectx };
        ctx.eventBus!.Publish(EventType.PlayerJoined, event_data);

        return player;
    }
}
