using RdpManager.Core.Enums;

namespace RdpManager.Core.Entities;

public sealed class ConnectionDisplaySetting
{
    public Guid ConnectionId { get; set; }
    public DisplayMode DisplayMode { get; set; } = DisplayMode.Windowed;
    public List<int> SelectedMonitorIds { get; set; } = [];
    public ResolutionMode ResolutionMode { get; set; } = ResolutionMode.Dynamic;
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public bool EnableClipboard { get; set; } = true;
    public bool EnableAudio { get; set; }
    public bool EnableDriveRedirection { get; set; }
    public bool EnableSmartSizing { get; set; }
    public bool EnableFullscreenFloatbar { get; set; } = true;
    public bool IgnoreCertificateWarning { get; set; }
    public string? CustomArguments { get; set; }

    public Connection? Connection { get; set; }
}
