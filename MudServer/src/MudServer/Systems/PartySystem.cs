using MudServer.Utils;

namespace MudServer.Systems;

public class PartySystem
{
    private readonly GameContext ctx;
    private const double sweepTime = 0.25;
    private double sweepTimer = 0.0;

    public void SetupListeners() { }

    public PartySystem(GameContext ctx)
    {
        this.ctx = ctx;
    }

    public void Update(float deltaTime)
    {
        List<EntityID> partyIntents = ctx.registry!.view<PartyIntentComponent>();

        foreach (EntityID partyIntentID in ctx.registry.view<PartyIntentComponent>().ToArray())
        {
            PartyIntentComponent? partyIntent = ctx.registry!.GetComponent<PartyIntentComponent>(
                partyIntentID
            );
            if (partyIntent is null)
                continue;
            List<EntityID> playersInvited = new();
            foreach (EntityID playerID in partyIntent.invitedPlayers.Values)
            {
                playersInvited.Add(playerID);
            }
            switch (partyIntent.partyIntent)
            {
                case PartyIntent.New:
                    PartyComponent partyComponent = new PartyComponent()
                    {
                        partyLeader = partyIntent.invitedPlayers[PartyInvited.Leader],
                        partyMember = playersInvited,
                    };
                    EntityID newPartyID = ctx.registry.CreateEntity();
                    ctx.registry.AddComponent<PartyComponent>(newPartyID, partyComponent);
                    ctx.registry.AddComponent<PartyLeaderComponent>(
                        partyIntent.invitedPlayers[PartyInvited.Leader],
                        new PartyLeaderComponent()
                    );
                    break;
                case PartyIntent.Invite:
                    PartyComponent? exPartyComponent = ctx.registry!.GetComponent<PartyComponent>(
                        partyIntent.existingPartyID
                    );
                    if (exPartyComponent is null)
                    {
                        break;
                    }

                    exPartyComponent.partyMember.Add(
                        partyIntent.invitedPlayers[PartyInvited.Member]
                    );
                    break;
            }

            ctx.registry.RemoveComponent<PartyIntentComponent>(partyIntentID);
        }
    }
}
