using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace MudServer.Database;

public sealed class PostgresDatabase : IDatabase
{
    private NpgsqlConnection? conn;

    private int entitiesSourceCache = -1;

    public void Dispose()
    {
        Disconnect();
    }

    private bool UseEntitiesSource()
    {
        if (entitiesSourceCache < 0)
        {
            string? env = Environment.GetEnvironmentVariable("MUD_WORLD_SOURCE");
            entitiesSourceCache = 1;
            Console.Out.WriteLine($"[Postgres] World source: entities (MUD_WORLD_SOURCE={(string.IsNullOrEmpty(env) ? "<unset>" : env)})");
        }
        return entitiesSourceCache == 1;
    }

    public bool Connect(string connectionString)
    {
        string? source = Environment.GetEnvironmentVariable("MUD_WORLD_SOURCE");
        if (!string.IsNullOrEmpty(source) && source != "entities")
        {
            Console.Error.WriteLine($"[Postgres] FATAL: MUD_WORLD_SOURCE={source} is not supported by this server. The legacy world_* tables only exist in databases predating migration 30; remove the variable (or set it to 'entities') and restart.");
            return false;
        }

        try
        {
            conn = new NpgsqlConnection(ToNpgsqlConnectionString(connectionString));
            conn.Open();
            NpgsqlCommand set = conn.CreateCommand();
            set.CommandText = "SET search_path TO world, players, _meta, public";
            set.ExecuteNonQuery();

            string searchPath = "";
            try
            {
                NpgsqlCommand show = conn.CreateCommand();
                show.CommandText = "SHOW search_path";
                searchPath = Convert.ToString(show.ExecuteScalar() ?? "") ?? "";
            }
            catch
            {
            }
            Console.Out.WriteLine($"[Postgres] Connected (search_path={searchPath})");
            return true;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] Connect failed: {e.Message}");
            conn = null;
            return false;
        }
    }

    public void Disconnect()
    {
        conn?.Dispose();
        conn = null;
    }

    // MUD_DATABASE_URL is a libpq-style URL (postgresql://user:pass@host:port/db?k=v).
    // Npgsql wants a keyword=value connection string, so translate here; the
    // environment contract stays identical to the C++ server and MudAdmin.
    private static string ToNpgsqlConnectionString(string url)
    {
        if (!url.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
            && !url.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase))
        {
            return url;
        }

        Uri uri = new(url);
        StringBuilder builder = new();
        void Append(string keyword, string? value)
        {
            if (string.IsNullOrEmpty(value)) return;
            string escaped = value.Contains(';') || value.Contains('\'') || value.Contains(' ')
                ? "'" + value.Replace("'", "''") + "'"
                : value;
            builder.Append(builder.Length > 0 ? ";" : "").Append(keyword).Append('=').Append(escaped);
        }

        Append("Host", uri.Host);
        Append("Port", uri.Port > 0 ? uri.Port.ToString() : null);
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            int colon = uri.UserInfo.IndexOf(':');
            if (colon >= 0)
            {
                Append("Username", Uri.UnescapeDataString(uri.UserInfo[..colon]));
                Append("Password", Uri.UnescapeDataString(uri.UserInfo[(colon + 1)..]));
            }
            else
            {
                Append("Username", Uri.UnescapeDataString(uri.UserInfo));
            }
        }
        Append("Database", uri.AbsolutePath.Length > 1 ? Uri.UnescapeDataString(uri.AbsolutePath[1..]) : null);
        if (!string.IsNullOrEmpty(uri.Query))
        {
            foreach (string pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int equals = pair.IndexOf('=');
                if (equals > 0)
                {
                    Append(Uri.UnescapeDataString(pair[..equals]), Uri.UnescapeDataString(pair[(equals + 1)..]));
                }
            }
        }
        return builder.ToString();
    }

    public void BeginTransaction()
    {
        // single-connection server; transactions are only used by legacy
        // inventory persistence, which the document model does not write.
    }

    public void EndTransaction()
    {
    }

    private NpgsqlCommand Command(string sql, params object[] args)
    {
        NpgsqlCommand cmd = conn!.CreateCommand();
        cmd.CommandText = sql;
        foreach (object arg in args)
        {
            cmd.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
        }
        return cmd;
    }

    // ============================================================================
    // Player persistence
    // ============================================================================

    public bool SavePlayer(int playerEnt, GameContext ctx)
    {
        Registry? registry = ctx.registry;
        if (registry is null || conn is null) return false;
        StatComponent? stats = registry.GetComponent<StatComponent>(playerEnt);
        PositionComponent? pos = registry.GetComponent<PositionComponent>(playerEnt);
        PlayerComponent? playerComp = registry.GetComponent<PlayerComponent>(playerEnt);
        BodyComponent? body = registry.GetComponent<BodyComponent>(playerEnt);
        RegionComponent? region = registry.GetComponent<RegionComponent>(playerEnt);

        if (stats is null || pos is null || playerComp is null)
            return false;

        JsonObject playerData = new();
        JsonObject statsObj = new()
        {
            ["hp"] = stats.Health,
            ["max_hp"] = stats.MaxHealth,
            ["str"] = stats.Strength,
            ["dex"] = stats.Dexterity,
            ["int"] = stats.Intelligence,
            ["wis"] = stats.Wisdom,
            ["atk"] = stats.AttackDamage,
            ["atkspd"] = stats.attackSpeed,
            ["mana"] = stats.Mana,
            ["max_mana"] = stats.MaxMana,
        };
        playerData["stats"] = statsObj;

        if (body is not null)
        {
            JsonArray bodyMods = new();
            foreach (KeyValuePair<BodyPartSlot, BodyPart> mutation in body.activeMutations)
            {
                bodyMods.Add(new JsonObject
                {
                    ["slot"] = (int)mutation.Key,
                    ["id"] = mutation.Value.name,
                });
            }
            playerData["body_mods"] = bodyMods;
        }

        PlayerVariablesComponent? vars = registry.GetComponent<PlayerVariablesComponent>(playerEnt);
        LevelComponent? levelComp = registry.GetComponent<LevelComponent>(playerEnt);
        if (vars is not null)
        {
            JsonObject intVars = new();
            foreach (KeyValuePair<string, int> kv in vars.intVars)
            {
                intVars[kv.Key] = kv.Value;
            }
            if (levelComp is not null)
            {
                intVars["level"] = levelComp.Level;
                intVars["xp"] = levelComp.Exp;
            }
            JsonObject stringVars = new();
            foreach (KeyValuePair<string, string> kv in vars.stringVars)
            {
                stringVars[kv.Key] = kv.Value;
            }
            playerData["variables"] = new JsonObject
            {
                ["intVars"] = intVars,
                ["stringVars"] = stringVars,
            };
        }

        SkillHolderComponent? skillHolder = registry.GetComponent<SkillHolderComponent>(playerEnt);
        if (skillHolder is not null && ctx.factories is not null)
        {
            JsonObject skillsObj = new();
            foreach (KeyValuePair<int, SkillProgress> skill in skillHolder.skills)
            {
                string key = ctx.factories.skills.GetSkillKey(skill.Key);
                if (key.Length == 0)
                    continue;
                skillsObj[key] = new JsonObject
                {
                    ["level"] = skill.Value.level,
                    ["xp"] = skill.Value.xp,
                    ["uses"] = skill.Value.uses,
                };
            }
            playerData["skills"] = skillsObj;
        }

        MonsterKillTrackerComponent? killTracker = registry.GetComponent<MonsterKillTrackerComponent>(playerEnt);
        if (killTracker is not null)
        {
            JsonObject monsterKills = new();
            foreach (KeyValuePair<string, int> kv in killTracker.monsterKillTracker)
            {
                monsterKills[kv.Key] = kv.Value;
            }
            playerData["monster_kills"] = monsterKills;
        }

        int gold = 0;
        int bank = 0;
        if (vars is not null)
        {
            gold = vars.intVars.TryGetValue("gold", out int g) ? g : 0;
            bank = vars.intVars.TryGetValue("bank_balance", out int b) ? b : 0;
        }

        if (conn is null)
            return false;
        try
        {
            string dataStr = playerData.ToJsonString();

            JsonObject stateDoc = (JsonObject)playerData.DeepClone();
            JsonArray invArr = new();
            InventoryComponent? invComp = registry.GetComponent<InventoryComponent>(playerEnt);
            if (invComp is not null)
            {
                foreach (int id in invComp.items)
                {
                    ItemComponent? item = registry.GetComponent<ItemComponent>(id);
                    if (item is null)
                        continue;
                    invArr.Add(new JsonObject
                    {
                        ["template_id"] = item.templateName,
                        ["equipped"] = false,
                        ["slot"] = -1,
                    });
                }
            }
            EquipmentComponent? equipComp = registry.GetComponent<EquipmentComponent>(playerEnt);
            if (equipComp is not null)
            {
                foreach (KeyValuePair<EquipmentSlot, int> slotPair in equipComp.slots)
                {
                    ItemComponent? item = registry.GetComponent<ItemComponent>(slotPair.Value);
                    if (item is null)
                        continue;
                    int slotID = (int)slotPair.Key;
                    JsonObject entry = new()
                    {
                        ["template_id"] = item.templateName,
                        ["equipped"] = true,
                        ["slot"] = slotID,
                    };
                    if (slotID >= 0 && slotID <= (int)EquipmentSlot.Default)
                    {
                        entry["slot_string"] = EquipmentSlotInfo.SlotToString(slotPair.Key);
                    }
                    invArr.Add(entry);
                }
            }
            stateDoc["inventory"] = invArr;

            NpgsqlTransaction tx = conn.BeginTransaction();
            NpgsqlCommand cmd = Command(
                "UPDATE player_players " +
                "SET state = $1::jsonb, data = $2::jsonb, room_id = $3, region_id = $4, gold = $5, bank_balance = $6 " +
                "WHERE id = $7",
                stateDoc.ToJsonString(), dataStr, pos.roomId, region?.region ?? "", gold, bank, playerComp.accountID);
            cmd.ExecuteNonQuery();
            tx.Commit();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] SavePlayer failed: {e.Message}");
            return false;
        }

        return true;
    }

    public int CreatePlayerRow(string name, string passwordHash, string salt)
    {
        if (conn is null)
            return -1;
        JsonObject defaultData = new();
        defaultData["stats"] = new JsonObject
        {
            ["hp"] = 100,
            ["max_hp"] = 100,
            ["str"] = 10,
            ["dex"] = 10,
            ["int"] = 10,
            ["wis"] = 10,
            ["atk"] = 5,
            ["atkspd"] = 1.0,
            ["mana"] = 50,
        };
        string dataStr = defaultData.ToJsonString();

        try
        {
            NpgsqlTransaction tx = conn.BeginTransaction();
            NpgsqlCommand cmd = Command(
                "INSERT INTO player_players " +
                "(permission, region_id, name, password_hash, salt, room_id, data, state) " +
                "VALUES ($1, $2, $3, $4, $5, $6, $7::jsonb, $7::jsonb) " +
                "RETURNING id",
                50, "floor1", name, passwordHash, salt, 1, dataStr);
            object? result = cmd.ExecuteScalar();
            tx.Commit();
            if (result is null)
                return -1;
            return Convert.ToInt32(result);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] CreatePlayerRow failed: {e.Message}");
            return -1;
        }
    }

    public bool LoadPlayer(string name, PlayerData outData)
    {
        if (conn is null)
            return false;
        try
        {
            NpgsqlTransaction tx = conn.BeginTransaction();
            NpgsqlCommand cmd = Command(
                "SELECT id, region_id, room_id, permission, data, state, gold, bank_balance, " +
                "       class_id, race_id, level " +
                "FROM player_players WHERE name = $1",
                name);
            using NpgsqlDataReader reader = cmd.ExecuteReader();
            if (!reader.Read())
            {
                tx.Commit();
                return false;
            }

            outData.id = reader.GetInt32(reader.GetOrdinal("id"));
            outData.region = reader.GetString(reader.GetOrdinal("region_id"));
            outData.room_id = reader.GetInt32(reader.GetOrdinal("room_id"));
            outData.permission = reader.GetInt32(reader.GetOrdinal("permission"));
            outData.name = name;
            outData.gold = reader.GetInt32(reader.GetOrdinal("gold"));
            outData.bankBalance = reader.GetInt32(reader.GetOrdinal("bank_balance"));
            if (!reader.IsDBNull(reader.GetOrdinal("class_id")))
                outData.classId = reader.GetString(reader.GetOrdinal("class_id"));
            if (!reader.IsDBNull(reader.GetOrdinal("race_id")))
                outData.raceId = reader.GetString(reader.GetOrdinal("race_id"));
            outData.level = reader.GetInt32(reader.GetOrdinal("level"));
            int accountId = outData.id;
            string dataText = reader.IsDBNull(reader.GetOrdinal("data")) ? "" : reader.GetString(reader.GetOrdinal("data"));
            string stateText = reader.IsDBNull(reader.GetOrdinal("state")) ? "" : reader.GetString(reader.GetOrdinal("state"));
            reader.Close();

            bool haveStateDoc = false;
            if (UseEntitiesSource() && stateText.Length > 0)
            {
                if (stateText.Length > 0 && stateText != "{}")
                {
                    try
                    {
                        JsonNode stateDoc = JsonNode.Parse(stateText)!;
                        if (stateDoc is JsonObject stateObject
                            && stateObject["inventory"] is JsonArray inventory)
                        {
                            foreach (JsonNode? entryNode in inventory)
                            {
                                if (entryNode is not JsonObject entry)
                                    continue;
                                SavedItemData item = new();
                                item.templateId = entry.SafeValue("template_id", "");
                                JsonObject state = (JsonObject)entry.DeepClone();
                                state.Remove("template_id");
                                item.state = state;
                                outData.items.Add(item);
                            }
                            stateObject.Remove("inventory");
                        }
                        outData.data = stateDoc;
                        haveStateDoc = true;
                    }
                    catch (Exception e)
                    {
                        Console.Error.WriteLine($"[Postgres] LoadPlayer: bad state for '{name}', falling back to data: {e.Message}");
                    }
                }
            }
            if (!haveStateDoc)
            {
                outData.data = JsonNode.Parse(dataText.Length > 0 ? dataText : "{}");

                NpgsqlCommand items = Command(
                    "SELECT template_id, item_state FROM player_items WHERE owner_id = $1",
                    accountId);
                using NpgsqlDataReader itemReader = items.ExecuteReader();
                while (itemReader.Read())
                {
                    SavedItemData item = new();
                    item.templateId = itemReader.GetString(0);
                    item.state = JsonNode.Parse(itemReader.GetString(1));
                    outData.items.Add(item);
                }
            }
            tx.Commit();
            return true;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] LoadPlayer failed: {e.Message}");
            return false;
        }
    }

    public bool PlayerExists(string name)
    {
        if (conn is null)
            return false;
        try
        {
            NpgsqlCommand cmd = Command("SELECT 1 FROM player_players WHERE name = $1", name);
            object? result = cmd.ExecuteScalar();
            return result is not null;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] PlayerExists failed: {e.Message}");
            return false;
        }
    }

    public bool UpdatePassword(string name, string passwordHash, string salt)
    {
        if (conn is null)
            return false;
        try
        {
            NpgsqlCommand cmd = Command(
                "UPDATE player_players SET password_hash = $1, salt = $2 WHERE name = $3",
                passwordHash, salt, name);
            return cmd.ExecuteNonQuery() > 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] UpdatePassword failed: {e.Message}");
            return false;
        }
    }

    public bool VerifyPassword(string name, string password)
    {
        if (conn is null)
            return false;
        try
        {
            NpgsqlCommand cmd = Command(
                "SELECT password_hash, salt FROM player_players WHERE name = $1",
                name);
            using NpgsqlDataReader reader = cmd.ExecuteReader();
            if (!reader.Read())
                return false;

            string storedHash = reader.GetString(0);
            string salt = reader.GetString(1);
            reader.Close();

            string combined = password + salt;
            string computedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(combined))).ToLowerInvariant();
            return computedHash == storedHash;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] VerifyPassword failed: {e.Message}");
            return false;
        }
    }

    // ============================================================================
    // Document model (world.entities)
    // ============================================================================

    public static JsonNode MergeDocs(JsonNode? @base, JsonNode? overlay)
    {
        return JsonMerge.MergeDocs(@base, overlay);
    }

    public JsonObject LoadEntityDocs(string entityType)
    {
        JsonObject @out = new();
        if (conn is null)
            return @out;
        try
        {
            List<(string id, JsonNode doc, string parent, bool hasParent)> recs = new();
            SortedDictionary<string, int> byId = new();

            NpgsqlCommand cmd = Command(
                "SELECT entity_id, doc::text AS doc_text, parent_id FROM world.entities WHERE entity_type = $1",
                entityType);
            using NpgsqlDataReader reader = cmd.ExecuteReader();
            int index = 0;
            while (reader.Read())
            {
                string id = reader.GetString(0);
                JsonNode doc;
                try
                {
                    doc = JsonNode.Parse(reader.GetString(1))!;
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"[Postgres] LoadEntityDocs('{entityType}'): bad doc for '{id}': {e.Message}");
                    continue;
                }
                bool hasParent = !reader.IsDBNull(2);
                string parent = hasParent ? reader.GetString(2) : "";
                byId[id] = index;
                recs.Add((id, doc, parent, hasParent));
                index++;
            }
            reader.Close();

            foreach ((string id, JsonNode doc, string parent, bool hasParent) in recs)
            {
                List<string> chain = new();
                HashSet<string> seen = new();
                string cur = id;
                while (true)
                {
                    if (!byId.TryGetValue(cur, out int recIndex))
                        break;
                    chain.Add(cur);
                    if (!recs[recIndex].hasParent)
                        break;
                    cur = recs[recIndex].parent;
                    if (!seen.Add(cur))
                        break;
                }
                JsonNode merged = new JsonObject();
                for (int i = chain.Count - 1; i >= 0; i--)
                {
                    merged = MergeDocs(merged, recs[byId[chain[i]]].doc);
                }
                JsonMerge.StripNulls(merged);
                @out[id] = merged;
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] LoadEntityDocs('{entityType}') failed: {e.Message}");
        }
        return @out;
    }

    // ============================================================================
    // World loading
    // ============================================================================

    public bool LoadTerrain()
    {
        if (conn is null)
            return false;

        try
        {
            JsonObject terrains = LoadEntityDocs("terrain");
            int count = 0;
            foreach (KeyValuePair<string, JsonNode?> entry in terrains)
            {
                JsonNode doc = entry.Value!;
                string symTxt = doc.SafeValue("symbol", entry.Key);
                if (symTxt.Length == 0)
                    continue;
                char symbol = symTxt[0];
                TerrainDef def = new(symbol,
                    doc.SafeValue("name", "Unknown"),
                    doc.SafeValue("color", "white"),
                    doc.SafeValue("description", ""),
                    doc.SafeValue("blocks_move", false),
                    doc.SafeValue("blocks_sight", false),
                    doc.SafeValue("move_cost", 1));
                def.bg_color = doc.SafeValue("bg_color", "");
                TerrainDefs.globalTerrain[symbol] = def;
                count++;
            }
            Console.Out.WriteLine($"[Postgres] Loaded {count} terrain symbols from entities.");

            JsonObject regions = LoadEntityDocs("region");
            int regionCount = 0;
            int tileCount = 0;
            foreach (KeyValuePair<string, JsonNode?> entry in regions)
            {
                string regionId = entry.Key;
                if (entry.Value!["floor_palette"] is not JsonArray palette)
                    continue;
                foreach (JsonNode? tile in palette)
                {
                    if (tile is not JsonObject)
                        continue;
                    string symTxt = tile.SafeValue("symbol", "");
                    if (symTxt.Length == 0)
                        continue;
                    char symbol = symTxt[0];
                    TerrainDef def = new(symbol,
                        tile.SafeValue("name", "Unknown"),
                        tile.SafeValue("color", "&w"),
                        tile.SafeValue("description", ""),
                        tile.SafeValue("blocks_move", 0) != 0,
                        tile.SafeValue("blocks_sight", 0) != 0,
                        tile.SafeValue("move_cost", 1));
                    def.bg_color = tile.SafeValue("bg_color", "");
                    if (!TerrainDefs.regionTerrain.TryGetValue(regionId, out SortedDictionary<char, TerrainDef>? paletteMap))
                    {
                        paletteMap = new SortedDictionary<char, TerrainDef>();
                        TerrainDefs.regionTerrain[regionId] = paletteMap;
                    }
                    paletteMap[symbol] = def;
                    tileCount++;
                }
                regionCount++;
            }
            Console.Out.WriteLine($"[Postgres] Loaded region palettes from entities: {regionCount} region(s), {tileCount} tile(s).");
            return true;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] LoadTerrain (entities) failed: {e.Message}");
            return false;
        }
    }

    public JsonNode LoadItems(string worldId)
    {
        JsonObject @out = new();
        if (conn is null)
            return @out;
        @out = LoadEntityDocs("item");
        Console.Out.WriteLine($"[Postgres] Loaded {@out.Count} items from entities.");
        return @out;
    }

    public JsonNode LoadMobs(string worldId)
    {
        JsonObject @out = new();
        if (conn is null)
            return @out;
        @out = LoadEntityDocs("mob");
        Console.Out.WriteLine($"[Postgres] Loaded {@out.Count} mobs from entities.");
        return @out;
    }

    public JsonNode LoadInteractables(string worldId)
    {
        JsonObject @out = new();
        if (conn is null)
            return @out;
        @out = LoadEntityDocs("interactable");
        Console.Out.WriteLine($"[Postgres] Loaded {@out.Count} interactables from entities.");
        JsonObject resources = LoadEntityDocs("resource");
        foreach (KeyValuePair<string, JsonNode?> item in resources)
        {
            JsonNode doc = item.Value!.DeepClone();
            if (doc["components"] is not JsonObject components)
            {
                doc["components"] = new JsonObject();
                components = (JsonObject)doc["components"]!;
            }
            if (components["resource"] is not JsonObject resComp)
            {
                components["resource"] = new JsonObject();
                resComp = (JsonObject)components["resource"]!;
            }
            foreach (string key in new[] { "health", "respawn_time", "rarity", "loot_drop", "yield_rolls" })
            {
                if (doc.Has(key) && resComp[key] is null)
                {
                    resComp[key] = doc[key]!.DeepClone();
                }
            }
            @out[item.Key] = doc;
        }
        if (resources.Count > 0)
        {
            Console.Out.WriteLine($"[Postgres] Loaded {resources.Count} resources from entities.");
        }
        return @out;
    }

    public JsonNode LoadSkills(string worldId)
    {
        JsonObject @out = new();
        if (conn is null)
            return @out;
        JsonObject categories = LoadEntityDocs("skill_category");
        JsonObject skills = LoadEntityDocs("skill");
        @out["skill_categories"] = categories;
        @out["skills"] = skills;
        Console.Out.WriteLine($"[Postgres] Loaded {categories.Count} skill categories and {skills.Count} skills from entities.");
        return @out;
    }

    public JsonNode LoadLootTables(string worldId)
    {
        JsonObject @out = new();
        if (conn is null)
            return @out;
        JsonObject docs = LoadEntityDocs("loot_table");
        foreach (KeyValuePair<string, JsonNode?> entry in docs)
        {
            @out[entry.Key] = entry.Value!["entries"] is JsonArray entries ? entries.DeepClone() : new JsonArray();
        }
        Console.Out.WriteLine($"[Postgres] Loaded {@out.Count} loot tables from entities.");
        return @out;
    }

    public JsonNode LoadDialogues(string worldId)
    {
        JsonObject @out = new();
        if (conn is null)
            return @out;
        @out = LoadEntityDocs("dialogue");
        Console.Out.WriteLine($"[Postgres] Loaded {@out.Count} dialogue entries from entities.");
        return @out;
    }

    public JsonNode LoadRecipes(string worldId)
    {
        JsonObject @out = new();
        if (conn is null)
            return @out;
        @out = LoadEntityDocs("recipe");
        Console.Out.WriteLine($"[Postgres] Loaded {@out.Count} recipes from entities.");
        return @out;
    }

    public JsonNode LoadFactions(string worldId)
    {
        JsonObject @out = new();
        if (conn is null)
            return @out;
        JsonObject factions = LoadEntityDocs("faction");
        @out["factions"] = factions;
        Console.Out.WriteLine($"[Postgres] Loaded {factions.Count} factions from entities.");
        return @out;
    }

    public JsonNode LoadShopKeepers(string worldId)
    {
        JsonObject @out = new();
        if (conn is null)
            return @out;
        JsonObject keepers = LoadEntityDocs("shop");
        @out["shops"] = keepers;
        Console.Out.WriteLine($"[Postgres] Loaded {keepers.Count} shop keepers from entities.");
        return @out;
    }

    public (int version, string note)? LoadWorldVersion()
    {
        if (conn is null)
            return null;
        try
        {
            NpgsqlCommand cmd = Command(
                "SELECT version, COALESCE(note, '') FROM _meta._releases ORDER BY id DESC LIMIT 1");
            using NpgsqlDataReader reader = cmd.ExecuteReader();
            if (reader.Read())
                return (reader.GetInt32(0), reader.GetString(1));
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] LoadWorldVersion failed: {e.Message}");
        }
        return null;
    }

    public int GetFactionStanding(int playerID, string factionId)
    {
        if (conn is null)
            return 0;
        try
        {
            NpgsqlCommand cmd = Command(
                "SELECT standing FROM players.player_faction_standing WHERE player_id = $1 AND faction_id = $2",
                playerID, factionId);
            object? result = cmd.ExecuteScalar();
            return result is null ? 0 : Convert.ToInt32(result);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] GetFactionStanding failed: {e.Message}");
            return 0;
        }
    }

    public bool SetFactionStanding(int playerID, string factionId, int value)
    {
        if (conn is null)
            return false;
        try
        {
            NpgsqlCommand cmd = Command(
                "INSERT INTO players.player_faction_standing " +
                "(player_id, faction_id, standing, updated_at) VALUES ($1, $2, $3, $4) " +
                "ON CONFLICT (player_id, faction_id) DO UPDATE SET standing = $3, updated_at = $4",
                playerID, factionId, value, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            cmd.ExecuteNonQuery();
            return true;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] SetFactionStanding failed: {e.Message}");
            return false;
        }
    }

    // ============================================================================
    // Region / room loading
    // ============================================================================

    public bool RegionExists(string worldId, string regionId)
    {
        if (conn is null)
        {
            Console.Error.WriteLine("[Postgres] RegionExists: conn is null");
            return false;
        }
        try
        {
            NpgsqlCommand cmd = Command(
                "SELECT 1 FROM world.entities WHERE entity_type = 'region' AND entity_id = $1 LIMIT 1",
                regionId);
            object? result = cmd.ExecuteScalar();
            return result is not null;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] RegionExists failed: {e.Message}");
            return false;
        }
    }

    public bool LoadRegionFloorSettings(string worldId, string regionId, JsonNode outSettings)
    {
        if (outSettings is not JsonObject outObject)
            return false;
        if (conn is null)
            return false;
        try
        {
            NpgsqlCommand cmd = Command(
                "SELECT (doc->'floor_settings')::text AS fs FROM world.entities " +
                "WHERE entity_type = 'region' AND entity_id = $1",
                regionId);
            object? result = cmd.ExecuteScalar();
            if (result is string raw && raw.Length > 0)
            {
                try
                {
                    JsonNode parsed = JsonNode.Parse(raw)!;
                    JsonMerge.StripNulls(parsed);
                    foreach (KeyValuePair<string, JsonNode?> entry in (JsonObject)parsed)
                    {
                        outObject[entry.Key] = entry.Value?.DeepClone();
                    }
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"[Postgres] floor_settings parse error for region {regionId}: {e.Message}");
                    return false;
                }
            }
            return true;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] LoadRegionFloorSettings failed: {e.Message}");
            return false;
        }
    }

    public List<int> LoadZoneIds(string worldId, string regionId)
    {
        List<int> ids = new();
        if (conn is null)
            return ids;
        try
        {
            NpgsqlCommand cmd = Command(
                "SELECT (doc->>'zone_id')::int AS z FROM world.entities " +
                "WHERE entity_type = 'zone' AND doc->>'region_id' = $1 ORDER BY z",
                regionId);
            using NpgsqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                ids.Add(reader.GetInt32(0));
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] LoadZoneIds failed: {e.Message}");
        }
        return ids;
    }

    public bool LoadZoneJson(string worldId, string regionId, int zoneId, JsonNode outZone)
    {
        if (outZone is not JsonObject outObject)
            return false;
        if (conn is null)
            return false;
        try
        {
            NpgsqlCommand cmd = Command(
                "SELECT doc::text AS doc_text FROM world.entities " +
                "WHERE entity_type = 'zone' AND doc->>'region_id' = $1 AND (doc->>'zone_id')::int = $2",
                regionId, zoneId);
            object? result = cmd.ExecuteScalar();
            if (result is not string docText)
                return false;
            JsonNode parsed = JsonNode.Parse(docText)!;
            JsonMerge.StripNulls(parsed);
            if (parsed is not JsonObject parsedObject)
                return false;
            foreach (KeyValuePair<string, JsonNode?> entry in parsedObject)
            {
                outObject[entry.Key] = entry.Value?.DeepClone();
            }
            outObject["regionId"] = regionId;
            outObject["zoneId"] = zoneId;
            string ref_ = outObject["zone_script_ref"] is JsonValue v && v.TryGetValue<string>(out string? s) ? s : "";
            outObject["isInstanceSource"] = ref_.Length > 0;
            return true;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] LoadZoneJson failed: {e.Message}");
            return false;
        }
    }

    public List<int> LoadRoomIds(string worldId, string regionId)
    {
        List<int> ids = new();
        if (conn is null)
            return ids;
        try
        {
            NpgsqlCommand cmd = Command(
                "SELECT (doc->>'room_id')::int AS rid FROM world.entities " +
                "WHERE entity_type = 'room' AND doc->>'region_id' = $1 ORDER BY rid",
                regionId);
            using NpgsqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                ids.Add(reader.GetInt32(0));
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] LoadRoomIds failed: {e.Message}");
        }
        return ids;
    }

    public bool LoadRoomJson(string worldId, string regionId, int roomId, JsonNode outRoom)
    {
        if (outRoom is not JsonObject outObject)
            return false;
        if (conn is null)
            return false;
        try
        {
            NpgsqlCommand cmd = Command(
                "SELECT doc::text AS doc_text FROM world.entities " +
                "WHERE entity_type = 'room' AND doc->>'region_id' = $1 AND (doc->>'room_id')::int = $2",
                regionId, roomId);
            object? result = cmd.ExecuteScalar();
            if (result is not string docText)
                return false;
            JsonNode doc;
            try
            {
                doc = JsonNode.Parse(docText)!;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[Postgres] LoadRoomJson: bad doc for {regionId}::{roomId}: {e.Message}");
                return false;
            }

            JsonObject docObject = (JsonObject)doc;
            foreach (KeyValuePair<string, JsonNode?> entry in docObject)
            {
                outObject[entry.Key] = entry.Value?.DeepClone();
            }
            JsonMerge.StripNulls(outObject);
            outObject["id"] = roomId;
            outObject["regionId"] = regionId;

            int roomZoneId = doc["zone_id"].IsNumberInteger() ? SafeJson.CoerceInt(doc["zone_id"]!) : 0;
            string roomZoneName = "";
            if (roomZoneId > 0)
            {
                NpgsqlCommand zoneCmd = Command(
                    "SELECT doc->>'name' AS zname FROM world.entities " +
                    "WHERE entity_type = 'zone' AND doc->>'region_id' = $1 AND (doc->>'zone_id')::int = $2",
                    regionId, roomZoneId);
                object? zoneName = zoneCmd.ExecuteScalar();
                if (zoneName is string name)
                {
                    roomZoneName = name;
                }
            }
            outObject["zoneId"] = roomZoneId;
            outObject["zoneName"] = roomZoneName;

            if (doc["spawns"] is JsonArray spawnDocs && spawnDocs.Count > 0)
            {
                List<(int x, int y, string type, string tmpl, JsonNode? ov, float respawnTime, bool respawning)> spawns = new();
                foreach (JsonNode? s in spawnDocs)
                {
                    if (s is not JsonObject)
                        continue;
                    spawns.Add((
                        s.SafeValue("x", 0),
                        s.SafeValue("y", 0),
                        s.SafeValue("type", ""),
                        s.SafeValue("template_id", ""),
                        s["override"] is JsonObject ? s["override"]!.DeepClone() : new JsonObject(),
                        s.SafeValue("respawn_time", 30.0f),
                        s.SafeValue("is_respawning", true)));
                }
                int w = doc.SafeValue("width", 0);
                int h = doc.SafeValue("height", 0);
                if (w > 0 && h > 0 && spawns.Count > 0)
                {
                    char[][] grid = new char[h][];
                    for (int row = 0; row < h; row++)
                    {
                        grid[row] = new string('.', w).ToCharArray();
                    }
                    JsonObject legend = new();
                    SortedDictionary<string, char> keyToChar = new();
                    const string alphabet = "gmOXCsnrpqtuvwzyabcdefhijkABCDEFGHIJKLMNPQRSTUVWXYZ";
                    int alphaIdx = 0;
                    foreach (var rec in spawns)
                    {
                        string key = $"{rec.type}:{rec.tmpl}";
                        if (!keyToChar.ContainsKey(key))
                        {
                            keyToChar[key] = alphaIdx < alphabet.Length ? alphabet[alphaIdx++] : '?';
                        }
                        char ch = keyToChar[key];
                        if (rec.x >= 0 && rec.x < w && rec.y >= 0 && rec.y < h)
                        {
                            grid[rec.y][rec.x] = ch;
                        }
                        else
                        {
                            Console.Error.WriteLine($"[Postgres] LoadRoomJson: spawn '{rec.type}:{rec.tmpl}' in room {regionId}::{roomId} is outside the {w}x{h} grid at ({rec.x},{rec.y}) and was dropped");
                        }
                    }
                    foreach (KeyValuePair<string, char> kv in keyToChar)
                    {
                        foreach (var rec in spawns)
                        {
                            string key = $"{rec.type}:{rec.tmpl}";
                            if (key == kv.Key)
                            {
                                JsonObject entry = new()
                                {
                                    ["type"] = rec.type,
                                    ["id"] = rec.tmpl,
                                    ["respawn_time"] = (double)rec.respawnTime,
                                    ["respawn"] = rec.respawning,
                                };
                                if (rec.ov is JsonObject ov && ov.Count > 0)
                                    entry["overrides"] = ov.DeepClone();
                                legend[kv.Value.ToString()] = entry;
                                break;
                            }
                        }
                    }
                    JsonArray spawnRows = new();
                    for (int row = 0; row < h; row++)
                    {
                        spawnRows.Add(new string(grid[row]));
                    }
                    outObject["spawns"] = spawnRows;
                    outObject["spawn_legend"] = legend;
                }
            }
            return true;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Postgres] LoadRoomJson failed: {e.Message}");
            return false;
        }
    }
}
