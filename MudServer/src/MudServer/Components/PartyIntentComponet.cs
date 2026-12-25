namespace MudServer.Components;

public enum PartyIntent
{
    New = 0,
    Invite = 1,
}

public enum PartyInvited
{
    Leader,
    Member,
}

public sealed class PartyIntentComponent
{
    public PartyIntent partyIntent;
    public Dictionary<PartyInvited, EntityID> invitedPlayers;
    public int existingPartyID = -1;
}
