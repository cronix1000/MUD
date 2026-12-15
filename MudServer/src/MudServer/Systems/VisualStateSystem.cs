namespace MudServer.Systems;

public sealed class VisualStateSystem
{
    public GameContext ctx;

    public VisualStateSystem(GameContext g)
    {
        ctx = g;
    }

    public void Update(float deltaTime)
    {
        // Snapshot: the loop removes the iterated component type.
        List<EntityID> changed = new(ctx.registry!.view<VisualStateChangedComponent>());

        foreach (EntityID entity in changed)
        {
            ctx.registry.RemoveComponent<VisualStateChangedComponent>(entity);

            PositionComponent? pos = ctx.registry.GetComponent<PositionComponent>(entity);
            if (pos is null) continue;

            foreach (EntityID id in ctx.registry.view<ClientComponent>())
            {
                PositionComponent? clientPos = ctx.registry.GetComponent<PositionComponent>(id);
                if (clientPos is not null && clientPos.roomId == pos.roomId)
                {
                    ctx.registry.AddComponent<PositionChangedComponent>(id);
                }
            }
        }
    }
}
