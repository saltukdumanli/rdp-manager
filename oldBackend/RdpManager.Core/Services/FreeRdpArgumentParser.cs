namespace RdpManager.Core.Services;

public static class FreeRdpArgumentParser
{
    private static readonly HashSet<string> AllowedExactArguments = new(StringComparer.OrdinalIgnoreCase)
    {
        "/sound",
        "/microphone",
        "/printer",
        "/smart-sizing",
        "/gfx",
        "/network:auto",
        "/network:lan",
        "/network:wan",
        "/network:broadband",
        "/network:modem",
        "/clipboard",
        "/clipboard:direction-to:all",
        "/clipboard:direction-to:local",
        "/clipboard:direction-to:remote",
        "/clipboard:direction-to:off",
        "/clipboard:direction-to:all,files-to:all",
        "/clipboard:files-to:all",
        "/clipboard:files-to:local",
        "/clipboard:files-to:remote",
        "/clipboard:files-to:off",
        "+clipboard",
        "-clipboard",
        "+drives",
        "-drives",
        "+home-drive",
        "-home-drive"
    };

    private static readonly string[] AllowedPrefixes =
    [
        "/bpp:",
        "/kbd:",
        "/scale:",
        "/scale-desktop:",
        "/scale-device:",
        "/sec:",
        "/timeout:",
        "/drive:"
    ];

    public static IReadOnlyList<string> ParseAllowed(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        var tokens = Tokenize(value);
        foreach (var token in tokens)
        {
            if (token.IndexOfAny(['\r', '\n', '\0', ';', '&', '|', '`', '$', '<', '>']) >= 0)
            {
                throw new ArgumentException($"Custom argument '{token}' contains unsafe characters.");
            }

            if (AllowedExactArguments.Contains(token))
            {
                continue;
            }

            if (AllowedPrefixes.Any(prefix => token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            throw new ArgumentException($"Custom argument '{token}' is not in the allowlist.");
        }

        return tokens;
    }

    private static List<string> Tokenize(string value)
    {
        var tokens = new List<string>();
        var current = new List<char>();
        char? quote = null;

        foreach (var ch in value)
        {
            if (quote.HasValue)
            {
                if (ch == quote.Value)
                {
                    quote = null;
                    continue;
                }

                current.Add(ch);
                continue;
            }

            if (ch is '"' or '\'')
            {
                quote = ch;
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                AddToken(tokens, current);
                continue;
            }

            current.Add(ch);
        }

        if (quote.HasValue)
        {
            throw new ArgumentException("Custom arguments contain an unterminated quote.");
        }

        AddToken(tokens, current);
        return tokens;
    }

    private static void AddToken(List<string> tokens, List<char> current)
    {
        if (current.Count == 0)
        {
            return;
        }

        tokens.Add(new string(current.ToArray()));
        current.Clear();
    }
}
