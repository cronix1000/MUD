namespace MudServer.Systems;

public sealed class AmbientAISystem
{
    private readonly GameContext ctx;

    public AmbientAISystem(GameContext ctx)
    {
        this.ctx = ctx;
    }

    public void Update(float deltaTime)
    {
    }

    public void OnPlayerEnteredZone(string zoneId)
    {
    }

    public void OnPlayerExitedZone(string zoneId)
    {
    }
}
