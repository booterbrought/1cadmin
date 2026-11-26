using OneCAdmin.Core.Models;

namespace OneCAdmin.Core;

/// <summary>
/// Абстракция доступа к кластеру. Реализации: rac/ras (сейчас), собственный клиент протокола RAS (в будущем).
/// Сущности с произвольным набором полей (сервер, кластер, блокировка) представлены универсальной EntityInfo.
/// </summary>
public interface IClusterProvider : IDisposable
{
    Task<IReadOnlyList<ClusterInfo>> ListClustersAsync(CancellationToken cancellationToken = default);

    // сеансы
    Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(string clusterId, CancellationToken cancellationToken = default);
    Task TerminateSessionAsync(string clusterId, string sessionId, CancellationToken cancellationToken = default);

    // информационные базы
    Task<IReadOnlyList<InfobaseInfo>> ListInfobasesAsync(string clusterId, CancellationToken cancellationToken = default);
    Task<InfobaseInfo> GetInfobaseAsync(string clusterId, string infobaseId, CancellationToken cancellationToken = default);
    Task UpdateInfobaseAsync(string clusterId, string infobaseId, IReadOnlyDictionary<string, string> changes, CancellationToken cancellationToken = default);

    // соединения
    Task<IReadOnlyList<ConnectionInfo>> ListConnectionsAsync(string clusterId, CancellationToken cancellationToken = default);
    Task DisconnectAsync(string clusterId, string processId, string connectionId, CancellationToken cancellationToken = default);

    // блокировки (только просмотр; управление — через UpdateInfobaseAsync / SetMaintenanceAsync)
    Task<IReadOnlyList<EntityInfo>> ListLocksAsync(string clusterId, CancellationToken cancellationToken = default);
    Task SetMaintenanceAsync(string clusterId, MaintenanceSettings settings, CancellationToken cancellationToken = default);

    // рабочие процессы
    Task<IReadOnlyList<ProcessInfo>> ListProcessesAsync(string clusterId, CancellationToken cancellationToken = default);
    Task<EntityInfo> GetProcessInfoAsync(string clusterId, string processId, CancellationToken cancellationToken = default);

    // рабочие серверы
    Task<IReadOnlyList<EntityInfo>> ListServersAsync(string clusterId, CancellationToken cancellationToken = default);
    Task<EntityInfo> GetServerInfoAsync(string clusterId, string serverId, CancellationToken cancellationToken = default);
    Task UpdateServerAsync(string clusterId, string serverId, IReadOnlyDictionary<string, string> changes, CancellationToken cancellationToken = default);

    // параметры кластера
    Task<EntityInfo> GetClusterInfoAsync(string clusterId, CancellationToken cancellationToken = default);
    Task UpdateClusterAsync(string clusterId, IReadOnlyDictionary<string, string> changes, CancellationToken cancellationToken = default);
}
