namespace MudServer.Commands;

public static class LookCommandHandler
{
    private static RoomIdentityComponent? FindRoom(Registry r, int roomId)
    {
        foreach (EntityID e in r.view<RoomIdentityComponent>())
        {
            RoomIdentityComponent? id = r.GetComponent<RoomIdentityComponent>(e);
            if (id is not null && id.roomId == roomId)
                return id;
        }
        return null;
    }

    private static EntityID FindRoomEntity(Registry r, int roomId)
    {
        foreach (EntityID e in r.view<RoomIdentityComponent>())
        {
            RoomIdentityComponent? id = r.GetComponent<RoomIdentityComponent>(e);
            if (id is not null && id.roomId == roomId)
                return e;
        }
        return 0;
    }

    private static string RenderExitsLine(Registry r, EntityID roomEntity)
    {
        RoomExitsComponent? exits = r.GetComponent<RoomExitsComponent>(roomEntity);
        if (exits is null || exits.exits.Count == 0)
            return "";
        Direction[] order =
        {
            Direction.North,
            Direction.South,
            Direction.East,
            Direction.West,
            Direction.Up,
            Direction.Down,
        };
        string @out = "Exits: ";
        bool first = true;
        foreach (Direction dir in order)
        {
            if (exits.HasExit(dir))
            {
                if (!first)
                    @out += ", ";
                @out += DirectionUtils.DirectionToString(dir);
                first = false;
            }
        }
        @out += "\r\n";
        return @out;
    }

    private static string LowerCopy(string s)
    {
        return TextHelperFunctions.ToLower(s);
    }

    private static void QueueText(GameContext ctx, ClientConnection client, string text)
    {
        EntityID pid = client.playerEntityID;
        ClientComponent? cli = ctx.registry!.GetComponent<ClientComponent>(pid);
        if (cli is null)
            return;
        GameMessage msg = new("look", text);
        cli.QueueGameMessage(msg);
    }

    // Handles "examine <terrain>": matches a single layout character or a
    // terrain name (case-insensitive) among the symbols used in this room.
    // Returns true when the query was a terrain tile and a reply was queued.
    private static bool TryExamineTerrain(
        GameContext ctx,
        ClientConnection client,
        PositionComponent pos,
        List<string> parameters
    )
    {
        if (ctx.worldManager is null)
            return false;
        RoomLayoutComponent? layout = ctx.worldManager.GetRoomLayout(pos.roomId);
        if (layout is null || layout.width <= 0 || layout.height <= 0 || parameters.Count == 0)
            return false;

        RoomIdentityComponent? room = FindRoom(ctx.registry!, pos.roomId);
        string? regionId = room is not null && room.regionId.Length > 0 ? room.regionId : null;

        string query = parameters[0];
        for (int i = 1; i < parameters.Count; ++i)
            query += " " + parameters[i];
        string lower = LowerCopy(query);

        TerrainDef? match = null;
        for (int y = 0; y < layout.height && match is null; ++y)
        {
            for (int x = 0; x < layout.width && match is null; ++x)
            {
                char c = (char)layout.GetTerrain(x, y);
                TerrainDef def = TerrainDefs.GetTerrainFor(c, regionId);
                if (query.Length == 1 && c == query[0])
                {
                    match = def;
                }
                else if (lower.Length > 0 && LowerCopy(def.name) == lower)
                {
                    match = def;
                }
            }
        }
        if (match is null)
            return false;

        string msg = match.color + match.symbol + "&w " + match.name + "\r\n";
        if (match.description.Length > 0)
            msg += match.description + "\r\n";
        msg += "&x(terrain";
        if (match.blocks_move)
            msg += ", blocks movement";
        if (match.blocks_sight)
            msg += ", blocks sight";
        if (match.move_cost > 1)
            msg += ", move cost " + match.move_cost;
        msg += ")&w\r\n";
        QueueText(ctx, client, TextHelperFunctions.Colorize(msg));
        return true;
    }

    private static void QueueGmcp(
        GameContext ctx,
        ClientConnection client,
        string module,
        string text,
        JsonNode data
    )
    {
        EntityID pid = client.playerEntityID;
        ClientComponent? cli = ctx.registry!.GetComponent<ClientComponent>(pid);
        if (cli is null)
            return;
        GameMessage msg = new();
        msg.type = module;
        msg.consoleText = text;
        msg.jsonData = data.ToJsonString();
        cli.QueueGameMessage(msg);
    }

    private static void QueueInspect(
        GameContext ctx,
        ClientConnection client,
        string module,
        string text,
        JsonNode data
    )
    {
        EntityID pid = client.playerEntityID;
        ClientComponent? cli = ctx.registry!.GetComponent<ClientComponent>(pid);
        if (cli is null)
            return;
        if (cli.isWebClient)
        {
            QueueGmcp(ctx, client, module, text, data);
        }
        else if (text.Length > 0)
        {
            cli.QueueGameMessage("look", text);
        }
    }

    private static bool IsAllDigits(string s)
    {
        if (s.Length == 0)
            return false;
        foreach (char c in s)
        {
            if (c < '0' || c > '9')
                return false;
        }
        return true;
    }

    private static string StripBrackets(string text)
    {
        string @out = "";
        int i = 0;
        while (i < text.Length)
        {
            if (i + 1 < text.Length && text[i] == '[' && text[i + 1] == '[')
            {
                int end = text.IndexOf("]]", i + 2, StringComparison.Ordinal);
                if (end >= 0)
                {
                    @out += text.Substring(i + 2, end - (i + 2));
                    i = end + 2;
                    continue;
                }
            }
            @out += text[i++];
        }
        return @out;
    }

    private static string RenderRoomDescription(Registry r, int roomId)
    {
        RoomIdentityComponent? room = FindRoom(r, roomId);
        if (room is null)
            return "";
        string @out = room.name + "\r\n";
        @out += StripBrackets(room.description) + "\r\n";
        @out += RenderExitsLine(r, FindRoomEntity(r, roomId));
        return @out;
    }

    private static string HealthSeverity(int hp, int maxHp)
    {
        if (maxHp <= 0)
            return "unscathed";
        float pct = (float)hp / (float)maxHp;
        if (pct > 0.75f)
            return "healthy";
        if (pct > 0.5f)
            return "slightly wounded";
        if (pct > 0.25f)
            return "wounded";
        return "near death";
    }

    private static string AppendStateLines(EntityID entity, Registry r)
    {
        string @out = "";
        ChestComponent? chest = r.GetComponent<ChestComponent>(entity);
        if (chest is not null)
        {
            if (chest.is_locked)
            {
                @out += "It is locked.\r\n";
            }
            else if (chest.is_open)
            {
                if (chest.uses_remaining > 0)
                {
                    @out += "It is open.\r\n";
                }
                else
                {
                    @out += "It has been emptied.\r\n";
                }
            }
            else
            {
                @out += "It is closed.\r\n";
            }
        }
        if (r.HasComponent<MobComponent>(entity))
        {
            StatComponent? stat = r.GetComponent<StatComponent>(entity);
            if (stat is not null && stat.MaxHealth > 0)
            {
                @out += "It looks " + HealthSeverity(stat.Health, stat.MaxHealth) + ".\r\n";
            }
        }
        return @out;
    }

    private static string RenderEntity(EntityID entity, Registry r)
    {
        NameComponent? name = r.GetComponent<NameComponent>(entity);
        DescriptionComponent? desc = r.GetComponent<DescriptionComponent>(entity);
        if (name is null)
            return "";
        if (desc is not null && desc.hidden)
            return "";

        Dictionary<string, string> tokens = new() { { "name", name.displayName } };
        InteractionMessage.ResolveResult? resolved = InteractionMessage.Resolve(
            r,
            entity,
            "look",
            tokens
        );
        if (resolved is not null)
        {
            string rOut = name.displayName + "\r\n";
            rOut += resolved.message + "\r\n";
            rOut += AppendStateLines(entity, r);
            return rOut;
        }

        string @out = name.displayName + "\r\n";
        if (desc is not null && desc.description.Length > 0)
        {
            @out += StripBrackets(desc.description) + "\r\n";
        }
        @out += AppendStateLines(entity, r);
        return @out;
    }

    private static string RenderBrief(EntityID entity, Registry r)
    {
        NameComponent? name = r.GetComponent<NameComponent>(entity);
        DescriptionComponent? desc = r.GetComponent<DescriptionComponent>(entity);
        if (name is null)
            return "";
        if (desc is not null && desc.hidden)
            return "";

        string @out = "  " + name.displayName + " — ";
        if (desc is not null && desc.description.Length > 0)
        {
            @out += StripBrackets(desc.description);
        }
        @out += "\r\n";
        return @out;
    }

    private sealed class InspectOutput
    {
        public string text = "";
        public JsonNode json = new JsonObject();
    }

    private static bool KnownStatKey(string k)
    {
        return k == "strength"
            || k == "dexterity"
            || k == "intelligence"
            || k == "wisdom"
            || k == "health"
            || k == "hp"
            || k == "max_hp"
            || k == "max_health"
            || k == "armour"
            || k == "armor"
            || k == "magicDefense"
            || k == "magic_defense"
            || k == "attackDamage"
            || k == "magicDamage"
            || k == "attackSpeed"
            || k == "mana"
            || k == "perception";
    }

    private static InspectOutput inspectItem(Registry r, EntityID entity)
    {
        InspectOutput @out = new();
        NameComponent? name = r.GetComponent<NameComponent>(entity);
        DescriptionComponent? desc = r.GetComponent<DescriptionComponent>(entity);
        ItemComponent? item = r.GetComponent<ItemComponent>(entity);
        WeaponComponent? weapon = r.GetComponent<WeaponComponent>(entity);
        ArmourComponent? armour = r.GetComponent<ArmourComponent>(entity);
        StatModifierComponent? mods = r.GetComponent<StatModifierComponent>(entity);

        if (name is null)
            return @out;
        if (desc is not null && desc.hidden)
            return @out;

        string txt = "You look closer at " + name.displayName + ".\r\n";
        if (desc is not null && desc.description.Length > 0)
        {
            txt += StripBrackets(desc.description) + "\r\n";
        }

        string kind = "item";
        JsonObject stats = new();

        if (weapon is not null)
        {
            kind = "weapon";
            txt +=
                "  Damage: "
                + weapon.minDamage
                + "-"
                + weapon.maxDamage
                + " "
                + weapon.damageType
                + "\r\n";
            stats["minDamage"] = weapon.minDamage;
            stats["maxDamage"] = weapon.maxDamage;
            stats["damageType"] = weapon.damageType;

            int strPct = (int)(weapon.strScaling * 100.0f);
            int dexPct = (int)(weapon.dexScaling * 100.0f);
            int intPct = (int)(weapon.intScaling * 100.0f);
            if (strPct != 0 || dexPct != 0 || intPct != 0)
            {
                txt += "  Scaling:";
                if (strPct != 0)
                {
                    txt += " str +" + strPct + "%";
                }
                if (dexPct != 0)
                {
                    txt += " dex +" + dexPct + "%";
                }
                if (intPct != 0)
                {
                    txt += " int +" + intPct + "%";
                }
                txt += "\r\n";
                stats["strScaling"] = weapon.strScaling;
                stats["dexScaling"] = weapon.dexScaling;
                stats["intScaling"] = weapon.intScaling;
            }

            if (weapon.alignmentScaling > 0.0f && weapon.alignmentType != "none")
            {
                txt +=
                    "  Alignment: "
                    + weapon.alignmentType
                    + " x"
                    + weapon.alignmentScaling
                    + "\r\n";
                stats["alignmentType"] = weapon.alignmentType;
                stats["alignmentScaling"] = weapon.alignmentScaling;
            }

            txt += "  Range: " + weapon.maxRange + "\r\n";
            txt += "  Base windup: " + weapon.baseWindup + "s\r\n";
            if (weapon.scalingStat.Length > 0)
            {
                int pct = (int)(weapon.scalingFactor * 100.0f);
                txt +=
                    "  Speed scales with: " + weapon.scalingStat + " (" + pct + "% per point)\r\n";
                stats["scalingStat"] = weapon.scalingStat;
                stats["scalingFactor"] = weapon.scalingFactor;
            }
            stats["baseWindup"] = weapon.baseWindup;
            stats["maxRange"] = weapon.maxRange;

            if (weapon.defaultSkillTemplate.Length > 0)
            {
                txt += "  Default skill: " + weapon.defaultSkillTemplate + "\r\n";
                stats["defaultSkillTemplate"] = weapon.defaultSkillTemplate;
            }
        }
        else if (armour is not null)
        {
            kind = "armour";
            txt += "  Defense: " + armour.defense + "\r\n";
            txt += "  Magic defense: " + armour.magicDefense + "\r\n";
            txt += "  Type: " + armour.type + "\r\n";
            if (item is not null && item.allowedSlots.Count > 0)
            {
                txt += "  Slots: ";
                for (int i = 0; i < item.allowedSlots.Count; ++i)
                {
                    if (i > 0)
                        txt += ", ";
                    txt += EquipmentSlotInfo.SlotToString(item.allowedSlots[i]);
                }
                txt += "\r\n";
                stats["slot"] = (int)item.allowedSlots[0];
                JsonArray allowedSlots = new();
                foreach (EquipmentSlot s in item.allowedSlots)
                {
                    allowedSlots.Add((int)s);
                }
                stats["allowedSlots"] = allowedSlots;
            }
            stats["defense"] = armour.defense;
            stats["magicDefense"] = armour.magicDefense;
            stats["type"] = armour.type;
        }

        if (item is not null)
        {
            txt += "  Weight: " + item.weight + "\r\n";
            txt += "  Value: " + item.value + "g\r\n";
            if (!item.is_gettable)
                txt += "  You cannot pick this up.\r\n";
            if (item.is_equippable)
                txt += "  Equippable.\r\n";
            if (item.primarySkillId >= 0)
            {
                txt += "  Grants skill #" + item.primarySkillId + "\r\n";
            }
            if (item.extraSkillIds.Count > 0)
            {
                txt += "  Extra skills:";
                foreach (int sid in item.extraSkillIds)
                {
                    txt += " #" + sid;
                }
                txt += "\r\n";
            }
            JsonArray extraSkillIdsAll = new();
            foreach (int sid in item.extraSkillIds)
            {
                extraSkillIdsAll.Add(sid);
            }
            stats["extraSkillIds"] = extraSkillIdsAll;
            stats["weight"] = item.weight;
            stats["value"] = item.value;
            stats["isGettable"] = item.is_gettable;
            stats["isEquippable"] = item.is_equippable;
            stats["primarySkillId"] = item.primarySkillId;
        }

        if (mods is not null)
        {
            string mline = "";
            bool any = false;
            foreach (KeyValuePair<string, int> pair in mods.modifiers)
            {
                if (!KnownStatKey(pair.Key))
                    continue;
                if (!any)
                {
                    mline += "  Modifiers:";
                    any = true;
                }
                mline += " " + pair.Key + " " + (pair.Value >= 0 ? "+" : "") + pair.Value;
                stats["mod_" + pair.Key] = pair.Value;
            }
            if (any)
            {
                txt += mline + "\r\n";
            }
        }

        @out.text = txt;
        JsonObject json = new()
        {
            ["kind"] = kind,
            ["id"] = (int)entity,
            ["name"] = name.displayName,
            ["stats"] = stats,
        };
        if (desc is not null)
            json["description"] = desc.description;
        @out.json = json;
        return @out;
    }

    private static InspectOutput inspectEnemy(Registry r, EntityID entity)
    {
        InspectOutput @out = new();
        NameComponent? name = r.GetComponent<NameComponent>(entity);
        DescriptionComponent? desc = r.GetComponent<DescriptionComponent>(entity);
        StatComponent? stat = r.GetComponent<StatComponent>(entity);
        if (name is null)
            return @out;
        if (desc is not null && desc.hidden)
            return @out;

        string txt = "You take a wary step and examine " + name.displayName + ".\r\n";
        if (desc is not null && desc.description.Length > 0)
        {
            txt += StripBrackets(desc.description) + "\r\n";
        }

        if (stat is not null && stat.MaxHealth > 0)
        {
            txt +=
                "  HP: "
                + stat.Health
                + "/"
                + stat.MaxHealth
                + " ("
                + HealthSeverity(stat.Health, stat.MaxHealth)
                + ")\r\n";
        }

        @out.text = txt;
        JsonObject json = new()
        {
            ["kind"] = "mob",
            ["id"] = (int)entity,
            ["name"] = name.displayName,
            ["hp"] = stat is not null ? stat.Health : 0,
            ["max_hp"] = stat is not null ? stat.MaxHealth : 0,
        };
        if (desc is not null)
            json["description"] = desc.description;
        @out.json = json;
        return @out;
    }

    private static InspectOutput RenderInspect(Registry r, EntityID entity)
    {
        if (r.HasComponent<MobComponent>(entity))
        {
            return inspectEnemy(r, entity);
        }
        if (
            r.GetComponent<WeaponComponent>(entity) is not null
            || r.GetComponent<ArmourComponent>(entity) is not null
            || r.GetComponent<ItemComponent>(entity) is not null
        )
        {
            return inspectItem(r, entity);
        }
        InspectOutput fallback = new();
        fallback.text = RenderEntity(entity, r);
        fallback.json = new JsonObject();
        return fallback;
    }

    public static void RegisterAll(CommandRegistry registry)
    {
        registry.RegisterWithAliases(
            "look",
            HandleLook,
            new List<string> { "l" },
            PermissionLevel.Player
        );
        registry.RegisterWithAliases(
            "examine",
            HandleExamine,
            new List<string> { "ex" },
            PermissionLevel.Player
        );
        registry.RegisterWithAliases(
            "inspect",
            HandleExamine,
            new List<string> { "i" },
            PermissionLevel.Player
        );
    }

    private static CommandResult HandleLook(
        ClientConnection client,
        List<string> parameters,
        GameContext ctx
    )
    {
        EntityID playerID = client.playerEntityID;
        PositionComponent? playerPos = ctx.registry!.GetComponent<PositionComponent>(playerID);
        if (playerPos is null)
        {
            return CommandResult.Failure("You are nowhere.");
        }

        string roomText = RenderRoomDescription(ctx.registry, playerPos.roomId);
        if (roomText.Length > 0)
            QueueText(ctx, client, roomText);

        if (parameters.Count == 0)
        {
            return CommandResult.Success();
        }

        if (parameters.Count == 1 && IsAllDigits(parameters[0]))
        {
            TargetingIntentComponent? intent = ctx.registry.GetComponent<TargetingIntentComponent>(
                playerID
            );
            if (
                intent is not null
                && intent.elapsedTime < intent.promptExpireTime
                && intent.candidates.Count > 0
            )
            {
                int idx = int.Parse(parameters[0]);
                if (idx >= 1 && idx <= intent.candidates.Count)
                {
                    EntityID chosen = intent.candidates[idx - 1];
                    ctx.registry.RemoveComponent<TargetingIntentComponent>(playerID);
                    string rendered = RenderEntity(chosen, ctx.registry);
                    if (rendered.Length > 0)
                        QueueText(ctx, client, rendered);
                    return CommandResult.Success();
                }
            }
        }

        if (parameters.Count == 1 && parameters[0] == "around")
        {
            List<EntityID> nearby = ctx.entityFind!.ScanInShape(
                playerPos.roomId,
                playerPos.x,
                playerPos.y,
                EntityResolver.ShapeAround()
            );
            string msg = "You see here:\r\n";
            foreach (EntityID e in nearby)
            {
                if (e == playerID)
                    continue;
                string line = RenderBrief(e, ctx.registry);
                if (line.Length > 0)
                    msg += line;
            }
            if (msg == "You see here:\r\n")
            {
                msg += "  (nothing of note nearby)\r\n";
            }
            QueueText(ctx, client, msg);
            return CommandResult.Success();
        }

        List<EntityID> hits = ctx.entityFind!.FindInRoom(playerPos.roomId, parameters);
        if (hits.Count == 0)
        {
            if (TryExamineTerrain(ctx, client, playerPos, parameters))
            {
                return CommandResult.Success();
            }
            return CommandResult.Failure("You don't see that here.");
        }
        if (hits.Count == 1)
        {
            EntityID target = hits[0];
            DescriptionComponent? desc = ctx.registry.GetComponent<DescriptionComponent>(target);
            if (desc is not null && desc.hidden)
            {
                return CommandResult.Failure("You don't see that here.");
            }
            string rendered = RenderEntity(target, ctx.registry);
            if (rendered.Length > 0)
                QueueText(ctx, client, rendered);
            return CommandResult.Success();
        }

        TargetingIntentComponent targetIntent = new()
        {
            sourceID = playerID,
            targetName = "",
            candidates = new List<int>(hits),
            queryTokens = new List<string>(parameters),
            roomId = playerPos.roomId,
            promptExpireTime = 30.0f,
            elapsedTime = 0.0f,
        };
        ctx.registry.RemoveComponent<TargetingIntentComponent>(playerID);
        ctx.registry.AddComponent(playerID, targetIntent);

        string msg2 = "Which one did you mean?\r\n";
        for (int i = 0; i < hits.Count; ++i)
        {
            NameComponent? name = ctx.registry.GetComponent<NameComponent>(hits[i]);
            msg2 +=
                "  "
                + (i + 1)
                + ". "
                + (name is not null ? name.displayName : "something")
                + "\r\n";
        }
        msg2 += "Pick 1-" + hits.Count + " or refine your search.\r\n";
        QueueText(ctx, client, msg2);
        return CommandResult.Success();
    }

    private static CommandResult HandleExamine(
        ClientConnection client,
        List<string> parameters,
        GameContext ctx
    )
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Examine what?");
        }

        EntityID playerID = client.playerEntityID;
        PositionComponent? playerPos = ctx.registry!.GetComponent<PositionComponent>(playerID);
        if (playerPos is null)
        {
            return CommandResult.Failure("You are nowhere.");
        }

        if (parameters.Count == 1 && IsAllDigits(parameters[0]))
        {
            TargetingIntentComponent? intent = ctx.registry.GetComponent<TargetingIntentComponent>(
                playerID
            );
            if (
                intent is not null
                && intent.elapsedTime < intent.promptExpireTime
                && intent.candidates.Count > 0
            )
            {
                int idx = int.Parse(parameters[0]);
                if (idx >= 1 && idx <= intent.candidates.Count)
                {
                    EntityID chosen = intent.candidates[idx - 1];
                    ctx.registry.RemoveComponent<TargetingIntentComponent>(playerID);
                    InspectOutput inspected = RenderInspect(ctx.registry, chosen);
                    QueueInspect(ctx, client, Gmcp.Entity_Inspect, inspected.text, inspected.json);
                    return CommandResult.Success();
                }
            }
        }

        List<EntityID> hits = ctx.entityFind!.FindInRoom(playerPos.roomId, parameters);
        if (hits.Count == 0)
        {
            if (TryExamineTerrain(ctx, client, playerPos, parameters))
            {
                return CommandResult.Success();
            }
            return CommandResult.Failure("You don't see that here.");
        }

        if (hits.Count == 1)
        {
            EntityID target = hits[0];
            DescriptionComponent? desc = ctx.registry.GetComponent<DescriptionComponent>(target);
            if (desc is not null && desc.hidden)
            {
                return CommandResult.Failure("You don't see that here.");
            }
            InspectOutput inspected = RenderInspect(ctx.registry, target);
            QueueInspect(ctx, client, Gmcp.Entity_Inspect, inspected.text, inspected.json);
            return CommandResult.Success();
        }

        TargetingIntentComponent intent2 = new()
        {
            sourceID = playerID,
            targetName = "",
            candidates = new List<int>(hits),
            queryTokens = new List<string>(parameters),
            roomId = playerPos.roomId,
            promptExpireTime = 30.0f,
            elapsedTime = 0.0f,
        };
        ctx.registry.RemoveComponent<TargetingIntentComponent>(playerID);
        ctx.registry.AddComponent(playerID, intent2);

        string msg = "Which one did you mean?\r\n";
        for (int i = 0; i < hits.Count; ++i)
        {
            NameComponent? name = ctx.registry.GetComponent<NameComponent>(hits[i]);
            msg +=
                "  "
                + (i + 1)
                + ". "
                + (name is not null ? name.displayName : "something")
                + "\r\n";
        }
        msg += "Pick 1-" + hits.Count + " or refine your search.\r\n";
        QueueText(ctx, client, msg);
        return CommandResult.Success();
    }
}
