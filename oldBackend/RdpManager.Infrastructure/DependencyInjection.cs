using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Services;
using RdpManager.Infrastructure.Data;
using RdpManager.Infrastructure.Security;
using RdpManager.Infrastructure.Services;
using RdpManager.Infrastructure.Settings;

namespace RdpManager.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddRdpManagerInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var dbPath = configuration["Database:Path"];
        if (string.IsNullOrWhiteSpace(dbPath))
        {
            dbPath = GetDefaultDatabasePath();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        var connectionString = $"Data Source={dbPath}";

        services.AddDbContext<RdpManagerDbContext>(options => options.UseSqlite(connectionString));

        services.AddScoped<IConnectionValidator, ConnectionValidator>();
        services.AddScoped<IFreeRdpCommandBuilder, FreeRdpCommandBuilder>();
        services.AddScoped<IMonitorParser, MonitorParser>();
        services.AddScoped<IPortTester, PortTester>();
        services.AddScoped<IPortConnector, TcpPortConnector>();
        if (OperatingSystem.IsMacOS())
        {
            services.AddScoped<ICredentialStore, MacOsKeychainCredentialStore>();
        }
        else if (OperatingSystem.IsWindows())
        {
            services.AddScoped<ICredentialStore, WindowsCredentialStore>();
        }
        else
        {
            services.AddScoped<ICredentialStore, UnsupportedCredentialStore>();
        }
        services.AddScoped<IAppSettingsService, AppSettingsService>();
        services.AddScoped<IFreeRdpBinaryResolver, FreeRdpBinaryResolver>();
        services.AddScoped<IFreeRdpMonitorDetector, FreeRdpMonitorDetector>();
        services.AddScoped<IConnectionLauncher>(provider =>
            OperatingSystem.IsWindows()
                ? ActivatorUtilities.CreateInstance<WindowsNativeRdpProcessLauncher>(provider)
                : ActivatorUtilities.CreateInstance<FreeRdpProcessLauncher>(provider));
        services.AddScoped<ISshTerminalLauncher, MacOsTerminalSshLauncher>();

        return services;
    }

    public static string GetDefaultDatabasePath()
    {
        if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "Application Support", "RdpManager", "rdp-manager.db");
        }

        if (OperatingSystem.IsWindows())
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "RdpManager", "rdp-manager.db");
        }

        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(dataHome))
        {
            return Path.Combine(dataHome, "RdpManager", "rdp-manager.db");
        }

        var homeDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(homeDirectory, ".local", "share", "RdpManager", "rdp-manager.db");
    }
}
