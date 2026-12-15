namespace MudServer.States;

public sealed class LoginState : GameState
{
    private enum LoginStep
    {
        USERNAME,
        PASSWORD
    }

    private LoginStep step = LoginStep.USERNAME;
    private string tempUsername = "";

    public override void OnEnter(ClientConnection client)
    {
        client.QueueMessage("\r\n=== LOGIN ===\r\n");
        client.QueueMessage("Enter your username:\r\n");
    }

    public override void HandleInput(ClientConnection client, List<string> p)
    {
        if (p.Count == 0) return;

        GameEngine? engine = client.GetEngine();
        if (engine is null) return;

        switch (step)
        {
            case LoginStep.USERNAME:
                tempUsername = p[0];

                if (engine.gameContext.db?.PlayerExists(tempUsername) != true)
                {
                    client.QueueMessage("User not found.\r\n");
                    client.QueueMessage("Enter your username:\r\n");
                    return;
                }

                step = LoginStep.PASSWORD;
                client.QueueMessage("Enter your password:\r\n");
                break;

            case LoginStep.PASSWORD:
                if (engine.gameContext.db?.VerifyPassword(tempUsername, p[0]) != true)
                {
                    client.QueueMessage("Incorrect password.\r\n");
                    client.QueueMessage("Enter your username:\r\n");
                    step = LoginStep.USERNAME;
                    tempUsername = "";
                    return;
                }

                // Password verified, load the player
                {
                    int playerEntity = engine.LoadPlayer(client, tempUsername);

                    if (playerEntity != -1)
                    {
                        client.playerEntityID = playerEntity;
                        client.QueueMessage("Login Successful! Entering world...\r\n");
                        engine.gameContext.registry!.AddComponent(playerEntity, new PlayerLoginComponent());

                        client.PushState(new PlayingState(engine.GetContext()));
                    }
                    else
                    {
                        client.QueueMessage("Login Failed (DB error).\r\n");
                        client.QueueMessage("Enter your username:\r\n");
                        step = LoginStep.USERNAME;
                        tempUsername = "";
                    }
                }
                break;
        }
    }
}
