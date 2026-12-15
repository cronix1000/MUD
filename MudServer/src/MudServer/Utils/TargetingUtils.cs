namespace MudServer.Utils;

public sealed class TargetingUtils
{
    public static KeyValuePair<List<string>, int> ParseTarget(List<string> parameters)
    {
        if (parameters.Count == 0) return new KeyValuePair<List<string>, int>(new List<string>(), 0);
        string last = parameters[^1];
        bool isNumber = last.Length > 0;
        foreach (char c in last)
        {
            if (c < '0' || c > '9') { isNumber = false; break; }
        }
        if (isNumber && parameters.Count > 1)
        {
            int idx = int.Parse(last);
            List<string> tokens = parameters.GetRange(0, parameters.Count - 1);
            return new KeyValuePair<List<string>, int>(tokens, idx);
        }
        return new KeyValuePair<List<string>, int>(parameters, 0);
    }

    public static string TokensToString(List<string> tokens)
    {
        string @out = "";
        for (int i = 0; i < tokens.Count; ++i)
        {
            if (i > 0) @out += ' ';
            @out += tokens[i];
        }
        return @out;
    }
}
