namespace MudServer.Systems;

public static class PromptTicker
{
    public const float INTERVAL_SECONDS = 3.0f;

    public static string BuildPrompt(StatComponent? stats)
    {
        if (stats is null)
        {
            return "\r\x1b[0K&w> ";
        }
        string prompt = "\r\x1b[0K&W[&G" + stats.Health + "/" + stats.MaxHealth + " hp";
        prompt += "&w | &C" + stats.Mana + " mp&W]&w > ";
        return prompt;
    }

    public static void SendPrompt(ClientConnection? client, StatComponent? stats)
    {
        if (client is null)
        {
            return;
        }
        client.QueueOutbound(new OutboundPacket
        {
            data = System.Text.Encoding.UTF8.GetBytes(TextHelperFunctions.Colorize(BuildPrompt(stats))),
            escapeTelnet = true
        });
    }
}
