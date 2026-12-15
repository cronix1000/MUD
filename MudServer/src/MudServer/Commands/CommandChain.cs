namespace MudServer.Commands;

public sealed class CommandChain
{
    private const string DELIMITER = "; ";

    public static List<List<string>> Parse(string input)
    {
        List<List<string>> commands = new();
        string remaining = input;

        int pos;
        while ((pos = remaining.IndexOf(DELIMITER, StringComparison.Ordinal)) >= 0)
        {
            string cmd = remaining[..pos];
            if (cmd.Length > 0)
            {
                List<string> words = SplitLowercased(cmd);
                if (words.Count > 0)
                {
                    commands.Add(words);
                }
            }
            remaining = remaining[(pos + DELIMITER.Length)..];
        }

        if (remaining.Length > 0)
        {
            List<string> words = SplitLowercased(remaining);
            if (words.Count > 0)
            {
                commands.Add(words);
            }
        }

        return commands;
    }

    private static List<string> SplitLowercased(string cmd)
    {
        List<string> words = new();
        foreach (string word in cmd.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            words.Add(TextHelperFunctions.ToLower(word));
        }
        return words;
    }
}
