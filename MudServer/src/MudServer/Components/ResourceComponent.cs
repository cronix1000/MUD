namespace MudServer.Components;

public sealed class ResourceComponent
{
    public string resourceId = "";
    public string lootTable = "";
    public int yieldRolls = 1;
    public int rarity = 0;
    public int respawnTime = 60;
}

public sealed class ResourceClaimedComponent
{
    public int claimerId = -1;
}
