namespace MudServer.Systems;

public sealed class CleanUpSystem
{
    public GameContext ctx;

    public CleanUpSystem(GameContext g)
    {
        ctx = g;
    }

    // This system finds all entities marked with a `DestroyTag` and removes them
    // from the game.

    // It's important to collect the IDs first before destroying them.
    // Calling registry.DestroyEntity() can modify the component pools while we are
    // iterating over them, which can lead to crashes.
    public void run()
    {
        List<EntityID> entities_to_destroy = new();
        foreach (EntityID entity in ctx.registry!.view<DestroyTag>())
        {
            entities_to_destroy.Add(entity);
        }

        foreach (EntityID entity in entities_to_destroy)
        {
            // This removes the entity and all of its components from the registry.
            ctx.registry.DestroyEntity(entity);
        }
    }
}
