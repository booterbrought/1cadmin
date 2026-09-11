using OneCAdmin.Core.Models;
using OneCAdmin.Core.Platform;

namespace OneCAdmin.Core.Rac;

public static class RacVersionProbe
{
    /// <summary>
    /// Подбирает установленную платформу, чей ras может подключиться к агенту кластера
    /// (версия ras обязана совпадать с версией сервера). Перебор от новых к старым.
    /// </summary>
    public static PlatformInstallation? Probe(ClusterConnection connection, IReadOnlyList<PlatformInstallation> platforms)
    {
        foreach (var platform in platforms)
        {
            if (!platform.HasRas || !platform.HasRac)
                continue;
            try
            {
                using var provider = new RacClusterProvider(connection, platform);
                provider.ListClustersAsync().GetAwaiter().GetResult();
                return platform;
            }
            catch (RacException)
            {
                // неверная версия или недоступный агент — пробуем следующую
            }
        }
        return null;
    }
}
