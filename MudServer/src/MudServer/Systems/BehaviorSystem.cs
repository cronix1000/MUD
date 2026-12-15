namespace MudServer.Systems;

public sealed class BehaviorSystem
{
    public GameContext ctx;

    public BehaviorSystem(GameContext g)
    {
        ctx = g;
    }

    public void SetupListeners()
    {
        ctx.eventBus!.Subscribe(EventType.CombatHit, ectx =>
        {
            if (ectx.data is not CombatEventData data) return;

            OnEntityDamaged(data);
        });
    }

    private void OnEntityDamaged(CombatEventData data)
    {
        // 1. Is the victim a mob? If not, it doesn't have AI behavior.
        if (ctx.registry!.GetComponent<MobComponent>(data.victimID) is null)
        {
            return;
        }

        // 2. Get the behavior
        BehaviourComponent? behavior = ctx.registry.GetComponent<BehaviourComponent>(data.victimID);
        if (behavior is null) return;

        // 3. React based on type
        if (behavior.behaviourType == BehaviourType.aggressive)
        {
            // Only fight back if we aren't already fighting someone
            if (ctx.registry.GetComponent<CombatIntentComponent>(data.victimID) is not null)
            {
                return;
            }

            CombatIntentComponent combatIntent = new()
            {
                sourceID = data.victimID,
                targetID = data.attackerID,
                skillID = -1,
                actionType = "attack",
                magnitude = 1.0f,
                attackOnce = false,
                nextFireTime = 0.0
            };

            MobAttackRoll roll = MobAttackBuilder.BuildAttack(ctx.registry, data.victimID, data.attackerID);
            if (roll.valid)
            {
                combatIntent.magnitude = roll.multiplier;
                combatIntent.damageType = roll.damageType;
                combatIntent.dataString = roll.verb;
            }

            ctx.registry.AddComponent(data.victimID, combatIntent);
        }
    }

    public void Run(float deltaTime)
    {
        // Target validation and attack cadence are handled by CombatSystem's
        // renewing combat intents.
    }
}
