using System.Text;

namespace MudServer.Commands;

public sealed class Command
{
    public string CommandString = "";
    public List<string> Parameters = new();

    public void Deserialize(byte[] buffer)
    {
        int offset = 0;

        // 1. Read Total Length
        int totalLength = BitConverter.ToInt32(buffer, offset);
        offset += 4;

        // 2. Read Verb Length
        int verbLen = BitConverter.ToInt32(buffer, offset);
        offset += 4;

        // SAFETY CHECK: If verbLen is huge, we are reading garbage
        if (verbLen < 0 || verbLen > 1000)
        {
            return;
        }

        // 3. Read Verb String
        CommandString = Encoding.UTF8.GetString(buffer, offset, verbLen);
        offset += verbLen;

        // 4. Read Param Count
        int paramCount = BitConverter.ToInt32(buffer, offset);
        offset += 4;

        Parameters.Clear();
        for (int i = 0; i < paramCount; ++i)
        {
            int paramLen = BitConverter.ToInt32(buffer, offset);
            offset += 4;

            string p = Encoding.UTF8.GetString(buffer, offset, paramLen);
            Parameters.Add(p);
            offset += paramLen;
        }
    }

    public void ToLower()
    {
        // FIX: Use reference instead of copy to actually modify the parameters
        for (int i = 0; i < Parameters.Count; i++)
        {
            Parameters[i] = TextHelperFunctions.ToLower(Parameters[i]);
        }
        CommandString = TextHelperFunctions.ToLower(CommandString);
    }

    public void ParseInput(string rawInput)
    {
        bool isVerb = true;

        foreach (string token in rawInput.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            // Convert to lowercase immediately for consistency
            string lower = TextHelperFunctions.ToLower(token);

            if (isVerb)
            {
                CommandString = lower;
                isVerb = false;
            }
            else
            {
                Parameters.Add(lower);
            }
        }
    }

    public void ParseInput(List<string> p)
    {
        Parameters.Clear();

        if (p.Count == 0)
        {
            CommandString = "";
            return;
        }

        CommandString = p[0];

        for (int i = 1; i < p.Count; ++i)
        {
            Parameters.Add(p[i]);
        }
    }
}
