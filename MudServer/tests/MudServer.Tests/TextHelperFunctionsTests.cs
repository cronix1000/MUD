using MudServer.Utils;
using MudServer.World;

namespace MudServer.Tests;

public class TextHelperFunctionsTests
{
    [Theory]
    [InlineData("&x", "\u001b[30m")]
    [InlineData("&X", "\u001b[90m")]
    [InlineData("&g", "\u001b[32m")]
    [InlineData("&G", "\u001b[92m")]
    [InlineData("&b", "\u001b[34m")]
    [InlineData("&B", "\u001b[94m")]
    [InlineData("&y", "\u001b[33m")]
    [InlineData("&Y", "\u001b[93m")]
    [InlineData("&r", "\u001b[31m")]
    [InlineData("&R", "\u001b[91m")]
    [InlineData("&m", "\u001b[35m")]
    [InlineData("&M", "\u001b[95m")]
    [InlineData("&c", "\u001b[36m")]
    [InlineData("&C", "\u001b[96m")]
    [InlineData("&w", "\u001b[0m")]
    [InlineData("&W", "\u001b[97m")]
    [InlineData("&d", "\u001b[29m")]
    [InlineData("&D", "\u001b[90m")]
    [InlineData("&n", "\u001b[33m")]
    [InlineData("&o", "\u001b[33m")]
    [InlineData("&p", "\u001b[35m")]
    public void ForegroundTagsMapToAnsiCodes(string input, string expected)
    {
        Assert.Equal(expected, TextHelperFunctions.Colorize(input));
    }

    [Theory]
    [InlineData("{x", "\u001b[40m")]
    [InlineData("{X", "\u001b[100m")]
    [InlineData("{g", "\u001b[42m")]
    [InlineData("{G", "\u001b[102m")]
    [InlineData("{b", "\u001b[44m")]
    [InlineData("{B", "\u001b[104m")]
    [InlineData("{y", "\u001b[43m")]
    [InlineData("{Y", "\u001b[103m")]
    [InlineData("{r", "\u001b[41m")]
    [InlineData("{R", "\u001b[101m")]
    [InlineData("{m", "\u001b[45m")]
    [InlineData("{M", "\u001b[105m")]
    [InlineData("{c", "\u001b[46m")]
    [InlineData("{C", "\u001b[106m")]
    [InlineData("{w", "\u001b[47m")]
    [InlineData("{W", "\u001b[107m")]
    [InlineData("{n", "\u001b[49m")]
    public void BackgroundTagsMapToAnsiCodes(string input, string expected)
    {
        Assert.Equal(expected, TextHelperFunctions.Colorize(input));
    }

    [Theory]
    [InlineData("&#FF8000", "\u001b[38;2;255;128;0m")]
    [InlineData("&#ff80aa", "\u001b[38;2;255;128;170m")]
    [InlineData("{#102030", "\u001b[48;2;16;32;48m")]
    [InlineData("{#000000", "\u001b[48;2;0;0;0m")]
    [InlineData("&#FFF", "&#FFF")]
    [InlineData("&#GGGGGG", "&#GGGGGG")]
    [InlineData("{#", "{#")]
    [InlineData("&ff8000", "&ff8000")]
    public void TruecolorTagsAcceptSixHexDigitsOnly(string input, string expected)
    {
        Assert.Equal(expected, TextHelperFunctions.Colorize(input));
    }

    [Theory]
    [InlineData("&Z", "&Z")]
    [InlineData("&1", "&1")]
    [InlineData("{q", "{q")]
    [InlineData("&", "&")]
    [InlineData("{", "{")]
    [InlineData("&#", "&#")]
    [InlineData("{#", "{#")]
    [InlineData("5 & 6", "5 & 6")]
    public void UnknownTagsPassThroughLiterally(string input, string expected)
    {
        Assert.Equal(expected, TextHelperFunctions.Colorize(input));
    }

    [Fact]
    public void TextWithoutTagsIsUnchanged()
    {
        const string text = "You are standing in a room.\r\nExits: north, south";
        Assert.Equal(text, TextHelperFunctions.Colorize(text));
    }

    [Fact]
    public void EmptyTextStaysEmpty()
    {
        Assert.Equal("", TextHelperFunctions.Colorize(""));
    }

    [Fact]
    public void NonAsciiTextPassesThroughUntouched()
    {
        Assert.Equal("caf\u00e9 \u001b[31m\u4e2d\u6587", TextHelperFunctions.Colorize("caf\u00e9 &r\u4e2d\u6587"));
    }

    [Fact]
    public void TagsInsideASentenceAreAllTranslated()
    {
        Assert.Equal(
            "\u001b[0mTower\u001b[0m\r\n",
            TextHelperFunctions.Colorize("&wTower&w\r\n"));
        Assert.Equal(
            "CRITICAL! You slash goblin for \u001b[33m15\u001b[0m slashing damage!",
            TextHelperFunctions.Colorize("CRITICAL! You slash goblin for &y15&w slashing damage!"));
    }

    [Theory]
    [InlineData("north", Direction.North)]
    [InlineData("south", Direction.South)]
    [InlineData("east", Direction.East)]
    [InlineData("west", Direction.West)]
    [InlineData("down", Direction.Down)]
    [InlineData("none", Direction.None)]
    [InlineData("NORTH", Direction.None)]
    [InlineData("", Direction.None)]
    [InlineData("north ", Direction.None)]
    [InlineData("upstairs", Direction.None)]
    public void StringToDirectionLooksUpTheExactLowercaseName(string input, Direction expected)
    {
        Assert.Equal(expected, TextHelperFunctions.StringToDirection(input));
    }

    [Fact]
    public void StringToDirectionMapsUpToNorth()
    {
        Assert.Equal(Direction.North, TextHelperFunctions.StringToDirection("up"));
    }

    [Theory]
    [InlineData(Direction.North, "north")]
    [InlineData(Direction.South, "south")]
    [InlineData(Direction.East, "east")]
    [InlineData(Direction.West, "west")]
    [InlineData(Direction.Up, "up")]
    [InlineData(Direction.Down, "down")]
    [InlineData(Direction.None, "none")]
    public void DirectionUtilsDirectionToStringUsesTheFreeFunctionTable(Direction dir, string expected)
    {
        Assert.Equal(expected, DirectionUtils.DirectionToString(dir));
    }

    [Fact]
    public void EquipmentSlotKeepsThePersistedValues()
    {
        Assert.Equal(0, (int)EquipmentSlot.Helmet);
        Assert.Equal(4, (int)EquipmentSlot.MainArm);
        Assert.Equal(13, (int)EquipmentSlot.Finger1);
        Assert.Equal(22, (int)EquipmentSlot.Finger10);
        Assert.Equal(23, (int)EquipmentSlot.Default);
    }
}
