using MudServer.Utils;

namespace MudServer.Systems;

public sealed class AmbientAISystem
{
    private readonly GameContext ctx;
    private const double sweepTime = 0.25;
    private double sweepTimer = 0.0;

    public void SetupListeners()
    {
        ctx.eventBus!.Subscribe(
            EventType.RoomEntered,
            ectx =>
            {
                if (ectx.data is not RoomEventData)
                    return;
                OnPlayerEnteredRoom((RoomEventData)ectx.data);
            }
        );
        ctx.eventBus!.Subscribe(
            EventType.PlayerMoved,
            ectx =>
            {
                if (ectx.data is not PlayerMovedEventData)
                    return;
                OnPlayerOntop((PlayerMovedEventData)ectx.data);
            }
        );
    }

    public AmbientAISystem(GameContext ctx)
    {
        this.ctx = ctx;
    }

    public void Update(float deltaTime)
    {
        sweepTimer += deltaTime;
        if (sweepTimer >= sweepTime)
        {
            sweepTimer = 0;

            foreach (EntityID mob in ctx.registry!.view<MobComponent>().ToArray())
            {
                if (ctx.registry.GetComponent<CombatIntentComponent>(mob) is not null)
                    continue;

                BehaviourComponent? ai = ctx.registry.GetComponent<BehaviourComponent>(mob);
                if (ai is null || ai.behaviourType == BehaviourType.neutral)
                    continue;

                MetaComponent? meta = ctx.registry.GetComponent<MetaComponent>(mob);
                int aggroRadius = meta?.meta.SafeValue("aggro_radius", 0) ?? 0;

                PositionComponent? mobPos = ctx.registry.GetComponent<PositionComponent>(mob);
                if (mobPos is null)
                    continue;

                EntityID? target = FindPlayerInRadius(mobPos, aggroRadius);
                if (target is null)
                    continue;
                CombatIntentComponent intent = new CombatIntentComponent()
                {
                    sourceID = mob,
                    targetID = target.Value,
                    skillID = -1,
                    actionType = "attack",
                    magnitude = 1.0f,
                    attackOnce = false,
                    nextFireTime = 0.0,
                };

                MobAttackRoll roll = MobAttackBuilder.BuildAttack(ctx.registry, mob, target.Value);
                if (roll.valid)
                {
                    intent.magnitude = roll.multiplier;
                    intent.damageType = roll.damageType;
                    intent.dataString = roll.verb;
                }

                ctx.registry.AddComponent(mob, intent);
            }
        }
    }

    public EntityID? FindPlayerInRadius(PositionComponent mobPos, int aggroRadius)
    {
        EntityID? best = null;
        int bestDist = int.MaxValue;

        foreach (EntityID player in ctx.registry!.view<PlayerComponent>())
        {
            PositionComponent? pos = ctx.registry.GetComponent<PositionComponent>(player);
            if (pos is null || pos.roomId != mobPos.roomId)
            {
                continue;
            }
            int dist = Math.Max(Math.Abs(pos.x - mobPos.x), Math.Abs(pos.y - mobPos.y));
            if (dist <= aggroRadius && dist < bestDist)
            {
                best = player;
                bestDist = dist;
            }
        }
        return best;
    }

    public void OnPlayerEnteredRoom(RoomEventData ectx) { }

    public void OnPlayerOntop(PlayerMovedEventData ectx) { }

    public void OnPlayerEnteredZone(string zoneId) { }

    public void OnPlayerExitedZone(string zoneId) { }
}
