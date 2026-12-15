namespace MudServer.World;

public static class DirectionUtils
{
    public static string DirectionToString(Direction dir)
    {
        return dir switch
        {
            Direction.North => "north",
            Direction.South => "south",
            Direction.East => "east",
            Direction.West => "west",
            Direction.Up => "up",
            Direction.Down => "down",
            _ => "none"
        };
    }
}
