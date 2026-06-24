namespace RdpManager.Core.Models;

public sealed record AppSettingsState(
    string FreeRdpBinaryName,
    string? CustomBinaryPath,
    bool OpenBrowserOnStart,
    string FrontendUrl)
{
    public static AppSettingsState Default { get; } = new("auto", null, false, "http://localhost:5173");
}
