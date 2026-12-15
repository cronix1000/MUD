using Xunit;

namespace MudServer.Tests;

public sealed class LuaScriptsFactAttribute : FactAttribute
{
    public LuaScriptsFactAttribute()
    {
        if (FindServerDirectory() is null)
        {
            Skip = "ModularMudServer/scripts was not found above the test directory";
        }
    }

    public static string? FindServerDirectory()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "ModularMudServer", "scripts", "master_file.lua");
            if (File.Exists(candidate))
            {
                return Path.GetDirectoryName(Path.GetDirectoryName(candidate));
            }
            directory = directory.Parent;
        }
        return null;
    }
}
