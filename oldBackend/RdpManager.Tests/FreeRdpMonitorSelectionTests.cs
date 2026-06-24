using FluentAssertions;
using RdpManager.Core.Entities;
using RdpManager.Core.Enums;
using RdpManager.Core.Models;
using RdpManager.Infrastructure.Services;

namespace RdpManager.Tests;

public sealed class FreeRdpMonitorSelectionTests
{
    [Fact]
    public void All_monitors_mode_uses_detected_left_to_right_ids_as_selected_monitors()
    {
        var display = new ConnectionDisplaySetting
        {
            DisplayMode = DisplayMode.AllMonitors,
            SelectedMonitorIds = []
        };

        FreeRdpMonitorSelection.ApplyRuntimeDetection(display, CreateDetection([1, 3, 2]));

        display.DisplayMode.Should().Be(DisplayMode.SelectedMonitors);
        display.SelectedMonitorIds.Should().Equal(1, 3, 2);
    }

    [Fact]
    public void Selected_monitors_with_all_detected_ids_refreshes_to_detected_order()
    {
        var display = new ConnectionDisplaySetting
        {
            DisplayMode = DisplayMode.SelectedMonitors,
            SelectedMonitorIds = [2, 1, 3]
        };

        FreeRdpMonitorSelection.ApplyRuntimeDetection(display, CreateDetection([1, 3, 2]));

        display.DisplayMode.Should().Be(DisplayMode.SelectedMonitors);
        display.SelectedMonitorIds.Should().Equal(1, 3, 2);
    }

    [Fact]
    public void Selected_subset_is_sorted_by_latest_detected_order()
    {
        var display = new ConnectionDisplaySetting
        {
            DisplayMode = DisplayMode.SelectedMonitors,
            SelectedMonitorIds = [2, 1]
        };

        FreeRdpMonitorSelection.ApplyRuntimeDetection(display, CreateDetection([1, 3, 2]));

        display.DisplayMode.Should().Be(DisplayMode.SelectedMonitors);
        display.SelectedMonitorIds.Should().Equal(1, 2);
    }

    [Fact]
    public void Failed_detection_keeps_existing_display_settings()
    {
        var display = new ConnectionDisplaySetting
        {
            DisplayMode = DisplayMode.AllMonitors,
            SelectedMonitorIds = [2, 1]
        };

        FreeRdpMonitorSelection.ApplyRuntimeDetection(
            display,
            new MonitorDetectionResult([], "no output", false, "Could not parse monitor output."));

        display.DisplayMode.Should().Be(DisplayMode.AllMonitors);
        display.SelectedMonitorIds.Should().Equal(2, 1);
    }

    private static MonitorDetectionResult CreateDetection(int[] monitorIds)
        => new(
            monitorIds
                .Select((id, index) => new MonitorInfo(id, $"Monitor {id}", 2560, 1440, index * 2560, 0, index == 0))
                .ToList(),
            string.Empty,
            true);
}
