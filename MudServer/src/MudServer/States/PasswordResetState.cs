using System.Security.Cryptography;
using System.Text;

namespace MudServer.States;

public sealed class PasswordResetState : GameState
{
    private enum ResetStep
    {
        USERNAME,
        OLD_PASSWORD,
        NEW_PASSWORD,
        CONFIRM_PASSWORD
    }

    private ResetStep step = ResetStep.USERNAME;
    private string tempUsername = "";
    private string newPassword = "";

    public override void OnEnter(ClientConnection client)
    {
        client.QueueMessage("\r\n=== PASSWORD RESET ===\r\n");
        client.QueueMessage("Enter your username:\r\n");
    }

    public override void HandleInput(ClientConnection client, List<string> p)
    {
        if (p.Count == 0) return;

        GameEngine? engine = client.GetEngine();
        if (engine is null) return;

        switch (step)
        {
            case ResetStep.USERNAME:
                tempUsername = p[0];

                if (engine.gameContext.db?.PlayerExists(tempUsername) != true)
                {
                    client.QueueMessage("User not found. Returning to main menu...\r\n");
                    client.PopState();
                    return;
                }

                step = ResetStep.OLD_PASSWORD;
                client.QueueMessage("Enter your current password:\r\n");
                break;

            case ResetStep.OLD_PASSWORD:
                if (engine.gameContext.db?.VerifyPassword(tempUsername, p[0]) != true)
                {
                    client.QueueMessage("Incorrect password. Returning to main menu...\r\n");
                    client.PopState();
                    return;
                }

                step = ResetStep.NEW_PASSWORD;
                client.QueueMessage("Enter your new password:\r\n");
                break;

            case ResetStep.NEW_PASSWORD:
                if (p[0].Length < 4)
                {
                    client.QueueMessage("Password must be at least 4 characters. Try again:\r\n");
                    return;
                }

                newPassword = p[0];
                step = ResetStep.CONFIRM_PASSWORD;
                client.QueueMessage("Confirm your new password:\r\n");
                break;

            case ResetStep.CONFIRM_PASSWORD:
                if (p[0] != newPassword)
                {
                    client.QueueMessage("Passwords do not match. Password reset cancelled.\r\n");
                    client.PopState();
                    return;
                }

                // Generate new salt and hash
                string salt = GenerateSalt();
                string combined = newPassword + salt;
                string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(combined))).ToLowerInvariant();

                if (engine.gameContext.db?.UpdatePassword(tempUsername, hash, salt) == true)
                {
                    client.QueueMessage("Password updated successfully! Returning to main menu...\r\n");
                }
                else
                {
                    client.QueueMessage("Failed to update password. Please try again later.\r\n");
                }
                client.PopState();
                break;
        }
    }

    private string GenerateSalt(int length = 16)
    {
        const string charset = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz!@#$%^&*";

        Random rng = new();
        StringBuilder salt = new(length);
        for (int i = 0; i < length; ++i)
        {
            salt.Append(charset[rng.Next(charset.Length)]);
        }
        return salt.ToString();
    }
}
