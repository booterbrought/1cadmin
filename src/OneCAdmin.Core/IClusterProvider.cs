using OneCAdmin.Core.Models;

namespace OneCAdmin.Core;

/// <summary>Абстракция доступа к кластеру. Реализации: rac/ras (сейчас), собственный клиент протокола RAS (в будущем).</summary>
public interface IClusterProvider : IDisposable
{
    Task<IReadOnlyList<ClusterInfo>> ListClustersAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(string clusterId, CancellationToken cancellationToken = default);
    Task TerminateSessionAsync(string clusterId, string sessionId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InfobaseInfo>> ListInfobasesAsync(string clusterId, CancellationToken cancellationToken = default);
    Task<InfobaseInfo> GetInfobaseAsync(string clusterId, string infobaseId, CancellationToken cancellationToken = default);
    Task UpdateInfobaseAsync(string clusterId, string infobaseId, IReadOnlyDictionary<string, string> changes, CancellationToken cancellationToken = default);
}
