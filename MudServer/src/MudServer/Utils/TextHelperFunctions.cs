using System.Globalization;
using System.Text;

namespace MudServer.Utils;

public static class TextHelperFunctions
{
    private static readonly Dictionary<string, Direction> directionMapString = new()
    {
        ["north"] = Direction.North,
        ["south"] = Direction.South,
        ["east"] = Direction.East,
        ["west"] = Direction.West,
        ["up"] = Direction.North,
        ["down"] = Direction.Down,
        ["none"] = Direction.None
    };

    public static string Colorize(string text)
    {
        // 1. Define ANSI Colors
        StringBuilder result = new(text.Length); // Pre-allocate memory for speed

        static int hexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        int parseHex(int pos)
        {
            if (pos + 5 >= text.Length) return -1;
            int v = 0;
            for (int k = pos; k <= pos + 5; ++k)
            {
                int d = hexVal(text[k]);
                if (d < 0) return -1;
                v = (v << 4) | d;
            }
            return v;
        }

        for (int i = 0; i < text.Length; ++i)
        {
            if (text[i] == '{' && i + 1 < text.Length && text[i + 1] == '#')
            {
                int rgb = parseHex(i + 2);
                if (rgb >= 0)
                {
                    result.Append(string.Create(CultureInfo.InvariantCulture,
                        $"\u001b[48;2;{(rgb >> 16) & 0xFF};{(rgb >> 8) & 0xFF};{rgb & 0xFF}m"));
                    i += 7;
                    continue;
                }
            }
            if (text[i] == '&' && i + 1 < text.Length && text[i + 1] == '#')
            {
                int rgb = parseHex(i + 2);
                if (rgb >= 0)
                {
                    result.Append(string.Create(CultureInfo.InvariantCulture,
                        $"\u001b[38;2;{(rgb >> 16) & 0xFF};{(rgb >> 8) & 0xFF};{rgb & 0xFF}m"));
                    i += 7;
                    continue;
                }
            }
            if (text[i] == '{' && i + 1 < text.Length)
            {
                char code = text[++i];
                switch (code)
                {
                    case 'x': result.Append("\u001b[40m"); break;  // Black bg
                    case 'X': result.Append("\u001b[100m"); break; // Bright Black bg
                    case 'g': result.Append("\u001b[42m"); break;  // Green bg
                    case 'G': result.Append("\u001b[102m"); break; // Bright Green bg
                    case 'b': result.Append("\u001b[44m"); break;  // Blue bg
                    case 'B': result.Append("\u001b[104m"); break; // Bright Blue bg
                    case 'y': result.Append("\u001b[43m"); break;  // Yellow bg
                    case 'Y': result.Append("\u001b[103m"); break; // Bright Yellow bg
                    case 'r': result.Append("\u001b[41m"); break;  // Red bg
                    case 'R': result.Append("\u001b[101m"); break; // Bright Red bg
                    case 'm': result.Append("\u001b[45m"); break;  // Magenta bg
                    case 'M': result.Append("\u001b[105m"); break; // Bright Magenta bg
                    case 'c': result.Append("\u001b[46m"); break;  // Cyan bg
                    case 'C': result.Append("\u001b[106m"); break; // Bright Cyan bg
                    case 'w': result.Append("\u001b[47m"); break;  // White bg
                    case 'W': result.Append("\u001b[107m"); break; // Bright White bg
                    case 'n': result.Append("\u001b[49m"); break;  // Default bg
                    default:  result.Append('{'); result.Append(code); break; // Not a code, keep it
                }
            }
            else if (text[i] == '&' && i + 1 < text.Length)
            {
                char code = text[++i]; // Peek at the next char and skip it
                switch (code)
                {
                    case 'x': result.Append("\u001b[30m"); break; // Black
                    case 'X': result.Append("\u001b[90m"); break; // Bright Black
                    case 'g': result.Append("\u001b[32m"); break; // Green
                    case 'G': result.Append("\u001b[92m"); break; // Bright Green
                    case 'b': result.Append("\u001b[34m"); break; // Blue
                    case 'B': result.Append("\u001b[94m"); break; // Bright Blue
                    case 'y': result.Append("\u001b[33m"); break; // Yellow
                    case 'Y': result.Append("\u001b[93m"); break; // Bright Yellow
                    case 'r': result.Append("\u001b[31m"); break; // Red
                    case 'R': result.Append("\u001b[91m"); break; // Bright Red
                    case 'm': result.Append("\u001b[35m"); break; // Magenta
                    case 'M': result.Append("\u001b[95m"); break; // Bright Magenta
                    case 'c': result.Append("\u001b[36m"); break; // Cyan
                    case 'C': result.Append("\u001b[96m"); break; // Bright Cyan
                    case 'w': result.Append("\u001b[0m"); break;  // Reset
                    case 'W': result.Append("\u001b[97m"); break; // Bright White
                    case 'd': result.Append("\u001b[29m"); break; // Dark Gray
                    case 'D': result.Append("\u001b[90m"); break; // Dark Gray (alias)
                    case 'n': result.Append("\u001b[33m"); break; // Brown -> dark yellow
                    case 'o': result.Append("\u001b[33m"); break; // Orange -> yellow (closest basic)
                    case 'p': result.Append("\u001b[35m"); break; // Pink -> magenta (closest basic)
                    default:  result.Append('&'); result.Append(code); break; // Not a code, keep it
                }
            }
            else
            {
                result.Append(text[i]);
            }
        }
        return result.ToString();
    }

    public static Direction StringToDirection(string dir)
    {
        return directionMapString.TryGetValue(dir, out Direction direction) ? direction : Direction.None;
    }

    public static string ToLower(string text)
    {
        char[] lowered = new char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            lowered[i] = char.IsAscii(c) ? char.ToLowerInvariant(c) : c;
        }
        return new string(lowered);
    }
}
