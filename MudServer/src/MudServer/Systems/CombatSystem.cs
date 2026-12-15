namespace MudServer.Systems;

public sealed class CombatSystem
{
    private static readonly Random rng = new();

    public GameContext ctx;

    public CombatSystem(GameContext g)
    {
        ctx = g;
    }

    public void run()
    {
        List<EntityID> removeComp = new();
        double now = ctx.time!.globalTime;

        List<EntityID> combatants = ctx.registry!.view<CombatIntentComponent>();
        foreach (EntityID sourceID in combatants)
        {
            CombatIntentComponent? intent = ctx.registry.GetComponent<CombatIntentComponent>(sourceID);
            if (intent is null)
                continue;

            List<CombatIntentComponent> queued = intent.queuedOneShots;
            intent.queuedOneShots = new List<CombatIntentComponent>();
            foreach (CombatIntentComponent oneShot in queued)
            {
                ProcessCombatIntent(sourceID, oneShot);
            }

            intent = ctx.registry.GetComponent<CombatIntentComponent>(sourceID);
            if (intent is null)
                continue;

            if (intent.nextFireTime > now)
                continue;

            if (!intent.attackOnce && intent.actionType == "attack")
            {
                MobAttackRoll roll = MobAttackBuilder.BuildAttack(ctx.registry, sourceID, intent.targetID);
                if (roll.valid)
                {
                    intent.magnitude = roll.multiplier;
                    intent.dataString = roll.verb;
                    intent.damageType = roll.damageType;
                }
            }

            CombatIntentComponent snapshot = intent.Clone();
            ProcessCombatIntent(sourceID, snapshot);

            if (ShouldRenew(snapshot))
            {
                intent = ctx.registry.GetComponent<CombatIntentComponent>(sourceID);
                if (intent is not null)
                {
                    intent.nextFireTime = now + PowerCalculator.AttackInterval(ctx.registry, sourceID);
                }
            }
            else
            {
                removeComp.Add(sourceID);
            }
        }
        foreach (EntityID id in removeComp)
        {
            ctx.registry.RemoveComponent<CombatIntentComponent>(id);
        }
    }

    private bool ShouldRenew(CombatIntentComponent intent)
    {
        if (intent.attackOnce || intent.actionType != "attack")
            return false;
        if (intent.targetID <= 0)
            return false;

        StatComponent? targetStats = ctx.registry!.GetComponent<StatComponent>(intent.targetID);
        if (targetStats is null || targetStats.Health <= 0)
            return false;

        PositionComponent? sourcePos = ctx.registry.GetComponent<PositionComponent>(intent.sourceID);
        PositionComponent? targetPos = ctx.registry.GetComponent<PositionComponent>(intent.targetID);
        if (sourcePos is null || targetPos is null || sourcePos.roomId != targetPos.roomId)
            return false;

        return true;
    }

    private float RollCritChance(int sourceID)
    {
        StatComponent? stats = ctx.registry!.GetComponent<StatComponent>(sourceID);
        if (stats is null)
            return 0.0f;

        float @base = 0.05f;
        MobAttackComponent? mobAttack = ctx.registry.GetComponent<MobAttackComponent>(sourceID);
        if (mobAttack is not null)
            @base = mobAttack.criticalChance;

        return Math.Min(0.25f, @base + stats.Dexterity * 0.001f);
    }

    private static bool IsMagicDamage(string damageType)
    {
        string[] magicTypes =
        {
            "Heat", "Dissolution", "Seperation", "Conjunction",
            "Death", "Distillation", "Creation"
        };
        return magicTypes.Contains(damageType);
    }

    public void DealSpellDamage(int sourceID, int targetID, float multiplier, string damageType, string attackVerb = "casts", int skillID = -1)
    {
        ProcessAttack(sourceID, targetID, multiplier, damageType, attackVerb, false, skillID);
    }

    private void ProcessCombatIntent(int sourceID, CombatIntentComponent intent)
    {
        // Route to appropriate handler based on action type
        bool forcedCritical = false;
        foreach (string tag in intent.addedTags)
        {
            if (tag == "critical")
            {
                forcedCritical = true;
                break;
            }
        }
        ProcessAttack(sourceID, intent.targetID, intent.magnitude, intent.damageType,
                      intent.dataString, forcedCritical, intent.skillID);
    }

    private void ProcessAttack(int sourceID, int targetID, float multiplier,
                               string damageType, string attackVerb,
                               bool forceCritical = false, int skillID = -1)
    {
        StatComponent? targetStats = ctx.registry!.GetComponent<StatComponent>(targetID);
        if (targetStats is null || targetStats.Health <= 0)
            return;

        StatComponent? sourceStats = ctx.registry.GetComponent<StatComponent>(sourceID);
        if (sourceStats is null)
            return;

        bool magic = IsMagicDamage(damageType);
        int @base = magic ? sourceStats.MagicPower : sourceStats.Power;
        int mitigation = magic ? targetStats.MagicDefense : targetStats.Armour;

        bool isCritical = forceCritical;
        if (!isCritical)
        {
            isCritical = (float)rng.NextDouble() < RollCritChance(sourceID);
        }

        float raw = @base * multiplier * (float)(0.9 + rng.NextDouble() * 0.2);
        if (isCritical)
            raw *= 1.5f;

        int finalDamage = Math.Max(1, (int)Math.Round(raw, MidpointRounding.AwayFromZero) - mitigation);

        // Apply damage
        targetStats.Health = Math.Max(0, targetStats.Health - finalDamage);
        if (!ctx.registry.HasComponent<VitalsChangedComponent>(targetID))
        {
            ctx.registry.AddComponent<VitalsChangedComponent>(targetID);
        }

        string critPrefix = isCritical ? "CRITICAL! " : "";
        string damageColor = isCritical ? "&y" : "&r"; // Yellow for crit, red for normal

        ClientComponent? sourceClient = ctx.registry.GetComponent<ClientComponent>(sourceID);
        if (sourceClient is not null)
        {
            NameComponent? targetName = ctx.registry.GetComponent<NameComponent>(targetID);
            string targetNameStr = targetName is not null ? targetName.displayName : "target";

            JsonObject jsonData = new()
            {
                ["action"] = "attack",
                ["damage"] = finalDamage,
                ["damage_type"] = damageType,
                ["target"] = targetNameStr,
                ["target_current_hp"] = targetStats.Health,
                ["target_max_hp"] = targetStats.MaxHealth,
                ["is_critical"] = isCritical
            };

            GameMessage msg = new();
            msg.type = "combat_hit";
            msg.consoleText = critPrefix + "You " + attackVerb + " " + targetNameStr +
                              " for " + damageColor + finalDamage +
                              "&w " + damageType + " damage!";
            msg.jsonData = jsonData.ToJsonString();
            sourceClient.QueueGameMessage(msg);
        }

        ClientComponent? targetClient = ctx.registry.GetComponent<ClientComponent>(targetID);
        if (targetClient is not null)
        {
            NameComponent? sourceName = ctx.registry.GetComponent<NameComponent>(sourceID);
            string sourceNameStr = sourceName is not null ? sourceName.displayName : "someone";

            JsonObject jsonData = new()
            {
                ["action"] = "attacked",
                ["damage"] = finalDamage,
                ["damage_type"] = damageType,
                ["source"] = sourceNameStr,
                ["current_hp"] = targetStats.Health,
                ["max_hp"] = targetStats.MaxHealth,
                ["is_critical"] = isCritical
            };

            GameMessage msg = new();
            msg.type = "combat_hit";
            msg.consoleText = critPrefix + sourceNameStr + " " + attackVerb +
                              " you for " + damageColor + finalDamage +
                              "&w" + damageType + " damage!";
            msg.jsonData = jsonData.ToJsonString();
            targetClient.QueueGameMessage(msg);
        }

        if (targetStats.Health <= 0)
        {
            HandleDeath(sourceID, targetID, skillID, finalDamage);
        }

        // Fire combat event for other systems
        CombatEventData ectx = new(sourceID, targetID);
        EventContext data = new() { data = ectx };
        ctx.eventBus!.Publish(EventType.CombatHit, data);
    }

    private void HandleDeath(int sourceID, int targetID, int skillID, int finalDamage)
    {
        // Resources are harvested, not slain: claim in place, render depleted and
        // let RespawnSystem restore them. No DeadTag — the entity stays in the world.
        if (ctx.registry!.HasComponent<ResourceComponent>(targetID))
        {
            ResourceClaimedComponent claimed = new();
            claimed.claimerId = sourceID;
            ctx.registry.AddComponent(targetID, claimed);

            VisualStateComponent? vstate = ctx.registry.GetComponent<VisualStateComponent>(targetID);
            if (vstate is not null)
            {
                vstate.state = 1;
                ctx.registry.AddComponent<VisualStateChangedComponent>(targetID, new VisualStateChangedComponent());
            }

            ClientComponent? sourceClient = ctx.registry.GetComponent<ClientComponent>(sourceID);
            if (sourceClient is not null)
            {
                NameComponent? targetName = ctx.registry.GetComponent<NameComponent>(targetID);
                string targetNameStr = targetName is not null ? targetName.displayName : "resource";

                GameMessage breakMsg = new();
                breakMsg.type = "resource_depleted";
                breakMsg.consoleText = "&YYou break the " + targetNameStr + " apart!&X";
                breakMsg.jsonData = new JsonObject { ["resource"] = targetNameStr, ["skill_id"] = skillID }.ToJsonString();
                sourceClient.QueueGameMessage(breakMsg);
            }
            return;
        }

        ClientComponent? targetClient = ctx.registry.GetComponent<ClientComponent>(targetID);
        if (targetClient is not null)
        {
            NameComponent? sourceName = ctx.registry.GetComponent<NameComponent>(sourceID);
            string sourceNameStr = sourceName is not null ? sourceName.displayName : "someone";

            JsonObject defeatData = new()
            {
                ["defeated_by"] = sourceNameStr,
                ["final_damage"] = finalDamage
            };

            GameMessage defeatMsg = new();
            defeatMsg.type = "player_defeat";
            defeatMsg.consoleText = "&RYou have been defeated!&X";
            defeatMsg.jsonData = defeatData.ToJsonString();
            targetClient.QueueGameMessage(defeatMsg);
        }

        MobComponent? mobComp = ctx.registry.GetComponent<MobComponent>(targetID);
        if (mobComp is not null)
        {
            // This is a mob that died - add DeadTag for RespawnSystem to handle
            ctx.registry.AddComponent(targetID, new DeadTag());

            ClientComponent? sourceClient = ctx.registry.GetComponent<ClientComponent>(sourceID);
            if (sourceClient is not null)
            {
                NameComponent? targetName = ctx.registry.GetComponent<NameComponent>(targetID);
                string targetNameStr = targetName is not null ? targetName.displayName : "target";

                JsonObject killData = new()
                {
                    ["victim"] = targetNameStr,
                    ["skill_id"] = skillID
                };

                GameMessage killMsg = new();
                killMsg.type = "mob_slain";
                killMsg.consoleText = "&YYou have slain " + targetNameStr + "!&X";
                killMsg.jsonData = killData.ToJsonString();
                sourceClient.QueueGameMessage(killMsg);

                MonsterKillTrackerComponent? mobTracker = ctx.registry.GetComponent<MonsterKillTrackerComponent>(sourceID);
                if (mobTracker is not null)
                {
                    string templateId = mobComp.templateId;
                    mobTracker.monsterKillTracker.TryGetValue(templateId, out int kills);
                    int xp = PlayerXP.KillReward(ctx, sourceID, targetID, kills);
                    mobTracker.monsterKillTracker[templateId] = kills + 1;

                    if (xp > 0)
                    {
                        GameMessage xpMsg = new();
                        xpMsg.type = "xp_gain";
                        xpMsg.consoleText = "&CYou gain " + xp + " experience.&X";
                        xpMsg.jsonData = new JsonObject { ["amount"] = xp, ["mob"] = templateId }.ToJsonString();
                        sourceClient.QueueGameMessage(xpMsg);

                        PlayerXP.Grant(ctx, sourceID, xp, "kill:" + templateId);
                    }
                }
            }

            LootDropComponent? lootDrop = ctx.registry.GetComponent<LootDropComponent>(targetID);
            if (lootDrop is not null)
            {
                NameComponent? targetName = ctx.registry.GetComponent<NameComponent>(targetID);
                LootService.GiveLoot(ctx, lootDrop.tableID, sourceID,
                                     targetName is not null ? targetName.displayName : "the corpse",
                                     lootDrop.rolls);
            }

            SkillXP.GrantKillBonus(ctx, sourceID, skillID);
        }

        EntityDeathEventData eventData = new(sourceID, targetID, skillID);
        EventContext eventContext = new() { data = eventData };
        ctx.eventBus!.Publish(EventType.EntityDeath, eventContext);
    }
}
