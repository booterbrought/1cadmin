using OneCAdmin.Core.Configuration;
using OneCAdmin.Core.Models;
using Xunit;

namespace OneCAdmin.Core.Tests;

public class ConfigStoreTests
{
    [Fact]
    public void SaveLoad_RoundTrip_KeepsCyrillic()
    {
        var config = new AppConfig
        {
            Clusters =
            [
                new ClusterConnection
                {
                    Name = "Прод-сервер",
                    AgentHost = "srv-1c",
                    AgentPort = 1540,
                },
            ],
        };
        var path = Path.Combine(Path.GetTempPath(), "1cAdmin-tests", Guid.NewGuid().ToString("N") + ".json");
        try
        {
            ConfigStore.Save(config, path);
            var json = File.ReadAllText(path);

            // «Расслабленный» энкодер: кириллица в файле не экранируется в \uXXXX.
            Assert.Contains("Прод-сервер", json);

            var loaded = ConfigStore.Load(path);
            var cluster = Assert.Single(loaded.Clusters);
            Assert.Equal("Прод-сервер", cluster.Name);
            Assert.Equal("srv-1c", cluster.AgentHost);
            Assert.Equal(1540, cluster.AgentPort);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Load_MissingFile_ReturnsEmptyConfig()
    {
        var path = Path.Combine(Path.GetTempPath(), "1cAdmin-tests", Guid.NewGuid().ToString("N") + ".json");
        var config = ConfigStore.Load(path);
        Assert.Empty(config.Clusters);
    }

    [Fact]
    public void Load_LowercaseKeys_LoadsClusters()
    {
        // Регрессия: PropertyNameCaseInsensitive по умолчанию false — конфиг,
        // отредактированный руками в нижнем регистре (как в README), молча грузился пустым.
        var path = Path.Combine(Path.GetTempPath(), "1cAdmin-tests", Guid.NewGuid().ToString("N") + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path,
            """
            {
              "clusters": [
                {
                  "name": "Фейк",
                  "agentHost": "localhost",
                  "agentPort": 1540,
                  "platformVersion": "8.3.27.1936"
                }
              ]
            }
            """);
        try
        {
            var config = ConfigStore.Load(path);
            var cluster = Assert.Single(config.Clusters);
            Assert.Equal("Фейк", cluster.Name);
            Assert.Equal(1540, cluster.AgentPort);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
