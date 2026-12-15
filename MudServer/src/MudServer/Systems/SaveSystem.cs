namespace MudServer.Systems;

public sealed class SaveSystem
{
    private float saveTimer = 0.0f;
    private const float SAVE_INTERVAL = 60.0f;

    public GameContext ctx;

    public SaveSystem(GameContext g)
    {
        ctx = g;
    }

    public void Run(float deltaTime)
    {
        saveTimer += deltaTime;

        if (saveTimer >= SAVE_INTERVAL)
        {
            SaveDirtyEntities();
            saveTimer = 0.0f;
        }
    }

    public void SaveNow(EntityID client)
    {
        ctx.db?.SavePlayer(client, ctx);
    }

    public void SaveDirtyEntities()
    {
        List<EntityID> dirty = new();
        // Save entities whose stats have changed
        foreach (EntityID entityID in ctx.registry!.view<PlayerDirtyComponent>())
        {
            dirty.Add(entityID);
        }
        foreach (EntityID entityID in dirty)
        {
            ctx.db!.SavePlayer(entityID, ctx);
            ctx.registry.RemoveComponent<PlayerDirtyComponent>(entityID);
        }
    }
}
