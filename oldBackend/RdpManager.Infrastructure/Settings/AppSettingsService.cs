using Microsoft.EntityFrameworkCore;
using RdpManager.Core.Entities;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Models;
using RdpManager.Infrastructure.Data;

namespace RdpManager.Infrastructure.Settings;

public sealed class AppSettingsService(RdpManagerDbContext dbContext) : IAppSettingsService
{
    private const string BinaryNameKey = "FreeRdpBinaryName";
    private const string CustomBinaryPathKey = "CustomBinaryPath";
    private const string OpenBrowserOnStartKey = "OpenBrowserOnStart";
    private const string FrontendUrlKey = "FrontendUrl";

    public async Task<AppSettingsState> GetAsync(CancellationToken cancellationToken)
    {
        var values = await dbContext.AppSettings.ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);
        var defaults = AppSettingsState.Default;

        return new AppSettingsState(
            values.GetValueOrDefault(BinaryNameKey, defaults.FreeRdpBinaryName),
            values.GetValueOrDefault(CustomBinaryPathKey, defaults.CustomBinaryPath ?? string.Empty),
            bool.TryParse(values.GetValueOrDefault(OpenBrowserOnStartKey), out var openBrowser) ? openBrowser : defaults.OpenBrowserOnStart,
            values.GetValueOrDefault(FrontendUrlKey, defaults.FrontendUrl));
    }

    public async Task<AppSettingsState> UpdateAsync(AppSettingsState settings, CancellationToken cancellationToken)
    {
        await UpsertAsync(BinaryNameKey, settings.FreeRdpBinaryName, cancellationToken);
        await UpsertAsync(CustomBinaryPathKey, settings.CustomBinaryPath ?? string.Empty, cancellationToken);
        await UpsertAsync(OpenBrowserOnStartKey, settings.OpenBrowserOnStart.ToString(), cancellationToken);
        await UpsertAsync(FrontendUrlKey, settings.FrontendUrl, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetAsync(cancellationToken);
    }

    private async Task UpsertAsync(string key, string value, CancellationToken cancellationToken)
    {
        var existing = await dbContext.AppSettings.FirstOrDefaultAsync(setting => setting.Key == key, cancellationToken);
        if (existing is null)
        {
            dbContext.AppSettings.Add(new AppSetting { Key = key, Value = value });
            return;
        }

        existing.Value = value;
    }
}
