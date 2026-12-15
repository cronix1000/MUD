namespace MudServer.Components;

public sealed class PermissionComponent
{
    public byte level = 0;
    public List<string> roles = new();

    public PermissionComponent()
    {
    }

    public PermissionComponent(byte lvl)
    {
        level = lvl;
    }

    public PermissionComponent(byte lvl, List<string> r)
    {
        level = lvl;
        roles = r;
    }

    public bool HasLevel(byte required)
    {
        return level >= required;
    }

    public bool HasRole(string role)
    {
        foreach (string r in roles)
        {
            if (r == role) return true;
        }
        return false;
    }
}
