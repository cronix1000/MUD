namespace MudServer.Utils;

public static class PlayerXP
{
    private const int KILLS_PER_LEVEL = 10;
    private const int MAX_BONUS_LEVEL_GAP = 5;
    private const double XP_PER_LEVEL_GAP = 0.05;
    private const double MIN_LEVEL_GAP_MULTIPLIER = 0.10;
    private const double REPEAT_KILL_DECAY = 0.95;
    private const double MIN_REPEAT_KILL_MULTIPLIER = 0.20;

    public const int MAX_LEVEL = 100;

    private static double LevelGapMultiplier(int playerLevel, int mobLevel)
    {
        int gap = Math.Min(mobLevel - playerLevel, MAX_BONUS_LEVEL_GAP);
        return Math.Max(MIN_LEVEL_GAP_MULTIPLIER, 1.0 + XP_PER_LEVEL_GAP * gap);
    }

    public static int XpToNextLevel(int level)
    {
        return 100 * level;
    }

    public static int KillReward(GameContext ctx, int playerID, int mobID, int priorKills)
    {
        LevelComponent? player = ctx.registry!.GetComponent<LevelComponent>(playerID);
        LevelComponent? mob = ctx.registry.GetComponent<LevelComponent>(mobID);
        if (player is null || mob is null)
            return 0;

        int effectiveMobLevel = Math.Min(mob.Level, player.Level + MAX_BONUS_LEVEL_GAP);
        int @base = XpToNextLevel(effectiveMobLevel) / KILLS_PER_LEVEL;

        MetaComponent? meta = ctx.registry.GetComponent<MetaComponent>(mobID);
        if (meta is not null)
        {
            int xpReward = meta.meta.SafeValue("xp_reward", 0);
            if (xpReward > 0)
                @base = xpReward;
        }

        double gap = LevelGapMultiplier(player.Level, mob.Level);
        double repeat = Math.Max(MIN_REPEAT_KILL_MULTIPLIER,
                                 Math.Pow(REPEAT_KILL_DECAY, priorKills));
        return (int)Math.Round(@base * gap * repeat, MidpointRounding.AwayFromZero);
    }

    public static void Grant(GameContext ctx, int playerID, int amount, string source)
    {
        if (amount <= 0)
            return;
        if (ctx.registry!.GetComponent<PlayerComponent>(playerID) is null)
            return;
        LevelComponent? level = ctx.registry.GetComponent<LevelComponent>(playerID);
        if (level is null)
            return;

        int startLevel = level.Level;
        level.Exp += amount;
        while (level.Level < MAX_LEVEL &&
               level.Exp >= XpToNextLevel(level.Level))
        {
            level.Exp -= XpToNextLevel(level.Level);
            ++level.Level;
        }
        int newLevel = level.Level;

        // Event handlers can run Lua that adds components, which may reallocate the
        // LevelComponent pool, so `level` must not be touched after publishing.
        XpGainEventData gainData = new(playerID, amount, source);
        EventContext gainEvent = new() { data = gainData };
        ctx.eventBus!.Publish(EventType.XpGain, gainEvent);

        if (newLevel == startLevel)
            return;

        ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(playerID);
        if (client is not null)
        {
            GameMessage msg = new();
            msg.type = "level_up";
            msg.consoleText = "&YYou have reached level " + newLevel + "!&X";
            msg.jsonData = new JsonObject { ["new_level"] = newLevel }.ToJsonString();
            client.QueueGameMessage(msg);
        }

        LevelUpEventData levelData = new(playerID, newLevel);
        EventContext levelEvent = new() { data = levelData };
        ctx.eventBus.Publish(EventType.LevelUp, levelEvent);
    }
}

public static class SkillXP
{
    private const int XP_KILL_BONUS = 50;

    public static void Grant(GameContext ctx, int playerID, int skillID, int amount)
    {
        SkillHolderComponent? holder = ctx.registry!.GetComponent<SkillHolderComponent>(playerID);
        if (holder is null)
            return;

        bool leveledUp = holder.AddXP(skillID, amount);
        if (leveledUp)
        {
            SkillDefinitionComponent? skillDef = ctx.registry.GetComponent<SkillDefinitionComponent>(skillID);
            string skillName = skillDef is not null ? skillDef.name : "skill";
            int newLevel = holder.GetMastery(skillID);

            ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(playerID);
            if (client is not null)
            {
                JsonObject jsonData = new() { ["skill"] = skillName, ["new_level"] = newLevel };

                GameMessage msg = new();
                msg.type = "skill_up";
                msg.consoleText = "&YYour " + skillName + " mastery increases to level " + newLevel + "!&X";
                msg.jsonData = jsonData.ToJsonString();
                client.QueueGameMessage(msg);
            }

            string skillKey = ctx.factories!.skills.GetSkillKey(skillID);
            SkillLevelUpEventData eventData = new(playerID, skillKey, newLevel);
            EventContext eventContext = new() { data = eventData };
            ctx.eventBus!.Publish(EventType.SkillLevelUp, eventContext);

            PowerCalculator.RecalculateDerivedStats(ctx.registry, playerID);
        }
    }

    public static void GrantKillBonus(GameContext ctx, int playerID, int skillID)
    {
        int effectiveSkill = skillID;
        if (effectiveSkill <= 0)
        {
            EquipmentComponent? equipment = ctx.registry!.GetComponent<EquipmentComponent>(playerID);
            if (equipment is not null && equipment.slots.TryGetValue(EquipmentSlot.MainArm, out int mainArmItem) && mainArmItem > 0)
            {
                ItemComponent? itemComp = ctx.registry.GetComponent<ItemComponent>(mainArmItem);
                if (itemComp is not null && itemComp.primarySkillId != -1)
                {
                    effectiveSkill = itemComp.primarySkillId;
                }
            }
        }
        if (effectiveSkill <= 0)
            return;
        Grant(ctx, playerID, effectiveSkill, XP_KILL_BONUS);
    }
}
