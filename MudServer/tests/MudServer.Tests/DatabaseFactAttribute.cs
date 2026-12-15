using MudServer.Database;

namespace MudServer.Tests;

public sealed class DatabaseFactAttribute : FactAttribute
{
    public DatabaseFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MUD_DATABASE_URL")))
        {
            Skip = "MUD_DATABASE_URL is not set";
        }
    }
}
