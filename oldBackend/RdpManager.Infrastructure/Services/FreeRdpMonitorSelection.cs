using RdpManager.Core.Entities;
using RdpManager.Core.Enums;
using RdpManager.Core.Models;

namespace RdpManager.Infrastructure.Services;

public static class FreeRdpMonitorSelection
{
    public static bool RequiresRuntimeDetection(ConnectionDisplaySetting display)
        => display.DisplayMode is DisplayMode.AllMonitors or DisplayMode.SelectedMonitors;

    public static void ApplyRuntimeDetection(ConnectionDisplaySetting display, MonitorDetectionResult detection)
    {
        if (!detection.Parsed || detection.Monitors.Count == 0)
        {
            return;
        }

        var detectedMonitorIds = detection.Monitors.Select(monitor => monitor.Id).ToList();

        if (display.DisplayMode == DisplayMode.AllMonitors || HasSameMonitorSet(display.SelectedMonitorIds, detectedMonitorIds))
        {
            display.DisplayMode = DisplayMode.SelectedMonitors;
            display.SelectedMonitorIds = detectedMonitorIds;
            return;
        }

        if (display.DisplayMode != DisplayMode.SelectedMonitors)
        {
            return;
        }

        var orderByMonitorId = detectedMonitorIds
            .Select((id, index) => new { id, index })
            .ToDictionary(item => item.id, item => item.index);

        display.SelectedMonitorIds = display.SelectedMonitorIds
            .Distinct()
            .OrderBy(id => orderByMonitorId.TryGetValue(id, out var index) ? index : int.MaxValue)
            .ThenBy(id => id)
            .ToList();
    }

    private static bool HasSameMonitorSet(IReadOnlyCollection<int> selectedMonitorIds, IReadOnlyCollection<int> detectedMonitorIds)
        => selectedMonitorIds.Count == detectedMonitorIds.Count && selectedMonitorIds.ToHashSet().SetEquals(detectedMonitorIds);
}
