using System.Text;
using OneCAdmin.Core;
using OneCAdmin.Core.Configuration;
using OneCAdmin.Core.Platform;
using OneCAdmin.Core.Rac;
using OneCAdmin.Tui.Ui;

namespace OneCAdmin.Tui;

/// <summary>
/// Режим без терминала: 1cadmin --smoke &lt;папка&gt; — проходит все экраны
/// на реальном кластере из конфига (запускает ras/rac) и раскладывает кадры в *.ansi,
/// плюс smoke.log. Ничего не меняет в кластере — только чтение.
/// </summary>
internal static class Smoke
{
    public static int Run(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var log = new StringBuilder();
        var utf8 = new UTF8Encoding(false);
        var failures = 0;

        UiSize.Set(132, 30);
        var platforms = PlatformInstallation.Discover();
        var config = ConfigStore.Load();
        log.AppendLine($"платформ: {platforms.Count}; конфиг: {ConfigStore.DefaultPath}; кластеров: {config.Clusters.Count}");

        var connection = config.Clusters.FirstOrDefault();
        if (connection is null)
        {
            log.AppendLine("FAIL: в конфиге нет кластеров");
            File.WriteAllText(Path.Combine(outputDir, "smoke.log"), log.ToString(), utf8);
            return 2;
        }

        try
        {
            var platform = platforms.FirstOrDefault(p => p.ToString() == connection.PlatformVersion)
                           ?? RacVersionProbe.Probe(connection, platforms);
            if (platform is null)
            {
                log.AppendLine($"FAIL: ни одна платформа не подошла к {connection.AgentHost}:{connection.AgentPort}");
                File.WriteAllText(Path.Combine(outputDir, "smoke.log"), log.ToString(), utf8);
                return 2;
            }

            var ctx = new ClusterContext(connection, platform, null);
            var clusters = ctx.Provider.ListClustersAsync().GetAwaiter().GetResult();
            ctx.ClusterId = clusters[0].Id;
            ctx.ClusterName = clusters[0].Name;
            log.AppendLine($"кластер «{ctx.ClusterName}», платформа {platform}");

            void Emit(string name, Func<string> frame)
            {
                try
                {
                    var text = frame();
                    File.WriteAllText(Path.Combine(outputDir, name + ".ansi"), text, utf8);
                    log.AppendLine($"ok    {name}: {text.Split('\n').Length} строк");
                }
                catch (Exception ex)
                {
                    failures++;
                    log.AppendLine($"FAIL  {name}: {ex.GetType().Name}: {FirstLine(ex.Message)}");
                }
            }

            Emit("hub", () => new HubScreen(ctx).Render());
            Emit("sessions", () => new SessionsScreen(ctx).LoadFrame());
            Emit("connections", () => new ConnectionsScreen(ctx).LoadFrame());
            Emit("locks", () => new LocksScreen(ctx).LoadFrame());
            Emit("processes", () => new ProcessesScreen(ctx).LoadFrame());
            Emit("servers", () => new ServersScreen(ctx).LoadFrame());
            Emit("infobases", () => new InfobasesScreen(ctx).LoadFrame());

            Emit("cluster_properties", () => new PropertiesScreen($"Кластер {ctx.ClusterName}", Specs.Cluster,
                () => ctx.Provider.GetClusterInfoAsync(ctx.ClusterId).GetAwaiter().GetResult().Raw,
                _ => { }).LoadFrame());

            var server = ctx.Provider.ListServersAsync(ctx.ClusterId).GetAwaiter().GetResult().FirstOrDefault();
            if (server is not null)
                Emit("server_properties", () => new PropertiesScreen($"Сервер {server.Name}", Specs.Server,
                    () => ctx.Provider.GetServerInfoAsync(ctx.ClusterId, server.Id).GetAwaiter().GetResult().Raw,
                    _ => { }).LoadFrame());

            ctx.Provider.Dispose();
        }
        catch (Exception ex)
        {
            failures++;
            log.AppendLine($"FAIL  подключение: {ex.GetType().Name}: {FirstLine(ex.Message)}");
        }

        log.AppendLine(failures == 0 ? "ИТОГ: все экраны отрисованы" : $"ИТОГ: ошибок — {failures}");
        File.WriteAllText(Path.Combine(outputDir, "smoke.log"), log.ToString(), utf8);
        Console.Out.Write(log.ToString());
        return failures == 0 ? 0 : 1;
    }

    private static string FirstLine(string text)
    {
        var index = text.IndexOf('\n');
        return index < 0 ? text : text[..index];
    }
}
