using OneCAdmin.Core.Models;
using OneCAdmin.Core.Platform;

namespace OneCAdmin.Core.Rac;

/// <summary>
/// Реализация IClusterProvider поверх утилит rac/ras: поднимает ras.exe нужной версии
/// как дочерний процесс и общается с кластером через rac.exe той же версии.
/// </summary>
public sealed class RacClusterProvider : IClusterProvider
{
    private readonly ClusterConnection _connection;
    private readonly RacClient _rac;
    private readonly string _rasPath;
    private RasGateway? _gateway;
    private readonly object _gatewayLock = new();

    public RacClusterProvider(ClusterConnection connection, PlatformInstallation platform)
    {
        _connection = connection;
        _rasPath = platform.RasPath;
        _rac = new RacClient(platform.RacPath);
    }

    private string RasAddress
    {
        get
        {
            lock (_gatewayLock)
            {
                _gateway ??= RasGateway.Start(_rasPath, _connection.AgentHost, _connection.AgentPort);
                return _gateway.Address;
            }
        }
    }

    private string AuthSuffix
    {
        get
        {
            var suffix = "";
            if (!string.IsNullOrEmpty(_connection.ClusterUser))
                suffix += $" --cluster-user=\"{_connection.ClusterUser}\"";
            if (!string.IsNullOrEmpty(_connection.ClusterPassword))
                suffix += $" --cluster-pwd=\"{_connection.ClusterPassword}\"";
            return suffix;
        }
    }

    private string InfobaseAuthSuffix
    {
        get
        {
            var suffix = "";
            if (!string.IsNullOrEmpty(_connection.InfobaseUser))
                suffix += $" --infobase-user=\"{_connection.InfobaseUser}\"";
            if (!string.IsNullOrEmpty(_connection.InfobasePassword))
                suffix += $" --infobase-pwd=\"{_connection.InfobasePassword}\"";
            return suffix;
        }
    }

    // ---------- кластер ----------

    public async Task<IReadOnlyList<ClusterInfo>> ListClustersAsync(CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress, $"cluster list{AuthSuffix}", cancellationToken);
        return RacOutputParser.Parse(output)
            .Select(ClusterInfo.FromRecord)
            .ToList();
    }

    public async Task<EntityInfo> GetClusterInfoAsync(string clusterId, CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress, $"cluster info --cluster={clusterId}{AuthSuffix}", cancellationToken);
        return EntityInfo.FromRecord(First(output, "кластер"), "cluster");
    }

    public async Task UpdateClusterAsync(string clusterId, IReadOnlyDictionary<string, string> changes, CancellationToken cancellationToken = default)
    {
        await _rac.RunAsync(RasAddress,
            $"cluster update --cluster={clusterId}{Options(changes)}{AuthSuffix}", cancellationToken);
    }

    // ---------- сеансы ----------

    public async Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(string clusterId, CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress, $"session list --cluster={clusterId}{AuthSuffix}", cancellationToken);
        return RacOutputParser.Parse(output)
            .Select(SessionInfo.FromRecord)
            .ToList();
    }

    public async Task TerminateSessionAsync(string clusterId, string sessionId, CancellationToken cancellationToken = default)
    {
        await _rac.RunAsync(RasAddress, $"session terminate --cluster={clusterId} --session={sessionId}{AuthSuffix}", cancellationToken);
    }

    // ---------- информационные базы ----------

    public async Task<IReadOnlyList<InfobaseInfo>> ListInfobasesAsync(string clusterId, CancellationToken cancellationToken = default)
    {
        // Единого списка баз у rac нет: на 8.3.17 и 8.3.27 команды "infobase list" нет
        // (rac молча печатает справку в stderr с кодом 0, stdout пуст), там используется
        // "infobase summary list". Пустой результат — тоже повод попробовать fallback.
        string output;
        try
        {
            output = await _rac.RunAsync(RasAddress, $"infobase list --cluster={clusterId}{AuthSuffix}", cancellationToken);
            if (output.Contains("Использование") || RacOutputParser.Parse(output).Count == 0)
                throw new RacException("нет команды infobase list");
        }
        catch (RacException)
        {
            output = await _rac.RunAsync(RasAddress, $"infobase summary list --cluster={clusterId}{AuthSuffix}", cancellationToken);
        }

        return RacOutputParser.Parse(output)
            .Select(InfobaseInfo.FromRecord)
            .ToList();
    }

    public async Task<InfobaseInfo> GetInfobaseAsync(string clusterId, string infobaseId, CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress,
            $"infobase info --cluster={clusterId} --infobase={infobaseId}{AuthSuffix}{InfobaseAuthSuffix}", cancellationToken);
        var record = RacOutputParser.Parse(output).FirstOrDefault()
            ?? throw new RacException("rac не вернул данные по информационной базе");
        return InfobaseInfo.FromRecord(record);
    }

    public async Task UpdateInfobaseAsync(string clusterId, string infobaseId, IReadOnlyDictionary<string, string> changes, CancellationToken cancellationToken = default)
    {
        await _rac.RunAsync(RasAddress,
            $"infobase update --cluster={clusterId} --infobase={infobaseId}{Options(changes)}{AuthSuffix}{InfobaseAuthSuffix}", cancellationToken);
    }

    public Task SetMaintenanceAsync(string clusterId, MaintenanceSettings settings, CancellationToken cancellationToken = default)
    {
        var changes = new Dictionary<string, string>
        {
            ["sessions-deny"] = settings.DenySessions ? "on" : "off",
            ["scheduled-jobs-deny"] = settings.DenyScheduledJobs ? "on" : "off",
        };
        if (settings.DenySessions)
        {
            if (settings.From is { } from)
                changes["denied-from"] = from.ToString("yyyy-MM-ddTHH:mm:ss");
            if (settings.To is { } to)
                changes["denied-to"] = to.ToString("yyyy-MM-ddTHH:mm:ss");
            if (!string.IsNullOrEmpty(settings.Message))
                changes["denied-message"] = settings.Message;
            if (!string.IsNullOrEmpty(settings.PermissionCode))
                changes["permission-code"] = settings.PermissionCode;
        }
        return UpdateInfobaseAsync(clusterId, settings.InfobaseId, changes, cancellationToken);
    }

    // ---------- соединения ----------

    public async Task<IReadOnlyList<ConnectionInfo>> ListConnectionsAsync(string clusterId, CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress, $"connection list --cluster={clusterId}{AuthSuffix}", cancellationToken);
        return RacOutputParser.Parse(output)
            .Select(ConnectionInfo.FromRecord)
            .ToList();
    }

    public async Task DisconnectAsync(string clusterId, string processId, string connectionId, CancellationToken cancellationToken = default)
    {
        await _rac.RunAsync(RasAddress,
            $"connection disconnect --cluster={clusterId} --process={processId} --connection={connectionId}{AuthSuffix}{InfobaseAuthSuffix}",
            cancellationToken);
    }

    // ---------- блокировки ----------

    public async Task<IReadOnlyList<EntityInfo>> ListLocksAsync(string clusterId, CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress, $"lock list --cluster={clusterId}{AuthSuffix}", cancellationToken);
        return RacOutputParser.Parse(output)
            .Select(r => EntityInfo.FromRecord(r, "object"))
            .ToList();
    }

    // ---------- рабочие процессы ----------

    public async Task<IReadOnlyList<ProcessInfo>> ListProcessesAsync(string clusterId, CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress, $"process list --cluster={clusterId}{AuthSuffix}", cancellationToken);
        return RacOutputParser.Parse(output)
            .Select(ProcessInfo.FromRecord)
            .ToList();
    }

    public async Task<EntityInfo> GetProcessInfoAsync(string clusterId, string processId, CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress, $"process info --cluster={clusterId} --process={processId}{AuthSuffix}", cancellationToken);
        return EntityInfo.FromRecord(First(output, "рабочий процесс"), "process");
    }

    // ---------- рабочие серверы ----------

    public async Task<IReadOnlyList<EntityInfo>> ListServersAsync(string clusterId, CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress, $"server list --cluster={clusterId}{AuthSuffix}", cancellationToken);
        return RacOutputParser.Parse(output)
            .Select(r => EntityInfo.FromRecord(r, "server"))
            .ToList();
    }

    public async Task<EntityInfo> GetServerInfoAsync(string clusterId, string serverId, CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress, $"server info --cluster={clusterId} --server={serverId}{AuthSuffix}", cancellationToken);
        return EntityInfo.FromRecord(First(output, "рабочий сервер"), "server");
    }

    public async Task UpdateServerAsync(string clusterId, string serverId, IReadOnlyDictionary<string, string> changes, CancellationToken cancellationToken = default)
    {
        await _rac.RunAsync(RasAddress,
            $"server update --cluster={clusterId} --server={serverId}{Options(changes)}{AuthSuffix}", cancellationToken);
    }

    // ---------- вспомогательное ----------

    private static IReadOnlyDictionary<string, string> First(string output, string what) =>
        RacOutputParser.Parse(output).FirstOrDefault()
            ?? throw new RacException($"rac не вернул данные: {what}");

    private static string Options(IReadOnlyDictionary<string, string> changes) =>
        changes.Count == 0 ? "" : " " + string.Join(" ", changes.Select(kv => $"--{kv.Key}=\"{kv.Value}\""));

    public void Dispose()
    {
        lock (_gatewayLock)
        {
            _gateway?.Dispose();
            _gateway = null;
        }
    }
}
