namespace MudServer.Systems;

public sealed class SkillSystem
{
    public GameContext ctx;

    public SkillSystem(GameContext g)
    {
        ctx = g;
    }

    // Snapshot: both loops remove the iterated component type.
    public void Run(float dt)
    {
        // Process all entities with a skill windup.
        // The view provides a list of entities, which is then used to get the component.
        foreach (EntityID entity in ctx.registry!.view<SkillWindupComponent>().ToArray())
        {
            SkillWindupComponent? windup = ctx.registry.GetComponent<SkillWindupComponent>(entity);
            if (windup is null) continue;

            windup.timeLeft -= dt;

            if (windup.timeLeft <= 0)
            {
                // Windup finished, execute the skill.
                ExecuteScriptAndDispatch(entity, windup.skillID, windup.targetID);
                // Remove the component immediately after processing.
                ctx.registry.RemoveComponent<SkillWindupComponent>(entity);
            }
        }

        // Process all entities with a skill intent.
        foreach (EntityID entity in ctx.registry.view<SkillIntentComponent>().ToArray())
        {
            SkillIntentComponent? intent = ctx.registry.GetComponent<SkillIntentComponent>(entity);
            if (intent is null) continue;

            SkillHolderComponent? skillHolder = ctx.registry.GetComponent<SkillHolderComponent>(entity);
            if (skillHolder is null)
            {
                ctx.registry.RemoveComponent<SkillIntentComponent>(entity);
                continue;
            }

            CooldownStatsComponent? cooldown = ctx.registry.GetComponent<CooldownStatsComponent>(intent.skillId);
            float windupTime = cooldown is not null ? cooldown.windupTime : 0.0f;
            float cooldownTime = cooldown is not null ? cooldown.cooldownTime : 0.0f;

            if (!skillHolder.IsReady(intent.skillId, ctx.time!.globalTime))
            {
                ClientComponent? clientComp = ctx.registry.GetComponent<ClientComponent>(entity);
                if (clientComp is not null && clientComp.client is not null)
                {
                    clientComp.client.QueueMessage("That skill isn't ready yet.");
                }
            }
            else
            {
                if (windupTime > 0.0f)
                {
                    // Skill has a windup time, so add the windup component.
                    // The loop above will handle it in subsequent frames.
                    ctx.registry.AddComponent(entity, new SkillWindupComponent
                    {
                        timeLeft = windupTime,
                        skillID = intent.skillId,
                        targetID = intent.targetId
                    });
                }
                else
                {
                    // Instant cast skill.
                    ExecuteScriptAndDispatch(entity, intent.skillId, intent.targetId);
                }
                // Set the skill on cooldown *after* it has been successfully initiated.
                skillHolder.SetCooldown(intent.skillId, ctx.time.globalTime, cooldownTime);
            }

            // Remove the intent component now that it has been handled.
            ctx.registry.RemoveComponent<SkillIntentComponent>(entity);
        }
    }

    private void ExecuteScriptAndDispatch(int entityID, int skillID, int targetID)
    {
        ScriptComponent? scriptComp = ctx.registry!.GetComponent<ScriptComponent>(skillID);

        if (scriptComp is null)
        {
            Console.Error.WriteLine($"[Error] Skill ID {skillID} has no ScriptComponent!");
            return;
        }

        // 2. FIND THE SPECIFIC SCRIPT ("on_use")
        // Since it's a map, we must look for the specific trigger key.
        // We assume "on_use" is the standard key for casting/activating a skill.
        string scriptKey = "on_use";

        if (!scriptComp.scripts_path.TryGetValue(scriptKey, out string? path))
        {
            Console.Error.WriteLine($"[Error] Skill ID {skillID} has no script registered for '{scriptKey}'!");
            return;
        }

        // 3. PREPARE CONTEXT
        SkillContext context = new();
        context.sourceID = entityID;
        context.targetID = targetID;
        context.skillID = skillID;

        StatComponent? sourceStats = ctx.registry.GetComponent<StatComponent>(entityID);
        context.basePower = sourceStats is not null ? sourceStats.Power : 0;

        SkillHolderComponent? holder = ctx.registry.GetComponent<SkillHolderComponent>(entityID);
        context.masteryLevel = holder is not null ? holder.GetMastery(skillID) : 1;

        // 4. RUN LUA SCRIPT
        SkillResult result = ctx.scripts!.ExecuteSkillScript(path, context);

        // 5. DISPATCH RESULT
        if (!result.success) return;

        SkillXP.Grant(ctx, entityID, skillID, 10);

        // Pass the skillID through the result for proper intent creation
        result.skillID = skillID;
        ProcessResult(entityID, result, targetID);
    }

    private void ProcessResult(int entity, SkillResult result, int targetId)
    {
        // Create a comprehensive combat intent from the skill result
        CombatIntentComponent combatIntent = new()
        {
            sourceID = entity,
            targetID = targetId,
            skillID = result.skillID, // We'll need to pass this through
            actionType = result.actionType,
            magnitude = result.magnitude,
            damageType = result.damageType,
            dataString = result.dataString,
            addedTags = new List<string>(result.addedTags),
            attackOnce = true
        };

        CombatIntentComponent? existing = ctx.registry!.GetComponent<CombatIntentComponent>(entity);
        if (existing is not null)
        {
            existing.queuedOneShots.Add(combatIntent);
            return;
        }

        // Add the combat intent to the source entity
        ctx.registry.AddComponent(entity, combatIntent);
    }
}
