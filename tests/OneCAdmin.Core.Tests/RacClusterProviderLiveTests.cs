using System.Net.Sockets;
using OneCAdmin.Core.Models;
using OneCAdmin.Core.Platform;
using OneCAdmin.Core.Rac;
using Xunit;
using Xunit.Abstractions;

namespace OneCAdmin.Core.Tests;

/// <summary>
/// Интеграционный тест на живом кластере: выполняется только если на localhost:1540
/// слушает агент 1С, иначе пропускается.
/// </summary>
public class RacClusterProviderLiveTests
{
    private readonly ITestOutputHelper _output;

    public RacClusterProviderLiveTests(ITestOutputHelper output) => _output = output;

    private static bool AgentListening()
    {
        try
        {
            using var client = new TcpClient();
            client.Connect("localhost", 1540);
            return true;
        }
        catch
        {
            return false;
        }
    }

    [Fact]
    public async Task Probe_finds_platform_lists_clusters_and_sessions()
    {
        if (!AgentListening())
        {
            _output.WriteLine("SKIP: агент кластера на localhost:1540 не слушает.");
            return;
        }

        var platforms = PlatformInstallation.Discover();
        Assert.NotEmpty(platforms);

        var connection = new ClusterConnection { Name = "test", AgentHost = "localhost", AgentPort = 1540 };
        var platform = RacVersionProbe.Probe(connection, platforms);
        Assert.True(platform is not null, "Ни одна установленная платформа не подошла к агенту — проверьте, что версия ras совпадает с сервером.");
        _output.WriteLine($"Подошла платформа: {platform}");

        using var provider = new RacClusterProvider(connection, platform!);
        var clusters = await provider.ListClustersAsync();
        Assert.NotEmpty(clusters);
        _output.WriteLine($"Кластеров: {clusters.Count}, первый: {clusters[0].Name}");

        var sessions = await provider.ListSessionsAsync(clusters[0].Id);
        _output.WriteLine($"Сеансов: {sessions.Count}");
        foreach (var s in sessions.Take(3))
            _output.WriteLine($"  сеанс {s.SessionNumber}: пользователь='{s.UserName}' хост={s.Host}");
        // Проверяем, что кириллица из вывода rac декодировалась без кракозябр.
        Assert.All(sessions, s => Assert.DoesNotContain("\uFFFD", s.UserName));

        // Список баз (на rac 8.3.17 проверяет fallback на "infobase summary list").
        var infobases = await provider.ListInfobasesAsync(clusters[0].Id);
        _output.WriteLine($"Информационных баз: {infobases.Count}");
        foreach (var b in infobases.Take(3))
            _output.WriteLine($"  база '{b.Name}' ({b.Id})");
        Assert.NotEmpty(infobases);
        Assert.All(infobases, b => Assert.False(string.IsNullOrEmpty(b.Id), "записи без идентификатора — в список попал мусор (справка rac?)"));
        // Ничего не убиваем — проверяем только чтение.
    }
}
