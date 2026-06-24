using RdpManager.Core.Models;

namespace RdpManager.Core.Interfaces;

public interface IAppSettingsService
{
    Task<AppSettingsState> GetAsync(CancellationToken cancellationToken);
    Task<AppSettingsState> UpdateAsync(AppSettingsState settings, CancellationToken cancellationToken);
}
