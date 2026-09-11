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

    public async Task<IReadOnlyList<ClusterInfo>> ListClustersAsync(CancellationToken cancellationToken = default)
    {
        var output = await _rac.RunAsync(RasAddress, $"cluster list{AuthSuffix}", cancellationToken);
        return RacOutputParser.Parse(output)
            .Select(ClusterInfo.FromRecord)
            .ToList();
    }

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

    public async Task<IReadOnlyList<InfobaseInfo>> ListInfobasesAsync(string clusterId, CancellationToken cancellationToken = default)
    {
        // В новых rac список — "infobase list", в старых (например, 8.3.17) этой
        // команды нет и она печатает справку; там используется "infobase summary list".
        string output;
        try
        {
            output = await _rac.RunAsync(RasAddress, $"infobase list --cluster={clusterId}{AuthSuffix}", cancellationToken);
            if (output.Contains("Использование"))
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
        var options = string.Join(" ", changes.Select(kv => $"--{kv.Key}=\"{kv.Value}\""));
        await _rac.RunAsync(RasAddress,
            $"infobase update --cluster={clusterId} --infobase={infobaseId}{options}{AuthSuffix}{InfobaseAuthSuffix}", cancellationToken);
    }

    public void Dispose()
    {
        lock (_gatewayLock)
        {
            _gateway?.Dispose();
            _gateway = null;
        }
    }
}
