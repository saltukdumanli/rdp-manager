namespace RdpManager.Core.Models;

public sealed record FreeRdpCommand(string ExecutablePath, IReadOnlyList<string> Arguments, string Preview)
{
    public FreeRdpCommand WithAdditionalArgument(string argument)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(argument);

        var arguments = Arguments.Concat([argument]).ToList();
        return this with { Arguments = arguments, Preview = $"{Preview} {QuoteForPreview(argument)}" };
    }

    private static string QuoteForPreview(string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }

        if (!value.Any(char.IsWhiteSpace) && !value.Contains('"'))
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }
}
