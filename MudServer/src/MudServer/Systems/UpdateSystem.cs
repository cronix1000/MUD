namespace MudServer.Systems;

public sealed class UpdateSystem
{
    private readonly GameContext ctx;

    public UpdateSystem(GameContext gc)
    {
        ctx = gc;
    }

    public void Run()
    {
    }

    public void Update(float dt)
    {
        // Update all entities that are "busy".
        foreach (EntityID entity in ctx.registry!.view<BusyComponent>())
        {
            BusyComponent? busy = ctx.registry.GetComponent<BusyComponent>(entity);
            if (busy is null) continue;

            //busy->timeLeft -= dt;
            //if (busy->timeLeft <= 0) {
            //    // Entity is no longer busy, remove the component.
            //    ctx.registry->RemoveComponent<BusyComponent>(entity);
            //}
        }

        // Update all entities with a "pulse" (e.g., for health regeneration).
        foreach (EntityID entity in ctx.registry.view<PulseComponent>())
        {
            PulseComponent? pulse = ctx.registry.GetComponent<PulseComponent>(entity);
            StatComponent? stats = ctx.registry.GetComponent<StatComponent>(entity);
            if (pulse is null || stats is null) continue;

            pulse.timeSince += dt;
            if (pulse.timeSince >= 3.0f)
            {
                stats.Health = Math.Min(stats.MaxHealth, stats.Health + 5);
                pulse.timeSince = 0; // Reset the pulse timer.
            }
        }

        // Update all entities with a scheduled event.
        foreach (EntityID entity in ctx.registry.view<ScheduledEventComponent>().ToArray())
        {
            ScheduledEventComponent? evt = ctx.registry.GetComponent<ScheduledEventComponent>(entity);
            if (evt is null) continue;

            evt.timeLeft -= dt;
            if (evt.timeLeft <= 0)
            {
                // The event's time is up, remove it.
                // Note: The original code did not trigger any event logic here.
                ctx.registry.RemoveComponent<ScheduledEventComponent>(entity);
            }
        }
    }
}
