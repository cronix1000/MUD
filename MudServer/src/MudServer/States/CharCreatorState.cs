namespace MudServer.States;

public sealed class CharCreationState : GameState
{
    private enum CreationStep
    {
        USERNAME,
        PASSWORD,
        CONFIRM_PASSWORD
    }

    private CreationStep step = CreationStep.USERNAME;
    private string tempPlayer = "";
    private string password = "";

    public override void OnEnter(ClientConnection client)
    {
        client.QueueMessage("\r\n=== CHARACTER CREATION ===\r\n");
        client.QueueMessage("Enter your desired username:\r\n");
    }

    public override void HandleInput(ClientConnection client, List<string> p)
    {
        if (p.Count == 0) return;

        GameEngine? engine = client.GetEngine();
        if (engine is null) return;
        string input = p[0];

        switch (step)
        {
            case CreationStep.USERNAME:
                // Check if username already exists
                if (engine.gameContext.db?.PlayerExists(input) == true)
                {
                    client.QueueMessage("That username is already taken.\r\n");
                    client.QueueMessage("Enter your desired username:\r\n");
                    return;
                }

                // Check username length
                if (input.Length < 3 || input.Length > 20)
                {
                    client.QueueMessage("Username must be between 3 and 20 characters.\r\n");
                    client.QueueMessage("Enter your desired username:\r\n");
                    return;
                }

                tempPlayer = input;
                step = CreationStep.PASSWORD;
                client.QueueMessage("Choose a password (min 4 characters):\r\n");
                break;

            case CreationStep.PASSWORD:
                // Check password length
                if (input.Length < 4)
                {
                    client.QueueMessage("Password must be at least 4 characters.\r\n");
                    client.QueueMessage("Choose a password (min 4 characters):\r\n");
                    return;
                }

                password = input;
                step = CreationStep.CONFIRM_PASSWORD;
                client.QueueMessage("Confirm your password:\r\n");
                break;

            case CreationStep.CONFIRM_PASSWORD:
                if (input != password)
                {
                    client.QueueMessage("Passwords do not match!\r\n");
                    step = CreationStep.PASSWORD;
                    client.QueueMessage("Choose a password (min 4 characters):\r\n");
                    return;
                }

                // Create the player
                {
                    Database.PlayerData playerData = new();
                    playerData.name = tempPlayer;
                    // Set default starting position
                    playerData.room_id = 1;
                    playerData.x = 5;
                    playerData.y = 5;
                    playerData.region = "default";

                    int playerEntity = engine.CreatePlayer(client, tempPlayer, password, playerData);

                    if (playerEntity != -1)
                    {
                        client.QueueMessage("\r\nCharacter created successfully!\r\n");
                        client.QueueMessage("Please login with your new credentials.\r\n");
                        client.PushState(new LoginState());
                    }
                    else
                    {
                        client.QueueMessage("Error creating character. Please try again.\r\n");
                        step = CreationStep.USERNAME;
                        client.QueueMessage("Enter your desired username:\r\n");
                    }
                }
                break;
        }
    }
}
