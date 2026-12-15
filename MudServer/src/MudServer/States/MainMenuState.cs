namespace MudServer.States;

public sealed class MainMenuState : GameState
{
    public override void OnEnter(ClientConnection client)
    {
        client.QueueMessage(
            "ENTERING MAIN MENU\r\nType Login to go to login\r\nType Anything else to go to Char creation "
        );
    }

    public override void HandleInput(ClientConnection client, List<string> p)
    {
        string first = TextHelperFunctions.ToLower(p[0]);

        if (first == "login")
        {
            client.PushState(new LoginState());
        }
        else
        {
            client.PushState(new CharCreationState());
        }
    }
}
