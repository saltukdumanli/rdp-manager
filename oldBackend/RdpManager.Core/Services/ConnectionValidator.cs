using System.Net;
using System.Text.RegularExpressions;
using RdpManager.Core.Interfaces;

namespace RdpManager.Core.Services;

public sealed partial class ConnectionValidator : IConnectionValidator
{
    public void ValidateHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new ArgumentException("Host is required.", nameof(host));
        }

        var trimmed = host.Trim();
        if (trimmed.Length > 253 || trimmed.Any(char.IsWhiteSpace) || DangerousTokenRegex().IsMatch(trimmed))
        {
            throw new ArgumentException("Host contains invalid characters.", nameof(host));
        }

        if (IPAddress.TryParse(trimmed, out _))
        {
            return;
        }

        if (Uri.CheckHostName(trimmed) == UriHostNameType.Unknown)
        {
            throw new ArgumentException("Host must be a valid DNS name or IP address.", nameof(host));
        }
    }

    public void ValidateUsername(string username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new ArgumentException("Username is required.", nameof(username));
        }

        if (username.Length > 256 || username.Any(char.IsControl) || DangerousTokenRegex().IsMatch(username))
        {
            throw new ArgumentException("Username contains invalid characters.", nameof(username));
        }
    }

    public void ValidateDomain(string? domain)
    {
        if (string.IsNullOrWhiteSpace(domain))
        {
            return;
        }

        if (domain.Length > 256 || domain.Any(char.IsControl) || DangerousTokenRegex().IsMatch(domain))
        {
            throw new ArgumentException("Domain contains invalid characters.", nameof(domain));
        }
    }

    public void ValidatePort(int port)
    {
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");
        }
    }

    [GeneratedRegex(@"[`$;&|<>]")]
    private static partial Regex DangerousTokenRegex();
}
