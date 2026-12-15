namespace MudServer.Systems;

public sealed class RespawnSystem
{
    public GameContext ctx;

    public RespawnSystem(GameContext g)
    {
        ctx = g;
    }

    public void Update(float deltaTime)
    {
        // First: Process all entities marked as dead and notify their spawn points
        List<EntityID> deadEntities = new(ctx.registry!.view<DeadTag>());

        List<EntityID> resourcesClaimed = new(ctx.registry.view<ResourceClaimedComponent>());

        // Claimed resources keep their entity in the world (rendered depleted);
        // only the owning spawn point's respawn timer starts.
        foreach (EntityID resource in resourcesClaimed)
        {
            foreach (EntityID spawnEntity in ctx.registry.view<RespawnComponent>())
            {
                RespawnComponent? spawnPoint = ctx.registry.GetComponent<RespawnComponent>(spawnEntity);
                if (spawnPoint is null)
                    continue;

                if (spawnPoint.currentEntityId == resource && spawnPoint.hasLivingMob)
                {
                    spawnPoint.hasLivingMob = false;
                    spawnPoint.timeRemaining = spawnPoint.respawnTimer;

                    ResourceClaimedComponent? claimed = ctx.registry.GetComponent<ResourceClaimedComponent>(resource);
                    if (claimed is not null)
                    {
                        if (claimed.claimerId >= 0)
                        {
                            ResourceComponent? res = ctx.registry.GetComponent<ResourceComponent>(resource);
                            if (res is not null)
                            {
                                string sourceName = res.resourceId;
                                NameComponent? resName = ctx.registry.GetComponent<NameComponent>(resource);
                                if (resName is not null)
                                    sourceName = resName.displayName;
                                LootService.GiveLoot(ctx, res.lootTable, claimed.claimerId, sourceName, res.yieldRolls);
                            }
                        }
                        else
                        {
                            Console.Out.WriteLine($"Resource {resource} claimed without a claimer; loot forfeit");
                        }
                    }

                    Console.Out.WriteLine($"Resource {resource} claimed, spawn point {spawnEntity} will respawn in {spawnPoint.respawnTimer} seconds");
                    break;
                }
            }
        }

        foreach (EntityID deadEntity in deadEntities)
        {
            // Find the spawn point that owns this mob
            foreach (EntityID spawnEntity in ctx.registry.view<RespawnComponent>())
            {
                RespawnComponent? spawnPoint = ctx.registry.GetComponent<RespawnComponent>(spawnEntity);
                if (spawnPoint is null)
                    continue;

                if (spawnPoint.currentEntityId == deadEntity && spawnPoint.hasLivingMob)
                {
                    // Mark spawn point as ready to respawn
                    spawnPoint.hasLivingMob = false;
                    spawnPoint.timeRemaining = spawnPoint.respawnTimer;
                    Console.Out.WriteLine($"Mob {deadEntity} died, spawn point {spawnEntity} will respawn in {spawnPoint.respawnTimer} seconds");
                    break;
                }
            }

            // Remove DeadTag and add DestroyTag for CleanUpSystem to handle
            ctx.registry.RemoveComponent<DeadTag>(deadEntity);
            ctx.registry.AddComponent(deadEntity, new DestroyTag());
        }

        // Second: Find all spawn points that need to respawn (no living mob and timer
        // running)
        List<EntityID> spawnPointsToRespawn = new();

        foreach (EntityID entity in ctx.registry.view<RespawnComponent>())
        {
            RespawnComponent? spawnPoint = ctx.registry.GetComponent<RespawnComponent>(entity);
            if (spawnPoint is null)
                continue;

            // Only process spawn points that don't have a living mob
            if (spawnPoint.hasLivingMob)
            {
                // Resources never carry MobComponent; combat drains StatComponent, so
                // liveness is StatComponent first, HealthComponent as a fallback
                if (spawnPoint.currentEntityId >= 0 &&
                    ctx.registry.HasComponent<ResourceComponent>(spawnPoint.currentEntityId))
                {
                    StatComponent? resStats = ctx.registry.GetComponent<StatComponent>(spawnPoint.currentEntityId);
                    int hp = -1;
                    if (resStats is not null)
                    {
                        hp = resStats.Health;
                    }
                    else
                    {
                        HealthComponent? resHealth = ctx.registry.GetComponent<HealthComponent>(spawnPoint.currentEntityId);
                        if (resHealth is not null)
                            hp = resHealth.health;
                    }
                    if (hp <= 0)
                    {
                        spawnPoint.hasLivingMob = false;
                        spawnPoint.timeRemaining = spawnPoint.respawnTimer;
                        Console.Out.WriteLine($"Resource depleted at spawn point {entity}, respawn in {spawnPoint.respawnTimer} seconds");
                    }
                    continue;
                }

                // Check if the mob is still alive
                HealthComponent? health = ctx.registry.GetComponent<HealthComponent>(spawnPoint.currentEntityId);
                MobComponent? mob = ctx.registry.GetComponent<MobComponent>(spawnPoint.currentEntityId);

                // If mob is dead or no longer exists, mark spawn point as ready to
                // respawn
                if (health is null || mob is null || health.health <= 0)
                {
                    spawnPoint.hasLivingMob = false;
                    spawnPoint.timeRemaining = spawnPoint.respawnTimer;
                    Console.Out.WriteLine($"Mob died at spawn point {entity}, respawn in {spawnPoint.respawnTimer} seconds");
                }
                continue;
            }

            // Count down the respawn timer
            if (spawnPoint.timeRemaining > 0.0f)
            {
                spawnPoint.timeRemaining -= deltaTime;

                // Time to respawn!
                if (spawnPoint.timeRemaining <= 0.0f)
                {
                    spawnPointsToRespawn.Add(entity);
                }
            }
        }

        // Process respawns
        foreach (EntityID spawnPointId in spawnPointsToRespawn)
        {
            RespawnComponent? spawnPoint = ctx.registry.GetComponent<RespawnComponent>(spawnPointId);
            if (spawnPoint is null)
                continue;

            // Depleted resources are restored in place instead of destroyed and
            // recreated
            if (spawnPoint.currentEntityId >= 0 &&
                ctx.registry.HasComponent<ResourceClaimedComponent>(spawnPoint.currentEntityId))
            {
                EntityID resource = spawnPoint.currentEntityId;
                StatComponent? stats = ctx.registry.GetComponent<StatComponent>(resource);
                if (stats is not null)
                {
                    stats.Health = stats.MaxHealth;
                    HealthComponent? health = ctx.registry.GetComponent<HealthComponent>(resource);
                    if (health is not null)
                        health.health = stats.MaxHealth;
                }
                else
                {
                    HealthComponent? health = ctx.registry.GetComponent<HealthComponent>(resource);
                    if (health is not null)
                        health.health = health.MaxHealth;
                }
                VisualStateComponent? vstate = ctx.registry.GetComponent<VisualStateComponent>(resource);
                if (vstate is not null)
                {
                    vstate.state = 0;
                    ctx.registry.AddComponent(resource, new VisualStateChangedComponent());
                }
                ctx.registry.RemoveComponent<ResourceClaimedComponent>(resource);

                spawnPoint.hasLivingMob = true;
                spawnPoint.timeRemaining = 0.0f;

                Console.Out.WriteLine($"Resource restored: {spawnPoint.templateId} at ({spawnPoint.spawnX}, {spawnPoint.spawnY}) in room {spawnPoint.spawnRoomId} (spawn point {spawnPointId})");
                continue;
            }

            // Spawn the new mob
            int newMobId = ctx.factories!.mobs.CreateMob(
                spawnPoint.templateId, new JsonObject(), spawnPoint.spawnX,
                spawnPoint.spawnY, spawnPoint.spawnRoomId);

            if (newMobId != -1)
            {
                // Update spawn point to track the new mob
                spawnPoint.currentEntityId = newMobId;
                spawnPoint.hasLivingMob = true;
                spawnPoint.timeRemaining = 0.0f;

                Console.Out.WriteLine($"Mob respawned: {spawnPoint.templateId} at ({spawnPoint.spawnX}, {spawnPoint.spawnY}) in room {spawnPoint.spawnRoomId} (spawn point {spawnPointId})");
            }
        }
    }

    public EntityID CreateSpawnPoint(string templateId, float respawnTime, int x, int y, int roomId)
    {
        // Create a spawn point entity
        EntityID spawnPointId = ctx.registry!.CreateEntity();

        RespawnComponent spawnComp = new()
        {
            templateId = templateId,
            respawnTimer = respawnTime,
            timeRemaining = 0.0f,
            spawnX = x,
            spawnY = y,
            spawnRoomId = roomId,
            currentEntityId = -1,
            hasLivingMob = false
        };

        ctx.registry.AddComponent(spawnPointId, spawnComp);

        // Immediately spawn the first mob
        int mobId = ctx.factories!.mobs.CreateMob(templateId, new JsonObject(), x, y, roomId);

        if (mobId != -1)
        {
            RespawnComponent? spawnPoint = ctx.registry.GetComponent<RespawnComponent>(spawnPointId);
            if (spawnPoint is not null)
            {
                spawnPoint.currentEntityId = mobId;
                spawnPoint.hasLivingMob = true;
            }
        }

        return spawnPointId;
    }
}
