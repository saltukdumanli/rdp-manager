using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using RdpManager.Api.Contracts;
using RdpManager.Core.Entities;
using RdpManager.Core.Enums;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Models;
using RdpManager.Infrastructure;
using RdpManager.Infrastructure.Data;

var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = args });

builder.WebHost.UseKestrel();
var apiUrl = Environment.GetEnvironmentVariable("Urls")
    ?? Environment.GetEnvironmentVariable("ASPNETCORE_URLS")
    ?? builder.Configuration["Urls"]
    ?? "http://127.0.0.1:5088";
builder.WebHost.UseUrls(apiUrl);

var databasePath = Environment.GetEnvironmentVariable("Database__Path")
    ?? Environment.GetEnvironmentVariable("Database:Path");
if (!string.IsNullOrWhiteSpace(databasePath))
{
    builder.Configuration["Database:Path"] = databasePath;
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("LocalUi", policy =>
    {
        policy.WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
builder.Services.AddRouting();

builder.Services.AddRdpManagerInfrastructure(builder.Configuration);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

var app = builder.Build();

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Unhandled API error for {context.Request.Method} {context.Request.Path}: {ex}");

        if (context.Response.HasStarted)
        {
            throw;
        }

        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new ApiError { Error = ex.Message });
    }
});

app.UseWebSockets();
app.UseCors("LocalUi");
app.UseDefaultFiles();
app.UseStaticFiles();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RdpManagerDbContext>();
    await EnsureLegacySqliteSchemaAsync(db, CancellationToken.None);
    await db.Database.MigrateAsync();
}

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", utc = DateTimeOffset.UtcNow }));
app.MapGet("/api/runtime", () => Results.Ok(new
{
    apiBaseUrl = apiUrl.TrimEnd('/'),
    platform = CurrentPlatform(),
    rdpClient = OperatingSystem.IsWindows() ? "mstsc" : "freerdp"
}));

app.MapGet("/api/connections", async (
    RdpManagerDbContext db,
    string? search,
    Guid? groupId,
    bool? favorites,
    CancellationToken cancellationToken) =>
{
    var query = db.Connections
        .AsNoTracking()
        .Include(connection => connection.Group)
        .Include(connection => connection.DisplaySettings)
        .AsQueryable();

    if (!string.IsNullOrWhiteSpace(search))
    {
        var term = search.Trim();
        query = query.Where(connection =>
            connection.Name.Contains(term) ||
            connection.Host.Contains(term) ||
            connection.Username.Contains(term));
    }

    if (groupId.HasValue)
    {
        query = query.Where(connection => connection.GroupId == groupId);
    }

    if (favorites == true)
    {
        query = query.Where(connection => connection.IsFavorite);
    }

    var connections = await query.ToListAsync(cancellationToken);
    connections = connections
        .OrderByDescending(connection => connection.IsFavorite)
        .ThenByDescending(connection => connection.UpdatedAt)
        .ToList();

    return Results.Ok(connections.Select(connection => connection.ToDto()));
});

app.MapGet("/api/connections/{id:guid}", async (Guid id, RdpManagerDbContext db, CancellationToken cancellationToken) =>
{
    var connection = await db.Connections
        .AsNoTracking()
        .Include(item => item.Group)
        .Include(item => item.DisplaySettings)
        .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    return connection is null ? Results.NotFound() : Results.Ok(connection.ToDto());
});

app.MapPost("/api/connections", async (
    UpsertConnectionRequest request,
    RdpManagerDbContext db,
    IConnectionValidator validator,
    ICredentialStore credentialStore,
    CancellationToken cancellationToken) =>
{
    try
    {
        ValidateConnectionRequest(request, validator);
        var connection = new Connection { CreatedAt = DateTimeOffset.UtcNow };
        request.ApplyTo(connection);
        connection.DisplaySettings.ConnectionId = connection.Id;

        await ApplyCredentialAsync(connection, request, credentialStore, cancellationToken);
        db.Connections.Add(connection);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Created($"/api/connections/{connection.Id}", connection.ToDto());
    }
    catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException or InvalidOperationException)
    {
        return Results.BadRequest(new ApiError { Error = ex.Message });
    }
});

app.MapPut("/api/connections/{id:guid}", async (
    Guid id,
    UpsertConnectionRequest request,
    RdpManagerDbContext db,
    IConnectionValidator validator,
    ICredentialStore credentialStore,
    CancellationToken cancellationToken) =>
{
    var connection = await db.Connections
        .Include(item => item.DisplaySettings)
        .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    if (connection is null)
    {
        return Results.NotFound();
    }

    try
    {
        ValidateConnectionRequest(request, validator);
        request.ApplyTo(connection);
        await ApplyCredentialAsync(connection, request, credentialStore, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(connection.ToDto());
    }
    catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException or InvalidOperationException)
    {
        return Results.BadRequest(new ApiError { Error = ex.Message });
    }
});

app.MapPost("/api/connections/{id:guid}/clone", async (
    Guid id,
    RdpManagerDbContext db,
    ICredentialStore credentialStore,
    CancellationToken cancellationToken) =>
{
    var source = await db.Connections
        .AsNoTracking()
        .Include(item => item.DisplaySettings)
        .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    if (source is null)
    {
        return Results.NotFound();
    }

    try
    {
        var cloned = await CloneConnectionAsync(source, db, credentialStore, cancellationToken);
        db.Connections.Add(cloned);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Created($"/api/connections/{cloned.Id}", cloned.ToDto());
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new ApiError { Error = ex.Message });
    }
});

app.MapDelete("/api/connections/{id:guid}", async (
    Guid id,
    RdpManagerDbContext db,
    ICredentialStore credentialStore,
    CancellationToken cancellationToken) =>
{
    var connection = await db.Connections.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    if (connection is null)
    {
        return Results.NotFound();
    }

    if (!string.IsNullOrWhiteSpace(connection.CredentialKey))
    {
        await credentialStore.DeletePasswordAsync(connection.CredentialKey, connection.Username, cancellationToken);
    }

    db.Connections.Remove(connection);
    await db.SaveChangesAsync(cancellationToken);
    return Results.NoContent();
});

app.MapGet("/api/groups", async (RdpManagerDbContext db, CancellationToken cancellationToken) =>
{
    var groups = await db.ConnectionGroups
        .AsNoTracking()
        .OrderBy(group => group.Name)
        .ToListAsync(cancellationToken);

    return Results.Ok(groups.Select(group => group.ToDto()));
});

app.MapPost("/api/groups", async (UpsertGroupRequest request, RdpManagerDbContext db, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Name))
    {
        return Results.BadRequest(new ApiError { Error = "Group name is required." });
    }

    var group = new ConnectionGroup
    {
        Name = request.Name.Trim(),
        ParentGroupId = request.ParentGroupId
    };

    db.ConnectionGroups.Add(group);
    await db.SaveChangesAsync(cancellationToken);
    return Results.Created($"/api/groups/{group.Id}", group.ToDto());
});

app.MapPut("/api/groups/{id:guid}", async (Guid id, UpsertGroupRequest request, RdpManagerDbContext db, CancellationToken cancellationToken) =>
{
    var group = await db.ConnectionGroups.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    if (group is null)
    {
        return Results.NotFound();
    }

    if (string.IsNullOrWhiteSpace(request.Name))
    {
        return Results.BadRequest(new ApiError { Error = "Group name is required." });
    }

    group.Name = request.Name.Trim();
    group.ParentGroupId = request.ParentGroupId == group.Id ? null : request.ParentGroupId;
    group.UpdatedAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync(cancellationToken);
    return Results.Ok(group.ToDto());
});

app.MapDelete("/api/groups/{id:guid}", async (Guid id, RdpManagerDbContext db, CancellationToken cancellationToken) =>
{
    var group = await db.ConnectionGroups.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    if (group is null)
    {
        return Results.NotFound();
    }

    db.ConnectionGroups.Remove(group);
    await db.SaveChangesAsync(cancellationToken);
    return Results.NoContent();
});

app.MapGet("/api/settings", async (
    IAppSettingsService settingsService,
    IFreeRdpBinaryResolver binaryResolver,
    CancellationToken cancellationToken) =>
{
    var settings = await settingsService.GetAsync(cancellationToken);
    var binary = await GetRdpClientStatusAsync(binaryResolver, cancellationToken);
    return Results.Ok(settings.ToResponse(binary, CurrentPlatform()));
});

app.MapPut("/api/settings", async (
    AppSettingsRequest request,
    IAppSettingsService settingsService,
    IFreeRdpBinaryResolver binaryResolver,
    CancellationToken cancellationToken) =>
{
    var settings = await settingsService.UpdateAsync(request.ToState(), cancellationToken);
    var binary = await GetRdpClientStatusAsync(binaryResolver, cancellationToken);
    return Results.Ok(settings.ToResponse(binary, CurrentPlatform()));
});

app.MapGet("/api/monitors", async (IFreeRdpMonitorDetector detector, CancellationToken cancellationToken)
    => Results.Ok(await detector.DetectAsync(cancellationToken)));

app.MapPost("/api/connections/{id:guid}/connect", async (
    Guid id,
    ConnectRequest request,
    IConnectionLauncher launcher,
    CancellationToken cancellationToken) =>
{
    try
    {
        return Results.Ok(await launcher.LaunchAsync(id, request.DisplayModeOverride, cancellationToken));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
});

app.MapPost("/api/connections/{id:guid}/test-port", async (
    Guid id,
    RdpManagerDbContext db,
    IPortTester portTester,
    CancellationToken cancellationToken) =>
{
    var connection = await db.Connections.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    if (connection is null)
    {
        return Results.NotFound();
    }

    return Results.Ok(await portTester.TestAsync(connection.Host, connection.Port, TimeSpan.FromSeconds(3), cancellationToken));
});

app.MapPost("/api/connections/{id:guid}/ssh-terminal", async (
    Guid id,
    SshTerminalRequest request,
    ISshTerminalLauncher launcher,
    CancellationToken cancellationToken) =>
{
    try
    {
        return Results.Ok(await launcher.LaunchAsync(id, request.Port.GetValueOrDefault(), cancellationToken));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
    catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException or InvalidOperationException)
    {
        return Results.BadRequest(new ApiError { Error = ex.Message });
    }
});

app.Map("/api/connections/{id:guid}/ssh/ws", HandleSshWebSocketAsync);

app.MapGet("/api/history", async (RdpManagerDbContext db, CancellationToken cancellationToken) =>
{
    var history = await db.ConnectionHistory
        .AsNoTracking()
        .Include(item => item.Connection)
        .ToListAsync(cancellationToken);

    return Results.Ok(history
        .OrderByDescending(item => item.StartedAt)
        .Take(200)
        .Select(item => item.ToDto()));
});

app.MapGet("/api/history/{connectionId:guid}", async (Guid connectionId, RdpManagerDbContext db, CancellationToken cancellationToken) =>
{
    var history = await db.ConnectionHistory
        .AsNoTracking()
        .Include(item => item.Connection)
        .Where(item => item.ConnectionId == connectionId)
        .ToListAsync(cancellationToken);

    return Results.Ok(history
        .OrderByDescending(item => item.StartedAt)
        .Take(100)
        .Select(item => item.ToDto()));
});

app.MapFallbackToFile("index.html");

await MaybeOpenBrowserAsync(app);
await app.RunAsync();

static void ValidateConnectionRequest(UpsertConnectionRequest request, IConnectionValidator validator)
{
    if (string.IsNullOrWhiteSpace(request.Name))
    {
        throw new ArgumentException("Name is required.");
    }

    validator.ValidateHost(request.Host);
    validator.ValidatePort(request.Port == 0 ? DefaultConnectionPort(request.Type) : request.Port);
    validator.ValidateUsername(request.Username);
    validator.ValidateDomain(request.Type == ConnectionType.Rdp ? request.Domain : null);

    if (request.Type != ConnectionType.Ssh)
    {
        return;
    }

    if (request.SshAuthenticationType != SshAuthenticationType.Password && string.IsNullOrWhiteSpace(request.SshPrivateKeyPath))
    {
        throw new ArgumentException("SSH private key path is required for key, certificate, or PPK authentication.");
    }

    if (request.SshAuthenticationType == SshAuthenticationType.Certificate && string.IsNullOrWhiteSpace(request.SshCertificatePath))
    {
        throw new ArgumentException("SSH certificate path is required for certificate authentication.");
    }
}

static int DefaultConnectionPort(ConnectionType type)
    => type == ConnectionType.Ssh ? 22 : 3389;

static async Task HandleSshWebSocketAsync(HttpContext context)
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new ApiError { Error = "Expected a WebSocket request." });
        return;
    }

    if (!Guid.TryParse(context.Request.RouteValues["id"]?.ToString(), out var connectionId))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new ApiError { Error = "Invalid connection id." });
        return;
    }

    var db = context.RequestServices.GetRequiredService<RdpManagerDbContext>();
    var connection = await db.Connections.AsNoTracking().FirstOrDefaultAsync(
        item => item.Id == connectionId,
        context.RequestAborted);

    if (connection is null)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsJsonAsync(new ApiError { Error = "Connection was not found." });
        return;
    }

    if (connection.Type != ConnectionType.Ssh)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new ApiError { Error = "Connection type is not SSH." });
        return;
    }

    var credentialStore = context.RequestServices.GetRequiredService<ICredentialStore>();
    var savedSecret = !string.IsNullOrWhiteSpace(connection.CredentialKey)
        ? await credentialStore.GetPasswordAsync(connection.CredentialKey, connection.Username, context.RequestAborted)
        : null;

    using var webSocket = await context.WebSockets.AcceptWebSocketAsync();
    await BridgeSshProcessAsync(webSocket, connection, savedSecret, context.RequestAborted);
}

static async Task BridgeSshProcessAsync(
    WebSocket webSocket,
    Connection connection,
    string? savedSecret,
    CancellationToken cancellationToken)
{
    var temporaryFiles = new List<string>();
    ProcessStartInfo startInfo;
    try
    {
        startInfo = await BuildSshStartInfoAsync(connection, temporaryFiles, cancellationToken);
    }
    catch (Exception ex)
    {
        await SendTerminalTextAsync(webSocket, $"{ex.Message}\r\n", cancellationToken);
        return;
    }

    using var process = new Process
    {
        StartInfo = startInfo,
        EnableRaisingEvents = true
    };

    try
    {
        if (!process.Start())
        {
            await SendTerminalTextAsync(webSocket, "SSH process could not be started.\r\n", cancellationToken);
            CleanupTemporaryFiles(temporaryFiles);
            return;
        }
    }
    catch (Exception ex)
    {
        await SendTerminalTextAsync(webSocket, $"SSH process could not be started: {ex.Message}\r\n", cancellationToken);
        CleanupTemporaryFiles(temporaryFiles);
        return;
    }

    await SendTerminalTextAsync(
        webSocket,
        $"Connecting to {connection.Username}@{connection.Host}:{connection.Port}...\r\n",
        cancellationToken);

    using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    var promptState = new[] { false };
    var outputTask = PumpProcessOutputAsync(process.StandardOutput, webSocket, process, savedSecret, promptState, linkedCts.Token);
    var errorTask = PumpProcessOutputAsync(process.StandardError, webSocket, process, savedSecret, promptState, linkedCts.Token);
    var inputTask = PumpWebSocketInputAsync(webSocket, process, linkedCts.Token);
    var exitTask = process.WaitForExitAsync(linkedCts.Token);

    await Task.WhenAny(inputTask, exitTask);
    linkedCts.Cancel();

    if (!process.HasExited)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch
        {
            // The process may already have exited while the socket was closing.
        }
    }

    await WaitQuietlyAsync(outputTask);
    await WaitQuietlyAsync(errorTask);

    if (webSocket.State is WebSocketState.Open or WebSocketState.CloseReceived)
    {
        await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "SSH session ended", CancellationToken.None);
    }

    CleanupTemporaryFiles(temporaryFiles);
}

static void CleanupTemporaryFiles(IEnumerable<string> temporaryFiles)
{
    foreach (var temporaryFile in temporaryFiles)
    {
        try
        {
            File.Delete(temporaryFile);
        }
        catch
        {
            // Temporary converted key cleanup is best-effort.
        }
    }
}

static async Task<ProcessStartInfo> BuildSshStartInfoAsync(
    Connection connection,
    List<string> temporaryFiles,
    CancellationToken cancellationToken)
{
    var sshPath = File.Exists("/usr/bin/ssh") ? "/usr/bin/ssh" : "ssh";
    var port = connection.Port == 0 ? 22 : connection.Port;
    var identityPath = connection.SshAuthenticationType switch
    {
        SshAuthenticationType.PrivateKey or SshAuthenticationType.Certificate => ExpandHome(connection.SshPrivateKeyPath),
        SshAuthenticationType.Ppk => await ConvertPpkToOpenSshKeyAsync(connection.SshPrivateKeyPath, temporaryFiles, cancellationToken),
        _ => null
    };

    var startInfo = new ProcessStartInfo
    {
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardOutputEncoding = Encoding.UTF8,
        StandardErrorEncoding = Encoding.UTF8
    };

    if (OperatingSystem.IsMacOS() && File.Exists("/usr/bin/script"))
    {
        startInfo.FileName = "/usr/bin/script";
        startInfo.ArgumentList.Add("-q");
        startInfo.ArgumentList.Add("/dev/null");
        startInfo.ArgumentList.Add(sshPath);
    }
    else
    {
        startInfo.FileName = sshPath;
    }

    startInfo.ArgumentList.Add("-tt");
    if (!string.IsNullOrWhiteSpace(identityPath))
    {
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add(identityPath);
    }

    if (connection.SshAuthenticationType == SshAuthenticationType.Certificate)
    {
        var certificatePath = ExpandHome(connection.SshCertificatePath);
        if (string.IsNullOrWhiteSpace(certificatePath))
        {
            throw new InvalidOperationException("SSH certificate path is required.");
        }

        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add($"CertificateFile={certificatePath}");
    }

    startInfo.ArgumentList.Add("-p");
    startInfo.ArgumentList.Add(port.ToString());
    startInfo.ArgumentList.Add("-l");
    startInfo.ArgumentList.Add(connection.Username);
    startInfo.ArgumentList.Add("--");
    startInfo.ArgumentList.Add(connection.Host);
    startInfo.Environment["TERM"] = "xterm-256color";
    startInfo.Environment["LANG"] = "en_US.UTF-8";
    startInfo.Environment["LC_ALL"] = "en_US.UTF-8";

    return startInfo;
}

static async Task<string> ConvertPpkToOpenSshKeyAsync(
    string? ppkPath,
    List<string> temporaryFiles,
    CancellationToken cancellationToken)
{
    var expandedPpkPath = ExpandHome(ppkPath);
    if (string.IsNullOrWhiteSpace(expandedPpkPath))
    {
        throw new InvalidOperationException("PPK file path is required.");
    }

    var puttygen = ResolveExecutable("puttygen");
    if (puttygen is null)
    {
        throw new InvalidOperationException("PPK authentication requires puttygen. Install it with `brew install putty`, or convert the PPK to an OpenSSH key.");
    }

    var temporaryKey = Path.Combine(Path.GetTempPath(), $"rdp-manager-{Guid.NewGuid():N}.key");
    var startInfo = new ProcessStartInfo(puttygen)
    {
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    startInfo.ArgumentList.Add(expandedPpkPath);
    startInfo.ArgumentList.Add("-O");
    startInfo.ArgumentList.Add("private-openssh");
    startInfo.ArgumentList.Add("-o");
    startInfo.ArgumentList.Add(temporaryKey);

    using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("puttygen could not be started.");
    var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
    var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
    await process.WaitForExitAsync(cancellationToken);
    var output = await outputTask;
    var error = await errorTask;

    if (process.ExitCode != 0)
    {
        throw new InvalidOperationException($"PPK conversion failed: {(string.IsNullOrWhiteSpace(error) ? output : error).Trim()}");
    }

    if (!File.Exists(temporaryKey))
    {
        throw new InvalidOperationException("PPK conversion did not produce an OpenSSH key.");
    }

    try
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temporaryKey, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }
    catch
    {
        // chmod is a hardening step; OpenSSH can still report if permissions are unacceptable.
    }

    temporaryFiles.Add(temporaryKey);
    return temporaryKey;
}

static string? ExpandHome(string? path)
{
    if (string.IsNullOrWhiteSpace(path))
    {
        return null;
    }

    var trimmed = path.Trim();
    if (trimmed == "~")
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    return trimmed.StartsWith("~/", StringComparison.Ordinal)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), trimmed[2..])
        : trimmed;
}

static string? ResolveExecutable(string executableName)
{
    var pathValue = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
    var candidateDirectories = pathValue.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Concat(["/opt/homebrew/bin", "/usr/local/bin", "/usr/bin", "/bin"]);

    foreach (var directory in candidateDirectories.Distinct(StringComparer.Ordinal))
    {
        var candidate = Path.Combine(directory, executableName);
        if (File.Exists(candidate))
        {
            return candidate;
        }
    }

    return null;
}

static async Task PumpProcessOutputAsync(
    StreamReader reader,
    WebSocket webSocket,
    Process process,
    string? savedSecret,
    bool[] promptState,
    CancellationToken cancellationToken)
{
    var buffer = new char[4096];

    try
    {
        while (!cancellationToken.IsCancellationRequested && webSocket.State == WebSocketState.Open)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
            if (read == 0)
            {
                return;
            }

            var text = new string(buffer, 0, read);
            await SendTerminalTextAsync(webSocket, text, cancellationToken);

            if (!string.IsNullOrEmpty(savedSecret)
                && !promptState[0]
                && !process.HasExited
                && IsSecretPrompt(text))
            {
                promptState[0] = true;
                await process.StandardInput.WriteLineAsync(savedSecret.AsMemory(), cancellationToken);
                await process.StandardInput.FlushAsync(cancellationToken);
            }
        }
    }
    catch (OperationCanceledException)
    {
        // Normal shutdown path.
    }
    catch (ObjectDisposedException)
    {
        // The process streams can close before the socket close completes.
    }
}

static bool IsSecretPrompt(string text)
{
    var lower = text.ToLowerInvariant();
    return lower.Contains("password:", StringComparison.Ordinal)
        || lower.Contains("passphrase", StringComparison.Ordinal);
}

static async Task PumpWebSocketInputAsync(WebSocket webSocket, Process process, CancellationToken cancellationToken)
{
    var buffer = new byte[4096];

    try
    {
        while (!cancellationToken.IsCancellationRequested && webSocket.State == WebSocketState.Open && !process.HasExited)
        {
            var message = new StringBuilder();
            WebSocketReceiveResult result;
            do
            {
                result = await webSocket.ReceiveAsync(buffer, cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                message.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
            } while (!result.EndOfMessage);

            if (message.Length > 0 && !process.HasExited)
            {
                await process.StandardInput.WriteAsync(message.ToString().AsMemory(), cancellationToken);
                await process.StandardInput.FlushAsync(cancellationToken);
            }
        }
    }
    catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or InvalidOperationException or IOException)
    {
        // Socket/process shutdown can race with user input.
    }
}

static async Task SendTerminalTextAsync(WebSocket webSocket, string text, CancellationToken cancellationToken)
{
    if (webSocket.State != WebSocketState.Open)
    {
        return;
    }

    var payload = Encoding.UTF8.GetBytes(text);
    await webSocket.SendAsync(payload, WebSocketMessageType.Text, true, cancellationToken);
}

static async Task WaitQuietlyAsync(Task task)
{
    try
    {
        await task.WaitAsync(TimeSpan.FromSeconds(1));
    }
    catch
    {
        // Best-effort drain only.
    }
}

static async Task EnsureLegacySqliteSchemaAsync(RdpManagerDbContext db, CancellationToken cancellationToken)
{
    if (!await SqliteTableExistsAsync(db, "Connections", cancellationToken))
    {
        return;
    }

    var addedConnectionType = await AddSqliteColumnIfMissingAsync(
        db,
        "Connections",
        "Type",
        "\"Type\" TEXT NOT NULL DEFAULT 'Rdp'",
        cancellationToken);

    var addedSshAuthFields = false;
    addedSshAuthFields |= await AddSqliteColumnIfMissingAsync(
        db,
        "Connections",
        "SshAuthenticationType",
        "\"SshAuthenticationType\" TEXT NOT NULL DEFAULT 'Password'",
        cancellationToken);
    addedSshAuthFields |= await AddSqliteColumnIfMissingAsync(
        db,
        "Connections",
        "SshPrivateKeyPath",
        "\"SshPrivateKeyPath\" TEXT NULL",
        cancellationToken);
    addedSshAuthFields |= await AddSqliteColumnIfMissingAsync(
        db,
        "Connections",
        "SshCertificatePath",
        "\"SshCertificatePath\" TEXT NULL",
        cancellationToken);

    var addedFullscreenFloatbar = false;
    if (await SqliteTableExistsAsync(db, "ConnectionDisplaySettings", cancellationToken))
    {
        addedFullscreenFloatbar = await AddSqliteColumnIfMissingAsync(
            db,
            "ConnectionDisplaySettings",
            "EnableFullscreenFloatbar",
            "\"EnableFullscreenFloatbar\" INTEGER NOT NULL DEFAULT 1",
            cancellationToken);
    }

    if (await SqliteTableExistsAsync(db, "__EFMigrationsHistory", cancellationToken))
    {
        if (addedConnectionType)
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT OR IGNORE INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                VALUES ('20260623114000_AddConnectionType', '8.0.11');
                """,
                cancellationToken);
        }

        if (addedSshAuthFields)
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT OR IGNORE INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                VALUES ('20260623162000_AddSshAuthenticationFields', '8.0.11');
                """,
                cancellationToken);
        }

        if (addedFullscreenFloatbar)
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT OR IGNORE INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                VALUES ('20260624103000_AddFullscreenFloatbar', '8.0.11');
                """,
                cancellationToken);
        }
    }
}

static async Task<bool> AddSqliteColumnIfMissingAsync(
    RdpManagerDbContext db,
    string tableName,
    string columnName,
    string columnDefinition,
    CancellationToken cancellationToken)
{
    if (await SqliteColumnExistsAsync(db, tableName, columnName, cancellationToken))
    {
        return false;
    }

    await db.Database.ExecuteSqlRawAsync(
        $"""ALTER TABLE "{tableName.Replace("\"", "\"\"")}" ADD COLUMN {columnDefinition};""",
        cancellationToken);
    return true;
}

static async Task<bool> SqliteTableExistsAsync(RdpManagerDbContext db, string tableName, CancellationToken cancellationToken)
{
    var connection = db.Database.GetDbConnection();
    if (connection.State != System.Data.ConnectionState.Open)
    {
        await connection.OpenAsync(cancellationToken);
    }

    await using var command = connection.CreateCommand();
    command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name LIMIT 1;";
    var parameter = command.CreateParameter();
    parameter.ParameterName = "$name";
    parameter.Value = tableName;
    command.Parameters.Add(parameter);

    return await command.ExecuteScalarAsync(cancellationToken) is not null;
}

static async Task<bool> SqliteColumnExistsAsync(
    RdpManagerDbContext db,
    string tableName,
    string columnName,
    CancellationToken cancellationToken)
{
    var connection = db.Database.GetDbConnection();
    if (connection.State != System.Data.ConnectionState.Open)
    {
        await connection.OpenAsync(cancellationToken);
    }

    await using var command = connection.CreateCommand();
    command.CommandText = $"""PRAGMA table_info("{tableName.Replace("\"", "\"\"")}");""";

    await using var reader = await command.ExecuteReaderAsync(cancellationToken);
    while (await reader.ReadAsync(cancellationToken))
    {
        if (string.Equals(reader["name"]?.ToString(), columnName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
    }

    return false;
}

static async Task<Connection> CloneConnectionAsync(
    Connection source,
    RdpManagerDbContext db,
    ICredentialStore credentialStore,
    CancellationToken cancellationToken)
{
    var now = DateTimeOffset.UtcNow;
    var clone = new Connection
    {
        Name = await BuildCloneNameAsync(db, source.Name, cancellationToken),
        Type = source.Type,
        Host = source.Host,
        Port = source.Port,
        Domain = source.Domain,
        Username = source.Username,
        SshAuthenticationType = source.SshAuthenticationType,
        SshPrivateKeyPath = source.SshPrivateKeyPath,
        SshCertificatePath = source.SshCertificatePath,
        GroupId = source.GroupId,
        Tags = source.Tags.ToList(),
        Notes = source.Notes,
        IsFavorite = source.IsFavorite,
        CreatedAt = now,
        UpdatedAt = now
    };

    clone.DisplaySettings = CloneDisplaySettings(source.DisplaySettings, clone.Id);

    if (!string.IsNullOrWhiteSpace(source.CredentialKey))
    {
        var password = await credentialStore.GetPasswordAsync(source.CredentialKey, source.Username, cancellationToken);
        if (password is null)
        {
            throw new InvalidOperationException("Saved password could not be read from macOS Keychain.");
        }

        clone.CredentialKey = Guid.NewGuid().ToString("N");
        await credentialStore.SavePasswordAsync(clone.CredentialKey, clone.Username, password, cancellationToken);
    }

    return clone;
}

static ConnectionDisplaySetting CloneDisplaySettings(ConnectionDisplaySetting source, Guid connectionId)
    => new()
    {
        ConnectionId = connectionId,
        DisplayMode = source.DisplayMode,
        SelectedMonitorIds = source.SelectedMonitorIds.ToList(),
        ResolutionMode = source.ResolutionMode,
        Width = source.Width,
        Height = source.Height,
        EnableClipboard = source.EnableClipboard,
        EnableAudio = source.EnableAudio,
        EnableDriveRedirection = source.EnableDriveRedirection,
        EnableSmartSizing = source.EnableSmartSizing,
        EnableFullscreenFloatbar = source.EnableFullscreenFloatbar,
        IgnoreCertificateWarning = source.IgnoreCertificateWarning,
        CustomArguments = source.CustomArguments
    };

static async Task<string> BuildCloneNameAsync(RdpManagerDbContext db, string sourceName, CancellationToken cancellationToken)
{
    var baseName = $"{sourceName.Trim()} copy";
    var existingNames = await db.Connections
        .AsNoTracking()
        .Where(connection => connection.Name == baseName || connection.Name.StartsWith(baseName + " "))
        .Select(connection => connection.Name)
        .ToListAsync(cancellationToken);
    var existing = existingNames.ToHashSet(StringComparer.OrdinalIgnoreCase);

    if (!existing.Contains(baseName))
    {
        return baseName;
    }

    for (var index = 2; index < int.MaxValue; index++)
    {
        var candidate = $"{baseName} {index}";
        if (!existing.Contains(candidate))
        {
            return candidate;
        }
    }

    throw new InvalidOperationException("Could not generate a unique clone name.");
}

static async Task ApplyCredentialAsync(Connection connection, UpsertConnectionRequest request, ICredentialStore credentialStore, CancellationToken cancellationToken)
{
    if (request.SavePassword && !string.IsNullOrEmpty(request.Password))
    {
        connection.CredentialKey ??= Guid.NewGuid().ToString("N");
        await credentialStore.SavePasswordAsync(connection.CredentialKey, connection.Username, request.Password, cancellationToken);
        return;
    }

    if (!request.SavePassword && !string.IsNullOrWhiteSpace(connection.CredentialKey))
    {
        await credentialStore.DeletePasswordAsync(connection.CredentialKey, connection.Username, cancellationToken);
        connection.CredentialKey = null;
    }
}

static async Task<BinaryResolutionResult> GetRdpClientStatusAsync(IFreeRdpBinaryResolver binaryResolver, CancellationToken cancellationToken)
{
    if (!OperatingSystem.IsWindows())
    {
        return await binaryResolver.ResolveAsync(cancellationToken);
    }

    var checkedPaths = new List<string>();
    var executable = ResolveWindowsExecutable("mstsc.exe", checkedPaths);
    return executable is null
        ? new BinaryResolutionResult(
            "mstsc.exe",
            null,
            false,
            "Windows Remote Desktop client (mstsc.exe) was not found.",
            checkedPaths)
        : new BinaryResolutionResult("mstsc.exe", executable, true, string.Empty, checkedPaths);
}

static string CurrentPlatform()
{
    if (OperatingSystem.IsWindows())
    {
        return "windows";
    }

    if (OperatingSystem.IsMacOS())
    {
        return "macos";
    }

    if (OperatingSystem.IsLinux())
    {
        return "linux";
    }

    return "unknown";
}

static string? ResolveWindowsExecutable(string executableName, List<string> checkedPaths)
{
    var pathValue = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
    var candidateDirectories = pathValue
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .ToList();

    var systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
    if (!string.IsNullOrWhiteSpace(systemDirectory))
    {
        candidateDirectories.Add(systemDirectory);
    }

    foreach (var directory in candidateDirectories.Distinct(StringComparer.OrdinalIgnoreCase))
    {
        var candidate = Path.Combine(directory, executableName);
        checkedPaths.Add(candidate);
        if (File.Exists(candidate))
        {
            return candidate;
        }
    }

    return null;
}

static async Task MaybeOpenBrowserAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var settings = await scope.ServiceProvider.GetRequiredService<IAppSettingsService>().GetAsync(CancellationToken.None);
    var envOverride = Environment.GetEnvironmentVariable("RDP_MANAGER_OPEN_BROWSER");
    var frontendUrl = Environment.GetEnvironmentVariable("RDP_MANAGER_FRONTEND_URL") ?? settings.FrontendUrl;
    var shouldOpen = bool.TryParse(envOverride, out var overrideOpenBrowser)
        ? overrideOpenBrowser
        : settings.OpenBrowserOnStart;

    if (!shouldOpen)
    {
        return;
    }

    app.Lifetime.ApplicationStarted.Register(() =>
    {
        _ = Task.Run(() =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("open")
                {
                    UseShellExecute = false,
                    ArgumentList = { frontendUrl }
                });
            }
            catch
            {
                // Browser launch is a convenience only; API startup must not fail if macOS open is unavailable.
            }
        });
    });
}
