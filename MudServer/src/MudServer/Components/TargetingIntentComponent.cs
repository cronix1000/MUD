namespace MudServer.Components;

public sealed class TargetingIntentComponent
{
    public int sourceID;
    public string targetName = "";
    public int targetIndex = 0;
    public bool isPositionTarget = false;
    public int targetX = 0, targetY = 0;
    public float maxRange = 0.0f;
    public bool requireLineOfSight = true;
    public int resolvedTargetID = -1;
    public float promptExpireTime = 5.0f;
    public float elapsedTime = 0.0f;
    public int skillID = -1;
    public string verb = "attack";
    public string incantation = "";

    // Disambiguation candidate list, populated when a query resolves to multiple entities.
    // The player picks one via `verb <N>` and the chosen EntityID is stored in resolvedTargetID.
    public List<int> candidates = new();
    // Original query tokens, kept so the system can re-resolve if the player refines.
    public List<string> queryTokens = new();
    // Room the candidates were scoped to at prompt time.
    public int roomId = -1;
}
