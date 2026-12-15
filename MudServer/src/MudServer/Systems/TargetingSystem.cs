namespace MudServer.Systems;

public sealed class TargetingSystem
{
    public GameContext ctx;

    public TargetingSystem(GameContext g)
    {
        ctx = g;
    }

    private static List<string> SplitBySpace(string s)
    {
        List<string> @out = new();
        string cur = "";
        foreach (char c in s)
        {
            if (c == ' ')
            {
                if (cur.Length > 0) { @out.Add(cur); cur = ""; }
            }
            else
            {
                cur += c;
            }
        }
        if (cur.Length > 0) @out.Add(cur);
        return @out;
    }

    // Snapshot: the loop removes the iterated component type.
    public void Run(float deltaTime)
    {
        foreach (EntityID sourceID in ctx.registry!.view<TargetingIntentComponent>().ToArray())
        {
            TargetingIntentComponent? targeting = ctx.registry.GetComponent<TargetingIntentComponent>(sourceID);
            if (targeting is null) continue;

            targeting.elapsedTime += deltaTime;
            if (targeting.elapsedTime > targeting.promptExpireTime)
            {
                ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(sourceID);
                if (client is not null)
                {
                    GameMessage msg = new();
                    msg.type = "targeting_expired";
                    msg.consoleText = "Targeting prompt expired.";
                    client.QueueGameMessage(msg);
                }
                ctx.registry.RemoveComponent<TargetingIntentComponent>(sourceID);
                continue;
            }

            PositionComponent? sourcePos = ctx.registry.GetComponent<PositionComponent>(sourceID);
            if (sourcePos is null)
            {
                ctx.registry.RemoveComponent<TargetingIntentComponent>(sourceID);
                continue;
            }

            // Self-cast: an incantation intent with no target tokens resolves immediately.
            if (targeting.incantation.Length > 0 && targeting.queryTokens.Count == 0 &&
                targeting.targetName.Length == 0 && targeting.candidates.Count == 0)
            {
                if (ctx.scripts is not null)
                {
                    ctx.scripts.ExecuteCast(sourceID, -1, targeting.incantation);
                }
                ctx.registry.RemoveComponent<TargetingIntentComponent>(sourceID);
                continue;
            }

            List<EntityID> matchingTargets;

            // If we already have stored candidates (from a prior prompt), use them.
            if (targeting.candidates.Count > 0)
            {
                matchingTargets = targeting.candidates;
            }
            else
            {
                // First pass: query the resolver.
                List<string> query = targeting.queryTokens;
                if (query.Count == 0 && targeting.targetName.Length > 0)
                {
                    query = SplitBySpace(targeting.targetName);
                }
                if (query.Count > 0 && ctx.entityFind is not null)
                {
                    if (targeting.maxRange > 0.0f)
                    {
                        float r = targeting.maxRange;
                        matchingTargets = ctx.entityFind.FindByShape(
                            sourcePos.roomId, sourcePos.x, sourcePos.y,
                            query,
                            (dx, dy) =>
                            {
                                float d = MathF.Sqrt((float)(dx * dx + dy * dy));
                                return d >= 1.0f && d <= r;
                            });
                    }
                    else
                    {
                        matchingTargets = ctx.entityFind.FindByShape(
                            sourcePos.roomId, sourcePos.x, sourcePos.y,
                            query, EntityResolver.ShapeAround());
                    }
                    // Exclude the source itself and dead mobs.
                    List<EntityID> filtered = new();
                    foreach (EntityID e in matchingTargets)
                    {
                        if (e == sourceID) continue;
                        StatComponent? stats = ctx.registry.GetComponent<StatComponent>(e);
                        if (stats is not null && stats.Health <= 0) continue;
                        filtered.Add(e);
                    }
                    matchingTargets = filtered;
                }
                else
                {
                    matchingTargets = new List<EntityID>();
                }
            }

            if (matchingTargets.Count == 0)
            {
                ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(sourceID);
                if (client is not null)
                {
                    GameMessage msg = new();
                    msg.type = "targeting_failed";
                    msg.consoleText = "You don't see any '" + targeting.targetName + "' here.";
                    client.QueueGameMessage(msg);
                }
                ctx.registry.RemoveComponent<TargetingIntentComponent>(sourceID);
            }
            else if (matchingTargets.Count == 1 || targeting.targetIndex >= 1)
            {
                EntityID targetID = matchingTargets[0];
                if (targeting.targetIndex >= 2 && targeting.targetIndex <= matchingTargets.Count)
                {
                    targetID = matchingTargets[targeting.targetIndex - 1];
                }

                if (targeting.incantation.Length > 0)
                {
                    if (ctx.scripts is not null)
                    {
                        ctx.scripts.ExecuteCast(sourceID, targetID, targeting.incantation);
                    }
                }
                else if (targeting.skillID < 0)
                {
                    CombatIntentComponent? existing = ctx.registry.GetComponent<CombatIntentComponent>(sourceID);
                    if (existing is not null && !existing.attackOnce)
                    {
                        existing.targetID = targetID;
                        existing.nextFireTime = 0.0;
                    }
                    else
                    {
                        CombatIntentComponent combatIntent = new()
                        {
                            sourceID = sourceID,
                            targetID = targetID,
                            skillID = -1,
                            actionType = "attack",
                            magnitude = 1.0f,
                            damageType = "physical",
                            dataString = "strike at",
                            attackOnce = false,
                            nextFireTime = 0.0
                        };

                        ctx.registry.AddComponent(sourceID, combatIntent);
                    }
                }
                else
                {
                    SkillIntentComponent skillIntent = new()
                    {
                        skillId = targeting.skillID,
                        targetId = targetID
                    };

                    ctx.registry.AddComponent(sourceID, skillIntent);
                }
                ctx.registry.RemoveComponent<TargetingIntentComponent>(sourceID);
            }
            else
            {
                // Multiple targets — prompt. On first frame, populate candidates so subsequent
                // numeric-reply commands can use them directly.
                targeting.candidates = new List<EntityID>(matchingTargets);
                if (targeting.elapsedTime <= deltaTime)
                {
                    ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(sourceID);
                    if (client is not null)
                    {
                        string prompt = "Multiple " + targeting.targetName + " found:\r\n";
                        for (int i = 0; i < matchingTargets.Count && i < 5; i++)
                        {
                            NameComponent? name = ctx.registry.GetComponent<NameComponent>(matchingTargets[i]);
                            if (name is not null)
                            {
                                prompt += (i + 1) + ". " + name.displayName + "\r\n";
                            }
                        }
                        prompt += "Type '" + targeting.verb + " " + targeting.targetName + " <number>' to select.";

                        GameMessage msg = new();
                        msg.type = "targeting_prompt";
                        msg.consoleText = prompt;
                        client.QueueGameMessage(msg);
                    }
                }
            }
        }
    }
}
