namespace MudServer.Components;

public sealed class NameComponent
{
    public string displayName = "";
    public List<string> keywords = new();

    public NameComponent()
    {
    }

    public NameComponent(string name)
    {
        displayName = name;
        foreach (string token in name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            string lowered = TextHelperFunctions.ToLower(token);
            if (lowered == "a" || lowered == "the" || lowered == "of" || lowered == "an")
                continue;

            keywords.Add(lowered);
        }
    }

    public bool Matches(string input)
    {
        string lowered = TextHelperFunctions.ToLower(input);

        foreach (string k in keywords)
        {
            if (k == lowered) return true;
        }
        return false;
    }

    public bool MatchesPhrase(List<string> queryTokens)
    {
        if (queryTokens.Count == 0) return false;
        if (queryTokens.Count > keywords.Count) return false;

        int ki = 0;
        foreach (string qt in queryTokens)
        {
            bool found = false;
            while (ki < keywords.Count)
            {
                if (keywords[ki].Contains(qt, StringComparison.Ordinal))
                {
                    found = true;
                    ki++;
                    break;
                }
                ki++;
            }
            if (!found) return false;
        }
        return true;
    }
}
